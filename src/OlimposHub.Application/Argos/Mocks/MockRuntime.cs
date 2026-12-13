using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using OlimposHub.Domain.Argos.Mocks;

namespace OlimposHub.Application.Argos.Mocks;

/// <summary>Dados da chamada usados nos marcadores do corpo ({{params.id}}, {{query.x}}, {{body.nome}}).</summary>
public sealed record MockRequestData(
    IReadOnlyDictionary<string, string> Params,
    IReadOnlyDictionary<string, string> Query,
    JsonElement? Body);

/// <summary>
/// Regras puras do mock (sem banco): escolher o cenário e montar o corpo da resposta.
/// A API e o botão "Testar" da tela usam exatamente o mesmo código.
/// </summary>
public static partial class MockRuntime
{
    /// <summary>Header e query para forçar um cenário pelo nome (ex.: testar a tela de erro do front).</summary>
    public const string ScenarioHeader = "X-Argos-Cenario";
    public const string ScenarioQuery = "_cenario";

    /// <summary>Rota pública dos mocks na Api (Traefik manda /api/* para a Api).</summary>
    public const string RoutePrefix = "/api/v1/argos/mock";

    public static string BaseUrl(string publicApiUrl, string slug) => $"{publicApiUrl.TrimEnd('/')}{RoutePrefix}/{slug}";

    public enum PickReason { Default, Forced, Failure }

    /// <summary>
    /// Escolhe o cenário: forçado pelo nome/id &gt; falha aleatória (FailureRate %) &gt; padrão.
    /// Devolve null quando o forçado não existe.
    /// </summary>
    public static (MockScenario? Scenario, PickReason Reason) Pick(MockEndpoint endpoint, string? forced, Random random)
    {
        if (!string.IsNullOrWhiteSpace(forced))
            return (endpoint.FindScenario(forced), PickReason.Forced);

        if (endpoint.FailureRate > 0 && endpoint.FindScenario(endpoint.FailureScenarioId) is { } failure &&
            random.Next(100) < endpoint.FailureRate)
            return (failure, PickReason.Failure);

        return (endpoint.FindScenario(endpoint.ActiveScenarioId) ?? endpoint.Scenarios.FirstOrDefault(), PickReason.Default);
    }

    /// <summary>O corpo usa {{body.*}}? Só nesse caso a API lê o corpo da requisição.</summary>
    public static bool UsesRequestBody(string? template) =>
        template is not null && template.Contains("{{", StringComparison.Ordinal) && MarkerRegex().Matches(template).Any(m => m.Groups[1].Value == "body");

    /// <summary>
    /// Troca os marcadores. O valor entra já escapado para JSON (sem aspas): coloque entre aspas para texto
    /// ("nome": "{{body.nome}}") e sem aspas para número ("id": {{params.id}}).
    /// </summary>
    public static string Render(string? template, MockRequestData request, DateTime nowUtc)
    {
        if (string.IsNullOrEmpty(template) || !template.Contains("{{", StringComparison.Ordinal)) return template ?? string.Empty;

        return MarkerRegex().Replace(template, m =>
        {
            var scope = m.Groups[1].Value;
            var key = m.Groups[2].Success ? m.Groups[2].Value : null;
            var value = scope switch
            {
                "params" when key is not null => request.Params.GetValueOrDefault(key),
                "query" when key is not null => request.Query.GetValueOrDefault(key),
                "body" when key is not null => BodyValue(request.Body, key),
                "uuid" => Guid.NewGuid().ToString(),
                "now" => nowUtc.ToString("yyyy-MM-ddTHH:mm:ss.fffZ"),
                "timestamp" => new DateTimeOffset(DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc)).ToUnixTimeMilliseconds().ToString(),
                "random" => Random.Shared.Next(1, 1000).ToString(),
                _ => null,
            };
            return Escape(value ?? string.Empty);
        });
    }

    /// <summary>Valida o corpo ao salvar: vazio ou JSON válido (marcadores contam como valor).</summary>
    public static string? ValidateBody(string? body)
    {
        if (string.IsNullOrWhiteSpace(body)) return null;
        var probe = MarkerRegex().Replace(body, "0");
        try
        {
            using var _ = JsonDocument.Parse(probe, new JsonDocumentOptions { AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
            return null;
        }
        catch (JsonException ex)
        {
            var where = ex.LineNumber is { } line ? $" (linha {line + 1})" : "";
            return $"JSON inválido{where}. Confira aspas, vírgulas e chaves.";
        }
    }

    /// <summary>Formata o JSON (botão "Formatar"). Com marcadores sem aspas, devolve o texto como está.</summary>
    public static string Pretty(string? body)
    {
        if (string.IsNullOrWhiteSpace(body)) return string.Empty;
        try
        {
            using var document = JsonDocument.Parse(body);
            return JsonSerializer.Serialize(document.RootElement, PrettyOptions);
        }
        catch (JsonException)
        {
            return body;
        }
    }

    public static readonly JsonSerializerOptions PrettyOptions = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Marcadores disponíveis (para a ajuda da tela).</summary>
    public static readonly (string Marker, string Meaning)[] Markers =
    [
        ("{{params.id}}", "parte do caminho (/usuarios/:id)"),
        ("{{query.pagina}}", "parâmetro da URL (?pagina=2)"),
        ("{{body.nome}}", "campo do JSON enviado"),
        ("{{uuid}}", "id aleatório"),
        ("{{now}}", "data e hora atual (UTC)"),
        ("{{timestamp}}", "data atual em milissegundos"),
        ("{{random}}", "número de 1 a 999"),
    ];

    private static string? BodyValue(JsonElement? body, string key)
    {
        if (body is not { ValueKind: JsonValueKind.Object } obj) return null;
        foreach (var property in obj.EnumerateObject())
        {
            if (!string.Equals(property.Name, key, StringComparison.OrdinalIgnoreCase)) continue;
            return property.Value.ValueKind switch
            {
                JsonValueKind.String => SafeString(property.Value),
                JsonValueKind.Null => "null",
                _ => property.Value.GetRawText(),
            };
        }
        return null;
    }

    private static string? SafeString(JsonElement value)
    {
        try { return value.GetString(); }
        catch (InvalidOperationException) { return null; } // texto com bytes inválidos
    }

    /// <summary>Escapa como conteúdo de string JSON (sem as aspas de fora).</summary>
    private static string Escape(string value)
    {
        if (value.Length == 0) return value;
        var json = JsonSerializer.Serialize(value, PrettyOptions);
        return json[1..^1];
    }

    public static int Utf8Length(string? text) => text is null ? 0 : Encoding.UTF8.GetByteCount(text);

    [GeneratedRegex(@"\{\{\s*([a-zA-Z]+)(?:\.([A-Za-z0-9_\-]{1,60}))?\s*\}\}")]
    private static partial Regex MarkerRegex();
}
