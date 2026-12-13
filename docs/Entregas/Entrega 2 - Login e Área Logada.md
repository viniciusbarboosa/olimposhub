---
tags: [entrega, login, front-end]
entrega: 2
data: 2026-12-05
status: concluída
---
# Guia de Atualizações 2: Login com GitHub, Landing e Área Logada

> [!note] Atualizado na [[Entrega 7 - Landings, Tema e Endereços]] (dez/2026)
> Este guia mostra como a entrega 2 foi feita. Depois mudou:
> - o login saiu da landing para a tela **`/entrar`** (é o `LoginPath`; erros chegam em `/entrar?erro=...`);
> - o cookie de login virou **`olimpos.session`**, com `Domain=.olimposhub.tech` em produção (um login para todos os subdomínios);
> - o tema escuro é salvo no **cookie `olimpos.theme`**, não mais no `localStorage`;
> - em produção, `olimposhub.tech` é a landing do hub e `argos.olimposhub.tech` é o Argos.

> Continuação da [[Entrega 1 - Banco e Backend]] (que cobre banco, DI e migrations).
> Aqui está **tudo o que mudou** nesta etapa, por quê, e como as peças se conectam.
> Leia com o código aberto ao lado: cada seção aponta o arquivo real.

---

## 0. Resumo em uma frase

O usuário abre a **landing** (`/`), clica em **Continuar com GitHub**, o GitHub confirma quem ele é, o OlimposHub
**grava/atualiza** o usuário no Postgres, cria um **cookie de login** e mostra o **painel** (`/painel`) com sidebar,
header e o usuário logado; **Sair** apaga o cookie.

---

## 1. O que foi feito (checklist)

| Área | O que | Onde |
|---|---|---|
| Login | GitHub OAuth + Cookie Auth, escopo só `user:email` | `Web/Auth/AuthenticationSetup.cs` |
| Login | Endpoints `GET /auth/login` e `POST /auth/logout` | `Web/Auth/AuthEndpoints.cs` |
| Login | Claims próprias do OlimposHub | `Web/Auth/OlimposClaimTypes.cs` |
| Login | Sincroniza o usuário no banco a cada login | usa `IUserSyncService` (etapa anterior) |
| Proxy/VPS | `UseForwardedHeaders` + `DataProtection` | `Web/Program.cs` |
| Front | Landing do Argos + card de login | `Components/Pages/Public/Landing.razor` |
| Front | Painel com usuário logado | `Components/Pages/App/Painel.razor` |
| Front | Sidebar, header, menu do usuário, botão Sair | `Components/Layout/*`, `Components/Shared/*` |
| Front | Páginas de erro e 404 no novo visual | `Components/Pages/Public/Error.razor`, `NotFound.razor` |
| Estilo | Tailwind v4 com o tema do template TailAdmin | `Web/Styles/app.css`, `Web/package.json` |
| Estilo | Tailwind roda sozinho no build do .NET | `Web/OlimposHub.Web.csproj` |
| JS | Modo escuro, sidebar e dropdown (sem Alpine.js) | `Web/wwwroot/js/olimpos.js` |
| Limpeza | Removidos Bootstrap, Counter, Weather, NavMenu, Home | (apagados) |
| Docs | Regras de front/login no `CLAUDE.MD` | `CLAUDE.MD` seções 5, 7 e 8 |

---

## 2. Nova estrutura do `OlimposHub.Web`

```
src/OlimposHub.Web/
├─ Auth/
│  ├─ AuthenticationSetup.cs   ← configura Cookie + GitHub; sincroniza usuário no login
│  ├─ AuthEndpoints.cs         ← /auth/login e /auth/logout
│  └─ OlimposClaimTypes.cs     ← nomes das claims próprias
├─ Components/
│  ├─ App.razor                ← <html>; decide estático x interativo por página
│  ├─ Routes.razor             ← roteador com proteção de login (AuthorizeRouteView)
│  ├─ _Imports.razor           ← usings globais dos .razor
│  ├─ Layout/
│  │  ├─ MainLayout.razor      ← área logada: sidebar + header + conteúdo
│  │  ├─ PublicLayout.razor    ← páginas públicas (sem sidebar)
│  │  ├─ AppSidebar.razor      ← sidebar do template
│  │  ├─ SidebarLink.razor     ← item de menu (fica azul quando ativo)
│  │  ├─ SidebarGroupTitle.razor
│  │  ├─ AppHeader.razor       ← header: botão da sidebar, tema, usuário
│  │  └─ UserDropdown.razor    ← avatar + menu com "Sair"
│  ├─ Shared/                  ← peças reutilizáveis
│  │  ├─ Logo.razor, GitHubIcon.razor, ThemeToggle.razor
│  │  ├─ UserAvatar.razor      ← foto do GitHub ou iniciais
│  │  ├─ LogoutButton.razor    ← form POST com antiforgery
│  │  └─ RedirectToLogin.razor
│  └─ Pages/
│     ├─ Public/               ← PÚBLICAS: HTML estático, sem login
│     │  ├─ _Imports.razor     ← [ExcludeFromInteractiveRouting] + PublicLayout
│     │  ├─ Landing.razor  (/)
│     │  ├─ Error.razor    (/Error)
│     │  └─ NotFound.razor (/not-found)
│     └─ App/                  ← LOGADAS: interativas, exigem login
│        ├─ _Imports.razor     ← [Authorize] + MainLayout
│        └─ Painel.razor   (/painel)
├─ Styles/app.css              ← FONTE do Tailwind (edite aqui)
├─ wwwroot/
│  ├─ css/app.css              ← GERADO no build (não edite, está no .gitignore)
│  ├─ js/olimpos.js            ← interações da interface
│  ├─ images/shape/grid-01.svg ← fundo quadriculado (do template)
│  └─ favicon.svg
├─ package.json                ← dependências do Tailwind (Node)
└─ Program.cs
```

**Regra prática:** página nova da área logada vai em `Pages/App/`; ela herda login obrigatório e sidebar
automaticamente pelo `_Imports.razor` da pasta. Página pública vai em `Pages/Public/`.

---

## 3. O fluxo de login, passo a passo

```
 Navegador                 OlimposHub.Web                         GitHub
    │  1. clica "Continuar com GitHub"                                │
    │ ── GET /auth/login?returnUrl=/painel ──►                        │
    │                        2. Challenge("GitHub")                   │
    │ ◄── 302 para github.com/login/oauth/authorize?scope=user:email ─┤
    │ ─────────────── 3. usuário autoriza no GitHub ─────────────────►│
    │ ◄──── 302 para /signin-github?code=... ─────────────────────────┤
    │ ── GET /signin-github?code=... ──►                              │
    │                        4. troca o "code" por token ────────────►│
    │                           e busca perfil + e-mail ◄─────────────┤
    │                        5. OnCreatingTicket:                     │
    │                           - IUserSyncService grava user_profiles│
    │                           - monta as claims do OlimposHub       │
    │                        6. grava cookie "olimpos.auth"           │
    │ ◄── 302 para /painel (com cookie) ──                            │
    │ ── GET /painel (cookie vai junto) ──►                           │
    │ ◄── painel com o usuário logado ──                              │
```

### 3.1 Configuração (`Auth/AuthenticationSetup.cs`)

```csharp
services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)  // padrão = cookie
    .AddCookie(options => {
        options.Cookie.Name = "olimpos.auth";
        options.LoginPath = "/";                 // não logado → manda para a landing
        options.ExpireTimeSpan = TimeSpan.FromDays(14);
        options.SlidingExpiration = true;        // usando, renova
    })
    .AddGitHub(options => {
        options.ClientId = ...; options.ClientSecret = ...;  // vêm do User Secrets
        options.CallbackPath = "/signin-github";
        options.Scope.Clear();
        options.Scope.Add("user:email");          // NUNCA acesso a repositórios
        options.Events.OnCreatingTicket = SyncUserAndBuildClaimsAsync;
        options.Events.OnRemoteFailure = ...;     // cancelou no GitHub → volta com aviso
    });
```

Dois "esquemas" trabalhando juntos:
- **Cookie**: lembra quem está logado entre as requisições (é a "sessão").
- **GitHub**: só é usado no momento do login, para provar quem a pessoa é.

### 3.2 O momento-chave: `OnCreatingTicket`

Roda **uma vez por login**, logo após o GitHub devolver os dados:

```csharp
var userSync = context.HttpContext.RequestServices.GetRequiredService<IUserSyncService>();
var user = await userSync.SyncGitHubUserAsync(gitHubId, login, displayName, email, avatarUrl);
```

- Aqui **não dá para usar injeção pelo construtor** (é um evento estático), então pegamos o serviço da
  requisição atual com `RequestServices`. É a exceção à regra "sempre pelo construtor" da [[Entrega 1 - Banco e Backend]].
- Depois a identidade do GitHub é **trocada** por uma nossa, só com o que o OlimposHub usa:

| Claim | Valor | Para quê |
|---|---|---|
| `olimpos:user_id` | `user_profiles.Id` (Guid) | identificar o usuário no nosso banco (e no Mongo depois) |
| `ClaimTypes.Name` | nome de exibição | mostrar no header |
| `olimpos:github_username` | login do GitHub | link para o perfil |
| `ClaimTypes.Email` | e-mail | mostrar no menu |
| `ClaimTypes.Role` | `User` / `Admin` | `[Authorize(Roles = "Admin")]` no futuro |
| `olimpos:avatar_url` | foto do GitHub | avatar |

> ⚠️ As claims ficam **dentro do cookie**. Se você mudar o papel de alguém para `Admin` no banco,
> só vale depois que essa pessoa sair e entrar de novo.

### 3.3 Login e logout são endpoints HTTP (`Auth/AuthEndpoints.cs`), não páginas Blazor

Por quê? Login precisa **redirecionar para o GitHub** e logout precisa **apagar o cookie na resposta HTTP**.
Um componente Blazor interativo roda por SignalR (WebSocket), onde não existe "resposta HTTP" para isso.

```csharp
group.MapGet("/login", ...)   // Results.Challenge(..., ["GitHub"])
group.MapPost("/logout", async (HttpContext http, [FromForm] string? returnUrl) => { SignOutAsync(...) })
```

**Três cuidados de segurança que estão no código:**

1. **Escopo mínimo:** só `user:email` (regra do `CLAUDE.MD`).
2. **Open redirect bloqueado:** `returnUrl` só aceita caminho local (`/painel`). Sem isso, alguém mandaria
   `.../auth/login?returnUrl=https://site-falso.com` e, depois do login, a vítima cairia num site falso.
3. **Logout é POST com token antiforgery:** se fosse um link `GET /auth/logout`, qualquer site poderia
   deslogar você com `<img src="https://olimposhub/auth/logout">`. O `[FromForm]` no parâmetro faz o ASP.NET
   **exigir** o token, e o componente `LogoutButton` inclui `<AntiforgeryToken />` no formulário.
   (Testado: POST sem token → 400.)

### 3.4 Proteção das páginas

Duas camadas, ambas configuradas:

1. **Middleware** (`app.UseAuthorization()`): na primeira requisição a `/painel` sem cookie, responde
   `302 → /?ReturnUrl=%2Fpainel` antes de renderizar qualquer coisa.
2. **Blazor** (`Routes.razor` com `AuthorizeRouteView`): se durante a navegação interativa o usuário não
   estiver autorizado, o `RedirectToLogin` manda para a landing.

O `[Authorize]` vem do `Pages/App/_Imports.razor`: **toda** página dessa pasta é protegida, sem precisar lembrar.

### 3.5 E se as chaves do GitHub não estiverem configuradas?

| Ambiente | Comportamento |
|---|---|
| Development | A app sobe. Clicar em "Entrar" volta para a landing com o aviso *"login com GitHub ainda não foi configurado"*. |
| Production | A app **não sobe** (erro claro no log). Sem chave ninguém conseguiria entrar, melhor falhar cedo. |

---

## 4. Render mode: estático x interativo

Blazor Web App tem dois jeitos de entregar uma página:

| | **SSR estático** | **Interactive Server** |
|---|---|---|
| Como funciona | Servidor gera HTML e pronto | Mantém uma conexão SignalR aberta; cliques rodam C# no servidor |
| Custo no servidor | Quase zero | Memória por usuário conectado |
| Usado em | Landing, erro, 404 | Painel (área logada) |

Antes, o template deixava **tudo** interativo. Agora `App.razor` decide por página:

```csharp
private IComponentRenderMode? PageRenderMode =>
    HttpContext.AcceptsInteractiveRouting() ? InteractiveServer : null;
```

- Páginas com `[ExcludeFromInteractiveRouting]` (tudo em `Pages/Public/`) → `null` = **estático**.
- As demais → **InteractiveServer**.

**Por que importa:** a landing é a página com mais visitas (gente que nem tem conta). Sem SignalR ali,
a VPS de 8 GB aguenta muito mais acessos. (Testado: a landing não contém marcadores `<!--Blazor:` de componente interativo; o painel contém.)

---

## 5. Tailwind CSS integrado ao build

### 5.1 Por que não copiar o `style.css` do template?

O CSS do template é **compilado**: só contém as classes que o template usa. Qualquer classe nova
(ex.: `max-w-xl`) não existiria. Então montamos o Tailwind de verdade no projeto, recriando o **tema** do template:

`Styles/app.css`:
```css
@import "tailwindcss";
@custom-variant dark (&:is(.dark *));                                  /* dark:...            */
@custom-variant sidebar-toggled (&:where(.sidebar-toggled *));         /* sidebar-toggled:... */
@custom-variant dropdown-open (&:where([data-dropdown][data-open] *)); /* dropdown-open:...   */

@theme {
  --font-outfit: Outfit, sans-serif;
  --color-brand-500: #465fff;       /* gera bg-brand-500, text-brand-500, ... */
  --shadow-theme-xs: ...;           /* gera shadow-theme-xs */
}

@utility menu-item { @apply relative flex items-center gap-3 rounded-lg px-3 py-2 text-sm font-medium; }
```

- `@theme` = "tokens" do design: cada variável vira classes utilitárias.
- `@utility` = classes próprias (as `menu-item*` da sidebar, iguais às do template).
- `@custom-variant` = prefixos próprios, usados para sidebar e dropdown (seção 6).

### 5.2 Como o CSS é gerado

```
Styles/app.css  +  todos os .razor (Tailwind lê as classes usadas)
        │
        ▼   npm run css:build   (tailwindcss --minify)
wwwroot/css/app.css   ← ~37 KB (o template tinha 223 KB de CSS + 5 MB de JS)
```

No `OlimposHub.Web.csproj`, dois targets do MSBuild fazem isso **antes de cada build**:

```xml
<Target Name="TailwindBuild" BeforeTargets="BeforeBuild"
        Inputs="@(TailwindInput)" Outputs="wwwroot/css/app.css">
  <Exec Command="npm ci" Condition="!Exists('node_modules')" />  <!-- 1ª vez: instala -->
  <Exec Command="npm run css:build" />
</Target>
```

- `Inputs/Outputs`: só roda de novo se algum `.razor`, `.css` ou `.js` mudou (build rápido).
- Por isso **F5 no Visual Studio e `dotnet build` já geram o CSS**. Precisa do **Node.js** instalado.
- Mexendo só em estilo e quer ver na hora? Em outro terminal: `cd src/OlimposHub.Web` → `npm run css:watch`.
- Build numa máquina sem Node: `dotnet build -p:SkipTailwind=true` (usa o CSS que já existir).

### 5.3 Bug encontrado e corrigido no caminho (vale aprender)

No primeiro build o `app.css` ainda não existe quando o MSBuild **lê** o projeto, então ele não entra na lista de
arquivos estáticos. A primeira tentativa de corrigir (`Remove` + `Include` dentro do target) **duplicava** o arquivo
nos builds seguintes:

```
error: An item with the same key has already been added. Key: ...\wwwroot\css\app.css
```

**Causa:** quando um target é "pulado" porque nada mudou, o MSBuild ainda aplica os `Include` dele
(*output inference*), mas **ignora os `Remove`**.

**Correção:** um segundo target, sem `Inputs/Outputs` (então sempre roda por inteiro), que só inclui o arquivo
**se ele ainda não estiver na lista**, comparando o caminho completo:

```xml
<ItemGroup Condition="'@(Content->WithMetadataValue('FullPath', '$(_TailwindOutput)'))' == ''">
  <Content Include="$(_TailwindOutput)" />
</ItemGroup>
```

Testado em 5 cenários: sem mudança, `.razor` alterado, CSS apagado (clone novo), sem mudança de novo, solução inteira.

---

## 6. Interações sem Alpine.js (`wwwroot/js/olimpos.js`)

O template usava **Alpine.js** dentro de um `bundle.js` de **5 MB em modo desenvolvimento** (não serve para produção).
Trocamos por ~70 linhas de JS puro, guiado por **atributos `data-*`** no HTML:

| Atributo no HTML | O que o JS faz | Como o CSS reage |
|---|---|---|
| `data-theme-toggle` | alterna classe `.dark` no `<html>` e salva no `localStorage` | variante `dark:` |
| `data-sidebar-toggle` | alterna `.sidebar-toggled` no `<html>` | variante `sidebar-toggled:` |
| `data-sidebar-close` | remove `.sidebar-toggled` (backdrop do celular) | — |
| `data-dropdown` + `data-dropdown-trigger` | liga/desliga o atributo `data-open` no container | variante `dropdown-open:` |

Exemplo real (menu do usuário):
```html
<div class="relative" data-dropdown>
  <button data-dropdown-trigger>...</button>
  <div class="hidden dropdown-open:flex">...menu...</div>   <!-- aparece só com data-open -->
</div>
```

**Por que assim e não `@onclick` em C#?**
- Funciona igual em página **estática** (landing) e **interativa** (painel). Na estática não existe C# rodando.
- Abrir um menu não precisa ir até o servidor.
- Os eventos são ouvidos no `document` (delegação), então continuam funcionando quando o Blazor re-renderiza.

**Detalhe do modo escuro:** um `<script>` pequeno no `<head>` do `App.razor` aplica `.dark` **antes** da página
aparecer, evitando aquele "flash" branco ao recarregar no modo escuro.

**Sidebar (mesmo comportamento do template):**
- Celular: começa escondida (`-translate-x-full`); o botão abre por cima, com fundo escuro; clicar fora ou num link fecha.
- Desktop (≥1280px): começa aberta (290px); o botão **recolhe** para 90px, mostrando só ícones.

---

## 7. ForwardedHeaders e DataProtection (preparação para a VPS)

As duas regras do `CLAUDE.MD` (seção 4) foram aplicadas em `Program.cs`:

**ForwardedHeaders.** Na VPS o fluxo será: `navegador ──HTTPS──► Nginx/Traefik ──HTTP──► container da app`.
A app só "vê" HTTP. Sem `UseForwardedHeaders()`, ela diria ao GitHub `redirect_uri=http://...`, e o GitHub
**recusaria** (o callback cadastrado será `https://`). O proxy manda o esquema original no header `X-Forwarded-Proto`,
e o middleware corrige. Ele é o **primeiro** do pipeline, porque todo o resto depende do esquema correto.

**DataProtection.** É o que criptografa o cookie de login. As chaves precisam **sobreviver** a um restart do container,
senão todo deploy desloga todo mundo. Em produção: variável `DataProtection__KeysPath=/caminho/de/um/volume`.
Localmente o .NET já guarda as chaves no seu perfil do Windows.

**Ordem do pipeline (importa!):**
```csharp
app.UseForwardedHeaders();   // 1. corrige http/https e IP
app.UseHttpsRedirection();
app.UseAuthentication();     // 2. lê o cookie → HttpContext.User
app.UseAuthorization();      // 3. barra quem não pode entrar
app.UseAntiforgery();        // 4. valida tokens de formulário (depende do usuário)
app.MapAuthEndpoints();      // /auth/login, /auth/logout
app.MapRazorComponents<App>();
```

---

## 8. Configurando o login de verdade (passo a passo)

1. GitHub → **Settings → Developer settings → OAuth Apps → New OAuth App**
   - Homepage URL: `http://localhost:5200`
   - Authorization callback URL: `http://localhost:5200/signin-github`
2. Gere o *Client secret* e guarde as duas chaves no **User Secrets** da Web
   (VS: botão direito em `OlimposHub.Web` → *Gerenciar Segredos do Usuário*), ou:
   ```powershell
   dotnet user-secrets set "Authentication:GitHub:ClientId" "SEU_CLIENT_ID" --project src/OlimposHub.Web
   dotnet user-secrets set "Authentication:GitHub:ClientSecret" "SEU_SECRET" --project src/OlimposHub.Web
   ```
   O `secrets.json` fica assim:
   ```json
   {
     "ConnectionStrings": { "Postgres": "Host=localhost;Port=5432;Database=olimposhub;Username=postgres;Password=postgres" },
     "Authentication": { "GitHub": { "ClientId": "...", "ClientSecret": "..." } }
   }
   ```
3. `docker compose up -d` (Postgres) → rode a Web com o perfil **http** (F5) → "Continuar com GitHub".
4. Confira no pgAdmin: uma linha nova em `user_profiles` com seu usuário do GitHub.

> Em produção será **outro** OAuth App, com as URLs `https://` do domínio real, e as chaves em variáveis de
> ambiente: `Authentication__GitHub__ClientId` e `Authentication__GitHub__ClientSecret`.

---

## 9. Como foi testado

| Teste | Resultado |
|---|---|
| `GET /` (landing) | 200, HTML estático (sem SignalR) |
| `GET /painel` sem login | 302 → `/?ReturnUrl=%2Fpainel` |
| `GET /auth/login` sem chaves | 302 → `/?erro=github-nao-configurado` |
| `GET /auth/login` com chaves | 302 → `github.com/...&scope=user%3Aemail&redirect_uri=.../signin-github` |
| `returnUrl=https://evil.com` | ignorado (vai para `/painel`) |
| `POST /auth/logout` sem token | 400 (antiforgery bloqueou) |
| Painel logado* | nome, GitHub, e-mail, badge "Logado", sidebar com item ativo, menu com "Sair" |
| Sair pelo menu | volta para `/`; `/painel` volta a exigir login |
| Celular (390px) | sem rolagem horizontal; sidebar abre/fecha; dropdown fecha ao clicar fora |
| Desktop | sidebar recolhe de 290px para 90px |
| Modo escuro | aplica e fica salvo no `localStorage` |
| Build | 0 erros, 0 warnings |

\* Sem chave real do GitHub, o login foi **simulado** por uma rota temporária que criava o cookie direto.
Essa rota **já foi removida** do `Program.cs`. O login real com GitHub precisa da sua chave (seção 8).

Dois ajustes visuais saíram desses testes: contorno no `<h1>` (o Blazor foca o título ao navegar, por acessibilidade;
o CSS agora esconde o contorno) e o bloco de código da landing, que podia alargar a tela no celular (`min-w-0`).

---

## 10. Glossário novo

- **OAuth:** protocolo em que um terceiro (GitHub) confirma quem é o usuário, sem você ver a senha dele.
- **Escopo (scope):** o que a app pede permissão para acessar. Aqui só `user:email`.
- **Challenge:** "desafiar" o usuário a se autenticar; no caso, redirecionar para o GitHub.
- **Callback (`/signin-github`):** endereço para onde o GitHub devolve o usuário com o código de autorização.
- **Claim:** um "fato" sobre o usuário guardado no cookie (nome, e-mail, papel...).
- **Antiforgery (CSRF):** token escondido no formulário que prova que o POST saiu do seu próprio site.
- **Open redirect:** falha em que a app redireciona para qualquer URL recebida; bloqueada com `IsLocalUrl`.
- **SSR estático:** HTML gerado no servidor, sem conexão aberta depois.
- **Interactive Server:** componente vivo via SignalR; os eventos rodam em C# no servidor.
- **Variante Tailwind:** prefixo que aplica a classe numa condição (`dark:`, `xl:`, `sidebar-toggled:`).
- **MSBuild target:** etapa customizada do build do .NET (usamos para rodar o Tailwind).

---

## 11. Exercícios

1. **Siga o login:** coloque um breakpoint em `SyncUserAndBuildClaimsAsync` (`AuthenticationSetup.cs`), faça login e
   inspecione `context.Identity` (claims do GitHub) e depois `context.Principal` (claims do OlimposHub).
2. **Página protegida nova:** crie `Pages/App/Perfil.razor` com `@page "/perfil"` e um título. Sem escrever
   `[Authorize]`, abra em aba anônima: ela deve mandar para a landing. Por quê? (resposta: seção 3.4)
3. **Item na sidebar:** adicione um `<SidebarLink Href="/perfil" Text="Perfil">` no `AppSidebar.razor`
   e veja ele ficar azul ao abrir a página.
4. **Cor da marca:** mude `--color-brand-500` em `Styles/app.css` para outra cor, rode a app e veja tudo mudar.
   Depois volte para `#465fff`.
5. **Modo escuro na mão:** no DevTools do navegador, rode `document.documentElement.classList.toggle("dark")`.
6. **Segurança:** tente `http://localhost:5200/auth/login?returnUrl=https://google.com` com as chaves configuradas.
   Depois do login você cai em `/painel`, não no Google. Ache a linha que garante isso.
7. **Admin:** no pgAdmin, mude seu `role` para `Admin`, recarregue o painel (continua `User`), saia e entre de novo
   (agora `Admin`). Por quê? (resposta: seção 3.2)

---

## 12. Pendências e próximos passos

- [ ] Configurar o OAuth App do GitHub e fazer o primeiro login real (seção 8).
- [ ] Apagar a pasta `build/` (template original, não é mais usada).
- [ ] Commit desta etapa.
- [ ] `user_logins` (multi-provedor), decidido em [[Ideias e Decisões]]. Próxima: [[Entrega 3 - Argos v1]].
- [ ] MongoDB + tela de **Projetos** do Argos (hoje aparece "em breve" na sidebar).
- [ ] Endpoints do Argos na `OlimposHub.Api` (`started` → `executionId` → `succeeded`/`failed`).
- [ ] Dockerfile da Web (vai precisar de um estágio com Node para gerar o CSS) + proxy com HTTPS na VPS.
