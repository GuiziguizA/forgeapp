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
