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
- Subir bancos locais: `docker compose up -d` (Postgres na porta `5432`, banco `olimposhub`, usuário/senha `postgres`/`postgres`; pgAdmin na porta `5050`).
- Build da solução: `dotnet build OlimposHub.slnx`
- Rodar a Web (Blazor): `dotnet run --project src/OlimposHub.Web`
- Rodar a API: `dotnet run --project src/OlimposHub.Api` (OpenAPI em `/openapi/v1.json` apenas em Development)
- Secrets locais (ex.: GitHub OAuth): `dotnet user-secrets set "<Chave>" "<valor>" --project src/OlimposHub.Web`
- Ainda não há projeto de testes na solução.
- Criar migration: `dotnet ef migrations add <Nome> --project src/OlimposHub.Infrastructure --startup-project src/OlimposHub.Web`
- Aplicar migration: `dotnet ef database update --project src/OlimposHub.Infrastructure --startup-project src/OlimposHub.Web`
  - Migrations ficam em `src/OlimposHub.Infrastructure/Persistence/Migrations` (use `--output-dir Persistence/Migrations` ao criar).
- Connection string: chave `ConnectionStrings:Postgres` (User Secrets do `OlimposHub.Web` localmente; `ConnectionStrings__Postgres` no Docker).

## 6. Persistência (como está montado)
- `Infrastructure/DependencyInjection.cs` expõe `AddInfrastructure(IConfiguration)`: registra o `OlimposDbContext` (Npgsql) e os serviços. Web e Api chamam só isso.
- Nomes de tabela/coluna em `snake_case` via `UseSnakeCaseNamingConvention()` (pacote `EFCore.NamingConventions`); siglas compostas precisam de `HasColumnName` explícito (ex.: `GitHubUsername` → `github_username`, senão vira `git_hub_username`).
- Mapeamentos em `Persistence/Configurations/*Configuration.cs` (`IEntityTypeConfiguration<T>`), carregados por `ApplyConfigurationsFromAssembly`. Enums persistidos como texto.
- Pacotes EF/Npgsql fixados em 10.0.x — versões 11.x não são compatíveis com `net10.0`.

## 7. Estado Atual (divergências conhecidas das regras acima)
- `Api` e `Web` ainda são templates padrão (`WeatherForecastController`, páginas `Counter`/`Weather`, Bootstrap em `wwwroot/lib` e `App.razor`) — devem ser substituídos, não estendidos.
- Ainda não existem autenticação GitHub, Tailwind, `UseForwardedHeaders` nem `DataProtection` configurados.
- Ideias e decisões em aberto (Stripe, Argos, multi-login): `docs/IDEIAS.md`.
