using Microsoft.EntityFrameworkCore;
using MongoDB.Driver;
using OlimposHub.Application.Admin;
using OlimposHub.Application.Feedback;
using OlimposHub.Application.Paging;
using OlimposHub.Domain.Feedback;
using OlimposHub.Infrastructure.Argos;
using OlimposHub.Infrastructure.Mongo;
using OlimposHub.Infrastructure.Persistence;

namespace OlimposHub.Infrastructure.Feedback;

/// <summary>
/// Sugestões e bugs (Mongo <c>feedback_posts</c>). Implementa o lado do usuário e o do admin.
/// Limite diário garantido pelo índice único (userId, day): dois envios ao mesmo tempo não passam.
/// </summary>
public sealed class FeedbackService(
    ArgosMongoContext mongo,
    OlimposDbContext db,
    ArgosOptions options,
    IAdminUserService adminUsers) : IFeedbackService, IAdminFeedbackService
{
    private static readonly FilterDefinitionBuilder<FeedbackPost> F = Builders<FeedbackPost>.Filter;

    // ===== Usuário =====

    public async Task<FeedbackQuota> GetQuotaAsync(Guid userId, CancellationToken ct = default)
    {
        var (today, nextDayUtc) = Today();
        var used = await mongo.FeedbackPosts.CountDocumentsAsync(
            F.Eq(p => p.UserId, userId) & F.Eq(p => p.Day, today),
            new CountOptions { Limit = FeedbackRules.PostsPerDay }, ct);
        return new FeedbackQuota(used < FeedbackRules.PostsPerDay, nextDayUtc);
    }

    public async Task<FeedbackResult> CreateAsync(Guid userId, FeedbackKind kind, string message, string? page, CancellationToken ct = default)
    {
        if (!Enum.IsDefined(kind)) return FeedbackResult.Fail("Escolha se é uma sugestão ou um bug.");

        message = (message ?? string.Empty).Trim();
        if (message.Length < FeedbackRules.MinMessageLength)
            return FeedbackResult.Fail($"Escreva pelo menos {FeedbackRules.MinMessageLength} caracteres.");
        if (message.Length > FeedbackRules.MaxMessageLength)
            return FeedbackResult.Fail($"Máximo de {FeedbackRules.MaxMessageLength} caracteres.");

        var (today, _) = Today();
        var post = new FeedbackPost
        {
            UserId = userId,
            Kind = kind,
            Message = message,
            Page = CleanPage(page),
            Day = today,
            CreatedAt = DateTime.UtcNow,
        };

        try
        {
            await mongo.FeedbackPosts.InsertOneAsync(post, cancellationToken: ct);
        }
        catch (MongoWriteException ex) when (ex.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            return FeedbackResult.Fail("Você já enviou hoje. Dá para mandar outro amanhã.");
        }
        return new FeedbackResult(ToDto(post), null);
    }

    public async Task<CursorPage<FeedbackPostDto>> ListMineAsync(Guid userId, string? cursor, int limit, CancellationToken ct = default)
    {
        var page = await PageAsync(F.Eq(p => p.UserId, userId), cursor, limit, ct);
        return new CursorPage<FeedbackPostDto>(page.Items.Select(ToDto).ToList(), page.NextCursor);
    }

    // ===== Admin =====

    public async Task<AdminFeedbackCounts> GetCountsAsync(CancellationToken ct = default)
    {
        var open = await mongo.FeedbackPosts.CountDocumentsAsync(F.Eq(p => p.Status, FeedbackStatus.Open), cancellationToken: ct);
        var answered = await mongo.FeedbackPosts.CountDocumentsAsync(F.Eq(p => p.Status, FeedbackStatus.Answered), cancellationToken: ct);
        return new AdminFeedbackCounts(open, answered);
    }

    public async Task<CursorPage<AdminFeedbackItemDto>> ListAsync(FeedbackStatus? status, string? cursor, int limit, CancellationToken ct = default)
    {
        var filter = status is { } s ? F.Eq(p => p.Status, s) : F.Empty;
        var page = await PageAsync(filter, cursor, limit, ct);

        // Autores da página numa consulta só ao Postgres (não há join entre os bancos).
        var ids = page.Items.Select(p => p.UserId).Distinct().ToList();
        var authors = await db.UserProfiles.AsNoTracking()
            .Where(u => ids.Contains(u.Id))
            .Select(u => new { u.Id, u.GitHubUsername, u.DisplayName, u.AvatarUrl })
            .ToDictionaryAsync(u => u.Id, ct);

        var items = page.Items.Select(p =>
        {
            authors.TryGetValue(p.UserId, out var a);
            return new AdminFeedbackItemDto(ToDto(p), p.UserId, a?.GitHubUsername, a?.DisplayName, a?.AvatarUrl);
        }).ToList();

        return new CursorPage<AdminFeedbackItemDto>(items, page.NextCursor);
    }

    public async Task<FeedbackResult> ReplyAsync(Guid adminUserId, Guid postId, string reply, CancellationToken ct = default)
    {
        if (!await adminUsers.IsAdminAsync(adminUserId, ct)) return FeedbackResult.Fail("Apenas administradores podem responder.");

        reply = (reply ?? string.Empty).Trim();
        if (reply.Length == 0) return FeedbackResult.Fail("Escreva a resposta.");
        if (reply.Length > FeedbackRules.MaxReplyLength) return FeedbackResult.Fail($"Máximo de {FeedbackRules.MaxReplyLength} caracteres.");

        var updated = await mongo.FeedbackPosts.FindOneAndUpdateAsync(
            F.Eq(p => p.Id, postId),
            Builders<FeedbackPost>.Update
                .Set(p => p.Reply, reply)
                .Set(p => p.Status, FeedbackStatus.Answered)
                .Set(p => p.RepliedBy, adminUserId)
                .Set(p => p.RepliedAt, DateTime.UtcNow),
            new FindOneAndUpdateOptions<FeedbackPost> { ReturnDocument = ReturnDocument.After }, ct);

        return updated is null ? FeedbackResult.Fail("Envio não encontrado.") : new FeedbackResult(ToDto(updated), null);
    }

    // ===== Comum =====

    /// <summary>Mais novos primeiro, keyset em (createdAt, _id); os índices cobrem filtro + ordenação.</summary>
    private async Task<CursorPage<FeedbackPost>> PageAsync(FilterDefinition<FeedbackPost> filter, string? cursor, int limit, CancellationToken ct)
    {
        limit = KeysetCursor.ClampLimit(limit);
        if (KeysetCursor.TryDecode(cursor, out var createdAt, out var id))
            filter &= F.Lt(p => p.CreatedAt, createdAt) | (F.Eq(p => p.CreatedAt, createdAt) & F.Lt(p => p.Id, id));

        var rows = await mongo.FeedbackPosts.Find(filter)
            .Sort(Builders<FeedbackPost>.Sort.Descending(p => p.CreatedAt).Descending(p => p.Id))
            .Limit(limit + 1)
            .ToListAsync(ct);

        string? next = null;
        if (rows.Count > limit)
        {
            rows.RemoveAt(limit);
            next = KeysetCursor.Encode(rows[^1].CreatedAt, rows[^1].Id);
        }
        return new CursorPage<FeedbackPost>(rows, next);
    }

    /// <summary>Dia de hoje no fuso do Argos ("yyyy-MM-dd") e quando começa o próximo (UTC).</summary>
    private (string Day, DateTime NextDayUtc) Today()
    {
        var local = options.ToLocal(DateTime.UtcNow);
        var tomorrow = DateTime.SpecifyKind(local.Date.AddDays(1), DateTimeKind.Unspecified);
        DateTime nextUtc;
        try { nextUtc = TimeZoneInfo.ConvertTimeToUtc(tomorrow, options.TimeZone); }
        catch (ArgumentException) { nextUtc = DateTime.UtcNow.Date.AddDays(1); } // horário inexistente (horário de verão)
        return (local.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), nextUtc);
    }

    /// <summary>Guarda só o caminho (sem query, que pode ter dados) e com tamanho limitado.</summary>
    private static string? CleanPage(string? page)
    {
        if (string.IsNullOrWhiteSpace(page)) return null;
        var path = page.Trim();
        var cut = path.IndexOfAny(['?', '#']);
        if (cut >= 0) path = path[..cut];
        if (!path.StartsWith('/') || path.StartsWith("//", StringComparison.Ordinal)) return null;
        return path.Length > FeedbackRules.MaxPageLength ? path[..FeedbackRules.MaxPageLength] : path;
    }

    private static FeedbackPostDto ToDto(FeedbackPost p) =>
        new(p.Id, p.Kind, p.Message, p.Page, p.Status, p.Reply, p.RepliedAt, p.CreatedAt);
}
