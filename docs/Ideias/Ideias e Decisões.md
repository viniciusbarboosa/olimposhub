---
tags: [ideias, backlog]
atualizado: 2026-12-08
---
# OlimposHub — Ideias e decisões em aberto

Backlog de ideias para analisar depois. Nada aqui está decidido até sair desta lista.
Veja também: [[Roadmap do Argos]] (prioridades) e [[Jornadas com Playwright]] (novo produto).

## Decididas

- [x] **`projects` e `project_api_keys` ficam no Mongo**, com `UserId` (Guid do Postgres) em cada documento. SQL fica com usuários, logins, planos e assinaturas.
  Consequência: sem FK entre bancos, então exclusão de conta precisa apagar os documentos do Mongo pelo `UserId`.
- [x] **Tabela `user_logins`** (`UserId`, `Provider`, `ProviderKey`, único em `Provider + ProviderKey`) para suportar outros provedores depois.
  Vincular logins ao mesmo usuário por e-mail verificado só com cuidado (risco de tomada de conta).
- [x] **Correlação de execução:** `started` devolve `executionId`; `succeeded`/`failed` referenciam esse id.

## Decisões em aberto

- [ ] **E-mail do GitHub pode vir vazio** (e-mail privado). Com o escopo `user:email` dá para buscar o e-mail primário verificado em `GET /user/emails`.

## Argos (monitoramento)

### Endpoints de ingestão
- Os 3 endpoints por projeto: `started` (em progresso), `succeeded` (concluído), `failed` (falha), todos com corpo opcional.
- **Correlação de execução:** `started` devolve um `executionId` (ou o cliente envia o próprio `runId`); `succeeded`/`failed` referenciam esse id.
  Isso permite calcular a duração e detectar execuções que nunca terminaram.
- Também permitir `succeeded`/`failed` sem um `started` antes (jobs simples que só avisam o resultado).
- Autenticação por header `X-Argos-Key` (key armazenada só como hash SHA-256 + prefixo visível, ex.: `argos_live_ab12…`).
- Rota sugerida: `POST /api/v1/argos/executions/{started|succeeded|failed}`; o projeto é identificado pela key, não pela URL.
- Header `Idempotency-Key` opcional para retries do cliente não duplicarem eventos.
- Limite de tamanho do corpo por plano (ex.: 16 KB free / 256 KB pago) e rate limiting por key (`Microsoft.AspNetCore.RateLimiting`, nativo).

### Funcionalidades
- **Timeout / execução travada:** se uma execução `started` não terminar em X minutos (configurável por projeto), marcar como `timed_out`.
- **Dead man's switch / cron esperado:** "este job deve rodar a cada 1h"; se não chegar nada, alertar.
- **Alertas de falha:** e-mail, webhook Discord/Slack, Telegram. Agrupar falhas repetidas para não gerar spam.
- **Dashboard:** taxa de sucesso, duração média/p95, últimas falhas, linha do tempo por projeto.
- **Retenção por plano** usando índice TTL no Mongo (ex.: 7 dias free, 90 dias pago); custo zero de job de limpeza.
- **Snippets prontos** ao criar projeto: curl, C#, Python, Node, PowerShell, GitHub Actions step.
- Futuro: SDK .NET mínimo e uma GitHub Action oficial.

## Planos e pagamentos (Stripe)

- Stripe Checkout para assinar e **Stripe Customer Portal** para trocar plano, cancelar e atualizar cartão (evita construir telas de cobrança).
- Guardar `stripe_customer_id` no usuário (ou na `subscriptions`).
- Tabela `plans` com os **limites** além do preço: máx. projetos, execuções/mês, dias de retenção, tamanho do payload, canais de alerta.
- Tabela `subscriptions` espelha o estado do Stripe; a fonte da verdade chega por **webhooks**:
  `checkout.session.completed`, `customer.subscription.created/updated/deleted`, `invoice.payment_failed`.
- Tabela `stripe_events` (id do evento) para processar cada webhook uma única vez.
- Plano Free sem Stripe (o usuário sem assinatura é Free); o Stripe só entra no upgrade.
- Contador de uso mensal (execuções) para aplicar limite na ingestão; avisar perto do limite.

## Plataforma / admin

- Painel Admin: usuários, planos, métricas globais (execuções/dia, usuários ativos, MRR vindo do Stripe).
- Exclusão de conta e exportação de dados (LGPD): apagar usuário, projetos e documentos no Mongo.
- Aviso na criação de projeto: não enviar segredos/dados pessoais nos payloads.

## Infra (VPS KVM 2)

- Limitar memória do Mongo (`--wiredTigerCacheSizeGB 0.5`) e do Postgres no Compose para caber nos 8 GB.
- Backups diários: `pg_dump` + `mongodump` enviados para fora da VPS.
- Health checks (`/health`) para o proxy reverso e para monitorar o próprio OlimposHub (dogfooding com o Argos).
