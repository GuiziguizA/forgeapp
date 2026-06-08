namespace Forge.Application.Interfaces;

public interface IClaudeRunner
{
    IAsyncEnumerable<string> RunAsync(
        string prompt,
        int sessionId,
        CancellationToken ct = default);
}
