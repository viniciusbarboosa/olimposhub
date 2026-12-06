namespace OlimposHub.Domain.Argos;

/// <summary>
/// Um job/script/integração monitorado pelo Argos. Pertence direto ao usuário (sem workspace).
/// Persistido no MongoDB (coleção "projects").
/// </summary>
public class Project
{
    public const int NameMaxLength = 80;
    public const int DescriptionMaxLength = 300;

    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }

    /// <summary>Enviar e-mail ao dono quando uma execução falhar (envio ainda desativado: ver FailureNotificationService).</summary>
    public bool NotifyOnFailure { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
