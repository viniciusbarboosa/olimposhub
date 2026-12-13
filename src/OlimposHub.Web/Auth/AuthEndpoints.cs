using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using OlimposHub.Web.Hosting;

namespace OlimposHub.Web.Auth;

public static class AuthEndpoints
{
    private const string GitHubScheme = "GitHub";

    /// <summary>
    /// Login/logout são endpoints HTTP (não componentes Blazor), porque precisam redirecionar
    /// para o GitHub e gravar/apagar o cookie na resposta.
    /// </summary>
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/auth");

        // GET /auth/login?returnUrl=/painel → redireciona para o GitHub. Só volta para endereços nossos (SiteHosts.IsSafeReturnUrl: evita "open redirect").
        group.MapGet("/login", async (HttpContext http, IAuthenticationSchemeProvider schemes, SiteHosts sites, string? returnUrl) =>
        {
            if (await schemes.GetSchemeAsync(GitHubScheme) is null)
                return Results.LocalRedirect("/entrar?erro=github-nao-configurado");

            var properties = new AuthenticationProperties { RedirectUri = sites.IsSafeReturnUrl(returnUrl) ? returnUrl : sites.Painel };
            return Results.Challenge(properties, [GitHubScheme]);
        });

        // POST /auth/logout (form com antiforgery) → apaga o cookie e volta para a landing.
        // O parâmetro [FromForm] faz o ASP.NET exigir o token antiforgery do formulário.
        group.MapPost("/logout", async (HttpContext http, SiteHosts sites, [FromForm] string? returnUrl) =>
        {
            await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Results.Redirect(sites.IsSafeReturnUrl(returnUrl) ? returnUrl! : "/");
        });

        return app;
    }

}
