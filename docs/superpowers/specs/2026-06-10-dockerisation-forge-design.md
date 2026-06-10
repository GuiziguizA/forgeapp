# Design — Dockerisation Forge (dev tout-en-un)

**Date :** 2026-06-10
**Objectif :** un seul `docker compose up` démarre la stack complète (MariaDB + API .NET + front Angular) en local.

## Décisions cadrantes (validées)

1. **Cible** : environnement de dev tout-en-un (pas d'images de prod optimisées pour l'instant).
2. **CLI `claude`** : embarqué dans l'image de l'API (l'API le lance en sous-processus pour le chat/spec).
3. **Front** : build statique servi par nginx, qui reverse-proxy `/api` vers l'API.

## Architecture cible

```
navigateur (http://localhost:8080)
        │
        ▼
web  (nginx:alpine)
  • sert le build Angular de production (dist/forge-web/browser)
  • proxy /api/  ───────────►  api (.NET 8 + Node + claude-code)
  • proxy_buffering off sur /api/  (streaming SSE /messages/stream)
                                        │
                                        ▼
                              mariadb:3306 (réseau interne docker)

Ports hôte : web 8080 · api 5170 (Swagger/debug) · mariadb 13306
```

Le navigateur ne dialogue qu'avec **une seule origine** (`localhost:8080`) → pas de CORS sur le
chemin dockerisé. Le CORS `localhost:4200` existant reste pour le dev hors-Docker.

## Service `api`

Fichier : `src/Forge.Api/Dockerfile` (multi-stage).

- **Stage build** : `mcr.microsoft.com/dotnet/sdk:8.0` → `dotnet restore` + `dotnet publish` de
  `Forge.Api` (entraîne Domain / Application / Infrastructure).
- **Stage runtime** : `mcr.microsoft.com/dotnet/aspnet:8.0` + **Node 20** (nodesource) +
  `npm install -g @anthropic-ai/claude-code`.
- **Contexte de build = racine du repo** (`context: .`) : `Forge.Api.csproj` embarque
  `agents/**/*.md` et référence les autres projets. → impose un **`.dockerignore` racine**
  (exclut `node_modules`, `.claude/worktrees`, `bin`, `obj`, `dist`, `.git`).
- **Variables d'environnement** (compose) :
  - `ASPNETCORE_ENVIRONMENT=Development` (active Swagger)
  - `ConnectionStrings__MariaDb=Server=mariadb;Port=3306;Database=forge;User=forge;Password=forge;TreatTinyAsBoolean=true`
  - `Claude__BinaryPath=claude` (écrase le chemin Windows hardcodé d'`appsettings.Development.json`)
  - `CLAUDE_CONFIG_DIR=/claude-config` — auth via l'**abonnement Claude** (OAuth)
- **Auth Claude (mode abonnement, retenu)** : le `.credentials.json` du client claude de l'hôte est
  monté en lecture seule dans `/claude-config` (chemin via `CLAUDE_CREDENTIALS_FILE` dans `.env`).
  Pas d'`ANTHROPIC_API_KEY` (sinon le CLI bascule en mode API facturé). Le mode API reste possible en option.
- `depends_on: mariadb (condition: service_healthy)`, écoute sur `8080` (défaut .NET 8).

## Service `web`

Fichiers : `src/forge-web/Dockerfile` (multi-stage) + `src/forge-web/nginx.conf`.

- **Stage build** : `node:20-bookworm-slim` (glibc — évite les soucis de binaires natifs présents
  dans `node_modules`) → `npm ci` + `npm run build` (configuration production).
- **Stage runtime** : `nginx:alpine` sert `dist/forge-web/browser`. La conf nginx assure :
  - fallback SPA : `try_files $uri $uri/ /index.html`
  - proxy : `location /api/ { proxy_pass http://api:8080; }`
  - **SSE** : `proxy_buffering off;` + `proxy_read_timeout` long sur `/api/`.

## Modifications de code (validées)

### 1. Migrations EF au démarrage — `src/Forge.Api/Program.cs`

La base est vide au premier `up` et rien n'applique les 4 migrations existantes.
→ Appliquer `Database.Migrate()` au boot (scope de service après `app.Build()`).

### 2. URL d'API relative en production — front Angular

`API_BASE_URL` est figé sur `http://localhost:5170` dans `app.config.ts`. Pour passer par le proxy
nginx il faut une base relative (`''`) **sans casser le dev `ng serve`**.
→ Introduire les `environments` Angular :
- `src/environments/environment.ts` → `{ apiBaseUrl: 'http://localhost:5170' }` (dev)
- `src/environments/environment.production.ts` → `{ apiBaseUrl: '' }` (prod / docker)
- `angular.json` : `fileReplacements` en configuration `production`
- `app.config.ts` : `useValue: environment.apiBaseUrl`

`ng serve` (dev) reste inchangé ; `ng build` (production, configuration par défaut) devient relatif.
Les tests fournissent déjà leur propre `API_BASE_URL` → non impactés.

## Fichiers créés / modifiés

| Action | Fichier |
|--------|---------|
| Créer | `src/Forge.Api/Dockerfile` |
| Créer | `.dockerignore` (racine) |
| Créer | `src/forge-web/Dockerfile` |
| Créer | `src/forge-web/nginx.conf` |
| Créer | `src/forge-web/.dockerignore` |
| Créer | `.env.example` |
| Créer | `src/forge-web/src/environments/environment.ts` |
| Créer | `src/forge-web/src/environments/environment.production.ts` |
| Modifier | `docker-compose.yml` (services `api` + `web`, réseau, depends_on) |
| Modifier | `src/Forge.Api/Program.cs` (migration au boot) |
| Modifier | `src/forge-web/src/app/app.config.ts` |
| Modifier | `src/forge-web/angular.json` (fileReplacements) |

## Secrets

`.env` (non versionné, ignoré par git) fournit `CLAUDE_CREDENTIALS_FILE` (chemin du `.credentials.json`
du client claude de l'hôte). Un `.env.example` documente les deux modes (abonnement OAuth / clé API).
Le `.credentials.json` (token OAuth) est monté en lecture seule, jamais copié dans l'image ni versionné.
Les mots de passe MariaDB restent triviaux (`forge`/`forge`) — acceptable en dev local uniquement.

## Authentification Claude — VALIDÉE au runtime (2026-06-10)

**Mode retenu : abonnement Claude (OAuth).** Le `.credentials.json` du client claude de l'hôte est
monté en lecture seule dans `CLAUDE_CONFIG_DIR=/claude-config` ; `ANTHROPIC_API_KEY` est volontairement
absente. Testé via le chemin applicatif complet (front → proxy nginx → API → `ClaudeProcessRunner` →
abonnement) : claude produit ses réponses / propositions JSON-ops. Le whitelisting d'env de
`ClaudeProcessRunner` transmet `CLAUDE_CONFIG_DIR` et `HOME` (présents dans `AllowedEnvVars`).

Pré-requis côté utilisateur (hors dockerisation) :

1. **Être connecté au client claude sur l'hôte** (`claude login`) → le `.credentials.json` existe.
2. **Renseigner `CLAUDE_CREDENTIALS_FILE`** dans `.env` (chemin absolu du `.credentials.json`).
   Docker Compose ne lit que `.env`. Recréer le conteneur après modification : `docker compose up -d`.

Limites connues :
- Montage en **lecture seule** : si l'access token expire, le conteneur ne le rafraîchit pas lui-même.
  Utiliser claude sur l'hôte (qui rafraîchit le fichier) puis `docker compose up -d` au besoin.
- Le mode **clé API** (`ANTHROPIC_API_KEY`) reste disponible en alternative (cf `.env.example`), mais
  exige un solde de crédit suffisant (sinon `Credit balance is too low`).

## Critères de succès

- `docker compose up --build` démarre les 3 services sans erreur.
- `http://localhost:8080` affiche l'app Angular.
- La création d'une session et un appel API (`/api/sessions`) fonctionnent (DB migrée).
- `http://localhost:5170/swagger` accessible.
- Une exécution Claude (chat/spec) aboutit, OU le risque ci-dessus est documenté comme suivi.
