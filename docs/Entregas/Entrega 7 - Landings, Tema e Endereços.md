---
tags: [entrega, front, landing, tema, login, dominio, traefik]
entrega: 7
data: 2026-12-13
status: concluída
---
# Entrega 7: Landings, tema salvo e um login para todos os módulos

> Continuação da [[Entrega 6 - Argos Agendador]].
> Leia com o código aberto ao lado: cada seção aponta o arquivo real. Para depurar: [[Como debugar]].

## 0. Resumo em uma frase
O site ganhou uma landing profissional do **OlimposHub** em `olimposhub.tech`, uma landing do **Argos** em `argos.olimposhub.tech` (onde também fica o sistema), uma tela de login própria, e o tema claro/escuro e o login passaram a valer em todos os endereços.

## 1. O que foi feito (checklist)
| Área | O que | Onde |
|---|---|---|
| Front | Landing do hub (hero, módulos, como funciona, valores, plano Free, perguntas, rodapé) | `Web/Components/Pages/Public/Landing.razor` (`/`) |
| Front | Landing do Argos (as 4 ferramentas com ilustração, segurança, limites do Free) | `Pages/Public/ArgosLanding.razor` (`/argos`) |
| Front | Tela de login dividida (marca + "o que pedimos ao GitHub") | `Pages/Public/Entrar.razor` (`/entrar`) |
| Front | Peças comuns das páginas públicas | `Web/Components/Public/` (`SiteHeader`, `SiteFooter`, `ArgosPreview`, `CodeWindow`, `ToolEyebrow`, `CheckIcon`) |
| Front | Utilitários de CSS das landings (malha, gradiente, animação de entrada) | `Web/Styles/app.css` (fim do arquivo) |
| Tema | Claro/escuro salvo em cookie e aplicado pelo servidor | `Components/Shared/Theme.cs`, `Components/App.razor`, `wwwroot/js/olimpos.js` |
| Login | `/entrar` é o `LoginPath`; erros chegam em `/entrar?erro=...` | `Auth/AuthenticationSetup.cs`, `Auth/AuthEndpoints.cs`, `Shared/RedirectToLogin.razor` |
| Endereços | Hub e Argos em endereços diferentes, login central | `Web/Hosting/SiteHosts.cs`, `Web/Hosting/SiteHostsMiddleware.cs`, `Program.cs` |
| Deploy | Traefik atende `DOMAIN` + `ARGOS_DOMAIN`; `www` redireciona | `docker-compose.prod.yml`, `.env.example` |
| Worker | Logs de "não executou", texto do erro no log, intervalo configurável | `ScheduleRunner.cs`, `SchedulerWorker.cs`, `Worker/appsettings.Development.json` |

## 2. Como funciona

### 2.1 Tema salvo no cookie (não mais no localStorage)
**Problema:** o tema ficava no `localStorage` e era aplicado por JavaScript. A navegação "enhanced" do Blazor (trocar de página sem recarregar) reescreve o `<html>` com o que veio do servidor, e o servidor não sabia do tema: ao trocar de página, voltava para o claro.

**Solução:** o botão grava o cookie `olimpos.theme` (`dark`/`light`, 1 ano). O `App.razor` lê o cookie e já devolve `<html class="dark">`. Então:
- não pisca branco ao abrir;
- não se perde na navegação;
- vale para landing, login e sistema (todos usam o mesmo `App.razor`).

Primeira visita (sem cookie): um script no `<head>` segue o tema do sistema operacional e grava o cookie. Quem tinha a escolha antiga no `localStorage` é migrado.
Na troca, a classe `theme-switching` desliga as transições por um instante, para a página toda mudar de uma vez.

### 2.2 Os endereços
| Endereço | O que mostra |
|---|---|
| `olimposhub.tech/` | landing do OlimposHub |
| `olimposhub.tech/entrar`, `/auth/*`, `/signin-github` | login central |
| `olimposhub.tech/painel` (e outras telas do sistema) | redireciona para `argos.olimposhub.tech/...` |
| `olimposhub.tech/argos` | redireciona (301) para `argos.olimposhub.tech/` |
| `www.olimposhub.tech/...` | redireciona para `olimposhub.tech/...` (no Traefik) |
| `argos.olimposhub.tech/` | landing do Argos |
| `argos.olimposhub.tech/entrar` | vai para o login central, com volta para o Argos |
| `argos.olimposhub.tech/painel`, `/projetos`... | o sistema |
| `argos.olimposhub.tech/api/...` | a Api |

Uma Web só atende os dois nomes. O `SiteHostsMiddleware` roda **antes** do `UseRouting` (por isso o `UseRouting()` ficou explícito no `Program.cs`) e:
- no endereço principal, manda para o Argos tudo que não é landing/login/arquivo;
- no Argos, troca internamente `/` por `/argos` (a landing do Argos) e manda `/entrar` e `/auth/login` para o login central, transformando o `ReturnUrl` em endereço completo do Argos.

Configuração: `Sites:MainHost` e `Sites:ArgosHost` (no compose: `Sites__MainHost: ${DOMAIN}` e `Sites__ArgosHost: ${ARGOS_DOMAIN}`). **Em desenvolvimento ficam vazios**: tudo num endereço só, como antes.

### 2.3 Um login para todos os módulos
- O cookie de login agora se chama `olimpos.session` e é gravado com `Domain=.olimposhub.tech`. O navegador manda o mesmo cookie para `olimposhub.tech`, `argos.olimposhub.tech` e qualquer módulo futuro (ex.: `hermes.olimposhub.tech`).
- O GitHub só aceita voltar para o callback cadastrado. Por isso o login acontece **sempre** no domínio principal (`https://olimposhub.tech/signin-github`).
- Os links entre hub e Argos usam `SiteHosts`: `Sites.Main(...)`, `Sites.ArgosLanding(...)`, `Sites.Painel` e `Sites.SignUpUrl`. Em desenvolvimento eles viram caminhos relativos.
- **Retorno seguro:** `Sites.IsSafeReturnUrl` aceita só caminho local ou `https` no nosso domínio/subdomínios. Isso evita *open redirect*: `?ReturnUrl=https://evil.com` volta para o painel.

### 2.4 Números de plano nunca escritos à mão
As duas landings leem `PlanLimits.Free`: mudou o limite no código, a página acompanha. As ilustrações (painel, tabela, mocks, agendamento) usam dados de exemplo e são marcadas com `role="img"` + `aria-label` ("ilustração").

## 3. Como foi testado
- **Navegador headless (Chrome), desktop e celular:**
  - tema: primeira visita segue o sistema;
  - botão grava o cookie;
  - clique no menu (navegação enhanced) mantém o escuro;
  - recarregar mantém;
  - nenhuma página fica mais larga que a tela do celular.
- **Servidor:** `curl` com o cookie `olimpos.theme=dark` devolve `<html lang="pt-BR" class="dark">`.
- **Dois endereços simulados com `localtest.me`:**
  - raiz do hub = 200 com a landing do hub;
  - `/argos` → 301 para o Argos;
  - `/painel` e `/projetos?p=2` no hub → 302 para o Argos (com a query);
  - raiz do Argos = landing do Argos;
  - `/entrar` e `/auth/login` no Argos → login central com `ReturnUrl` absoluto;
  - `ReturnUrl=https://evil.com` ignorado.
- **Produção:**
  - certificados Let's Encrypt válidos em `olimposhub.tech`, `www` e `argos`;
  - sem registro AAAA (IPv6) apontando para outro lugar;
  - nenhum recurso `http://` na página.

## 4. Bugs encontrados no caminho
- **Tema voltando ao claro ao trocar de página:** era o `localStorage` + navegação enhanced (seção 2.1).
- **Cartões "meio claros" logo depois de trocar o tema:** cada elemento com `transition` mudava de cor no seu tempo. Resolvido com a classe `theme-switching`.
- **Celular:** o botão "Começar grátis" quebrava em duas linhas (agora "Começar" no celular) e o "2 chamadas" também quebrava.
- **Blocos de código com linha em branco sobrando:** o conteúdo do `<pre>` começava numa linha nova; agora começa colado na tag.
- **GitHub "The redirect_uri is not associated with this application":** o callback cadastrado era o do endereço antigo. Tem que ser `https://olimposhub.tech/signin-github`.
- **"Não seguro" logo após o deploy:** nos primeiros segundos o Traefik usa um certificado provisório enquanto pede o da Let's Encrypt. Fechar o navegador e abrir de novo resolve.
- **Compose:** `$1` no label do Traefik precisa ser escrito `$${1}` (o compose usa `$` para variáveis).

## 5. Pendências e próximos passos
- Módulo novo (ex.: Hermes): registro `A` do subdomínio, regra no Traefik e um `Sites:HermesHost` no mesmo esquema. O login já serve. Ver [[Hermes - Front em Next e Deploy]].
- Páginas de termos de uso e privacidade (o rodapé ainda não tem).
- Imagem de compartilhamento (Open Graph) para o link ficar bonito no WhatsApp/LinkedIn.
