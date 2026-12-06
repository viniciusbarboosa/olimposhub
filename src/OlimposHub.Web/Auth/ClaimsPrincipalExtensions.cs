using System.Security.Claims;

namespace OlimposHub.Web.Auth;

public static class ClaimsPrincipalExtensions
{
    /// <summary>Id do usuário logado (user_profiles.Id), gravado no cookie no login.</summary>
    public static Guid GetUserId(this ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue(OlimposClaimTypes.UserId), out var id)
            ? id
            : throw new InvalidOperationException("Usuário sem a claim olimpos:user_id (faça login novamente).");
}
