using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Forge.Api.Tests.Infrastructure;
using Forge.Application.DTOs;

namespace Forge.Api.Tests.Endpoints;

public class SessionsEndpointsTests : IClassFixture<ForgeWebApplicationFactory>
{
    private readonly HttpClient _client;
    private static readonly JsonSerializerOptions JsonOpts =
        new(JsonSerializerDefaults.Web);

    public SessionsEndpointsTests(ForgeWebApplicationFactory factory)
    {
        _client = factory.CreateClient();
    }

    // CA1
    [Fact]
    public async Task PostSessions_WithValidTitle_Returns201AndPersistsDraft()
    {
        // Arrange
        var body = new { title = "Test session" };

        // Act
        var response = await _client.PostAsJsonAsync("/api/sessions", body);

        // Assert — 201 + body
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await response.Content.ReadFromJsonAsync<SessionDto>(JsonOpts);
        created.Should().NotBeNull();
        created!.Id.Should().BeGreaterThan(0);
        created.Status.Should().Be("Draft");
        created.Title.Should().Be("Test session");

        // Vérifier la persistance via GET
        var get = await _client.GetAsync($"/api/sessions/{created.Id}");
        get.StatusCode.Should().Be(HttpStatusCode.OK);
        var fetched = await get.Content.ReadFromJsonAsync<SessionDto>(JsonOpts);
        fetched!.Id.Should().Be(created.Id);
        fetched.Status.Should().Be("Draft");
    }

    // CA11
    [Fact]
    public async Task GetSessions_WithMoreThan10_PaginatesAndOrdersByUpdatedAtDesc()
    {
        // Arrange — créer 12 sessions en séquence pour avoir des UpdatedAt distincts
        var createdIds = new List<int>();
        for (var i = 0; i < 12; i++)
        {
            var r = await _client.PostAsJsonAsync("/api/sessions", new { title = $"Pagination session {i:D2}" });
            r.StatusCode.Should().Be(HttpStatusCode.Created);
            var s = await r.Content.ReadFromJsonAsync<SessionDto>(JsonOpts);
            createdIds.Add(s!.Id);
            // Petit délai pour garantir UpdatedAt distinct (résolution DateTime)
            await Task.Delay(5);
        }

        // Act — page 1
        var page1Response = await _client.GetAsync("/api/sessions?page=1&pageSize=10");
        page1Response.StatusCode.Should().Be(HttpStatusCode.OK);
        var page1 = await page1Response.Content.ReadFromJsonAsync<PagedResult<SessionDto>>(JsonOpts);

        // Act — page 2
        var page2Response = await _client.GetAsync("/api/sessions?page=2&pageSize=10");
        page2Response.StatusCode.Should().Be(HttpStatusCode.OK);
        var page2 = await page2Response.Content.ReadFromJsonAsync<PagedResult<SessionDto>>(JsonOpts);

        // Assert — taille des pages
        page1!.Items.Count.Should().Be(10);
        page2!.Items.Count.Should().BeGreaterThanOrEqualTo(2,
            "les 2 sessions restantes de nos 12 créées doivent être en page 2");

        // Assert — ordre décroissant par UpdatedAt sur page 1
        page1.Items.Should().BeInDescendingOrder(s => s.UpdatedAt,
            "les sessions doivent être triées par dernière modification décroissante");

        // Assert — les 12 sessions créées figurent dans les pages combinées (aucun doublon)
        var allItems = page1.Items.Concat(page2.Items).ToList();
        allItems.Select(s => s.Id).Should().OnlyHaveUniqueItems();

        // La session créée en dernier (dernier ID) doit être en tête de page 1
        var lastCreatedId = createdIds.Last();
        page1.Items[0].Id.Should().Be(lastCreatedId,
            "la session la plus récente doit apparaître en premier");
    }

    // Dévalidation : Validated → Draft
    [Fact]
    public async Task PatchRevertToDraft_OnValidatedSession_Returns200AndBackToDraft()
    {
        // Arrange — créer puis valider
        var create = await _client.PostAsJsonAsync("/api/sessions", new { title = "À dévalider" });
        var created = await create.Content.ReadFromJsonAsync<SessionDto>(JsonOpts);
        var validate = await _client.PatchAsync($"/api/sessions/{created!.Id}/validate", null);
        validate.StatusCode.Should().Be(HttpStatusCode.OK);

        // Act — dévalider
        var revert = await _client.PatchAsync($"/api/sessions/{created.Id}/revert-to-draft", null);

        // Assert
        revert.StatusCode.Should().Be(HttpStatusCode.OK);
        var reverted = await revert.Content.ReadFromJsonAsync<SessionDto>(JsonOpts);
        reverted!.Status.Should().Be("Draft");
    }

    // Dévalidation refusée si déjà Draft
    [Fact]
    public async Task PatchRevertToDraft_OnDraftSession_Returns422()
    {
        var create = await _client.PostAsJsonAsync("/api/sessions", new { title = "Déjà Draft" });
        var created = await create.Content.ReadFromJsonAsync<SessionDto>(JsonOpts);

        var revert = await _client.PatchAsync($"/api/sessions/{created!.Id}/revert-to-draft", null);

        revert.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }
}
