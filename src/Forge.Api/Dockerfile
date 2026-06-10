# syntax=docker/dockerfile:1

# ---- Build stage ----
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Fichiers de gestion centralisée des packages (restore reproductible + cache de layer)
COPY Directory.Build.props Directory.Packages.props nuget.config Forge.sln ./
COPY src/Forge.Domain/Forge.Domain.csproj src/Forge.Domain/
COPY src/Forge.Application/Forge.Application.csproj src/Forge.Application/
COPY src/Forge.Infrastructure/Forge.Infrastructure.csproj src/Forge.Infrastructure/
COPY src/Forge.Api/Forge.Api.csproj src/Forge.Api/
RUN dotnet restore src/Forge.Api/Forge.Api.csproj

# Code source + profils d'agents (référencés par Forge.Api.csproj)
COPY src/ src/
COPY agents/ agents/
RUN dotnet publish src/Forge.Api/Forge.Api.csproj -c Release -o /app/publish

# ---- Runtime stage ----
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app

# Node 20 + CLI claude (lancé en sous-processus par l'API)
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl ca-certificates gnupg \
    && curl -fsSL https://deb.nodesource.com/setup_20.x | bash - \
    && apt-get install -y --no-install-recommends nodejs \
    && npm install -g @anthropic-ai/claude-code \
    && apt-get purge -y gnupg \
    && apt-get clean \
    && rm -rf /var/lib/apt/lists/*

COPY --from=build /app/publish ./

ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "Forge.Api.dll"]
