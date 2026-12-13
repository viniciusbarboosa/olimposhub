---
tags: [operação, deploy, vps, docker]
servidor: Hostinger KVM 2 (Ubuntu 24.04)
atualizado: 2026-12-06
---
# Deploy na VPS Hostinger KVM 2 (via SSH)

> Do zero até `https://SEU_DOMINIO` no ar: Ubuntu 24.04 + Docker Compose + Traefik (HTTPS automático).
> Tempo estimado: 30 a 45 minutos, sendo a maior parte esperando o DNS e o primeiro build.
> Contexto técnico: [[Entrega 3 - Argos v1]] (seção 9).
> Os comandos com `$` rodam **no seu PC**; os outros rodam **na VPS** (conectado por SSH).

**O que vai rodar na VPS (8 GB de RAM, 2 vCPU):**

| Container | Função | Limite de memória |
|---|---|---|
| `olimpos-traefik` | recebe 80/443, gera e renova o HTTPS, manda `/api` para a Api e o resto para a Web | 256 MB |
| `olimpos-web` | interface Blazor (login, painel, projetos) | 512 MB |
| `olimpos-api` | recebe as execuções (`/api/v1/argos/...`) | 384 MB |
| `olimpos-worker` | Agendador: chama as URLs dos usuários no horário (sem porta, sem Traefik; usa as mesmas chaves `dataprotection_keys` da Web) | 256 MB |
| `olimpos-postgres` | usuários | 512 MB |
| `olimpos-mongo` | projetos, chaves, execuções | 1 GB |

Os bancos **não** ficam expostos na internet: só o Traefik abre portas.

---

## 0. Antes de começar (no seu PC)

### 0.1 Suba o código para o GitHub
A VPS vai baixar o código do GitHub. **Os arquivos desta entrega ainda não estão commitados.** Confira e envie:

```bash
$ git status
$ git add .
$ git commit -m "feat: argos v1 (projetos, ingestão, gráficos, plano free, deploy)"
$ git push
```

> Confira que o `.env` **não** aparece no `git status` (ele está no `.gitignore`). Só o `.env.example` vai para o Git.

### 0.2 Tenha em mãos
- **IP da VPS:** hPanel → VPS → Visão geral (ex.: `181.215.x.x`).
- **Senha root** (ou chave SSH) da VPS, definida ao criar a VPS no hPanel.
- **Um domínio ou subdomínio** (ex.: `argos.seudominio.com.br`).
- O sistema da VPS deve ser **Ubuntu 24.04**. Se ainda for escolher: hPanel → VPS → Sistema operacional →
  *Ubuntu 24.04* (o template "Ubuntu 24.04 with Docker" também serve; aí pule o passo 3).

---

## 1. Apontar o domínio para a VPS (DNS)

No painel onde o domínio está registrado (hPanel → Domínios → **Zona DNS**, se for na Hostinger):

| Tipo | Nome | Aponta para | TTL |
|---|---|---|---|
| `A` | `argos` (ou `@` para o domínio raiz) | IP da VPS | 300 |

Faça isso **primeiro**: o DNS pode levar de minutos a algumas horas, e o HTTPS só é emitido depois que o domínio
aponta para a VPS. Para conferir (no PC ou na VPS):

```bash
$ nslookup argos.seudominio.com.br     # deve responder o IP da VPS
```

---

## 2. Conectar por SSH e atualizar o sistema

```bash
$ ssh root@IP_DA_VPS
```

Na VPS:

```bash
apt update && apt upgrade -y
timedatectl set-timezone America/Sao_Paulo
reboot   # só se o upgrade pedir; depois reconecte com ssh
```

---

## 3. Instalar o Docker

```bash
curl -fsSL https://get.docker.com | sh
docker --version
docker compose version
```

Os dois comandos de versão devem responder. O Docker já fica configurado para iniciar junto com o servidor.

---

## 4. Firewall

```bash
ufw allow OpenSSH
ufw allow 80/tcp
ufw allow 443/tcp
ufw --force enable
ufw status
```

> ⚠️ Libere o **OpenSSH antes** do `enable`, ou você perde o acesso.
> Se você ativou o **Firewall no hPanel** (VPS → Segurança → Firewall), libere 22, 80 e 443 lá também.

### 4.1 (Opcional, recomendado) Memória swap de 2 GB
Dá uma folga para o primeiro build das imagens:

```bash
fallocate -l 2G /swapfile && chmod 600 /swapfile && mkswap /swapfile && swapon /swapfile
echo '/swapfile none swap sw 0 0' >> /etc/fstab
free -h
```

---

## 5. Baixar o código na VPS

O repositório é `github.com/viniciusbarboosa/olimposhub`.

### Se o repositório for **público**
```bash
git clone https://github.com/viniciusbarboosa/olimposhub.git /opt/olimposhub
```

### Se for **privado** (use uma *Deploy key*, só leitura, só deste repo)
```bash
ssh-keygen -t ed25519 -C "vps-olimposhub" -f ~/.ssh/olimposhub -N ""
cat ~/.ssh/olimposhub.pub        # copie a linha inteira
```
No GitHub: repositório → **Settings → Deploy keys → Add deploy key**, cole a chave e **não** marque "Allow write access". Depois:

```bash
cat >> ~/.ssh/config <<'EOF'
Host github.com
  IdentityFile ~/.ssh/olimposhub
EOF
git clone git@github.com:viniciusbarboosa/olimposhub.git /opt/olimposhub
```

```bash
cd /opt/olimposhub
```

---

## 6. Criar o GitHub OAuth App de produção

O GitHub aceita **uma** URL de callback por OAuth App. Por isso crie um **novo** app para produção (o de
desenvolvimento continua apontando para `localhost`).

GitHub → **Settings → Developer settings → OAuth Apps → New OAuth App**:

| Campo | Valor |
|---|---|
| Application name | OlimposHub |
| Homepage URL | `https://argos.seudominio.com.br` |
| Authorization callback URL | `https://argos.seudominio.com.br/signin-github` |

Crie o app, copie o **Client ID** e clique em **Generate a new client secret** (copie na hora: ele só aparece uma vez).

---

## 7. Configurar o `.env`

```bash
cd /opt/olimposhub
cp .env.example .env
openssl rand -hex 24     # rode 2x: uma senha para o Postgres, outra para o Mongo
nano .env
```

Preencha:

```ini
DOMAIN=argos.seudominio.com.br
ACME_EMAIL=seu-email@dominio.com       # avisos do Let's Encrypt
POSTGRES_PASSWORD=<senha 1 gerada>
MONGO_PASSWORD=<senha 2 gerada>
GITHUB_CLIENT_ID=<do passo 6>
GITHUB_CLIENT_SECRET=<do passo 6>
```

Salve (`Ctrl+O`, `Enter`, `Ctrl+X`) e proteja o arquivo:

```bash
chmod 600 .env
```

> As senhas dos bancos são definidas **na primeira subida**. Trocar no `.env` depois **não** muda a senha
> já gravada no banco (veja a seção de problemas).

---

## 8. Subir tudo

```bash
cd /opt/olimposhub
docker compose -f docker-compose.prod.yml up -d --build
```

O primeiro build leva de 5 a 10 minutos (baixa as imagens do .NET e do Node e compila). Depois:

```bash
docker compose -f docker-compose.prod.yml ps        # todos "running" / "healthy"
docker compose -f docker-compose.prod.yml logs -f web   # Ctrl+C para sair dos logs
```

No log da web você deve ver `Migrations do PostgreSQL aplicadas.` e `Índices do MongoDB verificados.`

### Testar
```bash
curl https://argos.seudominio.com.br/api/health      # {"status":"ok"}
```
Abra `https://argos.seudominio.com.br` no navegador → **Continuar com GitHub** → crie um projeto → copie o exemplo
de curl da aba **Integração** e rode no seu PC. A execução aparece no painel.

> 💡 Atalho para não digitar `-f docker-compose.prod.yml` toda vez:
> `echo "alias dc='docker compose -f /opt/olimposhub/docker-compose.prod.yml'" >> ~/.bashrc && source ~/.bashrc`
> Depois disso: `dc ps`, `dc logs -f web`, `dc restart api`...

---

## 9. Atualizar a aplicação (novos deploys)

No PC: `git push`. Na VPS:

```bash
cd /opt/olimposhub
git pull
docker compose -f docker-compose.prod.yml up -d --build
docker image prune -f        # apaga imagens antigas (libera disco)
```

- Só os containers que mudaram são recriados. Os bancos continuam rodando.
- Os usuários **continuam logados**: as chaves do cookie ficam no volume `dataprotection_keys`.
- Migrations novas são aplicadas automaticamente quando a Web sobe.
- Quem estiver com a tela aberta vê "reconectando" por alguns segundos (é o Blazor Server reconectando).

> Antes de uma mudança grande, tire um **snapshot** no hPanel (VPS → Snapshots): se algo der errado, você
> volta a VPS inteira para aquele ponto.

---

## 10. Backup

O script `deploy/backup.sh` faz `pg_dump` do Postgres e `mongodump` do Mongo, e apaga os backups com mais de 7 dias.

```bash
cd /opt/olimposhub
chmod +x deploy/backup.sh
./deploy/backup.sh                     # teste: cria os arquivos em /opt/backups/olimposhub
ls -lh /opt/backups/olimposhub
```

Agendar todo dia às 3h:

```bash
crontab -e
# adicione a linha:
0 3 * * * cd /opt/olimposhub && ./deploy/backup.sh >> /var/log/olimpos-backup.log 2>&1
```

> O backup fica **na mesma VPS**. Copie de vez em quando para fora, por exemplo do seu PC:
> `$ scp root@IP_DA_VPS:/opt/backups/olimposhub/* ./backups/`

### Restaurar
```bash
# Postgres
docker exec -i olimpos-postgres pg_restore -U olimpos -d olimposhub --clean --if-exists < /opt/backups/olimposhub/postgres_DATA.dump
# Mongo
source .env
docker exec -i olimpos-mongo mongorestore --archive --gzip --drop \
  --username olimpos --password "$MONGO_PASSWORD" --authenticationDatabase admin < /opt/backups/olimposhub/mongo_DATA.archive.gz
```

---

## 11. Comandos do dia a dia

| Quero... | Comando |
|---|---|
| ver o estado | `docker compose -f docker-compose.prod.yml ps` |
| ver logs ao vivo | `docker compose -f docker-compose.prod.yml logs -f web api worker` |
| ver uso de memória/CPU | `docker stats` |
| reiniciar um serviço | `docker compose -f docker-compose.prod.yml restart web` |
| parar tudo (mantém os dados) | `docker compose -f docker-compose.prod.yml down` |
| abrir o Postgres | `docker exec -it olimpos-postgres psql -U olimpos -d olimposhub` |
| abrir o Mongo | `source .env && docker exec -it olimpos-mongo mongosh -u olimpos -p "$MONGO_PASSWORD" --authenticationDatabase admin olimposhub` |
| espaço em disco | `df -h` e `docker system df` |

> ⚠️ **Nunca** rode `docker compose ... down -v` em produção: o `-v` apaga os volumes, ou seja, **os bancos**.

---

## 12. Problemas comuns

| Sintoma | Causa provável | Solução |
|---|---|---|
| Navegador diz "certificado inválido" / "TRAEFIK DEFAULT CERT" | o DNS ainda não apontava para a VPS (ou a porta 80 estava fechada) quando o Traefik pediu o certificado | confira `nslookup` e o firewall (passo 4), depois `docker compose -f docker-compose.prod.yml restart traefik` e veja `logs traefik` |
| GitHub: "The redirect_uri is not associated with this application" | a callback do OAuth App está diferente | tem que ser exatamente `https://SEU_DOMINIO/signin-github` (passo 6) |
| `olimpos-web` reiniciando sem parar | falta variável no `.env` (em produção a Web **não sobe** sem as chaves do GitHub) | `docker compose -f docker-compose.prod.yml logs web` mostra qual |
| `502 Bad Gateway` / `404 page not found` do Traefik | a Web/Api ainda está subindo ou caiu | `ps` e `logs` do serviço |
| Erro de autenticação no Postgres/Mongo depois de trocar a senha no `.env` | a senha só é aplicada na **primeira** criação do volume | volte a senha antiga no `.env`, ou troque dentro do banco (`ALTER USER olimpos PASSWORD '...'` no psql) |
| Todo mundo deslogado após deploy | o volume `dataprotection_keys` foi apagado | não use `down -v`; o volume é recriado e cada usuário loga de novo uma vez |
| API responde 429 | limite do plano Free (5.000/mês) ou mais de 120 chamadas/minuto na mesma chave | esperado; o corpo da resposta diz qual dos dois |
| Tela do Agendador diz "o agendador está parado" | container `olimpos-worker` caiu ou não subiu | `docker compose -f docker-compose.prod.yml logs worker`; ao voltar, cada agendamento roda uma vez e segue a agenda |
| Agendamento falha com "não foi possível abrir o valor salvo do cabeçalho" | o volume `dataprotection_keys` foi apagado (ou o Worker não está montando o mesmo volume da Web) | confira o `volumes:` do `worker` no compose; depois o usuário edita o agendamento e digita o valor de novo |
| Disco enchendo | imagens antigas | `docker image prune -f` (os logs já são rotacionados: no máximo 30 MB por container) |

---

## 13. Checklist final

- [ ] `https://SEU_DOMINIO` abre a landing com cadeado (HTTPS válido)
- [ ] `http://SEU_DOMINIO` redireciona para `https://`
- [ ] Login com GitHub funciona e mostra seu nome no topo
- [ ] Criar projeto mostra a chave **uma vez** e os 3 endpoints com `https://SEU_DOMINIO/api/v1/...`
- [ ] O curl de exemplo cria uma execução que aparece no painel
- [ ] `./deploy/backup.sh` gera os dois arquivos e o cron está agendado
- [ ] Snapshot da VPS tirado no hPanel depois que tudo funcionou

# Rodar ps1 para atualziar 

```bash
powershell -ExecutionPolicy Bypass -File .\enviar.ps1
´´´