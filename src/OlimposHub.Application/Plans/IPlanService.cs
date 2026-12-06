using OlimposHub.Application.Argos;
using OlimposHub.Domain.Plans;

namespace OlimposHub.Application.Plans;

/// <summary>Plano do usuário e uso atual. Hoje todo mundo é Free; o Pro (Stripe) entra aqui depois.</summary>
public interface IPlanService
{
    Task<PlanLimits> GetLimitsAsync(Guid userId, CancellationToken ct = default);
    Task<PlanUsageDto> GetUsageAsync(Guid userId, CancellationToken ct = default);
}
