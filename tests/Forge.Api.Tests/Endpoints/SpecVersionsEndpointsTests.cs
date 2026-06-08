using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Forge.Api.Tests.Infrastructure;
using Forge.Application.DTOs;

namespace Forge.Api.Tests.Endpoints;

public class SpecVersionsEndpointsTests : IClassFixture<ForgeWebApplicationFactory>
{
    private readonly HttpClient _client;
    private static readonly JsonSerializerOptions JsonOpts =
        new(JsonSerializerDefaults.Web);

    public SpecVersionsEndpointsTests(ForgeWebApplicationFactory factory)
    {
        _client = factory.CreateClient();
    }

    // CA5
    [Fact]
    public async Task GetSpecVersions_OnSessionWith3Versions_ReturnsAllInOrder()
    {
        // Arrange — créer une session
        var createResp = await _client.PostAsJsonAsync("/api/sessions", new { title = "CA5 spec session" });
        createResp.StatusCode.Should().Be(HttpStatusCode.Created);
        var session = await createResp.Content.ReadFromJsonAsync<SessionDto>(JsonOpts);

        // Sauvegarder 3 versions de spec successivement
        var contents = new[]
        {
            "# Spec v1\nContenu initial",
            "# Spec v2\nContenu mis à jour",
            "# Spec v3\nContenu final"
        };

        foreach (var content in contents)
        {
            var saveResp = await _client.PostAsJsonAsync(
                $"/api/sessions/{session!.Id}/spec-versions",
                new { content });
            saveResp.StatusCode.Should().Be(HttpStatusCode.Created);
        }

        // Act
        var listResp = await _client.GetAsync($"/api/sessions/{session!.Id}/spec-versions");

        // Assert
        listResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var versions = await listResp.Content.ReadFromJsonAsync<IReadOnlyList<SpecVersionDto>>(JsonOpts);

        versions.Should().HaveCount(3, "3 versions ont été sauvegardées");

        // Le repository retourne par versionNumber DESC (la plus récente en premier)
        versions!.Should().BeInDescendingOrder(v => v.VersionNumber);

        // Numéros présents : 3, 2, 1
        versions[0].VersionNumber.Should().Be(3);
        versions[1].VersionNumber.Should().Be(2);
        versions[2].VersionNumber.Should().Be(1);

        // Contenu lisible et correct (ordre inverse des sauvegardes)
        versions[0].Content.Should().Be(contents[2]);
        versions[1].Content.Should().Be(contents[1]);
        versions[2].Content.Should().Be(contents[0]);

        // Horodatage présent
        versions.Should().AllSatisfy(v => v.CreatedAt.Should().NotBe(default));
    }
}
