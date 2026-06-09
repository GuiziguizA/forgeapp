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

        // Fence fermante = une ligne contenant exactement '---' (CRLF déjà normalisé en LF).
        var end = normalized.IndexOf("\n---\n", 4, StringComparison.Ordinal);
        if (end < 0)
            throw new FormatException("Le frontmatter du profil n'est pas terminé par '---'.");

        var frontmatter = normalized[4..end];
        var body = normalized[(end + 5)..].Trim();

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
