# ADR-016 — RG7 : statut "frozen" et gestion des propositions

**Statut** : Accepté  
**Date** : 2026-06-08  
**Décisions de référence** : RG7 (statut frozen bloque les propositions), CA6 (spec frozen → Claude indique verrouillé)

---

## Contexte

RG7 stipule que certains statuts de session bloquent la possibilité d'édition (propositions de diff). La spec mentionne `frozen` ou "équivalent". Le MVP `Session` possède trois statuts (`Draft`, `Validated`, `Archived` — ADR-010). Faut-il ajouter un nouveau statut `Frozen` ou réutiliser `Validated` comme équivalent ?

---

## Décision

**Réutiliser `SessionStatus.Validated` comme équivalent de "frozen" pour les propositions.**

Aucun nouveau statut, aucune modification de l'enum `SessionStatus`. La règle est simple :

> Les propositions (et les envois de message en général) sont bloqués si `session.Status != Draft`.

Ce guard existe déjà dans `SessionDetailComponent` (`[disabled]="session()!.status !== 'Draft'"`) et dans `MessagesController` (vérification du statut avant stream). Il est étendu à :
- `ApplySpecProposalCommand` : guard `session.Status == Draft`, sinon `DomainException("Cannot apply proposal on a non-Draft session.")`
- `SpecProposalCardComponent` : input `disabled` = true si `session.Status !== 'Draft'`

**CA6 — Message UI** : quand `session.Status == Validated` (ou Archived), la zone de conversation affiche un bandeau visible : "Cette session est validée. Pour modifier la spec, créez une nouvelle session." Aucune proposition n'est générée par Claude car l'envoi de message est déjà bloqué.

---

## Justification

**Cohérence avec le MVP** : la transition `Draft → Validated` est déjà le signal "la spec est prête" (ADR-010). `Validated` signifie "figée pour la revue et l'export Jira". C'est sémantiquement aligné avec "frozen pour l'édition".

**Pas d'état supplémentaire** : ajouter `Frozen` dans l'enum introduirait une nouvelle transition à documenter (`Draft → Frozen`, ou `Validated → Frozen` ?), une nouvelle migration de colonne `status`, et une complication des guards qui distingueraient `Frozen` de `Validated` sans bénéfice métier clair pour le MVP.

**Symétrie avec le guard MVP** : le composant `SessionDetailComponent` désactive déjà le textarea de message si `status !== 'Draft'`. La feature "édition directe" ne fait qu'étendre ce guard aux propositions. Aucune surface nouvelle à surveiller.

**`Archived` est également bloquant** : par construction, `Archived` est post-`Validated`, donc également non-`Draft`. Les propositions sont implicitement bloquées pour les sessions archivées sans code additionnel.

**Sémantique de "frozen" dans la spec** : RG7 dit "en statut `frozen` ou équivalent". `Validated` est bien cet équivalent. La spec ne définit pas `frozen` comme un statut distinct.

---

## Alternatives écartées

- **Nouveau statut `Frozen`** : ajoute une transition (`Draft → Frozen`) qui ne correspond à aucun use case MVP. `Frozen` serait équivalent à `Validated` sans distinction utile. Crée de la confusion sur la différence entre "valider" (export Jira) et "geler" (bloquer édition). Écarté.
- **Champ booléen `IsEditable` sur `Session`** : over-complexification. Un booléen orthogonal au statut crée des états incohérents (`IsEditable=false` + `Status=Draft`). Écarté.
- **Blocage partiel** (propositions bloquées mais envoi de message autorisé) : créerait un cas où l'utilisateur peut poser des questions à Claude mais Claude ne peut pas proposer de diff. Comportement confus — autant tout bloquer. Écarté.

---

## Impact

**Sur le code** :
- `Session.cs` : aucune modification de l'enum ni de l'entité
- `ApplySpecProposalCommand` : ajout d'un guard `session.Status != SessionStatus.Draft → DomainException`
- `SpecProposalCardComponent` : input `[disabled]` propagé depuis `SessionDetailComponent`
- `SessionDetailComponent` : ajout d'un bandeau conditionnel si `session()!.status !== 'Draft'`

**Sur le déploiement** : aucune migration de base de données. La colonne `status` de la table `sessions` couvre déjà tous les cas.

**Sur les tests** :
- Test `ApplySpecProposalCommand` : session en status `Validated` → `DomainException` levée
- Test E2E : session validée → bouton "Accepter" grisé dans la `SpecProposalCard`

**Sur la sécurité** : le guard est côté backend (Application layer). Un attaquant qui bypasse le frontend et appelle `POST /proposals/{id}/accept` sur une session Validated reçoit une 400 avec `DomainException`. Protection suffisante pour un MVP mono-utilisateur.
