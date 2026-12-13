using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using OlimposHub.Domain.Argos.Scheduler;

namespace OlimposHub.Infrastructure.Argos.Scheduler;

/// <summary>Resultado de uma chamada do agendador.</summary>
public sealed record SchedulerHttpResult(bool Success, int? StatusCode, long DurationMs, string? ResponseSnippet, bool ResponseTruncated, string? Error);

/// <summary>Cabeçalho já aberto (texto puro), só em memória durante a chamada.</summary>
public sealed record PlainHeader(string Name, string Value);

/// <summary>
/// Cliente HTTP do Agendador, com proteção contra SSRF: o usuário escolhe a URL, então o servidor
/// NÃO pode ser usado para alcançar a rede interna (Mongo, Postgres, Traefik, metadados da nuvem...).
///
/// - O IP é conferido no momento da conexão (ConnectCallback), depois do DNS: um domínio que hoje
///   aponta para um IP público e amanhã para 127.0.0.1 é barrado do mesmo jeito.
/// - Não segue redirecionamentos (um 302 para http://localhost passaria por fora da regra).
/// - Sem proxy, sem cookies; tempo limite do plano; lê no máximo <see cref="MaxSnippetBytes"/> da resposta.
/// Registrado como Singleton: um HttpClient para o processo todo (reaproveita conexões).
/// </summary>
public sealed class SafeSchedulerHttp : IDisposable
{
    public const int MaxSnippetBytes = 2 * 1024;
    private const string UserAgent = "OlimposHub-Argos-Agendador/1.0";

    private readonly HttpClient _client;

    public SafeSchedulerHttp()
    {
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseProxy = false,
            UseCookies = false,
            AutomaticDecompression = DecompressionMethods.All,
            ConnectTimeout = TimeSpan.FromSeconds(10),
            PooledConnectionLifetime = TimeSpan.FromMinutes(2), // reabre conexões: respeita mudanças de DNS
            MaxResponseHeadersLength = 64, // KB
            ConnectCallback = ConnectSafelyAsync,
        };
        _client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan }; // o tempo limite vem por chamada
    }

    public async Task<SchedulerHttpResult> SendAsync(
        string method, string url, IReadOnlyList<PlainHeader> headers, string? body, TimeSpan timeout, CancellationToken ct)
    {
        // Confere de novo a URL salva (a regra pode ter ficado mais rígida depois).
        if (ScheduleRequestRules.ValidateUrl(url, out var uri) is { } urlError)
            return new SchedulerHttpResult(false, null, 0, null, false, urlError);

        using var request = new HttpRequestMessage(new HttpMethod(method), uri);
        request.Headers.TryAddWithoutValidation("User-Agent", UserAgent);

        string? contentType = null;
        var contentHeaders = new List<PlainHeader>();
        foreach (var header in headers)
        {
            if (header.Name.Equals("Content-Type", StringComparison.OrdinalIgnoreCase)) contentType = header.Value;
            else if (header.Name.Equals("User-Agent", StringComparison.OrdinalIgnoreCase))
            {
                request.Headers.Remove("User-Agent");
                request.Headers.TryAddWithoutValidation("User-Agent", header.Value);
            }
            else if (!request.Headers.TryAddWithoutValidation(header.Name, header.Value)) contentHeaders.Add(header); // ex.: Content-Language
        }

        if (body is not null && Schedule.MethodAllowsBody(method))
        {
            request.Content = new StringContent(body, Encoding.UTF8);
            request.Content.Headers.Remove("Content-Type");
            request.Content.Headers.TryAddWithoutValidation("Content-Type", contentType ?? "application/json; charset=utf-8");
            foreach (var header in contentHeaders) request.Content.Headers.TryAddWithoutValidation(header.Name, header.Value);
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(timeout);
        var watch = Stopwatch.StartNew();
        try
        {
            using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token);
            var (snippet, truncated) = await ReadSnippetAsync(response, timeoutCts.Token);
            watch.Stop();
            var status = (int)response.StatusCode;
            var ok = status is >= 200 and < 300;
            string? error = null;
            if (!ok)
            {
                error = status is >= 300 and < 400 && response.Headers.Location is { } location
                    ? $"Respondeu {status} (redirecionamento para {location}). O agendador não segue redirecionamentos: use a URL final."
                    : $"Respondeu {status} {response.ReasonPhrase}".TrimEnd();
            }
            return new SchedulerHttpResult(ok, status, watch.ElapsedMilliseconds, snippet, truncated, error);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new SchedulerHttpResult(false, null, watch.ElapsedMilliseconds, null, false,
                $"Tempo esgotado: sem resposta em {timeout.TotalSeconds:0} s.");
        }
        catch (HttpRequestException ex)
        {
            return new SchedulerHttpResult(false, null, watch.ElapsedMilliseconds, null, false, Describe(ex));
        }
    }

    public void Dispose() => _client.Dispose();

    private static async Task<(string? Snippet, bool Truncated)> ReadSnippetAsync(HttpResponseMessage response, CancellationToken ct)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        var buffer = new byte[MaxSnippetBytes + 1];
        var read = 0;
        while (read < buffer.Length)
        {
            var n = await stream.ReadAsync(buffer.AsMemory(read, buffer.Length - read), ct);
            if (n == 0) break;
            read += n;
        }
        if (read == 0) return (null, false);
        var truncated = read > MaxSnippetBytes;
        var text = Encoding.UTF8.GetString(buffer, 0, Math.Min(read, MaxSnippetBytes));
        return (text, truncated);
    }

    /// <summary>Resolve o DNS, recusa qualquer IP interno e só então conecta (no IP já conferido).</summary>
    private static async ValueTask<Stream> ConnectSafelyAsync(SocketsHttpConnectionContext context, CancellationToken ct)
    {
        var host = context.DnsEndPoint.Host;
        var addresses = IPAddress.TryParse(host.Trim('[', ']'), out var literal)
            ? [literal]
            : await Dns.GetHostAddressesAsync(host, ct);

        if (addresses.Length == 0) throw new BlockedAddressException($"O domínio {host} não tem endereço (DNS).");
        // Qualquer IP interno na resposta do DNS barra a chamada (evita truques de DNS com vários IPs).
        if (addresses.Any(ip => !ScheduleRequestRules.IsPublicAddress(ip)))
            throw new BlockedAddressException($"{host} aponta para um endereço de rede interna/privada; a chamada foi bloqueada.");

        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(addresses, context.DnsEndPoint.Port, ct);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    private static string Describe(HttpRequestException ex)
    {
        for (Exception? inner = ex; inner is not null; inner = inner.InnerException)
        {
            switch (inner)
            {
                case BlockedAddressException blocked: return blocked.Message;
                case SocketException { SocketErrorCode: SocketError.HostNotFound or SocketError.NoData }:
                    return "Domínio não encontrado (DNS). Confira a URL.";
                case SocketException { SocketErrorCode: SocketError.ConnectionRefused }:
                    return "Conexão recusada pelo servidor de destino.";
                case SocketException { SocketErrorCode: SocketError.TimedOut }:
                    return "O servidor de destino não respondeu à conexão.";
                case System.Security.Authentication.AuthenticationException:
                    return "Falha no HTTPS (certificado inválido ou expirado no servidor de destino).";
            }
        }
        return "Não foi possível conectar: " + ex.Message;
    }

    private sealed class BlockedAddressException(string message) : Exception(message);
}
