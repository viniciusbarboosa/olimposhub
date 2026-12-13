---
tags: [dev, debug, worker, agendador, localhost]
data: 2026-12-13
status: vivo
---
# Como debugar o OlimposHub em localhost

Guia para quem desenvolve: como subir tudo no PC, onde olhar quando algo dá errado e, principalmente, como achar problema no **Worker** (o Agendador), que não tem tela nem porta e por isso é o mais difícil de enxergar.
Veja também: [[Entrega 6 - Argos Agendador]], [[Entrega 7 - Landings, Tema e Endereços]], [[Deploy Hostinger KVM 2]].

---

## 0. Checklist de 1 minuto (antes de qualquer coisa)

| Pergunta | Como conferir | Se não |
|---|---|---|
| Docker está rodando? | `docker compose ps` na raiz: `olimpos-postgres`, `olimpos-mongo` e `olimpos-pgadmin` "Up" | abra o Docker Desktop e rode `docker compose up -d` |
| Os 3 processos estão de pé? | Web em http://localhost:5200, Api em http://localhost:5043/api/health, Worker com a janela de console aberta | veja a seção 1 |
| Cada projeto tem os seus secrets? | `dotnet user-secrets list --project src/OlimposHub.Web` (repita com `Api` e `Worker`) | seção 1.2 |
| Tem dois Workers rodando ao mesmo tempo? | Gerenciador de Tarefas → procurar `OlimposHub.Worker` (VS **e** terminal) | feche um: não quebra nada (a reserva é atômica), mas confunde os logs |
| Mudou o código e "nada mudou"? | o build terminou? (`dotnet build` falha quando a Web/Worker em execução trava as DLLs) | pare o processo e rode de novo |

---

## 1. Subir tudo no PC

### 1.1 Bancos
```powershell
docker compose up -d        # na raiz do repositório
docker compose ps
```
| Serviço | Endereço no PC | Usuário/senha |
|---|---|---|
| Postgres | `localhost:5432`, banco `olimposhub` | `postgres` / `postgres` |
| pgAdmin | http://localhost:5050 | `admin@olimposhub.com` / `admin` (servidor: host `postgres`, porta 5432) |
| MongoDB | `mongodb://localhost:27018`, banco `olimposhub` | sem senha |

> Porta **27018** de propósito: a 27017 do Windows costuma estar ocupada por um MongoDB instalado. Se você conectar na 27017, vai ver um banco vazio e achar que os dados sumiram.

### 1.2 Secrets (um conjunto por projeto)
Cada projeto lê os **seus** User Secrets. Esquecer o do Worker é o erro mais comum.
```powershell
dotnet user-secrets list --project src/OlimposHub.Web
dotnet user-secrets list --project src/OlimposHub.Api
dotnet user-secrets list --project src/OlimposHub.Worker
```
Precisam ter pelo menos:
```powershell
dotnet user-secrets set "ConnectionStrings:Postgres" "Host=localhost;Port=5432;Database=olimposhub;Username=postgres;Password=postgres" --project src/OlimposHub.Worker
dotnet user-secrets set "ConnectionStrings:Mongo" "mongodb://localhost:27018" --project src/OlimposHub.Worker
```
A Web também precisa de `Authentication:GitHub:ClientId` e `ClientSecret` (OAuth App **de desenvolvimento**, callback `http://localhost:5200/signin-github`).

### 1.3 Rodar os 3 juntos

**Visual Studio (recomendado para debugar):** botão direito na solução → **Configurar Projetos de Inicialização** → **Vários projetos de inicialização** → `OlimposHub.Web`, `OlimposHub.Api` e `OlimposHub.Worker` = **Iniciar**. Um F5 sobe os três, com breakpoints funcionando nos três ao mesmo tempo.

**Terminal (3 janelas):**
```powershell
dotnet run --project src/OlimposHub.Web      # http://localhost:5200
dotnet run --project src/OlimposHub.Api      # http://localhost:5043
dotnet run --project src/OlimposHub.Worker   # sem porta: só log no console
```
Para usar breakpoint com `dotnet run`: VS → **Depurar → Anexar ao Processo** (`Ctrl+Alt+P`) → procure `OlimposHub.Worker.exe` (ou `.Web`/`.Api`).

---

## 2. Logs: onde e como deixar mais detalhados

- Cada processo escreve no **próprio console** (ou na janela **Saída** do VS, em "Mostrar saída de: Depurar").
- Nível de log por `appsettings.Development.json` de cada projeto. O do Worker já vem com `"OlimposHub": "Debug"`; para a Web/Api, adicione:
  ```json
  "Logging": { "LogLevel": { "Default": "Information", "Microsoft.AspNetCore": "Warning", "OlimposHub": "Debug" } }
  ```
- Ver o SQL que o EF Core manda para o Postgres: `"Microsoft.EntityFrameworkCore.Database.Command": "Information"`.
- **Nunca** logue cabeçalho, corpo ou resposta do Agendador: podem ter tokens do usuário. Os logs existentes já evitam isso.

---

## 3. Worker (Argos Agendador): o guia completo

### 3.1 Como ele funciona, em 30 segundos
```
a cada 20 s (Scheduler:PollSeconds)
 ├─ BeatAsync        → grava "estou vivo" em worker_heartbeats (a tela usa isso)
 ├─ ClaimDueAsync    → reserva os agendamentos vencidos (enabled + nextRunAt <= agora) ou com "Executar agora" pendente
 │                     (update atômico: troca o nextRunAt antigo pelo próximo; ninguém roda o mesmo duas vezes)
 └─ RunAsync (cada um, até 10 em paralelo)
      ├─ projeto existe?            não → desativa o agendamento, "Não executou"
      ├─ StartAsync no Monitoramento → cota do mês acabou? → "Não executou", URL NÃO é chamada
      ├─ abre os cabeçalhos         falhou → "Falhou" (chaves de DataProtection diferentes)
      ├─ SafeSchedulerHttp.SendAsync → https, IP público, sem redirecionamento, tempo limite do plano (30 s)
      └─ FinishAsync + grava lastRun/consecutiveFailures no agendamento
```
Arquivos: `src/OlimposHub.Worker/Scheduler/SchedulerWorker.cs` (o laço) e `src/OlimposHub.Infrastructure/Argos/Scheduler/` (`ScheduleRunner.cs`, `SafeSchedulerHttp.cs`, `ArgosSchedulerService.cs` da tela). Horários: `src/OlimposHub.Domain/Argos/Scheduler/ScheduleTiming.cs`.

### 3.2 O que o console do Worker mostra
| Linha | Significa |
|---|---|
| `Agendador do Argos iniciado (verifica a cada 20 s, até 10 chamadas em paralelo).` | subiu e conectou no Mongo |
| `Volta do agendador: 1 agendamento(s) reservado(s)` *(Debug)* | achou algo vencido e vai rodar |
| `Agendamento {id} executado: Succeeded (HTTP 200, 312 ms) [manual]` | rodou; `[manual]` = botão "Executar agora" |
| `... executado: Failed (HTTP , 30001 ms) \| Tempo esgotado: sem resposta em 30 s.` | falhou; o texto depois do `\|` é o mesmo erro que a tela mostra |
| `não executou: limite mensal de execuções ... atingido` *(Warning)* | a cota do Free acabou: a URL não foi chamada |
| `não executou: projeto ... não existe mais` *(Warning)* | o projeto do Monitoramento foi apagado; o agendamento foi desativado |
| `não foi possível abrir um cabeçalho salvo` *(Warning)* | chaves de criptografia diferentes entre Web e Worker (3.5) |
| `Falha na volta do agendador.` + exceção *(Error)* | normalmente Mongo fora do ar; ele tenta de novo na próxima volta |
| `Agendador do Argos parado.` | desligou depois de esperar as chamadas em andamento |

### 3.3 Sintoma → causa → o que fazer
| Sintoma | Causa provável | Como confirmar / resolver |
|---|---|---|
| Tela mostra **"O agendador está parado"** | Worker não está rodando, ou está ligado em outro Mongo | console do Worker aberto? `db.worker_heartbeats.find()` (3.4): `lastSeenAt` tem que ser de menos de 2 min |
| Worker rodando, mas a tela continua dizendo parado | Worker e Web em bancos diferentes (ex.: Worker na 27017) | `dotnet user-secrets list --project src/OlimposHub.Worker` → `ConnectionStrings:Mongo` tem que ser `mongodb://localhost:27018` |
| Agendamento nunca roda | `enabled: false`, ou `nextRunAt` no futuro | veja o documento (3.4). Para não esperar: botão **Executar agora** ou force (3.4) |
| Rodou num horário "errado" (3 h de diferença) | Mongo guarda **UTC**; a tela mostra no fuso `America/Sao_Paulo` | `nextRunAt: 11:00Z` = 08:00 em Brasília. Está certo |
| "Executar agora" não faz nada | já tem um pedido na fila, ou foi apertado há menos de 1 min | a própria tela avisa; no Mongo, `runRequestedAt` existe = pedido pendente |
| Sempre **"Não executou"** | cota do mês, ou projeto apagado | o motivo está em `lastRun.error` e no log (Warning) |
| Não deixa salvar ("Use https://", "rede interna/privada", "Use um domínio público") ou falha com "aponta para um endereço de rede interna/privada" | você pôs `localhost`, `127.0.0.1`, IP da rede, `http://`, ou um domínio que resolve para IP interno | proposital (proteção SSRF). Veja 3.6 para testar com URL de verdade |
| Falha com "O agendador não segue redirecionamentos: use a URL final" | a URL respondeu 3xx (ex.: `http`→`https`, falta barra no fim) | use a URL final, a que responde 2xx |
| Falha com "não foi possível abrir o valor salvo do cabeçalho" | Web e Worker com chaves de DataProtection diferentes | 3.5 |
| O mesmo agendamento rodou duas vezes | dois Workers com relógios diferentes? Na prática, não acontece | a reserva filtra pelo `nextRunAt` antigo; se aparecer, procure dois processos e mande o `_id` |
| Mudei o intervalo e o próximo horário ficou estranho | a âncora (`anchorUtc`) só muda quando o horário muda | o editor mostra as "próximas 5 execuções" antes de salvar: confira lá |

### 3.4 Olhar e mexer no Mongo (o melhor amigo do Worker)
Abrir o shell dentro do container:
```powershell
docker exec -it olimpos-mongo mongosh olimposhub
```
Ou use o **MongoDB Compass** em `mongodb://localhost:27018`.

```js
// O Worker está vivo? (lastSeenAt tem que ser recente, em UTC)
db.worker_heartbeats.find()

// Estado de todos os agendamentos (sem os cabeçalhos criptografados)
db.schedules.find({}, { name: 1, enabled: 1, method: 1, url: 1, intervalHours: 1, startMinute: 1, endMinute: 1,
                        nextRunAt: 1, runRequestedAt: 1, lastRun: 1, consecutiveFailures: 1 }).pretty()

// Forçar a rodar na próxima volta do Worker (em até 20 s)
db.schedules.updateOne({ name: "Meu agendamento" }, { $set: { enabled: true, nextRunAt: new Date() } })

// Mesmo efeito do botão "Executar agora"
db.schedules.updateOne({ name: "Meu agendamento" }, { $set: { runRequestedAt: new Date() } })

// Execuções que o Agendador criou no Monitoramento (mais novas primeiro)
db.executions.find({ startPayload: /"origem":"agendador"/ }).sort({ startedAt: -1 }).limit(5).pretty()

// Uso do mês (cota do Free)
db.usage_monthly.find().sort({ _id: -1 }).limit(5)
```
> Os `_id` são UUID. Para filtrar por id: `db.schedules.find({ _id: UUID("cole-o-guid-aqui") })`.
> Horários no Mongo estão sempre em **UTC** (`Z` no fim).

### 3.5 Cabeçalhos que não abrem (DataProtection)
O valor dos cabeçalhos é criptografado pela **Web** (ao salvar) e aberto pelo **Worker** (ao chamar). Os dois precisam das **mesmas chaves** e do mesmo nome de aplicação (`SetApplicationName("OlimposHub")`, no `AddInfrastructure`).

| Onde | Pasta das chaves |
|---|---|
| PC (sem `DataProtection:KeysPath`) | `%LOCALAPPDATA%\ASP.NET\DataProtection-Keys` (a mesma para Web e Worker, porque é o mesmo usuário do Windows). O Worker mostra essa linha no início do log |
| Docker/produção | volume `dataprotection_keys` montado em `/app/keys` na Web **e** no Worker |

Causas comuns em localhost:
- você colocou `DataProtection:KeysPath` nos secrets de **um** projeto só;
- apagou a pasta de chaves (o login também cai);
- o agendamento foi criado na VPS e você copiou o banco para o PC (as chaves são outras).

Solução: deixe as chaves iguais e **edite o agendamento digitando o valor do cabeçalho de novo**.

### 3.6 Testar com URLs de verdade (localhost é bloqueado)
O Agendador só aceita `https` e IP público, inclusive no PC. Não dá para apontar para `http://localhost:5043`. Para testar:

| Quero testar | URL |
|---|---|
| sucesso | `https://example.com/` (GET) ou `https://httpbin.org/anything` (ecoa método, cabeçalhos e corpo) |
| falha HTTP | `https://httpbin.org/status/500` |
| tempo limite (30 s) | `https://httpbin.org/delay/35` |
| redirecionamento bloqueado | `https://httpbin.org/redirect/1` |
| proteção SSRF | `https://localtest.me/` (esse domínio aponta para 127.0.0.1: tem que ser bloqueado) |
| minha API local | um túnel com https público: `cloudflared tunnel --url http://localhost:5043` gera um `https://....trycloudflare.com` |
| um mock do Argos | crie o mock em produção e use a URL pública `https://argos.olimposhub.tech/api/v1/argos/mock/{slug}/...` |

> `httpbin.org/anything` é ótimo para ver **exatamente** o que o Worker mandou: a resposta aparece no corpo do "succeeded" da execução no Monitoramento.

### 3.7 Breakpoints que valem a pena
| Arquivo | Método | Para quê |
|---|---|---|
| `SchedulerWorker.cs` | `TickAsync` | ver se a volta acontece e quantas vagas tem |
| `ScheduleRunner.cs` | `ClaimDueAsync` | ver o que veio do Mongo e se a reserva deu certo (`result.ModifiedCount == 1`) |
| `ScheduleRunner.cs` | `RunAsync` | seguir uma execução inteira |
| `SafeSchedulerHttp.cs` | `SendAsync` / `ConnectSafelyAsync` | ver a requisição montada e o IP resolvido (por que bloqueou) |
| `ScheduleTiming.cs` | `NextRunUtc` | conferir a conta do próximo horário |

Dicas:
- Breakpoint parado por mais de 30 s **estoura o tempo limite** da chamada (vira "Falhou"). É normal durante o debug.
- Para não esperar 20 s a cada volta: `"Scheduler": { "PollSeconds": 3 }` no `src/OlimposHub.Worker/appsettings.Development.json` (mínimo 2; em produção fica 20).
- `ScheduleTiming` é puro (sem banco): dá para testar uma conta de horário num `csharprepl` ou num teste, sem subir nada.

### 3.8 Testar a imagem Docker do Worker no PC
```powershell
docker build -f src/OlimposHub.Worker/Dockerfile -t olimposhub-worker-teste .
docker run --rm -e ConnectionStrings__Mongo=mongodb://host.docker.internal:27018 `
  -e "ConnectionStrings__Postgres=Host=host.docker.internal;Port=5432;Database=olimposhub;Username=postgres;Password=postgres" `
  olimposhub-worker-teste
```
`Ctrl+C` para parar. Atenção: dentro do container as chaves são **outras** (pasta `/app/keys` vazia), então cabeçalhos salvos pelo PC não abrem ali. Isso é esperado.

---

## 4. Web (Blazor)

### 4.1 Primeiro: que tipo de página quebrou?
O erro aparece em lugares diferentes conforme o tipo da página:

| Tipo | Quais | Como roda | Onde o erro aparece |
|---|---|---|---|
| **Estática** (SSR) | `Pages/Public/*`: landings, `/entrar`, 404 | o servidor monta o HTML e pronto; sem conexão aberta | na hora: página `/Error` (produção) ou a tela de exceção do ASP.NET (desenvolvimento) + console da Web |
| **Interativa** (Interactive Server) | `Pages/App/*`: painel, projetos, database, mocks, agendador | o HTML é montado, depois o navegador abre uma conexão **SignalR** (`/_blazor`) e cada clique roda C# no servidor | **faixa vermelha** no rodapé ("Ocorreu um erro inesperado. Recarregar", em `Layout/MainLayout.razor`) + console do navegador + console da Web |

> Na página interativa, uma exceção não tratada **mata a conexão** (o "circuito"): depois dela nenhum clique funciona até recarregar. Por isso "cliquei e nada acontece" quase sempre é um erro anterior que passou despercebido.

### 4.2 Ver o erro completo
1. **Console da Web** (janela do `dotnet run` ou **Saída → Depurar** no VS). Procure `Unhandled exception rendering component` ou `Unhandled exception in circuit`: a pilha mostra o arquivo `.razor` e a linha.
2. **DevTools do navegador** (`F12` → **Console**). Com `"DetailedErrors": true` (já ligado em `src/OlimposHub.Web/appsettings.Development.json`) a mensagem e a pilha aparecem aqui também. Sem isso só aparece *"For more details turn on detailed exceptions"*.
3. **DevTools → Rede → `_blazor`**: tem que estar com status **101** (WebSocket). Na aba **Mensagens** dá para ver a conversa com o servidor. Se fechou, a conexão caiu (erro, servidor reiniciado, Wi-Fi).

> `DetailedErrors` **só** em desenvolvimento: em produção ele mostraria a pilha do servidor para qualquer usuário.

### 4.3 Breakpoint em arquivo `.razor`
- Com o VS rodando a Web em **Depurar** (F5), breakpoint funciona dentro do `@code { }` e também em expressões `@(...)` do HTML.
- **O `OnInitializedAsync` roda duas vezes** nas páginas interativas: uma na pré-renderização (o HTML inicial) e outra quando a conexão abre. Não é bug, é o *prerender*. Consequências:
  - o breakpoint para duas vezes;
  - uma consulta pesada roda duas vezes;
  - **JavaScript não pode ser chamado** na primeira: use `OnAfterRenderAsync(firstRender)` para `IJSRuntime`.
- Para ver o valor de um campo na tela sem breakpoint: `<pre>@System.Text.Json.JsonSerializer.Serialize(meuObjeto)</pre>` temporário (e apague depois).
- Log de dentro do componente: `@inject ILogger<MinhaPagina> Logger` e `Logger.LogInformation(...)` (vai para o console da Web).

### 4.4 Erros típicos do Blazor e a correção
| Mensagem / sintoma | Por que acontece | Correção |
|---|---|---|
| `NullReferenceException` ao abrir a página | o HTML renderiza **antes** do `OnInitializedAsync` terminar (os dados ainda são `null`) | `@if (dados is null) { carregando... } else { ... }` |
| `JavaScript interop calls cannot be issued at this time` | chamou JS durante a pré-renderização | mova para `OnAfterRenderAsync` com `if (firstRender)` |
| `The current thread is not associated with the Dispatcher` | atualizou a tela a partir de um timer/tarefa de fundo | `await InvokeAsync(StateHasChanged)` (o `AgendadorHome` faz isso no polling do "Executar agora") |
| Tela não atualiza depois de um timer ou evento externo | o Blazor só redesenha sozinho depois de eventos da própria tela | chame `InvokeAsync(StateHasChanged)` |
| `A second operation was started on this context instance` | o `DbContext` (Postgres) vive o circuito inteiro; duas consultas ao mesmo tempo nele quebram | `await` uma de cada vez (sem `Task.WhenAll` no mesmo contexto) |
| `@bind`/`@onclick` não fazem nada | a página é **estática** (pasta `Pages/Public`) ou a conexão caiu | página com interação vai em `Pages/App`; confira o `_blazor` (4.2) |
| `Headers are read-only, response has already started` | redirecionou (`NavigateTo`) depois que a resposta já começou | em página estática, redirecione cedo (no `OnInitialized`) ou use um link |
| Formulário em página estática não envia | formulário SSR precisa de `FormName` e `[SupplyParameterFromForm]` | ou leve a tela para `Pages/App` (interativa) |
| Script/JS só funciona no primeiro carregamento | a navegação "enhanced" troca o conteúdo sem recarregar a página | use atributos `data-*` com delegação de eventos, como o `wwwroot/js/olimpos.js` |
| Estilo do `Componente.razor.css` não aplica | CSS isolado só vale para o HTML daquele componente | confira o `<link href="OlimposHub.Web.styles.css">` no `App.razor`; para filhos, use `::deep` |
| Página perde o que eu digitei depois de "Reconectando" | o estado do circuito fica na memória do servidor; reiniciar a Web apaga | normal em desenvolvimento (Hot Reload/restart). Em produção acontece no deploy |
| Hot Reload não aplicou | algumas mudanças (assinatura de método, `@page`, arquivos `.cs` novos) exigem reiniciar | `Ctrl+Shift+F5` no VS, ou pare e rode de novo |

### 4.5 Outros sintomas da Web

| Sintoma | Onde olhar |
|---|---|
| Página pública (landing, `/entrar`) "não reage" | é de propósito: páginas públicas são HTML estático (sem SignalR). Interação ali só por `wwwroot/js/olimpos.js` |
| CSS novo não aparece | o build da Web roda o Tailwind; para editar com recarga: `npm run css:watch` em `src/OlimposHub.Web`. `wwwroot/css/app.css` é gerado, não edite |
| Tema escuro não fica salvo | DevTools → Aplicativo → Cookies → `olimpos.theme` (`dark`/`light`). O servidor lê esse cookie e devolve `<html class="dark">` |
| Login dá erro | a tela `/entrar?erro=...` diz qual. `github-nao-configurado` = faltam os secrets do GitHub na Web |
| GitHub: "redirect_uri is not associated" | o callback do OAuth App de **desenvolvimento** tem que ser `http://localhost:5200/signin-github` |
| Não consigo sair/entrar como outro usuário | apague o cookie `olimpos.session` no DevTools ou use janela anônima |

### 4.6 Simular produção (olimposhub.tech + argos.olimposhub.tech) no PC
Em produção a Web separa o que cada endereço mostra (`Web/Hosting/SiteHosts.cs`). No PC isso fica desligado. Para testar igual à produção, use o `localtest.me` (todo subdomínio dele aponta para 127.0.0.1):
```powershell
$env:Sites__MainHost = "olimpos.localtest.me"
$env:Sites__ArgosHost = "argos.olimpos.localtest.me"
dotnet run --project src/OlimposHub.Web --urls http://0.0.0.0:5210
curl.exe -I -H "Host: olimpos.localtest.me" http://127.0.0.1:5210/painel   # 302 para https://argos.olimpos.localtest.me/painel
```
Os links gerados usam `https://`, então no navegador só dá para seguir os redirecionamentos olhando os cabeçalhos (curl). O login com GitHub não funciona nesse modo.

---

## 5. Api (ingestão, Database e Mocks)

- `GET http://localhost:5043/api/health` → `{"status":"ok"}`.
- Exemplos prontos em `src/OlimposHub.Api/OlimposHub.Api.http` (abra no VS e clique em **Enviar solicitação**). OpenAPI em `/openapi/v1.json` (só em Development).
- Os erros sempre vêm como `{ "error": "..." }`:

| Código | Causa comum |
|---|---|
| 401 | `X-Argos-Key` faltando ou errada (a chave completa só aparece uma vez; o banco guarda só o hash) |
| 403 | conexão do Database marcada como só leitura, tentando escrever |
| 404 | execução/tabela/registro não existe **para essa chave** (cada chave só enxerga o próprio projeto) |
| 409 | execução já finalizada, ou tabela do Database cheia |
| 413 | corpo maior que o limite do plano (16 KB) |
| 429 | rate limit (120/min por chave ou por slug do mock) ou cota mensal |

---

## 6. Bancos direto

```powershell
docker exec -it olimpos-mongo mongosh olimposhub                 # Mongo
docker exec -it olimpos-postgres psql -U postgres -d olimposhub  # Postgres
```
| Banco | Coleções/tabelas |
|---|---|
| Mongo | `projects`, `project_api_keys`, `executions`, `usage_monthly`, `db_tables`, `db_rows`, `db_connections`, `mock_servers`, `mock_endpoints`, `schedules`, `worker_heartbeats` |
| Postgres | `user_profiles` (e `__EFMigrationsHistory`) |

Ligar Postgres e Mongo: o `userId` dos documentos é o `id` de `user_profiles`:
```sql
select id, github_username, role from user_profiles;
```

---

## 7. Produção (quando o erro só acontece na VPS)
```bash
ssh root@187.41.119.192
cd /opt/olimposhub
docker compose -f docker-compose.prod.yml ps
docker compose -f docker-compose.prod.yml logs --tail 100 worker
docker compose -f docker-compose.prod.yml logs -f web api worker   # ao vivo (Ctrl+C sai)
```
Mongo de produção: `docker exec -it olimpos-mongo mongosh -u olimpos -p --authenticationDatabase admin olimposhub` (a senha é o `MONGO_PASSWORD` do `.env`). Os mesmos comandos da seção 3.4 valem lá, mas **cuidado**: é o banco real.
Mais em [[Deploy Hostinger KVM 2]] (tabela de problemas comuns).
