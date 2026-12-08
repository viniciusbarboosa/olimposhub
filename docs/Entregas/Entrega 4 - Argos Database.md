---
tags: [entrega, argos, database, mongo, api]
entrega: 4
data: 2026-12-08
status: concluída
---
# Entrega 4: Argos Database (mini banco de dados com API de CRUD)

> Continuação da [[Entrega 3 - Argos v1]].
> Leia com o código aberto ao lado: cada seção aponta o arquivo real.

## 0. Resumo em uma frase
O usuário cria até 3 tabelas na tela (campos de texto, número, sim/não, data e e-mail), edita os dados como numa planilha e usa tudo pelo seu código com uma **conexão** (chave de API) e endpoints REST de CRUD. Os dados ficam no MongoDB.

## 1. O que foi feito (checklist)
| Área | O que | Onde |
|---|---|---|
| Domínio | Tabela, campo, registro, conexão, tipos e validação/conversão de valores | `Domain/Argos/Database/*` |
| Plano | `MaxDbTables` 3, `MaxDbRowsPerTable` 50, `MaxDbColumnsPerTable` 12, `MaxDbConnections` 2 | `Domain/Plans/PlanLimits.cs` |
| Contratos | DTOs + `IArgosDatabaseService` (tela) + `IDatabaseApiService` (API) | `Application/Argos/Database/*` |
| Serviço | Uma classe implementa as duas interfaces | `Infrastructure/Argos/Database/ArgosDatabaseService.cs` |
| Mongo | Coleções `db_tables`, `db_rows`, `db_connections` + índices | `Infrastructure/Mongo/ArgosMongoContext.cs` |
| API | CRUD em `/api/v1/argos/db` com CORS liberado | `Api/Endpoints/ArgosDatabaseEndpoints.cs` |
| Sidebar | "Novo projeto" saiu (fica na tela Projetos); bloco **Argos** com Monitoramento e Database | `Layout/AppSidebar.razor` |
| Identidade | Selo "Você está no Argos" no header + "Argos · …" acima dos títulos | `Argos/ArgosMark.razor`, `AppHeader.razor`, `PageHeader.razor` (`Eyebrow`) |
| Telas | `/database` (tabelas + conexões), `/database/nova`, `/database/{id}` (Dados, Campos, API, Configurações) | `Pages/App/Database/*` |
| Componentes | Ícone do tipo, input por tipo, editor de campos, guia da API, conexões | `Components/Argos/Database/*` |

## 2. Como funciona

### 2.1 Modelo no Mongo
- **`db_tables`**: um documento por tabela, com os **campos embutidos** (`columns: [{ _id: "c_1a2b3c4d", name, type, required }]`) e o contador `rowCount`.
- **`db_rows`**: um documento por registro. Os valores ficam em `values` **pelo Id do campo**, não pelo nome:
  ```json
  { "tableId": "...", "userId": "...", "values": { "c_1a2b3c4d": "Ana", "c_9f8e7d6c": 30 } }
  ```
  Assim, **renomear um campo não mexe em nenhum registro**: só muda o `name` dentro da tabela.
- **`db_connections`**: chave `argosdb_...`, guardada só como SHA-256 + prefixo (igual às chaves do monitoramento).

### 2.2 Limite de 50 registros sem "corrida"
Inserir faz primeiro um `UpdateOne` na tabela com filtro `rowCount < limite` e `$inc: 1`. Se nada foi alterado, a tabela está cheia (409). Duas requisições ao mesmo tempo nunca passam de 50. Apagar faz `$inc: -1`.

### 2.3 Tipos e conversão
`DbValues` converte o que vem da tela (texto) ou da API (JSON) para o valor guardado:

| Tipo | Guardado como | Aceita |
|---|---|---|
| Texto | string (até 2000) | qualquer texto |
| Número | double | `10`, `1.5`, `1,5` |
| Sim/Não | bool | `true/false`, `sim/não`, `1/0` |
| Data | data UTC à meia-noite | `2026-01-15`, `15/01/2026` |
| E-mail | string minúscula | e-mail válido |

Ao **mudar o tipo de um campo**, os valores existentes são convertidos. O que não converter fica vazio e a tela avisa quantos foram.

### 2.4 Endpoints de CRUD
Header `X-Argos-Key: argosdb_...` em todas. Corpo em JSON com os **nomes** dos campos.

| Método | Rota | Faz |
|---|---|---|
| GET | `/api/v1/argos/db/tables` | lista tabelas e campos |
| GET | `/tables/{tabela}/rows?limit=50&offset=0` | lista registros (`total`, `rows`) |
| GET | `/tables/{tabela}/rows/{id}` | um registro |
| POST | `/tables/{tabela}/rows` | cria (201) |
| PATCH/PUT | `/tables/{tabela}/rows/{id}` | altera só os campos enviados (`null` limpa) |
| DELETE | `/tables/{tabela}/rows/{id}` | apaga (204) |

Erros sempre `{ "error": "..." }`: 400 (valor inválido, campo inexistente, obrigatório), 401 (chave), 403 (conexão só leitura tentando escrever), 404, 409 (tabela cheia), 413 (corpo grande), 429 (120 req/min por chave).

**Conexão só leitura**: pode ficar no JavaScript de um site público. A de **leitura e escrita** deve ficar no servidor, porque quem a vê pode apagar os dados. Por isso o CORS é `AllowAnyOrigin`.

## 3. Como foi testado
- **API (curl)**: sem chave 401; inserir com todos os tipos; inserir inválido (número errado, e-mail errado, campo inexistente, obrigatório faltando → uma mensagem com tudo); PATCH com `null`; PUT; GET; só leitura POST 403 / GET 200; tabela inexistente 404; JSON ruim 400; preflight CORS 204; preencher até 50 → 51º dá 409; paginação; DELETE 204 e de novo 404; `rowCount` igual à contagem real de documentos.
- **Tela (Chrome headless)**: criar tabela pelo modelo "tarefas", inserir registro com cada tipo de input, erro de obrigatório aparecendo na linha, mudar campo Número → Texto (o valor 2 virou "2"), aba API, criar conexão só leitura e usar a chave nova direto na API (GET 200, POST 403), layout mobile.
- Dados de teste apagados do Mongo no final.

## 4. Bugs encontrados no caminho
- **Seed com `id` em vez de `_id`** nos campos: o Mongo guardou tudo em `values.""`. O erro "update path 'values.' contains an empty field name" denunciou. O código estava certo; o seed do teste estava errado.
- **429 no meio do teste**: o script fez mais de 120 requisições em um minuto. O rate limit funcionou como esperado.
- **`@page.Total` no Razor**: um campo chamado `page` faz o Razor achar que é a diretiva `@page`. Renomeado para `rowsPage`.
- **`RenderFragment` estático com `@onclick`** não compila (precisa de `this`). Tirado o `static`.
- **Docker Desktop fechado**: a Api travava 30 s em "selecting a server". Sempre rode `docker compose up -d` antes.

## 5. Exportar e dados de teste (adicionado depois)

### Exportar
Botão **Exportar** na tabela e **Exportar tudo** em `/database`. É um link normal para `GET /database/exportar?formato=...&tabela=...` (endpoint da Web, usa o cookie do login, não a chave da API): `Web/Endpoints/DatabaseExportEndpoints.cs`. O arquivo é montado em `Application/Argos/Database/DbExporter.cs`.

| Formato | Gera | Tipos |
|---|---|---|
| PostgreSQL | `CREATE TABLE` + `INSERT` | UUID, TEXT, NUMERIC, BOOLEAN, DATE, VARCHAR(254), TIMESTAMPTZ |
| MySQL / MariaDB | idem (escapa `\`) | CHAR(36), TEXT, DOUBLE, BOOLEAN, DATE, DATETIME(3) |
| SQL Server | idem (`N'...'`, `[nome]`) | UNIQUEIDENTIFIER, NVARCHAR, FLOAT, BIT, DATE, DATETIME2(3) |
| SQLite | idem | TEXT, REAL, INTEGER (0/1) |
| JSON | estrutura + registros (mesmo formato da API) | — |
| MongoDB | script `mongosh`: `createCollection` com `$jsonSchema` + `insertMany` | UUID, ISODate |

Tudo dentro de uma transação; campos obrigatórios viram `NOT NULL` / `required`.

### Dados de teste
Botão **Gerar dados de teste** na aba Dados (`Components/Argos/Database/DbFakeDataPanel.razor`). O gerador (`Application/Argos/Database/DbFakeData.cs`) escolhe o valor pelo **tipo e nome** do campo: `nome` → pessoa, `email` → e-mail, `telefone` → (11) 9xxxx-xxxx, `cpf` → CPF válido, `preco` → R$ 5–500, `idade` → 18–80, `prazo` → data futura, `nascimento` → 1960–2006, `ativo` → 75% sim… Em tabela de produtos, `nome` vira nome de produto. Mostra um exemplo antes, e pode **substituir** os registros atuais.

Inserção em lote (`InsertRowsAsync`): reserva as N vagas de uma vez (`rowCount <= limite - N`), então ou entram todos ou nenhum.

### Como foi testado
- Exportações **importadas de verdade**: Postgres (container), SQLite (Python) e MongoDB (mongosh, inclusive a validação recusando documento sem `nome`). Contagem, soma de `preco` e o texto `D'Ávila \ "Zé" ; DROP TABLE x; --` + quebra de linha chegaram iguais.
- Sem login → redireciona; formato inválido → 400; tabela de outro usuário → 404.
- Clique no link baixa o arquivo sem o Blazor interceptar (atributo `download`).

## 6. Pendências e próximos passos
- Filtro/ordenação no servidor pela API (hoje o filtro da tela é só na página atual).
- Exportar/importar CSV.
- Limites maiores no plano Pro.
- Ver também [[Roadmap do Argos]] e [[Ideias e Decisões]].
