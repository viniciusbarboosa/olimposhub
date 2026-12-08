using System.Text.Json;
using OlimposHub.Domain.Argos;

namespace OlimposHub.Web.Components.Shared;

/// <summary>Formatação de números, durações e JSON para a interface (cultura pt-BR definida no Program.cs).</summary>
public static class Format
{
    public static string Number(int value) => value.ToString("N0");

    /// <summary>Valor de um campo do Argos Database para exibir na tabela.</summary>
    public static string DbValue(object? value) => value switch
    {
        null => "",
        double d => d.ToString("#,##0.##########"),
        bool b => b ? "Sim" : "Não",
        DateTime dt => dt.ToString("dd/MM/yyyy"),
        _ => value.ToString() ?? "",
    };

    public static string Percent(double? ratio) => ratio is null ? "—" : $"{ratio * 100:0.#}%";

    public static string Duration(double? ms) => ms switch
    {
        null => "—",
        < 1_000 => $"{ms:0} ms",
        < 60_000 => $"{ms / 1_000:0.#} s",
        < 3_600_000 => $"{(int)(ms / 60_000)} min {(int)(ms % 60_000 / 1_000)} s",
        _ => $"{(int)(ms / 3_600_000)} h {(int)(ms % 3_600_000 / 60_000)} min",
    };

    /// <summary>Versão curta para eixos de gráfico (ex.: 850 ms, 12 s, 4 min).</summary>
    public static string DurationShort(double ms) => ms switch
    {
        0 => "0",
        < 1_000 => $"{ms:0} ms",
        < 60_000 => $"{ms / 1_000:0.#} s",
        < 3_600_000 when ms % 60_000 == 0 => $"{ms / 60_000:0} min",
        < 3_600_000 => $"{(int)(ms / 60_000)}min{ms % 60_000 / 1_000:00}",
        _ => $"{ms / 3_600_000:0.#} h",
    };

    public static string StatusLabel(ExecutionStatus status) => status switch
    {
        ExecutionStatus.Running => "Em andamento",
        ExecutionStatus.Succeeded => "Concluída",
        ExecutionStatus.Failed => "Falhou",
        _ => status.ToString(),
    };

    /// <summary>Indenta o JSON para leitura (devolve o texto original se não for JSON).</summary>
    public static string PrettyJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return string.Empty;
        try
        {
            using var doc = JsonDocument.Parse(json);
            return JsonSerializer.Serialize(doc.RootElement, PrettyOptions);
        }
        catch (JsonException)
        {
            return json;
        }
    }

    private static readonly JsonSerializerOptions PrettyOptions = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // mantém acentos legíveis
    };

    /// <summary>"agora", "há 5 min", "há 3 h", "há 2 dias".</summary>
    public static string Ago(DateTime utc)
    {
        var diff = DateTime.UtcNow - utc;
        return diff.TotalMinutes switch
        {
            < 1 => "agora",
            < 60 => $"há {(int)diff.TotalMinutes} min",
            < 1_440 => $"há {(int)diff.TotalHours} h",
            _ => $"há {(int)diff.TotalDays} {((int)diff.TotalDays == 1 ? "dia" : "dias")}",
        };
    }
}
