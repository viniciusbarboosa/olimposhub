using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using OlimposHub.Domain.Argos.Database;

namespace OlimposHub.Application.Argos.Database;

public enum DbExportFormat { PostgreSql, MySql, SqlServer, Sqlite, Json, MongoDb }

/// <summary>Formato oferecido na tela. Key vai na URL (?formato=postgres).</summary>
public sealed record DbExportFormatInfo(DbExportFormat Format, string Key, string Label, string Group, string Hint, string Extension);

public sealed record DbExportFile(string FileName, string ContentType, string Content);

/// <summary>Uma tabela com todos os registros, pronta para exportar.</summary>
public sealed record DbTableExport(DbTableDto Table, IReadOnlyList<DbRowDto> Rows);

/// <summary>
/// Gera arquivos para levar os dados do Argos Database para outro banco:
/// SQL (CREATE TABLE + INSERT por dialeto) ou NoSQL (JSON e script do MongoDB).
/// </summary>
public static class DbExporter
{
    public static readonly IReadOnlyList<DbExportFormatInfo> Formats =
    [
        new(DbExportFormat.PostgreSql, "postgres", "PostgreSQL", "SQL", "CREATE TABLE + INSERT (Supabase, Neon…)", "sql"),
        new(DbExportFormat.MySql, "mysql", "MySQL / MariaDB", "SQL", "CREATE TABLE + INSERT (PlanetScale, Hostinger…)", "sql"),
        new(DbExportFormat.SqlServer, "sqlserver", "SQL Server", "SQL", "CREATE TABLE + INSERT (Azure SQL)", "sql"),
        new(DbExportFormat.Sqlite, "sqlite", "SQLite", "SQL", "CREATE TABLE + INSERT (arquivo local)", "sql"),
        new(DbExportFormat.Json, "json", "JSON", "NoSQL", "Estrutura + registros em um arquivo .json", "json"),
        new(DbExportFormat.MongoDb, "mongodb", "MongoDB", "NoSQL", "Script mongosh: coleção com validação + insertMany", "js"),
    ];

    public static DbExportFormatInfo? Find(string? key) =>
        Formats.FirstOrDefault(f => string.Equals(f.Key, key, StringComparison.OrdinalIgnoreCase));

    /// <param name="singleTable">true = exportação de uma tabela (nome do arquivo usa o nome dela).</param>
    public static DbExportFile Export(IReadOnlyList<DbTableExport> tables, DbExportFormatInfo format, DateTime nowUtc, bool singleTable)
    {
        var content = format.Format switch
        {
            DbExportFormat.Json => ToJson(tables, nowUtc),
            DbExportFormat.MongoDb => ToMongo(tables, nowUtc),
            _ => ToSql(tables, format, nowUtc),
        };
        var scope = singleTable && tables.Count == 1 ? tables[0].Table.Name : "database";
        var contentType = format.Extension switch
        {
            "json" => "application/json",
            "js" => "text/javascript",
            _ => "application/sql",
        };
        return new DbExportFile($"argos-{scope}-{format.Key}-{nowUtc:yyyyMMdd-HHmm}.{format.Extension}", contentType, content);
    }

    // =====================================================================
    // SQL
    // =====================================================================

    private static string ToSql(IReadOnlyList<DbTableExport> tables, DbExportFormatInfo format, DateTime nowUtc)
    {
        var d = format.Format;
        var sb = new StringBuilder();
        sb.Append($"-- Exportado do Argos Database (OlimposHub) em {nowUtc:yyyy-MM-dd HH:mm} UTC\n");
        sb.Append($"-- Dialeto: {format.Label} · {tables.Count} tabela(s) · {tables.Sum(t => t.Rows.Count)} registro(s)\n");
        sb.Append("-- Horários (created_at/updated_at) em UTC.\n\n");
        sb.Append(d switch
        {
            DbExportFormat.SqlServer => "BEGIN TRANSACTION;\n",
            DbExportFormat.MySql => "START TRANSACTION;\n",
            _ => "BEGIN;\n",
        });

        foreach (var (table, rows) in tables)
        {
            sb.Append('\n');
            sb.Append($"-- Tabela {table.Name}{(table.Description is { Length: > 0 } desc ? ": " + OneLine(desc) : "")}\n");
            sb.Append($"CREATE TABLE {Q(table.Name, d)} (\n");
            var definitions = new List<string> { $"  {Q("id", d)} {IdType(d)} PRIMARY KEY" };
            definitions.AddRange(table.Columns.Select(c => $"  {Q(c.Name, d)} {SqlType(c.Type, d)}{(c.Required ? " NOT NULL" : "")}"));
            definitions.Add($"  {Q("created_at", d)} {TimestampType(d)} NOT NULL");
            definitions.Add($"  {Q("updated_at", d)} {TimestampType(d)} NOT NULL");
            sb.Append(string.Join(",\n", definitions)).Append("\n);\n");

            if (rows.Count == 0)
            {
                sb.Append("-- (sem registros)\n");
                continue;
            }

            var names = new[] { "id" }.Concat(table.Columns.Select(c => c.Name)).Concat(["created_at", "updated_at"]);
            sb.Append($"INSERT INTO {Q(table.Name, d)} ({string.Join(", ", names.Select(n => Q(n, d)))}) VALUES\n");
            sb.Append(string.Join(",\n", rows.Select(r => "  (" + string.Join(", ", SqlRow(table, r, d)) + ")")));
            sb.Append(";\n");
        }

        sb.Append('\n').Append(d == DbExportFormat.SqlServer ? "COMMIT TRANSACTION;\n" : "COMMIT;\n");
        return sb.ToString();
    }

    private static IEnumerable<string> SqlRow(DbTableDto table, DbRowDto row, DbExportFormat d)
    {
        yield return Str(row.Id.ToString(), d);
        foreach (var column in table.Columns)
            yield return SqlValue(row.Values.GetValueOrDefault(column.Id), d);
        yield return Timestamp(row.CreatedAt, d);
        yield return Timestamp(row.UpdatedAt, d);
    }

    private static string SqlValue(object? value, DbExportFormat d) => value switch
    {
        null => "NULL",
        bool b => d is DbExportFormat.PostgreSql or DbExportFormat.MySql ? (b ? "TRUE" : "FALSE") : (b ? "1" : "0"),
        double n => n.ToString("R", CultureInfo.InvariantCulture),
        DateTime date => Str(date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), d),
        _ => Str(value.ToString() ?? "", d),
    };

    private static string Timestamp(DateTime utc, DbExportFormat d) => d switch
    {
        DbExportFormat.PostgreSql => Str(utc.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture) + "+00", d),
        DbExportFormat.SqlServer => Str(utc.ToString("yyyy-MM-ddTHH:mm:ss.fff", CultureInfo.InvariantCulture), d),
        _ => Str(utc.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture), d),
    };

    /// <summary>Texto literal com escape por dialeto ('' para aspas; MySQL também escapa a barra invertida).</summary>
    private static string Str(string text, DbExportFormat d)
    {
        if (d == DbExportFormat.MySql) text = text.Replace("\\", "\\\\");
        text = text.Replace("'", "''");
        return d == DbExportFormat.SqlServer ? $"N'{text}'" : $"'{text}'";
    }

    /// <summary>Identificador entre aspas do dialeto (os nomes já são slugs: a-z, 0-9 e _).</summary>
    private static string Q(string name, DbExportFormat d) => d switch
    {
        DbExportFormat.MySql => $"`{name}`",
        DbExportFormat.SqlServer => $"[{name}]",
        _ => $"\"{name}\"",
    };

    private static string IdType(DbExportFormat d) => d switch
    {
        DbExportFormat.PostgreSql => "UUID",
        DbExportFormat.MySql => "CHAR(36)",
        DbExportFormat.SqlServer => "UNIQUEIDENTIFIER",
        _ => "TEXT",
    };

    private static string TimestampType(DbExportFormat d) => d switch
    {
        DbExportFormat.PostgreSql => "TIMESTAMPTZ",
        DbExportFormat.MySql => "DATETIME(3)",
        DbExportFormat.SqlServer => "DATETIME2(3)",
        _ => "TEXT",
    };

    private static string SqlType(DbColumnType type, DbExportFormat d) => (type, d) switch
    {
        (DbColumnType.Text, DbExportFormat.SqlServer) => "NVARCHAR(2000)",
        (DbColumnType.Text, _) => "TEXT",
        (DbColumnType.Number, DbExportFormat.PostgreSql) => "NUMERIC",
        (DbColumnType.Number, DbExportFormat.MySql) => "DOUBLE",
        (DbColumnType.Number, DbExportFormat.SqlServer) => "FLOAT",
        (DbColumnType.Number, _) => "REAL",
        (DbColumnType.Boolean, DbExportFormat.SqlServer) => "BIT",
        (DbColumnType.Boolean, DbExportFormat.Sqlite) => "INTEGER",
        (DbColumnType.Boolean, _) => "BOOLEAN",
        (DbColumnType.Date, DbExportFormat.Sqlite) => "TEXT",
        (DbColumnType.Date, _) => "DATE",
        (DbColumnType.Email, DbExportFormat.SqlServer) => "NVARCHAR(254)",
        (DbColumnType.Email, DbExportFormat.Sqlite) => "TEXT",
        (DbColumnType.Email, _) => "VARCHAR(254)",
        _ => "TEXT",
    };

    private static string OneLine(string text) => text.ReplaceLineEndings(" ");

    // =====================================================================
    // JSON
    // =====================================================================

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static string ToJson(IReadOnlyList<DbTableExport> tables, DateTime nowUtc)
    {
        var document = new Dictionary<string, object?>
        {
            ["source"] = "Argos Database (OlimposHub)",
            ["exported_at"] = nowUtc,
            ["tables"] = tables.Select(t => new Dictionary<string, object?>
            {
                ["name"] = t.Table.Name,
                ["description"] = t.Table.Description,
                ["columns"] = t.Table.Columns.Select(c => new Dictionary<string, object?>
                {
                    ["name"] = c.Name,
                    ["type"] = c.Type.ToString().ToLowerInvariant(),
                    ["required"] = c.Required,
                }),
                ["rows"] = t.Rows.Select(r => PlainRow(t.Table, r)),
            }),
        };
        return JsonSerializer.Serialize(document, JsonOptions) + "\n";
    }

    /// <summary>Registro no mesmo formato da API: id, campos pelo nome, created_at, updated_at.</summary>
    private static Dictionary<string, object?> PlainRow(DbTableDto table, DbRowDto row)
    {
        var result = new Dictionary<string, object?> { ["id"] = row.Id };
        foreach (var column in table.Columns)
            result[column.Name] = DbValues.ToApi(row.Values.GetValueOrDefault(column.Id));
        result["created_at"] = row.CreatedAt;
        result["updated_at"] = row.UpdatedAt;
        return result;
    }

    // =====================================================================
    // MongoDB (script para o mongosh)
    // =====================================================================

    private static string ToMongo(IReadOnlyList<DbTableExport> tables, DateTime nowUtc)
    {
        var sb = new StringBuilder();
        sb.Append($"// Exportado do Argos Database (OlimposHub) em {nowUtc:yyyy-MM-dd HH:mm} UTC\n");
        sb.Append("// Como importar: mongosh \"mongodb://localhost:27017/meu_banco\" este-arquivo.js\n");
        sb.Append("// Cada tabela vira uma coleção com validação ($jsonSchema). Se a coleção já existir, apague-a antes ou remova o createCollection.\n");

        foreach (var (table, rows) in tables)
        {
            var name = JsonSerializer.Serialize(table.Name);
            var required = table.Columns.Where(c => c.Required).Select(c => c.Name).Prepend("created_at").Prepend("_id");
            var properties = table.Columns
                .Select(c => $"        {JsonSerializer.Serialize(c.Name)}: {{ bsonType: {BsonType(c.Type)} }}")
                .Append("        \"created_at\": { bsonType: \"date\" }")
                .Append("        \"updated_at\": { bsonType: \"date\" }");

            sb.Append('\n');
            sb.Append($"// Tabela {table.Name}{(table.Description is { Length: > 0 } desc ? ": " + OneLine(desc) : "")}\n");
            sb.Append($"db.createCollection({name}, {{\n");
            sb.Append("  validator: {\n    $jsonSchema: {\n      bsonType: \"object\",\n");
            sb.Append($"      required: [{string.Join(", ", required.Select(r => JsonSerializer.Serialize(r)))}],\n");
            sb.Append("      properties: {\n").Append(string.Join(",\n", properties.Select(p => "  " + p))).Append("\n      }\n");
            sb.Append("    }\n  }\n});\n");

            if (rows.Count == 0)
            {
                sb.Append("// (sem registros)\n");
                continue;
            }

            sb.Append($"db.getCollection({name}).insertMany([\n");
            sb.Append(string.Join(",\n", rows.Select(r => "  " + MongoDocument(table, r))));
            sb.Append("\n]);\n");
        }
        return sb.ToString();
    }

    private static string MongoDocument(DbTableDto table, DbRowDto row)
    {
        var fields = new List<string> { $"_id: UUID(\"{row.Id}\")" };
        foreach (var column in table.Columns)
        {
            var value = row.Values.GetValueOrDefault(column.Id);
            if (value is not null)
                fields.Add($"{JsonSerializer.Serialize(column.Name)}: {MongoValue(value)}");
        }
        fields.Add($"created_at: {IsoDate(row.CreatedAt)}");
        fields.Add($"updated_at: {IsoDate(row.UpdatedAt)}");
        return "{ " + string.Join(", ", fields) + " }";
    }

    private static string MongoValue(object value) => value switch
    {
        bool b => b ? "true" : "false",
        double n => n.ToString("R", CultureInfo.InvariantCulture),
        DateTime date => IsoDate(date),
        _ => JsonSerializer.Serialize(value.ToString(), JsonOptions),
    };

    private static string IsoDate(DateTime utc) =>
        $"ISODate(\"{utc.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture)}\")";

    private static string BsonType(DbColumnType type) => type switch
    {
        DbColumnType.Number => "[\"double\", \"int\", \"long\", \"decimal\"]",
        DbColumnType.Boolean => "\"bool\"",
        DbColumnType.Date => "\"date\"",
        _ => "\"string\"",
    };
}
