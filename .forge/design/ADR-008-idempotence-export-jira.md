# ADR-008 — Idempotence de l'export Jira via table JiraExport

**Statut** : Accepté  
**Date** : 2026-06-06

## Contexte

RG8 et CA13 exigent que l'export Jira soit idempotent : un re-export ne duplique pas les items existants mais les met à jour. CA15 exige que sur erreur MCP, aucun état partiel ne soit persisté. Il faut un mécanisme fiable pour tracker les mappings `session/CA → Jira issue key`.

## Décision

La table `jira_exports` stocke le mapping `(SessionId, CaIndex) → JiraIssueKey`. La clé de l'idempotence est `UNIQUE (SessionId, CaIndex)` où `CaIndex = NULL` représente l'Epic et `CaIndex = 0,1,2,...` représente les critères d'acceptation.

L'algorithme d'export dans `ExportJiraCommandHandler` est :

1. Charger tous les `JiraExport` existants pour la session
2. Pour chaque item (Epic + CAs) :
   - Si un `JiraExport` existe → appeler MCP `update_issue`
   - Si aucun `JiraExport` → appeler MCP `create_issue`
3. Persister tous les `JiraExport` créés/mis à jour dans une **seule transaction EF**
4. Si le client MCP lève une exception à n'importe quelle étape → rollback EF → aucun mapping orphelin

En cas d'ajout d'un CA (CA13) : les CAs existants sont UPDATE, le nouveau CA est CREATE, l'Epic est UPDATE (description mise à jour avec la spec complète).

## Justification

**Clé composite `(SessionId, CaIndex)`** : simple, déterministe, pas besoin de hash ou d'UUID. La correspondance entre l'index du CA dans la spec et la ligne en base est directe. Si la spec est modifiée (CA1 renommé), le mapping reste valide par index.

**Alignement avec le pattern checksum/idempotence** documenté dans `[[Aparte - Flux Prix et Fees]]` : une clé composite déterministe permet de distinguer CREATE vs UPDATE sans logique complexe. Ici la clé est `(SessionId, CaIndex)` au lieu de `(rate_id + category_id + price_version + eventSessionID + rti)`.

**Transaction englobante** (CA15) : l'intégralité des opérations MCP se passe avant le commit EF. Si une erreur survient après avoir créé l'Epic mais avant les tâches, le rollback EF garantit que `jira_exports` ne contient pas de mapping vers des issues Jira qui existent réellement. Note : les issues Jira déjà créées côté Atlassian resteront (on ne peut pas rollback Jira), mais au moins l'état Forge est cohérent. Un re-export recréera les issues manquantes.

**Parsing des CAs depuis la spec** : l'index des CAs est extrait du contenu Markdown de la `SpecVersion`. Le pattern de détection est les lignes commençant par `- **CA` ou `**CA\d+**`. Ce parsing est dans `SpecParser` (classe utilitaire Application). Si le format des CAs ne correspond pas au pattern, l'export s'arrête avec une erreur explicite.

## Alternatives écartées

- **Stocker un hash du contenu CA** pour détecter les modifications (UPDATE si hash différent) : complexifie le mapping, et les mises à jour Jira sont de toute façon idempotentes — on met à jour même si le contenu n'a pas changé.
- **Stocker uniquement l'Epic key dans Session** (sans table dédiée) : impossible de tracker les N tâches enfants par index. La table dédiée est nécessaire pour l'idempotence des tâches.
- **Identifiant métier Jira comme clé** (retrouver un issue existant via `summary LIKE "CA1 — ..."`) : fragile si le titre est modifié, et nécessite une recherche Jira à chaque export. La table locale est la source de vérité.

## Impact

- **Sur le code** : `ExportJiraCommandHandler` charge les `JiraExport` existants, appelle `IJiraMcpClient`, puis fait un `SaveChangesAsync` englobant. La méthode `IJiraMcpClient.UpsertExportAsync` reçoit la liste complète et retourne les `JiraExport` résultants. Pas de commit partiel.
- **Sur le déploiement** : la contrainte `UNIQUE (SessionId, CaIndex)` est créée en migration. Elle protège également contre une double invocation simultanée de l'export (le second INSERT échouerait).
- **Sur la sécurité** : les `JiraIssueKey` sont stockés en base — ils ne contiennent pas de secret. La connection string MariaDB est le seul secret à protéger.
- **Sur la perf** : N+1 appels MCP séquentiels (1 Epic + N CAs). Pour 15 CAs : 16 appels × ~500 ms/appel (réseau Jira) = ~8 s. Acceptable pour un export manuel. Angular affiche un spinner pendant l'export.
- **Sur les tests** : test `ExportJiraCommandHandler` avec mock `IJiraMcpClient` — vérifier que CREATE est appelé pour les CAs sans mapping, UPDATE pour ceux avec mapping (CA13). Test que le rollback a bien lieu si `IJiraMcpClient` lève une exception en cours d'export (CA15).

## Suivi

- [ ] Implémenter `SpecParser.ExtractCriteria(string markdownContent)` — valider le regex sur la spec du projet
- [ ] Décider du comportement si un CA est supprimé d'une version et que son mapping Jira existe — UPDATE avec flag `archived` ? no-op ? (hors-scope MVP, noter comme dette)
- [ ] Tester le comportement de la contrainte UNIQUE en cas d'export concurrent (deux clics simultanés) — ajouter un mutex ou un guard HTTP 409
