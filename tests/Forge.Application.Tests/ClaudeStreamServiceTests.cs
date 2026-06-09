using System.Text.Json;
using FluentAssertions;
using Forge.Application.Agents;
using Forge.Application.Exceptions;
using Forge.Application.Interfaces;
using Forge.Application.Services;
using Forge.Domain.Entities;
using Forge.Domain.Enums;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Forge.Application.Tests;

public class ClaudeStreamServiceTests
{
    private readonly IClaudeRunner _runner = Substitute.For<IClaudeRunner>();
    private readonly IMessageRepository _messages = Substitute.For<IMessageRepository>();
    private readonly ISessionRepository _sessions = Substitute.For<ISessionRepository>();
    private readonly ISpecProposalRepository _proposals = Substitute.For<ISpecProposalRepository>();
    private readonly IAgentProfileProvider _profiles = Substitute.For<IAgentProfileProvider>();

    public ClaudeStreamServiceTests()
    {
        _profiles.GetByPhase(Arg.Any<string>())
            .Returns(new AgentProfile("spec", "Analyste produit", "spec", null, "SYS"));
    }

    private ClaudeStreamService CreateService() =>
        new(_runner, _messages, _sessions, _proposals, _profiles, NullLogger<ClaudeStreamService>.Instance);

    private static async IAsyncEnumerable<string> TokenStream(params string[] tokens)
    {
        foreach (var t in tokens)
        {
            yield return t;
            await Task.Yield();
        }
    }

    private void SeedSession(Session session)
    {
        _sessions.GetByIdAsync(1, default).Returns(session);
        _messages.GetBySessionIdAsync(1, default).Returns(new List<Message>());
        _messages.GetNextSequenceIndexAsync(1, default).Returns(1);
        // Simule l'assignation d'Id par EF Core : sans cela SpecProposal.Create rejette assistantMessageId=0
        _messages.AddAsync(Arg.Any<Message>(), default).Returns(ci =>
        {
            var msg = ci.Arg<Message>();
            typeof(Message).GetProperty("Id")!.SetValue(msg, 42);
            return msg;
        });
        _proposals.AddAsync(Arg.Any<SpecProposal>(), default).Returns(ci =>
        {
            var p = ci.Arg<SpecProposal>();
            typeof(SpecProposal).GetProperty("Id")!.SetValue(p, 7);
            return p;
        });
    }

    // CA3: streaming tokens returned, assistant message persisted after stream (text response)
    [Fact]
    public async Task StreamAsync_WhenRunnerYieldsTextTokens_ReturnsTokensThenCompletedMessageId()
    {
        SeedSession(Session.Create("S"));
        _runner.RunAsync(Arg.Any<string>(), 1, Arg.Any<string>(), Arg.Any<string?>(), default).Returns(TokenStream("Hello", " World"));

        var service = CreateService();
        var results = new List<ClaudeStreamItem>();
        await foreach (var item in service.StreamAsync(1, default))
            results.Add(item);

        results.Where(r => r.Token != null).Select(r => r.Token)
            .Should().BeEquivalentTo(["Hello", " World"]);
        results.Should().Contain(r => r.CompletedMessageId.HasValue);
        results.Should().NotContain(r => r.ProposalId.HasValue);
        await _messages.Received(1).AddAsync(
            Arg.Is<Message>(m => m.Role == MessageRole.Assistant && m.Content == "Hello World"),
            default);
        await _proposals.DidNotReceive().AddAsync(Arg.Any<SpecProposal>(), default);
    }

    // CA10: runner throws ClaudeException → exception propagates (no assistant message persisted)
    [Fact]
    public async Task StreamAsync_WhenRunnerThrows_PropagatesClaudeExceptionWithoutPersistingMessage()
    {
        SeedSession(Session.Create("S"));

        async IAsyncEnumerable<string> FailingStream()
        {
            await Task.Yield();
            throw new ClaudeException(1, "quota exceeded");
#pragma warning disable CS0162
            yield return string.Empty;
#pragma warning restore CS0162
        }

        _runner.RunAsync(Arg.Any<string>(), 1, Arg.Any<string>(), Arg.Any<string?>(), default).Returns(FailingStream());

        var service = CreateService();
        var act = async () =>
        {
            await foreach (var _ in service.StreamAsync(1, default)) { }
        };

        await act.Should().ThrowAsync<ClaudeException>();
        await _messages.DidNotReceive().AddAsync(
            Arg.Is<Message>(m => m.Role == MessageRole.Assistant), default);
    }

    // CA1 of SPEC-edition-directe: JSON-ops proposition detected → SpecProposal created, event:proposal emitted
    [Fact]
    public async Task StreamAsync_WhenResponseIsValidJsonOps_CreatesSpecProposalAndEmitsProposalEvent()
    {
        var session = Session.Create("S");
        session.UpdateCurrentSpecContent("# SPEC — Demo\n\n## Règles métier\n\n- **RG1** — règle initiale\n");
        SeedSession(session);

        var json = JsonSerializer.Serialize(new
        {
            baseSpecHash = "ignored",
            operations = new[]
            {
                new { op = "append_to_section", name = "Règles métier", content = "- **RG2** — ajout" }
            }
        });
        _runner.RunAsync(Arg.Any<string>(), 1, Arg.Any<string>(), Arg.Any<string?>(), default).Returns(TokenStream(json));

        var service = CreateService();
        var results = new List<ClaudeStreamItem>();
        await foreach (var item in service.StreamAsync(1, default))
            results.Add(item);

        results.Should().Contain(r => r.ProposalId.HasValue);
        results.Should().NotContain(r => r.CompletedMessageId.HasValue);
        await _proposals.Received(1).AddAsync(
            Arg.Is<SpecProposal>(p => p.OperationsJson.Contains("append_to_section")),
            default);
    }

    // CA5: ambiguous user message → Claude produces text question, fallback to text response (no proposal)
    [Fact]
    public async Task StreamAsync_WhenResponseStartsWithText_EmitsCompletionNotProposal()
    {
        SeedSession(Session.Create("S"));
        _runner.RunAsync(Arg.Any<string>(), 1, Arg.Any<string>(), Arg.Any<string?>(), default)
            .Returns(TokenStream("Peux-tu préciser la portée ?"));

        var service = CreateService();
        var results = new List<ClaudeStreamItem>();
        await foreach (var item in service.StreamAsync(1, default))
            results.Add(item);

        results.Should().Contain(r => r.CompletedMessageId.HasValue);
        results.Should().NotContain(r => r.ProposalId.HasValue);
        await _proposals.DidNotReceive().AddAsync(Arg.Any<SpecProposal>(), default);
    }

    // ADR-013 fallback dégradé: JSON malformé → traité comme texte
    [Fact]
    public async Task StreamAsync_WhenResponseLooksLikeJsonButIsInvalid_FallsBackToTextCompletion()
    {
        SeedSession(Session.Create("S"));
        _runner.RunAsync(Arg.Any<string>(), 1, Arg.Any<string>(), Arg.Any<string?>(), default)
            .Returns(TokenStream("{ \"operations\": [ // broken json"));

        var service = CreateService();
        var results = new List<ClaudeStreamItem>();
        await foreach (var item in service.StreamAsync(1, default))
            results.Add(item);

        results.Should().Contain(r => r.CompletedMessageId.HasValue);
        results.Should().NotContain(r => r.ProposalId.HasValue);
        await _proposals.DidNotReceive().AddAsync(Arg.Any<SpecProposal>(), default);
    }

    // ADR-013: JSON valide mais sans propriété "operations" → traité comme texte (pas une proposition)
    [Fact]
    public async Task StreamAsync_WhenResponseIsValidJsonWithoutOperationsProperty_FallsBackToTextCompletion()
    {
        SeedSession(Session.Create("S"));
        var json = JsonSerializer.Serialize(new { hello = "world" });
        _runner.RunAsync(Arg.Any<string>(), 1, Arg.Any<string>(), Arg.Any<string?>(), default).Returns(TokenStream(json));

        var service = CreateService();
        var results = new List<ClaudeStreamItem>();
        await foreach (var item in service.StreamAsync(1, default))
            results.Add(item);

        results.Should().Contain(r => r.CompletedMessageId.HasValue);
        results.Should().NotContain(r => r.ProposalId.HasValue);
        await _proposals.DidNotReceive().AddAsync(Arg.Any<SpecProposal>(), default);
    }
}
