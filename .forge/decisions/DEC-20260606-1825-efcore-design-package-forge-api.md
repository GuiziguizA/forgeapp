# DEC-20260606-1825 — Ajout de Microsoft.EntityFrameworkCore.Design dans Forge.Api

**Date** : 2026-06-06 18:25
**Contexte** : La commande `dotnet ef migrations add` avec `--startup-project src/Forge.Api` échouait car EF Core Tools cherche `Microsoft.EntityFrameworkCore.Design` dans le startup project.
**Décision** : Ajouter `Microsoft.EntityFrameworkCore.Design` (PrivateAssets=all) dans `Forge.Api.csproj` et lancer la migration sans `--startup-project` (EF Core utilise alors la `IDesignTimeDbContextFactory` du projet `--project` directement).
**Alternatives écartées** :
- Ajouter le package dans `Forge.Infrastructure.csproj` uniquement : déjà présent via `Tools` mais le startup project reste requis par le tooling EF Core
- Créer un projet dédié `Forge.Migrations` : surcoût non justifié pour un MVP 4-tables
**Lien** : ADR-002
