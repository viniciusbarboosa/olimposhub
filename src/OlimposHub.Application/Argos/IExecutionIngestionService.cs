using OlimposHub.Domain.Argos;

namespace OlimposHub.Application.Argos;

/// <summary>Projeto identificado pela API key de uma requisição.</summary>
public sealed record ApiKeyContext(Guid ProjectId, Guid UserId, string ProjectName, bool NotifyOnFailure);

public enum IngestOutcome
{
    Ok,
    NotFound,
    AlreadyFinished,
    MonthlyLimitReached
}

public sealed record IngestResult(IngestOutcome Outcome, Guid? ExecutionId = null, ExecutionStatus? Status = null, long? DurationMs = null);

/// <summary>Recebe as chamadas dos 3 endpoints do Argos (usado pela OlimposHub.Api).</summary>
public interface IExecutionIngestionService
{
    /// <summary>Valida a chave do header X-Argos-Key. Null = chave inválida.</summary>
    Task<ApiKeyContext?> AuthenticateAsync(string apiKey, CancellationToken ct = default);

    /// <summary>"started": cria uma execução em andamento.</summary>
    Task<IngestResult> StartAsync(ApiKeyContext context, string? payload, CancellationToken ct = default);

    /// <summary>
    /// "succeeded"/"failed": fecha a execução <paramref name="executionId"/>,
    /// ou cria uma já finalizada quando o id não é informado.
    /// </summary>
    Task<IngestResult> FinishAsync(ApiKeyContext context, Guid? executionId, ExecutionStatus status, string? payload, CancellationToken ct = default);
}
