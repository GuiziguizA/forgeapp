# ADR-006 — Versioning des specs : table SpecVersion immutable

**Statut** : Accepté  
**Date** : 2026-06-06

## Contexte

La spec (RG3, H6, H7) demande que chaque sauvegarde explicite crée une nouvelle version numérotée (v1, v2…) et que les versions antérieures soient lisibles en lecture seule. Deux approches : une table dédiée immuable, ou une colonne JSON dans `Session` contenant un tableau de versions.

## Décision

On utilise une table dédiée `spec_versions` immuable. Chaque ligne représente une version : `(Id, SessionId, VersionNumber, Content, CreatedAt)`. Il n'existe pas de méthode `Update` sur `ISpecVersionRepository`. Le numéro de version est calculé par `MAX(VersionNumber) + 1` dans la même transaction que l'INSERT (pour garantir l'unicité sous contrainte `UNIQUE (SessionId, VersionNumber)`).

## Justification

**Table dédiée vs colonne JSON** :
- La table dédiée permet d'indexer, paginer et charger une version spécifique sans désérialiser le JSON complet de toutes les versions.
- CA9 exige < 500 ms pour une sauvegarde d'une spec de 5 000 caractères. Un INSERT dans une table dédiée est O(1). Une mise à jour d'une colonne JSON de type LONGTEXT (append d'une entrée) est O(n) — la colonne grossit avec chaque version.
- L'immuabilité est exprimée dans le type system C# (pas de `Update`) plutôt que seulement dans la contrainte DDL — pattern documenté dans `[[Aparte - Reservation BestAvailable COCO-995]]`.

**Numéro de version calculé en application** : `MAX(VersionNumber) + 1` dans la transaction est simple et suffisant pour un MVP mono-utilisateur (pas de concurrence). En multi-utilisateur (V5), on passerait à une séquence DB ou un lock pessimiste — mais ce cas n'existe pas en MVP.

**Contenu en LONGTEXT Markdown brut** : conforme à H6. Pas de parsing Markdown côté backend. Le frontend affiche le Markdown avec une lib (marked.js, ngx-markdown) ou en texte brut selon le design.

**Pas de "version courante" en colonne Session** : la version courante est `MAX(VersionNumber)` pour une session donnée. Évite la duplication et la désynchronisation.

## Alternatives écartées

- **Colonne JSON dans Session** (`versions: [{number: 1, content: "..."}]`) : O(n) pour la sauvegarde, impossible d'indexer les versions, lecture d'une version = lecture de toutes. Performance dégradée dès que les specs sont longues (CA9 à risque).
- **Table avec soft-delete** (colonne `IsCurrent`) : complexifie les requêtes, nécessite de mettre à jour la ligne précédente lors d'un INSERT. Overhead sans bénéfice — `MAX(VersionNumber)` est plus simple.
- **Stockage fichier (filesystem)** : les specs sur le filesystem ne survivent pas à un reboot de container. Contraire à CA8. La base de données est la seule source de vérité.
- **Versionning Git-like (diff entre versions)** : complexité de reconstruction disproportionnée pour MVP. Les specs ne dépassent pas quelques Ko — stocker le contenu complet à chaque version est raisonnable.

## Impact

- **Sur le code** : `ISpecVersionRepository` expose `AddAsync(SpecVersion)` et `GetBySessionIdAsync(int sessionId)` (retourne une liste ordonnée par `VersionNumber DESC`) et `GetByIdAsync(int id)`. Pas de `UpdateAsync` ni `DeleteAsync`.
- **Sur le déploiement** : la table grossit linéairement avec le nombre de sauvegardes. En MVP (pas d'expiration), une purge manuelle peut être nécessaire à long terme — non bloquant pour MVP.
- **Sur la sécurité** : pas d'impact spécifique. Le contenu Markdown est stocké brut sans parsing — pas de vecteur XSS côté backend.
- **Sur la perf** : INSERT + MAX query en une transaction. Avec l'index `(SessionId, VersionNumber DESC)`, `MAX` est une lecture d'index. L'objectif < 500 ms (CA9) est atteignable même pour des specs de 5 000 caractères.
- **Sur les tests** : le handler `SaveSpecVersionCommand` est testé avec `MAX(VersionNumber)` = 0 (première version) et MAX = N (version N+1). Contrainte UNIQUE testée via un test d'intégration EF.

## Suivi

- [ ] Vérifier le comportement de `MAX(VersionNumber)` avec EF Core + Pomelo quand la table est vide (retourne NULL → à traiter comme 0)
- [ ] Benchmarker l'INSERT SpecVersion avec 5 000 caractères sur MariaDB local pour valider CA9
- [ ] Décider si on expose un endpoint `GET /api/sessions/{id}/spec-versions/current` (raccourci pour le frontend)

---

## Amendement 2026-06-08 — Compteur "diffs depuis dernière version" (feature Édition directe)

**Contexte de l'amendement** : la feature "Édition directe" (SPEC-edition-directe.md, D1) confirme que le versioning manuel est conservé. Elle ajoute une nuance UX : afficher un compteur passif "N modifications acceptées depuis la dernière version" pour encourager l'utilisateur à sauvegarder (un snapshot conscient) après avoir accumulé plusieurs diffs.

**Décision additive** : le compteur est une métadonnée **non bloquante, calculée côté frontend**. Il ne modifie pas la table `spec_versions` ni son immuabilité.

**Implémentation** :
- Signal `acceptedSinceLastVersion` dans `SessionDetailComponent`, incrémenté à chaque accept d'une `SpecProposal`
- Affiché sous le bouton "Sauvegarder la spec" : "N modification(s) acceptée(s) depuis la dernière version"
- Au rechargement de page (CA7) : recalculé depuis `GET /sessions/{id}/proposals` (filtre `Status == Accepted`) en comparant `SpecProposal.AppliedAt` à `SpecVersion.CreatedAt` de la dernière version. Si aucune version n'existe, compare à `Session.CreatedAt`.

**Ce qui ne change pas** :
- La table `spec_versions` est inchangée (pas de colonne `diff_count`)
- `ISpecVersionRepository` est inchangée (pas de méthode Update)
- La table `spec_proposals` (ADR-011) fournit les données sources du compteur via `AppliedAt`
- Le versioning reste manuel et conscient — le compteur est un nudge, pas un blocage

**Impact sur les tests** : test Angular `SessionDetailComponent` — compteur = 0 au départ, = 1 après premier accept, remis à 0 après `saveSpec()` (quand la version est sauvegardée, le compteur se remet implicitement à zéro car `AppliedAt` des proposals acceptées est antérieur à la nouvelle `SpecVersion.CreatedAt`).
