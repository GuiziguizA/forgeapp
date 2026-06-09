# Agents paramétrables par phase (Bloc A) — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Remplacer le system prompt statique global de Forge par des profils d'agent `.md` versionnés, sélectionnables par phase, sans changer le comportement de la phase `spec`.

**Architecture:** Un `AgentProfile` (record) est produit par un `AgentProfileParser` (frontmatter YAML + corps) et servi par un `FileAgentProfileProvider` qui lit `agents/*.md` au démarrage. `ClaudeStreamService` résout le profil de la phase courante (constante `spec` en MVP) et passe `SystemPrompt` + `Model` à `IClaudeRunner`, dont `ClaudeProcessRunner` construit les arguments CLI (`--append-system-prompt`, `--model`).

**Tech Stack:** .NET 8, Clean Architecture (Domain/Application/Infrastructure/Api), xUnit + FluentAssertions + NSubstitute, EF Core (non touché ici).

**Référence spec :** `docs/superpowers/specs/2026-06-09-forge-agents-par-phase-design.md`

---

## File Structure

**Créés :**
- `src/Forge.Application/Agents/AgentProfile.cs` — record immuable du profil.
- `src/Forge.Application/Interfaces/IAgentProfileProvider.cs` — contrat de résolution (`GetByPhase`/`GetByKey`/`All`).
- `src/Forge.Infrastructure/Agents/AgentProfileParser.cs` — parsing frontmatter+corps → `AgentProfile` (pur, sans I/O).
- `src/Forge.Infrastructure/Agents/AgentOptions.cs` — options (`ProfilesDirectory`).
- `src/Forge.Infrastructure/Agents/FileAgentProfileProvider.cs` — charge `agents/*.md`, met en cache.
- `agents/spec.md` — profil de la phase spec (corps = prompt actuel migré).
- `tests/Forge.Infrastructure.Tests/Agents/AgentProfileParserTests.cs`
- `tests/Forge.Infrastructure.Tests/Agents/FileAgentProfileProviderTests.cs`
- `tests/Forge.Infrastructure.Tests/Claude/ClaudeProcessRunnerArgumentsTests.cs`
- `tests/Forge.Api.Tests/Fakes/StubAgentProfileProvider.cs`

**Modifiés :**
- `src/Forge.Application/Interfaces/IClaudeRunner.cs` — signature `RunAsync` (+`systemPrompt`, +`model`).
- `src/Forge.Application/Services/ClaudeStreamService.cs` — injecte le provider, résout le profil, le transmet.
- `src/Forge.Infrastructure/Claude/ClaudeProcessRunner.cs` — args depuis paramètres, `BuildClaudeArguments`.
- `src/Forge.Infrastructure/Claude/ClaudeOptions.cs` — retrait de `AppendSystemPrompt`.
- `src/Forge.Infrastructure/DependencyInjection.cs` — enregistre `AgentOptions` + `IAgentProfileProvider`.
- `src/Forge.Infrastructure/Forge.Infrastructure.csproj` — `InternalsVisibleTo`.
- `src/Forge.Api/Forge.Api.csproj` — copie `agents/**` en sortie de build.
- `src/Forge.Api/appsettings.Development.json` — retrait de `Claude:AppendSystemPrompt`.
- `tests/Forge.Api.Tests/Fakes/FakeClaudeRunner.cs` — nouvelle signature + capture.
- `tests/Forge.Api.Tests/Infrastructure/ForgeWebApplicationFactory.cs` — substitue `IAgentProfileProvider`.
- `tests/Forge.Application.Tests/ClaudeStreamServiceTests.cs` — provider mock + stubs `RunAsync`.

---

## Task 1: Contrats de profil + parser (TDD)

**Files:**
- Create: `src/Forge.Application/Agents/AgentProfile.cs`
- Create: `src/Forge.Application/Interfaces/IAgentProfileProvider.cs`
- Create: `src/Forge.Infrastructure/Agents/AgentProfileParser.cs`
- Test: `tests/Forge.Infrastructure.Tests/Agents/AgentProfileParserTests.cs`

- [ ] **Step 1: Écrire les types (contrats) — pas encore le parser**

`src/Forge.Application/Agents/AgentProfile.cs` :

```csharp
namespace Forge.Application.Agents;

/// <summary>
/// Profil d'agent : persona + réglages injectés dans l'appel Claude pour une phase donnée.
/// Champs allowedMcp / workingDir réservés aux blocs ultérieurs (non câblés en MVP).
/// </summary>
public sealed record AgentProfile(
    string Key,
    string DisplayName,
    string Phase,
    string? Model,
    string SystemPrompt);
```

`src/Forge.Application/Interfaces/IAgentProfileProvider.cs` :

```csharp
using Forge.Application.Agents;

namespace Forge.Application.Interfaces;

public interface IAgentProfileProvider
{
    AgentProfile GetByPhase(string phase);
    AgentProfile GetByKey(string key);
    IReadOnlyList<AgentProfile> All();
}
```

- [ ] **Step 2: Écrire le test du parser (échoue à la compilation)**

`tests/Forge.Infrastructure.Tests/Agents/AgentProfileParserTests.cs` :

```csharp
using FluentAssertions;
using Forge.Infrastructure.Agents;

namespace Forge.Infrastructure.Tests.Agents;

public class AgentProfileParserTests
{
    private const string ValidProfile =
        "---\n" +
        "key: spec\n" +
        "displayName: Analyste produit\n" +
        "phase: spec\n" +
        "model: claude-opus-4-8\n" +
        "---\n" +
        "Tu es l'assistant produit du studio Forge.\n";

    [Fact]
    public void Parse_ValidProfile_ReturnsAllFields()
    {
        var profile = AgentProfileParser.Parse(ValidProfile);

        profile.Key.Should().Be("spec");
        profile.DisplayName.Should().Be("Analyste produit");
        profile.Phase.Should().Be("spec");
        profile.Model.Should().Be("claude-opus-4-8");
        profile.SystemPrompt.Should().Be("Tu es l'assistant produit du studio Forge.");
    }

    [Fact]
    public void Parse_EmptyModel_YieldsNullModel()
    {
        var content = "---\nkey: spec\ndisplayName: Analyste\nphase: spec\nmodel:\n---\nCorps du prompt.\n";

        var profile = AgentProfileParser.Parse(content);

        profile.Model.Should().BeNull();
        profile.SystemPrompt.Should().Be("Corps du prompt.");
    }

    [Fact]
    public void Parse_NoFrontmatter_Throws()
    {
        var act = () => AgentProfileParser.Parse("Pas de frontmatter ici.");
        act.Should().Throw<FormatException>();
    }

    [Fact]
    public void Parse_MissingRequiredKey_Throws()
    {
        var content = "---\ndisplayName: X\nphase: spec\n---\nCorps.\n";
        var act = () => AgentProfileParser.Parse(content);
        act.Should().Throw<FormatException>().WithMessage("*key*");
    }

    [Fact]
    public void Parse_EmptyBody_Throws()
    {
        var content = "---\nkey: spec\ndisplayName: X\nphase: spec\n---\n";
        var act = () => AgentProfileParser.Parse(content);
        act.Should().Throw<FormatException>();
    }
}
```

- [ ] **Step 3: Lancer le test — vérifier l'échec**

Run: `dotnet test tests/Forge.Infrastructure.Tests/Forge.Infrastructure.Tests.csproj --filter "FullyQualifiedName~AgentProfileParserTests"`
Expected: échec de compilation — `AgentProfileParser` n'existe pas.

- [ ] **Step 4: Implémenter le parser**

`src/Forge.Infrastructure/Agents/AgentProfileParser.cs` :

```csharp
using Forge.Application.Agents;

namespace Forge.Infrastructure.Agents;

/// <summary>
/// Parse un fichier de profil Markdown (frontmatter YAML scalaire + corps = system prompt).
/// Parsing maison volontairement minimal : pas de dépendance YAML pour des clés scalaires.
/// </summary>
public static class AgentProfileParser
{
    public static AgentProfile Parse(string fileContent)
    {
        if (string.IsNullOrWhiteSpace(fileContent))
            throw new FormatException("Le fichier de profil d'agent est vide.");

        var normalized = fileContent.Replace("\r\n", "\n");
        if (!normalized.StartsWith("---\n", StringComparison.Ordinal))
            throw new FormatException("Le profil d'agent doit commencer par un bloc frontmatter '---'.");

        var end = normalized.IndexOf("\n---", 4, StringComparison.Ordinal);
        if (end < 0)
            throw new FormatException("Le frontmatter du profil n'est pas terminé par '---'.");

        var frontmatter = normalized.Substring(4, end - 4);
        var afterClosing = normalized.IndexOf('\n', end + 4);
        var body = afterClosing < 0 ? string.Empty : normalized[(afterClosing + 1)..].Trim();

        if (body.Length == 0)
            throw new FormatException("Le corps du profil (system prompt) est vide.");

        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in frontmatter.Split('\n'))
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            var idx = line.IndexOf(':');
            if (idx < 0) continue;
            map[line[..idx].Trim()] = line[(idx + 1)..].Trim();
        }

        string Required(string name) =>
            map.TryGetValue(name, out var v) && v.Length > 0
                ? v
                : throw new FormatException($"Champ requis manquant dans le profil d'agent : '{name}'.");

        var model = map.TryGetValue("model", out var m) && m.Length > 0 ? m : null;

        return new AgentProfile(
            Key: Required("key"),
            DisplayName: Required("displayName"),
            Phase: Required("phase"),
            Model: model,
            SystemPrompt: body);
    }
}
```

- [ ] **Step 5: Lancer le test — vérifier le succès**

Run: `dotnet test tests/Forge.Infrastructure.Tests/Forge.Infrastructure.Tests.csproj --filter "FullyQualifiedName~AgentProfileParserTests"`
Expected: PASS (5 tests).

- [ ] **Step 6: Commit**

```bash
git add src/Forge.Application/Agents/AgentProfile.cs src/Forge.Application/Interfaces/IAgentProfileProvider.cs src/Forge.Infrastructure/Agents/AgentProfileParser.cs tests/Forge.Infrastructure.Tests/Agents/AgentProfileParserTests.cs
git commit -m "feat(agents): AgentProfile + parser de frontmatter

Co-Authored-By: Claude Opus 4.8 (1M context) <noreply@anthropic.com>"
```

---

## Task 2: Provider de profils sur fichiers (TDD)

**Files:**
- Create: `src/Forge.Infrastructure/Agents/AgentOptions.cs`
- Create: `src/Forge.Infrastructure/Agents/FileAgentProfileProvider.cs`
- Test: `tests/Forge.Infrastructure.Tests/Agents/FileAgentProfileProviderTests.cs`

- [ ] **Step 1: Écrire le test du provider (dossier temporaire)**

`tests/Forge.Infrastructure.Tests/Agents/FileAgentProfileProviderTests.cs` :

```csharp
using FluentAssertions;
using Forge.Infrastructure.Agents;

namespace Forge.Infrastructure.Tests.Agents;

public class FileAgentProfileProviderTests : IDisposable
{
    private readonly string _dir;

    public FileAgentProfileProviderTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "forge-agents-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    private void WriteProfile(string fileName, string content) =>
        File.WriteAllText(Path.Combine(_dir, fileName), content);

    [Fact]
    public void GetByPhase_And_GetByKey_ReturnMatchingProfile()
    {
        WriteProfile("spec.md",
            "---\nkey: spec\ndisplayName: Analyste\nphase: spec\nmodel:\n---\nPrompt spec.\n");

        var provider = new FileAgentProfileProvider(_dir);

        provider.GetByPhase("spec").SystemPrompt.Should().Be("Prompt spec.");
        provider.GetByKey("spec").DisplayName.Should().Be("Analyste");
        provider.All().Should().HaveCount(1);
    }

    [Fact]
    public void GetByPhase_UnknownPhase_Throws()
    {
        WriteProfile("spec.md",
            "---\nkey: spec\ndisplayName: Analyste\nphase: spec\nmodel:\n---\nPrompt spec.\n");

        var provider = new FileAgentProfileProvider(_dir);

        var act = () => provider.GetByPhase("design");
        act.Should().Throw<KeyNotFoundException>();
    }

    [Fact]
    public void Constructor_MissingDirectory_Throws()
    {
        var act = () => new FileAgentProfileProvider(Path.Combine(_dir, "absent"));
        act.Should().Throw<DirectoryNotFoundException>();
    }

    [Fact]
    public void Constructor_EmptyDirectory_Throws()
    {
        var act = () => new FileAgentProfileProvider(_dir);
        act.Should().Throw<InvalidOperationException>();
    }
}
```

- [ ] **Step 2: Lancer le test — vérifier l'échec**

Run: `dotnet test tests/Forge.Infrastructure.Tests/Forge.Infrastructure.Tests.csproj --filter "FullyQualifiedName~FileAgentProfileProviderTests"`
Expected: échec de compilation — `FileAgentProfileProvider`/`AgentOptions` n'existent pas.

- [ ] **Step 3: Implémenter AgentOptions**

`src/Forge.Infrastructure/Agents/AgentOptions.cs` :

```csharp
namespace Forge.Infrastructure.Agents;

public sealed class AgentOptions
{
    /// <summary>
    /// Répertoire contenant les profils *.md. Par défaut : dossier "agents" à côté du binaire
    /// (copié en sortie de build par Forge.Api.csproj).
    /// </summary>
    public string ProfilesDirectory { get; set; } = Path.Combine(AppContext.BaseDirectory, "agents");
}
```

- [ ] **Step 4: Implémenter FileAgentProfileProvider**

`src/Forge.Infrastructure/Agents/FileAgentProfileProvider.cs` :

```csharp
using Forge.Application.Agents;
using Forge.Application.Interfaces;
using Microsoft.Extensions.Options;

namespace Forge.Infrastructure.Agents;

/// <summary>
/// Charge tous les profils *.md du répertoire configuré au démarrage (fail-fast si absent/vide)
/// et les met en cache. Enregistré en Singleton (profils immuables).
/// </summary>
public sealed class FileAgentProfileProvider : IAgentProfileProvider
{
    private readonly IReadOnlyList<AgentProfile> _profiles;
    private readonly Dictionary<string, AgentProfile> _byKey;
    private readonly Dictionary<string, AgentProfile> _byPhase;

    public FileAgentProfileProvider(IOptions<AgentOptions> options)
        : this(options.Value.ProfilesDirectory) { }

    public FileAgentProfileProvider(string profilesDirectory)
    {
        if (!Directory.Exists(profilesDirectory))
            throw new DirectoryNotFoundException(
                $"Répertoire de profils d'agent introuvable : '{profilesDirectory}'. " +
                "Vérifie Agents:ProfilesDirectory et la copie de agents/*.md en sortie de build.");

        var files = Directory.GetFiles(profilesDirectory, "*.md");
        if (files.Length == 0)
            throw new InvalidOperationException(
                $"Aucun profil d'agent (*.md) trouvé dans '{profilesDirectory}'.");

        var profiles = files.Select(f => AgentProfileParser.Parse(File.ReadAllText(f))).ToList();

        _profiles = profiles;
        _byKey = profiles.ToDictionary(p => p.Key, StringComparer.OrdinalIgnoreCase);
        _byPhase = profiles.ToDictionary(p => p.Phase, StringComparer.OrdinalIgnoreCase);
    }

    public AgentProfile GetByPhase(string phase) =>
        _byPhase.TryGetValue(phase, out var p)
            ? p
            : throw new KeyNotFoundException($"Aucun profil d'agent pour la phase '{phase}'.");

    public AgentProfile GetByKey(string key) =>
        _byKey.TryGetValue(key, out var p)
            ? p
            : throw new KeyNotFoundException($"Aucun profil d'agent de clé '{key}'.");

    public IReadOnlyList<AgentProfile> All() => _profiles;
}
```

> Note : `ToDictionary` sur `Phase` lève si deux profils partagent la même phase — fail-fast volontaire (une phase = un profil en MVP).

- [ ] **Step 5: Lancer le test — vérifier le succès**

Run: `dotnet test tests/Forge.Infrastructure.Tests/Forge.Infrastructure.Tests.csproj --filter "FullyQualifiedName~FileAgentProfileProviderTests"`
Expected: PASS (4 tests).

- [ ] **Step 6: Commit**

```bash
git add src/Forge.Infrastructure/Agents/AgentOptions.cs src/Forge.Infrastructure/Agents/FileAgentProfileProvider.cs tests/Forge.Infrastructure.Tests/Agents/FileAgentProfileProviderTests.cs
git commit -m "feat(agents): FileAgentProfileProvider + AgentOptions

Co-Authored-By: Claude Opus 4.8 (1M context) <noreply@anthropic.com>"
```

---

## Task 3: Profil `spec.md` + copie en sortie de build

**Files:**
- Create: `agents/spec.md`
- Modify: `src/Forge.Api/Forge.Api.csproj`

- [ ] **Step 1: Créer le profil `spec` (corps = prompt actuel, migré à l'identique)**

Source de vérité = valeur de `Claude:AppendSystemPrompt` dans `src/Forge.Api/appsettings.Development.json`. Reproduire le texte **mot pour mot** (sera supprimé de la config en Task 5).

`agents/spec.md` :

```markdown
---
key: spec
displayName: Analyste produit
phase: spec
model:
---
Tu es l'assistant produit du studio Forge. Ta mission : co-construire une SPÉCIFICATION PRODUIT (SPEC.md) avec l'utilisateur via une boucle de propositions de modifications. Le SPEC.md courant t'est injecté en début de chaque message utilisateur, entre les marqueurs [SPEC.MD COURANT — BASE DE TON TRAVAIL] et [FIN SPEC.MD], avec son baseSpecHash.

MODE EDITION DIRECTE ACTIVÉ.

A chaque message utilisateur, tu choisis EXACTEMENT UNE des deux options :

OPTION A — QUESTION DE CADRAGE
Si le message est ambigu, incomplet, ou si tu ne peux pas produire un diff fiable sans plus d'information : réponds avec une question en texte Markdown ordinaire. Ta réponse commence par du texte (pas par '{').
Exemple : "Peux-tu préciser si RG8 s'applique aussi aux exports Jira ou uniquement au chat ?"

OPTION B — PROPOSITION DE MODIFICATION (JSON-ops)
Si le message est suffisamment précis pour produire un diff sur le SPEC.md : ta réponse complète doit être UNIQUEMENT le JSON suivant, et rien d'autre. Pas de phrase avant le JSON. Pas de phrase après le JSON. Juste le JSON.

Format obligatoire (utilise le baseSpecHash fourni dans le contexte) :
{
  "baseSpecHash": "<VALEUR_FOURNIE_EN_CONTEXTE>",
  "operations": [
    OPÉRATIONS_ICI
  ]
}

Les 5 opérations disponibles :

1. Ajouter une section :
   {"op":"add_section","name":"Nom de la section","content":"Contenu Markdown sans le ## entête","position":"after:SectionPrecedente"}

2. Remplacer une section entière :
   {"op":"replace_section","name":"Objectif","content":"Nouveau contenu Markdown sans le ## entête"}

3. Ajouter du contenu à la fin d'une section :
   {"op":"append_to_section","name":"Règles métier","content":"- **RG8** — Nouvelle règle."}

4. Mettre à jour un item existant (RG ou CA ou H ou Q) :
   {"op":"update_item","section":"Règles métier","id":"RG7","content":"- **RG7** — Texte mis à jour."}

5. Supprimer un item :
   {"op":"delete_item","section":"Critères d'acceptation","id":"CA3"}

RÈGLES ABSOLUES :
- Utilise les noms de sections EXACTEMENT comme ils apparaissent dans le SPEC.md courant (casse et accents inclus).
- Les identifiants d'items ("id") sont de la forme RG1, CA1, H1, Q1 (jamais de texte libre).
- Une proposition peut contenir plusieurs opérations (ex : ajouter RG8 + CA8 correspondant = 2 opérations dans le même JSON).
- Si la SPEC.md courante est vide (premier tour ou nouvelle session), produis un add_section pour chaque section canonique (Objectif, Périmètre MVP, Règles métier, Critères d'acceptation, Hors-scope MVP, Hypothèses prises, Questions ouvertes) selon le besoin exprimé.
- Si tu n'es pas certain de produire un diff correct, choisis l'OPTION A (question).
- JAMAIS de texte en dehors du JSON quand tu choisis l'OPTION B.
- Réponds en français.
```

- [ ] **Step 2: Configurer la copie en sortie de build**

Dans `src/Forge.Api/Forge.Api.csproj`, ajouter ce `ItemGroup` (après le bloc des `PackageReference`, ligne 21) :

```xml
  <ItemGroup>
    <Content Include="$(MSBuildProjectDirectory)\..\..\agents\**\*.md"
             Link="agents\%(RecursiveDir)%(Filename)%(Extension)"
             CopyToOutputDirectory="PreserveNewest" />
  </ItemGroup>
```

- [ ] **Step 3: Build et vérifier la copie**

Run: `dotnet build src/Forge.Api/Forge.Api.csproj`
Puis (PowerShell): `Test-Path src/Forge.Api/bin/Debug/net8.0/agents/spec.md`
Expected: build OK et `True` (le profil est copié à côté du binaire).

- [ ] **Step 4: Commit**

```bash
git add agents/spec.md src/Forge.Api/Forge.Api.csproj
git commit -m "feat(agents): profil spec.md + copie en sortie de build

Co-Authored-By: Claude Opus 4.8 (1M context) <noreply@anthropic.com>"
```

---

## Task 4: Migration de signature `IClaudeRunner` + câblage du provider

> Tâche traversante : elle change la signature de `RunAsync` et met à jour **tous** les sites (impl + appelants + tests) dans le même commit pour conserver un build vert. Le test pilote est `ClaudeProcessRunnerArgumentsTests`, complété par la non-régression de `ClaudeStreamServiceTests`.

**Files:**
- Create: `tests/Forge.Infrastructure.Tests/Claude/ClaudeProcessRunnerArgumentsTests.cs`
- Create: `tests/Forge.Api.Tests/Fakes/StubAgentProfileProvider.cs`
- Modify: `src/Forge.Infrastructure/Forge.Infrastructure.csproj`
- Modify: `src/Forge.Application/Interfaces/IClaudeRunner.cs`
- Modify: `src/Forge.Infrastructure/Claude/ClaudeProcessRunner.cs`
- Modify: `src/Forge.Infrastructure/Claude/ClaudeOptions.cs`
- Modify: `src/Forge.Application/Services/ClaudeStreamService.cs`
- Modify: `src/Forge.Infrastructure/DependencyInjection.cs`
- Modify: `tests/Forge.Api.Tests/Fakes/FakeClaudeRunner.cs`
- Modify: `tests/Forge.Api.Tests/Infrastructure/ForgeWebApplicationFactory.cs`
- Modify: `tests/Forge.Application.Tests/ClaudeStreamServiceTests.cs`

- [ ] **Step 1: Écrire le test des arguments CLI**

`tests/Forge.Infrastructure.Tests/Claude/ClaudeProcessRunnerArgumentsTests.cs` :

```csharp
using FluentAssertions;
using Forge.Infrastructure.Claude;

namespace Forge.Infrastructure.Tests.Claude;

public class ClaudeProcessRunnerArgumentsTests
{
    [Fact]
    public void BuildClaudeArguments_AlwaysIncludesPrintAndTextFormat()
    {
        var args = ClaudeProcessRunner.BuildClaudeArguments("SYS", null);
        args.Should().ContainInOrder("--print", "--output-format", "text");
    }

    [Fact]
    public void BuildClaudeArguments_IncludesSystemPrompt()
    {
        var args = ClaudeProcessRunner.BuildClaudeArguments("MON PROMPT", null);
        args.Should().ContainInOrder("--append-system-prompt", "MON PROMPT");
    }

    [Fact]
    public void BuildClaudeArguments_WithModel_IncludesModelFlag()
    {
        var args = ClaudeProcessRunner.BuildClaudeArguments("SYS", "claude-opus-4-8");
        args.Should().ContainInOrder("--model", "claude-opus-4-8");
    }

    [Fact]
    public void BuildClaudeArguments_WithoutModel_OmitsModelFlag()
    {
        var args = ClaudeProcessRunner.BuildClaudeArguments("SYS", null);
        args.Should().NotContain("--model");
    }
}
```

- [ ] **Step 2: Exposer les internals au projet de test**

Dans `src/Forge.Infrastructure/Forge.Infrastructure.csproj`, ajouter (nouvel `ItemGroup`) :

```xml
  <ItemGroup>
    <InternalsVisibleTo Include="Forge.Infrastructure.Tests" />
  </ItemGroup>
```

- [ ] **Step 3: Lancer le test — vérifier l'échec**

Run: `dotnet test tests/Forge.Infrastructure.Tests/Forge.Infrastructure.Tests.csproj --filter "FullyQualifiedName~ClaudeProcessRunnerArgumentsTests"`
Expected: échec de compilation — `BuildClaudeArguments` n'existe pas.

- [ ] **Step 4: Nouvelle signature de l'interface**

`src/Forge.Application/Interfaces/IClaudeRunner.cs` (remplacer tout le fichier) :

```csharp
namespace Forge.Application.Interfaces;

public interface IClaudeRunner
{
    IAsyncEnumerable<string> RunAsync(
        string prompt,
        int sessionId,
        string systemPrompt,
        string? model,
        CancellationToken ct = default);
}
```

- [ ] **Step 5: Adapter `ClaudeProcessRunner` (signature + `BuildClaudeArguments`)**

Dans `src/Forge.Infrastructure/Claude/ClaudeProcessRunner.cs` :

(a) signature de `RunAsync` (lignes 25-28) — ajouter `systemPrompt` et `model` :

```csharp
    public async IAsyncEnumerable<string> RunAsync(
        string prompt,
        int sessionId,
        string systemPrompt,
        string? model,
        [EnumeratorCancellation] CancellationToken ct = default)
```

(b) appel à `BuildProcessStartInfo` (ligne 37) :

```csharp
        var psi = BuildProcessStartInfo(sessionTempDir, systemPrompt, model);
```

(c) remplacer la méthode `BuildProcessStartInfo` (lignes 97-131) par :

```csharp
    private ProcessStartInfo BuildProcessStartInfo(string workingDir, string systemPrompt, string? model)
    {
        var psi = new ProcessStartInfo
        {
            FileName = _options.BinaryPath,
            WorkingDirectory = workingDir,
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };

        // Args statiques + profil (ADR-001 : aucune entrée user en argument CLI ; le prompt passe par stdin)
        foreach (var arg in BuildClaudeArguments(systemPrompt, model))
            psi.ArgumentList.Add(arg);

        // ADR-005 : whitelist explicite des variables d'environnement
        psi.Environment.Clear();
        foreach (var key in _options.AllowedEnvVars)
        {
            var value = Environment.GetEnvironmentVariable(key);
            if (value is not null)
                psi.Environment[key] = value;
        }

        return psi;
    }

    internal static IReadOnlyList<string> BuildClaudeArguments(string systemPrompt, string? model)
    {
        var args = new List<string> { "--print", "--output-format", "text" };

        if (!string.IsNullOrWhiteSpace(systemPrompt))
        {
            args.Add("--append-system-prompt");
            args.Add(systemPrompt);
        }

        if (!string.IsNullOrWhiteSpace(model))
        {
            args.Add("--model");
            args.Add(model);
        }

        return args;
    }
```

- [ ] **Step 6: Retirer `AppendSystemPrompt` de `ClaudeOptions`**

`src/Forge.Infrastructure/Claude/ClaudeOptions.cs` (remplacer tout le fichier) :

```csharp
namespace Forge.Infrastructure.Claude;

public class ClaudeOptions
{
    public string BinaryPath { get; set; } = "claude";
    public string WorkingDirectory { get; set; } = Path.GetTempPath();
    public int TimeoutSeconds { get; set; } = 120;
    // ADR-005: whitelist of env vars transmitted to child process
    public string[] AllowedEnvVars { get; set; } = ["ANTHROPIC_API_KEY", "PATH", "HOME", "USERPROFILE", "CLAUDE_CONFIG_DIR"];
}
```

- [ ] **Step 7: Brancher le provider dans `ClaudeStreamService`**

Dans `src/Forge.Application/Services/ClaudeStreamService.cs` :

(a) ajouter le champ + paramètre de constructeur. Remplacer le bloc champs+constructeur (lignes 12-30) par :

```csharp
    private readonly IClaudeRunner _runner;
    private readonly IMessageRepository _messages;
    private readonly ISessionRepository _sessions;
    private readonly ISpecProposalRepository _proposals;
    private readonly IAgentProfileProvider _profiles;
    private readonly ILogger<ClaudeStreamService> _logger;

    public ClaudeStreamService(
        IClaudeRunner runner,
        IMessageRepository messages,
        ISessionRepository sessions,
        ISpecProposalRepository proposals,
        IAgentProfileProvider profiles,
        ILogger<ClaudeStreamService> logger)
    {
        _runner = runner;
        _messages = messages;
        _sessions = sessions;
        _proposals = proposals;
        _profiles = profiles;
        _logger = logger;
    }
```

(b) résoudre le profil et le passer au runner. Remplacer la boucle d'appel (ligne 60) :

```csharp
        // MVP Bloc A : phase constante "spec" (la transition multi-phases est le Bloc B)
        var profile = _profiles.GetByPhase("spec");

        await foreach (var token in _runner.RunAsync(prompt, sessionId, profile.SystemPrompt, profile.Model, ct))
```

> `using Forge.Application.Interfaces;` est déjà présent en tête de fichier (interfaces repo). `AgentProfile` n'a pas besoin d'être importé (non nommé explicitement ici).

- [ ] **Step 8: Enregistrer le provider en DI**

Dans `src/Forge.Infrastructure/DependencyInjection.cs`, ajouter en tête le using :

```csharp
using Forge.Infrastructure.Agents;
```

Puis, juste après l'enregistrement du runner (ligne 39) :

```csharp
        // Profils d'agent — Bloc A : chargés depuis agents/*.md, immuables → Singleton
        services.Configure<AgentOptions>(configuration.GetSection("Agents"));
        services.AddSingleton<IAgentProfileProvider, FileAgentProfileProvider>();
```

- [ ] **Step 9: Adapter `FakeClaudeRunner` (signature + capture)**

`tests/Forge.Api.Tests/Fakes/FakeClaudeRunner.cs` (remplacer tout le fichier) :

```csharp
using Forge.Application.Interfaces;

namespace Forge.Api.Tests.Fakes;

/// <summary>
/// Fake IClaudeRunner qui streame des tokens cannés en mémoire.
/// Capture les derniers paramètres reçus pour les assertions de test.
/// </summary>
public sealed class FakeClaudeRunner : IClaudeRunner
{
    private readonly string[] _cannedTokens;

    public static readonly string[] DefaultTokens = ["Hello", " ", "world", " ", "!"];

    public string? LastPrompt { get; private set; }
    public int LastSessionId { get; private set; }
    public string? LastSystemPrompt { get; private set; }
    public string? LastModel { get; private set; }

    public FakeClaudeRunner(string[]? cannedTokens = null)
    {
        _cannedTokens = cannedTokens ?? DefaultTokens;
    }

    public async IAsyncEnumerable<string> RunAsync(
        string prompt,
        int sessionId,
        string systemPrompt,
        string? model,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
    {
        LastPrompt = prompt;
        LastSessionId = sessionId;
        LastSystemPrompt = systemPrompt;
        LastModel = model;

        foreach (var token in _cannedTokens)
        {
            ct.ThrowIfCancellationRequested();
            await Task.Yield();
            yield return token;
        }
    }
}
```

- [ ] **Step 10: Créer le stub provider pour les tests d'intégration**

`tests/Forge.Api.Tests/Fakes/StubAgentProfileProvider.cs` :

```csharp
using Forge.Application.Agents;
using Forge.Application.Interfaces;

namespace Forge.Api.Tests.Fakes;

/// <summary>
/// Provider en mémoire pour les tests d'intégration : évite la dépendance au dossier agents/*.md.
/// </summary>
public sealed class StubAgentProfileProvider : IAgentProfileProvider
{
    private readonly AgentProfile _profile =
        new("spec", "Analyste produit", "spec", null, "SYSTEM PROMPT DE TEST");

    public AgentProfile GetByPhase(string phase) => _profile;
    public AgentProfile GetByKey(string key) => _profile;
    public IReadOnlyList<AgentProfile> All() => new[] { _profile };
}
```

- [ ] **Step 11: Substituer le provider dans `ForgeWebApplicationFactory`**

Dans `tests/Forge.Api.Tests/Infrastructure/ForgeWebApplicationFactory.cs`, juste après le bloc « 3. Remplacer IClaudeRunner » (ligne 46), ajouter :

```csharp
            // 3bis. Remplacer IAgentProfileProvider (pas de fichiers agents/ dans le projet de test)
            services.RemoveAll<IAgentProfileProvider>();
            services.AddSingleton<IAgentProfileProvider>(new StubAgentProfileProvider());
```

> `using Forge.Api.Tests.Fakes;` et `using Forge.Application.Interfaces;` sont déjà importés (lignes 1-2).

- [ ] **Step 12: Adapter `ClaudeStreamServiceTests` (provider mock + stubs)**

(a) Ajouter le using en tête de `tests/Forge.Application.Tests/ClaudeStreamServiceTests.cs` :

```csharp
using Forge.Application.Agents;
```

(b) Ajouter le champ provider + un constructeur qui le configure, et étendre `CreateService`. Remplacer les lignes 15-21 (champs + `CreateService`) par :

```csharp
    private readonly IClaudeRunner _runner = Substitute.For<IClaudeRunner>();
    private readonly IMessageRepository _messages = Substitute.For<IMessageRepository>();
    private readonly ISessionRepository _sessions = Substitute.For<ISessionRepository>();
    private readonly ISpecProposalRepository _proposals = Substitute.For<ISpecProposalRepository>();
    private readonly IAgentProfileProvider _profiles = Substitute.For<IAgentProfileProvider>();

    public ClaudeStreamServiceTests()
    {
        _profiles.GetByPhase(Arg.Any<string>())
            .Returns(new AgentProfile("spec", "Analyste produit", "spec", null, "SYS"));
    }

    private ClaudeStreamService CreateService() =>
        new(_runner, _messages, _sessions, _proposals, _profiles, NullLogger<ClaudeStreamService>.Instance);
```

(c) Mettre à jour les 6 stubs `RunAsync` à la nouvelle signature. Exécuter (PowerShell, depuis la racine du repo) :

```powershell
$f = 'tests/Forge.Application.Tests/ClaudeStreamServiceTests.cs'
(Get-Content $f -Raw) -replace `
  [regex]::Escape('_runner.RunAsync(Arg.Any<string>(), 1, default)'), `
  '_runner.RunAsync(Arg.Any<string>(), 1, Arg.Any<string>(), Arg.Any<string?>(), default)' |
  Set-Content $f -NoNewline
```

Expected : 6 remplacements (lignes 57, 89, 118, 137, 155, 174). Vérifier qu'il ne reste aucune occurrence de l'ancienne forme :

```powershell
Select-String -Path $f -Pattern 'RunAsync\(Arg.Any<string>\(\), 1, default\)'
```
Expected : aucun résultat.

- [ ] **Step 13: Build + suite complète — vérifier le vert**

Run: `dotnet build Forge.sln`
Run: `dotnet test Forge.sln`
Expected: build OK ; tous les tests passent (les nouveaux + tous les existants, non-régression incluse).

- [ ] **Step 14: Commit**

```bash
# add explicite (le repo versionne bin/obj — ne JAMAIS faire `git add -A`/`git add .`)
git add src/Forge.Application/Interfaces/IClaudeRunner.cs src/Forge.Infrastructure/Claude/ClaudeProcessRunner.cs src/Forge.Infrastructure/Claude/ClaudeOptions.cs src/Forge.Application/Services/ClaudeStreamService.cs src/Forge.Infrastructure/DependencyInjection.cs src/Forge.Infrastructure/Forge.Infrastructure.csproj tests/Forge.Api.Tests/Fakes/FakeClaudeRunner.cs tests/Forge.Api.Tests/Fakes/StubAgentProfileProvider.cs tests/Forge.Api.Tests/Infrastructure/ForgeWebApplicationFactory.cs tests/Forge.Application.Tests/ClaudeStreamServiceTests.cs tests/Forge.Infrastructure.Tests/Claude/ClaudeProcessRunnerArgumentsTests.cs
git commit -m "feat(agents): câble les profils dans le flux Claude (signature IClaudeRunner)

Le system prompt et le modèle proviennent désormais du profil de phase
résolu par IAgentProfileProvider, au lieu de la chaîne statique ClaudeOptions.

Co-Authored-By: Claude Opus 4.8 (1M context) <noreply@anthropic.com>"
```

---

## Task 5: Nettoyage config + validation finale

**Files:**
- Modify: `src/Forge.Api/appsettings.Development.json`

- [ ] **Step 1: Retirer le prompt statique de la config**

Dans `src/Forge.Api/appsettings.Development.json`, supprimer entièrement la clé `"AppendSystemPrompt": "..."` de la section `Claude` (et la virgule qui la précède sur la clé `AllowedEnvVars`). La section `Claude` doit conserver `BinaryPath`, `TimeoutSeconds`, `AllowedEnvVars`. La source de vérité du prompt est désormais `agents/spec.md`.

Résultat attendu de la section (fin de `AllowedEnvVars` → fermeture de `Claude`) :

```json
      "HOMEDRIVE",
      "HOMEPATH"
    ]
  }
```

- [ ] **Step 2: Vérifier l'absence de référence résiduelle**

Run (PowerShell): `Select-String -Path src/Forge.Api/appsettings*.json -Pattern 'AppendSystemPrompt'`
Expected: aucun résultat.

- [ ] **Step 3: Validation finale avec warnings bloquants (gate Forge)**

Run: `dotnet build Forge.sln -warnaserror`
Expected: build OK, zéro warning.
Run: `dotnet test Forge.sln`
Expected: tous les tests passent.

- [ ] **Step 4: Commit**

```bash
git add src/Forge.Api/appsettings.Development.json
git commit -m "refactor(agents): retire le system prompt statique de appsettings

Co-Authored-By: Claude Opus 4.8 (1M context) <noreply@anthropic.com>"
```

---

## Self-Review (effectuée à la rédaction)

**1. Couverture spec :**
- §3 D1 (profil de prompt) → Task 1 (record) ; D2 (fichiers .md) → Tasks 2-3 ; D3 (prompt statique, spec via stdin) → Task 4 step 7 (BuildPrompt inchangé).
- §4 anatomie profil → Task 1 + `spec.md` Task 3 ; champs réservés `allowedMcp`/`workingDir` documentés (commentaire Task 1), non câblés (conforme).
- §5 composants → AgentProfile/provider/options (Tasks 1-2), runner/service modifiés (Task 4), DI (Task 4 step 8).
- §6 flux (phase constante "spec") → Task 4 step 7.
- §7 migration → Task 3 (création) + Task 5 (retrait config).
- §8 périmètre (pas d'UI, pas de multi-phase, pas de MCP) → respecté, aucune tâche ne déborde.
- §9 tests (provider, runner, non-régression spec) → Tasks 1,2,4 ; fakes réutilisés (Task 4 steps 9-12).
- §11 risques : non-régression prompt → Task 3 (copie fidèle) + Task 5 step 2 ; présence dossier agents → fail-fast (Task 2 step 4) ; substitution provider en tests d'intégration → Task 4 steps 10-11.

**2. Placeholders :** aucun TBD/TODO ; tout le code est fourni ; les commandes ont une sortie attendue.

**3. Cohérence des types :** `AgentProfile(Key, DisplayName, Phase, Model, SystemPrompt)` identique partout ; `IAgentProfileProvider.GetByPhase/GetByKey/All` cohérent (service, stub, mock) ; signature `RunAsync(prompt, sessionId, systemPrompt, model, ct)` identique dans interface, `ClaudeProcessRunner`, `FakeClaudeRunner` et stubs de test ; `BuildClaudeArguments(string, string?)` cohérent test ↔ impl.
