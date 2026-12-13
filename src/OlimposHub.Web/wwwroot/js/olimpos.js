// Interações leves da interface (substitui o Alpine.js do template).
// Usa delegação de eventos no document: funciona em páginas estáticas e interativas do Blazor,
// e continua funcionando quando o Blazor re-renderiza os componentes.
//
//  [data-theme-toggle]     alterna modo claro/escuro (classe .dark no <html>, salvo no cookie olimpos.theme,
//                          que o servidor lê para já entregar a página no tema certo: Components/Shared/Theme.cs)
//  [data-sidebar-toggle]   abre (mobile) / recolhe (desktop) a sidebar (classe .sidebar-toggled no <html>)
//  [data-sidebar-close]    fecha a sidebar (backdrop do mobile)
//  [data-dropdown]         container de dropdown; [data-dropdown-trigger] abre/fecha (atributo data-open)
//  [data-copy="texto"]     copia o texto para a área de transferência (marca data-copied por 1,5s)
(() => {
    const root = document.documentElement;
    const isMobile = () => window.innerWidth < 1280; // breakpoint xl do Tailwind

    const themeCookie = "olimpos.theme";
    const savedDark = () => {
        const value = document.cookie.split("; ").find((c) => c.startsWith(themeCookie + "="))?.split("=")[1];
        return value === undefined ? null : value === "dark";
    };
    const applyTheme = (dark) => root.classList.toggle("dark", dark);
    const saveTheme = (dark) => {
        // Em produção vale para o domínio todo (meta olimpos-cookie-domain, ex.: ".olimposhub.tech").
        const domain = document.querySelector("meta[name=olimpos-cookie-domain]")?.content;
        if (domain) document.cookie = `${themeCookie}=; path=/; max-age=0`; // apaga o antigo, só deste endereço
        document.cookie = `${themeCookie}=${dark ? "dark" : "light"}; path=/; max-age=31536000; SameSite=Lax${domain ? "; domain=" + domain : ""}`;
    };

    // Segurança extra: depois de uma navegação "enhanced" do Blazor, garante o tema do cookie no <html>.
    window.Blazor?.addEventListener?.("enhancedload", () => {
        const dark = savedDark();
        if (dark !== null) applyTheme(dark);
    });

    const closeDropdowns = (except) => {
        document.querySelectorAll("[data-dropdown][data-open]").forEach((dropdown) => {
            if (dropdown === except) return;
            dropdown.removeAttribute("data-open");
            dropdown.querySelector("[data-dropdown-trigger]")?.setAttribute("aria-expanded", "false");
        });
    };

    document.addEventListener("click", (event) => {
        const target = event.target instanceof Element ? event.target : null;
        if (!target) return;

        const copy = target.closest("[data-copy]");
        if (copy) {
            navigator.clipboard?.writeText(copy.getAttribute("data-copy") ?? "").then(() => {
                copy.setAttribute("data-copied", "");
                setTimeout(() => copy.removeAttribute("data-copied"), 1500);
            });
            return;
        }

        if (target.closest("[data-theme-toggle]")) {
            const dark = !root.classList.contains("dark");
            // Troca tudo de uma vez: sem isso cada elemento com "transition" muda de cor no seu próprio tempo.
            root.classList.add("theme-switching");
            applyTheme(dark);
            requestAnimationFrame(() => requestAnimationFrame(() => root.classList.remove("theme-switching")));
            saveTheme(dark);
            return;
        }

        if (target.closest("[data-sidebar-toggle]")) {
            event.stopPropagation();
            root.classList.toggle("sidebar-toggled");
            return;
        }

        // Backdrop, ou clique em um link da sidebar no mobile: fecha a sidebar.
        if (target.closest("[data-sidebar-close]") || (isMobile() && target.closest("aside a[href]"))) {
            root.classList.remove("sidebar-toggled");
            return;
        }

        const trigger = target.closest("[data-dropdown-trigger]");
        if (trigger) {
            const dropdown = trigger.closest("[data-dropdown]");
            const open = !dropdown.hasAttribute("data-open");
            closeDropdowns(dropdown);
            dropdown.toggleAttribute("data-open", open);
            trigger.setAttribute("aria-expanded", String(open));
            return;
        }

        // Clique fora de qualquer dropdown fecha todos.
        if (!target.closest("[data-dropdown]")) closeDropdowns();
    });

    document.addEventListener("keydown", (event) => {
        if (event.key === "Escape") {
            closeDropdowns();
            if (isMobile()) root.classList.remove("sidebar-toggled");
        }
    });
})();
