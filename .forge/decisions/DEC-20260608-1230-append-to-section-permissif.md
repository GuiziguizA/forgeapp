# DEC-20260608-1230 — `append_to_section` permissif (crée la section si absente)

**Date** : 2026-06-08 12:30
**Contexte** : Runtime test du sub-build B/C. Claude produit régulièrement des `append_to_section` sur des sections qui n'existent pas (cas typique : spec courante vide, Claude ignore la consigne du system prompt "produis des add_section si la spec est vide" — risque R1 d'ADR-013 confirmé). Conséquence : `SpecOperationException("Section 'X' not found")` à chaque tentative d'accept, expérience utilisateur dégradée, obligation d'éditer le JSON à la main.
**Décision** : `SpecOperationApplier.ApplyAppendToSection` devient permissif. Si la section ciblée n'existe pas, on délègue à `ApplyAddSection` (avec position implicite `end`) plutôt que de lever une exception. Sémantique "mkdir -p" / "ensureFile" courante dans les outils CLI.
**Alternatives écartées** :
- **Renforcer le system prompt avec des exemples explicites de "spec vide → add_section"** : fragile, dépend de la discipline de Claude. Pas testable en CI.
- **Rendre `update_item` permissif aussi (créer l'item s'il est absent)** : sémantique surprenante, l'utilisateur a demandé une modification d'un item connu, créer un item ex-nihilo masque une vraie erreur. Conservé strict.
- **Rendre `replace_section` permissif** : même raison, l'utilisateur voulait remplacer un contenu existant. Conservé strict.
**Lien** : ADR-012 (5 opérations JSON-ops), ADR-013 risque R1, ADR-015 (algorithme SpecOperationApplier), SPEC-edition-directe CA2/CA4
**Impact tests** : 2 tests ajoutés (`Apply_AppendToSection_OnUnknownSection_CreatesSectionInstead`, `Apply_AppendToSection_OnEmptySpec_CreatesAllRequestedSections`). Les 9 tests existants de `SpecOperationApplierTests` restent verts.
