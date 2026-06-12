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

# Conserver les .deb téléchargés pour que les cache mounts apt soient effectifs
# (les images Debian purgent le cache apt par défaut via docker-clean).
RUN rm -f /etc/apt/apt.conf.d/docker-clean \
    && echo 'Binary::apt::APT::Keep-Downloaded-Packages "true";' > /etc/apt/apt.conf.d/keep-cache

# Node 20 (le CLI claude est lancé en sous-processus par l'API).
# Cache mounts BuildKit : les paquets apt téléchargés sont réutilisés à chaque rebuild
# de ce layer (au lieu d'être re-téléchargés ~330s). Les listes apt restent dans le mount,
# donc l'image finale reste slim sans rm manuel.
RUN --mount=type=cache,target=/var/cache/apt,sharing=locked \
    --mount=type=cache,target=/var/lib/apt/lists,sharing=locked \
    apt-get update \
    && apt-get install -y --no-install-recommends curl ca-certificates gnupg \
    && curl -fsSL https://deb.nodesource.com/setup_20.x | bash - \
    && apt-get install -y --no-install-recommends nodejs \
    && apt-get purge -y gnupg

# CLI Claude — layer séparé (ne se reconstruit pas quand seul Node change) avec
# cache du téléchargement npm.
RUN --mount=type=cache,target=/root/.npm \
    npm install -g --no-audit --no-fund @anthropic-ai/claude-code

COPY --from=build /app/publish ./

ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "Forge.Api.dll"]
