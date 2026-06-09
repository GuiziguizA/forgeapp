using System.Diagnostics;
using System.Runtime.CompilerServices;
using Forge.Application.Exceptions;
using Forge.Application.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Forge.Infrastructure.Claude;

/// <summary>
/// Executes the `claude` CLI binary per message (ADR-004).
/// Prompt is passed via stdin only — no user input in CLI args (ADR-001, ADR-005).
/// </summary>
public class ClaudeProcessRunner : IClaudeRunner
{
    private readonly ClaudeOptions _options;
    private readonly ILogger<ClaudeProcessRunner> _logger;

    public ClaudeProcessRunner(IOptions<ClaudeOptions> options, ILogger<ClaudeProcessRunner> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public async IAsyncEnumerable<string> RunAsync(
        string prompt,
        int sessionId,
        string systemPrompt,
        string? model,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        var sessionTempDir = Path.Combine(_options.WorkingDirectory, "forge-sessions", sessionId.ToString());
        Directory.CreateDirectory(sessionTempDir);

        _logger.LogInformation(
            "ClaudeRunner.Start SessionId={SessionId} PromptLength={PromptLength} WorkingDirectory={WorkingDirectory}",
            sessionId, prompt.Length, sessionTempDir);

        var psi = BuildProcessStartInfo(sessionTempDir, systemPrompt, model);
        using var process = new Process { StartInfo = psi };

        process.Start();

        // ADR-001: prompt via stdin only, never via CLI args
        await process.StandardInput.WriteAsync(prompt);
        process.StandardInput.Close();

        var sw = Stopwatch.StartNew();
        bool firstToken = true;

        while (true)
        {
            ct.ThrowIfCancellationRequested();

            var line = await process.StandardOutput.ReadLineAsync(ct);
            if (line is null) break;
            if (line.Length == 0) continue;

            if (firstToken)
            {
                _logger.LogInformation("ClaudeRunner.FirstToken SessionId={SessionId} LatencyMs={LatencyMs}",
                    sessionId, sw.ElapsedMilliseconds);
                firstToken = false;
            }

            yield return line;
        }

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(_options.TimeoutSeconds));
        try
        {
            await process.WaitForExitAsync(cts.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw;
        }
        finally
        {
            // ADR-005: clean up temp directory
            try { Directory.Delete(sessionTempDir, recursive: true); } catch { /* best effort */ }
        }

        if (process.ExitCode != 0)
        {
            var stderr = await process.StandardError.ReadToEndAsync(ct);
            var snippet = stderr.Length > 500 ? stderr[..500] : stderr;
            _logger.LogError("ClaudeRunner.Error SessionId={SessionId} ExitCode={ExitCode} StderrSnippet={StderrSnippet}",
                sessionId, process.ExitCode, snippet);
            throw new ClaudeException(process.ExitCode, snippet);
        }

        _logger.LogInformation("ClaudeRunner.Complete SessionId={SessionId} DurationMs={DurationMs} ExitCode={ExitCode}",
            sessionId, sw.ElapsedMilliseconds, process.ExitCode);
    }

    private ProcessStartInfo BuildProcessStartInfo(string workingDir, string systemPrompt, string? model)
    {
        var psi = new ProcessStartInfo
        {
            FileName = _options.BinaryPath,
            WorkingDirectory = workingDir,
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };

        // Args statiques + profil (ADR-001 : aucune entrée user en argument CLI ; le prompt passe par stdin)
        foreach (var arg in BuildClaudeArguments(systemPrompt, model))
            psi.ArgumentList.Add(arg);

        // ADR-005 : whitelist explicite des variables d'environnement
        psi.Environment.Clear();
        foreach (var key in _options.AllowedEnvVars)
        {
            var value = Environment.GetEnvironmentVariable(key);
            if (value is not null)
                psi.Environment[key] = value;
        }

        return psi;
    }

    internal static IReadOnlyList<string> BuildClaudeArguments(string systemPrompt, string? model)
    {
        var args = new List<string> { "--print", "--output-format", "text" };

        if (!string.IsNullOrWhiteSpace(systemPrompt))
        {
            args.Add("--append-system-prompt");
            args.Add(systemPrompt);
        }

        if (!string.IsNullOrWhiteSpace(model))
        {
            args.Add("--model");
            args.Add(model);
        }

        return args;
    }
}
