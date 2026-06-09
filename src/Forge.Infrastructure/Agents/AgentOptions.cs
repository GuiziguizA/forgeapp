namespace Forge.Infrastructure.Agents;

public sealed class AgentOptions
{
    /// <summary>
    /// Répertoire contenant les profils *.md. Par défaut : dossier "agents" à côté du binaire
    /// (copié en sortie de build par Forge.Api.csproj).
    /// </summary>
    public string ProfilesDirectory { get; set; } = Path.Combine(AppContext.BaseDirectory, "agents");
}
