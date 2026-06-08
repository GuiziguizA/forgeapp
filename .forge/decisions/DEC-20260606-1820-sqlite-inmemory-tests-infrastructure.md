# DEC-20260606-1820 — SQLite InMemory pour les tests Infrastructure

**Date** : 2026-06-06 18:20
**Contexte** : Les tests `Forge.Infrastructure.Tests` doivent valider les contraintes EF Core (UNIQUE, FK, tri) sans dépendance réseau ni MariaDB local.
**Décision** : Utiliser `Microsoft.EntityFrameworkCore.Sqlite` en mode `:memory:` avec une `SqliteConnection` maintenue ouverte pendant la durée du test (pas le provider EF InMemory).
**Alternatives écartées** :
- EF Core InMemory provider : ne respecte pas les contraintes SQL (UNIQUE, FK) — interdit par ADR-002 / engineering-standards
- Testcontainers MariaDB : fiabilité maximale mais nécessite Docker et alourdit le pipeline CI ; hors-scope pour ce sous-build
**Lien** : ADR-002
