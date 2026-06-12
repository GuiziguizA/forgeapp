# ADR-018 — Revue inline par changement (édition directe de la spec)

**Statut** : Accepté
**Date** : 2026-06-10
**Décisions de référence** : D3 (affichage du diff — révisé), D4 (multi-ops par proposition), RG5 (édition avant accept)
**Supersede partiellement** : ADR-014 (UI carte de proposition inline dans le chat)

---

## Contexte

La feature « édition directe » affichait initialement le diff d'une proposition comme une carte de revue séparée (ADR-014, D3 « inline dans le chat »), puis dans un composant de revue « merge-request » qui remplaçait l'éditeur de spec : changements color-codés vert (ajout) / rouge (suppression) / **jaune (modification)**, cochés Gardé/Retiré, puis un **bouton global « Appliquer la sélection »** déclenchant un accept tout-ou-rien.

L'utilisateur veut une expérience type Google Docs, **directement sur la spec** : chaque changement proposé apparaît à sa place, traité **individuellement**, ajouts en vert et suppressions en rouge, sans bouton global, avec un retour visuel immédiat.

---

## Décision

**Revue inline par changement dans le panneau Spécification, avec commit groupé automatique.**

1. **Affichage inline** : la spec courante est rendue par sections ; chaque changement proposé est attaché à sa section et rendu en place — **encadré vert = ajout**, **encadré rouge = suppression**. Une **modification** (replace_section / update_item) est **décomposée** en bloc rouge (ancien texte) + bloc vert (nouveau texte). Plus d'état jaune.
2. **Traitement individuel** : chaque changement porte **Garder** / **Supprimer** (+ **Éditer** sur le texte ajouté éditable). Pas de bouton global « Appliquer ».
3. **Commit automatique groupé** : quand **tous** les changements de la proposition sont tranchés, le front émet automatiquement :
   - `accept(editedOperationsJson)` avec le sous-ensemble **gardé** (ordre d'origine préservé, éditions inline reportées) — ou `accept(null)` si tout est gardé sans édition ;
   - `reject()` si **aucun** changement n'est gardé.
4. **Édition libre suspendue pendant la revue** : tant qu'une proposition est en cours, le textarea d'édition libre de la spec n'est pas affiché. Hors proposition, le textarea reste pleinement éditable (couvre « modifier directement la spec »).

---

## Justification

**Aucun changement backend.** Le commit groupé réutilise l'`ApplySpecProposalCommand` existant (endpoint `accept` avec `editedOperationsJson`). Comme la spec n'est pas modifiée pendant la revue (édition libre suspendue), le contrôle de concurrence optimiste `BaseSpecHash` reste valide au moment du commit.

**Pas de risque d'ordre.** Le piège d'une application réellement op-par-op (des opérations positionnellement dépendantes — ex. `add_section` puis `append_to_section` — appliquées dans le désordre échouent ou divergent) est évité : `SpecOperationApplier.Apply` applique le sous-ensemble gardé **en une seule passe transactionnelle**, dans l'ordre de génération.

**Retour immédiat perçu.** Pour un usage mono-utilisateur, l'aperçu visuel par changement (carte « gardé » / « supprimé ») est équivalent à une application immédiate ; la seule différence — l'écriture en base groupée en fin de revue — est invisible pour l'utilisateur.

**Modèle mental simple.** « Vert = on ajoute, rouge = on enlève, je garde ou je jette chaque morceau » est plus direct que trois couleurs + un bouton global.

---

## Alternatives écartées

- **Application réellement op-par-op en base** (un endpoint `/operations/{i}/apply` par changement, colonne `ResolvedOperationsCount`, endpoint `discard`) : plus fidèle au « écrit en base à chaque clic », mais introduit le risque d'ordre sur les ops dépendantes, de nouveaux endpoints, une migration, et un cycle de vie de proposition plus complexe. Sur-ingénierie pour un MVP mono-utilisateur. Écartée.
- **Vrai Google Docs (frappe libre simultanée + suggestions inline en contenteditable)** : cohabitation frappe/encadrés très coûteuse (rendu riche, gestion du curseur, invalidation du `BaseSpecHash`). Reportée en V2.
- **Conserver le 3e état jaune pour les modifications** : moins lisible que la décomposition rouge+vert demandée. Écartée.
- **Conserver le bouton global « Appliquer la sélection »** : contredit le traitement individuel souhaité. Remplacé par le commit automatique quand tout est tranché (un raccourci « Tout rejeter » est conservé).

---

## Impact

**Sur le code** (frontend uniquement) :
- `spec-diff-review.component.ts` : refonte — résolution par changement (`'kept' | 'removed'`), boutons Garder/Supprimer par carte, modification rendue rouge+vert, suppression du bouton global, commit auto (`finalizeIfComplete`).
- `session-detail.component.ts` : bannière chat adaptée ; handlers `acceptProposal`/`rejectProposal` inchangés.
- Tests : `spec-diff-review.component.spec.ts` réécrit (Garder/Supprimer, commit auto, pas de jaune ni de bouton global).

**Sur le backend** : aucun. `accept` (avec sous-ensemble) et `reject` réutilisés tels quels.

**Sur le déploiement** : aucune migration.

**Limite connue** : l'édition libre au clavier de la spec est suspendue pendant une revue (le texte ajouté reste éditable via « Éditer »). Cohabitation complète reportée en V2.
