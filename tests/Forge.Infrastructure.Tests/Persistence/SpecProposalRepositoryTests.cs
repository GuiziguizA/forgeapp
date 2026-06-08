using FluentAssertions;
using Forge.Domain.Entities;
using Forge.Domain.Enums;
using Forge.Infrastructure.Persistence.Repositories;

namespace Forge.Infrastructure.Tests.Persistence;

public class SpecProposalRepositoryTests : IDisposable
{
    private readonly TestDbContextFactory _factory = new();
    private const string ValidHash = "aaaabbbbccccdddd0000111122223333444455556666777788889999aaaabbbb";

    public void Dispose() => _factory.Dispose();

    private async Task<(int sessionId, int messageAId, int messageBId)> SeedAsync()
    {
        await using var ctx = _factory.CreateContext();
        var session = Session.Create("test");
        ctx.Sessions.Add(session);
        await ctx.SaveChangesAsync();

        var msgA = Message.Create(session.Id, MessageRole.Assistant, "réponse A", 0);
        var msgB = Message.Create(session.Id, MessageRole.Assistant, "réponse B", 1);
        ctx.Messages.AddRange(msgA, msgB);
        await ctx.SaveChangesAsync();

        return (session.Id, msgA.Id, msgB.Id);
    }

    [Fact]
    public async Task SpecProposal_Persists_AndRoundTripsCorrectly()
    {
        var (sessionId, messageAId, _) = await SeedAsync();

        await using (var ctx = _factory.CreateContext())
        {
            var repo = new SpecProposalRepository(ctx);
            var proposal = SpecProposal.Create(sessionId, messageAId, ValidHash, "{\"operations\":[]}");
            await repo.AddAsync(proposal, CancellationToken.None);
        }

        await using var ctx2 = _factory.CreateContext();
        var repo2 = new SpecProposalRepository(ctx2);
        var list = await repo2.GetBySessionIdAsync(sessionId, CancellationToken.None);
        list.Should().HaveCount(1);
        list[0].BaseSpecHash.Should().Be(ValidHash);
        list[0].Status.Should().Be(SpecProposalStatus.Pending);
    }

    [Fact]
    public async Task SpecProposal_GetBySessionId_ReturnsOrderedByCreatedAtDesc()
    {
        var (sessionId, messageAId, messageBId) = await SeedAsync();

        await using (var ctx = _factory.CreateContext())
        {
            var repo = new SpecProposalRepository(ctx);
            var first = SpecProposal.Create(sessionId, messageAId, ValidHash, "{\"operations\":[]}");
            await repo.AddAsync(first, CancellationToken.None);
            await Task.Delay(50); // garantit un CreatedAt différent
            var second = SpecProposal.Create(sessionId, messageBId, ValidHash, "{\"operations\":[]}");
            await repo.AddAsync(second, CancellationToken.None);
        }

        await using var ctx2 = _factory.CreateContext();
        var repo2 = new SpecProposalRepository(ctx2);
        var list = await repo2.GetBySessionIdAsync(sessionId, CancellationToken.None);

        list.Should().HaveCount(2);
        list[0].CreatedAt.Should().BeAfter(list[1].CreatedAt, "tri DESC : la plus récente en tête");
    }

    [Fact]
    public async Task SpecProposal_UpdateAsync_PersistsStatusTransition()
    {
        var (sessionId, messageAId, _) = await SeedAsync();
        int proposalId;

        await using (var ctx = _factory.CreateContext())
        {
            var repo = new SpecProposalRepository(ctx);
            var p = SpecProposal.Create(sessionId, messageAId, ValidHash, "{\"operations\":[]}");
            await repo.AddAsync(p, CancellationToken.None);
            proposalId = p.Id;
        }

        await using (var ctx = _factory.CreateContext())
        {
            var repo = new SpecProposalRepository(ctx);
            var p = await repo.GetByIdAsync(proposalId, CancellationToken.None);
            p!.Accept(editedByUser: true);
            await repo.UpdateAsync(p, CancellationToken.None);
        }

        await using var ctx2 = _factory.CreateContext();
        var repo2 = new SpecProposalRepository(ctx2);
        var reloaded = await repo2.GetByIdAsync(proposalId, CancellationToken.None);
        reloaded!.Status.Should().Be(SpecProposalStatus.Accepted);
        reloaded.EditedByUser.Should().BeTrue();
        reloaded.AppliedAt.Should().NotBeNull();
    }
}
