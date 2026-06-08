using System.Text.Json;
using FluentAssertions;
using Forge.Application.Commands;
using Forge.Application.Exceptions;
using Forge.Application.Interfaces;
using Forge.Application.Services;
using Forge.Domain.Entities;
using Forge.Domain.Enums;
using Forge.Domain.Exceptions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Forge.Application.Tests;

public class SpecProposalCommandsTests
{
    private readonly ISpecProposalRepository _proposals = Substitute.For<ISpecProposalRepository>();
    private readonly ISessionRepository _sessions = Substitute.For<ISessionRepository>();
    private readonly SpecOperationApplier _applier = new();

    private const string CurrentSpec = """
        # SPEC — Demo

        ## Règles métier

        - **RG1** — première règle
        """;

    private static readonly string CurrentHash = SpecHasher.Compute(CurrentSpec);

    private static string AppendRg2Json() => JsonSerializer.Serialize(new
    {
        operations = new[]
        {
            new { op = "append_to_section", name = "Règles métier", content = "- **RG2** — règle ajoutée" }
        }
    });

    private Session CreateDraftSessionWithSpec()
    {
        var session = Session.Create("test session");
        session.UpdateCurrentSpecContent(CurrentSpec);
        return session;
    }

    private ApplySpecProposalCommandHandler ApplyHandler()
        => new(_proposals, _sessions, _applier);

    private RejectSpecProposalCommandHandler RejectHandler()
        => new(_proposals);

    // CA2
    [Fact]
    public async Task Apply_OnPendingProposalWithMatchingHash_AppliesOpsAndAcceptsProposal()
    {
        var session = CreateDraftSessionWithSpec();
        var proposal = SpecProposal.Create(1, 10, CurrentHash, AppendRg2Json());
        _proposals.GetByIdAsync(1, Arg.Any<CancellationToken>()).Returns(proposal);
        _sessions.GetByIdAsync(1, Arg.Any<CancellationToken>()).Returns(session);

        var result = await ApplyHandler().Handle(
            new ApplySpecProposalCommand(1, 1, null), CancellationToken.None);

        result.NewSpecContent.Should().Contain("RG2");
        result.NewSpecContent.Should().Contain("règle ajoutée");
        proposal.Status.Should().Be(SpecProposalStatus.Accepted);
        proposal.AppliedAt.Should().NotBeNull();
        session.CurrentSpecContent.Should().Contain("RG2");
    }

    // D2 — concurrence optimiste
    [Fact]
    public async Task Apply_OnHashMismatch_ThrowsSpecConflictException()
    {
        var session = CreateDraftSessionWithSpec();
        // Le baseSpecHash de la proposition ne correspond pas au hash courant de la spec
        var staleHash = SpecHasher.Compute("ancienne spec");
        var proposal = SpecProposal.Create(1, 10, staleHash, AppendRg2Json());
        _proposals.GetByIdAsync(1, Arg.Any<CancellationToken>()).Returns(proposal);
        _sessions.GetByIdAsync(1, Arg.Any<CancellationToken>()).Returns(session);

        var act = () => ApplyHandler().Handle(
            new ApplySpecProposalCommand(1, 1, null), CancellationToken.None);

        await act.Should().ThrowAsync<SpecConflictException>();
        proposal.Status.Should().Be(SpecProposalStatus.Pending);
    }

    // CA6 — session frozen (Validated)
    [Fact]
    public async Task Apply_OnFrozenSession_ThrowsDomainException()
    {
        var session = CreateDraftSessionWithSpec();
        session.Validate(); // draft → validated = frozen (ADR-016)
        var proposal = SpecProposal.Create(1, 10, CurrentHash, AppendRg2Json());
        _proposals.GetByIdAsync(1, Arg.Any<CancellationToken>()).Returns(proposal);
        _sessions.GetByIdAsync(1, Arg.Any<CancellationToken>()).Returns(session);

        var act = () => ApplyHandler().Handle(
            new ApplySpecProposalCommand(1, 1, null), CancellationToken.None);

        var ex = await act.Should().ThrowAsync<DomainException>();
        ex.Which.Message.Should().Contain("frozen");
    }

    // CA4 — user édite le diff avant accept
    [Fact]
    public async Task Apply_WithEditedOperationsJson_AppliesEditedAndMarksEditedByUser()
    {
        var session = CreateDraftSessionWithSpec();
        var originalJson = AppendRg2Json();
        var proposal = SpecProposal.Create(1, 10, CurrentHash, originalJson);
        _proposals.GetByIdAsync(1, Arg.Any<CancellationToken>()).Returns(proposal);
        _sessions.GetByIdAsync(1, Arg.Any<CancellationToken>()).Returns(session);

        var editedJson = JsonSerializer.Serialize(new
        {
            operations = new[]
            {
                new { op = "append_to_section", name = "Règles métier", content = "- **RG2** — version éditée par l'utilisateur" }
            }
        });

        var result = await ApplyHandler().Handle(
            new ApplySpecProposalCommand(1, 1, editedJson), CancellationToken.None);

        result.NewSpecContent.Should().Contain("version éditée par l'utilisateur");
        proposal.EditedByUser.Should().BeTrue();
    }

    [Fact]
    public async Task Apply_OnAlreadyAccepted_ThrowsDomainException()
    {
        var session = CreateDraftSessionWithSpec();
        var proposal = SpecProposal.Create(1, 10, CurrentHash, AppendRg2Json());
        proposal.Accept();
        _proposals.GetByIdAsync(1, Arg.Any<CancellationToken>()).Returns(proposal);
        _sessions.GetByIdAsync(1, Arg.Any<CancellationToken>()).Returns(session);

        var act = () => ApplyHandler().Handle(
            new ApplySpecProposalCommand(1, 1, null), CancellationToken.None);

        await act.Should().ThrowAsync<DomainException>();
    }

    [Fact]
    public async Task Apply_OnUnknownProposal_ThrowsNotFoundException()
    {
        _proposals.GetByIdAsync(999, Arg.Any<CancellationToken>()).Returns((SpecProposal?)null);

        var act = () => ApplyHandler().Handle(
            new ApplySpecProposalCommand(1, 999, null), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    // CA3
    [Fact]
    public async Task Reject_OnPending_TransitionsToRejected()
    {
        var proposal = SpecProposal.Create(1, 10, CurrentHash, AppendRg2Json());
        _proposals.GetByIdAsync(1, Arg.Any<CancellationToken>()).Returns(proposal);

        await RejectHandler().Handle(new RejectSpecProposalCommand(1, 1), CancellationToken.None);

        proposal.Status.Should().Be(SpecProposalStatus.Rejected);
        await _proposals.Received(1).UpdateAsync(proposal, Arg.Any<CancellationToken>());
    }
}
