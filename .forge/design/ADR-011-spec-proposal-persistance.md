# ADR-011 — Modèle `SpecProposal` et persistance

**Statut** : Accepté  
**Date** : 2026-06-08  
**Décisions de référence** : D1 (versioning manuel conservé), D2 (baseSpecHash optimistic concurrency), D3 (inline chat), D5 (accept silencieux)

---

## Contexte

Chaque tour de conversation où Claude génère une proposition JSON-ops doit produire une entité traçable, liée au message assistant qui l'a générée, portant le hash du spec de base au moment de la génération (D2), et survivant aux rechargements de page (CA7, CA8). La proposition doit passer par trois états : `Pending` (en attente), `Accepted` (appliquée) ou `Rejected` (rejetée, trace conservée — RG4). Le versioning manuel existant (`SpecVersion` — ADR-006) n'est pas déclenché automatiquement à l'accept (D1).

La feature doit aussi afficher un compteur passif "N diffs acceptés depuis dernière version" (D1, nuance UX) sans modifier la logique de versioning.

---

## Décision

On crée une entité `SpecProposal` dans `Forge.Domain`, une table `spec_proposals` dans MariaDB, et une interface `ISpecProposalRepository` dans `Forge.Application` avec son implémentation EF Core dans `Forge.Infrastructure`.

**Entité `SpecProposal`** (Forge.Domain) :

Propriétés : `Id`, `SessionId`, `AssistantMessageId`, `BaseSpecHash` (VARCHAR 64 — SHA-256 hex), `OperationsJson` (LONGTEXT), `Status` (`ProposalStatus` enum : Pending/Accepted/Rejected), `EditedByUser` (bool), `CreatedAt`, `AppliedAt?`.

Méthodes de domaine :
- `Create(sessionId, messageId, baseSpecHash, operationsJson)` — factory, validation des champs obligatoires
- `Accept(editedOperationsJson? = null)` — Pending → Accepted, pose `AppliedAt`, set `EditedByUser = true` si ops éditées
- `Reject()` — Pending → Rejected
- Transition depuis état terminal → `DomainException`

**Cycle de vie** : Pending est le seul état initial. Les transitions sont à sens unique (pas de Accepted → Pending). Pas de suppression physique (cohérent avec la philosophie append-only de Forge — RG4, pattern [[Forge - Produit MVP Architecture]]).

**Table `spec_proposals`** :

```sql
CREATE TABLE spec_proposals (
    id INT AUTO_INCREMENT PRIMARY KEY,
    session_id INT NOT NULL,
    assistant_message_id INT NOT NULL,
    base_spec_hash VARCHAR(64) NOT NULL,
    operations_json LONGTEXT NOT NULL,
    status VARCHAR(20) NOT NULL DEFAULT 'Pending',
    edited_by_user TINYINT(1) NOT NULL DEFAULT 0,
    created_at DATETIME NOT NULL,
    applied_at DATETIME NULL,
    CONSTRAINT fk_proposal_session FOREIGN KEY (session_id) REFERENCES sessions(id) ON DELETE RESTRICT,
    CONSTRAINT fk_proposal_message FOREIGN KEY (assistant_message_id) REFERENCES messages(id) ON DELETE RESTRICT,
    CONSTRAINT uq_proposal_message UNIQUE (assistant_message_id)
);
CREATE INDEX ix_proposal_session_status ON spec_proposals (session_id, status);
```

FK explicites avec `DeleteBehavior.Restrict` — conforme au pattern [[EF Core Pomelo MariaDB conventions]] (piège 1 et piège 2). La contrainte UNIQUE sur `assistant_message_id` garantit qu'un message assistant ne peut produire qu'une seule proposition.

**Repository `ISpecProposalRepository`** :
- `AddAsync(SpecProposal, CancellationToken)` : Task
- `GetByIdAsync(int id, CancellationToken)` : Task&lt;SpecProposal?>
- `GetBySessionIdAsync(int sessionId, CancellationToken)` : Task&lt;IReadOnlyList&lt;SpecProposal>>
- `UpdateAsync(SpecProposal, CancellationToken)` : Task

Pas de `DeleteAsync` — cohérent avec l'immuabilité Forge.

**Compteur UX "N diffs depuis dernière version"** : calculé côté frontend (`acceptedSinceLastVersion` signal incrémenté à chaque accept). Pas de colonne en base — c'est un nudge UX non bloquant (D1). En cas de rechargement, le compteur est recalculé depuis `GetBySessionIdAsync` en filtrant `Status == Accepted && AppliedAt > latestSpecVersion.CreatedAt`.

---

## Justification

**Entité dédiée vs colonne JSON dans `Message`** : stocker les propositions dans le champ `Content` du message assistant (comme le fait le MVP avec du Markdown) est tentant mais ne permet pas le lifecycle Pending/Accepted/Rejected ni le `baseSpecHash` ni l'`AppliedAt`. L'entité dédiée offre la lisibilité, la queryabilité (index sur `session_id, status`) et l'évolution indépendante.

**Lien via `AssistantMessageId`** : chaque proposition est liée à son message assistant. Cela permet à `SessionDetailComponent` de reconstituer le `proposalMap` lors d'un rechargement (CA7) via un seul `GET /api/sessions/{id}/proposals` (join implicite via messageId). La contrainte UNIQUE garantit la cohérence.

**`BaseSpecHash` SHA-256** : hash déterministe, collision pratiquement impossible. 64 caractères VARCHAR. Calculé côté backend (pas côté Angular) pour éviter les variations d'encodage. D2 spécifie explicitement ce mécanisme.

**Pas de `SpecVersion` auto à l'accept** : D1 est explicite. La `SpecVersion` reste un checkpoint conscient. Le compteur UX couvre le besoin de nudge sans polluer la liste des versions.

---

## Alternatives écartées

- **Colonne `ProposalJson` dans la table `messages`** : dénormalise le modèle `Message` (qui deviendrait polymorphe), complique les index, les guards, et l'évolution du lifecycle. Écarté.
- **Table `spec_proposal_operations` normalisée** (une ligne par opération) : sur-ingénierie pour un MVP. Le `OperationsJson` en LONGTEXT est lisible, pas modifié en base une fois stocké (seul le statut change), et adéquat pour les volumes attendus. Écarté.
- **Status dans `Message.Content` via convention de parsing** : fragile, non requêtable, ne survivrait pas à une évolution du format. Écarté.
- **Auto-versioning à l'accept** : explicitement rejeté par D1. Écarté.

---

## Impact

**Sur le code** :
- Forge.Domain : 1 nouvelle entité (`SpecProposal`), 1 nouvel enum (`ProposalStatus`), 1 nouvelle exception (`SpecConflictException`)
- Forge.Application : 2 nouveaux handlers (`ApplySpecProposalCommand`, `RejectSpecProposalCommand`), 1 nouvelle interface (`ISpecProposalRepository`)
- Forge.Infrastructure : 1 nouveau repository (`SpecProposalRepository`), 1 nouvelle configuration EF (`SpecProposalConfiguration`), 1 nouvelle migration (`AddSpecProposals`)
- Forge.Api : 1 nouveau controller (`SpecProposalsController`) avec 2 endpoints POST

**Sur la sécurité** : `OperationsJson` est stocké brut, tel que généré par Claude. La validation structurelle est faite dans `SpecOperationApplier` à l'apply, pas à la persistance. Un JSON malicieux stocké en base ne peut pas faire de dommage tant qu'il n'est pas appliqué. Contre-mesure : voir ADR-013 (section sécurité).

**Sur la performance** : INSERT simple à la génération, UPDATE statut à l'accept/reject. Aucune query complexe dans le chemin critique. L'index `(session_id, status)` couvre le rechargement (CA7).

**Sur les tests** :
- Tests unitaires Domain : transitions d'état `SpecProposal` (Pending→Accepted, Pending→Rejected, terminal→terminal lève exception)
- Tests Application : `ApplySpecProposalCommand` avec hash match, hash mismatch (409), session non-Draft (guard RG7), ops éditées. `RejectSpecProposalCommand` avec proposal déjà rejected (exception).
- Tests Infrastructure : `SpecProposalRepository` CRUD + UNIQUE constraint via SQLite InMemory.
- Tests Api : `SpecProposalsController` accept/reject avec `WebApplicationFactory`.

**Sur le déploiement** : nouvelle migration à appliquer. Non bloquant — table vide au départ, la feature est additive.
