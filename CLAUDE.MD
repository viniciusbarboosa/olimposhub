# CLAUDE.md — Regras de Arquitetura e Desenvolvimento do OlimposHub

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
  - `projects` (futuro): ligados diretamente a `UserId`.
  - `project_api_keys` (futuro): ligadas a `ProjectId` (armazenadas apenas como hash + prefixo).
  - `plans` e `subscriptions` (futuro): ligados diretamente a `UserId`.

## 4. Segurança e Boas Práticas
- Nunca salve `ClientSecret` ou senhas no `appsettings.json` (use User Secrets localmente e variáveis de ambiente no Docker).
- No `OlimposHub.Web`, configure `UseForwardedHeaders` e `DataProtection` persistido em disco para funcionar atrás do proxy reverso da Hostinger.
- Foque exclusivamente no núcleo do **OlimposHub** e no produto **Argos**. Não crie telas fictícias para produtos futuros (Hermes, Hefesto, Atena).

## 5. Comandos Úteis
- Subir bancos locais: `docker compose up -d` (Postgres na porta `5432`, pgAdmin na porta `5050`).
- Criar migration: `dotnet ef migrations add <Nome> --project src/OlimposHub.Infrastructure --startup-project src/OlimposHub.Web`
- Aplicar migration: `dotnet ef database update --project src/OlimposHub.Infrastructure --startup-project src/OlimposHub.Web`
