using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Forge.Api.Tests.Infrastructure;
using Forge.Application.DTOs;

namespace Forge.Api.Tests.Endpoints;

public class MessagesEndpointsTests : IClassFixture<ForgeWebApplicationFactory>
{
    private readonly HttpClient _client;
    private static readonly JsonSerializerOptions JsonOpts =
        new(JsonSerializerDefaults.Web);

    public MessagesEndpointsTests(ForgeWebApplicationFactory factory)
    {
        _client = factory.CreateClient();
    }

    // CA2
    [Fact]
    public async Task PostMessage_OnDraftSession_Returns202AndPersistsUserMessage()
    {
        // Arrange — créer une session draft
        var createResp = await _client.PostAsJsonAsync("/api/sessions", new { title = "CA2 session" });
        createResp.StatusCode.Should().Be(HttpStatusCode.Created);
        var session = await createResp.Content.ReadFromJsonAsync<SessionDto>(JsonOpts);

        var messageContent = "Mon premier message utilisateur";

        // Act
        var msgResp = await _client.PostAsJsonAsync(
            $"/api/sessions/{session!.Id}/messages",
            new { content = messageContent });

        // Assert — 202 Accepted
        msgResp.StatusCode.Should().Be(HttpStatusCode.Accepted);
        var msg = await msgResp.Content.ReadFromJsonAsync<MessageDto>(JsonOpts);
        msg.Should().NotBeNull();
        msg!.Role.Should().Be("User");
        msg.Content.Should().Be(messageContent);
        msg.SequenceIndex.Should().Be(0);
        msg.SessionId.Should().Be(session.Id);
        msg.CreatedAt.Should().NotBe(default);
        // Horodatage UTC présent
        msg.CreatedAt.Kind.Should().Be(DateTimeKind.Utc,
            "le message doit avoir un horodatage UTC (RG5)");

        // Vérifier la persistance via GET /messages
        var listResp = await _client.GetAsync($"/api/sessions/{session.Id}/messages");
        listResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var messages = await listResp.Content.ReadFromJsonAsync<IReadOnlyList<MessageDto>>(JsonOpts);
        messages.Should().ContainSingle(m =>
            m.Role == "User" && m.Content == messageContent && m.SequenceIndex == 0);
    }

    // CA3
    [Fact]
    public async Task PostMessage_StreamsAssistantTokens_AndPersistsCompleteAssistantMessage()
    {
        // Arrange — créer une session et envoyer un message user
        var createResp = await _client.PostAsJsonAsync("/api/sessions", new { title = "CA3 stream session" });
        var session = await createResp.Content.ReadFromJsonAsync<SessionDto>(JsonOpts);
        await _client.PostAsJsonAsync(
            $"/api/sessions/{session!.Id}/messages",
            new { content = "Génère une spec" });

        // Act — appel SSE
        var streamResp = await _client.GetAsync(
            $"/api/sessions/{session.Id}/messages/stream",
            HttpCompletionOption.ResponseHeadersRead);

        // Assert — Content-Type SSE
        streamResp.StatusCode.Should().Be(HttpStatusCode.OK);
        streamResp.Content.Headers.ContentType!.MediaType.Should().Be("text/event-stream");

        // Lire tous les events SSE
        var sseLines = new List<string>();
        await using var stream = await streamResp.Content.ReadAsStreamAsync();
        using var reader = new System.IO.StreamReader(stream);
        while (!reader.EndOfStream)
        {
            var line = await reader.ReadLineAsync();
            if (line is not null)
                sseLines.Add(line);
        }

        // Extraire les events data: (tokens) et l'event complete:
        var dataLines = sseLines.Where(l => l.StartsWith("data:")).ToList();
        var completeLines = sseLines.Where(l => l.StartsWith("event: complete")).ToList();

        // Au moins 5 tokens cannés ("Hello", " ", "world", " ", "!")
        dataLines.Count.Should().BeGreaterThanOrEqualTo(5,
            "le FakeClaudeRunner émet 5 tokens cannés");
        completeLines.Should().ContainSingle("un seul event 'complete' doit être émis");

        // Vérifier la persistance du message assistant complet
        var listResp = await _client.GetAsync($"/api/sessions/{session.Id}/messages");
        var messages = await listResp.Content.ReadFromJsonAsync<IReadOnlyList<MessageDto>>(JsonOpts);
        var assistantMsg = messages!.FirstOrDefault(m => m.Role == "Assistant");
        assistantMsg.Should().NotBeNull("le message assistant complet doit être persisté après le stream");
        assistantMsg!.Content.Should().Be("Hello world !");
        assistantMsg.SequenceIndex.Should().Be(1,
            "le message assistant est le deuxième message (après le user à index 0)");
    }
}
