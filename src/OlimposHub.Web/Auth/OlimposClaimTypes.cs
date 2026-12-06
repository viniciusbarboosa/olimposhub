namespace OlimposHub.Web.Auth;

/// <summary>
/// Claims próprias do OlimposHub gravadas no cookie de login.
/// Nome, e-mail e papel usam os tipos padrão (ClaimTypes.Name, ClaimTypes.Email, ClaimTypes.Role).
/// </summary>
public static class OlimposClaimTypes
{
    /// <summary>Id do usuário na tabela user_profiles (Guid).</summary>
    public const string UserId = "olimpos:user_id";

    /// <summary>Login do GitHub (ex.: "octocat").</summary>
    public const string GitHubUsername = "olimpos:github_username";

    /// <summary>URL do avatar do GitHub.</summary>
    public const string AvatarUrl = "olimpos:avatar_url";
}
