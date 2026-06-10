# Dockerisation Forge — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Permettre un `docker compose up --build` qui démarre la stack Forge complète en local (MariaDB + API .NET 8 avec CLI `claude` embarqué + front Angular servi par nginx).

**Architecture:** 3 services orchestrés par `docker-compose.yml`. Le front (nginx) sert le build Angular statique et reverse-proxy `/api` vers l'API .NET ; l'API parle à MariaDB sur le réseau interne. Le navigateur ne voit qu'une seule origine (`localhost:8080`), donc pas de CORS.

**Tech Stack:** .NET 8 (ASP.NET Core, EF Core + Pomelo/MySQL), Angular 19.2, nginx, Node 20 + `@anthropic-ai/claude-code`, MariaDB 11, Docker Compose.

**Note sur le "test" en infra :** la majorité des tâches produit de la configuration (Dockerfile, nginx, compose) non testable unitairement. Le "verify" de ces tâches est donc concret : build d'image, `compose config`, démarrage et `curl`. Les 2 tâches de code (.NET / Angular) restent vérifiées par build + suite de tests existante.

---

### Task 1: Hygiène du contexte de build

**Files:**
- Modify: `.gitignore`
- Create: `.dockerignore`
- Create: `.env.example`

- [ ] **Step 1: Ajouter `.env` au `.gitignore`**

Ajouter à la fin de `.gitignore` :

```gitignore

# Secrets d'environnement (docker compose)
.env
```

- [ ] **Step 2: Créer le `.dockerignore` racine**

Sert au build de l'image API (contexte = racine du repo). Exclut tout ce qui est lourd/inutile ou propre à l'hôte.

```gitignore
# Artefacts .NET
**/bin/
**/obj/

# Node / Angular
**/node_modules/
**/dist/
**/.angular/

# Worktrees Claude (copies complètes du repo — à ne jamais envoyer au daemon)
.claude/

# Git & IDE
.git/
.vs/
.vscode/

# Docs & plans
docs/

# Secrets
.env
```

- [ ] **Step 3: Créer `.env.example`**

```dotenv
# Clé API Anthropic utilisée par le CLI `claude` embarqué dans l'image de l'API.
# Copier ce fichier en `.env` et renseigner la valeur réelle avant `docker compose up`.
ANTHROPIC_API_KEY=sk-ant-xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx
```

- [ ] **Step 4: Vérifier que `.env` est bien ignoré**

Run: `git check-ignore .env`
Expected: la commande affiche `.env` (donc il est ignoré).

- [ ] **Step 5: Commit**

```bash
git add .gitignore .dockerignore .env.example
git commit -m "chore(docker): .dockerignore, .env.example et ignore .env" -m "Co-Authored-By: Claude Opus 4.8 (1M context) <noreply@anthropic.com>"
```

---

### Task 2: Migration EF appliquée au démarrage

**Files:**
- Modify: `src/Forge.Api/Program.cs`

**Contexte :** aucune migration n'est appliquée au boot ; la base est vide au premier `up`. Les tests d'intégration (`ForgeWebApplicationFactory`) tournent en environnement `"Test"` avec SQLite + `EnsureCreated()` — il faut donc **exclure l'environnement Test** du `Migrate()`, sinon il tenterait d'appliquer des migrations MySQL sur SQLite.

- [ ] **Step 1: Ajouter le `using` EF Core**

En tête de `src/Forge.Api/Program.cs`, après les `using` existants (`using Forge.Infrastructure;`), ajouter :

```csharp
using Forge.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
```

- [ ] **Step 2: Appliquer les migrations après `app.Build()`**

Juste après la ligne `var app = builder.Build();` (et avant `if (app.Environment.IsDevelopment())`), insérer :

```csharp
// Applique les migrations EF au démarrage. Exclu en environnement "Test"
// (les tests d'intégration utilisent SQLite + EnsureCreated via ForgeWebApplicationFactory).
if (!app.Environment.IsEnvironment("Test"))
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<ForgeDbContext>();
    db.Database.Migrate();
}
```

- [ ] **Step 3: Vérifier la compilation**

Run: `dotnet build src/Forge.Api/Forge.Api.csproj`
Expected: `Build succeeded`, 0 erreur.

- [ ] **Step 4: Vérifier que les tests d'intégration passent toujours**

Run: `dotnet test tests/Forge.Api.Tests/Forge.Api.Tests.csproj`
Expected: tous les tests passent (le `Migrate()` est bien court-circuité en environnement `Test`).

- [ ] **Step 5: Commit**

```bash
git add src/Forge.Api/Program.cs
git commit -m "feat(api): applique les migrations EF au démarrage (hors Test)" -m "Co-Authored-By: Claude Opus 4.8 (1M context) <noreply@anthropic.com>"
```

---

### Task 3: URL d'API relative en production (front Angular)

**Files:**
- Create: `src/forge-web/src/environments/environment.ts`
- Create: `src/forge-web/src/environments/environment.production.ts`
- Modify: `src/forge-web/src/app/app.config.ts`
- Modify: `src/forge-web/angular.json`

**Contexte :** `API_BASE_URL` est figé sur `http://localhost:5170`. En conteneur, le front doit appeler `/api` en relatif (proxané par nginx). On externalise la base via les `environments` Angular pour que `ng serve` (dev) reste sur `localhost:5170` et que `ng build` (production) bascule en relatif.

- [ ] **Step 1: Créer `environment.ts` (dev)**

Fichier `src/forge-web/src/environments/environment.ts` :

```typescript
export const environment = {
  apiBaseUrl: 'http://localhost:5170',
};
```

- [ ] **Step 2: Créer `environment.production.ts` (prod / docker)**

Fichier `src/forge-web/src/environments/environment.production.ts` :

```typescript
export const environment = {
  apiBaseUrl: '',
};
```

- [ ] **Step 3: Brancher `app.config.ts` sur l'environnement**

Dans `src/forge-web/src/app/app.config.ts`, ajouter l'import en tête :

```typescript
import { environment } from '../environments/environment';
```

et remplacer la ligne :

```typescript
    { provide: API_BASE_URL, useValue: 'http://localhost:5170' },
```

par :

```typescript
    { provide: API_BASE_URL, useValue: environment.apiBaseUrl },
```

- [ ] **Step 4: Ajouter le `fileReplacements` en configuration production**

Dans `src/forge-web/angular.json`, sous `projects > forge-web > architect > build > configurations > production`, ajouter la clé `fileReplacements` (à côté de `budgets` et `outputHashing`) :

```json
            "production": {
              "budgets": [
                {
                  "type": "initial",
                  "maximumWarning": "500kB",
                  "maximumError": "1MB"
                },
                {
                  "type": "anyComponentStyle",
                  "maximumWarning": "4kB",
                  "maximumError": "8kB"
                }
              ],
              "outputHashing": "all",
              "fileReplacements": [
                {
                  "replace": "src/environments/environment.ts",
                  "with": "src/environments/environment.production.ts"
                }
              ]
            },
```

- [ ] **Step 5: Vérifier le build de production**

Run: `cd src/forge-web && npm run build`
Expected: build réussit, sortie dans `dist/forge-web/browser`.

- [ ] **Step 6: Vérifier que la base relative est bien appliquée**

Run (PowerShell, depuis `src/forge-web`): `Select-String -Path dist/forge-web/browser/*.js -Pattern "localhost:5170" -Quiet`
Expected: `False` (aucune occurrence de `localhost:5170` dans le bundle de prod).

- [ ] **Step 7: Commit**

```bash
git add src/forge-web/src/environments src/forge-web/src/app/app.config.ts src/forge-web/angular.json
git commit -m "feat(web): base d'API relative en production via environments Angular" -m "Co-Authored-By: Claude Opus 4.8 (1M context) <noreply@anthropic.com>"
```

---

### Task 4: Dockerfile de l'API (.NET + Node + claude-code)

**Files:**
- Create: `src/Forge.Api/Dockerfile`

**Contexte :** packages gérés en central (`Directory.Packages.props`) → ces fichiers doivent être copiés avant `dotnet restore`. Le projet embarque `agents/**/*.md` (présent : `agents/spec.md`) → copier `agents/`. Le contexte de build est la **racine du repo**.

- [ ] **Step 1: Créer `src/Forge.Api/Dockerfile`**

```dockerfile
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
```

- [ ] **Step 2: Builder l'image (contexte = racine)**

Run: `docker build -f src/Forge.Api/Dockerfile -t forge-api .`
Expected: build réussit jusqu'à `naming to docker.io/library/forge-api`.

- [ ] **Step 3: Vérifier que `claude` est présent dans l'image**

Run: `docker run --rm --entrypoint claude forge-api --version`
Expected: affiche un numéro de version (ex. `1.x.x (Claude Code)`), code de sortie 0.

- [ ] **Step 4: Commit**

```bash
git add src/Forge.Api/Dockerfile
git commit -m "feat(docker): Dockerfile API .NET 8 avec CLI claude embarqué" -m "Co-Authored-By: Claude Opus 4.8 (1M context) <noreply@anthropic.com>"
```

---

### Task 5: Dockerfile + nginx du front

**Files:**
- Create: `src/forge-web/.dockerignore`
- Create: `src/forge-web/nginx.conf`
- Create: `src/forge-web/Dockerfile`

- [ ] **Step 1: Créer `src/forge-web/.dockerignore`**

```gitignore
node_modules
dist
.angular
.git
```

- [ ] **Step 2: Créer `src/forge-web/nginx.conf`**

```nginx
server {
    listen 80;
    server_name _;

    root /usr/share/nginx/html;
    index index.html;

    # Reverse proxy vers l'API (.NET) sur le réseau interne docker
    location /api/ {
        proxy_pass http://api:8080;
        proxy_http_version 1.1;
        proxy_set_header Host $host;
        proxy_set_header X-Real-IP $remote_addr;
        proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto $scheme;

        # Streaming SSE (/api/sessions/{id}/messages/stream) : pas de buffering
        proxy_buffering off;
        proxy_cache off;
        proxy_read_timeout 3600s;
    }

    # Fallback SPA Angular
    location / {
        try_files $uri $uri/ /index.html;
    }
}
```

- [ ] **Step 3: Créer `src/forge-web/Dockerfile`**

```dockerfile
# syntax=docker/dockerfile:1

# ---- Build stage ----
FROM node:20-bookworm-slim AS build
WORKDIR /app
COPY package.json package-lock.json ./
RUN npm ci
COPY . .
RUN npm run build

# ---- Runtime stage ----
FROM nginx:alpine AS runtime
COPY nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=build /app/dist/forge-web/browser /usr/share/nginx/html
EXPOSE 80
```

- [ ] **Step 4: Builder l'image (contexte = src/forge-web)**

Run: `docker build -f src/forge-web/Dockerfile -t forge-web src/forge-web`
Expected: build réussit (npm ci + ng build + image nginx).

- [ ] **Step 5: Vérifier que nginx sert bien l'index**

Run: `docker run --rm -d -p 8081:80 --name forge-web-test forge-web; Start-Sleep 2; (Invoke-WebRequest http://localhost:8081/ -UseBasicParsing).StatusCode; docker stop forge-web-test`
Expected: `200`.

- [ ] **Step 6: Commit**

```bash
git add src/forge-web/Dockerfile src/forge-web/nginx.conf src/forge-web/.dockerignore
git commit -m "feat(docker): Dockerfile front Angular servi par nginx + proxy /api" -m "Co-Authored-By: Claude Opus 4.8 (1M context) <noreply@anthropic.com>"
```

---

### Task 6: Orchestration docker-compose

**Files:**
- Modify: `docker-compose.yml`

- [ ] **Step 1: Remplacer le contenu de `docker-compose.yml`**

On conserve le service `mariadb` existant à l'identique et on ajoute `api` + `web`.

```yaml
services:
  mariadb:
    image: mariadb:11
    container_name: forge-mariadb
    restart: unless-stopped
    environment:
      MARIADB_ROOT_PASSWORD: forge
      MARIADB_DATABASE: forge
      MARIADB_USER: forge
      MARIADB_PASSWORD: forge
    ports:
      - "13306:3306"
    volumes:
      - forge-mariadb-data:/var/lib/mysql
    healthcheck:
      test: ["CMD", "healthcheck.sh", "--connect", "--innodb_initialized"]
      interval: 5s
      timeout: 5s
      retries: 20

  api:
    build:
      context: .
      dockerfile: src/Forge.Api/Dockerfile
    container_name: forge-api
    restart: unless-stopped
    depends_on:
      mariadb:
        condition: service_healthy
    environment:
      ASPNETCORE_ENVIRONMENT: Development
      ASPNETCORE_HTTP_PORTS: "8080"
      ConnectionStrings__MariaDb: "Server=mariadb;Port=3306;Database=forge;User=forge;Password=forge;TreatTinyAsBoolean=true"
      Claude__BinaryPath: "claude"
      ANTHROPIC_API_KEY: "${ANTHROPIC_API_KEY:-}"
    ports:
      - "5170:8080"

  web:
    build:
      context: src/forge-web
      dockerfile: Dockerfile
    container_name: forge-web
    restart: unless-stopped
    depends_on:
      - api
    ports:
      - "8080:80"

volumes:
  forge-mariadb-data:
```

- [ ] **Step 2: Valider la syntaxe du compose**

Run: `docker compose config`
Expected: affiche la configuration résolue, aucune erreur. `ANTHROPIC_API_KEY` peut être vide si `.env` absent — c'est attendu à ce stade.

- [ ] **Step 3: Préparer le `.env`**

Run (si pas déjà fait): `Copy-Item .env.example .env` puis renseigner `ANTHROPIC_API_KEY` avec une vraie clé.
Expected: fichier `.env` présent avec la clé.

- [ ] **Step 4: Démarrer la stack**

Run: `docker compose up --build -d`
Expected: les 3 conteneurs démarrent ; `docker compose ps` montre `mariadb` (healthy), `api`, `web` en état `running`.

- [ ] **Step 5: Vérifier l'API (migrations appliquées + Swagger)**

Run: `docker compose logs api | Select-String "Now listening|Applying migration|Migrating"`
Expected: l'API écoute sur `:8080` sans exception EF.
Run: `(Invoke-WebRequest http://localhost:5170/swagger/index.html -UseBasicParsing).StatusCode`
Expected: `200`.

- [ ] **Step 6: Vérifier le front + le proxy API**

Run: `(Invoke-WebRequest http://localhost:8080/ -UseBasicParsing).StatusCode`
Expected: `200` (app Angular).
Run: `(Invoke-WebRequest http://localhost:8080/api/sessions -UseBasicParsing).StatusCode`
Expected: `200` (proxané vers l'API ; liste de sessions, éventuellement vide).

- [ ] **Step 7: Commit**

```bash
git add docker-compose.yml
git commit -m "feat(docker): orchestration compose api + web + mariadb" -m "Co-Authored-By: Claude Opus 4.8 (1M context) <noreply@anthropic.com>"
```

---

### Task 7: Validation E2E et risque claude headless

**Files:** aucun (validation manuelle) — sauf ajustement éventuel si le risque se concrétise.

- [ ] **Step 1: Scénario fonctionnel via l'UI**

Ouvrir `http://localhost:8080`, créer une session, ouvrir son détail.
Expected: l'app charge, la création de session réussit (persistée en base → migrations OK), pas d'erreur réseau dans la console (origine unique, pas de CORS).

- [ ] **Step 2: Exécuter une interaction Claude (le risque connu)**

Envoyer un message dans une session pour déclencher le sous-processus `claude`.
Expected (cas nominal) : une réponse / proposition de spec arrive (streaming SSE non bufferisé).

- [ ] **Step 3: Diagnostiquer si Claude échoue**

Si l'étape 2 échoue, inspecter : `docker compose logs api | Select-String "ClaudeRunner|claude"`.
Causes probables et remèdes :
- Auth manquante → vérifier que `ANTHROPIC_API_KEY` est bien transmise : `docker compose exec api printenv ANTHROPIC_API_KEY`.
- Onboarding/config initial requis par le CLI → définir un `CLAUDE_CONFIG_DIR` inscriptible et/ou monter un volume de config claude. Si nécessaire, ajouter au service `api` du compose :

```yaml
    environment:
      # ... (existant)
      CLAUDE_CONFIG_DIR: "/home/app/.claude"
    volumes:
      - forge-claude-config:/home/app/.claude
```

et déclarer le volume `forge-claude-config:` sous `volumes:`. Documenter le remède retenu.

- [ ] **Step 4: Consigner le résultat**

Mettre à jour la section "Risque connu" du design (`docs/superpowers/specs/2026-06-10-dockerisation-forge-design.md`) avec le comportement observé et le remède appliqué, puis commit si modifié.

---

## Récapitulatif de l'ordre d'exécution

1. Hygiène repo (.dockerignore, .env)
2. Migration EF au boot (code .NET)
3. Base d'API relative (code Angular)
4. Dockerfile API
5. Dockerfile + nginx front
6. docker-compose (assemblage + 1er démarrage)
7. Validation E2E + traitement du risque claude
