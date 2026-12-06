namespace OlimposHub.Domain.Argos;

/// <summary>
/// Chave usada pelo cliente no header X-Argos-Key. A chave completa NUNCA é salva:
/// guardamos só o hash SHA-256 (para validar) e o prefixo (para mostrar "argos_ab12…" na tela).
/// Persistida no MongoDB (coleção "project_api_keys"). Um projeto tem uma chave ativa.
/// </summary>
public class ProjectApiKey
{
    public const string KeyPrefix = "argos_";
    public const int VisiblePrefixLength = 12;

    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProjectId { get; set; }
    public Guid UserId { get; set; }
    public string Prefix { get; set; } = string.Empty;
    public string Hash { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? LastUsedAt { get; set; }
}
