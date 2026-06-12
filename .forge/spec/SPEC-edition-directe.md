# SPEC — Édition directe de la spec par Claude depuis le chat

> Évolution majeure de Forge. SPEC distincte de `SPEC.md` (qui couvre le MVP initial déjà livré).

## Objectif

Transformer la Forge d'un chat-qui-répond en chat-qui-construit-la-spec.

Aujourd'hui, Claude apporte des réponses dans la conversation et l'utilisateur doit recopier/intégrer manuellement dans SPEC.md (via les boutons "→ Spec (remplacer/ajouter)"). L'objectif est que Claude **modifie directement le SPEC.md courant** pendant la discussion, en proposant des diffs visibles, acceptables ou rejetables par l'utilisateur. Le chat devient un outil de pilotage de la spec, pas une zone de réponses parallèles.

## Périmètre MVP

**Dans le scope :**
- Mode "édition directe" : Claude propose des modifications structurées du SPEC.md (ajout/remplacement/suppression de sections) à chaque tour de conversation pertinent
- Affichage d'un diff visuel (avant/après) avant application
- Accepter / Rejeter / Modifier chaque proposition de diff
- L'historique de conversation reste lié à la version de spec produite
- Le chat reste possible pour des questions de cadrage (Claude doit savoir quand poser une question vs quand éditer)

**Hors scope MVP :**
- Édition multi-fichiers (prototype, ADR)
- Édition collaborative multi-utilisateurs
- Auto-versioning à chaque diff accepté (utilise le système de versioning existant manuel)

## Règles métier

- **RG1** — Chaque message utilisateur peut déclencher soit une question de cadrage, soit une proposition de modification du SPEC.md, jamais les deux dans le même tour
- **RG2** — Une proposition de modification est toujours présentée sous forme de diff (sections ajoutées / modifiées / supprimées clairement identifiées)
- **RG3** — Aucune modification n'est appliquée au SPEC.md sans action explicite de l'utilisateur (Accepter)
- **RG4** — L'utilisateur peut Rejeter une proposition : elle est marquée comme rejetée dans l'historique mais n'altère pas le SPEC.md
- **RG5** — L'utilisateur peut éditer le diff proposé avant de l'accepter
- **RG6** — Claude doit toujours travailler sur la version courante du SPEC.md (lecture avant chaque proposition)
- **RG7** — Le statut courant de la spec (`draft`, `review`, etc.) conditionne la possibilité d'édition : en statut `frozen` ou équivalent, les propositions sont bloquées
- **RG8** — Une proposition de modification doit respecter la structure canonique d'une SPEC.md (sections : Objectif, Périmètre, Règles métier, Critères d'acceptation, Hors-scope, Hypothèses, Questions ouvertes)

## Critères d'acceptation (Given/When/Then)

- **CA1** — GIVEN un SPEC.md existant en statut `draft` WHEN l'utilisateur envoie un message ajoutant une nouvelle règle métier THEN Claude propose un diff visible ajoutant cette règle dans la section "Règles métier" sans toucher au reste
- **CA2** — GIVEN une proposition de diff affichée WHEN l'utilisateur clique "Accepter" THEN le SPEC.md est mis à jour avec exactement le contenu du diff et un message de confirmation s'affiche
- **CA3** — GIVEN une proposition de diff affichée WHEN l'utilisateur clique "Rejeter" THEN le SPEC.md reste inchangé et la proposition est marquée "rejetée" dans l'historique de conversation
- **CA4** — GIVEN une proposition de diff affichée WHEN l'utilisateur modifie le contenu du diff puis clique "Accepter" THEN le SPEC.md est mis à jour avec la version modifiée par l'utilisateur
- **CA5** — GIVEN un message utilisateur ambigu ou incomplet WHEN Claude ne peut pas produire un diff fiable THEN Claude pose une question de cadrage sans proposer de modification
- **CA6** — GIVEN un SPEC.md en statut `frozen` WHEN l'utilisateur tente de discuter pour modifier la spec THEN Claude indique que la spec est verrouillée et ne propose aucun diff
- **CA7** — GIVEN une conversation en cours WHEN l'utilisateur recharge la Forge THEN la conversation et l'état du SPEC.md sont restaurés à l'identique
- **CA8** — GIVEN une proposition acceptée WHEN l'utilisateur consulte l'historique de la conversation THEN le diff appliqué reste visible et tracé dans la conversation

## Hors-scope MVP

- Édition automatique sans confirmation utilisateur
- Édition simultanée Prototype + ADR
- Suggestions multiples en parallèle (1 seule proposition active à la fois)
- Rollback granulaire d'un diff déjà appliqué (utilise le versioning global existant)
- Détection automatique de conflits si l'utilisateur édite le SPEC.md manuellement pendant que Claude prépare un diff — **traité différemment via baseSpecHash** (cf. D2)

## Hypothèses prises

- **H1** — Le SPEC.md actuel est stocké comme un fichier unique modifiable côté front (pas de base de données structurée par section)
- **H2** — Le système de versioning existant fonctionne au niveau "snapshot du fichier complet" et reste déclenché manuellement par l'utilisateur, pas automatiquement par les diffs acceptés
- **H3** — Claude a accès en lecture au contenu courant du SPEC.md à chaque tour (injecté dans le contexte système)
- **H4** — L'UI actuelle peut accueillir un composant "diff viewer" à côté ou au-dessus du chat
- **H5** — Le format de diff sera structuré (JSON décrivant les opérations : add_section, replace_section, append_to_section, delete_section) plutôt qu'un diff textuel brut, pour fiabiliser l'application

## Décisions tranchées (questions ouvertes → choix architecturaux)

> Tranchées par l'orchestrateur le 2026-06-08 sur la base d'un échange avec l'utilisateur. Ces décisions remplacent les Q1-Q5 initiales et seront ré-articulées en ADRs lors de `/forge:design`.

### D1 — Versioning manuel conservé (réponse à Q1 initiale)

L'auto-versioning à chaque diff accepté est **rejeté**. On conserve le versioning manuel actuel (`SpecVersion` immutable déclenché par "Sauvegarder", cf. ADR-006 du MVP initial).

**Justification** : 10 diffs acceptés = 10 versions polluerait la liste sans information sémantique. La version doit rester un checkpoint conscient.

**Nuance UX** : afficher un compteur passif "N diffs depuis dernière version" comme nudge à l'utilisateur. Non bloquant.

### D2 — Conflit édition manuelle : **invalider** la proposition (réponse à Q2 initiale)

Si l'utilisateur édite la textarea spec pendant qu'une proposition Claude est en attente, la proposition est **invalidée** au moment de l'accept.

**Mécanisme** : chaque proposition Claude embarque un `baseSpecHash` (SHA-256 du contenu spec au moment où le diff a été généré). À l'accept :
- Si `baseSpecHash == currentSpecHash` → applique
- Si différent → bloque avec message *"La spec a changé manuellement depuis cette proposition. Redemande à Claude de regénérer."*

**Pattern** : optimistic concurrency. 1 colonne `BaseSpecHash` sur la table des propositions + 1 check au accept.

### D3 — Affichage du diff : **revue inline par changement dans le panneau Spécification** (révisé — voir ADR-018)

> **Révision (ADR-018)** : l'affichage initialement prévu « inline dans le chat » a évolué. Le diff s'affiche désormais **dans le panneau Spécification**, sous forme de **revue inline par changement** : la spec courante est rendue par sections, chaque changement proposé apparaît à sa place — **encadré vert = ajout**, **encadré rouge = suppression**, une **modification** étant décomposée en rouge (ancien) + vert (nouveau). Chaque changement se traite individuellement (**Garder / Supprimer**, + Éditer pour le texte ajouté) ; il n'y a pas de bouton global. Quand tous les changements sont tranchés, le commit part automatiquement (accept du sous-ensemble gardé, ou reject si rien n'est gardé). Le chat affiche une bannière renvoyant vers le panneau. La cohabitation frappe libre + suggestions (vrai Google Docs) est reportée en V2.

*(Historique)* Décision initiale : le diff apparaissait comme un type spécial de message assistant dans la conversation, avec 3 boutons (Accept / Reject / Edit). Justification d'alors : la conversation EST le pilote.

### D4 — Multi-sections par diff **autorisé** (réponse à Q4 initiale)

Une proposition peut contenir **plusieurs opérations atomiques regroupées** (ajout d'une RG + d'un CA + modification de l'objectif dans un même diff).

**Justification** : naturel ("ajoute RG8 et CA8 qui la teste" est un acte cohérent). L'utilisateur peut **éditer le diff** avant accept (RG5) pour ne garder que certaines ops.

### D5 — Accept **silencieux** sans commentaire (réponse à Q5 initiale)

Le bouton "Accepter" applique le diff sans demander de justification.

**Justification** : friction massive sinon. L'historique du chat contient déjà le contexte (user a demandé X, Claude a proposé Y, user a accepté). CA8 couvre la traçabilité.

### D6 — Format du diff : **JSON structuré** (validation de H5)

H5 est **confirmée comme décision**. Format des opérations :

```json
{
  "baseSpecHash": "<sha256 du SPEC.md de base>",
  "operations": [
    { "op": "add_section",       "name": "Règles métier",  "position": "after:Périmètre MVP", "content": "..." },
    { "op": "replace_section",   "name": "Objectif",        "content": "..." },
    { "op": "append_to_section", "name": "Règles métier",  "content": "- **RG8** — ..." },
    { "op": "update_item",       "section": "Règles métier", "id": "RG7", "content": "..." },
    { "op": "delete_item",       "section": "Critères d'acceptation", "id": "CA3" }
  ]
}
```

**Justification** : application fiable côté frontend (AST de la spec, pas regex sur texte), validation Claude (rejet d'un JSON malformé ou d'un `id` introuvable), UI riche (badges +/~/−), diff sémantique (`update_item RG7` > diff de 3 lignes textuelles).

**Fallback dégradé** : si Claude produit un JSON invalide, on traite la sortie comme `replace_section` global (= comportement actuel "→ Spec (remplacer)"). Pas de blocage en cas de défaut LLM.

**Coût** : system prompt grossit (~500 tokens de schéma à expliquer à Claude). Frontend doit avoir un **spec renderer** capable d'identifier sections (`## `) et items (`RG\d+`, `CA\d+`) par convention nommée.
