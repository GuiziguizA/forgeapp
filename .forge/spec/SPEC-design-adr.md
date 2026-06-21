# SPEC — Forge : phase Design (ADR) pilotée depuis l'UI

## 1. Problème

La SPEC.md validée d'une session marque la fin de la phase spec, mais l'app n'offre aucun moyen de poursuivre vers la phase design du pipeline forge. Les ADR (Architecture Decision Records) — qui entérinent les choix d'architecture à partir d'une spec validée — sont aujourd'hui rédigés à la main sur le filesystem (`.forge/design/ADR-*.md`), sans historique structuré, sans cycle de vie par décision, et sans co-construction assistée par Claude. L'objectif est d'ouvrir, depuis une session dont la spec est validée, un espace Design où l'utilisateur co-construit avec Claude un jeu d'ADR, chacun versionné et doté de son propre statut, persistés en base.

## 2. Objectif & résultat attendu

Depuis une session en état `validated`, l'utilisateur peut :
- Ouvrir une section Design dédiée alimentée par la SPEC validée de la session.
- Conduire une conversation avec Claude (profil `agents/design.md`) qui propose des ADR à partir de la spec et des ADR déjà décidés.
- Créer, éditer directement et versionner des ADR individuels, chacun avec son cycle de vie (proposé → accepté → superseded/rejeté).
- Retrouver à tout moment les ADR d'une session, leurs versions et leur statut après redémarrage de l'app.

Le MVP est réussi quand : depuis une spec validée, plusieurs ADR peuvent être créés via Claude, édités, versionnés, acceptés et chaînés (supersede), relus après redémarrage, sans perte de contenu ni d'historique.

## 3. Règles métier

- **RG1** — La section Design d'une session n'est accessible que lorsque la session est en état `validated`. Une session `draft` n'a pas d'espace Design accessible (route/bouton inactifs). Une session `archived` ouvre le Design en lecture seule.
- **RG2** — Un ADR appartient à une session et porte un numéro séquentiel unique au sein de la session (ADR-001, ADR-002…), attribué à la création et jamais réutilisé.
- **RG3** — Un ADR suit un cycle de vie à quatre états : `proposé` (en cours de rédaction), `accepté` (décision entérinée), `superseded` (remplacé par un ADR ultérieur), `rejeté` (abandonné). Les transitions sont déclenchées explicitement par l'utilisateur. Pas de suppression physique en MVP.
- **RG4** — Transitions autorisées : `proposé → accepté`, `proposé → rejeté`, `accepté → superseded`, `accepté → rejeté`. Marquer un ADR `superseded` exige de désigner l'ADR de remplacement ; la double référence (« remplace ADR-00X » / « remplacé par ADR-00Y ») est conservée et affichée.
- **RG5** — Chaque ADR est versionné indépendamment : chaque sauvegarde explicite par l'utilisateur crée une nouvelle version numérotée (v1, v2…) propre à cet ADR. La version courante est toujours accessible ; les versions antérieures sont en lecture seule.
- **RG6** — Le chat Design est conduit par un profil d'agent dédié (`agents/design.md`) qui reçoit en contexte la SPEC.md validée de la session et la liste des ADR existants (numéro, titre, statut). Il ne réécrit jamais la spec.
- **RG7** — À chaque message, Claude choisit soit une question de cadrage (texte), soit une proposition : un **ADR complet en Markdown** (D1). Une proposition cible exactement un ADR — soit la création d'un nouvel ADR, soit la réécriture intégrale du contenu d'un ADR existant. Pas de schéma JSON-ops par section.
- **RG8** — Une proposition est revue avant application via un **diff inline** comparant le contenu courant de l'ADR ciblé (vide à la création) et le contenu proposé. L'utilisateur peut éditer le contenu proposé avant de l'accepter, ou le rejeter ; l'acceptation remplace le contenu courant de l'ADR par le contenu validé (commit document entier).
- **RG9** — Contrôle de concurrence optimiste : une proposition portant sur un ADR existant référence le hash du contenu courant de cet ADR ; si le contenu a changé entre-temps, l'application est bloquée (conflit), sans corruption.
- **RG10** — Le fil de conversation Design est append-only et distinct du fil de la phase spec de la même session. L'ordre des messages est préservé (index de séquence).
- **RG11** — Un ADR suit la structure canonique des ADR existants : Titre, Statut, Date, Contexte, Décision, Justification/Conséquences, Alternatives écartées (format `.forge/design/ADR-*.md`).
- **RG12** — L'app reste mono-utilisateur en MVP : pas d'authentification, pas de cloisonnement.

## 4. Critères d'acceptation

- **CA1** — GIVEN une session `validated` WHEN l'utilisateur ouvre la section « Design » THEN l'espace ADR s'affiche avec le chat Design, la SPEC validée consultable en contexte, et la liste des ADR (vide si aucun).
- **CA2** — GIVEN une session `draft` WHEN l'utilisateur tente d'accéder à la section Design THEN l'accès est refusé (route inactive ou redirection avec message explicite) et aucun espace Design n'est créé.
- **CA3** — GIVEN la section Design ouverte WHEN l'utilisateur envoie un message au chat Design THEN le message est persisté (rôle `user`, horodatage UTC, index de séquence) dans le fil Design et la réponse de Claude s'affiche en streaming.
- **CA4** — GIVEN Claude propose la création d'un nouvel ADR WHEN l'utilisateur accepte la proposition THEN un ADR en statut `proposé` est créé avec le prochain numéro séquentiel et son contenu initial, et apparaît dans la liste des ADR.
- **CA5** — GIVEN un ADR `proposé` ouvert WHEN l'utilisateur édite directement son contenu Markdown et clique « Sauvegarder » THEN une nouvelle version numérotée de cet ADR est créée et la version précédente reste consultable.
- **CA6** — GIVEN un ADR `proposé` WHEN l'utilisateur clique « Accepter l'ADR » THEN le statut passe à `accepté` et l'action est confirmée visuellement.
- **CA7** — GIVEN un ADR `accepté` (ADR-002) WHEN l'utilisateur le marque `superseded` en désignant ADR-005 comme remplaçant THEN ADR-002 passe `superseded` avec la mention « remplacé par ADR-005 », et ADR-005 affiche « remplace ADR-002 ».
- **CA8** — GIVEN un ADR avec 3 versions WHEN l'utilisateur ouvre l'historique de cet ADR THEN les 3 versions sont listées (numéro + horodatage) et chacune est lisible en lecture seule.
- **CA9** — GIVEN Claude propose la réécriture d'un ADR existant WHEN l'utilisateur consulte le diff inline (courant vs proposé), édite éventuellement le contenu proposé, puis accepte THEN le contenu courant de cet ADR est remplacé par le contenu validé, sans impacter les autres ADR.
- **CA10** — GIVEN une proposition basée sur le contenu courant d'un ADR WHEN ce contenu a été modifié entre-temps (hash divergent) THEN l'application de la proposition est bloquée avec un message de conflit explicite et aucune modification n'est persistée.
- **CA11** — GIVEN l'application redémarrée WHEN l'utilisateur rouvre la section Design d'une session THEN tous les ADR (numéro, titre, statut, contenu courant, références supersede, versions) et le fil Design sont présents, sans perte.
- **CA12** — GIVEN le backend reçoit une erreur de Claude pendant le chat Design WHEN la réponse échoue THEN un message d'erreur actionnable est affiché, le message `user` reste dans le fil, et aucun ADR ni proposition partielle n'est persisté.
- **CA13** — GIVEN une session avec des ADR de statuts variés WHEN l'utilisateur consulte la liste THEN les ADR sont triés par numéro croissant et leur statut (proposé/accepté/superseded/rejeté) est visuellement distinct.
- **CA14** — GIVEN une session `archived` avec des ADR WHEN l'utilisateur ouvre la section Design THEN les ADR et le fil sont consultables en lecture seule, et les actions de création/édition/transition sont désactivées.

## 5. Intégrations & dépendances

### 5.1 Claude — réutilisation de l'intégration CLI exec existante

Le chat Design réutilise `ClaudeStreamService` (CLI exec + streaming SSE) avec un **nouveau profil d'agent `agents/design.md`**. Le profil produit soit une question, soit un **ADR complet en Markdown** (D1) — pas de JSON-ops. Le contexte injecté à chaque message : la SPEC.md validée de la session + la liste des ADR existants (numéro, titre, statut) + le contenu courant + `baseHash` de l'ADR ciblé. À traiter en design : format exact d'injection et marqueur de délimitation du bloc ADR dans la réponse de Claude.

### 5.2 Persistence

- MariaDB / EF Core, migrations versionnées.
- Nouvelles entités : `Adr`, `AdrVersion` (immuable), `AdrProposal` — calquées sur `SpecVersion`/`SpecProposal`.
- Fil de conversation Design : **table dédiée** `DesignMessage` (D2), distincte de la table `Message` (fil spec), avec son propre index de séquence par session.

### 5.3 Frontend

- Nouvelle route `/sessions/:id/design` et composants calqués sur `session-detail`, `spec-diff-review`, `spec-versions` ; nouveaux services API (`adrs`, `adr-versions`, `adr-proposals`).
- Réutilisation du composant de revue inline et du rendu Markdown (`markdown-view`).

### 5.4 Diff & hash du contenu ADR

Comme une proposition est un **document Markdown complet** (D1), il n'y a pas d'application d'opérations : la revue affiche un **diff texte** (par lignes/blocs) entre le contenu courant de l'ADR et le contenu proposé. `SpecHasher` est réutilisé pour le `baseHash` (concurrence optimiste). `SpecOperationApplier`/`SpecOperationsParser` ne sont **pas** réutilisés. Le rendu Markdown réutilise `markdown-view`.

## 6. Hors-scope MVP

- Phases `build`, `review`, `deploy` (restent hors UI).
- Génération automatique d'ADR sans validation humaine.
- Export des ADR vers Jira ou tout autre système.
- Traçabilité automatique ADR ↔ critères de la spec.
- Multi-utilisateur, authentification, RBAC.
- Édition collaborative simultanée (type Google Docs temps réel).
- Tableau de bord transverse des ADR de toutes les sessions (voir Q5).
- Re-synchronisation automatique des ADR vers le filesystem `.forge/design/` (voir Q1).

## 7. Hypothèses & questions ouvertes

### Décisions tranchées (étaient ouvertes, validées par l'utilisateur)

- **D1** — Mécanisme de proposition : Claude produit un **ADR complet en Markdown** (création comme réécriture), pas de schéma JSON-ops par section. La revue est un diff texte ; l'acceptation commit le document entier (voir RG7, RG8, §5.1, §5.4).
- **D2** — Le fil de conversation Design est persisté dans une **table dédiée** (`DesignMessage`), distincte de la table `Message` du fil spec (voir RG10, §5.2).

### Hypothèses prises

- **H1** — Le chat Design réutilise l'intégration CLI exec existante (`ClaudeStreamService`) avec un nouveau profil `agents/design.md`.
- **H2** — Les entités `Adr`/`AdrVersion`/`AdrProposal` réutilisent les patterns de `SpecVersion`/`SpecProposal` (version immuable, `baseHash`, cycle de vie, repository).
- **H3** — `SpecHasher` est réutilisé pour le `baseHash` du contenu ADR ; `SpecOperationApplier`/`Parser` ne sont pas réutilisés (D1). Le diff de revue est un diff texte par lignes/blocs.
- **H4** — Statuts ADR : `proposé`, `accepté`, `superseded`, `rejeté` (alignés sur le champ « Statut » des `ADR-*.md` existants).
- **H5** — Numérotation ADR séquentielle par session (ADR-001…), non globale.
- **H6** — La SPEC injectée au chat Design est la dernière version sauvegardée de la session au moment de l'ouverture de la phase Design.
- **H7** — « Sauvegarder » un ADR est une action explicite (pas d'auto-save), cohérent avec la phase spec.

### Questions ouvertes

- **Q1** — Les ADR doivent-ils être ré-exportés vers le filesystem `.forge/design/ADR-*.md` pour alimenter `/forge:build` ultérieur ? (parallèle à Q7 de la spec produit)
- **Q2** — Si une session validée repasse en `draft` (revert) et que la spec est re-modifiée, les ADR existants doivent-ils être marqués « spec obsolète » / à revoir ?
- **Q5** — Faut-il une vue transverse listant les ADR de toutes les sessions, ou strictement par session en MVP ?
