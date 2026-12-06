using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;

namespace OlimposHub.Web.Auth;

public static class AuthEndpoints
{
    private const string GitHubScheme = "GitHub";
    private const string DefaultReturnUrl = "/painel";

    /// <summary>
    /// Login/logout são endpoints HTTP (não componentes Blazor), porque precisam redirecionar
    /// para o GitHub e gravar/apagar o cookie na resposta.
    /// </summary>
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/auth");

        // GET /auth/login?returnUrl=/painel → redireciona para o GitHub.
        group.MapGet("/login", async (HttpContext http, IAuthenticationSchemeProvider schemes, string? returnUrl) =>
        {
            if (await schemes.GetSchemeAsync(GitHubScheme) is null)
                return Results.LocalRedirect("/?erro=github-nao-configurado");

            var properties = new AuthenticationProperties { RedirectUri = SafeReturnUrl(returnUrl) };
            return Results.Challenge(properties, [GitHubScheme]);
        });

        // POST /auth/logout (form com antiforgery) → apaga o cookie e volta para a landing.
        // O parâmetro [FromForm] faz o ASP.NET exigir o token antiforgery do formulário.
        group.MapPost("/logout", async (HttpContext http, [FromForm] string? returnUrl) =>
        {
            await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Results.LocalRedirect(returnUrl is { Length: > 0 } && IsLocalUrl(returnUrl) ? returnUrl : "/");
        });

        return app;
    }

    // Evita "open redirect": só aceita caminhos locais como /painel (nunca https://site-malicioso.com).
    private static string SafeReturnUrl(string? returnUrl) =>
        !string.IsNullOrEmpty(returnUrl) && IsLocalUrl(returnUrl) ? returnUrl : DefaultReturnUrl;

    private static bool IsLocalUrl(string url) =>
        url.StartsWith('/') && !url.StartsWith("//") && !url.StartsWith("/\\");
}
