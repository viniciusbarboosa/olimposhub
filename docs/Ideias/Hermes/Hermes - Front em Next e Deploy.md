---
tags: [ideias, hermes, nextjs, deploy]
data: 2026-12-13
status: ideia
---
# Hermes: front em Next.js + shadcn e como subir na VPS

Ideia para o **próximo módulo (Hermes)**. Nada foi implementado ainda; o Argos **continua em Blazor** (decisão registrada no `CLAUDE.MD`).
Veja também: [[Ideias e Decisões]], [[Deploy Hostinger KVM 2]].

## Por que não migrar o Argos para Next agora

- As telas Blazor chamam os serviços C# **direto, no mesmo processo** (sem API HTTP para a tela).
- Migrar exigiria criar ~40 endpoints REST para as telas, mover login/migrations/DataProtection/exportação para a Api e reescrever 13 páginas + ~50 componentes (**2 a 4 semanas**).
- Alternativa barata, se o incômodo for só visual: trazer o **tema do shadcn** (variáveis `--background`, `--card`, `--border`, `--radius`… e o estilo de botão/card/input/tabela/dialog) para os componentes Razor. ~80% do visual em poucos dias.

## Como o Hermes encaixaria

| Peça | Onde fica |
|---|---|
| Back-end | Na própria `OlimposHub.Api`, em `/api/v1/hermes/...` (serviços em `Application/Hermes` e `Infrastructure/Hermes`); sem projeto novo |
| Front | Pasta própria no repo (ex.: `frontends/hermes`) com Next.js + shadcn/ui |
| Endereço | **`hermes.olimposhub.tech`** (decisão do dono, dez/2026). O login compartilhado entre subdomínios já existe desde a [[Entrega 7 - Landings, Tema e Endereços]] |
| Login | Central em `olimposhub.tech`: sem sessão, o Hermes manda para `https://olimposhub.tech/entrar?ReturnUrl=https://hermes.olimposhub.tech/...` |

### O ponto de atenção: login compartilhado
Já pronto do lado da Web: o cookie `olimpos.session` vale em `.olimposhub.tech`. Falta, quando o Hermes começar:
- a Api (que serve o back-end do Hermes) **ler esse cookie**: `AddCookie` com o mesmo nome e o volume `dataprotection_keys` montado (o `SetApplicationName("OlimposHub")` já vem do `AddInfrastructure`);
- `Sites:HermesHost` no `SiteHosts`, para os links e o retorno do login aceitarem o novo endereço;
- registro `A` de `hermes` no DNS e a regra no Traefik.

### Outros cuidados
- **Visual misturado:** Argos com cara de TailAdmin, Hermes com cara de shadcn. Dá para aproximar trazendo as cores/raios do shadcn para o Blazor.
- **Navegação entre produtos:** sidebar do Blazor e do Next são separadas; o link "ir para o Hermes / voltar ao Argos" fica duplicado nos dois.
- Quando começar: atualizar o `CLAUDE.MD` (hoje proíbe telas do Hermes até o módulo ser iniciado).

## Deploy na VPS (é simples)

**Opção recomendada: Next estático (`output: 'export'`) servido pela Api.**
- `next.config`: `output: 'export'` (sem `basePath`: o Hermes tem subdomínio próprio).
- O `npm run build` gera HTML/JS/CSS em `out/`; a Api serve esses arquivos em `wwwroot/hermes`.
- **Nenhum container novo, nenhum Node rodando em produção.**
- Perde SSR/Server Components; para painel atrás de login não faz falta.

### O que muda (uma vez só)
1. **Dockerfile da Api** ganha um estágio Node (igual a Web já faz com o Tailwind):
   ```dockerfile
   FROM node:22-alpine AS hermes-ui
   WORKDIR /ui
   COPY frontends/hermes/package*.json ./
   RUN npm ci
   COPY frontends/hermes/ ./
   RUN npm run build          # gera a pasta out/
   ```
   E o estágio final copia `out/` para `wwwroot/hermes`.
2. **`enviar.ps1`**: incluir `.next` e `out` na lista de exclusões (ele já exclui `node_modules`).
3. **Traefik, compose e `.env`**: nova regra ``Host(`hermes.${DOMAIN}`)`` apontando para a Api e o registro `A` de `hermes` no DNS. Com subdomínio próprio, o `basePath` do Next não é necessário.

### Na prática
- A VPS **não precisa de Node instalado**: o build roda dentro do Docker (`docker compose up -d --build`, que o `enviar.ps1` já executa).
- `next build` usa ~1 GB de RAM durante o build: tranquilo nos 8 GB da KVM 2.
- Deploy fica ~1–2 min mais lento (o cache do Docker ajuda quando o `package.json` não muda).

**Alternativa (se um dia quiser SSR):** `output: 'standalone'` como container próprio no compose, com regra no Traefik. Continua simples, mas soma ~100–200 MB de RAM.
