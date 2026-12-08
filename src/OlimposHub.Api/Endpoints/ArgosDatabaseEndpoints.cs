using System.Text.Json;
using OlimposHub.Application.Argos.Database;
using OlimposHub.Application.Plans;

namespace OlimposHub.Api.Endpoints;

/// <summary>
/// API REST do Argos Database. Autenticação pelo header X-Argos-Key com a chave de uma CONEXÃO (argosdb_...).
///
///   GET    /api/v1/argos/db/tables                         → tabelas e campos
///   GET    /api/v1/argos/db/tables/{tabela}/rows           → registros (?limit=50&amp;offset=0)
///   GET    /api/v1/argos/db/tables/{tabela}/rows/{id}      → um registro
///   POST   /api/v1/argos/db/tables/{tabela}/rows           → cria   (conexão leitura e escrita)
///   PATCH  /api/v1/argos/db/tables/{tabela}/rows/{id}      → altera só os campos enviados (PUT faz o mesmo)
///   DELETE /api/v1/argos/db/tables/{tabela}/rows/{id}      → apaga
///
/// Corpo: JSON com os NOMES dos campos, ex.: {"nome": "Ana", "idade": 30, "ativo": true, "nascimento": "1995-04-12"}.
/// </summary>
public static class ArgosDatabaseEndpoints
{
    public const string CorsPolicy = "argos-db";
    private const string ContextItem = "argos:db:context";

    /// <summary>CORS liberado: o iniciante chama direto do navegador (fetch). Segurança fica na chave (use só leitura em site público).</summary>
    public static IServiceCollection AddArgosDatabaseCors(this IServiceCollection services) =>
        services.AddCors(options => options.AddPolicy(CorsPolicy, policy => policy
            .AllowAnyOrigin()
            .WithHeaders(ArgosEndpoints.ApiKeyHeader, "Content-Type")
            .WithMethods("GET", "POST", "PUT", "PATCH", "DELETE")));

    public static IEndpointRouteBuilder MapArgosDatabaseEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/argos/db")
            .RequireCors(CorsPolicy)
            .AddEndpointFilter(RequireConnectionAsync)
            .RequireRateLimiting(RateLimiting.ApiKeyPolicy);

        group.MapGet("/tables", async (HttpContext http, IDatabaseApiService db, CancellationToken ct) =>
        {
            var tables = await db.ListTablesAsync(Context(http), ct);
            return Results.Json(tables.Select(t => new
            {
                name = t.Name,
                description = t.Description,
                rowCount = t.RowCount,
                columns = t.Columns.Select(c => new { name = c.Name, type = TypeName(c.Type), required = c.Required }),
            }));
        });

        group.MapGet("/tables/{table}/rows", async (string table, int? limit, int? offset, HttpContext http, IDatabaseApiService db, CancellationToken ct) =>
            ToResult(await db.ListRowsAsync(Context(http), table, offset ?? 0, limit ?? 50, ct), page => Results.Json(new
            {
                total = page.Total,
                limit = page.Limit,
                offset = page.Offset,
                rows = page.Rows,
            })));

        group.MapGet("/tables/{table}/rows/{id:guid}", async (string table, Guid id, HttpContext http, IDatabaseApiService db, CancellationToken ct) =>
            ToResult(await db.GetRowAsync(Context(http), table, id, ct), row => Results.Json(row)));

        group.MapPost("/tables/{table}/rows", async (string table, HttpContext http, IDatabaseApiService db, IPlanService plans, CancellationToken ct) =>
        {
            var (body, error) = await ReadBodyAsync(http, plans, ct);
            if (error is not null) return error;
            return ToResult(await db.InsertRowAsync(Context(http), table, body, ct),
                row => Results.Json(row, statusCode: StatusCodes.Status201Created));
        });

        // PATCH e PUT fazem a mesma coisa (atualização parcial): mais simples para quem está começando.
        group.MapMethods("/tables/{table}/rows/{id:guid}", ["PATCH", "PUT"],
            async (string table, Guid id, HttpContext http, IDatabaseApiService db, IPlanService plans, CancellationToken ct) =>
            {
                var (body, error) = await ReadBodyAsync(http, plans, ct);
                if (error is not null) return error;
                return ToResult(await db.UpdateRowAsync(Context(http), table, id, body, ct), row => Results.Json(row));
            });

        group.MapDelete("/tables/{table}/rows/{id:guid}", async (string table, Guid id, HttpContext http, IDatabaseApiService db, CancellationToken ct) =>
            ToResult(await db.DeleteRowAsync(Context(http), table, id, ct), _ => Results.NoContent()));

        return app;
    }

    /// <summary>Filtro: valida a chave da conexão antes de qualquer endpoint do grupo.</summary>
    private static async ValueTask<object?> RequireConnectionAsync(EndpointFilterInvocationContext invocation, EndpointFilterDelegate next)
    {
        var http = invocation.HttpContext;
        var key = http.Request.Headers[ArgosEndpoints.ApiKeyHeader].ToString();
        var db = http.RequestServices.GetRequiredService<IDatabaseApiService>();

        var context = string.IsNullOrWhiteSpace(key) ? null : await db.AuthenticateAsync(key, http.RequestAborted);
        if (context is null)
            return Error(StatusCodes.Status401Unauthorized,
                $"Chave inválida ou ausente. Envie o header {ArgosEndpoints.ApiKeyHeader} com a chave de uma conexão (argosdb_...).");

        http.Items[ContextItem] = context;
        return await next(invocation);
    }

    private static DbApiContext Context(HttpContext http) => (DbApiContext)http.Items[ContextItem]!;

    /// <summary>Lê o corpo JSON respeitando o limite do plano.</summary>
    private static async Task<(JsonElement Body, IResult? Error)> ReadBodyAsync(HttpContext http, IPlanService plans, CancellationToken ct)
    {
        var limits = await plans.GetLimitsAsync(Context(http).UserId, ct);
        if (http.Request.ContentLength > limits.MaxPayloadBytes)
            return (default, Error(StatusCodes.Status413PayloadTooLarge, $"Corpo maior que {limits.MaxPayloadBytes / 1024} KB."));

        using var buffer = new MemoryStream();
        await http.Request.Body.CopyToAsync(buffer, ct);
        if (buffer.Length > limits.MaxPayloadBytes)
            return (default, Error(StatusCodes.Status413PayloadTooLarge, $"Corpo maior que {limits.MaxPayloadBytes / 1024} KB."));

        try
        {
            using var document = JsonDocument.Parse(buffer.ToArray());
            return (document.RootElement.Clone(), null);
        }
        catch (JsonException)
        {
            return (default, Error(StatusCodes.Status400BadRequest, "Corpo não é um JSON válido. Ex.: {\"nome\": \"Ana\"}."));
        }
    }

    private static IResult ToResult<T>(DbOpResult<T> result, Func<T, IResult> ok) => result.Status switch
    {
        DbOpStatus.Ok => ok(result.Value!),
        DbOpStatus.NotFound => Error(StatusCodes.Status404NotFound, result.Error!),
        DbOpStatus.Invalid => Error(StatusCodes.Status400BadRequest, result.Error!),
        DbOpStatus.Forbidden => Error(StatusCodes.Status403Forbidden, result.Error!),
        DbOpStatus.LimitReached => Error(StatusCodes.Status409Conflict, result.Error!),
        _ => Error(StatusCodes.Status500InternalServerError, "Erro inesperado."),
    };

    private static string TypeName(Domain.Argos.Database.DbColumnType type) => type.ToString().ToLowerInvariant();

    private static IResult Error(int status, string message) => Results.Json(new { error = message }, statusCode: status);
}
