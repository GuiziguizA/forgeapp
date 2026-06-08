# ARCHITECTURE — Forge

**Version** : 1.0  
**Date** : 2026-06-06  
**Statut** : Gate humain — en attente de validation avant /forge:build  
**Source de vérité** : `.forge/spec/SPEC.md` (15 critères CA1–CA15)

---

## 1. Vue d'ensemble

Forge est une application web mono-utilisateur qui pilote le pipeline `/forge:spec` depuis un navigateur. Le backend C# (.NET 8) orchestre les sessions de spécification, persiste les artefacts dans MariaDB, délègue la génération de texte au binaire `claude` CLI via `Process.Start`, et exporte les specs validées vers Jira via un serveur MCP. Le frontend Angular v20 consomme une API REST + un flux SSE pour afficher les tokens en temps réel.

```
 ┌─────────────────────────────────────────────────────────────────────┐
 │                        NAVIGATEUR (Angular v20)                     │
 │  SessionListPage  │  SessionPage  │  VersionsPage  │  ExportPage    │
 │        ↕ REST            ↕ REST + SSE         ↕ REST               │
 └─────────────────────────┬───────────────────────────────────────────┘
                           │ HTTP/1.1
 ┌─────────────────────────▼───────────────────────────────────────────┐
 │                    Forge.Api  (.NET 8, ASP.NET Core)                │
 │   SessionsController  │  MessagesController  │  ExportController    │
 │              ↕ MediatR (CQRS)                                       │
 │   ┌───────────────────────────────────────────────────────────┐     │
 │   │              Forge.Application                            │     │
 │   │  Commands : CreateSession / SendMessage / SaveSpecVersion  │     │
 │   │             ValidateSession / ArchiveSession / ExportJira  │     │
 │   │  Queries  : ListSessions / GetSession / ListSpecVersions  │     │
 │   │  Handlers : IClaudeRunner, IJiraMcpClient abstraits        │     │
 │   └──────────────┬──────────────────────────┬─────────────────┘     │
 │                  │                          │                        │
 │   ┌──────────────▼──────┐   ┌──────────────▼──────────────────┐    │
 │   │  Forge.Domain        │   │  Forge.Infrastructure           │    │
 │   │  Session, Message    │   │  EF Core + Pomelo (MariaDB)     │    │
 │   │  SpecVersion         │   │  ClaudeProcessRunner            │    │
 │   │  JiraExport          │   │  JiraMcpClient (stdio/HTTP MCP) │    │
 │   │  Enums, règles RG*   │   │  Repositories                   │    │
 │   └──────────────────────┘   └─────────────────────────────────┘    │
 └─────────────────────────────────────────────────────────────────────┘
         │ Process.Start (stdin/stdout)          │ MCP protocol
 ┌───────▼──────────────┐              ┌─────────▼──────────────────┐
 │  claude CLI (binaire) │              │  Serveur MCP Jira          │
 │  (héritage PATH user) │              │  (Atlassian Rovo ou équiv) │
 └───────────────────────┘              └────────────────────────────┘
         │ stdout streaming
 ┌───────▼──────────────┐
 │  MariaDB              │
 │  (Sessions, Messages, │
 │   SpecVersions,       │
 │   JiraExports)        │
 └───────────────────────┘
```

---

## 2. Découpage en couches

### 2.1 Forge.Domain
**Rôle** : entités métier pures, règles invariantes (RG1–RG9), value objects, énumérations.  
**Ce qu'il ne fait pas** : aucune dépendance EF Core, aucun accès I/O, pas de MediatR.  
**Entrées** : aucune (couche la plus interne).  
**Sorties** : entités et exceptions de domaine consommées par Application.

Entités : `Session`, `Message`, `SpecVersion`, `JiraExport`.  
Value objects : `SessionStatus` (draft/validated/archived), `MessageRole` (user/assistant).  
Règles encodées : transition d'état (RG2), append-only messages (RG4), numérotation versions (RG3).

### 2.2 Forge.Application
**Rôle** : cas d'usage CQRS via MediatR. Orchestre domaine + abstractions d'infrastructure.  
**Ce qu'il ne fait pas** : n'accède pas directement à la base, ne lance pas de process OS, ne connaît pas Angular.  
**Entrées** : Commands et Queries reçus via MediatR depuis Api.  
**Sorties** : DTOs de réponse, stream `IAsyncEnumerable<string>` pour le streaming Claude.

Interfaces définies ici (inversion de dépendance) :
- `ISessionRepository`, `IMessageRepository`, `ISpecVersionRepository`, `IJiraExportRepository`
- `IClaudeRunner` : abstraction du process `claude` — retourne `IAsyncEnumerable<string>`
- `IJiraMcpClient` : abstraction du serveur MCP Jira

### 2.3 Forge.Infrastructure
**Rôle** : implémentations concrètes des abstractions d'Application.  
**Ce qu'il ne fait pas** : aucune logique métier, aucun handler MediatR.  
**Entrées** : appels depuis Application via interfaces.  
**Sorties** : données persistées, tokens Claude lus de stdout, appels MCP Jira.

Composants :
- `ForgeDbContext` (EF Core 8, Pomelo)
- `ClaudeProcessRunner` : `Process.Start` + lecture stdout asynchrone
- `JiraMcpClient` : communication avec serveur MCP (stdio ou HTTP selon ADR-007)
- Repositories EF : `SessionRepository`, `MessageRepository`, `SpecVersionRepository`, `JiraExportRepository`
- Migrations EF versionnées

### 2.4 Forge.Api
**Rôle** : surface HTTP — controllers ASP.NET Core, middleware, SSE endpoint, configuration DI.  
**Ce qu'il ne fait pas** : aucune logique métier, ne touche pas aux repositories directement.  
**Entrées** : requêtes HTTP depuis Angular.  
**Sorties** : réponses JSON, flux SSE `text/event-stream`.

Controllers :
- `SessionsController` : CRUD sessions, transitions d'état
- `MessagesController` : envoi message + SSE streaming
- `SpecVersionsController` : sauvegarde et liste des versions
- `ExportController` : déclenchement export Jira

### 2.5 Angular Web (Forge.Web)
**Rôle** : SPA Angular v20+ consommant l'API REST et le flux SSE.  
**Ce qu'il ne fait pas** : aucune logique métier, ne parle pas directement à MariaDB ni au CLI claude.  
**Entrées** : actions utilisateur, événements SSE.  
**Sorties** : requêtes HTTP vers Forge.Api.

Structure feature modules (standalone components) :
- `sessions/` : liste sessions, création
- `conversation/` : fil de messages, streaming tokens, actions état
- `spec-versions/` : liste et lecture versions
- `export/` : déclenchement et feedback export Jira
- `shared/` : composants génériques, pipes, services HTTP

---

## 3. Composants détaillés

### 3.1 ClaudeProcessRunner (Infrastructure)

**Rôle** : exécute le binaire `claude` via `System.Diagnostics.Process`, écrit le prompt sur stdin, lit stdout ligne par ligne en streaming, expose `IAsyncEnumerable<string>`.

**Dépendances** : `IClaudeRunner` (Application), `ILogger`, `IOptionsMonitor<ClaudeOptions>`.  
**Entrées** : prompt textuel (string), contexte de session (system prompt optionnel), CancellationToken.  
**Sorties** : flux de tokens (string), exception `ClaudeException` sur exit code non-zéro.

**Sécurité** : le prompt est passé via stdin uniquement — jamais en argument CLI. Le working directory est figé à un répertoire contrôlé (voir ADR-005). Les variables d'environnement du process enfant sont construites explicitement (liste blanche — pas d'héritage complet).

**Logs structurés sur cette frontière** :
- `ClaudeRunner.Start` : { SessionId, PromptLength, WorkingDirectory }
- `ClaudeRunner.FirstToken` : { SessionId, LatencyMs }
- `ClaudeRunner.Complete` : { SessionId, TokenCount, DurationMs, ExitCode }
- `ClaudeRunner.Error` : { SessionId, ExitCode, StderrSnippet }

### 3.2 JiraMcpClient (Infrastructure)

**Rôle** : parle au serveur MCP Jira pour créer/mettre à jour l'Epic et les tâches enfants. Implémente l'idempotence via la table `JiraExport`.

**Dépendances** : `IJiraMcpClient` (Application), `ILogger`, `IOptionsMonitor<JiraOptions>`.  
**Entrées** : `SpecVersion` courante, `JiraProjectKey`, liste des `JiraExport` existants.  
**Sorties** : liste de `JiraExport` (créés ou mis à jour), exception `JiraMcpException` sur erreur.

**Logs structurés sur cette frontière** :
- `JiraMcp.ExportStart` : { SessionId, ProjectKey, CaCount, ExistingMappings }
- `JiraMcp.EpicUpsert` : { EpicKey, Operation (create|update) }
- `JiraMcp.TaskUpsert` : { TaskKey, CaIndex, Operation (create|update) }
- `JiraMcp.ExportComplete` : { SessionId, Created, Updated, DurationMs }
- `JiraMcp.Error` : { SessionId, Step, ErrorMessage }

### 3.3 SSE Endpoint (Api)

**Rôle** : endpoint `GET /api/sessions/{id}/messages/stream` qui consomme le `IAsyncEnumerable<string>` de `IClaudeRunner` et l'envoie au client Angular via Server-Sent Events.

**Protocol** : `Content-Type: text/event-stream`, `Cache-Control: no-cache`, `Connection: keep-alive`.  
**Événements SSE** : `data: <token>\n\n` pendant le stream, `event: complete data: <messageId>\n\n` à la fin, `event: error data: <message>\n\n` sur erreur.

### 3.4 ForgeDbContext (Infrastructure)

EF Core 8 + Pomelo. Migrations versionnées dans `Forge.Infrastructure/Migrations/`.  
Conventions : snake_case pour les noms de colonnes (compatible MariaDB), `UpdateDate` géré par `SaveChangesAsync` override, soft-delete via statut (pas de `IsDeleted` — les états couvrent le besoin).

---

## 4. Flux principaux

### Flux A — Création de session + premier message → réponse Claude streamée

```
Angular                  Forge.Api             Application          Infrastructure
  │                          │                     │                     │
  ├─POST /api/sessions───────►│                     │                     │
  │  { title, context }       ├─CreateSession cmd──►│                     │
  │                           │                     ├─Session.Create()    │
  │                           │                     ├─ISessionRepo.Add────►│ INSERT Session
  │◄─201 { sessionId } ───────┤◄────────────────────┤                     │
  │                           │                     │                     │
  ├─POST /api/sessions/{id}/messages──────────────►│                     │
  │  { content: "..." }       ├─SendMessage cmd────►│                     │
  │                           │                     ├─IMessageRepo.Add────►│ INSERT Message (user)
  │                           │                     │                     │
  │                           │◄────────────────────┤ (messageId retourné)│
  │◄─202 { messageId } ───────┤                     │                     │
  │                           │                     │                     │
  ├─GET /api/sessions/{id}/messages/stream ────────►│                     │
  │  (EventSource ouvert)     ├─StreamResponse──────►│                    │
  │                           │                     ├─IClaudeRunner.Run───►│ Process.Start claude
  │                           │                     │                     │ (prompt via stdin)
  │◄── SSE: data: token1 ─────┤◄────────────────────┤◄──stdout line 1─────┤
  │◄── SSE: data: token2 ─────┤◄────────────────────┤◄──stdout line 2─────┤
  │   ... (streaming) ...     │                     │                     │
  │◄── SSE: event: complete ──┤◄────────────────────┤◄──stdout EOF────────┤
  │                           │                     ├─IMessageRepo.Add────►│ INSERT Message (assistant)
  │                           │                     │  (content complet)  │
```

### Flux B — Sauvegarde d'une nouvelle version de spec

```
Angular                  Forge.Api             Application          Infrastructure
  │                          │                     │                     │
  ├─POST /api/sessions/{id}/spec-versions──────────►│                    │
  │  { content: "# Spec..." } ├─SaveSpecVersion cmd►│                    │
  │                           │                     ├─GET max(version)────►│ SELECT MAX(VersionNumber)
  │                           │                     ├─SpecVersion.Create() │
  │                           │                     ├─ISpecVersionRepo.Add►│ INSERT SpecVersion
  │◄─201 { versionId, number }┤◄────────────────────┤                     │
  │  (< 500ms, hors réseau)   │                     │                     │
```

### Flux C — Validation + export Jira via MCP (idempotent)

```
Angular                  Forge.Api             Application          Infrastructure       Jira MCP
  │                          │                     │                     │                  │
  ├─PATCH /api/sessions/{id}/validate──────────────►│                   │                  │
  │                           ├─ValidateSession cmd►│                    │                  │
  │                           │                     ├─Session.Validate() │                  │
  │                           │                     ├─ISessionRepo.Upd───►│ UPDATE status    │
  │◄─200 { status: validated }┤◄────────────────────┤                     │                  │
  │                           │                     │                     │                  │
  ├─POST /api/sessions/{id}/export─────────────────►│                    │                  │
  │  { projectKey: "PROJ" }   ├─ExportJira cmd──────►│                   │                  │
  │                           │                     ├─Guard: validated?   │                  │
  │                           │                     ├─LoadSpecVersion─────►│ SELECT latest   │
  │                           │                     ├─LoadExistingExports──►│ SELECT JiraExport│
  │                           │                     ├─IJiraMcpClient.Upsert►│ MCP call────────►│
  │                           │                     │                     │ Epic CREATE/UPDATE►│
  │                           │                     │                     │ Tasks UPSERT (N)──►│
  │                           │                     │◄─────────────────────┤◄─EpicKey, TaskKeys│
  │                           │                     ├─SaveJiraExports──────►│ UPSERT JiraExport│
  │◄─200 { epicKey, tasks[] } ┤◄────────────────────┤                     │                  │
```

---

## 5. Modèle de données

### 5.1 Session

| Colonne | Type | Contraintes | Notes |
|---------|------|-------------|-------|
| Id | INT AUTO_INCREMENT | PK | |
| Title | VARCHAR(500) | NOT NULL | Titre saisi à la création |
| Status | VARCHAR(20) | NOT NULL, DEFAULT 'draft' | Enum : draft / validated / archived |
| JiraProjectKey | VARCHAR(50) | NULL | Configuré à la création ou à la validation |
| CreatedAt | DATETIME | NOT NULL | UTC |
| UpdatedAt | DATETIME | NOT NULL | UTC, mis à jour à chaque modification |

Index : `(Status, UpdatedAt DESC)` pour la liste paginée filtrée par statut (CA11, CA7).

### 5.2 Message

| Colonne | Type | Contraintes | Notes |
|---------|------|-------------|-------|
| Id | INT AUTO_INCREMENT | PK | |
| SessionId | INT | FK → Session(Id), NOT NULL | |
| Role | VARCHAR(20) | NOT NULL | Enum : user / assistant |
| Content | LONGTEXT | NOT NULL | Contenu textuel brut |
| SequenceIndex | INT | NOT NULL | Ordre dans la session, unique par session |
| CreatedAt | DATETIME | NOT NULL | UTC |

Index : `(SessionId, SequenceIndex)` — unique composite, garantit l'ordre append-only (RG4, RG5).  
Contrainte : `UNIQUE (SessionId, SequenceIndex)`.

### 5.3 SpecVersion

| Colonne | Type | Contraintes | Notes |
|---------|------|-------------|-------|
| Id | INT AUTO_INCREMENT | PK | |
| SessionId | INT | FK → Session(Id), NOT NULL | |
| VersionNumber | INT | NOT NULL | Incrémenté par l'Application (MAX + 1) |
| Content | LONGTEXT | NOT NULL | Markdown brut (H6, max ~5 000 car. typique) |
| CreatedAt | DATETIME | NOT NULL | UTC |

Index : `(SessionId, VersionNumber DESC)` — unique composite.  
Contrainte : `UNIQUE (SessionId, VersionNumber)`.  
Immuabilité : aucun UPDATE autorisé sur cette table (enforced au niveau repository — pas de méthode Update).

### 5.4 JiraExport

| Colonne | Type | Contraintes | Notes |
|---------|------|-------------|-------|
| Id | INT AUTO_INCREMENT | PK | |
| SessionId | INT | FK → Session(Id), NOT NULL | |
| SpecVersionId | INT | FK → SpecVersion(Id), NOT NULL | Version exportée |
| CaIndex | INT | NULL | NULL = ligne Epic, entier = index du CA (0-based) |
| JiraIssueKey | VARCHAR(100) | NOT NULL | Ex: PROJ-42 |
| JiraIssueType | VARCHAR(50) | NOT NULL | Epic / Task |
| ExportedAt | DATETIME | NOT NULL | UTC |

Index : `(SessionId, CaIndex)` — permet la résolution idempotente (CA13).  
Contrainte : `UNIQUE (SessionId, CaIndex)` — un seul mapping par session/CA.

---

## 6. Frontières et intégrations externes

### 6.1 Process `claude` (CLI)

**Surface d'entrée** : stdin uniquement. Le prompt complet est écrit dans le flux stdin du process enfant. Aucun argument dynamique issu de données utilisateur n'est passé sur la ligne de commande (protection contre l'injection CLI — ADR-001, ADR-005).

**Arguments CLI statiques** : déterminés à la configuration du service, ex. `--output-format stream-json` ou texte brut selon le format retenu (ADR-001).

**Parsing stdout** : selon le format de sortie choisi. Si `stream-json`, chaque ligne est un objet JSON `{ type: "text", value: "..." }`. Si texte brut, chaque ligne est un fragment de token. Le parser est isolé dans `ClaudeProcessRunner` pour être remplaçable sans toucher aux handlers.

**Lifecycle** : un process par message (voir ADR-004). Le process est attendu en `WaitForExitAsync` avec un timeout configurable (défaut 120 s). Un exit code non-zéro lève `ClaudeException` avec le contenu stderr (tronqué à 500 caractères pour les logs).

**Sécurité — variables d'environnement** : la liste blanche transmise au process enfant est définie dans `ClaudeOptions` :
- `ANTHROPIC_API_KEY` (obligatoire)
- `PATH` (pour résoudre le binaire `claude`)
- `HOME` / `USERPROFILE` (accès au fichier de config `~/.claude/`)

Toutes les autres variables d'environnement du process parent sont exclues. Le working directory est un répertoire neutre dédié par session (voir ADR-005).

### 6.2 Serveur MCP Jira

**Transport** : stdio (process local) ou HTTP selon la disponibilité du serveur Rovo (voir ADR-007). En MVP, si Rovo MCP est disponible en stdio, on l'invoque comme process enfant. Si HTTP est disponible, on utilise `HttpClient`.

**Authentification** : API token Jira injecté via variables d'environnement du process MCP ou dans les headers HTTP. Jamais stocké en base. Configuré dans `appsettings.json` section `Jira` (valeur depuis variable d'environnement `JIRA_API_TOKEN`).

**Résilience** : timeout configurable (défaut 30 s par appel MCP). Sur erreur, l'export est annulé entièrement — aucun état partiel en base (CA15). La transaction EF englobe tous les `INSERT/UPDATE JiraExport` : si le client MCP lève une exception, le commit n'a pas lieu.

**Format Markdown → Jira** : la description de l'Epic utilise la conversion Markdown → Jira wiki markup via la lib `Markdig` + un renderer Jira custom (si non disponible : fallback plain text — hypothèse H11).

---

## 7. Mapping spec → composants

| Critère | Satisfait par | ADR associé |
|---------|---------------|-------------|
| **CA1** — Création session + redirect | `SessionsController.Create` + `CreateSessionCommand` + `SessionRepository.Add` | ADR-002, ADR-010 |
| **CA2** — Message user persisté | `MessagesController.Send` + `SendMessageCommand` + `MessageRepository.Add` | ADR-002, ADR-004 |
| **CA3** — Réponse streamée tokens | `MessagesController.Stream` (SSE) + `IClaudeRunner.Run` + `ClaudeProcessRunner` | ADR-001, ADR-003, ADR-004 |
| **CA4** — Sauvegarde nouvelle version spec | `SpecVersionsController.Save` + `SaveSpecVersionCommand` + `SpecVersionRepository.Add` | ADR-002, ADR-006 |
| **CA5** — Liste versions lisibles | `SpecVersionsController.List` + `ListSpecVersionsQuery` + `SpecVersionRepository` | ADR-002, ADR-006 |
| **CA6** — Transition draft → validated | `SessionsController.Validate` + `ValidateSessionCommand` + `Session.Validate()` domaine | ADR-010, ADR-009 |
| **CA7** — Transition validated → archived | `SessionsController.Archive` + `ArchiveSessionCommand` + filtre liste | ADR-010 |
| **CA8** — Persistance après redémarrage | MariaDB + EF Core migrations + `SessionRepository.ListAll` | ADR-002 |
| **CA9** — Sauvegarde < 500 ms | `SpecVersionRepository.Add` (INSERT direct, pas de traitement) + index MariaDB | ADR-002 |
| **CA10** — Erreur Claude → message actionnable | `ClaudeProcessRunner` lève `ClaudeException` → handler retourne SSE `event: error` → Angular affiche | ADR-001, ADR-003 |
| **CA11** — Liste paginée 10/page, tri UpdatedAt DESC | `ListSessionsQuery` avec `Skip/Take` EF + index `(Status, UpdatedAt)` | ADR-002, ADR-010 |
| **CA12** — Export Jira Epic + N tâches | `ExportController.Export` + `ExportJiraCommand` + `JiraMcpClient` + `JiraExportRepository` | ADR-007, ADR-008 |
| **CA13** — Re-export idempotent | `JiraExportRepository` résout mappings existants + `JiraMcpClient` UPSERT | ADR-008 |
| **CA14** — Export bloqué si draft | Guard dans `ExportJiraCommand` + bouton désactivé Angular si status ≠ validated | ADR-009, ADR-010 |
| **CA15** — Erreur MCP Jira → état cohérent | Transaction EF sur JiraExport + `JiraMcpException` interceptée avant commit | ADR-007, ADR-008 |

---

## 8. Stratégie de tests

### 8.1 Process `claude` (intégration délicate)

- **Tests unitaires** : `IClaudeRunner` est mockée dans tous les handlers Application (Moq / NSubstitute). Les tests de commandes n'ont aucun accès au process réel.
- **Tests d'intégration `ClaudeProcessRunner`** : tests contre le vrai binaire `claude` dans un test project dédié `Forge.Infrastructure.IntegrationTests`. Ces tests sont tagués `[Trait("Category", "Integration")]` et exclus du pipeline CI standard (nécessitent `ANTHROPIC_API_KEY` réel). Un fake `stdin/stdout` echo peut être utilisé pour tester le parsing et le cycle de vie du process sans consommer de quota.
- **Fake `IClaudeRunner`** : implémentation in-memory qui rejoue un flux de tokens pré-défini — utilisée dans les tests d'API (WebApplicationFactory).

### 8.2 MCP Jira (intégration délicate)

- **Tests unitaires** : `IJiraMcpClient` mockée dans `ExportJiraCommandHandler`.
- **Tests d'intégration** : contre un serveur MCP Jira mock (WireMock.NET si HTTP, ou process echo si stdio). Tagués `[Trait("Category", "Jira")]`, exclus du CI standard.
- **Tests d'idempotence** : test unitaire sur le handler — vérifie que si des `JiraExport` existent, les appels MCP sont des UPDATE et non des CREATE.

### 8.3 Tests fonctionnels API

`WebApplicationFactory<Program>` avec base de données in-memory (ou MariaDB TestContainers pour les tests d'intégration EF). Fake `IClaudeRunner` et fake `IJiraMcpClient` enregistrés dans DI de test.

### 8.4 Tests Angular

- Tests unitaires composants (Jest + Testing Library)
- Tests E2E (Playwright) sur les flux principaux : création session, envoi message, sauvegarde spec, export Jira

---

## 9. Observabilité

Logs structurés (Serilog) sur toutes les frontières externes :

| Frontière | Événements loggés | Niveau |
|-----------|-------------------|--------|
| `ClaudeProcessRunner` | Start, FirstToken, Complete, Error | Info/Error |
| `JiraMcpClient` | ExportStart, EpicUpsert, TaskUpsert, Complete, Error | Info/Error |
| `MessagesController` | SendMessage (SessionId, ContentLength) | Info |
| `ExportController` | ExportTriggered (SessionId, ProjectKey) | Info |
| EF Core | Slow queries > 100 ms | Warning |

Format JSON structuré (compatible OTLP exporté vers `localhost:4317` selon `settings.json`).  
Chaque log de frontière porte systématiquement `SessionId` comme corrélation ID.

---

## 10. Notes vault citées

Les notes suivantes du vault `C:\dev\cerveau` ont alimenté les décisions de cette architecture :

- `[[Aparte - Decoupage CCS CIS Reservation]]` — pattern frontière claire proxy/persistence : réutilisé pour la séparation Application/Infrastructure dans Forge (Application = orchestration, Infrastructure = exécution + audit). Le pattern "proxy + persistence locale pour audit/idempotence" est exactement celui de `JiraMcpClient` + `JiraExport`.
- `[[Aparte - Reservation BestAvailable COCO-995]]` — pattern EF Core MariaDB avec Pomelo, modèle de table append-only (`ReservationTickets`), logs structurés en 3 niveaux sur frontière service. Réutilisé pour `Message` (append-only, index séquence), `SpecVersion` (immuable) et les logs `ClaudeRunner`.
- `[[Claude Code - Sub-agents]]` — isolation de context window, pattern de résumé 200 tokens. Influence directe sur l'architecture "un process par message" (ADR-004) : alignement avec la philosophie d'isolation de Claude Code.
- `[[Claude Finance - Architecture Multi-agents]]` — pattern routeur JSON, agents spécialisés. Moins directement applicable (Forge n'est pas multi-agents), mais confirme que l'abstraction `IClaudeRunner` comme interface d'un "runner" interchangeable est le bon pattern.
- `[[CoreConnect - Technical Seatmap COCO-745]]` — pattern Clean Architecture stricte 4 couches, tests trilogie (unitaire / intégration / E2E), transactions EF. Confirmé et réutilisé.
- `[[Aparte - Flux Prix et Fees]]` — pattern checksum pour idempotence (CREATE vs UPDATE selon clé composite). Réutilisé dans `JiraExport` : la clé `(SessionId, CaIndex)` joue le rôle de clé composite d'idempotence.

---

## 11. Sujets candidats à `/forge:remember`

Les patterns suivants émergent de Forge et méritent d'être ajoutés au vault de fabrique après le build :

1. **Pattern SSE streaming depuis `IAsyncEnumerable<string>` en ASP.NET Core** — endpoint `text/event-stream` + gestion des événements `complete` et `error`. Nouveau dans ce codebase, réutilisable pour tout streaming long.
2. **Pattern `Process.Start` sécurisé en C#** — liste blanche des variables d'environnement, prompt via stdin, parsing stdout ligne par ligne, timeout + `WaitForExitAsync`. Utile pour toute intégration CLI.
3. **Pattern MCP client C# (stdio + HTTP)** — abstraction `IJiraMcpClient` + implémentations concrètes. Premier usage du protocole MCP côté backend dans ce contexte — documenter le transport, l'auth, la sérialisation.
4. **Pattern table d'export idempotent** — `JiraExport` avec `UNIQUE (SessionId, CaIndex)` + transaction englobante = pattern générique pour tout export vers système externe (Notion, Confluence, etc.).
5. **Angular v20 signals + SSE EventSource** — consommation d'un flux SSE dans un composant Angular avec signals et gestion de l'état streaming (accumulation de tokens, état `loading/streaming/complete/error`).

---

*Gate humain requis avant /forge:build. Valider les ADRs ADR-004, ADR-005 et ADR-007 en priorité (les plus risqués).*
