using FluentAssertions;
using Forge.Domain.Entities;
using Forge.Domain.Enums;
using Forge.Domain.Exceptions;

namespace Forge.Domain.Tests;

public class SpecProposalTests
{
    private const string ValidHash = "aaaabbbbccccdddd0000111122223333444455556666777788889999aaaabbbb";

    [Fact]
    public void Create_WithValidInputs_ReturnsPendingProposal()
    {
        var p = SpecProposal.Create(1, 2, ValidHash, "{\"operations\":[]}");

        p.SessionId.Should().Be(1);
        p.AssistantMessageId.Should().Be(2);
        p.BaseSpecHash.Should().Be(ValidHash);
        p.Status.Should().Be(SpecProposalStatus.Pending);
        p.EditedByUser.Should().BeFalse();
        p.AppliedAt.Should().BeNull();
        p.CreatedAt.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(2));
    }

    [Theory]
    [InlineData("short")]
    [InlineData("ZZZZbbbbccccdddd0000111122223333444455556666777788889999aaaabbbb")] // 64 chars mais 'Z' non hex
    public void Create_WithInvalidBaseSpecHash_ThrowsDomainException(string badHash)
    {
        var act = () => SpecProposal.Create(1, 2, badHash, "{}");
        act.Should().Throw<DomainException>().WithMessage("*hash*");
    }

    [Fact]
    public void Create_WithEmptyOperationsJson_ThrowsDomainException()
    {
        var act = () => SpecProposal.Create(1, 2, ValidHash, "");
        act.Should().Throw<DomainException>().WithMessage("*OperationsJson*");
    }

    [Fact]
    public void Accept_OnPending_TransitionsToAccepted_AndSetsAppliedAt()
    {
        var p = SpecProposal.Create(1, 2, ValidHash, "{}");

        p.Accept(editedByUser: false);

        p.Status.Should().Be(SpecProposalStatus.Accepted);
        p.AppliedAt.Should().NotBeNull();
        p.AppliedAt!.Value.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(2));
    }

    [Fact]
    public void Accept_MarksEditedByUserFlag()
    {
        var p = SpecProposal.Create(1, 2, ValidHash, "{}");
        p.Accept(editedByUser: true);
        p.EditedByUser.Should().BeTrue();
    }

    [Fact]
    public void Accept_OnAlreadyAccepted_ThrowsDomainException()
    {
        var p = SpecProposal.Create(1, 2, ValidHash, "{}");
        p.Accept();
        var act = () => p.Accept();
        act.Should().Throw<DomainException>().WithMessage("*Accepted*");
    }

    [Fact]
    public void Reject_OnPending_TransitionsToRejected()
    {
        var p = SpecProposal.Create(1, 2, ValidHash, "{}");
        p.Reject();
        p.Status.Should().Be(SpecProposalStatus.Rejected);
    }

    [Fact]
    public void Reject_OnAccepted_ThrowsDomainException()
    {
        var p = SpecProposal.Create(1, 2, ValidHash, "{}");
        p.Accept();
        var act = () => p.Reject();
        act.Should().Throw<DomainException>();
    }
}
