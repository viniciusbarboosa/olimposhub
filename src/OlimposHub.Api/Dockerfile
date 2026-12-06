# Imagem da API de ingestão do Argos. Build a partir da RAIZ do repositório:
#   docker build -f src/OlimposHub.Api/Dockerfile -t olimposhub-api .

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/OlimposHub.Domain/OlimposHub.Domain.csproj src/OlimposHub.Domain/
COPY src/OlimposHub.Application/OlimposHub.Application.csproj src/OlimposHub.Application/
COPY src/OlimposHub.Infrastructure/OlimposHub.Infrastructure.csproj src/OlimposHub.Infrastructure/
COPY src/OlimposHub.Api/OlimposHub.Api.csproj src/OlimposHub.Api/
RUN dotnet restore src/OlimposHub.Api/OlimposHub.Api.csproj
COPY src/ src/
RUN dotnet publish src/OlimposHub.Api/OlimposHub.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
USER app
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "OlimposHub.Api.dll"]
