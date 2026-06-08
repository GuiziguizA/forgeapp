using System.Security.Cryptography;
using System.Text;

namespace Forge.Application.Services;

/// <summary>
/// Calcule le SHA-256 hex lowercase d'un contenu Markdown (ADR-011, D2).
/// Utilisé pour la concurrence optimiste : baseSpecHash dans SpecProposal.
/// </summary>
public static class SpecHasher
{
    public static string Compute(string content)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(content));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }
}
