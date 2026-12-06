using OlimposHub.Domain.Argos;

namespace OlimposHub.Application.Argos;

/// <summary>Projeto + resumo dos números (lista de projetos).</summary>
public sealed record ProjectSummaryDto(
    Guid Id,
    string Name,
    string? Description,
    bool NotifyOnFailure,
    string ApiKeyPrefix,
    DateTime CreatedAt,
    ExecutionStatus? LastStatus,
    DateTime? LastExecutionAt,
    int ExecutionsInPeriod,
    int FailuresInPeriod);

/// <summary>Detalhe de um projeto.</summary>
public sealed record ProjectDto(
    Guid Id,
    string Name,
    string? Description,
    bool NotifyOnFailure,
    string ApiKeyPrefix,
    DateTime CreatedAt);

/// <summary>Resultado da criação (ou troca) de chave: a chave completa só existe aqui, uma única vez.</summary>
public sealed record ProjectWithKeyDto(ProjectDto Project, string PlainApiKey);

public sealed record CreateProjectRequest(string Name, string? Description, bool NotifyOnFailure);

public sealed record ExecutionDto(
    Guid Id,
    Guid ProjectId,
    string ProjectName,
    ExecutionStatus Status,
    DateTime StartedAt,
    DateTime? FinishedAt,
    long? DurationMs,
    string? StartPayload,
    string? ResultPayload);

/// <summary>Números de um dia (gráficos). AvgDurationMs = média das execuções finalizadas com duração.</summary>
public sealed record DailyExecutionsDto(DateOnly Day, int Succeeded, int Failed, int Running, double? AvgDurationMs)
{
    public int Total => Succeeded + Failed + Running;
}

/// <summary>Números para o painel/projeto, num período (dias = retenção do plano).</summary>
public sealed record ExecutionStatsDto(
    int Days,
    int Total,
    int Succeeded,
    int Failed,
    int Running,
    double? AvgDurationMs,
    double? P95DurationMs,
    IReadOnlyList<DailyExecutionsDto> Daily)
{
    public int Finished => Succeeded + Failed;
    /// <summary>Taxa de sucesso entre as finalizadas (null se nenhuma terminou).</summary>
    public double? SuccessRate => Finished == 0 ? null : (double)Succeeded / Finished;
}

/// <summary>Uso atual x limites do plano.</summary>
public sealed record PlanUsageDto(
    string PlanName,
    int Projects,
    int MaxProjects,
    int ExecutionsThisMonth,
    int MaxExecutionsPerMonth,
    int RetentionDays,
    int MaxPayloadBytes)
{
    public bool CanCreateProject => Projects < MaxProjects;
}
