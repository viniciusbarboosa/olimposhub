using Microsoft.EntityFrameworkCore;
using OlimposHub.Application.Interfaces;
using OlimposHub.Domain.Entities;
using OlimposHub.Infrastructure.Persistence;

namespace OlimposHub.Infrastructure.Services;

public class UserSyncService(OlimposDbContext db) : IUserSyncService
{
    public async Task<UserProfile> SyncGitHubUserAsync(
        string externalId,
        string username,
        string displayName,
        string email,
        string? avatarUrl)
    {
        var user = await db.UserProfiles.FirstOrDefaultAsync(u => u.ExternalSubjectId == externalId);
        var now = DateTime.UtcNow;

        if (user is null)
        {
            user = new UserProfile
            {
                ExternalSubjectId = externalId,
                CreatedAt = now
            };
            db.UserProfiles.Add(user);
        }

        // Dados do GitHub podem mudar (username, avatar...): atualiza a cada login.
        user.GitHubUsername = username;
        user.DisplayName = string.IsNullOrWhiteSpace(displayName) ? username : displayName;
        user.Email = email;
        user.AvatarUrl = avatarUrl;
        user.UpdatedAt = now;

        await db.SaveChangesAsync();
        return user;
    }
}
