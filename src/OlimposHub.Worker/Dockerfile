# Imagem do Worker (tarefas em segundo plano: Argos Agendador). Build a partir da RAIZ do repositório:
#   docker build -f src/OlimposHub.Worker/Dockerfile -t olimposhub-worker .
# Sem porta exposta: não recebe tráfego, só fala com o Mongo e chama as URLs dos usuários.

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/OlimposHub.Domain/OlimposHub.Domain.csproj src/OlimposHub.Domain/
COPY src/OlimposHub.Application/OlimposHub.Application.csproj src/OlimposHub.Application/
COPY src/OlimposHub.Infrastructure/OlimposHub.Infrastructure.csproj src/OlimposHub.Infrastructure/
COPY src/OlimposHub.Worker/OlimposHub.Worker.csproj src/OlimposHub.Worker/
RUN dotnet restore src/OlimposHub.Worker/OlimposHub.Worker.csproj
COPY src/ src/
RUN dotnet publish src/OlimposHub.Worker/OlimposHub.Worker.csproj -c Release -o /app --no-restore

# Só o runtime do .NET (sem ASP.NET): imagem menor.
FROM mcr.microsoft.com/dotnet/runtime:10.0
WORKDIR /app
COPY --from=build /app .
# Mesma pasta de chaves da Web (volume compartilhado): é com ela que o Worker abre os cabeçalhos criptografados.
RUN mkdir -p /app/keys && chown app:app /app/keys
USER app
ENV DataProtection__KeysPath=/app/keys
ENTRYPOINT ["dotnet", "OlimposHub.Worker.dll"]
