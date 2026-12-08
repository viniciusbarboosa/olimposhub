namespace OlimposHub.Application.Argos.Database;

/// <summary>Argos Database pela tela (área logada). Tudo filtrado pelo dono (userId).</summary>
public interface IArgosDatabaseService
{
    Task<DatabaseUsageDto> GetUsageAsync(Guid userId, CancellationToken ct = default);

    // Tabelas e campos
    Task<IReadOnlyList<DbTableSummaryDto>> ListTablesAsync(Guid userId, CancellationToken ct = default);
    Task<DbTableDto?> GetTableAsync(Guid userId, Guid tableId, CancellationToken ct = default);
    Task<DbOpResult<DbTableDto>> CreateTableAsync(Guid userId, CreateDbTableRequest request, CancellationToken ct = default);
    Task<DbOpResult<DbTableDto>> UpdateTableAsync(Guid userId, Guid tableId, string name, string? description, CancellationToken ct = default);
    Task<bool> DeleteTableAsync(Guid userId, Guid tableId, CancellationToken ct = default);

    /// <summary>Cria (Id null) ou altera um campo. Trocar o tipo converte os valores; os incompatíveis ficam vazios.</summary>
    Task<DbOpResult<DbColumnChange>> SaveColumnAsync(Guid userId, Guid tableId, DbColumnInput column, CancellationToken ct = default);
    Task<DbOpResult<DbTableDto>> DeleteColumnAsync(Guid userId, Guid tableId, string columnId, CancellationToken ct = default);

    // Registros (valores como texto dos inputs, por Id do campo)
    Task<DbRowPageDto> ListRowsAsync(Guid userId, Guid tableId, int offset, int limit, CancellationToken ct = default);
    Task<DbOpResult<DbRowDto>> InsertRowAsync(Guid userId, Guid tableId, IReadOnlyDictionary<string, string?> values, CancellationToken ct = default);
    Task<DbOpResult<DbRowDto>> UpdateRowAsync(Guid userId, Guid tableId, Guid rowId, IReadOnlyDictionary<string, string?> values, CancellationToken ct = default);
    Task<bool> DeleteRowAsync(Guid userId, Guid tableId, Guid rowId, CancellationToken ct = default);

    /// <summary>Insere vários registros de uma vez (reserva as vagas do plano de forma atômica: ou entram todos, ou nenhum).</summary>
    Task<DbOpResult<int>> InsertRowsAsync(Guid userId, Guid tableId, IReadOnlyList<IReadOnlyDictionary<string, string?>> rows, CancellationToken ct = default);

    /// <summary>Apaga todos os registros da tabela (mantém a estrutura). Devolve quantos foram apagados.</summary>
    Task<int> ClearRowsAsync(Guid userId, Guid tableId, CancellationToken ct = default);

    // Exportação (tableId null = todas as tabelas do usuário)
    Task<IReadOnlyList<DbTableExport>> GetExportDataAsync(Guid userId, Guid? tableId, CancellationToken ct = default);

    // Conexões
    Task<IReadOnlyList<DatabaseConnectionDto>> ListConnectionsAsync(Guid userId, CancellationToken ct = default);
    Task<DbOpResult<DatabaseConnectionWithKeyDto>> CreateConnectionAsync(Guid userId, string name, Domain.Argos.Database.DbAccess access, CancellationToken ct = default);
    Task<bool> DeleteConnectionAsync(Guid userId, Guid connectionId, CancellationToken ct = default);
}

/// <summary>Resultado de salvar um campo: a tabela atualizada e quantos valores foram apagados na conversão de tipo.</summary>
public sealed record DbColumnChange(DbTableDto Table, int ClearedValues);
