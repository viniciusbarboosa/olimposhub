namespace OlimposHub.Domain.Feedback;

/// <summary>
/// Sugestão ou bug enviado por um usuário (coleção Mongo <c>feedback_posts</c>).
/// Só o autor e os admins veem. A resposta é uma só (o admin pode editar).
/// </summary>
public sealed class FeedbackPost
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public FeedbackKind Kind { get; set; }
    public string Message { get; set; } = string.Empty;

    /// <summary>Página em que o usuário estava ao enviar (só o caminho, ex.: /agendador).</summary>
    public string? Page { get; set; }

    /// <summary>Dia do envio no fuso do Argos ("2026-12-25"). Índice único userId + day = 1 envio por dia.</summary>
    public string Day { get; set; } = string.Empty;

    public FeedbackStatus Status { get; set; } = FeedbackStatus.Open;
    public string? Reply { get; set; }
    public Guid? RepliedBy { get; set; }
    public DateTime? RepliedAt { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public enum FeedbackKind
{
    Suggestion,
    Bug,
}

public enum FeedbackStatus
{
    Open,
    Answered,
}

/// <summary>Regras fixas do canal de sugestões e bugs (não dependem do plano).</summary>
public static class FeedbackRules
{
    public const int PostsPerDay = 1;
    public const int MinMessageLength = 10;
    public const int MaxMessageLength = 2000;
    public const int MaxReplyLength = 2000;
    public const int MaxPageLength = 200;
}
