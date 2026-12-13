# OlimposHub: deploy na VPS (registro do que foi feito)

6 de dez. de 2026 · @Vinicius

## Resumo e estado atual

O OlimposHub está no ar em https://olimposhub.tech (landing e login) e https://argos.olimposhub.tech (o Argos), desde 13/12/2026 (seção "Endereços" no fim). Em 06/12/2026, na primeira publicação, o endpoint `/api/health` respondeu `{"status":"ok"}` e os 5 containers subiram. Este documento registra, em ordem, como a VPS foi preparada e como o sistema foi publicado, para o Claude Code continuar o trabalho.

- **Sistema:** solução .NET com 6 projetos (`Api`, `Application`, `Domain`, `Infrastructure`, `Web`, `Worker`), feita com o Claude Code; Blazor na Web, login com GitHub, Postgres para usuários e Mongo para projetos, chaves e execuções.
- **Confirmado:** build das imagens `olimposhub-web` e `olimposhub-api`, Postgres e Mongo `healthy`, migration `20261205005427_InitialUserProfiles` aplicada, índices do Mongo verificados, HTTPS respondendo no domínio.
- **Login com GitHub:** em uso pelo dono. Desde 13/12/2026 o callback é `https://olimposhub.tech/signin-github`.
- **Método de envio:** `tar` + `scp` pelo script `enviar.ps1`, sem GitHub e sem `git clone`.

## Infraestrutura

Uma única VPS da Hostinger roda tudo em Docker Compose; só o Traefik recebe tráfego da internet.

[embed: node/405e2056-d4aa]

O Traefik envia `/api` para a Api e o resto para a Web; os bancos só são alcançáveis de dentro da rede do Compose.

|   |   |
|---|---|
|Item|Valor|
|Servidor|VPS Hostinger, host `srv2129194`, Ubuntu 26.04.1 LTS, 7,7 GiB de RAM e 2 GiB de swap|
|IP|`187.41.119.192`|
|Domínio|`olimposhub.tech` (grátis no 1º ano, registrado na Hostinger)|
|Endereços|`https://olimposhub.tech` (landing + login) e `https://argos.olimposhub.tech` (Argos + API); `www` redireciona|
|DNS|registros `A` (TTL 300) de `@`, `www` e `argos` para o IP da VPS; sem `AAAA`|
|Firewall|`ufw` ativo, liberando 22 (SSH), 80 e 443|
|Docker|Docker CE 29.10.1 e Compose 5.8.1, instalados pelo repositório oficial apt|
|Pasta no servidor|`/opt/olimposhub`|
|Containers|`olimpos-traefik` (`traefik:v3.6`), `olimpos-web`, `olimpos-api`, `olimpos-worker` (Agendador, sem porta), `olimpos-postgres` (`postgres:17-alpine`), `olimpos-mongo` (`mongo:8`)|
|Volumes|`olimposhub_postgres_data`, `olimposhub_mongo_data`, `olimposhub_dataprotection_keys`, `olimposhub_letsencrypt`|
|Rede|`olimposhub_default`; Web e Api escutam na 8080 interna e os bancos não publicam porta|

## Passo a passo do que foi feito

A ordem abaixo foi a usada em 06/12/2026. Os comandos marcados "servidor" rodam por SSH na VPS; os marcados "PC" rodam no PowerShell do Windows.

1. **Domínio:** registrado `olimposhub.tech` pela oferta de domínio grátis de 1 ano da Hostinger, escolhendo "Reivindique somente o domínio" (não criar site na hospedagem compartilhada).
2. **DNS:** na zona DNS do domínio, registros `A` (TTL 300) apontando para `187.41.119.192`; os registros de domínio estacionado foram apagados. Conferido com `nslookup argos.olimposhub.tech`, que respondeu o IP da VPS.
3. **Entrar no servidor (PC):** `ssh root@187.41.119.192`.
4. **Atualizar e ajustar o fuso (servidor):** `apt update && apt upgrade -y` e `timedatectl set-timezone America/Sao_Paulo`. O Docker já estava instalado (repositório oficial apt); não foi reinstalado.
5. **Firewall (servidor):** `ufw allow OpenSSH`, `ufw allow 80/tcp`, `ufw allow 443/tcp`, `ufw --force enable`. O SSH foi liberado antes de ativar; `ufw status` mostrou as três regras em IPv4 e IPv6.
6. **Swap de 2 GB e pasta (servidor):** `fallocate -l 2G /swapfile && chmod 600 /swapfile && mkswap /swapfile && swapon /swapfile`, linha `/swapfile none swap sw 0 0` em `/etc/fstab`, `mkdir -p /opt/olimposhub`. O `free -h` confirmou 7,7 GiB de RAM e 2,0 GiB de swap. Depois, `reboot`.
7. **Script de envio (PC):** `enviar.ps1` criado na raiz do projeto (onde está o `docker-compose.prod.yml`). Ele recusa arquivos essenciais vazios, empacota o código sem `.git`, `.vs`, `bin`, `obj`, `node_modules`, `.env`, `uploads` e `appsettings.Development.json`, envia por `scp` e extrai em `/opt/olimposhub`.
8. **Primeiro envio (PC):** `powershell -ExecutionPolicy Bypass -File .\enviar.ps1`. O pacote de 8,6 MB subiu; o script avisou "Sem .env ainda", que era o esperado.
9. **OAuth App do GitHub de produção:** criado com Homepage `https://argos.olimposhub.tech` e callback `https://argos.olimposhub.tech/signin-github`; o Client ID e o Client secret foram para o `.env` do servidor. *(Trocado em 13/12/2026 para `https://olimposhub.tech`: veja a última seção.)*
10. **`.env` no servidor:** copiado de `.env.example`; `DOMAIN` e as duas senhas dos bancos preenchidos por `sed` com `openssl rand -hex 24`; e-mail do Let's Encrypt e chaves do GitHub preenchidos no `nano`; `chmod 600 .env`.
11. **Subir (servidor):** `cd /opt/olimposhub && docker compose -f docker-compose.prod.yml up -d --build`. Criou a rede `olimposhub_default`, quatro volumes e os cinco containers.
12. **Verificar (servidor):** `docker compose -f docker-compose.prod.yml ps`, `logs web` e `curl https://argos.olimposhub.tech/api/health`, que respondeu `{"status":"ok"}`.

## Configuração e segredos

Em desenvolvimento, as chaves ficam no User Secrets do projeto Web (no PC, fora do repositório). Em produção, o `docker-compose.prod.yml` lê o `.env` do servidor e entrega as mesmas chaves ao container como variáveis de ambiente. Nenhum segredo vai no pacote do `enviar.ps1` nem no Git.

**Variáveis do `.env` do servidor** (`/opt/olimposhub/.env`, permissão 600):

|   |   |   |
|---|---|---|
|Variável|Para que serve|Como foi preenchida|
|`DOMAIN`|domínio principal: landing do hub e login central|`olimposhub.tech`|
|`ARGOS_DOMAIN`|endereço do Argos (sistema e API); subdomínio do `DOMAIN`|`argos.olimposhub.tech`|
|`ACME_EMAIL`|e-mail usado no cadastro do Let's Encrypt|e-mail do autor|
|`POSTGRES_PASSWORD`|senha do Postgres|gerada com `openssl rand -hex 24`|
|`MONGO_PASSWORD`|senha do Mongo|gerada com `openssl rand -hex 24`|
|`GITHUB_CLIENT_ID`|Client ID do OAuth App de produção|do GitHub|
|`GITHUB_CLIENT_SECRET`|Client secret do OAuth App de produção|do GitHub (aparece uma vez)|

**Chaves de desenvolvimento e seu equivalente em produção.** O `:` do JSON vira `__` na variável de ambiente:

|   |   |
|---|---|
|User Secrets (PC)|Variável de ambiente (container)|
|`ConnectionStrings:Postgres`|`ConnectionStrings__Postgres`|
|`ConnectionStrings:Mongo`|`ConnectionStrings__Mongo`|
|`Authentication:GitHub:ClientId`|`Authentication__GitHub__ClientId`|
|`Authentication:GitHub:ClientSecret`|`Authentication__GitHub__ClientSecret`|

No PC, as conexões apontam para `localhost` (Postgres e Mongo em portas locais); no servidor, o compose monta as conexões com o nome dos containers e as senhas do `.env`. O OAuth App de desenvolvimento tem callback em `localhost`, por isso o de produção é outro app, com callback em `https://olimposhub.tech/signin-github` (antes de 13/12/2026 era no endereço do Argos).

Regras do `.env`: nunca vai para o Git nem para o pacote de envio; as senhas dos bancos usam só letras e números (entram na connection string); a senha de um banco só vale na primeira criação do volume, então trocar no `.env` depois não muda a senha já gravada no banco.

## Rotina de atualização e comandos do dia a dia

Para publicar uma versão nova, não é preciso entrar no servidor: altere o código no PC, teste localmente, salve tudo (Ctrl+S) e rode, na pasta do projeto:

```
powershell -ExecutionPolicy Bypass -File .\enviar.ps1
```

O script pede a senha do servidor duas vezes (`scp` e `ssh`), envia o pacote e, como o `.env` já existe, roda `docker compose -f docker-compose.prod.yml up -d --build` e `docker image prune -f`. Só os containers que mudaram são recriados, os bancos continuam rodando e os dados ficam nos volumes. Migrations novas são aplicadas quando a Web sobe; quem estiver com a tela aberta vê "reconectando" por alguns segundos (comportamento do Blazor Server).

Comandos no servidor (`ssh root@187.41.119.192`, pasta `/opt/olimposhub`):

|   |   |
|---|---|
|Quero|Comando|
|ver o estado dos containers|`docker compose -f docker-compose.prod.yml ps`|
|ver logs da Web|`docker compose -f docker-compose.prod.yml logs web \| tail -n 30`|
|acompanhar logs ao vivo (Ctrl+C sai)|`docker compose -f docker-compose.prod.yml logs -f web api worker`|
|ver logs do Agendador|`docker compose -f docker-compose.prod.yml logs --tail 100 worker`|
|reiniciar um serviço|`docker compose -f docker-compose.prod.yml restart web`|
|testar a saúde da API|`curl https://argos.olimposhub.tech/api/health`|
|ver memória do servidor|`free -h`|
|ver uso por container|`docker stats`|
|ver espaço em disco|`df -h` e `docker system df`|

Atalho opcional, criado uma vez no servidor: `echo "alias dc='docker compose -f /opt/olimposhub/docker-compose.prod.yml'" >> ~/.bashrc && source ~/.bashrc`; depois valem `dc ps`, `dc logs web` e `dc restart web`.

Nunca rodar `docker compose ... down -v` em produção: o `-v` apaga os volumes, ou seja, os bancos, as chaves de login e os certificados.

**Vários sistemas na mesma VPS:** a ideia é um subdomínio por sistema (por exemplo `argos.olimposhub.tech`), cada um com o seu `DOMAIN`. Atenção: hoje o Traefik faz parte do compose do OlimposHub e ocupa as portas 80 e 443, então um segundo projeto com Traefik próprio não sobe. Para hospedar outro sistema é preciso separar o Traefik em uma stack compartilhada ou ligar o novo projeto a esse mesmo Traefik (pendência na seção seguinte).

## Pendências, riscos e próximos passos

- Confirmar o login com GitHub no navegador em `https://argos.olimposhub.tech`: autorizar, voltar logado ao painel, criar um projeto e testar o curl de exemplo da aba Integração.
- Trocar a senha de root da VPS e limpar o histórico (`passwd` e `history -c && history -w`): a senha foi digitada por engano no terminal e aparece em trechos colados na conversa.
- Regenerar o Client secret do OAuth App de desenvolvimento e atualizar o User Secrets: ele apareceu em texto na conversa (não afeta produção, que usa outro app).
- Trocar o login por senha no SSH por chave SSH, o que também elimina a senha pedida duas vezes a cada `enviar.ps1`.
- Configurar backup: o guia original traz `deploy/backup.sh` (`pg_dump` e `mongodump`, guarda 7 dias) e uma linha de cron para as 3h; ainda não foi testado nem agendado.
- Tirar um snapshot da VPS no hPanel agora que tudo está funcionando.
- Para hospedar um segundo sistema na mesma VPS, separar o Traefik em uma stack compartilhada (portas 80 e 443 são dele hoje).
- Avisos do log da Web: as chaves do Data Protection ficam sem criptografia no volume `dataprotection_keys` (aviso `No XML encryptor configured`); aceitável por ora, revisar depois.

O arquivo `docker-compose.prod.yml` não foi revisado linha a linha nesta sessão; o funcionamento foi confirmado pelos logs, pelo `ps` e pelo `/api/health`.

## Contexto para o Claude Code

O deploy já está feito; o trabalho agora é evoluir o sistema e republicar. Ao mexer neste repositório, siga estas regras:

- O projeto vive no PC em `C:\Users\Usuario\Documents\programacao\OlimposHub\OlimposHub` (solução com `Api`, `Application`, `Domain`, `Infrastructure`, `Web`). Os arquivos de deploy estão na raiz: `docker-compose.prod.yml`, `.env.example`, `enviar.ps1` e `deploy/backup.sh` (do guia original).
- Publicação = rodar `enviar.ps1` no PC. Não há CI nem `git pull` na VPS; o código vai por `tar` + `scp` para `/opt/olimposhub`.
- Nunca colocar segredos no código, no `docker-compose.prod.yml` ou no pacote de envio. Em desenvolvimento use User Secrets do projeto Web; em produção, o `.env` do servidor, que nunca é sobrescrito pelo `enviar.ps1`.
- Se o código passar a ler uma configuração nova, ela precisa existir nos três lugares: User Secrets (dev), `.env.example` com `.env` no servidor, e a variável correspondente (`Chave__Subchave`) no serviço certo do `docker-compose.prod.yml`.
- Migrations do Postgres e índices do Mongo são aplicados na subida da Web; criar a migration no PC antes de enviar.
- Em produção nunca usar `docker compose down -v` nem apagar os volumes `postgres_data`, `mongo_data`, `dataprotection_keys` e `letsencrypt`.
- A callback do OAuth em produção é `https://argos.olimposhub.tech/signin-github`; qualquer mudança de domínio exige atualizar `DOMAIN` no `.env` e o OAuth App do GitHub.
- Ambiente da VPS: Ubuntu 26.04.1, Docker CE 29.10.1 com Compose 5.8.1, imagens `postgres:17-alpine`, `mongo:8` e `traefik:v3.6`; fuso America/Sao_Paulo; o acesso é por SSH como root com senha (chave SSH está nas pendências).

O autor prefere avançar devagar, passo a passo, e receber arquivos completos em vez de trechos soltos.
## Endereços: hub + Argos com login único (dez/2026)

| Endereço | O que mostra |
|---|---|
| `olimposhub.tech/` | landing do OlimposHub |
| `olimposhub.tech/entrar` | login central (GitHub volta em `/signin-github`) |
| `olimposhub.tech/painel` (e outras telas do sistema) | redireciona para `argos.olimposhub.tech/...` |
| `www.olimposhub.tech/...` | redireciona para `olimposhub.tech/...` (Traefik) |
| `argos.olimposhub.tech/` | landing do Argos |
| `argos.olimposhub.tech/painel`, `/projetos`... | o sistema |
| `argos.olimposhub.tech/entrar` | redireciona para o login central e volta para o Argos |
| `argos.olimposhub.tech/api/...` | API (chaves e endpoints mostrados no painel usam este endereço) |

Como funciona: a Web atende os dois nomes e separa pelo endereço (`Web/Hosting/SiteHosts.cs` + `SiteHostsMiddleware.cs`, variáveis `Sites__MainHost`/`Sites__ArgosHost` montadas no compose a partir de `DOMAIN`/`ARGOS_DOMAIN`). O cookie de login (`olimpos.session`) e o do tema são gravados para `.olimposhub.tech`: o mesmo login vale no hub, no Argos e nos próximos módulos (ex.: `hermes.olimposhub.tech`).

Passos (feitos uma vez):

1. **DNS:** registros `A` de `@`, `www` e `argos` apontando para a VPS.
2. **`.env` do servidor:** `DOMAIN=olimposhub.tech` e `ARGOS_DOMAIN=argos.olimposhub.tech` (sem a segunda o compose não sobe).
3. **OAuth App de produção no GitHub:** Homepage `https://olimposhub.tech` e callback `https://olimposhub.tech/signin-github` (sempre o domínio principal; o Argos manda o login para lá). Sem isso o GitHub mostra "The redirect_uri is not associated with this application".
4. **PC:** `.\enviar.ps1`. O Traefik emite os certificados sozinho (até 1 minuto; nesse intervalo o navegador pode mostrar "não seguro").
5. **Conferir:** `curl.exe -I https://olimposhub.tech` (200), `curl.exe -I https://argos.olimposhub.tech` (200, landing do Argos) e `curl.exe https://argos.olimposhub.tech/api/health`.

Efeito: todo mundo entra de novo uma vez (o cookie de login mudou de nome e de domínio).

Novo módulo no futuro (ex.: Hermes): registro `A` do subdomínio, rota no Traefik e um `Sites:HermesHost` no mesmo esquema; o login já serve.
