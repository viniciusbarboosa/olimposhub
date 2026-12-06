# enviar.ps1: empacota o projeto e atualiza a VPS
$ErrorActionPreference = "Stop"

$Servidor = "root@187.41.119.192"
$Destino  = "/opt/olimposhub"
$Pasta    = Split-Path -Parent $MyInvocation.MyCommand.Path
$Pacote   = Join-Path $env:TEMP "olimposhub.tar.gz"

Set-Location $Pasta

# 1) confere arquivos essenciais (nao deixa enviar vazio)
foreach ($arq in @("docker-compose.prod.yml", ".env.example")) {
    if (-not (Test-Path $arq)) { throw "Faltando: $arq" }
    if ((Get-Item $arq).Length -eq 0) { throw "Arquivo vazio (salve com Ctrl+S): $arq" }
}

# 2) empacota sem lixo e sem segredos
if (Test-Path $Pacote) { Remove-Item $Pacote -Force }
tar -czf $Pacote `
    --exclude=.git --exclude=.vs --exclude=bin --exclude=obj `
    --exclude=node_modules --exclude=.env --exclude=uploads `
    --exclude=appsettings.Development.json `
    -C $Pasta .
if ($LASTEXITCODE -ne 0) { throw "Falha ao criar o pacote" }

# 3) envia
scp $Pacote "${Servidor}:/root/olimposhub.tar.gz"
if ($LASTEXITCODE -ne 0) { throw "Falha no scp" }

# 4) extrai e sobe
ssh $Servidor "mkdir -p $Destino && tar -xzf /root/olimposhub.tar.gz -C $Destino && rm /root/olimposhub.tar.gz && cd $Destino && if [ -f .env ]; then docker compose -f docker-compose.prod.yml up -d --build && docker image prune -f; else echo 'Sem .env ainda: crie o .env no servidor antes de subir.'; fi"