using OlimposHub.Application.Paging;
using OlimposHub.Domain.Feedback;

namespace OlimposHub.Application.Feedback;

/// <summary>Sugestões e bugs pelo lado do usuário: tudo filtrado pelo dono.</summary>
public interface IFeedbackService
{
    Task<FeedbackQuota> GetQuotaAsync(Guid userId, CancellationToken ct = default);

    /// <summary>Envia (no máximo <see cref="FeedbackRules.PostsPerDay"/> por dia, garantido pelo banco).</summary>
    Task<FeedbackResult> CreateAsync(Guid userId, FeedbackKind kind, string message, string? page, CancellationToken ct = default);

    /// <summary>Envios do próprio usuário, do mais novo para o mais antigo, paginado por cursor.</summary>
    Task<CursorPage<FeedbackPostDto>> ListMineAsync(Guid userId, string? cursor, int limit, CancellationToken ct = default);
}

/// <summary>Sugestões e bugs pelo lado do admin. Toda escrita confere no banco se quem pede é admin.</summary>
public interface IAdminFeedbackService
{
    Task<AdminFeedbackCounts> GetCountsAsync(CancellationToken ct = default);

    /// <summary><paramref name="status"/> null = todos.</summary>
    Task<CursorPage<AdminFeedbackItemDto>> ListAsync(FeedbackStatus? status, string? cursor, int limit, CancellationToken ct = default);

    Task<FeedbackResult> ReplyAsync(Guid adminUserId, Guid postId, string reply, CancellationToken ct = default);
}
