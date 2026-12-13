namespace OlimposHub.Web.Hosting;

/// <summary>
/// Endereços do site em produção (subdomínios do mesmo domínio):
///   Sites:MainHost  = olimposhub.tech        → landing do hub, login central (/entrar, /auth/login, /signin-github)
///   Sites:ArgosHost = argos.olimposhub.tech  → landing do Argos na raiz + o sistema (/painel, /projetos...)
/// O cookie de login é gravado para ".MainHost" e vale em todos os subdomínios (Argos hoje, outros módulos depois).
/// Sem os dois configurados (desenvolvimento) fica tudo num endereço só, com links relativos: comportamento de sempre.
/// </summary>
public sealed class SiteHosts
{
    public string? MainHost { get; }
    public string? ArgosHost { get; }

    /// <summary>true quando landing/login e Argos ficam em endereços diferentes.</summary>
    public bool Enabled { get; }

    /// <summary>Domínio do cookie de login e do tema (".olimposhub.tech"); null = só o endereço atual.</summary>
    public string? CookieDomain { get; }

    public SiteHosts(IConfiguration configuration)
    {
        MainHost = Normalize(configuration["Sites:MainHost"]);
        ArgosHost = Normalize(configuration["Sites:ArgosHost"]);
        Enabled = MainHost is not null && ArgosHost is not null && ArgosHost != MainHost;

        if (Enabled && !ArgosHost!.EndsWith("." + MainHost, StringComparison.Ordinal))
            throw new InvalidOperationException($"Sites:ArgosHost ({ArgosHost}) precisa ser subdomínio de Sites:MainHost ({MainHost}).");

        CookieDomain = Enabled ? "." + MainHost : null;
    }

    public bool IsMain(HttpContext http) => Enabled && HostOf(http) == MainHost;
    public bool IsArgos(HttpContext http) => Enabled && HostOf(http) == ArgosHost;

    /// <summary>Caminho no endereço principal (landing do hub, login).</summary>
    public string Main(string pathAndQuery) => Enabled ? $"https://{MainHost}{pathAndQuery}" : pathAndQuery;

    /// <summary>Caminho no endereço do Argos (sistema).</summary>
    public string Argos(string pathAndQuery) => Enabled ? $"https://{ArgosHost}{pathAndQuery}" : pathAndQuery;

    /// <summary>Landing do Argos: raiz do subdomínio em produção, /argos em desenvolvimento. Fragmento opcional ("#mocks").</summary>
    public string ArgosLanding(string fragment = "") => Enabled ? $"https://{ArgosHost}/{fragment}" : $"/argos{fragment}";

    public string Painel => Argos("/painel");

    public string LoginPage => Main("/entrar");

    /// <summary>Entrar/criar conta direto no GitHub e cair no painel do Argos.</summary>
    public string SignUpUrl => Main($"/auth/login?returnUrl={Uri.EscapeDataString(Painel)}");

    /// <summary>
    /// Para onde é seguro voltar depois do login (evita "open redirect"): caminho local ("/projetos")
    /// ou, em produção, https em um dos nossos endereços (o domínio principal ou um subdomínio dele).
    /// </summary>
    public bool IsSafeReturnUrl(string? url)
    {
        if (string.IsNullOrEmpty(url)) return false;
        if (url[0] == '/') return url.Length == 1 || (url[1] != '/' && url[1] != '\\');
        if (!Enabled) return false;
        return Uri.TryCreate(url, UriKind.Absolute, out var uri)
               && uri.Scheme == Uri.UriSchemeHttps
               && string.IsNullOrEmpty(uri.UserInfo)
               && uri.IsDefaultPort
               && (uri.Host == MainHost || uri.Host.EndsWith("." + MainHost, StringComparison.Ordinal));
    }

    private static string HostOf(HttpContext http) => http.Request.Host.Host.ToLowerInvariant();

    private static string? Normalize(string? host) =>
        string.IsNullOrWhiteSpace(host) ? null : host.Trim().TrimEnd('/').ToLowerInvariant();
}
