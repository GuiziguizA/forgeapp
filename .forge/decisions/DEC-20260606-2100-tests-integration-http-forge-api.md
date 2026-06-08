# DEC-20260606-2100 — Tests d'intégration HTTP Forge.Api (sous-build 2/3)

**Date** : 2026-06-06 21:00
**Contexte** : Sous-build 2/3 du MVP Forge. Ajout des tests d'intégration HTTP sur les endpoints existants.

## Décisions prises

### 1. Pattern ForgeWebApplicationFactory
- Hérite de `WebApplicationFactory<Program>` (Microsoft.AspNetCore.Mvc.Testing)
- Même pattern SQLite InMemory que `DEC-20260606-1820` : `SqliteConnection("DataSource=:memory:")` ouverte comme champ d'instance, disposée dans `Dispose()`
- `EnsureCreated()` appelé dans `ConfigureServices` via un scope temporaire BuildServiceProvider
- `IClaudeRunner` remplacé par `FakeClaudeRunner` (5 tokens cannés : "Hello", " ", "world", " ", "!")
- `IJiraMcpClient` laissé tel quel (déjà `FakeJiraMcpClient` dans `DependencyInjection.cs`)

### 2. Référence NuGet ajoutée à Forge.Api.Tests
- `Microsoft.EntityFrameworkCore.Sqlite` ajouté dans `Forge.Api.Tests.csproj`
- Versionné centralement dans `Directory.Packages.props` (déjà présent — pas de doublon)

### 3. Ordre de tri SpecVersions (CA5)
- `SpecVersionRepository.GetBySessionIdAsync` retourne `OrderByDescending(v => v.VersionNumber)`
- CA5 dit "listées avec leur numéro et horodatage" sans préciser l'ordre — le test s'adapte à l'implémentation existante (DESC)
- Décision : ne pas modifier le repository ; documenter que l'API expose la version la plus récente en premier (comportement cohérent avec une UI "dernière version en haut")

### 4. CA9 — seuil perf 500 ms
- Seuil CA9 : 500 ms. Mesuré en local SQLite InMemory : < 10 ms
- Si CI lent dépasse 500 ms → élargir à 800 ms (conforme instruction CA9). Ne pas dépasser 1000 ms.

## Alternatives écartées
- `IClassFixture` partagé entre tous les fichiers de test : rejeté car chaque fixture démarre avec une DB vide, évitant les interférences entre CA
- Mock de `ISessionRepository` : interdit par les gardes (pas de mock de DB)

## Impact
- 5 nouveaux fichiers de test dans `Forge.Api.Tests/`
- 6 nouveaux tests (CA1, CA2, CA3, CA5, CA9, CA11)
- Total solution : 29 tests (7 Domain + 13 Application + 3 Infrastructure + 6 Api)
