using OlimposHub.Domain.Argos;

namespace OlimposHub.Application.Argos;

/// <summary>Leitura para gráficos e tabelas. projectId null = todos os projetos do usuário.</summary>
public interface IArgosAnalyticsService
{
    Task<ExecutionStatsDto> GetStatsAsync(Guid userId, Guid? projectId, int days, CancellationToken ct = default);

    Task<IReadOnlyList<ExecutionDto>> GetRecentExecutionsAsync(
        Guid userId, Guid? projectId, ExecutionStatus? status, int limit, CancellationToken ct = default);
}
