using System.Text.Json;
using MongoDB.Driver;
using OlimposHub.Application.Argos.Database;
using OlimposHub.Application.Plans;
using OlimposHub.Domain.Argos.Database;
using OlimposHub.Infrastructure.Mongo;

namespace OlimposHub.Infrastructure.Argos.Database;

/// <summary>
/// Argos Database: mini banco de dados para iniciantes, guardado no MongoDB.
/// Atende a tela (IArgosDatabaseService, por userId) e a API (IDatabaseApiService, pela chave da conexão),
/// com as mesmas regras de validação e de limite do plano.
/// </summary>
public sealed class ArgosDatabaseService(ArgosMongoContext mongo, IPlanService plans)
    : IArgosDatabaseService, IDatabaseApiService
{
    private const int MaxPageSize = 100;

    // =====================================================================
    // Uso do plano
    // =====================================================================

    public async Task<DatabaseUsageDto> GetUsageAsync(Guid userId, CancellationToken ct = default)
    {
        var limits = await plans.GetLimitsAsync(userId, ct);
        var tables = (int)await mongo.DbTables.CountDocumentsAsync(t => t.UserId == userId, cancellationToken: ct);
        var connections = (int)await mongo.DbConnections.CountDocumentsAsync(c => c.UserId == userId, cancellationToken: ct);
        return new DatabaseUsageDto(limits.Name, tables, limits.MaxDbTables, limits.MaxDbRowsPerTable,
            limits.MaxDbColumnsPerTable, connections, limits.MaxDbConnections);
    }

    // =====================================================================
    // Tabelas e campos (tela)
    // =====================================================================

    public async Task<IReadOnlyList<DbTableSummaryDto>> ListTablesAsync(Guid userId, CancellationToken ct = default)
    {
        var tables = await mongo.DbTables.Find(t => t.UserId == userId).SortBy(t => t.CreatedAt).ToListAsync(ct);
        return tables.Select(t => new DbTableSummaryDto(t.Id, t.Name, t.Description, ToDtos(t.Columns), t.RowCount, t.UpdatedAt)).ToList();
    }

    public async Task<DbTableDto?> GetTableAsync(Guid userId, Guid tableId, CancellationToken ct = default)
    {
        var table = await FindTableAsync(userId, tableId, ct);
        return table is null ? null : ToDto(table);
    }

    public async Task<DbOpResult<DbTableDto>> CreateTableAsync(Guid userId, CreateDbTableRequest request, CancellationToken ct = default)
    {
        var limits = await plans.GetLimitsAsync(userId, ct);
        var count = await mongo.DbTables.CountDocumentsAsync(t => t.UserId == userId, cancellationToken: ct);
        if (count >= limits.MaxDbTables)
            return DbOpResult<DbTableDto>.Fail(DbOpStatus.LimitReached,
                $"O plano {limits.Name} permite {limits.MaxDbTables} tabelas. Apague uma para criar outra.");

        var name = request.Name?.Trim() ?? string.Empty;
        if (ValidateTableInfo(name, request.Description) is { } infoError)
            return DbOpResult<DbTableDto>.Fail(DbOpStatus.Invalid, infoError);

        if (request.Columns.Count == 0)
            return DbOpResult<DbTableDto>.Fail(DbOpStatus.Invalid, "Adicione pelo menos um campo.");
        if (request.Columns.Count > limits.MaxDbColumnsPerTable)
            return DbOpResult<DbTableDto>.Fail(DbOpStatus.LimitReached, $"Máximo de {limits.MaxDbColumnsPerTable} campos por tabela.");

        var columns = new List<DbColumn>();
        foreach (var input in request.Columns)
        {
            var column = new DbColumn { Id = DbColumn.NewId(), Name = input.Name.Trim(), Type = input.Type, Required = input.Required };
            if (ValidateColumnName(column.Name, columns, null) is { } columnError)
                return DbOpResult<DbTableDto>.Fail(DbOpStatus.Invalid, columnError);
            columns.Add(column);
        }

        var now = DateTime.UtcNow;
        var table = new DbTable
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Name = name,
            Description = Clean(request.Description),
            Columns = columns,
            CreatedAt = now,
            UpdatedAt = now,
        };

        try
        {
            await mongo.DbTables.InsertOneAsync(table, cancellationToken: ct);
        }
        catch (MongoWriteException ex) when (ex.WriteError?.Category == ServerErrorCategory.DuplicateKey)
        {
            return DbOpResult<DbTableDto>.Fail(DbOpStatus.Invalid, $"Você já tem uma tabela chamada \"{name}\".");
        }
        return DbOpResult<DbTableDto>.Success(ToDto(table));
    }

    public async Task<DbOpResult<DbTableDto>> UpdateTableAsync(Guid userId, Guid tableId, string name, string? description, CancellationToken ct = default)
    {
        name = name?.Trim() ?? string.Empty;
        if (ValidateTableInfo(name, description) is { } error)
            return DbOpResult<DbTableDto>.Fail(DbOpStatus.Invalid, error);

        try
        {
            var updated = await mongo.DbTables.FindOneAndUpdateAsync(
                t => t.Id == tableId && t.UserId == userId,
                Builders<DbTable>.Update
                    .Set(t => t.Name, name)
                    .Set(t => t.Description, Clean(description))
                    .Set(t => t.UpdatedAt, DateTime.UtcNow),
                new FindOneAndUpdateOptions<DbTable> { ReturnDocument = ReturnDocument.After }, ct);

            return updated is null
                ? DbOpResult<DbTableDto>.Fail(DbOpStatus.NotFound, "Tabela não encontrada.")
                : DbOpResult<DbTableDto>.Success(ToDto(updated));
        }
        catch (MongoCommandException ex) when (ex.Code == 11000)
        {
            return DbOpResult<DbTableDto>.Fail(DbOpStatus.Invalid, $"Você já tem uma tabela chamada \"{name}\".");
        }
    }

    public async Task<bool> DeleteTableAsync(Guid userId, Guid tableId, CancellationToken ct = default)
    {
        var deleted = await mongo.DbTables.DeleteOneAsync(t => t.Id == tableId && t.UserId == userId, ct);
        if (deleted.DeletedCount == 0) return false;
        await mongo.DbRows.DeleteManyAsync(r => r.TableId == tableId && r.UserId == userId, ct);
        return true;
    }

    public async Task<DbOpResult<DbColumnChange>> SaveColumnAsync(Guid userId, Guid tableId, DbColumnInput input, CancellationToken ct = default)
    {
        var table = await FindTableAsync(userId, tableId, ct);
        if (table is null) return DbOpResult<DbColumnChange>.Fail(DbOpStatus.NotFound, "Tabela não encontrada.");

        var name = input.Name?.Trim() ?? string.Empty;
        if (ValidateColumnName(name, table.Columns, input.Id) is { } error)
            return DbOpResult<DbColumnChange>.Fail(DbOpStatus.Invalid, error);

        var now = DateTime.UtcNow;
        var cleared = 0;

        if (input.Id is null)
        {
            var limits = await plans.GetLimitsAsync(userId, ct);
            if (table.Columns.Count >= limits.MaxDbColumnsPerTable)
                return DbOpResult<DbColumnChange>.Fail(DbOpStatus.LimitReached, $"Máximo de {limits.MaxDbColumnsPerTable} campos por tabela.");

            table.Columns.Add(new DbColumn { Id = DbColumn.NewId(), Name = name, Type = input.Type, Required = input.Required });
        }
        else
        {
            var column = table.Columns.FirstOrDefault(c => c.Id == input.Id);
            if (column is null) return DbOpResult<DbColumnChange>.Fail(DbOpStatus.NotFound, "Campo não encontrado.");

            if (column.Type != input.Type)
                cleared = await ConvertColumnValuesAsync(table, column.Id, input.Type, ct);

            column.Name = name;
            column.Type = input.Type;
            column.Required = input.Required;
        }

        await mongo.DbTables.UpdateOneAsync(t => t.Id == table.Id,
            Builders<DbTable>.Update.Set(t => t.Columns, table.Columns).Set(t => t.UpdatedAt, now), cancellationToken: ct);
        table.UpdatedAt = now;
        return DbOpResult<DbColumnChange>.Success(new DbColumnChange(ToDto(table), cleared));
    }

    public async Task<DbOpResult<DbTableDto>> DeleteColumnAsync(Guid userId, Guid tableId, string columnId, CancellationToken ct = default)
    {
        var table = await FindTableAsync(userId, tableId, ct);
        if (table is null) return DbOpResult<DbTableDto>.Fail(DbOpStatus.NotFound, "Tabela não encontrada.");
        if (table.Columns.RemoveAll(c => c.Id == columnId) == 0)
            return DbOpResult<DbTableDto>.Fail(DbOpStatus.NotFound, "Campo não encontrado.");
        if (table.Columns.Count == 0)
            return DbOpResult<DbTableDto>.Fail(DbOpStatus.Invalid, "A tabela precisa ter pelo menos um campo.");

        var now = DateTime.UtcNow;
        await mongo.DbTables.UpdateOneAsync(t => t.Id == table.Id,
            Builders<DbTable>.Update.Set(t => t.Columns, table.Columns).Set(t => t.UpdatedAt, now), cancellationToken: ct);
        // Apaga o valor desse campo em todos os registros.
        await mongo.DbRows.UpdateManyAsync(r => r.TableId == table.Id,
            Builders<DbRow>.Update.Unset(ValuePath(columnId)), cancellationToken: ct);

        table.UpdatedAt = now;
        return DbOpResult<DbTableDto>.Success(ToDto(table));
    }

    // =====================================================================
    // Registros (tela)
    // =====================================================================

    public async Task<DbRowPageDto> ListRowsAsync(Guid userId, Guid tableId, int offset, int limit, CancellationToken ct = default)
    {
        (offset, limit) = ClampPage(offset, limit);
        var filter = Builders<DbRow>.Filter.Where(r => r.TableId == tableId && r.UserId == userId);
        var total = (int)await mongo.DbRows.CountDocumentsAsync(filter, cancellationToken: ct);
        var rows = await mongo.DbRows.Find(filter).SortBy(r => r.CreatedAt).ThenBy(r => r.Id).Skip(offset).Limit(limit).ToListAsync(ct);
        return new DbRowPageDto(rows.Select(ToDto).ToList(), total, offset, limit);
    }

    public async Task<DbOpResult<DbRowDto>> InsertRowAsync(Guid userId, Guid tableId, IReadOnlyDictionary<string, string?> values, CancellationToken ct = default)
    {
        var table = await FindTableAsync(userId, tableId, ct);
        if (table is null) return DbOpResult<DbRowDto>.Fail(DbOpStatus.NotFound, "Tabela não encontrada.");

        var (converted, error) = ConvertFromText(table, values, partial: false);
        if (error is not null) return DbOpResult<DbRowDto>.Fail(DbOpStatus.Invalid, error);

        var result = await InsertAsync(table, converted, ct);
        return result.Ok ? DbOpResult<DbRowDto>.Success(ToDto(result.Value!)) : DbOpResult<DbRowDto>.Fail(result.Status, result.Error!);
    }

    public async Task<DbOpResult<DbRowDto>> UpdateRowAsync(Guid userId, Guid tableId, Guid rowId, IReadOnlyDictionary<string, string?> values, CancellationToken ct = default)
    {
        var table = await FindTableAsync(userId, tableId, ct);
        if (table is null) return DbOpResult<DbRowDto>.Fail(DbOpStatus.NotFound, "Tabela não encontrada.");

        var (converted, error) = ConvertFromText(table, values, partial: true);
        if (error is not null) return DbOpResult<DbRowDto>.Fail(DbOpStatus.Invalid, error);

        var result = await UpdateAsync(table, rowId, converted, ct);
        return result.Ok ? DbOpResult<DbRowDto>.Success(ToDto(result.Value!)) : DbOpResult<DbRowDto>.Fail(result.Status, result.Error!);
    }

    public async Task<DbOpResult<int>> InsertRowsAsync(Guid userId, Guid tableId, IReadOnlyList<IReadOnlyDictionary<string, string?>> rows, CancellationToken ct = default)
    {
        var table = await FindTableAsync(userId, tableId, ct);
        if (table is null) return DbOpResult<int>.Fail(DbOpStatus.NotFound, "Tabela não encontrada.");
        if (rows.Count == 0) return DbOpResult<int>.Success(0);

        var converted = new List<Dictionary<string, object?>>(rows.Count);
        for (var i = 0; i < rows.Count; i++)
        {
            var (values, error) = ConvertFromText(table, rows[i], partial: false);
            if (error is not null) return DbOpResult<int>.Fail(DbOpStatus.Invalid, $"Registro {i + 1}: {error}");
            converted.Add(values);
        }

        // Reserva todas as vagas de uma vez: só incrementa se ainda couberem N registros.
        var limits = await plans.GetLimitsAsync(userId, ct);
        var now = DateTime.UtcNow;
        var count = converted.Count;
        var reserved = await mongo.DbTables.UpdateOneAsync(
            t => t.Id == table.Id && t.RowCount <= limits.MaxDbRowsPerTable - count,
            Builders<DbTable>.Update.Inc(t => t.RowCount, count).Set(t => t.UpdatedAt, now), cancellationToken: ct);
        if (reserved.ModifiedCount == 0)
            return DbOpResult<int>.Fail(DbOpStatus.LimitReached,
                $"Não cabem {count} registros: o plano {limits.Name} permite {limits.MaxDbRowsPerTable} por tabela.");

        // CreatedAt crescente (1 ms entre eles) mantém a ordem de inserção na listagem.
        var documents = converted.Select((values, i) => new DbRow
        {
            Id = Guid.NewGuid(),
            TableId = table.Id,
            UserId = userId,
            Values = values.Where(v => v.Value is not null).ToDictionary(),
            CreatedAt = now.AddMilliseconds(i),
            UpdatedAt = now.AddMilliseconds(i),
        }).ToList();
        try
        {
            await mongo.DbRows.InsertManyAsync(documents, cancellationToken: ct);
        }
        catch
        {
            await mongo.DbTables.UpdateOneAsync(t => t.Id == table.Id, Builders<DbTable>.Update.Inc(t => t.RowCount, -count), cancellationToken: CancellationToken.None);
            throw;
        }
        return DbOpResult<int>.Success(count);
    }

    public async Task<int> ClearRowsAsync(Guid userId, Guid tableId, CancellationToken ct = default)
    {
        var table = await FindTableAsync(userId, tableId, ct);
        if (table is null) return 0;
        var deleted = (int)(await mongo.DbRows.DeleteManyAsync(r => r.TableId == tableId && r.UserId == userId, ct)).DeletedCount;
        if (deleted > 0)
            await mongo.DbTables.UpdateOneAsync(t => t.Id == tableId,
                Builders<DbTable>.Update.Inc(t => t.RowCount, -deleted).Set(t => t.UpdatedAt, DateTime.UtcNow), cancellationToken: CancellationToken.None);
        return deleted;
    }

    public async Task<IReadOnlyList<DbTableExport>> GetExportDataAsync(Guid userId, Guid? tableId, CancellationToken ct = default)
    {
        var tableFilter = Builders<DbTable>.Filter.Eq(t => t.UserId, userId);
        if (tableId is { } id) tableFilter &= Builders<DbTable>.Filter.Eq(t => t.Id, id);
        var tables = await mongo.DbTables.Find(tableFilter).SortBy(t => t.CreatedAt).ToListAsync(ct);
        if (tables.Count == 0) return [];

        var ids = tables.Select(t => t.Id).ToList();
        var rows = await mongo.DbRows.Find(r => r.UserId == userId && ids.Contains(r.TableId))
            .SortBy(r => r.CreatedAt).ThenBy(r => r.Id).ToListAsync(ct);
        var byTable = rows.ToLookup(r => r.TableId);
        return tables.Select(t => new DbTableExport(ToDto(t), byTable[t.Id].Select(ToDto).ToList())).ToList();
    }

    public async Task<bool> DeleteRowAsync(Guid userId, Guid tableId, Guid rowId, CancellationToken ct = default)
    {
        var table = await FindTableAsync(userId, tableId, ct);
        return table is not null && await DeleteAsync(table, rowId, ct);
    }

    // =====================================================================
    // Conexões (tela)
    // =====================================================================

    public async Task<IReadOnlyList<DatabaseConnectionDto>> ListConnectionsAsync(Guid userId, CancellationToken ct = default)
    {
        var connections = await mongo.DbConnections.Find(c => c.UserId == userId).SortBy(c => c.CreatedAt).ToListAsync(ct);
        return connections.Select(ToDto).ToList();
    }

    public async Task<DbOpResult<DatabaseConnectionWithKeyDto>> CreateConnectionAsync(Guid userId, string name, DbAccess access, CancellationToken ct = default)
    {
        name = name?.Trim() ?? string.Empty;
        if (name.Length is 0 or > DatabaseConnection.NameMaxLength)
            return DbOpResult<DatabaseConnectionWithKeyDto>.Fail(DbOpStatus.Invalid, $"Dê um nome à conexão (até {DatabaseConnection.NameMaxLength} caracteres).");

        var limits = await plans.GetLimitsAsync(userId, ct);
        var count = await mongo.DbConnections.CountDocumentsAsync(c => c.UserId == userId, cancellationToken: ct);
        if (count >= limits.MaxDbConnections)
            return DbOpResult<DatabaseConnectionWithKeyDto>.Fail(DbOpStatus.LimitReached,
                $"O plano {limits.Name} permite {limits.MaxDbConnections} conexões. Revogue uma para criar outra.");

        var (plain, prefix, hash) = ApiKeyGenerator.Generate(DatabaseConnection.KeyPrefix, DatabaseConnection.VisiblePrefixLength);
        var connection = new DatabaseConnection
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Name = name,
            Access = access,
            Prefix = prefix,
            Hash = hash,
            CreatedAt = DateTime.UtcNow,
        };
        await mongo.DbConnections.InsertOneAsync(connection, cancellationToken: ct);
        return DbOpResult<DatabaseConnectionWithKeyDto>.Success(new DatabaseConnectionWithKeyDto(ToDto(connection), plain));
    }

    public async Task<bool> DeleteConnectionAsync(Guid userId, Guid connectionId, CancellationToken ct = default) =>
        (await mongo.DbConnections.DeleteOneAsync(c => c.Id == connectionId && c.UserId == userId, ct)).DeletedCount > 0;

    // =====================================================================
    // API (chave da conexão)
    // =====================================================================

    public async Task<DbApiContext?> AuthenticateAsync(string plainKey, CancellationToken ct = default)
    {
        if (plainKey is not { Length: > 20 and < 100 } || !plainKey.StartsWith(DatabaseConnection.KeyPrefix, StringComparison.Ordinal))
            return null;

        var hash = ApiKeyGenerator.ComputeHash(plainKey);
        var connection = await mongo.DbConnections.Find(c => c.Hash == hash).FirstOrDefaultAsync(ct);
        if (connection is null) return null;

        // Atualiza "último uso" no máximo uma vez por minuto (evita uma escrita a cada chamada).
        var now = DateTime.UtcNow;
        if (connection.LastUsedAt is null || now - connection.LastUsedAt > TimeSpan.FromMinutes(1))
            await mongo.DbConnections.UpdateOneAsync(c => c.Id == connection.Id,
                Builders<DatabaseConnection>.Update.Set(c => c.LastUsedAt, now), cancellationToken: ct);

        return new DbApiContext(connection.Id, connection.UserId, connection.Access);
    }

    public async Task<IReadOnlyList<DbTableDto>> ListTablesAsync(DbApiContext context, CancellationToken ct = default)
    {
        var tables = await mongo.DbTables.Find(t => t.UserId == context.UserId).SortBy(t => t.CreatedAt).ToListAsync(ct);
        return tables.Select(ToDto).ToList();
    }

    public async Task<DbOpResult<ApiRowPage>> ListRowsAsync(DbApiContext context, string table, int offset, int limit, CancellationToken ct = default)
    {
        var dbTable = await FindTableByNameAsync(context.UserId, table, ct);
        if (dbTable is null) return TableNotFound<ApiRowPage>(table);

        var page = await ListRowsAsync(context.UserId, dbTable.Id, offset, limit, ct);
        var rows = page.Rows.Select(r => ToApiRow(dbTable, r.Id, r.Values, r.CreatedAt, r.UpdatedAt)).ToList();
        return DbOpResult<ApiRowPage>.Success(new ApiRowPage(page.Total, page.Offset, page.Limit, rows));
    }

    public async Task<DbOpResult<IDictionary<string, object?>>> GetRowAsync(DbApiContext context, string table, Guid rowId, CancellationToken ct = default)
    {
        var dbTable = await FindTableByNameAsync(context.UserId, table, ct);
        if (dbTable is null) return TableNotFound<IDictionary<string, object?>>(table);

        var row = await mongo.DbRows.Find(r => r.Id == rowId && r.TableId == dbTable.Id).FirstOrDefaultAsync(ct);
        return row is null
            ? DbOpResult<IDictionary<string, object?>>.Fail(DbOpStatus.NotFound, "Registro não encontrado.")
            : DbOpResult<IDictionary<string, object?>>.Success(ToApiRow(dbTable, row));
    }

    public async Task<DbOpResult<IDictionary<string, object?>>> InsertRowAsync(DbApiContext context, string table, JsonElement body, CancellationToken ct = default)
    {
        if (context.Access != DbAccess.ReadWrite) return ReadOnly<IDictionary<string, object?>>();
        var dbTable = await FindTableByNameAsync(context.UserId, table, ct);
        if (dbTable is null) return TableNotFound<IDictionary<string, object?>>(table);

        var (values, error) = ConvertFromJson(dbTable, body, partial: false);
        if (error is not null) return DbOpResult<IDictionary<string, object?>>.Fail(DbOpStatus.Invalid, error);

        var result = await InsertAsync(dbTable, values, ct);
        return result.Ok
            ? DbOpResult<IDictionary<string, object?>>.Success(ToApiRow(dbTable, result.Value!))
            : DbOpResult<IDictionary<string, object?>>.Fail(result.Status, result.Error!);
    }

    public async Task<DbOpResult<IDictionary<string, object?>>> UpdateRowAsync(DbApiContext context, string table, Guid rowId, JsonElement body, CancellationToken ct = default)
    {
        if (context.Access != DbAccess.ReadWrite) return ReadOnly<IDictionary<string, object?>>();
        var dbTable = await FindTableByNameAsync(context.UserId, table, ct);
        if (dbTable is null) return TableNotFound<IDictionary<string, object?>>(table);

        var (values, error) = ConvertFromJson(dbTable, body, partial: true);
        if (error is not null) return DbOpResult<IDictionary<string, object?>>.Fail(DbOpStatus.Invalid, error);

        var result = await UpdateAsync(dbTable, rowId, values, ct);
        return result.Ok
            ? DbOpResult<IDictionary<string, object?>>.Success(ToApiRow(dbTable, result.Value!))
            : DbOpResult<IDictionary<string, object?>>.Fail(result.Status, result.Error!);
    }

    public async Task<DbOpResult<bool>> DeleteRowAsync(DbApiContext context, string table, Guid rowId, CancellationToken ct = default)
    {
        if (context.Access != DbAccess.ReadWrite) return ReadOnly<bool>();
        var dbTable = await FindTableByNameAsync(context.UserId, table, ct);
        if (dbTable is null) return TableNotFound<bool>(table);

        return await DeleteAsync(dbTable, rowId, ct)
            ? DbOpResult<bool>.Success(true)
            : DbOpResult<bool>.Fail(DbOpStatus.NotFound, "Registro não encontrado.");
    }

    // =====================================================================
    // Núcleo compartilhado (tela + API)
    // =====================================================================

    /// <summary>
    /// Insere respeitando o limite de registros do plano. Reserva uma vaga de forma atômica no contador
    /// da tabela (só incrementa se RowCount &lt; limite); se a inserção falhar, devolve a vaga.
    /// </summary>
    private async Task<DbOpResult<DbRow>> InsertAsync(DbTable table, Dictionary<string, object?> values, CancellationToken ct)
    {
        var limits = await plans.GetLimitsAsync(table.UserId, ct);
        var now = DateTime.UtcNow;

        var reserved = await mongo.DbTables.UpdateOneAsync(
            t => t.Id == table.Id && t.RowCount < limits.MaxDbRowsPerTable,
            Builders<DbTable>.Update.Inc(t => t.RowCount, 1).Set(t => t.UpdatedAt, now), cancellationToken: ct);
        if (reserved.ModifiedCount == 0)
            return DbOpResult<DbRow>.Fail(DbOpStatus.LimitReached,
                $"Tabela cheia: o plano {limits.Name} permite {limits.MaxDbRowsPerTable} registros por tabela.");

        var row = new DbRow
        {
            Id = Guid.NewGuid(),
            TableId = table.Id,
            UserId = table.UserId,
            Values = values.Where(v => v.Value is not null).ToDictionary(),
            CreatedAt = now,
            UpdatedAt = now,
        };
        try
        {
            await mongo.DbRows.InsertOneAsync(row, cancellationToken: ct);
        }
        catch
        {
            await mongo.DbTables.UpdateOneAsync(t => t.Id == table.Id, Builders<DbTable>.Update.Inc(t => t.RowCount, -1), cancellationToken: CancellationToken.None);
            throw;
        }
        return DbOpResult<DbRow>.Success(row);
    }

    /// <summary>Atualiza só os campos enviados (valor null = apagar o valor do campo).</summary>
    private async Task<DbOpResult<DbRow>> UpdateAsync(DbTable table, Guid rowId, Dictionary<string, object?> values, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var updates = new List<UpdateDefinition<DbRow>> { Builders<DbRow>.Update.Set(r => r.UpdatedAt, now) };
        foreach (var (columnId, value) in values)
            updates.Add(value is null
                ? Builders<DbRow>.Update.Unset(ValuePath(columnId))
                : Builders<DbRow>.Update.Set(ValuePath(columnId), value));

        var row = await mongo.DbRows.FindOneAndUpdateAsync(
            r => r.Id == rowId && r.TableId == table.Id,
            Builders<DbRow>.Update.Combine(updates),
            new FindOneAndUpdateOptions<DbRow> { ReturnDocument = ReturnDocument.After }, ct);
        if (row is null) return DbOpResult<DbRow>.Fail(DbOpStatus.NotFound, "Registro não encontrado.");

        await mongo.DbTables.UpdateOneAsync(t => t.Id == table.Id, Builders<DbTable>.Update.Set(t => t.UpdatedAt, now), cancellationToken: ct);
        return DbOpResult<DbRow>.Success(row);
    }

    private async Task<bool> DeleteAsync(DbTable table, Guid rowId, CancellationToken ct)
    {
        var deleted = await mongo.DbRows.DeleteOneAsync(r => r.Id == rowId && r.TableId == table.Id, ct);
        if (deleted.DeletedCount == 0) return false;
        await mongo.DbTables.UpdateOneAsync(t => t.Id == table.Id,
            Builders<DbTable>.Update.Inc(t => t.RowCount, -1).Set(t => t.UpdatedAt, DateTime.UtcNow), cancellationToken: ct);
        return true;
    }

    /// <summary>Troca de tipo: converte cada valor existente; o que não converte fica vazio. Devolve quantos foram apagados.</summary>
    private async Task<int> ConvertColumnValuesAsync(DbTable table, string columnId, DbColumnType newType, CancellationToken ct)
    {
        var target = new DbColumn { Id = columnId, Name = "valor", Type = newType };
        var rows = await mongo.DbRows.Find(Builders<DbRow>.Filter.Eq(r => r.TableId, table.Id) & Builders<DbRow>.Filter.Exists(ValuePath(columnId)))
            .ToListAsync(ct);

        var writes = new List<WriteModel<DbRow>>();
        var cleared = 0;
        foreach (var row in rows)
        {
            var converted = DbValues.FromText(target, DbValues.ToText(row.Values.GetValueOrDefault(columnId)));
            UpdateDefinition<DbRow> update;
            if (converted is { Ok: true, Value: not null })
                update = Builders<DbRow>.Update.Set(ValuePath(columnId), converted.Value);
            else
            {
                update = Builders<DbRow>.Update.Unset(ValuePath(columnId));
                cleared++;
            }
            writes.Add(new UpdateOneModel<DbRow>(Builders<DbRow>.Filter.Eq(r => r.Id, row.Id), update));
        }
        if (writes.Count > 0) await mongo.DbRows.BulkWriteAsync(writes, cancellationToken: ct);
        return cleared;
    }

    /// <summary>Valores da tela: chave = Id do campo, valor = texto do input.</summary>
    private static (Dictionary<string, object?> Values, string? Error) ConvertFromText(DbTable table, IReadOnlyDictionary<string, string?> input, bool partial)
    {
        var values = new Dictionary<string, object?>();
        var errors = new List<string>();
        foreach (var column in table.Columns)
        {
            if (!input.TryGetValue(column.Id, out var text))
            {
                if (!partial && column.Required) errors.Add($"{column.Name}: obrigatório");
                continue;
            }
            var result = DbValues.FromText(column, text);
            if (result.Ok) values[column.Id] = result.Value;
            else errors.Add(result.Error!);
        }
        return (values, errors.Count == 0 ? null : string.Join("; ", errors));
    }

    /// <summary>Valores da API: objeto JSON com os NOMES dos campos.</summary>
    private static (Dictionary<string, object?> Values, string? Error) ConvertFromJson(DbTable table, JsonElement body, bool partial)
    {
        if (body.ValueKind != JsonValueKind.Object)
            return ([], "Envie um objeto JSON, ex.: {\"nome\": \"Ana\"}.");

        var values = new Dictionary<string, object?>();
        var errors = new List<string>();
        var seen = new HashSet<string>();

        foreach (var property in body.EnumerateObject())
        {
            if (DbColumn.IsReservedName(property.Name)) continue; // id/created_at/updated_at são automáticos
            var column = table.Columns.FirstOrDefault(c => string.Equals(c.Name, property.Name, StringComparison.OrdinalIgnoreCase));
            if (column is null)
            {
                errors.Add($"{property.Name}: campo não existe na tabela {table.Name}");
                continue;
            }
            seen.Add(column.Id);
            var result = DbValues.FromJson(column, property.Value);
            if (result.Ok) values[column.Id] = result.Value;
            else errors.Add(result.Error!);
        }

        if (!partial)
            errors.AddRange(table.Columns.Where(c => c.Required && !seen.Contains(c.Id)).Select(c => $"{c.Name}: obrigatório"));

        return (values, errors.Count == 0 ? null : string.Join("; ", errors));
    }

    // =====================================================================
    // Auxiliares
    // =====================================================================

    private Task<DbTable?> FindTableAsync(Guid userId, Guid tableId, CancellationToken ct) =>
        mongo.DbTables.Find(t => t.Id == tableId && t.UserId == userId).FirstOrDefaultAsync(ct)!;

    private Task<DbTable?> FindTableByNameAsync(Guid userId, string name, CancellationToken ct)
    {
        var normalized = name.Trim().ToLowerInvariant();
        return mongo.DbTables.Find(t => t.UserId == userId && t.Name == normalized).FirstOrDefaultAsync(ct)!;
    }

    private static string? ValidateTableInfo(string name, string? description)
    {
        if (!DbTable.IsValidName(name))
            return "Nome da tabela: comece com letra e use só letras minúsculas, números e _ (até 40). Ex.: clientes, pedidos_2026.";
        if (description?.Trim().Length > DbTable.DescriptionMaxLength)
            return $"Descrição: máximo de {DbTable.DescriptionMaxLength} caracteres.";
        return null;
    }

    private static string? ValidateColumnName(string name, IEnumerable<DbColumn> existing, string? ignoreId)
    {
        if (!DbTable.IsValidName(name))
            return $"Campo \"{name}\": comece com letra e use só letras minúsculas, números e _ (ex.: nome, data_nascimento).";
        if (DbColumn.IsReservedName(name))
            return $"\"{name}\" é um campo automático. Escolha outro nome.";
        if (existing.Any(c => c.Id != ignoreId && string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)))
            return $"Já existe um campo chamado \"{name}\".";
        return null;
    }

    private static (int Offset, int Limit) ClampPage(int offset, int limit) =>
        (Math.Max(0, offset), Math.Clamp(limit <= 0 ? 50 : limit, 1, MaxPageSize));

    private static string ValuePath(string columnId) => $"values.{columnId}";

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static DbOpResult<T> TableNotFound<T>(string name) =>
        DbOpResult<T>.Fail(DbOpStatus.NotFound, $"Tabela \"{name}\" não encontrada. Veja os nomes em GET /api/v1/argos/db/tables.");

    private static DbOpResult<T> ReadOnly<T>() =>
        DbOpResult<T>.Fail(DbOpStatus.Forbidden, "Esta conexão é só leitura. Use uma conexão de leitura e escrita para alterar dados.");

    private static IReadOnlyList<DbColumnDto> ToDtos(IEnumerable<DbColumn> columns) =>
        columns.Select(c => new DbColumnDto(c.Id, c.Name, c.Type, c.Required)).ToList();

    private static DbTableDto ToDto(DbTable t) =>
        new(t.Id, t.Name, t.Description, ToDtos(t.Columns), t.RowCount, t.CreatedAt, t.UpdatedAt);

    private static DbRowDto ToDto(DbRow r) => new(r.Id, r.Values, r.CreatedAt, r.UpdatedAt);

    private static DatabaseConnectionDto ToDto(DatabaseConnection c) =>
        new(c.Id, c.Name, c.Access, c.Prefix, c.CreatedAt, c.LastUsedAt);

    /// <summary>Registro como sai na API: id, campos pelo nome (null se vazio), created_at, updated_at.</summary>
    private static IDictionary<string, object?> ToApiRow(DbTable table, DbRow row) =>
        ToApiRow(table, row.Id, row.Values, row.CreatedAt, row.UpdatedAt);

    private static IDictionary<string, object?> ToApiRow(
        DbTable table, Guid id, IReadOnlyDictionary<string, object?> values, DateTime createdAt, DateTime updatedAt)
    {
        var result = new Dictionary<string, object?> { ["id"] = id };
        foreach (var column in table.Columns)
            result[column.Name] = DbValues.ToApi(values.GetValueOrDefault(column.Id));
        result["created_at"] = createdAt;
        result["updated_at"] = updatedAt;
        return result;
    }
}
