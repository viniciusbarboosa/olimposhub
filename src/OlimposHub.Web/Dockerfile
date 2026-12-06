# Imagem da interface (Blazor). Build a partir da RAIZ do repositório:
#   docker build -f src/OlimposHub.Web/Dockerfile -t olimposhub-web .

# 1) CSS: o Tailwind lê os .razor para saber quais classes gerar.
FROM node:22-alpine AS css
WORKDIR /web
COPY src/OlimposHub.Web/package.json src/OlimposHub.Web/package-lock.json ./
RUN npm ci
COPY src/OlimposHub.Web/ ./
RUN npm run css:build

# 2) .NET: restaura (camada em cache enquanto os .csproj não mudarem) e publica.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/OlimposHub.Domain/OlimposHub.Domain.csproj src/OlimposHub.Domain/
COPY src/OlimposHub.Application/OlimposHub.Application.csproj src/OlimposHub.Application/
COPY src/OlimposHub.Infrastructure/OlimposHub.Infrastructure.csproj src/OlimposHub.Infrastructure/
COPY src/OlimposHub.Web/OlimposHub.Web.csproj src/OlimposHub.Web/
RUN dotnet restore src/OlimposHub.Web/OlimposHub.Web.csproj
COPY src/ src/
COPY --from=css /web/wwwroot/css/app.css src/OlimposHub.Web/wwwroot/css/app.css
RUN dotnet publish src/OlimposHub.Web/OlimposHub.Web.csproj -c Release -o /app --no-restore -p:SkipTailwind=true

# 3) Runtime (Debian: já vem com fusos horários e ICU para datas em pt-BR). Roda como usuário sem privilégios.
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
# Pasta das chaves do DataProtection (montada como volume): precisa pertencer ao usuário "app".
RUN mkdir -p /app/keys && chown app:app /app/keys
USER app
ENV ASPNETCORE_HTTP_PORTS=8080 \
    DataProtection__KeysPath=/app/keys
EXPOSE 8080
ENTRYPOINT ["dotnet", "OlimposHub.Web.dll"]
