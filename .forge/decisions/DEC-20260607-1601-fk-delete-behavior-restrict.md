# DEC-20260607-1601 — DeleteBehavior.Restrict pour les FK Session → tables filles

**Date** : 2026-07-06 16:01
**Contexte** : Correction 1 du sprint QA — ajout des contraintes FK manquantes sur `messages`, `spec_versions`, `jira_exports` vers `sessions`.
**Question** : Choisir entre `DeleteBehavior.Cascade` et `DeleteBehavior.Restrict` (ou `NoAction`).

**Décision** : `DeleteBehavior.Restrict`

**Justification** :
- La spec RG2 stipule "Il n'existe pas de suppression physique en MVP". Personne ne supprime de session.
- Cascade fonctionnerait (puisqu'aucune suppression n'est déclenchée), mais envoie un signal sémantique erroné : il suggère qu'une suppression de session est un cas prévu.
- Restrict rend explicite l'invariant : toute tentative de suppression d'une session parente échouera au niveau SQL, révélant immédiatement un bug de code non anticipé plutôt que de silencieusement effacer des données liées.
- NoAction aurait le même effet de blocage mais est moins explicite dans la sémantique EF Core.

**Alternatives écartées** :
- `Cascade` : défensif dans un sens, mais trompeur et dangereux si RG2 venait à évoluer sans mise à jour des FK.
- `NoAction` : équivalent à Restrict sur MariaDB/InnoDB, mais Restrict est plus idiomatique EF Core.

**Lien** : RG2, migration `AddForeignKeys`
