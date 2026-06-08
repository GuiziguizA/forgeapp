# ADR-007 — Client MCP Jira côté backend : transport et authentification

**Statut** : Accepté
**Date** : 2026-06-06 (proposé) → 2026-06-06 (accepté après validation runtime Rovo)

## Contexte

La spec (§5.4, H9, Q4) demande que le backend C# parle à un serveur MCP Jira pour créer/mettre à jour Epic et tâches. Trois inconnues à trancher : (1) quel serveur MCP Jira choisir, (2) quel transport utiliser (stdio ou HTTP), (3) quel mode d'authentification.

Validation effectuée le 2026-06-06 (recherche docs Atlassian + état écosystème MCP) :
- **Atlassian Rovo MCP** est disponible en cloud officiel sur `https://mcp.atlassian.com/v1/mcp/authv2` (l'ancien endpoint `/v1/sse` est deprecated au 30 juin 2026)
- Auth supportée : OAuth 2.1 (3LO) **et** API token classique (mode admin-toggleable, prévu pour backend services / bots / automated agents — exactement notre cas)
- Tools Jira exposés : `createJiraIssue`, `editJiraIssue`, `getJiraIssue`, `getVisibleJiraProjects`, etc.
- Pas d'installation côté backend (juste un client HTTP)

## Décision

**Décisions finales (6)** :

1. **Serveur MCP** : Atlassian Rovo MCP officiel (`mcp.atlassian.com`)
2. **Endpoint** : `https://mcp.atlassian.com/v1/mcp/authv2`
3. **Transport** : HTTP (JSON-RPC 2.0 sur HTTPS, méthode `tools/call`)
4. **Authentification** : `Authorization: Bearer <ATLASSIAN_API_TOKEN>` (API token classique). OAuth 2.1 réservé à V5 (multi-tenant)
5. **Outils MCP utilisés** :
   - `createJiraIssue` (issueType="Epic" pour l'epic ; issueType="Task" pour chaque CA)
   - `editJiraIssue` (re-export idempotent — CA13)
   - `getJiraIssue` (vérification d'existence avant update)
6. **Variables d'environnement backend** :
   - `JIRA_MCP_URL` (défaut `https://mcp.atlassian.com/v1/mcp/authv2`)
   - `ATLASSIAN_API_TOKEN` (jamais loggué)
   - `ATLASSIAN_CLOUD_ID` (scope du tenant — passé en argument MCP `cloudId`)

**Abstraction `IJiraMcpClient`** : conservée. `FakeJiraMcpClient` (déjà en place) reste en tests et en local sans credentials. `RealJiraMcpClient` est ajouté pour la prod. DI conditionnel selon `Jira:Mode` (`Fake` | `Real`) lu dans la config.

**Fallback (si l'org Atlassian du user ne peut pas activer le mode API token)** : `@aashari/mcp-server-atlassian-jira` en stdio via `Process.Start` (pattern `ClaudeProcessRunner`). Non implémenté dans le sprint courant — sera ajouté seulement si le mode Real Rovo échoue en runtime côté user.

## Justification

**Abstraction `IJiraMcpClient`** est non-négociable : elle permet de mocker facilement pour les tests, et de changer d'implémentation (Rovo → communautaire → custom) sans toucher aux handlers.

**HTTP préféré à stdio** si disponible : HTTP est plus simple à tester (WireMock.NET), ne crée pas de process OS supplémentaire, et supporte nativement les timeouts via `HttpClient.Timeout`. Le protocole MCP supporte les deux transports.

**Stdio acceptable si nécessaire** : le pattern `Process.Start` est déjà maîtrisé via `ClaudeProcessRunner`. Les mêmes principes de sécurité s'appliquent (liste blanche d'env, working directory neutre).

**API token vs OAuth** : l'API token Atlassian classique est plus simple à configurer en MVP (variable d'environnement, pas de redirect OAuth). OAuth serait nécessaire si le produit est multi-tenant (V5). En mono-utilisateur MVP, l'API token est suffisant.

**Conversion Markdown → Jira wiki markup** : via `Markdig` + renderer custom Jira (librairie légère, ~50 lignes de renderer). Fallback plain text si le renderer n'est pas fiable. La décision est déléguée au build — l'interface `IJiraMcpClient` reçoit le Markdown brut et fait la conversion en interne.

## Alternatives écartées

- **REST API Jira directe (sans MCP)** : possible et plus simple, mais hors du schéma demandé par la spec (§5.4 spécifie explicitement "serveur MCP Jira"). Le MCP est une contrainte fonctionnelle, pas un choix de design.
- **Implémenter un serveur MCP Jira maison** : trop coûteux en MVP. Des serveurs MCP Jira open-source existent déjà.
- **gRPC ou autre protocole** : le protocole MCP est JSON-RPC 2.0 over stdio ou HTTP — pas de gRPC dans le standard MCP.

## Impact

- **Sur le code** : `JiraMcpClient` est dans `Forge.Infrastructure`. Sa DI registration dans `Forge.Api/Program.cs` est conditionnelle selon `JiraOptions.Transport` ("http" ou "stdio").
- **Sur le déploiement** : si stdio, le process MCP Jira doit être installé sur la même machine que le backend. Si HTTP, l'URL du serveur MCP est une variable d'environnement `JIRA_MCP_URL`.
- **Sur la sécurité** : `JIRA_API_TOKEN` est transmis au serveur MCP (HTTP header ou variable d'environnement stdio). Jamais loggué. Le token est en lecture seule des tickets Jira nécessaires.
- **Sur la perf** : les appels MCP Jira sont synchrones (await). Timeout configurable (défaut 30 s par opération MCP). Pour N critères d'acceptation, N appels séquentiels. En MVP (max ~15 CA), temps total estimé < 20 s. Acceptable.
- **Sur les tests** : mock `IJiraMcpClient` pour tests unitaires. WireMock.NET pour tests d'intégration HTTP. Pas de test contre serveur Jira réel en CI.

## Suivi

- [x] Disponibilité Rovo MCP vérifiée (cloud officiel, endpoint v1/mcp/authv2)
- [x] Serveur cible choisi : Rovo officiel
- [x] Transport choisi : HTTP
- [x] Outils MCP identifiés : `createJiraIssue`, `editJiraIssue`, `getJiraIssue`
- [x] Conversion Markdown → ADF (Atlassian Document Format) ou plain text : déléguée au sprint build. Recommandation : **plain text en MVP**, le Rovo MCP accepte `description` en ADF JSON mais conversion Markdown → ADF est non-triviale. ADF en V2.
- [ ] **Côté user (runtime, hors code)** : activer le mode "API token authentication" dans les paramètres Rovo MCP de l'org Atlassian (admin) + générer un API token Atlassian Cloud + récupérer le `cloudId` du tenant via l'API Atlassian
- [ ] Tests d'intégration WireMock.NET (sprint courant)
- [ ] Si Rovo refuse les API tokens (org policy restrictive) : fallback `@aashari/mcp-server-atlassian-jira` stdio (PR séparée)
