using OlimposHub.Domain.Argos.Database;

namespace OlimposHub.Application.Argos.Database;

public sealed record DbColumnDto(string Id, string Name, DbColumnType Type, bool Required);

public sealed record DbTableSummaryDto(
    Guid Id, string Name, string? Description, IReadOnlyList<DbColumnDto> Columns, int RowCount, DateTime UpdatedAt);

public sealed record DbTableDto(
    Guid Id, string Name, string? Description, IReadOnlyList<DbColumnDto> Columns, int RowCount, DateTime CreatedAt, DateTime UpdatedAt);

/// <summary>Registro para a tela. Values: Id do campo → valor (string, double, bool, DateTime).</summary>
public sealed record DbRowDto(Guid Id, IReadOnlyDictionary<string, object?> Values, DateTime CreatedAt, DateTime UpdatedAt);

public sealed record DbRowPageDto(IReadOnlyList<DbRowDto> Rows, int Total, int Offset, int Limit);

public sealed record DatabaseConnectionDto(Guid Id, string Name, DbAccess Access, string Prefix, DateTime CreatedAt, DateTime? LastUsedAt);

/// <summary>Conexão recém-criada: a chave completa só existe aqui, uma única vez.</summary>
public sealed record DatabaseConnectionWithKeyDto(DatabaseConnectionDto Connection, string PlainKey);

public sealed record DatabaseUsageDto(
    string PlanName, int Tables, int MaxTables, int MaxRowsPerTable, int MaxColumnsPerTable, int Connections, int MaxConnections)
{
    public bool CanCreateTable => Tables < MaxTables;
    public bool CanCreateConnection => Connections < MaxConnections;
}

/// <summary>Campo enviado pela tela ao criar/editar a tabela. Id null = campo novo.</summary>
public sealed record DbColumnInput(string? Id, string Name, DbColumnType Type, bool Required);

public sealed record CreateDbTableRequest(string Name, string? Description, IReadOnlyList<DbColumnInput> Columns);

/// <summary>Resultado das operações do banco (tela e API usam o mesmo).</summary>
public enum DbOpStatus { Ok, NotFound, Invalid, LimitReached, Forbidden }

public sealed record DbOpResult<T>(DbOpStatus Status, T? Value = default, string? Error = null)
{
    public bool Ok => Status == DbOpStatus.Ok;
    public static DbOpResult<T> Success(T value) => new(DbOpStatus.Ok, value);
    public static DbOpResult<T> Fail(DbOpStatus status, string error) => new(status, default, error);
}

/// <summary>Contexto da chave usada na API.</summary>
public sealed record DbApiContext(Guid ConnectionId, Guid UserId, DbAccess Access);
