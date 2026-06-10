using Forge.Application.Agents;
using Forge.Application.Interfaces;
using Microsoft.Extensions.Options;

namespace Forge.Infrastructure.Agents;

/// <summary>
/// Charge tous les profils *.md du répertoire configuré au premier usage (fail-fast si absent/vide)
/// et les met en cache. Enregistré en Singleton lazy (profils immuables).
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
