---
tags: [entrega, backend, banco]
entrega: 1
data: 2026-12-04
status: concluída
---
# Guia de Estudo — Backend do OlimposHub (até o momento)

> Objetivo: entender **como as peças se conectam** desde o `dotnet run` até uma linha gravada no Postgres.
> Leia com o código aberto ao lado. Cada seção aponta o arquivo real.

---

## 1. Visão geral em uma frase

A **Web** liga a aplicação, monta a configuração e chama `AddInfrastructure(...)`; a **Infrastructure** registra o
`OlimposDbContext` (Postgres) e o `UserSyncService`; quem precisar de usuário pede um `IUserSyncService`
(interface da **Application**) e recebe a implementação da Infrastructure, que trabalha com a entidade `UserProfile` do **Domain**.

---

## 2. Os 5 projetos e quem enxerga quem

```
                 ┌──────────────┐
                 │    Domain    │  entidades e enums (UserProfile, UserRole)
                 └──────▲───────┘  ZERO dependências
                        │
                 ┌──────┴───────┐
                 │ Application  │  interfaces/contratos (IUserSyncService)
                 └──────▲───────┘  depende só do Domain
                        │
                 ┌──────┴───────┐
                 │Infrastructure│  banco: DbContext, mapeamentos, migrations,
                 └──▲────────▲──┘  implementação dos serviços (UserSyncService)
                    │        │
            ┌───────┴──┐  ┌──┴───────┐
            │   Web    │  │   Api    │  "pontas" que ligam a aplicação
            │ (Blazor) │  │ (REST)   │  (Api ainda é template)
            └──────────┘  └──────────┘
```

**Regra de ouro:** as setas só apontam para cima. O Domain não conhece ninguém; a Application não conhece o banco.

**Por quê?** Se amanhã trocar Postgres por outra coisa, só a Infrastructure muda. As regras de negócio
(Domain) e os contratos (Application) ficam intactos.

As referências estão nos `.csproj` (`<ProjectReference ...>`). Exemplo: `src/OlimposHub.Infrastructure/OlimposHub.Infrastructure.csproj`
referencia Application e Domain.

---

## 3. O caminho completo, passo a passo

### Passo 1 — A aplicação liga (`src/OlimposHub.Web/Program.cs`)

```csharp
var builder = WebApplication.CreateBuilder(args);          // (a) monta a configuração
builder.Services.AddInfrastructure(builder.Configuration); // (b) registra banco + serviços
builder.Services.AddRazorComponents().AddInteractiveServerComponents();
var app = builder.Build();                                 // (c) "congela" os serviços registrados
...
app.Run();                                                 // (d) começa a atender requisições
```

### Passo 2 — A configuração é montada (`CreateBuilder`)

`builder.Configuration` junta várias fontes. **A última vence:**

| Ordem | Fonte | Quando é usada | O que tem hoje |
|---|---|---|---|
| 1 | `appsettings.json` | sempre | logging, AllowedHosts |
| 2 | `appsettings.Development.json` | só em Development | logging |
| 3 | **User Secrets** | só em Development | `ConnectionStrings:Postgres` |
| 4 | Variáveis de ambiente | sempre | (produção/Docker) |

- User Secrets fica **fora do projeto**: `%APPDATA%\Microsoft\UserSecrets\<UserSecretsId>\secrets.json`.
  O `<UserSecretsId>` está no `OlimposHub.Web.csproj`. No VS: botão direito na Web → *Gerenciar Segredos do Usuário*.
- No Docker a mesma chave vira variável de ambiente com `__` no lugar de `:` → `ConnectionStrings__Postgres`.
- O ambiente (Development/Production) vem de `ASPNETCORE_ENVIRONMENT` (veja `Properties/launchSettings.json`).

### Passo 3 — A Infrastructure se registra (`src/OlimposHub.Infrastructure/DependencyInjection.cs`)

```csharp
public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
{
    var connectionString = configuration.GetConnectionString("Postgres")
        ?? throw new InvalidOperationException("ConnectionStrings:Postgres não configurada ...");

    services.AddDbContext<OlimposDbContext>(options => options
        .UseNpgsql(connectionString)          // fala com Postgres
        .UseSnakeCaseNamingConvention());     // nomes em snake_case

    services.AddScoped<IUserSyncService, UserSyncService>(); // "quando pedirem a interface, entregue esta classe"
    return services;
}
```

Pontos-chave:
- É um **método de extensão** (`this IServiceCollection`): por isso a Web escreve `builder.Services.AddInfrastructure(...)`.
- A Infrastructure **não lê arquivo nenhum**: recebe o `IConfiguration` pronto da Web.
- **Falha cedo:** sem connection string, a app nem sobe — erro claro em vez de erro estranho lá na frente.

### Passo 4 — Injeção de dependência (DI) em ação

Quando algum código pedir um `IUserSyncService` no construtor, o container de DI:
1. vê que `IUserSyncService` → `UserSyncService`;
2. vê que `UserSyncService` precisa de um `OlimposDbContext`;
3. cria o `OlimposDbContext` com as opções do passo 3;
4. entrega tudo montado.

**Tempo de vida (lifetime):**

| Tipo | Vive quanto | Usado em |
|---|---|---|
| `Singleton` | a aplicação inteira | config, caches |
| `Scoped` | uma requisição HTTP (no Blazor Server: um circuito/conexão) | `DbContext`, `UserSyncService` |
| `Transient` | cada vez que for pedido | objetos leves sem estado |

> ⚠️ Blazor Server: um "scope" dura a conexão inteira do usuário, então um `DbContext` Scoped pode viver muito.
> Quando começarmos a usar banco dentro de componentes Blazor, o padrão recomendado é `IDbContextFactory`.
> Fica como ponto de atenção para as próximas etapas.

### Passo 5 — O DbContext (`src/OlimposHub.Infrastructure/Persistence/OlimposDbContext.cs`)

```csharp
public class OlimposDbContext(DbContextOptions<OlimposDbContext> options) : DbContext(options)
{
    public DbSet<UserProfile> UserProfiles => Set<UserProfile>();   // ≈ a tabela user_profiles

    protected override void OnModelCreating(ModelBuilder modelBuilder)
        => modelBuilder.ApplyConfigurationsFromAssembly(typeof(OlimposDbContext).Assembly);
}
```

- `DbContext` = sessão com o banco: consulta, rastreia mudanças e grava com `SaveChangesAsync()`.
- `DbSet<T>` = uma tabela que você consulta com LINQ.
- Construtor primário (`(DbContextOptions<...> options)`) é sintaxe do C# 12+: recebe as opções que a DI criou no passo 3.
- `ApplyConfigurationsFromAssembly` acha **sozinho** todas as classes `IEntityTypeConfiguration<T>` do projeto.

### Passo 6 — O mapeamento (`Persistence/Configurations/UserProfileConfiguration.cs`)

Aqui se diz **como** a entidade vira tabela, sem sujar o Domain com detalhes de banco:

```csharp
builder.ToTable("user_profiles");
builder.HasKey(u => u.Id);
builder.HasIndex(u => u.ExternalSubjectId).IsUnique();       // 1 linha por conta GitHub
builder.Property(u => u.GitHubUsername).HasColumnName("github_username"); // senão viraria git_hub_username
builder.Property(u => u.Role).HasConversion<string>();       // grava "User"/"Admin" em vez de 0/1
```

Por que mapear aqui e não com atributos (`[Required]`, `[Table]`) na entidade? Porque o Domain não pode
depender do Entity Framework (regra de ouro da seção 2).

### Passo 7 — A entidade (`src/OlimposHub.Domain/Entities/UserProfile.cs`)

Classe C# pura (POCO). Valores padrão: `Id = Guid.NewGuid()`, `Role = UserRole.User`, datas em `DateTime.UtcNow`.
- **Sempre UTC** no banco: a coluna é `timestamp with time zone` e o Npgsql exige `DateTime` com `Kind = Utc`.

### Passo 8 — O serviço (`Application/Interfaces/IUserSyncService.cs` + `Infrastructure/Services/UserSyncService.cs`)

O contrato fica na Application; a implementação na Infrastructure. Lógica do `SyncGitHubUserAsync` (padrão **upsert**):

```
procura usuário pelo ExternalSubjectId (id do GitHub)
 ├─ não achou → cria novo (Role = User, CreatedAt = agora) e db.Add(...)
 └─ achou     → reaproveita
atualiza username, nome, e-mail, avatar, UpdatedAt   (GitHub pode ter mudado)
SaveChangesAsync()  → EF gera INSERT ou UPDATE sozinho
```

- O EF **rastreia** objetos carregados: basta alterar as propriedades e chamar `SaveChangesAsync()`.
- Por que `ExternalSubjectId` e não o username? O username do GitHub **pode mudar**; o id numérico não.
- Ainda **ninguém chama** esse serviço: ele será usado no login com GitHub (próximo passo).

---

## 4. Migrations — o banco versionado

Migration = arquivo C# que descreve uma mudança no esquema (criar tabela, adicionar coluna...).
Ficam em `src/OlimposHub.Infrastructure/Persistence/Migrations/`:

| Arquivo | Para quê |
|---|---|
| `2026..._InitialUserProfiles.cs` | `Up()` cria a tabela, `Down()` desfaz |
| `2026..._InitialUserProfiles.Designer.cs` | metadados da migration (não editar) |
| `OlimposDbContextModelSnapshot.cs` | "foto" atual do modelo; o EF compara com ela para gerar a próxima migration |

No banco, a tabela `__EFMigrationsHistory` registra quais migrations já rodaram.

**Ciclo de trabalho:**
```
altera entidade/configuração → Add-Migration Nome → revisa o arquivo gerado → Update-Database
```

**Por que `--startup-project src/OlimposHub.Web`?** A ferramenta do EF precisa *ligar* um projeto para
descobrir a connection string e como o DbContext foi registrado — isso está na Web (`Program.cs` + User Secrets).
`--project src/OlimposHub.Infrastructure` diz **onde** salvar os arquivos da migration.

| Visual Studio (Console do Gerenciador de Pacotes)* | Terminal |
|---|---|
| `Add-Migration Nome -OutputDir Persistence/Migrations` | `dotnet ef migrations add Nome --project src/OlimposHub.Infrastructure --startup-project src/OlimposHub.Web --output-dir Persistence/Migrations` |
| `Update-Database` | `dotnet ef database update --project src/OlimposHub.Infrastructure --startup-project src/OlimposHub.Web` |
| `Remove-Migration` | `dotnet ef migrations remove ...` (mesmos `--project/--startup-project`) |
| `Drop-Database` | `dotnet ef database drop ...` |

\* Web como *Projeto de Inicialização* e `OlimposHub.Infrastructure` no combo *Projeto padrão*.

> Regra prática: **nunca edite/remova uma migration que já foi para produção**. Crie uma nova corrigindo.

---

## 5. Pacotes NuGet e por que cada um existe

| Pacote | Projeto | Para quê |
|---|---|---|
| `Npgsql.EntityFrameworkCore.PostgreSQL` | Infrastructure | "Driver" EF ↔ Postgres: `UseNpgsql`, LINQ → SQL do Postgres. Traz o EF Core junto |
| `EFCore.NamingConventions` | Infrastructure | `UseSnakeCaseNamingConvention()` → `user_profiles`, `created_at` |
| `Microsoft.Extensions.Configuration.Abstractions` | Infrastructure | Só a interface `IConfiguration` (sem depender do ASP.NET inteiro) |
| `Microsoft.EntityFrameworkCore.Tools` | Web | Comandos de migration (VS e `dotnet ef`). Só desenvolvimento (`PrivateAssets=all`) |

> Versões fixadas em **10.0.x**: pacotes 11.x são para .NET 11 e não instalam em `net10.0`.

---

## 6. Rodando e testando localmente

```powershell
docker compose up -d                # sobe Postgres (5432) e pgAdmin (5050)
docker ps                           # confere se estão "Up"
dotnet ef database update --project src/OlimposHub.Infrastructure --startup-project src/OlimposHub.Web
dotnet run --project src/OlimposHub.Web   # ou F5 no VS com a Web como projeto de inicialização
```

pgAdmin: http://localhost:5050 (`admin@olimposhub.com` / `admin`) → Register Server → Host **`postgres`**
(nome do serviço no Docker, não `localhost`), porta `5432`, usuário/senha `postgres`/`postgres`.

Consulta rápida pelo terminal:
```powershell
docker exec olimpos-postgres psql -U postgres -d olimposhub -c "\d user_profiles"
```

---

## 7. Onde os dados vão morar (decisões tomadas)

| Banco | Guarda | Status |
|---|---|---|
| **Postgres** | `user_profiles`, `user_logins`, `plans`, `subscriptions` | só `user_profiles` existe |
| **MongoDB** | `projects`, `project_api_keys`, execuções/eventos (Argos) | ainda não implantado |

- Os documentos do Mongo guardam o `UserId` (o `Guid` de `user_profiles.Id`) para saber de quem são.
- **Não existe FK entre bancos**: ao excluir um usuário, o código precisa apagar os dados dele no Mongo.
- Ideias e decisões em aberto: [[Ideias e Decisões]]. Regras do projeto: `CLAUDE.MD` (raiz do repositório). Próxima: [[Entrega 2 - Login e Área Logada]].

---

## 8. Glossário rápido

- **DI (Injeção de Dependência):** você pede uma interface no construtor, o container entrega a implementação.
- **Método de extensão:** método `static` com `this` no 1º parâmetro; "aparece" como se fosse do tipo estendido.
- **DbContext / DbSet:** sessão com o banco / uma tabela consultável.
- **Migration:** versão do esquema do banco em código.
- **Upsert:** "insere se não existe, atualiza se existe".
- **POCO:** classe simples, sem dependência de framework.
- **snake_case:** `nome_assim` (padrão do Postgres) vs. PascalCase `NomeAssim` (padrão do C#).
- **User Secrets:** cofre local de configurações sensíveis, fora do repositório.

---

## 9. Exercícios para fixar (faça no VS, sem medo: dá para desfazer)

1. **Siga uma chamada:** a partir de `builder.Services.AddInfrastructure(...)`, use **F12** (Ir para Definição) até chegar no `UserProfileConfiguration`.
2. **Quebre de propósito:** apague temporariamente a connection string do `secrets.json` e rode a Web. Leia o erro. Depois restaure.
3. **Migration de treino:** adicione `public string? Bio { get; set; }` ao `UserProfile`, rode `Add-Migration AddBio`, leia o arquivo gerado
   (veja o `AddColumn` no `Up` e o `DropColumn` no `Down`). Depois `Remove-Migration` e apague a propriedade.
4. **Veja o SQL gerado:** no `appsettings.Development.json`, coloque `"Microsoft.EntityFrameworkCore.Database.Command": "Information"`
   dentro de `Logging:LogLevel` e observe os `INSERT/SELECT` no console quando o login existir.
5. **Responda sem olhar:** por que o mapeamento fica na Infrastructure e não com atributos na entidade? (resposta na seção 3, passo 6)

---

## 10. Próximos passos do backend

1. Login com GitHub (Cookie Auth + `AspNet.Security.OAuth.GitHub`, escopo `user:email`) chamando o `UserSyncService`.
2. Tabela `user_logins` (multi-provedor).
3. `UseForwardedHeaders` + `DataProtection` em disco (para rodar atrás do proxy na VPS).
4. MongoDB + projetos, API keys e os endpoints do Argos (`started` → `executionId` → `succeeded`/`failed`).
