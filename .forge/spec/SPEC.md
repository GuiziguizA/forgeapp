# SPEC — Forge : pilotage web du pipeline /forge:*

## 1. Problème

Le pipeline `/forge:*` (spec → design → build → review → deploy) est aujourd'hui entièrement piloté depuis le terminal Claude Code. Les artefacts produits (SPEC.md, ADRs, code, reviews) vivent sur le filesystem local, sans historique structuré ni interface de navigation. Il n'existe aucun moyen de consulter l'historique d'une session de spécification, de retrouver une version antérieure d'une spec, ou de suivre l'avancement d'un produit sans fouiller les fichiers manuellement. L'objectif est de fournir une interface web qui pilote ce pipeline et persiste les artefacts en base de données, rendant chaque session retrouvable et versionnée.

## 2. Objectif & résultat attendu

L'utilisateur peut, depuis une interface web :
- Créer une nouvelle session de spécification avec un titre et un contexte initial.
- Conduire une conversation avec Claude (via le pipeline `/forge:spec`) pour aboutir à une SPEC.md.
- Persister la spec produite, la retrouver à tout moment, et en consulter les versions successives.
- Exporter une spec validée vers Jira sous forme d'Epic + tâches enfants (une tâche par critère d'acceptation) via un serveur MCP Jira.

Le MVP est réussi quand : une spec peut être créée, sauvegardée, relue après redémarrage de l'application, et exportée vers Jira en items de backlog cohérents, sans perte de contenu ni de l'historique des messages de la session.

## 3. Règles métier

- **RG1** — Une session est l'unité centrale : elle regroupe un fil de conversation (messages user/assistant) et la spec résultante (SPEC.md versionnée). Une session correspond à un seul produit/feature spécifié.
- **RG2** — Une session suit un cycle de vie à trois états : `draft` (en cours d'édition), `validated` (spec approuvée par l'utilisateur), `archived` (hors usage actif). La transition `draft → validated` est déclenchée explicitement par l'utilisateur. La transition `validated → archived` est déclenchée explicitement par l'utilisateur. Il n'existe pas de suppression physique en MVP.
- **RG3** — La SPEC.md est versionnée : chaque sauvegarde explicite par l'utilisateur crée une nouvelle version numérotée (v1, v2…). La version courante est toujours accessible. Les versions antérieures sont lisibles en lecture seule.
- **RG4** — Le fil de conversation est append-only : un message ne peut pas être modifié ou supprimé après envoi. L'ordre des messages est préservé (index de séquence).
- **RG5** — Chaque message du fil porte : un rôle (`user` ou `assistant`), un contenu textuel, un horodatage UTC, et un index de séquence au sein de la session.
- **RG6** — L'application est mono-utilisateur en MVP : pas d'authentification, pas de gestion de compte, pas de cloisonnement de données.
- **RG7** — L'intégration avec Claude (quel que soit le mécanisme retenu) doit exposer une réponse en streaming : l'utilisateur voit les tokens arriver progressivement, pas en bloc.
- **RG8** — Une session `validated` peut être exportée vers Jira via un serveur MCP : l'export crée un Epic (= spec) et N tâches enfants (= critères d'acceptation). L'export est idempotent — un re-export met à jour les items existants au lieu de dupliquer.
- **RG9** — Une session `draft` ne peut PAS être exportée vers Jira. L'action d'export n'est proposée qu'à partir de l'état `validated`.

## 4. Critères d'acceptation

- **CA1** — GIVEN l'interface est ouverte WHEN l'utilisateur saisit un titre et clique "Nouvelle session" THEN une session en état `draft` est créée et persistée, et l'utilisateur est redirigé vers la vue conversation de cette session.
- **CA2** — GIVEN une session `draft` ouverte WHEN l'utilisateur envoie un message THEN le message est affiché immédiatement dans le fil et persisté en base avec son rôle `user`, son horodatage UTC et son index de séquence correct.
- **CA3** — GIVEN un message `user` vient d'être persisté WHEN le backend interroge Claude THEN la réponse s'affiche en streaming dans l'interface (les tokens apparaissent progressivement) et le message `assistant` complet est persisté en base une fois le stream terminé.
- **CA4** — GIVEN une session `draft` avec au moins un échange WHEN l'utilisateur clique "Sauvegarder la spec" THEN le contenu Markdown courant de la SPEC.md est sauvegardé comme une nouvelle version (numéro incrémenté) et la version précédente reste consultable.
- **CA5** — GIVEN une session avec 3 versions de spec WHEN l'utilisateur navigue vers "Versions" THEN les 3 versions sont listées avec leur numéro et horodatage, et chacune est lisible en lecture seule.
- **CA6** — GIVEN une session `draft` WHEN l'utilisateur clique "Valider la spec" THEN l'état passe à `validated`, l'action est confirmée visuellement, et le bouton "Envoyer" du fil de conversation est désactivé.
- **CA7** — GIVEN une session `validated` WHEN l'utilisateur clique "Archiver" THEN l'état passe à `archived` et la session n'apparaît plus dans la liste principale (mais reste accessible via un filtre "Archivées").
- **CA8** — GIVEN l'application est redémarrée WHEN l'utilisateur ouvre la liste des sessions THEN toutes les sessions précédemment créées (avec leur état, titre et date) sont présentes, sans perte de données.
- **CA9** — GIVEN une spec de 5 000 caractères WHEN l'utilisateur clique "Sauvegarder la spec" THEN la version est persistée et une confirmation est affichée en moins de 500 ms (hors latence réseau artificielle).
- **CA10** — GIVEN le backend reçoit une erreur de l'API Claude (timeout, quota, erreur 5xx) WHEN la réponse échoue THEN un message d'erreur actionnable est affiché dans l'interface, le message `user` reste dans le fil, et aucun message `assistant` vide ou partiel n'est persisté.
- **CA11** — GIVEN la liste des sessions WHEN elle contient 20 sessions ou plus THEN la liste est paginée (10 par page maximum) et les sessions sont triées par date de dernière modification décroissante.
- **CA12** — GIVEN une session en état `validated` avec une SPEC.md contenant 5 critères d'acceptation WHEN l'utilisateur clique "Exporter vers Jira" et fournit un project key valide THEN un Epic Jira est créé (titre = session.titre, description = corps de la spec) et 5 tâches enfants sont créées (une par CA), avec leurs IDs Jira persistés en table `JiraExport`.
- **CA13** — GIVEN une session déjà exportée vers Jira (Epic existant + 5 tâches) WHEN l'utilisateur ajoute un 6ème CA, sauvegarde une nouvelle version, et re-clique "Exporter vers Jira" THEN l'Epic et les 5 tâches existants sont mis à jour (pas dupliqués), et 1 nouvelle tâche est créée pour le CA ajouté.
- **CA14** — GIVEN une session en état `draft` WHEN l'utilisateur tente d'exporter vers Jira THEN l'action est refusée (bouton désactivé ou erreur explicite) et aucun appel au MCP Jira n'est émis.
- **CA15** — GIVEN le serveur MCP Jira est indisponible (timeout, erreur de connexion) WHEN l'utilisateur déclenche un export THEN un message d'erreur actionnable est affiché, aucun item Jira partiel n'est créé, et l'état de l'export en base reste cohérent (pas de mapping orphelin).

## 5. Intégrations & dépendances

### 5.1 Intégration Claude — décision tranchée : CLI exec

**Mécanisme retenu** : le backend C# exécute le binaire `claude` (Claude Code CLI) via `System.Diagnostics.Process`, écrit le prompt sur stdin (ou via argument), et lit stdout en streaming pour relayer les tokens vers le frontend.

**Conséquences à traiter en `/forge:design`** :
- Stratégie de parsing du flux stdout (texte brut, JSON-stream, ou format structuré si exposé par Claude Code)
- Cycle de vie du process : un process par message ? par session ? pool ?
- Gestion des erreurs CLI (exit code non-zéro, binaire absent, timeout)
- Variables d'environnement et working directory du process enfant (héritage du PATH, accès aux skills `/forge:*` du user)
- Conteneurisation : risque connu — le binaire `claude` doit être disponible dans l'image (impact deploy V3+)
- Sécurité : aucune entrée user ne doit pouvoir injecter d'arguments CLI (escape strict)

**Risques résiduels acceptés** : couplage fort au binaire local, parsing potentiellement fragile, déploiement plus complexe. Ces tradeoffs sont assumés pour préserver la fidélité aux skills `/forge:*` existants sans les réécrire.

### 5.2 Persistence

- **Moteur** : MariaDB (décidé).
- **ORM** : EF Core avec migrations versionnées. Provider : `Pomelo.EntityFrameworkCore.MySql` (compatible MariaDB) — hypothèse à confirmer en `/forge:design`.
- **Entités minimales MVP** : `Session`, `Message`, `SpecVersion`, `JiraExport` (voir §5.4).

### 5.3 Frontend vers Backend

- API REST ou HTTP/SSE pour le streaming de réponse Claude.
- Le streaming de tokens (CA3) requiert Server-Sent Events ou WebSocket — à trancher en design.

### 5.4 Intégration Jira via MCP

Le backend se connecte à un **serveur MCP Jira** (Atlassian Rovo MCP, ou équivalent) pour créer **un Epic + des tâches enfants** à partir d'une SPEC.md validée. L'objectif est de matérialiser la spec en items de backlog Jira sans copier-coller manuel.

**Mécanisme** :
- Le backend C# parle au serveur MCP Jira via le protocole MCP (stdio ou HTTP selon l'implémentation du serveur retenu).
- Le mapping spec → Jira utilise par défaut :
  - 1 Epic Jira = 1 SPEC.md validée. Titre = titre de la session. Description = corps de la spec (Markdown rendu en wiki markup Jira ou en plain text — à trancher).
  - 1 Tâche Jira par critère d'acceptation (`CA1`, `CA2`, …). Titre = ligne du CA tronquée. Description = critère Given/When/Then complet. Lien parent = Epic.
- L'export est **idempotent** : un même CA n'est pas créé deux fois ; un re-export met à jour les items existants via leur ID Jira stocké en base (`JiraExport`).
- L'export est déclenché **uniquement** depuis une session en état `validated` (RG2). Pas d'export depuis une session `draft`.

**Configuration** :
- URL de l'instance Jira et identifiants/token : variables d'environnement côté backend (jamais en base, jamais en clair côté front).
- Project key Jira cible : configurable par session (champ ajouté à la création/validation de session).

## 6. Hors-scope MVP

- **Sandbox code** : zone de prototypage HTML/CSS/Angular avec rendu live (prévu V2).
- **Pipeline design, build, review, deploy** : seul `/forge:spec` est piloté en MVP. Les commandes `/forge:design`, `/forge:build`, `/forge:review`, `/forge:deploy` ne sont pas déclenchées depuis l'UI.
- **Génération de code** : aucune génération de code applicatif depuis l'interface en MVP.
- **Authentification et gestion de comptes** : pas de login, pas de RBAC, pas de multi-tenant.
- **Multi-utilisateur** : l'application est strictement mono-utilisateur en MVP.
- **Déploiement multi-environnement** : pas de pipeline CI/CD, pas de conteneurisation imposée en MVP (mais non interdit — voir ADR si réalisé).
- **Export hors-Jira** : pas d'export PDF, Markdown téléchargeable, ou ZIP des specs en MVP. Seul l'export vers Jira via MCP est en scope (voir §5.4).
- **Notifications** : pas d'alertes, emails ou webhooks en MVP.
- **Gestion des erreurs avancée** : retry automatique, circuit breaker — hors-scope MVP (CA10 couvre l'affichage de l'erreur uniquement).

## 7. Hypothèses & questions ouvertes

### Décisions tranchées (étaient ouvertes, validées par l'utilisateur)

- **D1** — Nom du produit : **Forge**.
- **D2** — Intégration Claude : **option (a) CLI exec** (le backend C# exécute le binaire `claude` et parse stdout en streaming). Voir §5.1 pour les conséquences à traiter en design.
- **D3** — Moteur de base de données : **MariaDB**. Voir §5.2.

### Hypothèses prises

- **H1** — La stack backend est .NET 8 (LTS), Clean Architecture, CQRS/MediatR, EF Core — conformément aux conventions `stack-defaults`.
- **H2** — La stack frontend est Angular v20+ avec signals — tel que décidé par l'utilisateur.
- **H3** — Le streaming de réponse Claude sera exposé via Server-Sent Events (SSE) côté backend, Angular consommant un `EventSource`. Cette hypothèse peut être invalidée si WebSocket est préféré en design.
- **H4** — "Sauvegarder la spec" est une action explicite de l'utilisateur, pas une sauvegarde automatique. L'auto-save n'est pas en scope MVP.
- **H5** — La session n'a pas de date d'expiration en MVP : toutes les sessions sont conservées indéfiniment.
- **H6** — Le contenu de la SPEC.md est stocké sous forme de texte Markdown brut dans la base. Aucun parsing ou validation du format Markdown n'est requis en MVP.
- **H7** — Les messages du fil de conversation sont stockés en table dédiée (`Message`) avec une colonne `Content` de type texte long — pas dans une colonne JSON de la table `Session`.
- **H8** — Provider EF Core pour MariaDB : `Pomelo.EntityFrameworkCore.MySql` (le plus mature pour MariaDB côté .NET). À confirmer en design.
- **H9** — Le serveur MCP Jira utilisé est l'**Atlassian Rovo MCP officiel** (équivalent : un MCP communautaire si Rovo n'est pas disponible). Cette hypothèse est à valider — voir Q4.
- **H10** — Le mapping spec → Jira est : 1 Epic = 1 spec, 1 Tâche = 1 critère d'acceptation. Pas de mapping vers des sub-tasks Jira ni vers des stories en MVP.
- **H11** — Le rendu du Markdown de la spec dans la description Jira utilise la conversion Markdown → wiki markup Jira la plus fidèle disponible (sinon plain text en fallback). À confirmer en design.

### Questions ouvertes

- **Q1 — Format de streaming** : SSE ou WebSocket pour le streaming des tokens Claude vers le frontend Angular ?
- **Q2 — Modèle Claude cible** : quel modèle Anthropic est utilisé par défaut pour les sessions (claude-sonnet-4-x, claude-opus, autre) ? Configurable ou fixe en MVP ? Ce choix peut aussi être délégué à la config Claude Code du user (cohérent avec l'intégration CLI).
- **Q3 — Contenu initial d'une session** : le "contexte initial" saisi à la création (RG1) est-il injecté comme premier message `user` ou comme un champ système séparé de la session ?
- **Q4 — Choix du serveur MCP Jira** : Atlassian Rovo MCP officiel, MCP Jira communautaire, ou serveur MCP custom dev maison ? Quelle authentification (OAuth, API token, basic) ?
- **Q5 — Cycle de vie du process `claude` (intégration CLI)** : un process par message ? par session (long-lived) ? pool de workers ? À trancher en design — impact direct sur la latence et la robustesse.
- **Q6 — Working directory et accès aux skills `/forge:*` du process enfant** : le process `claude` exécuté par le backend doit-il hériter du PATH et de la config `~/.claude/` du user qui fait tourner le backend, ou utiliser une config dédiée ? Implications de sécurité.
- **Q7 — Transition vers /forge:design** : la SPEC.md persistée en base doit-elle être ré-exportée vers le filesystem `.forge/spec/SPEC.md` pour alimenter les commandes design/build ultérieures ? Si oui, ce mécanisme est à spécifier en V3.
- **Q8 — Granularité de l'export Jira** : l'utilisateur peut-il personnaliser le mapping (ex : choisir entre "1 tâche par CA" et "1 story + sub-tasks") avant l'export, ou le mapping est-il fixe en MVP ?

---

## Roadmap post-MVP

- **V2 — Sandbox code** : zone de prototypage HTML/CSS/Angular avec rendu live liée à une session de spec.
- **V3 — Pipeline design + build** : pilotage de `/forge:design` (ADRs) et `/forge:build` (génération de code) depuis l'UI, avec artefacts persistés.
- **V4 — Review + deploy** : intégration `/forge:review` (rapport qualité) et `/forge:deploy` (pipeline CI/CD déclenché depuis l'UI).
- **V5 — Multi-utilisateur** : authentification, RBAC, cloisonnement des sessions par utilisateur.
