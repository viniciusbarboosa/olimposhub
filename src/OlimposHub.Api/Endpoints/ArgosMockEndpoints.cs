using System.Text.Json;
using OlimposHub.Application.Argos.Mocks;
using OlimposHub.Application.Plans;
using OlimposHub.Domain.Argos.Mocks;

namespace OlimposHub.Api.Endpoints;

/// <summary>
/// Argos Mocks: serve os endpoints falsos que o usuário configurou na tela.
///
///   {GET|POST|PUT|PATCH|DELETE} /api/v1/argos/mock/{endereço}/{caminho...}
///
/// Sem chave (o endereço aleatório é o segredo; dá para trocar na tela). CORS aberto, para chamar do front.
/// Forçar um cenário: header X-Argos-Cenario: nome  ou  ?_cenario=nome.
/// </summary>
public static class ArgosMockEndpoints
{
    public const string CorsPolicy = "argos-mock";
    public const string RateLimitPolicy = "argos-mock";
    public const string Prefix = MockRuntime.RoutePrefix;

    public static IServiceCollection AddArgosMockCors(this IServiceCollection services) =>
        services.AddCors(options => options.AddPolicy(CorsPolicy, policy => policy
            .AllowAnyOrigin()
            .AllowAnyHeader()
            .WithMethods(MockEndpoint.Methods)
            .WithExposedHeaders("X-Argos-Mock", MockRuntime.ScenarioHeader)));

    public static IEndpointRouteBuilder MapArgosMockEndpoints(this IEndpointRouteBuilder app)
    {
        app.Map(Prefix + "/{slug}/{**path}", HandleAsync)
            .RequireCors(CorsPolicy)
            .RequireRateLimiting(RateLimitPolicy)
            .ExcludeFromDescription();
        return app;
    }

    private static async Task HandleAsync(string slug, string? path, HttpContext http, IMockRuntimeService mocks, IPlanService plans)
    {
        var ct = http.RequestAborted;
        var method = http.Request.Method.ToUpperInvariant();
        var requestPath = "/" + (path ?? string.Empty).Trim('/');
        http.Response.Headers.CacheControl = "no-store";

        if (!MockEndpoint.IsValidMethod(method))
        {
            await ErrorAsync(http, StatusCodes.Status405MethodNotAllowed, $"Método {method} não é aceito nos mocks. Use GET, POST, PUT, PATCH ou DELETE.");
            return;
        }

        var lookup = await mocks.FindAsync(slug, method, requestPath, ct);
        if (!lookup.ServerFound)
        {
            await ErrorAsync(http, StatusCodes.Status404NotFound, "Endereço de mock não encontrado. Copie a URL de novo na tela Mocks (ela muda se você gerar um novo endereço).");
            return;
        }
        if (lookup.Match is null)
        {
            var hint = lookup.OtherMethods.Count > 0
                ? $" Esse caminho existe com {string.Join(", ", lookup.OtherMethods)}."
                : " Confira o caminho e o método na tela Mocks.";
            await ErrorAsync(http, lookup.OtherMethods.Count > 0 ? StatusCodes.Status405MethodNotAllowed : StatusCodes.Status404NotFound,
                $"Nenhum mock para {method} {requestPath}.{hint}");
            return;
        }

        var endpoint = lookup.Match.Endpoint;
        var forced = http.Request.Headers[MockRuntime.ScenarioHeader].ToString();
        if (string.IsNullOrWhiteSpace(forced)) forced = http.Request.Query[MockRuntime.ScenarioQuery].ToString();
        else forced = Uri.UnescapeDataString(forced); // header só aceita ASCII: nomes com acento chegam codificados

        var (scenario, _) = MockRuntime.Pick(endpoint, forced, Random.Shared);
        if (scenario is null)
        {
            await ErrorAsync(http, StatusCodes.Status400BadRequest,
                $"Resposta \"{forced}\" não existe neste endpoint. Disponíveis: {string.Join(", ", endpoint.Scenarios.Select(s => s.Name))}.");
            return;
        }

        await mocks.RecordCallAsync(endpoint.Id, ct);
        var limits = await plans.GetLimitsAsync(lookup.Match.UserId, ct);

        // Corpo só é lido quando a resposta usa {{body.*}} (e nunca acima do limite do plano).
        JsonElement? body = null;
        if (MockRuntime.UsesRequestBody(scenario.Body))
            body = await ReadJsonAsync(http.Request, limits.MaxMockBodyBytes, ct);

        var query = http.Request.Query
            .Where(q => q.Key != MockRuntime.ScenarioQuery)
            .ToDictionary(q => q.Key, q => q.Value.ToString(), StringComparer.OrdinalIgnoreCase);
        var content = MockRuntime.Render(scenario.Body, new MockRequestData(lookup.Match.Params, query, body), DateTime.UtcNow);

        // O atraso respeita o teto do plano mesmo se o mock foi salvo com um limite antigo.
        var delay = Math.Clamp(scenario.DelayMs, 0, limits.MaxMockDelayMs);
        if (delay > 0)
        {
            try { await Task.Delay(delay, ct); }
            catch (OperationCanceledException) { return; } // quem chamou desistiu
        }

        http.Response.StatusCode = scenario.StatusCode;
        http.Response.Headers["X-Argos-Mock"] = $"{endpoint.Method} {endpoint.Path}";
        http.Response.Headers[MockRuntime.ScenarioHeader] = Uri.EscapeDataString(scenario.Name);
        if (!MockScenario.StatusForbidsBody(scenario.StatusCode) && content.Length > 0)
        {
            http.Response.ContentType = "application/json; charset=utf-8";
            await http.Response.WriteAsync(content, ct);
        }
    }

    private static async Task<JsonElement?> ReadJsonAsync(HttpRequest request, int maxBytes, CancellationToken ct)
    {
        if (request.ContentLength > maxBytes) return null;
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int read;
        while ((read = await request.Body.ReadAsync(chunk, ct)) > 0)
        {
            if (buffer.Length + read > maxBytes) return null;
            buffer.Write(chunk, 0, read);
        }
        // UTF-8 inválido (ex.: terminal do Windows em outra codificação) não vira exceção: o corpo é ignorado.
        if (buffer.Length == 0 || !System.Text.Unicode.Utf8.IsValid(buffer.GetBuffer().AsSpan(0, (int)buffer.Length))) return null;

        try
        {
            using var document = JsonDocument.Parse(buffer.ToArray());
            return document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static Task ErrorAsync(HttpContext http, int status, string message)
    {
        http.Response.StatusCode = status;
        return http.Response.WriteAsJsonAsync(new { error = message }, http.RequestAborted);
    }
}
