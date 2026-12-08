---
tags: [índice]
atualizado: 2026-12-08
---
# 🏛️ OlimposHub: Cofre do Projeto

Ecossistema SaaS para desenvolvedores. Primeiro produto: **Argos** (monitoramento de execuções).
Regras técnicas para o Claude ficam no `CLAUDE.MD`, na raiz do repositório (fora do cofre).

## 📦 Entregas (guias de estudo)
| # | Nota | Resumo |
|---|---|---|
| 1 | [[Entrega 1 - Banco e Backend]] | Postgres, EF Core, DI, migrations, tabela de usuários |
| 2 | [[Entrega 2 - Login e Área Logada]] | GitHub OAuth, landing, sidebar, Tailwind |
| 3 | [[Entrega 3 - Argos v1]] | Projetos, 3 endpoints, MongoDB, gráficos, plano Free, Docker |
| 4 | [[Entrega 4 - Argos Database]] | Mini banco de dados: tabelas, campos tipados, conexões e API de CRUD |

## 🚀 Operação
- [[Deploy Hostinger KVM 2]]: do SSH ao HTTPS, atualização, backup e problemas comuns

## 💡 Ideias e planejamento
- [[Roadmap do Argos]]: o que vem antes do plano Pro (prioridades)
- [[Jornadas com Playwright]]: ideia de produto lucrativo (meta R$ 1.000/mês)
- [[Ideias e Decisões]]: backlog geral e decisões já tomadas

## 🗺️ Mapa rápido do código
| Projeto | Papel |
|---|---|
| `OlimposHub.Domain` | entidades e limites de plano |
| `OlimposHub.Application` | interfaces e DTOs |
| `OlimposHub.Infrastructure` | Postgres, Mongo, serviços, e-mail |
| `OlimposHub.Api` | ingestão `/api/v1/argos/...` |
| `OlimposHub.Web` | telas Blazor + login |

> Nova entrega? Use o modelo `Templates/Entrega` (comando **Templates: Inserir modelo**).
