using Microsoft.EntityFrameworkCore;
using OlimposHub.Application.Admin;
using OlimposHub.Application.Paging;
using OlimposHub.Domain.Enums;
using OlimposHub.Infrastructure.Persistence;

namespace OlimposHub.Infrastructure.Admin;

public sealed class AdminUserService(OlimposDbContext db) : IAdminUserService
{
    public Task<bool> IsAdminAsync(Guid userId, CancellationToken ct = default) =>
        db.UserProfiles.AnyAsync(u => u.Id == userId && u.Role == UserRole.Admin, ct);

    public async Task<AdminUserStats> GetStatsAsync(CancellationToken ct = default)
    {
        var since = DateTime.UtcNow.AddDays(-7);
        var total = await db.UserProfiles.CountAsync(ct);
        var admins = await db.UserProfiles.CountAsync(u => u.Role == UserRole.Admin, ct);
        var recent = await db.UserProfiles.CountAsync(u => u.CreatedAt >= since, ct); // índice (created_at, id)
        return new AdminUserStats(total, admins, recent);
    }

    public async Task<CursorPage<AdminUserDto>> ListAsync(string? cursor, int limit, CancellationToken ct = default)
    {
        limit = KeysetCursor.ClampLimit(limit);
        var query = db.UserProfiles.AsNoTracking();

        // Keyset: (created_at, id) < (último da página anterior). Usa o índice (created_at, id).
        if (KeysetCursor.TryDecode(cursor, out var createdAt, out var id))
            query = query.Where(u => EF.Functions.LessThan(
                ValueTuple.Create(u.CreatedAt, u.Id), ValueTuple.Create(createdAt, id)));

        var rows = await query
            .OrderByDescending(u => u.CreatedAt).ThenByDescending(u => u.Id)
            .Take(limit + 1)
            .Select(u => new AdminUserDto(u.Id, u.GitHubUsername, u.DisplayName, u.Email, u.AvatarUrl, u.Role, u.CreatedAt, u.UpdatedAt))
            .ToListAsync(ct);

        string? next = null;
        if (rows.Count > limit)
        {
            rows.RemoveAt(limit);
            next = KeysetCursor.Encode(rows[^1].CreatedAt, rows[^1].Id);
        }
        return new CursorPage<AdminUserDto>(rows, next);
    }

    public async Task<AdminOpResult> SetRoleAsync(Guid adminUserId, Guid targetUserId, UserRole role, CancellationToken ct = default)
    {
        if (!Enum.IsDefined(role)) return new AdminOpResult("Papel inválido.");
        if (!await IsAdminAsync(adminUserId, ct)) return new AdminOpResult("Apenas administradores podem mudar papéis.");
        if (adminUserId == targetUserId && role != UserRole.Admin)
            return new AdminOpResult("Você não pode remover o seu próprio acesso de admin. Peça para outro admin.");

        var updated = await db.UserProfiles
            .Where(u => u.Id == targetUserId)
            .ExecuteUpdateAsync(s => s
                .SetProperty(u => u.Role, role)
                .SetProperty(u => u.UpdatedAt, DateTime.UtcNow), ct);

        return updated == 0 ? new AdminOpResult("Usuário não encontrado.") : AdminOpResult.Success;
    }
}
