using System.Globalization;
using System.Net.Mail;
using System.Text.Json;

namespace OlimposHub.Domain.Argos.Database;

/// <summary>Resultado de converter um valor para o tipo do campo. Value null = campo vazio.</summary>
public readonly record struct DbValueResult(bool Ok, object? Value, string? Error)
{
    public static DbValueResult Empty => new(true, null, null);
    public static DbValueResult Of(object value) => new(true, value, null);
    public static DbValueResult Fail(string error) => new(false, null, error);
}

/// <summary>
/// Converte e valida valores dos campos. Valores guardados: Text/Email → string, Number → double,
/// Boolean → bool, Date → DateTime (meia-noite UTC; só a data importa).
/// </summary>
public static class DbValues
{
    public const int TextMaxLength = 2_000;
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>Valor vindo da API (JSON).</summary>
    public static DbValueResult FromJson(DbColumn column, JsonElement element)
    {
        if (element.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined) return Empty(column);

        return column.Type switch
        {
            DbColumnType.Number when element.ValueKind == JsonValueKind.Number =>
                element.TryGetDouble(out var n) && double.IsFinite(n) ? DbValueResult.Of(n) : Fail(column, "número inválido"),
            DbColumnType.Boolean when element.ValueKind is JsonValueKind.True or JsonValueKind.False =>
                DbValueResult.Of(element.GetBoolean()),
            _ when element.ValueKind == JsonValueKind.String => FromText(column, element.GetString()),
            _ => Fail(column, $"esperado {TypeHint(column.Type)}"),
        };
    }

    /// <summary>Valor vindo da tela (inputs HTML) ou de outro texto.</summary>
    public static DbValueResult FromText(DbColumn column, string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return Empty(column);
        text = text.Trim();

        switch (column.Type)
        {
            case DbColumnType.Text:
                return text.Length <= TextMaxLength ? DbValueResult.Of(text) : Fail(column, $"máximo de {TextMaxLength} caracteres");

            case DbColumnType.Email:
                return text.Length <= 254 && MailAddress.TryCreate(text, out var mail) && mail.Address == text && text.Contains('.')
                    ? DbValueResult.Of(text.ToLowerInvariant())
                    : Fail(column, "e-mail inválido");

            case DbColumnType.Number:
                // Input type=number e JSON usam ponto; aceita também vírgula ("12,5").
                if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && double.IsFinite(n) ||
                    double.TryParse(text, NumberStyles.Float | NumberStyles.AllowThousands, PtBr, out n) && double.IsFinite(n))
                    return DbValueResult.Of(n);
                return Fail(column, "número inválido");

            case DbColumnType.Boolean:
                return text.ToLowerInvariant() switch
                {
                    "true" or "sim" or "s" or "1" or "yes" => DbValueResult.Of(true),
                    "false" or "não" or "nao" or "n" or "0" or "no" => DbValueResult.Of(false),
                    _ => Fail(column, "use true/false"),
                };

            case DbColumnType.Date:
                string[] formats = ["yyyy-MM-dd", "dd/MM/yyyy", "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-ddTHH:mm:ssK", "yyyy-MM-ddTHH:mm:ss.FFFFFFFK"];
                return DateTime.TryParseExact(text, formats, CultureInfo.InvariantCulture,
                        DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var date)
                    ? DbValueResult.Of(DateTime.SpecifyKind(date.Date, DateTimeKind.Utc))
                    : Fail(column, "data inválida (use AAAA-MM-DD)");

            default:
                return Fail(column, "tipo desconhecido");
        }
    }

    /// <summary>Texto para preencher um input (e para converter ao trocar o tipo do campo).</summary>
    public static string? ToText(object? value) => value switch
    {
        null => null,
        string s => s,
        double d => d.ToString("R", CultureInfo.InvariantCulture),
        bool b => b ? "true" : "false",
        DateTime dt => dt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        _ => Convert.ToString(value, CultureInfo.InvariantCulture),
    };

    /// <summary>Valor como sai na API (data vira "AAAA-MM-DD").</summary>
    public static object? ToApi(object? value) => value switch
    {
        DateTime dt => dt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        // Números inteiros saem sem ".0" (12 em vez de 12.0).
        double d when d == Math.Floor(d) && Math.Abs(d) < 9e15 => (long)d,
        _ => value,
    };

    public static string TypeHint(DbColumnType type) => type switch
    {
        DbColumnType.Text => "texto",
        DbColumnType.Number => "número",
        DbColumnType.Boolean => "true/false",
        DbColumnType.Date => "data \"AAAA-MM-DD\"",
        DbColumnType.Email => "e-mail",
        _ => type.ToString(),
    };

    private static DbValueResult Empty(DbColumn column) =>
        column.Required ? Fail(column, "obrigatório") : DbValueResult.Empty;

    private static DbValueResult Fail(DbColumn column, string message) => DbValueResult.Fail($"{column.Name}: {message}");
}
