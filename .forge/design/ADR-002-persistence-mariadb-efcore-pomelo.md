# ADR-002 — Persistence MariaDB + EF Core 8 + provider Pomelo

**Statut** : Accepté  
**Date** : 2026-06-06

## Contexte

La spec (§5.2, D3, H1, H8) fixe MariaDB comme moteur et EF Core comme ORM avec le provider Pomelo. Cette décision est tranchée. Ce qui reste à préciser : les conventions de schéma, la gestion des migrations, et les contraintes spécifiques à MariaDB vs SQL Server.

## Décision

On utilise EF Core 8 avec `Pomelo.EntityFrameworkCore.MySql` (dernière version stable compatible .NET 8) en mode `ServerVersion.AutoDetect`. Les migrations sont versionnées dans `Forge.Infrastructure/Migrations/` et nommées `YYYYMMDDHHMMSS_Description`. Les noms de colonnes sont en snake_case via `UseSnakeCaseNamingConvention()`. Les entités `SpecVersion` et `Message` n'exposent pas de méthode `Update` dans leurs repositories — l'immuabilité est enforced au niveau C#, pas uniquement DDL.

## Justification

**Pomelo** est le provider EF Core le plus mature pour MariaDB côté .NET. Il supporte correctement les types `LONGTEXT`, `DATETIME(6)`, les migrations auto-générées, et l'auto-détection de version serveur. Le provider officiel Microsoft MySql.Data ne supporte pas MariaDB de façon fiable.

**Snake_case** : MariaDB est case-sensitive en mode Linux sur les noms de tables/colonnes selon la configuration `lower_case_table_names`. Snake_case est la convention universelle MySQL/MariaDB et évite les surprises cross-platform.

**Migrations versionnées** : nécessaire pour tracer l'évolution du schéma (pattern établi dans `[[Aparte - Reservation BestAvailable COCO-995]]` — migration nommée `20260519142131_COCO-995_AddReservationTables`). Les migrations sont rejouées à chaque déploiement via `MigrateAsync` au démarrage.

**Immuabilité repository** : `SpecVersion` n'a pas de méthode `Update` — si une mise à jour est tentée par erreur, le compilateur refuse. Cela encode la règle RG3 (versions en lecture seule) sans dépendre d'une contrainte DDL qui ne serait vérifiée qu'à l'exécution.

## Alternatives écartées

- **Dapper** : plus léger, mais les migrations et le tracking des entités sont à gérer manuellement. Surcoût pour un MVP avec 4 entités. Peut être introduit plus tard pour les requêtes read-only critiques.
- **PostgreSQL** : hors-scope, MariaDB est décidé (D3).
- **SQLite** : adapté pour les tests, pas pour un déploiement production avec des données persistantes entre redémarrages.
- **Provider Oracle MySql.Data** : moins mature côté .NET pour MariaDB, historique de bugs avec EF Core. Pomelo est le choix de facto de la communauté .NET + MariaDB.

## Impact

- **Sur le code** : `ForgeDbContext` hérite de `DbContext`. `UpdatedAt` est mis à jour via override de `SaveChangesAsync`. Chaque entité a un `EntityTypeConfiguration` séparé dans `Forge.Infrastructure/Configurations/`.
- **Sur le déploiement** : nécessite une instance MariaDB accessible. En développement : Docker Compose avec image `mariadb:11`. `MigrateAsync()` au démarrage applique les migrations manquantes.
- **Sur la sécurité** : la connection string est injectée via `IConfiguration` → variable d'environnement `MARIADB_CONNECTION_STRING`. Jamais en clair dans `appsettings.json` commité.
- **Sur la perf** : les index critiques sont définis dans les `EntityTypeConfiguration` (pas en attributs). `(SessionId, SequenceIndex)` sur `Message`, `(SessionId, VersionNumber DESC)` sur `SpecVersion`, `(Status, UpdatedAt DESC)` sur `Session`, `(SessionId, CaIndex)` sur `JiraExport`.
- **Sur les tests** : `UseInMemoryDatabase` pour les tests unitaires (EF Core InMemory provider), `TestContainers` (MariaDB container) pour les tests d'intégration EF.

## Suivi

- [ ] Confirmer la version Pomelo compatible avec .NET 8 et MariaDB 11 (tester `ServerVersion.AutoDetect`)
- [ ] Vérifier le comportement de `LONGTEXT` avec Pomelo pour les colonnes `Content` (Message, SpecVersion)
- [ ] Décider si `MigrateAsync` au démarrage est acceptable en prod ou si on préfère un job de migration séparé
- [ ] Confirmer que `lower_case_table_names` est configuré de façon cohérente en dev et prod
