using OlimposHub.Domain.Feedback;

namespace OlimposHub.Application.Feedback;

public sealed record FeedbackPostDto(
    Guid Id,
    FeedbackKind Kind,
    string Message,
    string? Page,
    FeedbackStatus Status,
    string? Reply,
    DateTime? RepliedAt,
    DateTime CreatedAt);

/// <summary>Pode enviar hoje? Se não, quando volta a poder (início do próximo dia no fuso do Argos).</summary>
public sealed record FeedbackQuota(bool CanPostToday, DateTime NextAllowedAtUtc);

public sealed record FeedbackResult(FeedbackPostDto? Post, string? Error)
{
    public bool Ok => Error is null;
    public static FeedbackResult Fail(string error) => new(null, error);
}

/// <summary>Item da lista do admin: o envio + quem mandou (vem do Postgres).</summary>
public sealed record AdminFeedbackItemDto(
    FeedbackPostDto Post,
    Guid UserId,
    string? GitHubUsername,
    string? DisplayName,
    string? AvatarUrl);

public sealed record AdminFeedbackCounts(long Open, long Answered);
