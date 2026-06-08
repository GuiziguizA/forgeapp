# ADR-010 — Découpage solution .NET : projets et dépendances

**Statut** : Accepté  
**Date** : 2026-06-06

## Contexte

La spec (H1) fixe .NET 8, Clean Architecture, CQRS/MediatR. Le découpage précis des projets .NET (quels assemblies, quels noms, quelles dépendances entre projets) n'est pas encore défini. Ce découpage structure tous les fichiers de code à venir.

## Décision

La solution `Forge.sln` contient les projets suivants :

**Projets applicatifs** :

| Projet | Type | Dépendances |
|--------|------|-------------|
| `Forge.Domain` | Class Library | aucune (pas de NuGet tiers) |
| `Forge.Application` | Class Library | `Forge.Domain`, `MediatR`, `FluentValidation` |
| `Forge.Infrastructure` | Class Library | `Forge.Application`, `Forge.Domain`, EF Core, Pomelo, Serilog |
| `Forge.Api` | ASP.NET Core Web API | `Forge.Application`, `Forge.Infrastructure` (DI seulement) |

**Projets de test** :

| Projet | Type | Dépendances |
|--------|------|-------------|
| `Forge.Domain.Tests` | xUnit | `Forge.Domain` |
| `Forge.Application.Tests` | xUnit | `Forge.Application`, NSubstitute |
| `Forge.Infrastructure.Tests` | xUnit | `Forge.Infrastructure`, EF Core InMemory |
| `Forge.Api.Tests` | xUnit | `Forge.Api`, `WebApplicationFactory` |
| `Forge.Integration.Tests` | xUnit | tous (opt-in, non exécutés en CI standard) |

**Convention de nommage** : namespaces racines = `Forge.Domain`, `Forge.Application`, `Forge.Infrastructure`, `Forge.Api`. Les sous-namespaces suivent la structure de dossiers.

**NuGet clés par projet** :
- `Forge.Domain` : aucun
- `Forge.Application` : `MediatR 12.x`, `FluentValidation 11.x`
- `Forge.Infrastructure` : `Pomelo.EntityFrameworkCore.MySql 8.x`, `Microsoft.EntityFrameworkCore.Tools 8.x`, `Serilog.AspNetCore`, `Markdig` (conversion Markdown)
- `Forge.Api` : `Swashbuckle.AspNetCore` (OpenAPI), `Microsoft.AspNetCore.OpenApi`

## Justification

**Clean Architecture stricte** : le graphe de dépendances est acyclique et orienté vers le domaine. `Forge.Api` référence `Forge.Infrastructure` uniquement pour enregistrer les implémentations dans le container DI — c'est l'exception documentée dans Clean Architecture (composition root). Les handlers MediatR dans `Forge.Application` ne connaissent pas `Forge.Infrastructure`.

**`Forge.Api` référence `Forge.Infrastructure` pour le DI seulement** : ce pattern est établi dans tous les projets Aparte (voir `[[Aparte - Reservation BestAvailable COCO-995]]` — `Service.csproj` référence `BusinessLayer` + `Domain` + `Persistence`). La séparation est respectée : les controllers appellent MediatR, pas les repositories directement.

**Un projet de test par couche** : chaque couche est testable isolément. `Forge.Api.Tests` utilise `WebApplicationFactory<Program>` avec fake `IClaudeRunner` et fake `IJiraMcpClient` enregistrés dans le container de test. `Forge.Integration.Tests` est le seul projet qui teste les vraies implémentations Infrastructure.

**`FluentValidation` dans Application** : les validateurs de commandes (ex. `CreateSessionCommandValidator`) vivent dans `Forge.Application`. Le pipeline MediatR inclut un `ValidationBehavior<TRequest, TResponse>` qui lève une `ValidationException` convertie en 422 par le handler d'erreurs global.

**Pas de projet `Forge.Contracts`** : en MVP mono-utilisateur sans client externe, les DTOs de requête/réponse vivent dans `Forge.Api` (records C#). Si un client externe apparaît (V3+), on crée un `Forge.Contracts` NuGet package à ce moment-là.

## Alternatives écartées

- **Monorepo unique (tout dans `Forge.Api`)** : possible pour un très petit projet, mais rend les tests unitaires difficiles (tout est couplé) et ne prépare pas les extensions futures (V3 : agents supplémentaires, services séparés).
- **`Forge.Contracts` projet dès le MVP** : prématuré — pas de client externe en MVP. On le crée quand le besoin apparaît.
- **Vertical Slices** (un dossier par feature, sans couches) : moins lisible pour une architecture à plusieurs intégrations externes (claude CLI + MCP Jira). Les couches horizontales rendent les frontières explicites.
- **Separate microservices** (Forge.ClaudeService, Forge.JiraService) : sur-ingénierie radicale pour MVP mono-utilisateur. Un monolithe modulaire est la bonne première étape.

## Impact

- **Sur le code** : la structure de fichiers est figée par ce découpage. Tout écart (ex. un repository dans `Forge.Application`) est un bug d'architecture à corriger en review.
- **Sur le déploiement** : `dotnet publish Forge.Api` produit un seul artefact deployable. Les migrations EF sont dans l'assembly `Forge.Infrastructure` et sont appliquées via `context.Database.MigrateAsync()` au démarrage de `Forge.Api`.
- **Sur la sécurité** : `Forge.Domain` n'a aucune dépendance externe — impossible d'introduire une vulnérabilité par un NuGet tiers dans la couche la plus critique.
- **Sur la perf** : aucun impact direct. Le nombre de projets n'affecte pas la performance runtime.
- **Sur les tests** : les tests de chaque couche compilent et s'exécutent indépendamment. `FORGE_BUILD_CMD=dotnet build -warnaserror` et `FORGE_TEST_CMD=dotnet test` (définis dans `settings.json`) s'appliquent à la solution complète.

## Suivi

- [ ] Créer la structure de répertoires `.forge/design/solution-structure.md` détaillant les dossiers internes de chaque projet (Commandes, Queries, Handlers, Entities, Configurations, etc.)
- [ ] Configurer `Directory.Build.props` à la racine pour les NuGet versions centralisées (éviter les drift de versions entre projets)
- [ ] Vérifier la compatibilité `.NET 8` + `Pomelo 8.x` + `MediatR 12.x` (aucune incompatibilité connue, à confirmer au scaffold)
- [ ] Décider si `Forge.Web` (Angular) est un projet dans la solution ou un répertoire séparé — recommandation : répertoire séparé `forge-web/` à la racine, pas de projet .NET
