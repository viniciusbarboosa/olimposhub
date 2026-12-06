using OlimposHub.Application.Argos;
using OlimposHub.Domain.Argos;

namespace OlimposHub.Application.Notifications;

/// <summary>Chamado quando uma execução termina em falha (respeita Project.NotifyOnFailure).</summary>
public interface IFailureNotificationService
{
    Task NotifyFailureAsync(ApiKeyContext project, Execution execution, CancellationToken ct = default);
}
