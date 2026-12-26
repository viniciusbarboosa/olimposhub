---
tags: [entrega, admin, feedback, paginacao, mongo, postgres]
entrega: 8
data: 2026-12-25
status: concluída
---
# Entrega 8: Área admin e caixa de Sugestões e bugs

> Continuação da [[Entrega 7 - Landings, Tema e Endereços]]. Para depurar: [[Como debugar]].

## 0. Resumo em uma frase
Admins abrem `/admin` (digitando o endereço; não há link no menu) para ver os usuários, promover ou rebaixar, e responder o que os usuários mandam pelo botão **Sugestões e bugs** do canto da tela (1 envio por dia).

## 1. Como virar o primeiro admin
Só pelo banco (depois, um admin promove outro pela tela):
```sql
-- VPS: docker exec -it olimpos-postgres psql -U olimpos -d olimposhub
-- Local: docker exec -it olimpos-postgres psql -U postgres -d olimposhub
update user_profiles set role = 'Admin', updated_at = now() where github_username = 'SEU_USUARIO';
```
Vale **na hora**, sem sair e entrar: as telas do `/admin` leem o papel do **banco**, não do cookie.

## 2. O que tem
| Tela | Endereço | O quê |
|---|---|---|
| Usuários | `/admin` | Total, admins, novos em 7 dias; tabela paginada (20 por página); "Tornar admin" / "Tornar usuário" com confirmação |
| Sugestões e bugs | `/admin/sugestoes` | Filtro Aguardando / Respondidos / Todos; responder ou editar a resposta (10 por página) |
| Caixa do usuário | botão no canto inferior direito de toda a área logada | Escolhe Sugestão ou Bug, escreve (10 a 2.000 caracteres), envia; vê **só os próprios** envios e as respostas (5 por página) |

Regras:
- Quem não é admin vê "Página não encontrada" no `/admin`.
- Ninguém tira o próprio acesso de admin (evita ficar sem nenhum admin).
- A página em que o usuário estava vai junto no envio (só o caminho, sem a query).

## 3. Onde está no código
- **Usuários (Postgres):** `Application/Admin/IAdminUserService.cs` → `Infrastructure/Admin/AdminUserService.cs`. Índice novo `ix_user_profiles_created_at_id` (migration `UserProfilesCreatedAtIndex`).
- **Sugestões (Mongo `feedback_posts`):** `Domain/Feedback/FeedbackPost.cs` (entidade + `FeedbackRules`), `Application/Feedback/*`, `Infrastructure/Feedback/FeedbackService.cs` (uma classe atende usuário e admin).
- **Telas:** `Web/Components/Pages/App/Admin/` (`AdminUsuarios`, `AdminSugestoes`), base `Components/Admin/AdminPageBase.cs` + moldura `AdminShell.razor`, caixa `Components/Feedback/FeedbackWidget.razor` (colocada no `MainLayout`).

## 4. Conceitos que valem estudar
### 4.1 Paginação por cursor (keyset) em vez de `Skip`
`Skip(10000)` faz o banco ler e descartar 10 mil linhas. Com cursor, a próxima página começa **direto** do último item visto: "me dê os 20 mais novos que (data, id) do último". Usa o índice e custa o mesmo na página 1 ou na 500.
- Cursor = `ticks_guid` (`Application/Paging/KeysetCursor.cs`).
- Postgres: `EF.Functions.LessThan((CreatedAt, Id), (data, id))` vira `WHERE (created_at, id) < (@data, @id)`.
- Mongo: `createdAt < data OR (createdAt = data AND _id < id)`.
- Na tela, `CursorPager` guarda os cursores das páginas vistas para o "Anterior".

### 4.2 Limite diário garantido pelo banco
Índice **único** `(userId, day)` em `feedback_posts`, com `day` = data no fuso do Argos (`"2026-12-25"`). Dois cliques ao mesmo tempo: o segundo dá `DuplicateKey` e vira a mensagem "Você já enviou hoje". Não depende de "ler e depois gravar".

### 4.3 Papel lido do banco
O cookie guarda o papel do momento do login. Para o `/admin` isso não basta (rebaixado continuaria entrando), então `AdminPageBase` chama `IsAdminAsync` a cada abertura e toda escrita (`SetRoleAsync`, `ReplyAsync`) confere de novo.

### 4.4 Sem join entre bancos
A lista do admin vem do Mongo; os autores da página são buscados no Postgres numa consulta só (`WHERE id IN (...)`).

## 5. Índices criados
| Banco | Índice | Para |
|---|---|---|
| Postgres | `user_profiles (created_at, id)` | lista do admin e "novos em 7 dias" |
| Mongo | `{userId, day}` único | 1 envio por dia |
| Mongo | `{userId, createdAt -1, _id -1}` | "Seus envios" |
| Mongo | `{status, createdAt -1, _id -1}` | filtros do admin e contagens |
| Mongo | `{createdAt -1, _id -1}` | filtro "Todos" |

## 6. Próximos passos possíveis
- Busca de usuário por nome/login (precisa de índice próprio, ex.: `pg_trgm`).
- Avisar o usuário quando chegar resposta (bolinha no botão).
- Métricas do admin (execuções por dia, projetos por usuário) com agregação no Mongo.
