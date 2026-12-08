---
tags: [ideias, produto, playwright, negócio]
atualizado: 2026-12-08
status: ideia
meta: R$ 1.000/mês em 6 meses
---
# Jornadas com Playwright (monitoramento sintético)

> Automação com Playwright que **não é teste**: um robô repete o caminho do cliente no site dele
> (home → login → carrinho → checkout) a cada X minutos e avisa quando quebra.
> Cada rodada vira uma execução do Argos ([[Entrega 3 - Argos v1]]).

## Por que esta ideia
- **Reaproveita o Argos inteiro:** gráficos, histórico, alertas e limites já existem.
- **Dor real:** "o site está no ar, mas o checkout quebrou e ninguém viu por 2 dias". Ping de uptime não pega isso.
- **Concorrência cara e em dólar** (Checkly, Datadog Synthetics): espaço para versão em português, em reais e com Pix.
- **Cliente ideal: agências** e freelancers que mantêm vários sites e compram em lote.

## Meta em números
| Preço/mês | Clientes para R$ 1.000 |
|---|---|
| R$ 29 | ~35 |
| R$ 49 | ~21 |
| R$ 99 | ~10 ← mais fácil |

## Diferenciais
- Gravar a jornada sem código (`codegen` do Playwright)
- Print e vídeo do momento da falha no alerta
- Relatório mensal em PDF para a agência repassar ao cliente dela ("99,8% do mês funcionando")
- Alerta no WhatsApp/Telegram (Pro)

## Outras ideias avaliadas
| Ideia | Veredito |
|---|---|
| Mudança em páginas (licitações, editais, diários oficiais) | nicho bom, muita manutenção por portal |
| Preço de concorrentes (Mercado Livre etc.) | ❌ evitar: anti-bot e termos de uso |
| API de print/PDF | commodity, barato demais |
| Prova de publicação (print datado) | nicho pouco atendido, venda difícil |

## Cuidados
- **Memória:** cada Chromium consome de 150 a 300 MB; na KVM 2 cabem 2 a 3 jornadas simultâneas, com fila. Fazer a conta antes de vender.
- **Arquitetura:** pede o projeto **Worker** (hoje adiado no `CLAUDE.MD`), processo separado que consome a fila.
- **Ética/jurídico:** só sites do próprio cliente ou com autorização; nunca burlar captcha; deixar isso claro nos termos.
- **Credenciais:** jornadas com login guardam senhas, então é preciso criptografia e recomendar **contas de teste**.

## Plano de 6 meses
| Mês | Foco |
|---|---|
| 1 | Argos no ar + timeout + heartbeat ([[Roadmap do Argos]]) |
| 2 | Plano Pro com pagamento (Stripe ou Asaas/Mercado Pago, que têm Pix) |
| 3 | Jornadas simples: URL + passos gravados + print na falha |
| 4 | Venda ativa: 20 a 30 agências, 1 mês grátis em troca de feedback |
| 5 | Relatório mensal em PDF + alerta WhatsApp/Telegram |
| 6 | Ajustar o preço; meta de 10 a 15 clientes pagantes |

**Onde achar clientes:** grupos de agências e devs WordPress, LinkedIn, comunidades Nuvemshop e WooCommerce.
