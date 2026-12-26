using OlimposHub.Application.Paging;
using OlimposHub.Domain.Enums;

namespace OlimposHub.Application.Admin;

public sealed record AdminUserDto(
    Guid Id,
    string GitHubUsername,
    string DisplayName,
    string Email,
    string? AvatarUrl,
    UserRole Role,
    DateTime CreatedAt,
    DateTime UpdatedAt);

public sealed record AdminUserStats(int Total, int Admins, int NewLast7Days);

public sealed record AdminOpResult(string? Error)
{
    public bool Ok => Error is null;
    public static readonly AdminOpResult Success = new((string?)null);
}

/// <summary>
/// Usuários pela área /admin. O papel é sempre lido do <b>banco</b> (não do cookie):
/// quem é promovido ganha acesso na hora e quem é rebaixado perde na hora.
/// </summary>
public interface IAdminUserService
{
    Task<bool> IsAdminAsync(Guid userId, CancellationToken ct = default);

    Task<AdminUserStats> GetStatsAsync(CancellationToken ct = default);

    /// <summary>Mais novos primeiro, paginado por cursor (created_at + id).</summary>
    Task<CursorPage<AdminUserDto>> ListAsync(string? cursor, int limit, CancellationToken ct = default);

    /// <summary>Promove ou rebaixa. Não deixa o admin rebaixar a si mesmo (evita ficar sem nenhum admin).</summary>
    Task<AdminOpResult> SetRoleAsync(Guid adminUserId, Guid targetUserId, UserRole role, CancellationToken ct = default);
}
