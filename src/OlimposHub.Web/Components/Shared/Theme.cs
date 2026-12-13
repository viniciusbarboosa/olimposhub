namespace OlimposHub.Web.Components.Shared;

/// <summary>
/// Tema claro/escuro salvo em cookie (não em localStorage): assim o servidor já devolve o
/// &lt;html class="dark"&gt; certo em toda página (landing, login e sistema). Sem isso a navegação
/// "enhanced" do Blazor reescreve o &lt;html&gt; e o tema some ao trocar de página.
/// O cookie é gravado por wwwroot/js/olimpos.js ([data-theme-toggle]).
/// </summary>
public static class Theme
{
    public const string CookieName = "olimpos.theme";

    /// <summary>true = escuro, false = claro, null = ainda não escolheu (segue o sistema operacional).</summary>
    public static bool? FromRequest(HttpContext? http) =>
        http?.Request.Cookies[CookieName] switch
        {
            "dark" => true,
            "light" => false,
            _ => null,
        };
}
