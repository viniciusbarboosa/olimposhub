---
tags: [entrega, argos, mocks, mongo, api]
entrega: 5
data: 2026-12-08
status: concluída
---
# Entrega 5: Argos Mocks (endpoints falsos para testar o front)

> Continuação da [[Entrega 4 - Argos Database]].
> Leia com o código aberto ao lado: cada seção aponta o arquivo real.

## 0. Resumo em uma frase
O usuário cria até 10 endpoints falsos (método + caminho), cada um com até 5 respostas (status, JSON e atraso de até 3 s). Uma resposta é a padrão e as outras servem para simular erros, forçando pelo nome ou com uma porcentagem de falhas aleatórias. Tudo responde numa URL pública da Api, sem chave.

## 1. O que foi feito (checklist)
| Área | O que | Onde |
|---|---|---|
| Domínio | Endpoint, resposta (cenário), endereço público e regras de caminho (`:id`) | `Domain/Argos/Mocks/MockEndpoint.cs`, `MockPath.cs` |
| Plano | `MaxMockEndpoints` 10, `MaxMockScenariosPerEndpoint` 5, `MaxMockDelayMs` 3000, `MaxMockBodyBytes` 16 KB | `Domain/Plans/PlanLimits.cs` |
| Regras puras | Escolher a resposta, trocar os `{{marcadores}}`, validar e formatar o JSON | `Application/Argos/Mocks/MockRuntime.cs` |
| Contratos | DTOs + `IArgosMocksService` (tela) + `IMockRuntimeService` (Api) | `Application/Argos/Mocks/*` |
| Serviço | Uma classe implementa as duas interfaces | `Infrastructure/Argos/Mocks/ArgosMocksService.cs` |
| Mongo | Coleções `mock_servers` e `mock_endpoints` + índices | `Infrastructure/Mongo/ArgosMongoContext.cs` |
| Api | Rota pública com CORS aberto e rate limit por endereço | `Api/Endpoints/ArgosMockEndpoints.cs`, `RateLimiting.cs` |
| Sidebar | Item **Mocks** no bloco Argos | `Layout/AppSidebar.razor` |
| Telas | `/mocks` (endereço, uso, lista) e `/mocks/novo` / `/mocks/{id}` (editor + testador) | `Pages/App/Mocks/*` |
| Componentes | Testador, selo do método, selo do status, textos e modelos prontos | `Components/Argos/Mocks/*` |

## 2. Como funciona

### 2.1 A URL pública
Cada usuário ganha um **endereço** aleatório de 12 caracteres (coleção `mock_servers`), criado no primeiro acesso à tela:

```
https://SEU_DOMINIO/api/v1/argos/mock/{endereço}/{caminho}
ex.: https://olimposhub.com.br/api/v1/argos/mock/k7m2xq9rtw4p/usuarios/42
```

- **Não tem chave.** O endereço aleatório funciona como segredo, e o botão **Gerar novo endereço** troca ele na hora se vazar. Por isso a tela avisa para não colocar dados reais nas respostas.
- O Traefik já manda `/api/*` para a Api, então não muda nada no deploy.
- **CORS aberto** (qualquer origem, qualquer header): o front chama direto do navegador. Os headers `X-Argos-Mock` e `X-Argos-Cenario` ficam visíveis para o JavaScript.

### 2.2 Caminhos com parâmetro
`MockPath` normaliza o que o usuário digita: `usuarios/{id}/` vira `/usuarios/:id`.
- Uma parte com `:` aceita qualquer valor e pode ser usada na resposta como `{{params.id}}`.
- Letras maiúsculas e minúsculas não fazem diferença (`/USUARIOS/me` funciona).
- **O mais específico ganha**: com `/usuarios/me` e `/usuarios/:id` cadastrados, `/usuarios/me` cai no primeiro, porque tem mais partes fixas iguais.
- Não dá para cadastrar dois endpoints ambíguos (mesmo método e mesmo formato, como `/usuarios/:id` e `/usuarios/:codigo`).

### 2.3 Qual resposta sai (`MockRuntime.Pick`)
1. **Forçada**: `?_cenario=Nome` na URL ou o header `X-Argos-Cenario: Nome`. Serve para ver a tela de erro do front sem mexer na configuração. Nome inexistente → 400 com a lista das que existem.
   - Header só aceita ASCII; nomes com acento vão codificados (`N%C3%A3o%20encontrado`) e a Api decodifica. Na URL é mais simples.
2. **Instabilidade**: se ligada (10%, 25% ou 50%), essa parte das chamadas recebe a resposta de falha escolhida (ex.: 500).
3. **Padrão**: a resposta marcada como padrão.

### 2.4 Respostas dinâmicas (marcadores)
| Marcador | Vira |
|---|---|
| `{{params.id}}` | parte do caminho (`/usuarios/:id`) |
| `{{query.pagina}}` | parâmetro da URL (`?pagina=2`) |
| `{{body.nome}}` | campo do JSON enviado (só no primeiro nível) |
| `{{uuid}}` | id aleatório |
| `{{now}}` | data e hora UTC (ISO) |
| `{{timestamp}}` | data atual em milissegundos |
| `{{random}}` | número de 1 a 999 |

O valor entra **escapado para JSON**: aspas e barras do que o usuário mandou não quebram a resposta. Por isso a regra é: **entre aspas para texto** (`"nome": "{{body.nome}}"`), **sem aspas para número** (`"id": {{params.id}}`).
A Api só lê o corpo da requisição quando a resposta usa `{{body.*}}`, e nunca acima de 16 KB.

### 2.5 Atraso baixo de propósito
Enquanto espera o atraso, a conexão fica aberta no servidor. Para não pesar na VPS:
- o atraso máximo é **3 s** (`MaxMockDelayMs`), e a Api limita de novo na hora de responder (vale mesmo se o limite mudar depois);
- o rate limit é **120 chamadas por minuto por endereço**;
- se quem chamou desistir no meio do atraso, a Api para na hora (`RequestAborted`).

### 2.6 Validação ao salvar
Método válido; caminho válido; 1 a 5 respostas com nomes diferentes; status de 200 a 599; atraso de 0 a 3000 ms; corpo em JSON válido (os marcadores contam como valor) de até 16 KB; **204 e 304 sem corpo** (regra do HTTP); a resposta de falha precisa ser diferente da padrão.

### 2.7 Desempenho (regra de dados do projeto)
Cada chamada pública faz duas buscas com índice: `mock_servers.slug` (único) e `mock_endpoints (userId, method)`, que traz só os endpoints daquele método. A comparação do caminho acontece em memória entre esses poucos documentos. Contar a chamada é um `$inc` atômico (`callCount`, `lastCalledAt`). Salvar na tela atualiza só os campos de configuração, então não apaga as chamadas que chegaram enquanto a tela estava aberta.

### 2.8 Tela
- **`/mocks`**: endereço com Copiar e Gerar novo, uso do plano e tabela com método, caminho, resposta padrão, outras respostas, instabilidade e chamadas.
- **Editor**: 4 modelos prontos (listar, buscar por id, criar, login), cada um já com uma resposta de erro. Escolha do método, caminho com dica dos parâmetros, respostas (padrão, nome, status, JSON com validação ao vivo e botão Formatar, atraso por controle deslizante), botões de resposta pronta (200, 201, 204, 401, 404, 422, 500, Lento) e instabilidade.
- **Testador** ao lado: roda o **mesmo `MockRuntime` da Api** com o rascunho, antes de salvar (não conta como chamada). Mostra status, tempo e corpo, e gera o código pronto em fetch e curl, já com o exemplo de forçar a resposta de erro.

## 3. Como foi testado
- **Api (curl, Mongo real)**:
  - parâmetro + query com aspas escapadas;
  - forçar pela URL e pelo header (com acento);
  - nome inexistente → 400;
  - `/usuarios/me` ganhando de `/usuarios/:id`, com 1,5 s de atraso medido;
  - `{{body.*}}` com acento e aspas;
  - 204 sem corpo;
  - método errado → 405 dizendo qual método existe;
  - caminho e endereço inexistentes → 404;
  - preflight CORS 204;
  - instabilidade de 50% (28 × 201 e 32 × 500 em 60 chamadas) e de 25% (13 × 401 em 40);
  - 429 depois de 120 chamadas;
  - `callCount` somando.
- **Tela (Chrome headless)**:
  - lista com os selos;
  - modelo "Buscar por id" testado no testador;
  - JSON inválido mostrando aviso e bloqueando o salvar;
  - conflito de rota avisado;
  - criar pelo modelo "Login" → redireciona com "Endpoint criado!";
  - ligar 25% de instabilidade (escolheu sozinho o 401), atraso de 1,2 s, salvar e testar (1,2 s medido);
  - chamada real na URL depois de salvar;
  - tema escuro.
- Dados de teste apagados do Mongo no final.

## 4. Bugs encontrados no caminho
- **Corpo com UTF-8 inválido derrubava a chamada (500 com stack trace)**: o `curl` do Git Bash mandou "Zé" em outra codificação. O `JsonDocument` aceita o texto e só falha ao ler o valor. Agora a Api ignora corpo com UTF-8 inválido (`Utf8.IsValid`) e a leitura do valor não lança exceção.
- **Variável `code` no Razor**: `@code` dentro de um `@foreach` é lido como a diretiva `@code`. Renomeado para `statusCode`, o mesmo tipo de problema do `@page` na Entrega 4.
- **Mesmo componente para `/mocks/novo` e `/mocks/{id}`**: ao navegar de um para o outro, o Blazor reaproveita o componente e não chama `OnInitialized` de novo. O carregamento foi para `OnParametersSetAsync`, que compara o Id.
- **Selo do método invisível no testador**: um `bg-transparent!` deixava o POST com texto branco sobre fundo branco.

## 5. Pendências e próximos passos
- Headers de resposta personalizados (ex.: `Set-Cookie`, `Location`).
- Respostas por condição (ex.: se `{{body.senha}}` for X → 200, senão 401).
- Importar um arquivo OpenAPI/Swagger e gerar os mocks.
- Histórico das últimas chamadas recebidas (com TTL, como as execuções).
- Limites maiores no plano Pro.
- Ver também [[Roadmap do Argos]] e [[Ideias e Decisões]].
