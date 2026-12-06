# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

# Regras de Arquitetura e Desenvolvimento do OlimposHub

Você está trabalhando no **OlimposHub**, um ecossistema SaaS modular para desenvolvedores (identidade visual moderna e tecnológica inspirada na mitologia grega). O primeiro produto do MVP é o **Argos** (monitoramento de execuções e processos).

## 1. Stack e Restrições de Infraestrutura (CRÍTICO)
- **Backend:** C#, .NET 10, ASP.NET Core Web API, Entity Framework Core 10.
- **Frontend:** Blazor Web App (Interactive Server) + Tailwind CSS + JS (remover Bootstrap padrão).
- **Banco Relacional:** **PostgreSQL** (`Npgsql.EntityFrameworkCore.PostgreSQL` v10.x). *(NÃO usar SQL Server).*
- **Banco NoSQL:** **MongoDB** (próxima fase do MVP) para execuções (`Executions`), eventos (`ExecutionEvents`) e logs JSON/texto.
- **Autenticação:** **GitHub OAuth direto** no ASP.NET Core (`AspNet.Security.OAuth.GitHub`) + Cookie Auth. *(NÃO usar Keycloak).*
  - Solicitar APENAS escopo `user:email` (nunca pedir acesso a repositórios).
- **Hospedagem Alvo:** VPS Hostinger KVM 2 (2 vCPUs, 8 GB RAM) com Ubuntu 24.04, Docker Compose e proxy reverso (Nginx/Traefik) com HTTPS. Mantenha o consumo de memória e CPU baixo.

## 2. Arquitetura (Monólito Modular Enxuto)
Respeite estritamente a separação dos 5 projetos existentes em `src/` e **NÃO** crie dependências circulares nem projetos extras (`Worker` ou `Shared` estão adiados):

- `src/OlimposHub.Domain`: Entidades puras, enums e regras de domínio. Zero dependências externas.
- `src/OlimposHub.Application`: Interfaces de serviço (`IUserSyncService`), DTOs e casos de uso. Depende apenas de `Domain`.
- `src/OlimposHub.Infrastructure`: `OlimposDbContext` (PostgreSQL), repositórios e implementação de serviços. Depende de `Application` e `Domain`.
- `src/OlimposHub.Api`: Endpoints REST versionados (`/api/v1/...`) para ingestão de dados do Argos. Depende de `Application` e `Infrastructure`.
- `src/OlimposHub.Web`: Interface Blazor Web App, páginas, layouts Tailwind e fluxo de Login/Logout OAuth. Depende de `Application` e `Infrastructure`.

## 3. Modelo de Dados e Papéis (SEM Workspaces)
- **Não existe conceito de Workspace.** Projetos pertencem diretamente ao usuário (`UserId`).
- **Papéis de Usuário (`UserRole` enum):**
  - `User` (padrão para novos cadastros via GitHub).
  - `Admin` (equipe interna/fundadores do OlimposHub — acesso administrativo a planos, usuários e métricas globais).
- **Entidades no PostgreSQL (`snake_case`):**
  - `user_profiles`: `Id`, `ExternalSubjectId`, `GitHubUsername`, `DisplayName`, `Email`, `AvatarUrl`, `Role` (`User` / `Admin`), `CreatedAt`, `UpdatedAt`.
  - `user_logins` (próximo passo): `UserId`, `Provider`, `ProviderKey` (único em `Provider + ProviderKey`) — permite GitHub hoje e outros provedores depois no mesmo usuário.
  - `plans` e `subscriptions` (futuro): ligados diretamente a `UserId`.
- **Coleções no MongoDB (decisão do dono do projeto):** `projects`, `project_api_keys`, `executions`/eventos.
  - Cada documento guarda `UserId` (o `Guid` do `user_profiles.Id` no Postgres) com índice; API keys apenas como hash (índice único) + prefixo.
  - Não há FK entre os bancos: ao excluir um usuário, a limpeza no Mongo é responsabilidade do código.

## 4. Segurança e Boas Práticas
- Nunca salve `ClientSecret` ou senhas no `appsettings.json` (use User Secrets localmente e variáveis de ambiente no Docker).
- No `OlimposHub.Web`, configure `UseForwardedHeaders` e `DataProtection` persistido em disco para funcionar atrás do proxy reverso da Hostinger.
- Foque exclusivamente no núcleo do **OlimposHub** e no produto **Argos**. Não crie telas fictícias para produtos futuros (Hermes, Hefesto, Atena).

## 5. Comandos Úteis
- Subir bancos locais: `docker compose up -d` (Postgres na porta `5432`, banco `olimposhub`, usuário/senha `postgres`/`postgres`; MongoDB na porta `27018`; pgAdmin na porta `5050`).
- Build da solução: `dotnet build OlimposHub.slnx`
- Rodar a Web (Blazor): `dotnet run --project src/OlimposHub.Web` (http://localhost:5200)
- CSS (Tailwind): o build do `OlimposHub.Web` já roda `npm ci` + `npm run css:build` (precisa de **Node.js**). Para editar estilos com recarga: `npm run css:watch` dentro de `src/OlimposHub.Web`. Build sem Node: `-p:SkipTailwind=true`.
- Rodar a API: `dotnet run --project src/OlimposHub.Api` (http://localhost:5043; exemplos em `OlimposHub.Api.http`; OpenAPI em `/openapi/v1.json` apenas em Development)
- Secrets locais: `dotnet user-secrets set "<Chave>" "<valor>" --project src/OlimposHub.Web`
  - GitHub OAuth: `Authentication:GitHub:ClientId` e `Authentication:GitHub:ClientSecret` (Docker: `Authentication__GitHub__ClientId`/`__ClientSecret`). Callback no GitHub: `<url-base>/signin-github`. Sem as chaves, em Development a app sobe e o botão de login mostra aviso; em Production a app não sobe.
  - DataProtection em produção: `DataProtection__KeysPath=/caminho/do/volume` (senão todo deploy desloga os usuários).
- Ainda não há projeto de testes na solução.
- Criar migration: `dotnet ef migrations add <Nome> --project src/OlimposHub.Infrastructure --startup-project src/OlimposHub.Web`
- Aplicar migration: `dotnet ef database update --project src/OlimposHub.Infrastructure --startup-project src/OlimposHub.Web`
  - Migrations ficam em `src/OlimposHub.Infrastructure/Persistence/Migrations` (use `--output-dir Persistence/Migrations` ao criar).
- Connection strings: `ConnectionStrings:Postgres` e `ConnectionStrings:Mongo` (User Secrets do `OlimposHub.Web` **e** do `OlimposHub.Api` localmente; `ConnectionStrings__Postgres`/`__Mongo` no Docker). Mongo local = `mongodb://localhost:27018` (a 27017 do Windows pode estar ocupada por um MongoDB instalado).
- Produção: `docker compose -f docker-compose.prod.yml up -d --build` com `.env` (modelo `.env.example`). Traefik v3 + Let's Encrypt; `/api/*` → Api, resto → Web; bancos sem porta pública. Passo a passo: `DEPLOY-HOSTINGER.md`. Backup: `deploy/backup.sh`.
- Dockerfiles em `src/OlimposHub.Web/Dockerfile` (estágio Node gera o CSS → publish com `-p:SkipTailwind=true`) e `src/OlimposHub.Api/Dockerfile`; build sempre com contexto na raiz do repo.

## 6. Persistência (como está montado)
- `Infrastructure/DependencyInjection.cs` expõe `AddInfrastructure(IConfiguration)`: registra o `OlimposDbContext` (Npgsql) e os serviços. Web e Api chamam só isso.
- Nomes de tabela/coluna em `snake_case` via `UseSnakeCaseNamingConvention()` (pacote `EFCore.NamingConventions`); siglas compostas precisam de `HasColumnName` explícito (ex.: `GitHubUsername` → `github_username`, senão vira `git_hub_username`).
- Mapeamentos em `Persistence/Configurations/*Configuration.cs` (`IEntityTypeConfiguration<T>`), carregados por `ApplyConfigurationsFromAssembly`. Enums persistidos como texto.
- Pacotes EF/Npgsql fixados em 10.0.x — versões 11.x não são compatíveis com `net10.0`.
- **Mongo** (`Infrastructure/Mongo/ArgosMongoContext.cs`, `MongoDB.Driver` 3.x): Guid em `GuidRepresentation.Standard`, convenções camelCase + enum como string + ignorar campos extras (só tipos `OlimposHub.*`). Coleções `projects`, `project_api_keys`, `executions`, `usage_monthly`; índices criados em `EnsureIndexesAsync` (TTL em `executions.expiresAt` = retenção do plano). `$percentile` exige Mongo 7+ (usamos `mongo:8`).
- **Inicialização:** `IServiceProvider.InitializeInfrastructureAsync(applyMigrations)` — a Web passa `true` (dona das migrations), a Api `false` (só índices). Tenta 10x a cada 3s.

## 7. Web: autenticação e front-end (como está montado)
- **Login:** `Web/Auth/AuthenticationSetup.cs` (Cookie + GitHub). No `OnCreatingTicket` chama `IUserSyncService` (upsert em `user_profiles`) e troca as claims do GitHub pelas do OlimposHub (`Auth/OlimposClaimTypes.cs`: `UserId`, `GitHubUsername`, `AvatarUrl` + `Name`/`Email`/`Role` padrão). Papel muda só no próximo login.
- **Endpoints HTTP** (`Auth/AuthEndpoints.cs`): `GET /auth/login?returnUrl=` (challenge, só aceita URL local) e `POST /auth/logout` (form com `<AntiforgeryToken />`; use o componente `LogoutButton`).
- **Render mode por página:** `App.razor` usa `AcceptsInteractiveRouting()`. `Components/Pages/Public/*` = SSR estático (`[ExcludeFromInteractiveRouting]`, `PublicLayout`, sem SignalR). `Components/Pages/App/*` = Interactive Server, `[Authorize]` e `MainLayout` (sidebar+header) herdados do `_Imports.razor` da pasta. Página nova da área logada → criar em `Pages/App`.
- **Visual:** baseado no template TailAdmin (Tailwind v4). Tema/utilities (`brand-*`, `shadow-theme-*`, `menu-item*`) em `Web/Styles/app.css`; `wwwroot/css/app.css` é gerado e está no `.gitignore` (não editar).
- **Interações sem Alpine.js:** `wwwroot/js/olimpos.js` com atributos `data-theme-toggle`, `data-sidebar-toggle`/`data-sidebar-close` (classe `.sidebar-toggled` no `<html>`), `data-dropdown`/`data-dropdown-trigger` (atributo `data-open`) e `data-copy` (área de transferência; use `CopyButton`). Estilize com as variantes Tailwind `dark:`, `sidebar-toggled:` e `dropdown-open:`.
- **Usuário logado nas páginas:** `User.GetUserId()` (`Auth/ClaimsPrincipalExtensions.cs`); todo serviço do Argos recebe `userId` e filtra por dono.
- **Cultura pt-BR** fixada no `Program.cs` (formatação via `Components/Shared/Format.cs`).
- **Gráficos:** componentes Razor próprios em `Components/Charts` (HTML/CSS/SVG, sem lib JS), com legenda, tooltip e "Ver como tabela". Cores de status `status-succeeded/failed/running` em `Styles/app.css` (validadas para daltonismo; sempre com ícone + texto, nunca cor sozinha).

## 8. Argos (como está montado)
- **API** (`Api/Endpoints/ArgosEndpoints.cs`): `POST /api/v1/argos/executions/started` (201 + `executionId`), `/{id}/succeeded`, `/{id}/failed`, e `/succeeded`/`/failed` sem started. Chave no header `X-Argos-Key` (filtro do grupo); erros 401/404/409/413/429 com `{ "error": "..." }`. Rate limit 120/min por chave (`RateLimiting.cs`). `GET /api/health`.
- **Chaves:** `argos_` + 32 bytes aleatórios; banco guarda só SHA-256 + prefixo de 12 chars. Chave completa mostrada uma única vez.
- **Plano:** limites em `Domain/Plans/PlanLimits.cs` (Free: 3 projetos, 5.000 execuções/mês, 7 dias, 16 KB). Toda leitura de limite passa por `IPlanService.GetLimitsAsync` (ponto de entrada do plano Pro). Contador mensal atômico em `usage_monthly` (upsert com `executions < limite`; DuplicateKey = limite atingido).
- **E-mail de falha:** `IEmailSender`/`SmtpEmailSender`/`FailureEmailTemplate` prontos; registro na DI e envio em `FailureNotificationService` **comentados** (passos no próprio arquivo). Flag por projeto: `NotifyOnFailure`.
- Telas: `Pages/App/Painel.razor`, `Projetos.razor`, `ProjetoNovo.razor`, `ProjetoDetalhe.razor`; componentes em `Components/Argos` e `Components/Shared`.

## 9. Estado Atual (divergências conhecidas das regras acima)
- Plano Pro / Stripe / tabelas `plans` e `subscriptions` ainda não existem (todos são Free).
- `user_logins` (multi-provedor) ainda não existe: o login usa `user_profiles.ExternalSubjectId` (id do GitHub).
- Ideias e decisões em aberto (Stripe, Argos, multi-login): `docs/IDEIAS.md`. Histórico das entregas: `ESTUDO.md`, `GUIA-ATUALIZACOES-2.md`, `GUIA-ATUALIZACOES-3.md`.
