# DEC-20260608-0900 — Diff appliqué sur Session.CurrentSpecContent, pas sur une nouvelle SpecVersion

**Date** : 2026-06-08 09:00
**Contexte** : Feature "Édition directe de la spec par Claude" (SPEC-edition-directe.md). Décision D1 dit "auto-versioning à chaque diff accepté est rejeté" (cohérent avec ADR-006). Mais où stocker la spec courante éditée par les diffs entre deux sauvegardes manuelles ?
**Décision** : Ajout d'un champ `Session.CurrentSpecContent` (string nullable, mappé en `longtext` MariaDB). Chaque `Accept` de proposition met à jour ce champ, sans créer de `SpecVersion`. Le bouton "Sauvegarder la spec" continue à créer une `SpecVersion` immutable (snapshot manuel) à partir du `CurrentSpecContent` courant.
**Alternatives écartées** :
- **Créer une `SpecVersion` à chaque diff accepté** : contredit D1 (10 diffs = 10 versions polluent l'historique sans information sémantique). La version doit rester un checkpoint conscient.
- **Stocker uniquement en mémoire côté frontend** : casse la persistance entre sessions browser, et empêche le backend de calculer le `baseSpecHash` côté serveur de manière fiable.
- **Réutiliser le champ `Title` ou `InitialContext` existants** : sémantique incompatible (le titre est court, l'initialContext est borné à 4000 chars).
**Lien** : SPEC-edition-directe.md (D1), ADR-006 amendé, ADR-011, ADR-016
