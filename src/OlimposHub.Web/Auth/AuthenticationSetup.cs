using System.Security.Claims;
using AspNet.Security.OAuth.GitHub;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OAuth;
using OlimposHub.Application.Interfaces;
using OlimposHub.Web.Hosting;

namespace OlimposHub.Web.Auth;

public static class AuthenticationSetup
{
    /// <summary>
    /// Cookie Auth (sessão do usuário) + GitHub OAuth (como o usuário prova quem é).
    /// Fluxo: /auth/login → GitHub → /signin-github → OnCreatingTicket (sincroniza user_profiles) → cookie gravado.
    /// </summary>
    public static IServiceCollection AddOlimposAuthentication(
        this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        var clientId = configuration["Authentication:GitHub:ClientId"];
        var clientSecret = configuration["Authentication:GitHub:ClientSecret"];
        var gitHubConfigured = !string.IsNullOrWhiteSpace(clientId) && !string.IsNullOrWhiteSpace(clientSecret);

        // Em produção, sem as chaves do GitHub ninguém consegue entrar: melhor falhar ao subir.
        // Em desenvolvimento a app sobe mesmo assim (a landing mostra um aviso ao clicar em entrar).
        if (!gitHubConfigured && !environment.IsDevelopment())
        {
            throw new InvalidOperationException(
                "Authentication:GitHub:ClientId/ClientSecret não configurados " +
                "(variáveis Authentication__GitHub__ClientId e Authentication__GitHub__ClientSecret).");
        }

        // Em produção o cookie vale para o domínio e todos os subdomínios (.olimposhub.tech): um login só para o hub,
        // o Argos e os próximos módulos. Em desenvolvimento fica só no localhost.
        var cookieDomain = new SiteHosts(configuration).CookieDomain;

        var auth = services
            .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
            .AddCookie(options =>
            {
                // Nome trocado junto com o Domain (era "olimpos.auth", só do endereço antigo): evita dois cookies de login brigando.
                options.Cookie.Name = "olimpos.session";
                options.Cookie.Domain = cookieDomain;
                options.Cookie.HttpOnly = true;
                options.Cookie.SameSite = SameSiteMode.Lax; // Lax é necessário para o retorno do GitHub funcionar
                options.LoginPath = "/entrar";              // não logado tentando abrir página protegida → tela de login
                options.AccessDeniedPath = "/";
                options.ExpireTimeSpan = TimeSpan.FromDays(14);
                options.SlidingExpiration = true;
            });

        if (gitHubConfigured)
        {
            auth.AddGitHub(options =>
            {
                options.ClientId = clientId!;
                options.ClientSecret = clientSecret!;
                options.CallbackPath = "/signin-github";   // precisa ser igual ao "Authorization callback URL" no GitHub

                // APENAS o e-mail: nunca pedir acesso a repositórios.
                options.Scope.Clear();
                options.Scope.Add("user:email");

                options.Events.OnCreatingTicket = SyncUserAndBuildClaimsAsync;

                // Usuário clicou em "Cancel" no GitHub, ou o retorno falhou: volta para a tela de login com aviso
                // (sem isso o ASP.NET mostraria uma página de exceção).
                options.Events.OnRemoteFailure = context =>
                {
                    context.Response.Redirect("/entrar?erro=falha-no-login");
                    context.HandleResponse();
                    return Task.CompletedTask;
                };
            });
        }

        services.AddAuthorization();
        services.AddCascadingAuthenticationState();

        return services;
    }

    /// <summary>
    /// Roda uma vez por login, logo depois que o GitHub devolve os dados do usuário.
    /// Grava/atualiza o user_profiles e troca as claims do GitHub pelas claims do OlimposHub.
    /// </summary>
    private static async Task SyncUserAndBuildClaimsAsync(OAuthCreatingTicketContext context)
    {
        var gitHubId = context.Identity?.FindFirst(ClaimTypes.NameIdentifier)?.Value
            ?? throw new InvalidOperationException("O GitHub não retornou o id do usuário.");
        var login = context.Identity.FindFirst(ClaimTypes.Name)?.Value ?? string.Empty;
        var displayName = context.Identity.FindFirst(GitHubAuthenticationConstants.Claims.Name)?.Value ?? login;
        var email = context.Identity.FindFirst(ClaimTypes.Email)?.Value ?? string.Empty;
        var avatarUrl = context.User.TryGetProperty("avatar_url", out var avatar) ? avatar.GetString() : null;

        // Serviço Scoped: pega da requisição atual (aqui não dá para injetar pelo construtor).
        var userSync = context.HttpContext.RequestServices.GetRequiredService<IUserSyncService>();
        var user = await userSync.SyncGitHubUserAsync(gitHubId, login, displayName, email, avatarUrl);

        // Monta a identidade do cookie só com o que o OlimposHub usa.
        var identity = new ClaimsIdentity(context.Identity.AuthenticationType, ClaimTypes.Name, ClaimTypes.Role);
        identity.AddClaim(new Claim(OlimposClaimTypes.UserId, user.Id.ToString()));
        identity.AddClaim(new Claim(ClaimTypes.Name, user.DisplayName));
        identity.AddClaim(new Claim(OlimposClaimTypes.GitHubUsername, user.GitHubUsername));
        identity.AddClaim(new Claim(ClaimTypes.Role, user.Role.ToString()));
        if (!string.IsNullOrEmpty(user.Email))
            identity.AddClaim(new Claim(ClaimTypes.Email, user.Email));
        if (!string.IsNullOrEmpty(user.AvatarUrl))
            identity.AddClaim(new Claim(OlimposClaimTypes.AvatarUrl, user.AvatarUrl));

        context.Principal = new ClaimsPrincipal(identity);
    }
}
