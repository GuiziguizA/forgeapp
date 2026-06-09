using Forge.Application.Agents;

namespace Forge.Application.Interfaces;

/// <summary>
/// Résout les profils d'agent disponibles (chargés au démarrage, immuables).
/// </summary>
public interface IAgentProfileProvider
{
    /// <summary>Profil associé à une phase. Lève <see cref="KeyNotFoundException"/> si aucune correspondance.</summary>
    AgentProfile GetByPhase(string phase);

    /// <summary>Profil identifié par sa clé. Lève <see cref="KeyNotFoundException"/> si aucune correspondance.</summary>
    AgentProfile GetByKey(string key);

    /// <summary>Tous les profils chargés (snapshot immuable).</summary>
    IReadOnlyList<AgentProfile> All();
}
