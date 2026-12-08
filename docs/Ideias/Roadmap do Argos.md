---
tags: [ideias, argos, roadmap, plano-pro]
atualizado: 2026-12-08
status: planejado
---
# Roadmap do Argos (antes de partir para o próximo módulo)

Base atual: [[Entrega 3 - Argos v1]]. Backlog completo em [[Ideias e Decisões]].

## ⚠️ Junto com o e-mail de falha
- [ ] **E-mail do GitHub pode vir vazio** (e-mail privado). Buscar o primário verificado em `GET /user/emails`
  (o escopo `user:email` já permite). Sem isso, parte dos usuários nunca recebe alerta.

## Prioridades
1. [ ] **Execução travada (timeout):** "tempo máximo" por projeto; um `BackgroundService` marca as vencidas como
   `TimedOut` (conta como falha e dispara alerta). Barato e funciona no Free.
2. [ ] **Heartbeat / dead man's switch:** "este job deve rodar a cada 1h / às 3h". Se nada chegar, alerta.
   Pega o job que **nem começou**. ⭐ O recurso que mais vende.
3. [ ] **Mais canais de alerta:** webhook genérico, Discord, Slack, Telegram, com agrupamento de falhas repetidas
   e aviso de "voltou a funcionar".
4. [ ] **Idempotência:** header `Idempotency-Key` para retentativas não duplicarem execuções.
5. [ ] **Página de status pública:** `/status/meu-projeto` com uptime, para mostrar a clientes.
6. [ ] **Mais snippets:** Python, Node e step de GitHub Actions (em `EndpointSnippets.cs`).

## Free x Pro (proposta)
| Recurso | Free | Pro |
|---|---|---|
| Projetos | 3 | 20+ |
| Execuções/mês | 5.000 | 100.000+ |
| Histórico | 7 dias | 90 dias |
| Corpo por chamada | 16 KB | 256 KB |
| Alertas | e-mail | e-mail + webhook/Discord/Slack/Telegram |
| Heartbeat | mínimo 1h | minutos + cron |
| Página de status | — | ✅ |

> Implementação: novos campos em `PlanLimits` + `PlanLimits.Pro`; tudo já passa por `IPlanService.GetLimitsAsync`.

**Recomendação:** fazer 1 e 2 antes do Stripe; o primeiro benefício pago é o item 3.
