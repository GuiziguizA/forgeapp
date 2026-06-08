using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Forge.Api.Tests.Infrastructure;
using Forge.Application.DTOs;
using Forge.Application.Services;
using Forge.Domain.Entities;
using Forge.Domain.Enums;
using Forge.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Forge.Api.Tests.Endpoints;

public class SpecProposalsEndpointsTests : IClassFixture<ForgeWebApplicationFactory>
{
    private readonly ForgeWebApplicationFactory _factory;
    private readonly HttpClient _client;

    private const string DemoSpec = """
        # SPEC — Demo

        ## Règles métier

        - **RG1** — première
        """;

    public SpecProposalsEndpointsTests(ForgeWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private async Task<(int sessionId, int messageId, string baseHash)> SeedSessionWithSpecAsync(SessionStatus status = SessionStatus.Draft)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ForgeDbContext>();

        var session = Session.Create($"test-{Guid.NewGuid():N}");
        session.UpdateCurrentSpecContent(DemoSpec);
        if (status == SessionStatus.Validated) session.Validate();
        db.Sessions.Add(session);
        await db.SaveChangesAsync();

        var msg = Message.Create(session.Id, MessageRole.Assistant, "proposition Claude", 0);
        db.Messages.Add(msg);
        await db.SaveChangesAsync();

        return (session.Id, msg.Id, SpecHasher.Compute(DemoSpec));
    }

    private async Task<int> SeedProposalAsync(int sessionId, int messageId, string baseHash, string opsJson)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ForgeDbContext>();

        var p = SpecProposal.Create(sessionId, messageId, baseHash, opsJson);
        db.SpecProposals.Add(p);
        await db.SaveChangesAsync();
        return p.Id;
    }

    private static string AppendRg2Json() => JsonSerializer.Serialize(new
    {
        operations = new[]
        {
            new { op = "append_to_section", name = "Règles métier", content = "- **RG2** — règle ajoutée" }
        }
    });

    // CA2 — accept réussi
    [Fact]
    public async Task PostAccept_OnValidPendingProposal_Returns200AndUpdatesCurrentSpec()
    {
        var (sessionId, messageId, hash) = await SeedSessionWithSpecAsync();
        var proposalId = await SeedProposalAsync(sessionId, messageId, hash, AppendRg2Json());

        var response = await _client.PostAsJsonAsync(
            $"/api/sessions/{sessionId}/spec-proposals/{proposalId}/accept",
            new { editedOperationsJson = (string?)null });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var result = await response.Content.ReadFromJsonAsync<ApplySpecProposalResultDto>();
        result.Should().NotBeNull();
        result!.NewSpecContent.Should().Contain("RG2");

        // Vérifie que CurrentSpecContent est bien mis à jour côté DB
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ForgeDbContext>();
        var session = await db.Sessions.SingleAsync(s => s.Id == sessionId);
        session.CurrentSpecContent.Should().Contain("RG2");
    }

    // CA6 — accept refusé sur session frozen (Validated)
    [Fact]
    public async Task PostAccept_OnFrozenSession_Returns422()
    {
        var (sessionId, messageId, hash) = await SeedSessionWithSpecAsync(SessionStatus.Validated);
        var proposalId = await SeedProposalAsync(sessionId, messageId, hash, AppendRg2Json());

        var response = await _client.PostAsJsonAsync(
            $"/api/sessions/{sessionId}/spec-proposals/{proposalId}/accept",
            new { editedOperationsJson = (string?)null });

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    // CA3 — reject
    [Fact]
    public async Task PostReject_OnPendingProposal_Returns204AndMarksRejected()
    {
        var (sessionId, messageId, hash) = await SeedSessionWithSpecAsync();
        var proposalId = await SeedProposalAsync(sessionId, messageId, hash, AppendRg2Json());

        var response = await _client.PostAsync(
            $"/api/sessions/{sessionId}/spec-proposals/{proposalId}/reject",
            content: null);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ForgeDbContext>();
        var p = await db.SpecProposals.SingleAsync(x => x.Id == proposalId);
        p.Status.Should().Be(SpecProposalStatus.Rejected);
    }
}
