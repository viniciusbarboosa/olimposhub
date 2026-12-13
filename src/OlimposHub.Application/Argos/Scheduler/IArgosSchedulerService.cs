namespace OlimposHub.Application.Argos.Scheduler;

/// <summary>Argos Agendador pela tela (área logada). Tudo filtrado pelo dono (userId).</summary>
public interface IArgosSchedulerService
{
    Task<SchedulerOverviewDto> GetOverviewAsync(Guid userId, CancellationToken ct = default);
    Task<IReadOnlyList<ScheduleDto>> ListAsync(Guid userId, CancellationToken ct = default);
    Task<ScheduleDto?> GetAsync(Guid userId, Guid scheduleId, CancellationToken ct = default);
    Task<SchedulerOpResult<ScheduleDto>> CreateAsync(Guid userId, ScheduleInput input, CancellationToken ct = default);
    Task<SchedulerOpResult<ScheduleDto>> UpdateAsync(Guid userId, Guid scheduleId, ScheduleInput input, CancellationToken ct = default);

    /// <summary>Ativa (recalcula a próxima execução a partir de agora) ou desativa.</summary>
    Task<SchedulerOpResult<ScheduleDto>> SetEnabledAsync(Guid userId, Guid scheduleId, bool enabled, CancellationToken ct = default);

    /// <summary>Pede ao Worker uma execução fora do horário (no máximo 1 por minuto). Não muda a agenda.</summary>
    Task<SchedulerOpResult<ScheduleDto>> RunNowAsync(Guid userId, Guid scheduleId, CancellationToken ct = default);

    Task<bool> DeleteAsync(Guid userId, Guid scheduleId, CancellationToken ct = default);
}
