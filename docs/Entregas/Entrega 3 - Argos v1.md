---
tags: [entrega, argos, mongo, deploy]
entrega: 3
data: 2026-12-06
status: concluída
---
# Guia de Atualizações 3: Argos utilizável (Projetos, Endpoints, Gráficos, Plano Free e Deploy)

> Continuação da [[Entrega 2 - Login e Área Logada]] (login, landing e área logada).
> Esta é a **Entrega 3**: a primeira versão que dá para usar de verdade e subir na VPS.
> Leia com o código aberto ao lado: cada seção aponta o arquivo real.
> Para colocar no ar, siga o [[Deploy Hostinger KVM 2]]. Próximos passos: [[Roadmap do Argos]].

---

## 0. Resumo em uma frase

O usuário cria um **projeto**, recebe **uma chave** e **três endpoints** (*em andamento*, *concluído*, *deu erro*).
O job dele chama esses endpoints, e cada chamada vira uma **execução no MongoDB**. As telas mostram **gráficos**
de execuções, falhas e duração, sempre dentro dos **limites do plano Free**.

---

## 1. O que foi feito (checklist)

| Área | O que | Onde |
|---|---|---|
| Domínio | `Project`, `ProjectApiKey`, `Execution`, `ExecutionStatus` | `Domain/Argos/*` |
| Domínio | Limites do plano Free | `Domain/Plans/PlanLimits.cs` |
| Application | Contratos (interfaces) e DTOs do Argos, planos e notificações | `Application/Argos/*`, `Plans/*`, `Notifications/*` |
| Mongo | Conexão, convenções, coleções e índices (incluindo TTL) | `Infrastructure/Mongo/ArgosMongoContext.cs` |
| Projetos | CRUD, geração/troca de chave, exclusão em cascata | `Infrastructure/Argos/ProjectService.cs` |
| Ingestão | started / succeeded / failed + contador mensal atômico | `Infrastructure/Argos/ExecutionIngestionService.cs` |
| Análise | Agregação por dia/status, média e p95 de duração | `Infrastructure/Argos/ArgosAnalyticsService.cs` |
| Plano | Uso x limites; trava de projetos e execuções | `Infrastructure/Plans/PlanService.cs` |
| E-mail | Envio SMTP e template de falha **prontos, mas desligados** | `Infrastructure/Notifications/*` |
| API | Endpoints REST `/api/v1/argos/executions/...`, chave no header, rate limit | `Api/Endpoints/*`, `Api/Program.cs` |
| Telas | Painel, Projetos, Novo projeto, Detalhe (4 abas) | `Web/Components/Pages/App/*` |
| Telas | Gráficos (barras empilhadas + linha) sem biblioteca JS | `Web/Components/Charts/*` |
| Telas | Guia de integração (curl, PowerShell, C#), tabela de execuções, card do plano | `Web/Components/Argos/*` |
| Deploy | Dockerfiles, compose de produção com Traefik + HTTPS, backup | `src/*/Dockerfile`, `docker-compose.prod.yml`, `deploy/backup.sh` |
| Docs | Este guia + guia de deploy | [[Entrega 3 - Argos v1]], [[Deploy Hostinger KVM 2]] |

---

## 2. Onde cada dado mora

```
PostgreSQL (relacional)                 MongoDB (documentos)
─────────────────────────               ─────────────────────────────────────────
user_profiles  ◄──── UserId (Guid) ───  projects          { _id, userId, name, notifyOnFailure, ... }
(planos/assinaturas no futuro)          project_api_keys  { _id, projectId, userId, prefix, hash }
                                        executions        { _id, projectId, userId, status, startedAt,
                                                            durationMs, startPayload, resultPayload, expiresAt }
                                        usage_monthly     { _id: "<userId>:2026-12", executions }
```

- **Não existe chave estrangeira entre os dois bancos.** O elo é o `UserId` (o mesmo `Guid` de `user_profiles.Id`),
  gravado em todo documento e indexado.
- Apagar um projeto apaga **também** a chave e as execuções dele. É o código que faz isso (`ProjectService.DeleteAsync`),
  porque o Mongo não tem "ON DELETE CASCADE".

### 2.1 Por que Guid aparece como `UUID(...)` no Mongo?
Em `ArgosMongoContext` registramos `GuidSerializer(GuidRepresentation.Standard)`. Sem isso o driver usa um
formato antigo e o mesmo Guid fica "embaralhado" quando visto no `mongosh`. Com o formato **Standard**, o
`UUID('1111…')` do shell é exatamente o `Guid` do C#.

### 2.2 Convenções (por que os campos ficam em camelCase)
Também em `ArgosMongoContext` há um `ConventionPack`:
- **camelCase** nos campos (`StartedAt` → `startedAt`);
- **enum como texto** (`"Failed"` em vez de `2`: legível e seguro se a ordem do enum mudar);
- **ignorar campos extras** (documento antigo com campo removido não quebra a leitura).

Ele é aplicado só às classes do namespace `OlimposHub.*`.

### 2.3 Índices (o "por que" de cada um)

| Coleção | Índice | Serve para |
|---|---|---|
| `projects` | `userId + createdAt desc` | listar os projetos do usuário |
| `project_api_keys` | `hash` **único** | achar o projeto pela chave em cada chamada da API (rápido) |
| `executions` | `projectId + startedAt desc` | gráficos e lista de um projeto |
| `executions` | `userId + startedAt desc` | painel geral (todos os projetos) |
| `executions` | `expiresAt` **TTL** | o próprio Mongo apaga execuções vencidas (retenção do plano) |

O **TTL** é a forma de "apagar dados antigos" sem escrever nenhum job: cada execução já nasce com
`expiresAt = agora + 7 dias` (plano Free), e o Mongo remove o documento sozinho, em até cerca de 1 minuto depois disso.

---

## 3. A chave de API (segurança)

Arquivo: `Infrastructure/Argos/ApiKeyGenerator.cs`

1. **Geração:** 32 bytes aleatórios criptograficamente seguros (`RandomNumberGenerator`), em Base64 URL, com o
   prefixo `argos_` (ex.: `argos_Rrt2RRdmd5tx…`).
2. **O banco guarda só o hash SHA-256** da chave e os 12 primeiros caracteres (o "prefixo", para você reconhecer
   qual chave é na tela).
3. A chave completa aparece **uma única vez**: logo após criar o projeto ou gerar uma nova. Se vazar o banco,
   ninguém consegue usar as chaves.
4. Cada chamada da API calcula o hash da chave recebida e procura pelo índice único. É a mesma ideia de guardar
   senha com hash (para chave aleatória longa, SHA-256 basta; não precisa de bcrypt).

> Perdeu a chave? Tela do projeto → **Configurações** → **Gerar nova chave**. A antiga para de funcionar na hora.

---

## 4. Os 3 endpoints (API)

Arquivo: `Api/Endpoints/ArgosEndpoints.cs`. A chave vai no header `X-Argos-Key`. O corpo é opcional.

| Endpoint | O que faz | Resposta |
|---|---|---|
| `POST /api/v1/argos/executions/started` | cria a execução **em andamento** | `201 { executionId, status: "running" }` |
| `POST /api/v1/argos/executions/{id}/succeeded` | finaliza como **concluída** e calcula a duração | `200 { executionId, status, durationMs }` |
| `POST /api/v1/argos/executions/{id}/failed` | finaliza como **falha** | `200 { ... }` |
| `POST /api/v1/argos/executions/succeeded` | registra uma concluída **sem** ter chamado o started | `200` (duração fica vazia) |
| `POST /api/v1/argos/executions/failed` | idem, para falha | `200` |
| `GET /api/health` | o servidor está de pé? | `200 { status: "ok" }` |

**Erros** (todos devolvem `{ "error": "mensagem em português" }`):

| Código | Quando |
|---|---|
| 401 | chave ausente ou inválida |
| 404 | `executionId` não existe **neste** projeto |
| 409 | execução já finalizada (chamou succeeded duas vezes, por exemplo) |
| 413 | corpo maior que o plano permite (Free: 16 KB) |
| 429 | limite mensal do plano atingido **ou** mais de 120 chamadas/minuto na mesma chave |

**Corpo que não é JSON?** Vira `{"mensagem": "<o texto>"}`. Assim um `curl -d 'deu ruim'` também funciona.

### 4.1 Por que a chave é checada num *endpoint filter*?
Em vez de repetir "valida a chave" nos 5 endpoints, o grupo `/api/v1/argos/executions` tem um filtro
(`RequireApiKeyAsync`) que roda antes de todos. Ele valida a chave e guarda o projeto encontrado
(`ApiKeyContext`) em `HttpContext.Items`. Os endpoints só leem de lá.

### 4.2 Rate limit (`Api/Endpoints/RateLimiting.cs`)
É uma janela fixa de **120 chamadas por minuto, por chave** (sem chave, por IP). Protege a VPS de um loop
infinito no job de alguém. Quem passa do limite recebe 429.

### 4.3 Concorrência: finalizar duas vezes ao mesmo tempo
`FinishAsync` faz `ReplaceOne` com filtro `{ _id, status: "Running" }`. Se duas chamadas chegarem juntas,
só a primeira encontra o documento ainda `Running`; a segunda recebe **409**. Não é preciso lock.

---

## 5. Limite do plano Free

Arquivo: `Domain/Plans/PlanLimits.cs`

| Limite | Free |
|---|---|
| Projetos | 3 |
| Execuções por mês | 5.000 |
| Histórico (retenção) | 7 dias |
| Corpo por chamada | 16 KB |

- **Projetos:** `ProjectService.CreateAsync` conta os projetos e lança `PlanLimitExceededException`. A tela
  desabilita o botão "Novo projeto" e explica o motivo.
- **Corpo:** a API verifica o tamanho antes de salvar e devolve 413.
- **Retenção:** é feita pelo `expiresAt` + índice TTL (seção 2.3).
- **Execuções/mês:** é o ponto mais delicado. Veja abaixo.

### 5.1 O contador mensal atômico (`PlanService.TryConsumeExecutionAsync`)
Errado (condição de corrida): "lê o contador, se < 5000 grava +1". Duas chamadas simultâneas leem 4999 e as duas passam.

Certo, numa operação só no banco:

```csharp
filter: { _id: "<userId>:2026-12", executions: { $lt: 5000 } }
update: { $inc: { executions: 1 } }, upsert: true
```

- Se o documento existe e está abaixo do limite → incrementa. ✅
- Se ainda não existe (primeira execução do mês) → o upsert cria com 1. ✅
- Se já está em 5000 → o filtro não casa, o upsert tenta **criar** outro documento com o mesmo `_id` → o Mongo
  devolve **DuplicateKey** → interpretamos como "limite atingido" → 429. ✅

Foi testado: com o contador em 4999, a próxima chamada passa e a seguinte recebe 429, e o contador para em exatamente 5000.

### 5.2 Onde entra o plano Pro (semana que vem)
`PlanService.GetLimitsAsync(userId)` hoje devolve sempre `PlanLimits.Free` (tem um `TODO plano-pro`).
Quando existir a tabela de assinaturas no Postgres, basta consultar a assinatura ativa e devolver
`PlanLimits.Pro`. **Todo o resto** (API, telas, contador) já lê os limites por esse método.

---

## 6. Alerta de e-mail (pronto, desligado)

O usuário já pode marcar **"Notificar por e-mail quando der erro"** no projeto; a flag é salva em `notifyOnFailure`.

| Peça | Arquivo | Estado |
|---|---|---|
| Interface do envio | `Application/Notifications/IEmailSender.cs` | ativa |
| Implementação SMTP | `Infrastructure/Notifications/SmtpEmailSender.cs` | compilada, **não registrada** |
| Template HTML/texto do e-mail | `Infrastructure/Notifications/FailureEmailTemplate.cs` | pronto |
| Quem decide enviar | `Infrastructure/Notifications/FailureNotificationService.cs` | só **loga**; envio comentado |
| Registro na DI | `Infrastructure/DependencyInjection.cs` (bloco "ALERTAS POR E-MAIL") | comentado |

**Para ligar** (os passos também estão no comentário do `FailureNotificationService`):
1. Descomente o bloco em `DependencyInjection.cs`.
2. Descomente o bloco de envio em `FailureNotificationService` (busca o e-mail do dono no Postgres e envia).
3. Configure `Email:Smtp:Host`, `Port`, `User`, `Password`, `From` (User Secrets local; no Docker,
   `Email__Smtp__Host` etc.).

> Próximo passo natural: mandar o e-mail **fora** da requisição (fila/background) para a API não esperar o SMTP.

---

## 7. As telas

Todas ficam em `Pages/App` → exigem login, usam o `MainLayout` e são **Interactive Server**.

| Rota | Arquivo | O que tem |
|---|---|---|
| `/painel` | `Painel.razor` | 4 números (execuções, taxa de sucesso, falhas, duração), gráfico por dia, uso do plano, duração por dia, últimas falhas. Primeiro acesso: convite para criar projeto |
| `/projetos` | `Projetos.razor` | cards com último status, execuções/falhas do período, prefixo da chave |
| `/projetos/novo` | `ProjetoNovo.razor` | formulário com validação → mostra a **chave uma vez** + os 3 endpoints com exemplos |
| `/projetos/{id}` | `ProjetoDetalhe.razor` | abas **Visão geral** (gráficos), **Execuções** (filtro por status, clique abre os JSONs), **Integração**, **Configurações** (alerta, nova chave, apagar com confirmação digitando o nome) |

**Componentes reaproveitáveis:**
- `Components/Shared`: `PageHeader`, `StatTile` (número de destaque), `StatusBadge` (ícone + texto),
  `CopyButton`, `Format.cs` (números, durações, "há 5 min", JSON indentado).
- `Components/Argos`: `PlanUsageCard`, `EndpointsGuide` (+ `EndpointSnippets.cs`), `ExecutionsTable`.

**Quem é o usuário logado?** `Web/Auth/ClaimsPrincipalExtensions.cs` → `User.GetUserId()` lê a claim
`olimpos:user_id` do cookie. **Toda** consulta passa esse `userId`, e o serviço filtra por ele: não dá para ver o
projeto de outra pessoa trocando o id na URL (aparece "Projeto não encontrado").

### 7.1 Gráficos sem biblioteca
`Components/Charts/StatusBarChart.razor` e `DurationLineChart.razor` são **HTML + CSS** (a linha é um `<svg>`)
gerados no servidor. Não há Chart.js nem ApexCharts. Os motivos:
- nada de JS extra para baixar, e funciona igual no modo claro e escuro;
- o tooltip é CSS puro (`group-hover`), funciona até sem o circuito do Blazor conectado;
- `ChartMath.cs` calcula escalas "redondas" (0, 5, 10, 15 e, para tempo, 30 s, 1 min, 2 min...).

Regras de visualização aplicadas:
- **Cores de status validadas para daltonismo**, em claro e escuro: verde-azulado `#0e9384` (concluída),
  vermelho `#dc3c3d` (falha), azul `#465fff` (em andamento). Ficam no `@theme` de `Styles/app.css` como
  `status-succeeded/failed/running`.
- A cor **nunca está sozinha**: badge tem ícone + texto, gráfico tem legenda, tooltip e **"Ver como tabela"**.
- Barras finas com 2px de espaço entre segmentos, grade discreta, um único eixo Y.
- Dia sem dado de duração **interrompe** a linha (não inventa valor).

### 7.2 Copiar para a área de transferência
`wwwroot/js/olimpos.js` ganhou `[data-copy="texto"]`: clicou, copiou, e o botão mostra "Copiado!" por 1,5s
(atributo `data-copied` + variante Tailwind `group-data-copied/copy:`).

---

## 8. Mudanças de configuração

| O quê | Antes | Agora |
|---|---|---|
| Mongo local (`docker-compose.yml`) | porta 27017 | **27018** (no Windows a 27017 estava ocupada por um MongoDB instalado na máquina, ver seção 10) |
| User Secrets (Web e Api) | — | `ConnectionStrings:Mongo = mongodb://localhost:27018` |
| `appsettings.Development.json` (Web) | — | `Argos:PublicApiUrl` / `PublicAppUrl` (URLs mostradas nos exemplos) |
| `Web/Program.cs` | — | cultura **pt-BR** fixa + `InitializeInfrastructureAsync(applyMigrations: true)` |
| `Api/Program.cs` | template Weather | endpoints do Argos, rate limit, health, `InitializeInfrastructureAsync(false)` |

**Quem aplica as migrations?** Só a **Web**, ao subir. A Api só garante os índices do Mongo. Assim as duas não
tentam migrar o banco ao mesmo tempo. A inicialização tenta 10 vezes, com 3s de intervalo, porque no Docker o
banco pode ainda estar subindo.

### Rodando localmente agora
```bash
docker compose up -d                          # Postgres 5432, Mongo 27018, pgAdmin 5050
dotnet run --project src/OlimposHub.Web       # http://localhost:5200 (migra o banco sozinho)
dotnet run --project src/OlimposHub.Api       # http://localhost:5043 (recebe as execuções)
```
Crie um projeto na tela, copie o exemplo de curl da aba **Integração** e rode no terminal: o gráfico se atualiza
ao clicar em **Atualizar**.

---

## 9. Deploy (resumo; detalhes no [[Deploy Hostinger KVM 2]])

```
Internet ──► Traefik (80/443, HTTPS Let's Encrypt)
               ├── https://DOMINIO/api/*  ──► api  (container, porta 8080)
               └── https://DOMINIO/*      ──► web  (container, porta 8080)
                                               │
                                   rede interna do Docker (sem porta pública)
                                               ├── postgres
                                               └── mongo (com usuário e senha)
```

- `src/OlimposHub.Web/Dockerfile`: 3 estágios. **Node** gera o CSS, o **SDK** publica com
  `-p:SkipTailwind=true` e o **aspnet** (Debian) roda como usuário sem privilégios. As chaves do DataProtection
  ficam em `/app/keys` (volume).
- `src/OlimposHub.Api/Dockerfile`: 2 estágios (SDK → aspnet).
- `docker-compose.prod.yml`: limites de memória (total cerca de 2,7 GB, sobra bastante nos 8 GB da KVM 2), rotação de logs,
  healthchecks e tudo configurado pelo `.env` (modelo em `.env.example`).
- `deploy/backup.sh`: `pg_dump` + `mongodump` com retenção de 7 dias (agendar no cron).

**Testado localmente:** a stack de produção inteira subiu com Traefik e HTTPS:
- `/api/health` responde 200 e HTTP redireciona para HTTPS;
- `/painel` sem login volta para a landing;
- o login gera `redirect_uri` com `https://`, escopo só `user:email`;
- as migrations e os índices foram criados (Mongo com autenticação);
- memória em uso: web cerca de 70 MB, api cerca de 35 MB, postgres cerca de 60 MB, mongo cerca de 400 MB.

---

## 10. Bugs encontrados no caminho (vale aprender)

1. **"A chave é válida mas a API diz 401".** A Api conectava em `localhost:27017`, mas no Windows havia um
   **MongoDB instalado como serviço** ouvindo em `127.0.0.1:27017`, e o Docker ouvia em `[::]:27017`. A Api caiu
   no Mongo do Windows, e os dados de teste estavam no do Docker. **Lição:** quando "os dados somem", confira
   *em qual servidor* você está conectado (`netstat -ano | findstr 27017`, `Get-Service *mongo*`). Solução:
   o Docker passou a usar a porta 27018.
2. **`Base64UrlTextEncoder` não existe numa class library.** Ele é do ASP.NET. Trocado por
   `System.Buffers.Text.Base64Url`, que vem no próprio .NET.
3. **`configuration.Get<T>()` não compilava na Infrastructure** porque falta o pacote Binder. Para o bloco do SMTP,
   a leitura das chaves foi feita uma a uma (`configuration["Email:Smtp:Host"]`), sem pacote novo.
4. **Aviso `libgssapi_krb5.so.2` no container:** o Npgsql tenta Kerberos por padrão. Desligado com
   `GSS Encryption Mode=Disable` na connection string de produção.

---

## 11. Glossário novo

| Termo | Significado |
|---|---|
| **TTL index** | índice do Mongo que apaga o documento quando a data do campo passa |
| **Upsert** | "update ou insert": atualiza se existe, cria se não existe |
| **Operação atômica** | acontece inteira ou não acontece; ninguém vê "pela metade" |
| **Hash** | impressão digital de mão única: dá para comparar, não dá para voltar ao original |
| **Rate limit** | limite de chamadas por intervalo de tempo |
| **Endpoint filter** | código que roda antes de um grupo de endpoints (como um middleware só deles) |
| **p95** | 95% das execuções terminam em até esse tempo (ignora os 5% mais lentos) |
| **Reverse proxy** | servidor na frente (Traefik) que recebe tudo e repassa para o container certo |
| **Let's Encrypt** | autoridade que emite certificado HTTPS grátis e renova sozinha |

---

## 12. Exercícios

1. No `mongosh` (`docker exec -it olimpos-mongo mongosh olimposhub`), rode
   `db.executions.find().sort({startedAt:-1}).limit(3)` depois de chamar a API. Encontre o `expiresAt`.
2. Mude `PlanLimits.Free` para 2 projetos, rode e tente criar o terceiro. O que a tela mostra?
3. Chame `/started` e depois `/succeeded` duas vezes com o mesmo id. Qual código volta na segunda?
4. Leia `ArgosAnalyticsService.GetStatsAsync` e identifique os dois ramos do `$facet`. Por que um `$facet` só, em vez de duas consultas?
5. Envie um corpo de 20 KB e confira o 413. Onde fica essa verificação?

---

## 13. Pendências e próximos passos

- **Plano Pro** (semana que vem): tabela `plans`/`subscriptions` no Postgres, Stripe, `PlanLimits.Pro`,
  `PlanService.GetLimitsAsync` lendo a assinatura.
- **E-mail de falha:** ligar o SMTP (seção 6), de preferência numa fila em background.
- **"Travadas":** execuções `Running` há muito tempo (o job morreu sem avisar) poderiam virar alerta.
- **Testes automatizados:** ainda não há projeto de testes; o fluxo foi testado manualmente (curl + navegador).
- **`user_logins`** (multi-provedor) continua planejado.
