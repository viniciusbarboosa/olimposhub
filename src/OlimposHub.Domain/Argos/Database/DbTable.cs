using System.Text.RegularExpressions;

namespace OlimposHub.Domain.Argos.Database;

/// <summary>
/// Uma tabela do Argos Database (coleção "db_tables"). Os campos ficam embutidos no documento;
/// os registros ficam em "db_rows", com os valores indexados pelo Id do campo (renomear não mexe nos dados).
/// </summary>
public sealed partial class DbTable
{
    public const int NameMaxLength = 40;
    public const int DescriptionMaxLength = 200;

    public Guid Id { get; set; }
    public Guid UserId { get; set; }

    /// <summary>Nome usado na API (ex.: "clientes"): minúsculas, números e "_".</summary>
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public List<DbColumn> Columns { get; set; } = [];

    /// <summary>Contador de registros (atualizado de forma atômica; garante o limite do plano).</summary>
    public int RowCount { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public DbColumn? FindColumn(string idOrName) =>
        Columns.FirstOrDefault(c => c.Id == idOrName) ??
        Columns.FirstOrDefault(c => string.Equals(c.Name, idOrName, StringComparison.OrdinalIgnoreCase));

    /// <summary>Regra de nome de tabela e de campo: começa com letra, depois letras minúsculas, números ou "_".</summary>
    public static bool IsValidName(string? name) => name is not null && NameRegex().IsMatch(name);

    /// <summary>Converte "Meus Clientes!" em "meus_clientes" (ajuda o usuário iniciante).</summary>
    public static string Slugify(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;
        var normalized = text.Trim().ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD);
        var chars = normalized
            .Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark)
            .Select(c => char.IsAsciiLetterOrDigit(c) ? c : '_')
            .ToArray();
        var slug = MultiUnderscore().Replace(new string(chars), "_").Trim('_');
        if (slug.Length > 0 && char.IsAsciiDigit(slug[0])) slug = "t_" + slug;
        return slug.Length > NameMaxLength ? slug[..NameMaxLength].TrimEnd('_') : slug;
    }

    [GeneratedRegex("^[a-z][a-z0-9_]{0,39}$")]
    private static partial Regex NameRegex();

    [GeneratedRegex("_+")]
    private static partial Regex MultiUnderscore();
}

/// <summary>Um campo da tabela. Id é fixo (ex.: "c_k3f9a2"); Name pode ser renomeado.</summary>
public sealed class DbColumn
{
    public const string ReservedId = "id";

    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public DbColumnType Type { get; set; }
    public bool Required { get; set; }

    public static string NewId() => "c_" + Guid.NewGuid().ToString("N")[..8];

    /// <summary>Nomes que conflitam com os campos automáticos do registro.</summary>
    public static bool IsReservedName(string name) => name is "id" or "created_at" or "updated_at";
}
