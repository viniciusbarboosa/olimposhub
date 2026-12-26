---
tags: [índice]
atualizado: 2026-12-13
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
| 5 | [[Entrega 5 - Argos Mocks]] | Endpoints falsos: método, status, JSON, atraso e cenários de erro |
| 6 | [[Entrega 6 - Argos Agendador]] | Worker que chama URLs a cada N horas, cabeçalhos criptografados, integrado ao Monitoramento |
| 7 | [[Entrega 7 - Landings, Tema e Endereços]] | Landings do hub e do Argos, tela de login, tema salvo em cookie, `olimposhub.tech` + `argos.olimposhub.tech` com um login só |
| 8 | [[Entrega 8 - Admin e Sugestões]] | Área `/admin` (usuários, promover/rebaixar) e caixa "Sugestões e bugs" com 1 envio por dia e resposta do admin |

## 🛠️ Para devs
- [[Como debugar]]: subir tudo no PC, logs, Mongo/Postgres, e o guia completo do **Worker** (Agendador)

## 🚀 Operação
- [[Deploy Hostinger KVM 2]]: guia genérico, do SSH ao HTTPS, atualização, backup e problemas comuns
- [[Deploy Hontinger atual]]: registro do servidor real (`olimposhub.tech`), `.env`, comandos do dia a dia e a troca de endereços

## 💡 Ideias e planejamento
- [[Roadmap do Argos]]: o que vem antes do plano Pro (prioridades)
- [[Jornadas com Playwright]]: ideia de produto lucrativo (meta R$ 1.000/mês)
- [[Ideias e Decisões]]: backlog geral e decisões já tomadas
- **Hermes** (`Ideias/Hermes/`)
  - [[Hermes - Front em Next e Deploy]]: front em Next.js + shadcn, login compartilhado e como subir na VPS

## 🗺️ Mapa rápido do código
| Projeto | Papel |
|---|---|
| `OlimposHub.Domain` | entidades e limites de plano |
| `OlimposHub.Application` | interfaces e DTOs |
| `OlimposHub.Infrastructure` | Postgres, Mongo, serviços, e-mail |
| `OlimposHub.Api` | ingestão `/api/v1/argos/...` |
| `OlimposHub.Web` | telas Blazor + login (landing do hub em `olimposhub.tech`, Argos em `argos.olimposhub.tech`) |
| `OlimposHub.Worker` | segundo plano: Agendador (sem porta) |

> Nova entrega? Use o modelo `Templates/Entrega` (comando **Templates: Inserir modelo**).
