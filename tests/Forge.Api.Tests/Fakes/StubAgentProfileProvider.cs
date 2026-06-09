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

    public AgentProfile GetByPhase(string phase) =>
        phase.Equals("spec", StringComparison.OrdinalIgnoreCase)
            ? _profile
            : throw new KeyNotFoundException($"Phase '{phase}' non configurée dans le stub.");
    public AgentProfile GetByKey(string key) => _profile;
    public IReadOnlyList<AgentProfile> All() => new[] { _profile };
}
