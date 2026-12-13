namespace OlimposHub.Web.Hosting;

/// <summary>
/// Separa o que cada endereço atende (só age quando <see cref="SiteHosts.Enabled"/>):
///   olimposhub.tech        → landing do hub, /entrar, /auth/*, /signin-github e arquivos; o resto (/painel...) vai para o Argos.
///   argos.olimposhub.tech  → "/" mostra a landing do Argos; /entrar e /auth/login vão para o login central.
/// Precisa rodar ANTES do UseRouting (troca o caminho da raiz do Argos).
/// </summary>
public static class SiteHostsMiddleware
{
    public static IApplicationBuilder UseSiteHosts(this IApplicationBuilder app)
    {
        var sites = app.ApplicationServices.GetRequiredService<SiteHosts>();
        if (!sites.Enabled) return app;

        return app.Use(async (http, next) =>
        {
            var path = http.Request.Path.Value ?? "/";

            if (sites.IsMain(http))
            {
                if (path.Equals("/argos", StringComparison.OrdinalIgnoreCase))
                {
                    http.Response.Redirect(sites.ArgosLanding(), permanent: true);
                    return;
                }
                if (!ServedByMain(path))
                {
                    // Páginas do sistema (/painel, /projetos, /database/exportar...) moram no Argos.
                    http.Response.Redirect(sites.Argos(path + http.Request.QueryString));
                    return;
                }
            }
            else if (sites.IsArgos(http))
            {
                if (path == "/")
                {
                    http.Request.Path = "/argos"; // a raiz do Argos é a landing do Argos (mesma página de /argos)
                }
                else if (path.Equals("/entrar", StringComparison.OrdinalIgnoreCase)
                         || path.Equals("/auth/login", StringComparison.OrdinalIgnoreCase))
                {
                    // Login é central (um só callback no GitHub). O retorno vira endereço completo do Argos.
                    var key = path.Equals("/entrar", StringComparison.OrdinalIgnoreCase) ? "ReturnUrl" : "returnUrl";
                    var returnUrl = http.Request.Query[key].ToString();
                    var absolute = returnUrl.StartsWith('/') && sites.IsSafeReturnUrl(returnUrl) ? sites.Argos(returnUrl) : sites.Painel;
                    var query = $"?{key}={Uri.EscapeDataString(absolute)}";
                    var erro = http.Request.Query["erro"].ToString();
                    if (erro.Length > 0) query += $"&erro={Uri.EscapeDataString(erro)}";
                    http.Response.Redirect(sites.Main(path + query));
                    return;
                }
            }

            await next(http);
        });
    }

    private static readonly string[] MainPages = ["/", "/entrar", "/not-found", "/error", "/signin-github"];
    private static readonly string[] MainPrefixes = ["/auth/", "/_framework/", "/_content/", "/_blazor", "/css/", "/js/", "/images/"];

    private static bool ServedByMain(string path)
    {
        if (MainPages.Contains(path, StringComparer.OrdinalIgnoreCase)) return true;
        if (MainPrefixes.Any(p => path.StartsWith(p, StringComparison.OrdinalIgnoreCase))) return true;
        var last = path[(path.LastIndexOf('/') + 1)..];
        return last.Contains('.'); // arquivos (favicon.svg, OlimposHub.Web.styles.css...)
    }
}
