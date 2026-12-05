using OlimposHub.Domain.Entities;
using System;
using System.Collections.Generic;
using System.Text;

namespace OlimposHub.Application.Interfaces;

public interface IUserSyncService
{
    Task<UserProfile> SyncGitHubUserAsync(
        string externalId,
        string username,
        string displayName,
        string email,
        string? avatarUrl);
}
