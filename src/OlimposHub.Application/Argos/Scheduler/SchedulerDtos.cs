using OlimposHub.Domain.Argos.Scheduler;

namespace OlimposHub.Application.Argos.Scheduler;

/// <summary>Cabeçalho na tela: só o nome. O valor salvo nunca volta para o navegador.</summary>
public sealed record ScheduleHeaderDto(string Id, string Name);

public sealed record ScheduleLastRunDto(
    DateTime At, ScheduleRunStatus Status, int? HttpStatus, long? DurationMs, string? Error, Guid? ExecutionId, bool Manual);

public sealed record ScheduleDto(
    Guid Id,
    string Name,
    Guid ProjectId,
    string? ProjectName,
    bool Enabled,
    string Method,
    string Url,
    IReadOnlyList<ScheduleHeaderDto> Headers,
    string? Body,
    int IntervalHours,
    int StartMinute,
    int? EndMinute,
    DateTime AnchorUtc,
    bool NotifyOnFailure,
    DateTime NextRunAt,
    bool RunRequested,
    ScheduleLastRunDto? LastRun,
    int ConsecutiveFailures,
    DateTime CreatedAt,
    DateTime UpdatedAt)
{
    public string Description => ScheduleTiming.Describe(IntervalHours, StartMinute, EndMinute);
    public ScheduleWindow Window => new(IntervalHours, StartMinute, EndMinute, AnchorUtc);
}

public sealed record ScheduleProjectOption(Guid Id, string Name);

/// <summary>Visão geral da tela /agendador: limites, projetos para escolher e sinal de vida do Worker.</summary>
public sealed record SchedulerOverviewDto(
    string PlanName,
    int Schedules,
    int MaxSchedules,
    int MinIntervalHours,
    int MaxIntervalHours,
    int MaxHeaders,
    int TimeoutSeconds,
    int MaxBodyBytes,
    IReadOnlyList<ScheduleProjectOption> Projects,
    DateTime? WorkerLastSeenAt)
{
    public bool CanCreate => Schedules < MaxSchedules;

    /// <summary>O Worker manda sinal a cada ~20 s; sem sinal há 2 min = parado.</summary>
    public bool WorkerOnline(DateTime nowUtc) => WorkerLastSeenAt is { } seen && nowUtc - seen < TimeSpan.FromMinutes(2);
}

/// <summary>
/// Cabeçalho enviado pela tela. <paramref name="NewValue"/> null = manter o valor já salvo
/// do cabeçalho com este <paramref name="Id"/> (a tela não conhece o valor antigo).
/// </summary>
public sealed record ScheduleHeaderInput(string Id, string Name, string? NewValue);

public sealed record ScheduleInput(
    string? Name,
    Guid ProjectId,
    string Method,
    string Url,
    IReadOnlyList<ScheduleHeaderInput> Headers,
    string? Body,
    int IntervalHours,
    int StartMinute,
    int? EndMinute,
    bool NotifyOnFailure,
    bool Enabled);

public enum SchedulerOpStatus { Ok, NotFound, Invalid, LimitReached, TooSoon }

public sealed record SchedulerOpResult<T>(SchedulerOpStatus Status, T? Value = default, string? Error = null)
{
    public bool Ok => Status == SchedulerOpStatus.Ok;
    public static SchedulerOpResult<T> Success(T value) => new(SchedulerOpStatus.Ok, value);
    public static SchedulerOpResult<T> Fail(SchedulerOpStatus status, string error) => new(status, default, error);
}
