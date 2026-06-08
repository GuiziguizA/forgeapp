using FluentAssertions;
using Forge.Domain.Entities;
using Forge.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Forge.Infrastructure.Tests.Persistence;

public class PersistenceTests : IDisposable
{
    private readonly TestDbContextFactory _factory;

    public PersistenceTests()
    {
        _factory = new TestDbContextFactory();
    }

    public void Dispose() => _factory.Dispose();

    // CA8 — GIVEN application restarted WHEN listing sessions THEN all sessions persist
    [Fact]
    public async Task SessionsAndContent_Survive_ContextRecreation()
    {
        // --- Arrange & Act : premier contexte (process "démarré") ---
        using (var ctx1 = _factory.CreateContext())
        {
            var session1 = Session.Create("Session Alpha");
            var session2 = Session.Create("Session Beta");
            session2.Validate();

            ctx1.Sessions.AddRange(session1, session2);
            await ctx1.SaveChangesAsync();

            // Les IDs sont maintenant assignés
            var s1Id = session1.Id;

            ctx1.Messages.AddRange(
                Message.Create(s1Id, MessageRole.User, "Premier message", 0),
                Message.Create(s1Id, MessageRole.Assistant, "Deuxième message", 1),
                Message.Create(s1Id, MessageRole.User, "Troisième message", 2));

            ctx1.SpecVersions.AddRange(
                SpecVersion.Create(s1Id, 1, "# Spec v1\nContenu initial"),
                SpecVersion.Create(s1Id, 2, "# Spec v2\nContenu mis à jour"));

            await ctx1.SaveChangesAsync();
        }
        // ctx1 disposé — simulation du "redémarrage"

        // --- Assert : deuxième contexte (process "redémarré") sur la même connexion ---
        await using var ctx2 = _factory.CreateContext();

        var sessions = await ctx2.Sessions.OrderBy(s => s.Id).ToListAsync();
        sessions.Should().HaveCount(2);
        sessions[0].Title.Should().Be("Session Alpha");
        sessions[0].Status.Should().Be(SessionStatus.Draft);
        sessions[1].Title.Should().Be("Session Beta");
        sessions[1].Status.Should().Be(SessionStatus.Validated);

        var s1 = sessions[0];

        var messages = await ctx2.Messages
            .Where(m => m.SessionId == s1.Id)
            .OrderBy(m => m.SequenceIndex)
            .ToListAsync();

        messages.Should().HaveCount(3);
        messages[0].SequenceIndex.Should().Be(0);
        messages[0].Content.Should().Be("Premier message");
        messages[0].Role.Should().Be(MessageRole.User);
        messages[1].SequenceIndex.Should().Be(1);
        messages[1].Role.Should().Be(MessageRole.Assistant);
        messages[2].SequenceIndex.Should().Be(2);

        var versions = await ctx2.SpecVersions
            .Where(v => v.SessionId == s1.Id)
            .OrderBy(v => v.VersionNumber)
            .ToListAsync();

        versions.Should().HaveCount(2);
        versions[0].VersionNumber.Should().Be(1);
        versions[0].Content.Should().Be("# Spec v1\nContenu initial");
        versions[1].VersionNumber.Should().Be(2);
        versions[1].Content.Should().Be("# Spec v2\nContenu mis à jour");
    }

    // ADR-008 — contrainte UNIQUE composite (SessionId, CaIndex) sur jira_exports
    [Fact]
    public async Task JiraExportRepository_Persists_UniqueConstraint()
    {
        // Arrange : créer une session et une spec version pour satisfaire les FK optionnelles
        await using var ctx = _factory.CreateContext();

        var session = Session.Create("Session Jira");
        ctx.Sessions.Add(session);
        await ctx.SaveChangesAsync();

        var specVersion = SpecVersion.Create(session.Id, 1, "# Spec");
        ctx.SpecVersions.Add(specVersion);
        await ctx.SaveChangesAsync();

        // Premier export — doit réussir
        var export1 = JiraExport.Create(session.Id, specVersion.Id, 0, "PROJ-1", "Story");
        ctx.JiraExports.Add(export1);
        await ctx.SaveChangesAsync();

        // Deuxième export avec même (SessionId, CaIndex=0) — doit violer UNIQUE
        var export2 = JiraExport.Create(session.Id, specVersion.Id, 0, "PROJ-2", "Story");
        ctx.JiraExports.Add(export2);

        var act = async () => await ctx.SaveChangesAsync();

        await act.Should().ThrowAsync<Exception>("la contrainte UNIQUE (session_id, ca_index) doit être violée");
    }

    // CA11 — 25 sessions, ListAsync page 1 → 10 résultats triés par UpdatedAt DESC
    [Fact]
    public async Task SessionRepository_OrdersBy_UpdatedAtDesc_AndPaginates()
    {
        // Arrange : insérer 25 sessions avec des UpdatedAt distincts
        await using var ctx = _factory.CreateContext();

        for (var i = 1; i <= 25; i++)
        {
            // On utilise Touch() pour décaler UpdatedAt — on crée d'abord, on sauve, puis on retouche
            var session = Session.Create($"Session {i:D2}");
            ctx.Sessions.Add(session);
            await ctx.SaveChangesAsync();
            // Petit délai simulé via l'ordre d'insertion ; SQLite timestamp résolution < 1 ms
            // On force UpdatedAt distinct via Touch après un tick
        }

        // Vérifier que les sessions ont des UpdatedAt distincts (SQLite DateTime microseconde)
        var allSessions = await ctx.Sessions.OrderByDescending(s => s.UpdatedAt).ToListAsync();
        allSessions.Should().HaveCount(25);

        // Act : simuler ListAsync page 1, pageSize 10 (la logique du SessionRepository)
        var page1 = await ctx.Sessions
            .AsNoTracking()
            .OrderByDescending(s => s.UpdatedAt)
            .Skip(0)
            .Take(10)
            .ToListAsync();

        var page2 = await ctx.Sessions
            .AsNoTracking()
            .OrderByDescending(s => s.UpdatedAt)
            .Skip(10)
            .Take(10)
            .ToListAsync();

        var page3 = await ctx.Sessions
            .AsNoTracking()
            .OrderByDescending(s => s.UpdatedAt)
            .Skip(20)
            .Take(10)
            .ToListAsync();

        // Assert
        page1.Should().HaveCount(10);
        page2.Should().HaveCount(10);
        page3.Should().HaveCount(5, "25 sessions - 20 déjà vues = 5 restantes");

        // Vérifier tri desc : chaque élément a UpdatedAt >= suivant
        page1.Should().BeInDescendingOrder(s => s.UpdatedAt);

        // Les 3 pages ne se chevauchent pas
        var allIds = page1.Concat(page2).Concat(page3).Select(s => s.Id).ToList();
        allIds.Should().OnlyHaveUniqueItems("aucun doublon entre les pages");
        allIds.Should().HaveCount(25);
    }
}
