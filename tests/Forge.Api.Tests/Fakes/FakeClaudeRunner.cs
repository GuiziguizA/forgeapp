using Forge.Application.Interfaces;

namespace Forge.Api.Tests.Fakes;

/// <summary>
/// Fake IClaudeRunner qui streame des tokens cannés en mémoire.
/// Capture le dernier prompt reçu pour les assertions de test.
/// </summary>
public sealed class FakeClaudeRunner : IClaudeRunner
{
    private readonly string[] _cannedTokens;

    public static readonly string[] DefaultTokens = ["Hello", " ", "world", " ", "!"];

    public string? LastPrompt { get; private set; }
    public int LastSessionId { get; private set; }

    public FakeClaudeRunner(string[]? cannedTokens = null)
    {
        _cannedTokens = cannedTokens ?? DefaultTokens;
    }

    public async IAsyncEnumerable<string> RunAsync(
        string prompt,
        int sessionId,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
    {
        LastPrompt = prompt;
        LastSessionId = sessionId;

        foreach (var token in _cannedTokens)
        {
            ct.ThrowIfCancellationRequested();
            await Task.Yield();
            yield return token;
        }
    }
}
