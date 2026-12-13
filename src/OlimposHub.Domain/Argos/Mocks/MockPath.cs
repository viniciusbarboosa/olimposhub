using System.Text.RegularExpressions;

namespace OlimposHub.Domain.Argos.Mocks;

/// <summary>
/// Caminho de um mock: "/usuarios", "/usuarios/:id", "/lojas/{loja}/pedidos/:id".
/// Segmento com ":" (ou entre chaves) é um parâmetro e aceita qualquer valor.
/// Literais comparam sem diferenciar maiúsculas.
/// </summary>
public static partial class MockPath
{
    public const int MaxLength = 200;
    public const int MaxSegments = 10;

    /// <summary>Normaliza ("usuarios/{id}/" → "/usuarios/:id"). Devolve null e o erro quando inválido.</summary>
    public static string? Normalize(string? input, out string? error)
    {
        error = null;
        var text = (input ?? string.Empty).Trim();
        var query = text.IndexOf('?');
        if (query >= 0)
        {
            error = "O caminho não leva ?query. Os parâmetros de query chegam sozinhos e podem ser usados com {{query.nome}}.";
            return null;
        }

        var segments = text.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (text.Length > MaxLength || segments.Length > MaxSegments)
        {
            error = $"Caminho muito longo (até {MaxSegments} partes e {MaxLength} caracteres).";
            return null;
        }

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var normalized = new List<string>(segments.Length);
        foreach (var raw in segments)
        {
            var segment = raw.StartsWith('{') && raw.EndsWith('}') && raw.Length > 2 ? ":" + raw[1..^1] : raw;
            if (segment.StartsWith(':'))
            {
                var name = segment[1..];
                if (!ParamRegex().IsMatch(name))
                {
                    error = $"Parâmetro \"{raw}\": use letras, números e _ (ex.: :id, :usuario_id).";
                    return null;
                }
                if (!names.Add(name))
                {
                    error = $"O parâmetro :{name} aparece duas vezes.";
                    return null;
                }
                normalized.Add(":" + name);
            }
            else if (LiteralRegex().IsMatch(segment) && segment.Trim('.').Length > 0)
            {
                normalized.Add(segment);
            }
            else
            {
                error = $"\"{raw}\" tem caracteres não permitidos. Use letras, números, - _ . ~ (ex.: /usuarios/:id).";
                return null;
            }
        }

        return "/" + string.Join('/', normalized);
    }

    /// <summary>Forma usada para achar conflitos: parâmetros viram ":" ("/usuarios/:id" ≡ "/usuarios/:codigo").</summary>
    public static string Shape(string path) =>
        string.Join('/', path.Split('/').Select(s => s.StartsWith(':') ? ":" : s.ToLowerInvariant()));

    /// <summary>
    /// Compara um caminho recebido com o padrão. Devolve os parâmetros (null se não casar)
    /// e quantos segmentos literais casaram (o mais específico ganha: /usuarios/me antes de /usuarios/:id).
    /// </summary>
    public static Dictionary<string, string>? Match(string pattern, string requestPath, out int literalScore)
    {
        literalScore = 0;
        var expected = pattern.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var actual = requestPath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (expected.Length != actual.Length) return null;

        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < expected.Length; i++)
        {
            if (expected[i].StartsWith(':'))
            {
                values[expected[i][1..]] = Uri.UnescapeDataString(actual[i]);
            }
            else if (string.Equals(expected[i], actual[i], StringComparison.OrdinalIgnoreCase))
            {
                literalScore++;
            }
            else
            {
                return null;
            }
        }
        return values;
    }

    /// <summary>Exemplo de URL para testar: troca cada parâmetro por "1".</summary>
    public static string Example(string pattern) =>
        "/" + string.Join('/', pattern.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(s => s.StartsWith(':') ? "1" : s));

    public static IEnumerable<string> Parameters(string pattern) =>
        pattern.Split('/', StringSplitOptions.RemoveEmptyEntries).Where(s => s.StartsWith(':')).Select(s => s[1..]);

    [GeneratedRegex("^[A-Za-z_][A-Za-z0-9_]{0,39}$")]
    private static partial Regex ParamRegex();

    [GeneratedRegex(@"^[A-Za-z0-9\-_.~]{1,60}$")]
    private static partial Regex LiteralRegex();
}
