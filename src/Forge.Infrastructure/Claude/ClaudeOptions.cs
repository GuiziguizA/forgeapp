namespace Forge.Infrastructure.Claude;

public class ClaudeOptions
{
    public string BinaryPath { get; set; } = "claude";
    public string WorkingDirectory { get; set; } = Path.GetTempPath();
    public int TimeoutSeconds { get; set; } = 120;
    // ADR-005: whitelist of env vars transmitted to child process
    public string[] AllowedEnvVars { get; set; } = ["ANTHROPIC_API_KEY", "PATH", "HOME", "USERPROFILE", "CLAUDE_CONFIG_DIR"];
    public string? AppendSystemPrompt { get; set; }
}
