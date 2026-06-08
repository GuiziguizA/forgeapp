namespace Forge.Application.Exceptions;

public class ClaudeException : Exception
{
    public int ExitCode { get; }
    public string StderrSnippet { get; }

    public ClaudeException(int exitCode, string stderrSnippet)
        : base($"Claude process exited with code {exitCode}. Stderr: {stderrSnippet}")
    {
        ExitCode = exitCode;
        StderrSnippet = stderrSnippet;
    }
}
