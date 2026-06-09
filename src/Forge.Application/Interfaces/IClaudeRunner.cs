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
