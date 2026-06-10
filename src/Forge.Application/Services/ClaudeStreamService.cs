using System.Text.Json;
using Forge.Application.Exceptions;
using Forge.Application.Interfaces;
using Forge.Domain.Entities;
using Forge.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace Forge.Application.Services;

public class ClaudeStreamService
{
    private readonly IClaudeRunner _runner;
    private readonly IMessageRepository _messages;
    private readonly ISessionRepository _sessions;
    private readonly ISpecProposalRepository _proposals;
    private readonly IAgentProfileProvider _profiles;
    private readonly ILogger<ClaudeStreamService> _logger;

    public ClaudeStreamService(
        IClaudeRunner runner,
        IMessageRepository messages,
        ISessionRepository sessions,
        ISpecProposalRepository proposals,
        IAgentProfileProvider profiles,
        ILogger<ClaudeStreamService> logger)
    {
        _runner = runner;
        _messages = messages;
        _sessions = sessions;
        _proposals = proposals;
        _profiles = profiles;
        _logger = logger;
    }

    /// <summary>
    /// Streams tokens from Claude and persists the completed assistant message.
    /// After EOF, detects whether the accumulated response is a JSON-ops proposition (ADR-013).
    /// Yields tokens during accumulation, then EITHER a completion sentinel (text response)
    /// OR a proposal sentinel (with ProposalId, OperationsJson, BaseSpecHash).
    /// CA3, CA10, plus CA1/CA5 of SPEC-edition-directe.
    /// </summary>
    public async IAsyncEnumerable<ClaudeStreamItem> StreamAsync(
        int sessionId,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
    {
        var session = await _sessions.GetByIdAsync(sessionId, ct)
            ?? throw new NotFoundException(nameof(Session), sessionId);

        var history = await _messages.GetBySessionIdAsync(sessionId, ct);
        var currentSpec = session.CurrentSpecContent ?? string.Empty;
        var baseSpecHash = SpecHasher.Compute(currentSpec);

        var prompt = BuildPrompt(history, currentSpec, baseSpecHash);

        var accumulated = new System.Text.StringBuilder();

        _logger.LogInformation(
            "ClaudeRunner.Start SessionId={SessionId} PromptLength={PromptLength} SpecLength={SpecLength}",
            sessionId, prompt.Length, currentSpec.Length);

        var started = System.Diagnostics.Stopwatch.StartNew();

        // MVP Bloc A : phase constante "spec" (la transition multi-phases est le Bloc B).
        // GetByPhase lève KeyNotFoundException si le profil "spec" est absent — validation
        // au démarrage (fail-fast) prévue en Bloc B ; en MVP l'erreur remonte via le flux SSE.
        var profile = _profiles.GetByPhase("spec");

        await foreach (var token in _runner.RunAsync(prompt, sessionId, profile.SystemPrompt, profile.Model, ct))
        {
            accumulated.Append(token);
            yield return ClaudeStreamItem.ForToken(token);
        }

        // Persist assistant message — always (whether it's a question or a proposal payload)
        var nextIndex = await _messages.GetNextSequenceIndexAsync(sessionId, ct);
        var fullContent = accumulated.ToString();
        var assistantMessage = Message.Create(sessionId, MessageRole.Assistant, fullContent, nextIndex);
        await _messages.AddAsync(assistantMessage, ct);

        session.Touch();
        await _sessions.UpdateAsync(session, ct);

        _logger.LogInformation(
            "ClaudeRunner.Complete SessionId={SessionId} TokenCount={TokenCount} DurationMs={DurationMs}",
            sessionId, fullContent.Length, started.ElapsedMilliseconds);

        // ADR-013: detect question vs proposition based on first non-whitespace char
        var detection = DetectProposal(fullContent);
        if (detection.IsProposal)
        {
            var proposal = SpecProposal.Create(
                sessionId, assistantMessage.Id, baseSpecHash, detection.NormalizedJson!);
            await _proposals.AddAsync(proposal, ct);

            _logger.LogInformation(
                "ClaudeStream.ProposalCreated SessionId={SessionId} ProposalId={ProposalId} MessageId={MessageId}",
                sessionId, proposal.Id, assistantMessage.Id);

            yield return ClaudeStreamItem.ForProposal(
                proposal.Id, assistantMessage.Id, detection.NormalizedJson!, baseSpecHash);
        }
        else
        {
            if (detection.WasInvalidJson)
                _logger.LogWarning(
                    "ClaudeRunner.InvalidJsonProposal SessionId={SessionId} — JSON started with '{{' but failed to parse, falling back to text message.",
                    sessionId);

            yield return ClaudeStreamItem.ForComplete(assistantMessage.Id);
        }
    }

    private static string BuildPrompt(IReadOnlyList<Message> history, string currentSpec, string baseSpecHash)
    {
        var sb = new System.Text.StringBuilder();

        // ADR-013: inject current SPEC.md as context (via stdin, not CLI args)
        sb.AppendLine("[SPEC.MD COURANT — BASE DE TON TRAVAIL]");
        sb.AppendLine($"baseSpecHash: {baseSpecHash}");
        sb.AppendLine();
        sb.AppendLine(string.IsNullOrWhiteSpace(currentSpec) ? "(spec vide — c'est le premier tour)" : currentSpec);
        sb.AppendLine();
        sb.AppendLine("[FIN SPEC.MD]");
        sb.AppendLine();

        foreach (var m in history)
        {
            sb.AppendLine($"{m.Role}: {m.Content}");
            sb.AppendLine();
        }
        return sb.ToString();
    }

    /// <summary>
    /// ADR-013 detection algorithm. Returns whether the response is a valid JSON-ops proposal.
    /// </summary>
    internal static ProposalDetectionResult DetectProposal(string content)
    {
        var trimmed = content.Trim();
        if (trimmed.Length == 0 || trimmed[0] != '{')
            return new ProposalDetectionResult(IsProposal: false, NormalizedJson: null, WasInvalidJson: false);

        try
        {
            using var doc = JsonDocument.Parse(trimmed);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                return new ProposalDetectionResult(IsProposal: false, NormalizedJson: null, WasInvalidJson: false);

            if (!doc.RootElement.TryGetProperty("operations", out var ops) || ops.ValueKind != JsonValueKind.Array)
                return new ProposalDetectionResult(IsProposal: false, NormalizedJson: null, WasInvalidJson: false);

            return new ProposalDetectionResult(IsProposal: true, NormalizedJson: trimmed, WasInvalidJson: false);
        }
        catch (JsonException)
        {
            return new ProposalDetectionResult(IsProposal: false, NormalizedJson: null, WasInvalidJson: true);
        }
    }
}

public readonly record struct ProposalDetectionResult(bool IsProposal, string? NormalizedJson, bool WasInvalidJson);

/// <summary>
/// Discriminated stream item emitted by ClaudeStreamService.StreamAsync.
/// Exactly one of (Token / CompletedMessageId / ProposalId / Error) is set per item.
/// </summary>
public readonly record struct ClaudeStreamItem(
    string? Token,
    int? CompletedMessageId,
    string? Error,
    int? ProposalId,
    int? ProposalMessageId,
    string? OperationsJson,
    string? BaseSpecHash)
{
    public static ClaudeStreamItem ForToken(string token) =>
        new(token, null, null, null, null, null, null);

    public static ClaudeStreamItem ForComplete(int messageId) =>
        new(null, messageId, null, null, null, null, null);

    public static ClaudeStreamItem ForProposal(int proposalId, int messageId, string operationsJson, string baseSpecHash) =>
        new(null, null, null, proposalId, messageId, operationsJson, baseSpecHash);

    public static ClaudeStreamItem ForError(string message) =>
        new(null, null, message, null, null, null, null);
}
