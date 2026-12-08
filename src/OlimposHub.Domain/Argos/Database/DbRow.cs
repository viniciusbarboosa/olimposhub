namespace OlimposHub.Domain.Argos.Database;

/// <summary>
/// Um registro (coleção "db_rows"). Values: Id do campo → valor já convertido
/// (string, double, bool ou DateTime em UTC). Campo vazio = ausente no dicionário.
/// </summary>
public sealed class DbRow
{
    public Guid Id { get; set; }
    public Guid TableId { get; set; }
    public Guid UserId { get; set; }
    public Dictionary<string, object?> Values { get; set; } = [];
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

/// <summary>Conexão = chave de acesso do Argos Database (coleção "db_connections"). Guarda só o hash.</summary>
public sealed class DatabaseConnection
{
    public const string KeyPrefix = "argosdb_";
    public const int VisiblePrefixLength = 14;
    public const int NameMaxLength = 60;

    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string Name { get; set; } = string.Empty;
    public DbAccess Access { get; set; }
    public string Prefix { get; set; } = string.Empty;
    public string Hash { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime? LastUsedAt { get; set; }
}
