namespace OlimposHub.Application.Argos;

/// <summary>Gestão dos projetos do usuário (telas do Web). Todas as operações conferem o dono (userId).</summary>
public interface IProjectService
{
    Task<IReadOnlyList<ProjectSummaryDto>> ListAsync(Guid userId, CancellationToken ct = default);
    Task<ProjectDto?> GetAsync(Guid userId, Guid projectId, CancellationToken ct = default);

    /// <exception cref="PlanLimitExceededException">Quando o usuário já tem o máximo de projetos do plano.</exception>
    Task<ProjectWithKeyDto> CreateAsync(Guid userId, CreateProjectRequest request, CancellationToken ct = default);

    Task<bool> UpdateNotifyOnFailureAsync(Guid userId, Guid projectId, bool notify, CancellationToken ct = default);

    /// <summary>Invalida a chave atual e gera outra (devolvida uma única vez).</summary>
    Task<string?> RegenerateApiKeyAsync(Guid userId, Guid projectId, CancellationToken ct = default);

    /// <summary>Apaga o projeto, a chave e todas as execuções.</summary>
    Task<bool> DeleteAsync(Guid userId, Guid projectId, CancellationToken ct = default);
}
