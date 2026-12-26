# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

# Regras de Arquitetura e Desenvolvimento do OlimposHub

Você está trabalhando no **OlimposHub**, um ecossistema SaaS modular para desenvolvedores (identidade visual moderna e tecnológica inspirada na mitologia grega). O primeiro produto do MVP é o **Argos** (monitoramento de execuções e processos).

## 1. Stack e Restrições de Infraestrutura (CRÍTICO)
- **Backend:** C#, .NET 10, ASP.NET Core Web API, Entity Framework Core 10.
- **Frontend:** Blazor Web App (Interactive Server) + Tailwind CSS + JS (remover Bootstrap padrão).
  - **Decisão do dono (dez/2026):** o Argos **continua em Blazor**. Não migrar para Next/React nem propor reescrita; melhorias visuais são feitas no próprio Blazor/Tailwind.
  - Produtos futuros (ex.: **Hermes**) poderão ter front próprio em **Next.js + shadcn/ui**, só quando o dono iniciar o módulo. Plano combinado: cada produto no **próprio subdomínio** (ex.: `hermes.olimposhub.tech`), Next em `output: 'export'` com build estático servido pela `OlimposHub.Api` (etapa Node no Dockerfile, sem container novo); back-end do produto na própria Api (`/api/v1/<produto>/...`); login continua central na Web (`https://olimposhub.tech/entrar`) e a Api passa a ler o mesmo cookie `olimpos.session` (DataProtection e nome compartilhados; `Domain=.olimposhub.tech` já configurado).
- **Banco Relacional:** **PostgreSQL** (`Npgsql.EntityFrameworkCore.PostgreSQL` v10.x). *(NÃO usar SQL Server).*
- **Banco NoSQL:** **MongoDB** (próxima fase do MVP) para execuções (`Executions`), eventos (`ExecutionEvents`) e logs JSON/texto.
- **Autenticação:** **GitHub OAuth direto** no ASP.NET Core (`AspNet.Security.OAuth.GitHub`) + Cookie Auth. *(NÃO usar Keycloak).*
  - Solicitar APENAS escopo `user:email` (nunca pedir acesso a repositórios).
- **Hospedagem Alvo:** VPS Hostinger KVM 2 (2 vCPUs, 8 GB RAM) com Ubuntu 24.04, Docker Compose e proxy reverso (Nginx/Traefik) com HTTPS. Mantenha o consumo de memória e CPU baixo.

## 2. Arquitetura (Monólito Modular Enxuto)
Respeite estritamente a separação dos 6 projetos existentes em `src/` e **NÃO** crie dependências circulares nem projetos extras (`Shared` está adiado):

- `src/OlimposHub.Domain`: Entidades puras, enums e regras de domínio. Zero dependências externas.
- `src/OlimposHub.Application`: Interfaces de serviço (`IUserSyncService`), DTOs e casos de uso. Depende apenas de `Domain`.
- `src/OlimposHub.Infrastructure`: `OlimposDbContext` (PostgreSQL), repositórios e implementação de serviços. Depende de `Application` e `Domain`.
- `src/OlimposHub.Api`: Endpoints REST versionados (`/api/v1/...`) para ingestão de dados do Argos. Depende de `Application` e `Infrastructure`.
- `src/OlimposHub.Web`: Interface Blazor Web App, páginas, layouts Tailwind e fluxo de Login/Logout OAuth. Depende de `Application` e `Infrastructure`.
- `src/OlimposHub.Worker`: tarefas em segundo plano (*Worker Service*, sem HTTP/porta). Hoje roda o Argos Agendador. Depende de `Application` e `Infrastructure` (chama `AddInfrastructure` igual Web/Api).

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
- No `OlimposHub.Web`, configure `UseForwardedHeaders` para funcionar atrás do proxy reverso da Hostinger.
- `DataProtection` é configurado no `AddInfrastructure` (`SetApplicationName("OlimposHub")` + `DataProtection:KeysPath`): cookie de login **e** segredos do usuário (`ISecretProtector`). Web e Worker precisam das **mesmas chaves** (Docker: volume `dataprotection_keys` em `/app/keys` nos dois).
- Segredo do usuário guardado no banco (ex.: cabeçalhos do Agendador) → `ISecretProtector.Protect`; nunca devolver o valor para a tela, nunca logar.
- URL escolhida pelo usuário e chamada pelo servidor → proteção SSRF obrigatória (`ScheduleRequestRules` + `SafeSchedulerHttp`: IP conferido na conexão, sem seguir redirecionamento).
- **Tudo que lê ou escreve dados precisa aguentar volume grande** (regra do dono do projeto), mesmo que o plano Free hoje limite a quantidade:
  - Listagens sempre paginadas no banco (`Limit` com teto no servidor; preferir cursor/keyset a `Skip` quando o volume crescer), nunca carregar coleção inteira para filtrar/paginar em memória.
  - Toda consulta nova com índice que cubra filtro + ordenação (criar em `EnsureIndexesAsync`).
  - Contagens/estatísticas por agregação no banco; projeção só dos campos usados; operações em lote (`BulkWrite`/`InsertMany`/`UpdateMany`) em vez de loop de chamadas.
  - Exportações/arquivos grandes por streaming, sem montar tudo na memória.
- Foque exclusivamente no núcleo do **OlimposHub** e no produto **Argos**. Não crie telas fictícias para produtos futuros (Hermes, Hefesto, Atena).

## 5. Comandos Úteis
- Subir bancos locais: `docker compose up -d` (Postgres na porta `5432`, banco `olimposhub`, usuário/senha `postgres`/`postgres`; MongoDB na porta `27018`; pgAdmin na porta `5050`).
- Build da solução: `dotnet build OlimposHub.slnx`
- Rodar a Web (Blazor): `dotnet run --project src/OlimposHub.Web` (http://localhost:5200)
- CSS (Tailwind): o build do `OlimposHub.Web` já roda `npm ci` + `npm run css:build` (precisa de **Node.js**). Para editar estilos com recarga: `npm run css:watch` dentro de `src/OlimposHub.Web`. Build sem Node: `-p:SkipTailwind=true`.
- Rodar a API: `dotnet run --project src/OlimposHub.Api` (http://localhost:5043; exemplos em `OlimposHub.Api.http`; OpenAPI em `/openapi/v1.json` apenas em Development)
- Rodar o Worker (Agendador): `dotnet run --project src/OlimposHub.Worker` (User Secrets próprios com `ConnectionStrings:Mongo`/`Postgres`; sem ele a tela do Agendador avisa "o agendador está parado"). Intervalo das voltas: `Scheduler:PollSeconds` (padrão 20, mínimo 2). Debug passo a passo: `docs/Dev/Como debugar.md`.
- Secrets locais: `dotnet user-secrets set "<Chave>" "<valor>" --project src/OlimposHub.Web`
  - GitHub OAuth: `Authentication:GitHub:ClientId` e `Authentication:GitHub:ClientSecret` (Docker: `Authentication__GitHub__ClientId`/`__ClientSecret`). Callback no GitHub: `<url-base>/signin-github`. Sem as chaves, em Development a app sobe e o botão de login mostra aviso; em Production a app não sobe.
  - DataProtection em produção: `DataProtection__KeysPath=/caminho/do/volume` (senão todo deploy desloga os usuários).
- Ainda não há projeto de testes na solução.
- Criar migration: `dotnet ef migrations add <Nome> --project src/OlimposHub.Infrastructure --startup-project src/OlimposHub.Web`
- Aplicar migration: `dotnet ef database update --project src/OlimposHub.Infrastructure --startup-project src/OlimposHub.Web`
  - Migrations ficam em `src/OlimposHub.Infrastructure/Persistence/Migrations` (use `--output-dir Persistence/Migrations` ao criar).
- Connection strings: `ConnectionStrings:Postgres` e `ConnectionStrings:Mongo` (User Secrets do `OlimposHub.Web` **e** do `OlimposHub.Api` localmente; `ConnectionStrings__Postgres`/`__Mongo` no Docker). Mongo local = `mongodb://localhost:27018` (a 27017 do Windows pode estar ocupada por um MongoDB instalado).
- Produção: `docker compose -f docker-compose.prod.yml up -d --build` com `.env` (modelo `.env.example`). Traefik v3 + Let's Encrypt; `/api/*` → Api, resto → Web; bancos sem porta pública. Passo a passo: `docs/Operação/Deploy Hostinger KVM 2.md`. Backup: `deploy/backup.sh`.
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
- **Endereços (produção):** `olimposhub.tech` = landing do hub + login central (`/entrar`, `/auth/*`, `/signin-github`); `argos.olimposhub.tech` = landing do Argos na raiz + o sistema. A mesma Web atende os dois: `Web/Hosting/SiteHosts.cs` (`Sites:MainHost`/`Sites:ArgosHost`) + `SiteHostsMiddleware` (antes do `UseRouting` explícito). Cookie de login `olimpos.session` e do tema com `Domain=.olimposhub.tech` (um login para todos os módulos). Em desenvolvimento os `Sites:*` ficam vazios e tudo fica num endereço só. **Links entre hub e Argos nas páginas públicas usam `SiteHosts`** (`Sites.Main(...)`, `Sites.ArgosLanding(...)`, `Sites.Painel`, `Sites.SignUpUrl`), nunca caminho fixo; retorno do login só por `Sites.IsSafeReturnUrl`.
- **Páginas públicas:** `/` = landing do OlimposHub (hub), `/argos` = landing do Argos, `/entrar` = login (é o `LoginPath` do cookie; erros chegam como `/entrar?erro=...`). Peças comuns em `Components/Public/` (`SiteHeader`, `SiteFooter`, `ArgosPreview`, `CodeWindow`...). Números de plano nas landings vêm de `PlanLimits.Free` (nunca escrever o limite à mão). Ilustrações com dados de exemplo ficam marcadas como ilustração (`role="img"` + `aria-label`).
- **Tema claro/escuro:** salvo no cookie `olimpos.theme` (`Components/Shared/Theme.cs`), **não** no localStorage. O `App.razor` já devolve `<html class="dark">` pelo cookie: vale para landing, login e sistema, e sobrevive à navegação "enhanced" do Blazor. Primeira visita segue o sistema operacional.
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
- **Identidade Argos:** sidebar tem o bloco do produto (`ArgosMark`) com Monitoramento (`/projetos`), Database (`/database`), Mocks (`/mocks`) e Agendador (`/agendador`); "Novo projeto" fica só na tela Projetos. Header mostra "Você está no Argos"; páginas do Argos usam `PageHeader Eyebrow="Argos · ..."`.

## 8.1 Argos Database (mini banco para iniciantes)
- Mongo: `db_tables` (campos embutidos com Id estável `c_xxxxxxxx`; renomear não mexe nos dados), `db_rows` (`values` indexado pelo **Id do campo**), `db_connections` (chave `argosdb_` + SHA-256, prefixo 14).
- Tipos `DbColumnType`: Text, Number, Boolean, Date, Email. Conversão/validação em `Domain/Argos/Database/DbValues.cs` (tela manda texto, API manda JSON). Mudar tipo converte e limpa os incompatíveis.
- Limites Free em `PlanLimits`: 3 tabelas, 50 registros/tabela (reserva atômica `rowCount < limite` + `$inc`), 12 campos, 2 conexões.
- Serviço único `ArgosDatabaseService` implementa `IArgosDatabaseService` (tela, por `userId`) e `IDatabaseApiService` (API, por conexão).
- API `Api/Endpoints/ArgosDatabaseEndpoints.cs`: `/api/v1/argos/db/tables`, `/tables/{tabela}/rows[/{id}]` com GET/POST/PATCH/PUT/DELETE; header `X-Argos-Key`; CORS aberto (`argos-db`); conexão `ReadOnly` → 403 em escrita; 409 tabela cheia.
- Telas em `Pages/App/Database/` e componentes em `Components/Argos/Database/`.
- Exportar: `GET /database/exportar?formato=postgres|mysql|sqlserver|sqlite|json|mongodb[&tabela=id]` (endpoint da **Web**, cookie, `Web/Endpoints/DatabaseExportEndpoints.cs`); geração pura em `Application/Argos/Database/DbExporter.cs`. Links de download no Blazor precisam do atributo `download`.
- Dados de teste: `DbFakeData.Generate` (valor pelo tipo + nome do campo) + `InsertRowsAsync` (lote atômico) / `ClearRowsAsync`.

## 8.2 Argos Mocks (endpoints falsos)
- Mongo: `mock_servers` (um por usuário, `slug` aleatório de 12 chars, índices únicos em `slug` e `userId`) e `mock_endpoints` (cenários embutidos com Id estável `s_xxxxxxxx`; índice `userId + method`).
- URL pública (Api, **sem chave**, CORS aberto `argos-mock`, rate limit 120/min por slug): `/api/v1/argos/mock/{slug}/{**caminho}` em `Api/Endpoints/ArgosMockEndpoints.cs`. Prefixo em `MockRuntime.RoutePrefix`.
- Caminhos com `:param` (ou `{param}`) em `Domain/Argos/Mocks/MockPath.cs`; mais partes literais = mais específico; mesmo método + mesmo formato = conflito.
- Escolha do cenário e marcadores (`{{params.x}}`, `{{query.x}}`, `{{body.x}}`, `{{uuid}}`, `{{now}}`, `{{timestamp}}`, `{{random}}`, valor escapado para JSON) em `Application/Argos/Mocks/MockRuntime.cs`, **o mesmo código** usado pela Api e pelo testador da tela. Forçar: `?_cenario=` ou header `X-Argos-Cenario`.
- Limites Free em `PlanLimits`: 10 endpoints, 5 respostas, atraso máx. **3 s** (mantenha baixo: segura conexão aberta), corpo 16 KB. A Api volta a limitar o atraso ao responder.
- Serviço único `ArgosMocksService` implementa `IArgosMocksService` (tela) e `IMockRuntimeService` (Api). Telas em `Pages/App/Mocks/`, componentes em `Components/Argos/Mocks/`.

## 8.3 Argos Agendador (chama uma URL a cada N horas)
- Mongo: `schedules` (cabeçalhos com Id estável `h_xxxxxxxx` e valor **criptografado**; `runRequestedAt` só existe com pedido pendente → índice esparso) e `worker_heartbeats` (sinal de vida; >2 min sem sinal = tela avisa).
- Horários em `Domain/Argos/Scheduler/ScheduleTiming.cs` (puro, fuso do Argos): sem fim = contínuo a partir da âncora (`AnchorUtc`, muda só se o horário mudar); com fim = janela diária (fim < início passa da meia-noite).
- Limites Free em `PlanLimits`: 1 agendamento, intervalo 1–24 h, 10 cabeçalhos, tempo limite 30 s. Cada chamada **conta como execução do mês**.
- Tela: `ArgosSchedulerService` (`IArgosSchedulerService`). Editar grava só a configuração (`$set`), nunca o resumo da última execução (escrito pelo Worker). "Executar agora": no máximo 1 por minuto.
- Worker (`Worker/Scheduler/SchedulerWorker.cs`, a cada 20 s, até 10 em paralelo) usa `ScheduleRunner`: reserva atômica (update filtrando o `nextRunAt` antigo), `IExecutionIngestionService.StartAsync/FinishAsync` no projeto escolhido (integração com o Monitoramento), cabeçalhos abertos só em memória. Sucesso = 2xx; não segue redirecionamento. Worker parado → ao voltar roda 1x e segue a agenda.
- Projeto apagado → agendamentos dele são desativados (não apagados).
- "Avisar por e-mail quando falhar": flag `NotifyOnFailure` já salva e repassada ao `FailureNotificationService` (tela mostra "Disponível em breve").
- Telas em `Pages/App/Scheduler/`, componentes em `Components/Argos/Scheduler/`. Deploy: serviço `worker` no `docker-compose.prod.yml` (sem porta/Traefik, `stop_grace_period` 45 s).

## 8.4 Admin e Sugestões e bugs
- `/admin` (usuários) e `/admin/sugestoes` em `Pages/App/Admin/`, sem link no menu. Páginas herdam `Components/Admin/AdminPageBase` (papel lido do **banco** via `IAdminUserService.IsAdminAsync` a cada abertura; não-admin vê "Página não encontrada") e usam `AdminShell`. Toda escrita do admin confere o papel no banco de novo. Primeiro admin: `UPDATE user_profiles SET role='Admin'`. Ninguém rebaixa a si mesmo.
- Sugestões: Mongo `feedback_posts` (`Domain/Feedback`), `FeedbackService` implementa `IFeedbackService` (usuário, filtra pelo dono) e `IAdminFeedbackService`. 1 envio por dia = índice único `(userId, day)` com `day` no fuso do Argos (DuplicateKey = já enviou). Caixa `Components/Feedback/FeedbackWidget.razor` no `MainLayout` (carrega só ao abrir).
- **Paginação por cursor:** `Application/Paging/KeysetCursor` + `CursorPage<T>`; na tela `CursorPager` + `PagerNav`. Use esse padrão em listas novas.

## 9. Estado Atual (divergências conhecidas das regras acima)
- Plano Pro / Stripe / tabelas `plans` e `subscriptions` ainda não existem (todos são Free).
- `user_logins` (multi-provedor) ainda não existe: o login usa `user_profiles.ExternalSubjectId` (id do GitHub).
- Documentação = **cofre do Obsidian em `docs/`** (abrir a pasta `docs` como cofre, não a raiz). Entrada: `docs/Início.md`.
  - `Entregas/` (guias de estudo de cada entrega, modelo em `Templates/Entrega.md`), `Operação/` (deploy), `Dev/` (`Como debugar`: localhost, logs, Mongo e o Worker), `Ideias/` (`Ideias e Decisões`, `Roadmap do Argos`, `Jornadas com Playwright`).
  - Ao criar/atualizar notas: propriedades (frontmatter) com `tags`/`data`/`status`, links internos `[[Nome da Nota]]` (sem `.md`), e manter `Início.md` como índice. `CLAUDE.MD` fica na raiz (fora do cofre).
