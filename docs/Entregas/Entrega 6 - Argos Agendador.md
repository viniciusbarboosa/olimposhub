---
tags: [entrega, argos, agendador, worker, mongo, seguranca]
entrega: 6
data: 2026-12-13
status: concluída
---
# Entrega 6: Argos Agendador (chamar uma URL de tempos em tempos)

> Continuação da [[Entrega 5 - Argos Mocks]].
> Leia com o código aberto ao lado: cada seção aponta o arquivo real.
> Problema no Worker? O passo a passo de debug está em [[Como debugar]] (seção 3).

## 0. Resumo em uma frase
O usuário cadastra uma URL (método, cabeçalhos e corpo) e de quanto em quanto tempo chamá-la (a cada 1 a 24 horas, com horário de início e fim opcional). Um processo novo, o **OlimposHub.Worker**, faz as chamadas, e cada uma vira uma execução de um projeto no **Monitoramento**. No Free: 1 agendamento.

## 1. O que foi feito (checklist)
| Área | O que | Onde |
|---|---|---|
| Projeto novo | `OlimposHub.Worker` (modelo *Worker Service*), referencia Application + Infrastructure | `src/OlimposHub.Worker/` |
| Domínio | Agendamento, cabeçalho (valor criptografado), resumo da última execução | `Domain/Argos/Scheduler/Schedule.cs` |
| Horários | Cálculo puro da próxima execução, prévia e texto ("A cada 2 horas, das 08:00 às 18:00") | `Domain/Argos/Scheduler/ScheduleTiming.cs` |
| Segurança | Regras de URL/cabeçalho e lista de IPs proibidos (SSRF) | `Domain/Argos/Scheduler/ScheduleRequestRules.cs` |
| Plano | `MaxSchedules` 1, intervalo 1–24 h, 10 cabeçalhos, tempo limite 30 s | `Domain/Plans/PlanLimits.cs` |
| Contratos | DTOs + `IArgosSchedulerService` (tela) + `ISecretProtector` | `Application/Argos/Scheduler/*`, `Application/Security/ISecretProtector.cs` |
| Serviço da tela | Criar, editar, ativar/desativar, executar agora, apagar | `Infrastructure/Argos/Scheduler/ArgosSchedulerService.cs` |
| Motor | Reserva atômica, chamada, registro no Monitoramento | `Infrastructure/Argos/Scheduler/ScheduleRunner.cs` |
| HTTP seguro | Cliente que confere o IP na hora de conectar | `Infrastructure/Argos/Scheduler/SafeSchedulerHttp.cs` |
| Criptografia | DataProtection movido para o `AddInfrastructure` (Web e Worker iguais) | `Infrastructure/DependencyInjection.cs`, `Infrastructure/Security/DataProtectionSecretProtector.cs` |
| Mongo | Coleções `schedules` e `worker_heartbeats` + índices | `Infrastructure/Mongo/ArgosMongoContext.cs` |
| Worker | Laço a cada 20 s, até 10 chamadas em paralelo | `Worker/Scheduler/SchedulerWorker.cs`, `Worker/Program.cs` |
| Telas | `/agendador` (lista) e `/agendador/novo` / `/agendador/{id}` (editor) | `Pages/App/Scheduler/*`, `Components/Argos/Scheduler/*` |
| Deploy | Serviço `worker` no compose (sem porta, mesmo volume de chaves da Web) | `docker-compose.prod.yml`, `src/OlimposHub.Worker/Dockerfile` |

## 2. Como funciona

### 2.1 Por que um Worker separado
Chamar URLs de terceiros pode demorar ou travar. Rodando num processo próprio:
- não disputa memória/conexões com a Api de ingestão nem com a Web;
- um deploy da Api não para o agendador;
- é onde as próximas tarefas em segundo plano vão morar (ex.: envio de e-mails).

### 2.2 Quando roda (`ScheduleTiming`)
Horários no fuso do Argos (`America/Sao_Paulo`).
- **Sem horário de fim**: a cada N horas sem parar, contando a partir do início. Ex.: início 08:00 a cada 5 h → 08, 13, 18, 23, 04, 09…
  A contagem parte de uma **âncora** (hoje no horário de início, salva no banco). Ela só muda se o horário mudar, senão editar o nome mudaria a agenda.
- **Com horário de fim**: janela diária. Todo dia começa no início e roda a cada N horas até o fim. Ex.: 08:00–18:00 a cada 4 h → 08, 12, 16; no dia seguinte 08 de novo.
  Fim antes do início = janela que passa da meia-noite (22:00–02:00). Fim igual ao início = uma vez por dia.
- A tela mostra as **próximas 5 execuções** usando o mesmo código do Worker.

### 2.3 O Worker (reserva atômica)
A cada 20 s (`SchedulerWorker`):
1. Grava o **sinal de vida** (`worker_heartbeats`). Sem sinal há 2 min, a tela avisa que o agendador está parado.
2. Busca os vencidos (`enabled = true` e `nextRunAt <= agora`) e os pedidos de **Executar agora** (`runRequestedAt` existe).
3. Para cada um, faz um update com filtro no `nextRunAt` antigo, já gravando o próximo. **Só quem conseguir trocar fica com a execução**: nada roda duas vezes, mesmo com dois Workers.
4. Só reserva o que consegue rodar na hora (até 10 em paralelo); o resto fica para a próxima volta.
- Worker parado? Ao voltar roda **uma vez** e segue a agenda (não tenta repor o que perdeu).
- Desligando (deploy), espera as chamadas em andamento (`ShutdownTimeout` 40 s, `stop_grace_period` 45 s).

### 2.4 Integração com o Monitoramento
Cada chamada usa o mesmo serviço da Api de ingestão (`IExecutionIngestionService`):
- `StartAsync` abre a execução **em andamento** no projeto escolhido. **Conta no limite mensal** (5.000 no Free); se acabou, a URL **não** é chamada e aparece "Não executou".
- Depois da chamada, `FinishAsync` fecha como concluída (2xx) ou falha (resto). A duração aparece nos gráficos.
- Corpo do started: origem, nome, método e URL **sem a query** (pode ter token). Corpo do resultado: status, duração e os primeiros 2 KB da resposta (JSON quando der). **Cabeçalhos nunca aparecem.**
- Apagou o projeto? Os agendamentos dele são **desativados** (não apagados); o usuário escolhe outro projeto e reativa.

### 2.5 Cabeçalhos seguros
- O valor é criptografado com **ASP.NET DataProtection** (AES-256 + HMAC, chaves com rotação) antes de ir para o Mongo.
- **Nunca volta para a tela**, nem para o dono: o campo mostra "•••••••• salvo (digite para trocar)". Deixar vazio = manter o valor salvo (pelo Id fixo `h_xxxxxxxx`, então renomear o cabeçalho não perde o valor).
- Só o Worker abre, na hora da chamada, e só em memória (nada em log).
- **Web e Worker precisam das mesmas chaves**: mesmo `SetApplicationName("OlimposHub")` e mesma pasta. Local: perfil do Windows (igual para os dois). Docker: volume `dataprotection_keys` em `/app/keys` nos dois containers.
- Se as chaves forem perdidas, a execução falha com a mensagem "edite o agendamento e informe o valor de novo".
- Cabeçalhos proibidos (`Host`, `Content-Length`, `Connection`…) e valores com quebra de linha são recusados.

### 2.6 Proteção contra SSRF (rede interna)
O usuário escolhe a URL, então o servidor **não pode** ser usado para chegar no Mongo, no Postgres, no Traefik ou nos metadados da nuvem.
- **Ao salvar**: só `https://`, sem usuário/senha na URL, sem `localhost`/`.local`/`.internal`, sem nome sem ponto (`mongo`, `postgres`), sem IP privado.
- **Ao conectar** (`SafeSchedulerHttp.ConnectSafelyAsync`): resolve o DNS e recusa se **qualquer** IP for interno (loopback, 10/8, 172.16/12, 192.168/16, 169.254/16, 100.64/10, IPv6 privado, IPv4 escondido em IPv6…). Isso pega domínio que aponta para `127.0.0.1` (testado com `localtest.me`).
- **Não segue redirecionamentos** (um 302 para `http://localhost` passaria por fora). A falha explica: "use a URL final".
- Sem proxy, sem cookies, tempo limite de 30 s, lê no máximo 2 KB da resposta.

### 2.7 Desempenho (regra de dados do projeto)
- Índices: `userId + createdAt` (tela), `enabled + nextRunAt` (Worker), `runRequestedAt` **esparso** (o campo só existe enquanto há pedido; `SetIgnoreIfNull` no mapeamento) e `projectId`.
- Listagem com teto (`Limit 100`), nomes de projeto por projeção numa consulta só.
- Editar grava só a configuração (`$set` campo a campo), sem sobrescrever o resumo da última execução que o Worker escreve.

### 2.8 Tela
- **Lista**: frequência, projeto, próxima execução ("hoje 14:00 · em 25 min"), última execução com status HTTP e duração, botão **Executar agora** (fila; 1 por minuto) e chave **Ativo/Inativo**. Depois de "Executar agora", a tela se atualiza sozinha até o resultado chegar.
- **Editor**: método, URL (validada enquanto digita), cabeçalhos com atalhos (`Authorization`, `X-Api-Key`…), corpo JSON, frequência + "Começa às" + "Para às" com prévia, projeto, Ativo e **Avisar por e-mail quando falhar** com o selo "Disponível em breve" (a preferência já fica salva; o envio liga junto com os e-mails do projeto).

## 3. Como foi testado
- **Programa de teste** (fora do repo) com 60 verificações contra o Mongo local: horários (contínuo, janela, meia-noite, 24 h, fim = início), 20 IPs bloqueados/liberados, 10 URLs recusadas, limite do plano, criptografia no banco, editar mantendo o valor salvo, DTO sem segredo, fila do "Executar agora", reserva que não duplica, chamada real a `https://example.com` registrada no Monitoramento, `localtest.me` (DNS → 127.0.0.1) bloqueado na conexão.
- **Worker de verdade** (outro processo): abriu o cabeçalho que o programa de teste criptografou (prova que as chaves são compartilhadas), chamou a URL e gravou o resultado e o sinal de vida.
- **Tela no Chrome headless**: apagar, criar com cabeçalho/corpo/janela, prévia "A cada 3 horas, das 07:30 às 22:00", Executar agora → resultado na tela (405 real do example.com para POST), bloqueio de repetição, desativar, celular.
- **Docker**: imagem do Worker construída e rodada contra o Mongo local; `docker compose config` válido.

## 4. Pendências e próximos passos
- [ ] Rodar o Worker localmente junto com a Web: `dotnet run --project src/OlimposHub.Worker` (ou várias inicializações no Visual Studio).
- [ ] E-mail de falha: ligar junto com o `FailureNotificationService` (a flag `NotifyOnFailure` do agendamento já é usada).
- [ ] Ideia: desativar sozinho depois de X falhas seguidas (o contador `ConsecutiveFailures` já existe).
- [ ] Plano Pro: mais agendamentos, intervalos em minutos (o cálculo já aceita, é só o limite).
