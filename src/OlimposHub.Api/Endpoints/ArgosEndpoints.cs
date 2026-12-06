using System.Text;
using System.Text.Json;
using OlimposHub.Application.Argos;
using OlimposHub.Application.Plans;
using OlimposHub.Domain.Argos;

namespace OlimposHub.Api.Endpoints;

/// <summary>
/// Os 3 endpoints do Argos. Autenticação pelo header X-Argos-Key (chave do projeto).
///
///   POST /api/v1/argos/executions/started                  → em andamento (devolve executionId)
///   POST /api/v1/argos/executions/{executionId}/succeeded  → concluído
///   POST /api/v1/argos/executions/{executionId}/failed     → deu erro
///   POST /api/v1/argos/executions/succeeded | /failed      → resultado direto, sem "started" antes
///
/// Corpo opcional: qualquer JSON (texto puro também é aceito e vira {"mensagem": "..."}).
/// </summary>
public static class ArgosEndpoints
{
    public const string ApiKeyHeader = "X-Argos-Key";
    private const string ContextItem = "argos:context";

    public static IEndpointRouteBuilder MapArgosEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/argos/executions")
            .AddEndpointFilter(RequireApiKeyAsync)
            .RequireRateLimiting(RateLimiting.ApiKeyPolicy);

        group.MapPost("/started", (HttpContext http, IExecutionIngestionService ingestion, IPlanService plans, CancellationToken ct) =>
            HandleAsync(http, plans, ct, (ctx, payload) => ingestion.StartAsync(ctx, payload, ct)));

        group.MapPost("/{executionId:guid}/succeeded", (Guid executionId, HttpContext http, IExecutionIngestionService ingestion, IPlanService plans, CancellationToken ct) =>
            HandleAsync(http, plans, ct, (ctx, payload) => ingestion.FinishAsync(ctx, executionId, ExecutionStatus.Succeeded, payload, ct)));

        group.MapPost("/{executionId:guid}/failed", (Guid executionId, HttpContext http, IExecutionIngestionService ingestion, IPlanService plans, CancellationToken ct) =>
            HandleAsync(http, plans, ct, (ctx, payload) => ingestion.FinishAsync(ctx, executionId, ExecutionStatus.Failed, payload, ct)));

        group.MapPost("/succeeded", (HttpContext http, IExecutionIngestionService ingestion, IPlanService plans, CancellationToken ct) =>
            HandleAsync(http, plans, ct, (ctx, payload) => ingestion.FinishAsync(ctx, null, ExecutionStatus.Succeeded, payload, ct)));

        group.MapPost("/failed", (HttpContext http, IExecutionIngestionService ingestion, IPlanService plans, CancellationToken ct) =>
            HandleAsync(http, plans, ct, (ctx, payload) => ingestion.FinishAsync(ctx, null, ExecutionStatus.Failed, payload, ct)));

        return app;
    }

    /// <summary>Filtro: valida X-Argos-Key antes de qualquer endpoint do grupo.</summary>
    private static async ValueTask<object?> RequireApiKeyAsync(EndpointFilterInvocationContext invocation, EndpointFilterDelegate next)
    {
        var http = invocation.HttpContext;
        var key = http.Request.Headers[ApiKeyHeader].ToString();
        var ingestion = http.RequestServices.GetRequiredService<IExecutionIngestionService>();

        var context = string.IsNullOrWhiteSpace(key) ? null : await ingestion.AuthenticateAsync(key, http.RequestAborted);
        if (context is null)
            return Error(StatusCodes.Status401Unauthorized, $"Chave inválida ou ausente. Envie o header {ApiKeyHeader}.");

        http.Items[ContextItem] = context;
        return await next(invocation);
    }

    private static async Task<IResult> HandleAsync(
        HttpContext http, IPlanService plans, CancellationToken ct, Func<ApiKeyContext, string?, Task<IngestResult>> action)
    {
        var context = (ApiKeyContext)http.Items[ContextItem]!;
        var limits = await plans.GetLimitsAsync(context.UserId, ct);

        var (payload, tooLarge) = await ReadPayloadAsync(http.Request, limits.MaxPayloadBytes, ct);
        if (tooLarge)
            return Error(StatusCodes.Status413PayloadTooLarge,
                $"Corpo maior que o permitido no plano {limits.Name} ({limits.MaxPayloadBytes / 1024} KB).");

        var result = await action(context, payload);
        return result.Outcome switch
        {
            IngestOutcome.Ok when result.Status == ExecutionStatus.Running =>
                Results.Json(new { executionId = result.ExecutionId, status = "running" }, statusCode: StatusCodes.Status201Created),
            IngestOutcome.Ok =>
                Results.Json(new { executionId = result.ExecutionId, status = StatusName(result.Status), durationMs = result.DurationMs }),
            IngestOutcome.NotFound =>
                Error(StatusCodes.Status404NotFound, "Execução não encontrada neste projeto."),
            IngestOutcome.AlreadyFinished =>
                Error(StatusCodes.Status409Conflict, $"Execução já finalizada ({StatusName(result.Status)})."),
            IngestOutcome.MonthlyLimitReached =>
                Error(StatusCodes.Status429TooManyRequests,
                    $"Limite mensal do plano {limits.Name} atingido ({limits.MaxExecutionsPerMonth:N0} execuções)."),
            _ => Error(StatusCodes.Status500InternalServerError, "Erro inesperado."),
        };
    }

    /// <summary>Lê o corpo até o limite do plano. JSON válido é guardado como veio; texto puro vira {"mensagem": "..."}.</summary>
    private static async Task<(string? Payload, bool TooLarge)> ReadPayloadAsync(HttpRequest request, int maxBytes, CancellationToken ct)
    {
        if (request.ContentLength > maxBytes) return (null, true);

        var buffer = new byte[maxBytes + 1];
        var total = 0;
        int read;
        while (total < buffer.Length && (read = await request.Body.ReadAsync(buffer.AsMemory(total), ct)) > 0)
            total += read;
        if (total > maxBytes) return (null, true);

        var text = Encoding.UTF8.GetString(buffer, 0, total).Trim();
        if (text.Length == 0) return (null, false);

        try
        {
            using var _ = JsonDocument.Parse(text);
            return (text, false);
        }
        catch (JsonException)
        {
            return (JsonSerializer.Serialize(new { mensagem = text }), false);
        }
    }

    private static string? StatusName(ExecutionStatus? status) => status switch
    {
        ExecutionStatus.Running => "running",
        ExecutionStatus.Succeeded => "succeeded",
        ExecutionStatus.Failed => "failed",
        _ => null,
    };

    private static IResult Error(int status, string message) => Results.Json(new { error = message }, statusCode: status);
}
