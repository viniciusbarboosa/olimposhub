using System.Text.Json;

namespace OlimposHub.Application.Argos.Database;

/// <summary>
/// Argos Database pela API REST (código do usuário, com a chave da conexão).
/// Registros saem como dicionário { id, campo: valor, ..., created_at, updated_at } usando os NOMES dos campos.
/// </summary>
public interface IDatabaseApiService
{
    Task<DbApiContext?> AuthenticateAsync(string plainKey, CancellationToken ct = default);

    Task<IReadOnlyList<DbTableDto>> ListTablesAsync(DbApiContext context, CancellationToken ct = default);
    Task<DbOpResult<ApiRowPage>> ListRowsAsync(DbApiContext context, string table, int offset, int limit, CancellationToken ct = default);
    Task<DbOpResult<IDictionary<string, object?>>> GetRowAsync(DbApiContext context, string table, Guid rowId, CancellationToken ct = default);
    Task<DbOpResult<IDictionary<string, object?>>> InsertRowAsync(DbApiContext context, string table, JsonElement body, CancellationToken ct = default);
    Task<DbOpResult<IDictionary<string, object?>>> UpdateRowAsync(DbApiContext context, string table, Guid rowId, JsonElement body, CancellationToken ct = default);
    Task<DbOpResult<bool>> DeleteRowAsync(DbApiContext context, string table, Guid rowId, CancellationToken ct = default);
}

public sealed record ApiRowPage(int Total, int Offset, int Limit, IReadOnlyList<IDictionary<string, object?>> Rows);
