using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using FluentAssertions;
using Forge.Application.Exceptions;
using Forge.Application.Interfaces;
using Forge.Infrastructure.Jira;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using WireMock.Server;

namespace Forge.Infrastructure.Tests.Jira;

// WireMock démarre un vrai serveur HTTP sur un port dynamique.
// La parallélisation xUnit provoque des race conditions sur l'allocation de ports sous charge.
// La sérialisation de cette collection élimine la flakiness sans rien changer au comportement.
[Collection("WireMock")]
public class RealJiraMcpClientTests : IDisposable
{
    private readonly WireMockServer _server;
    private readonly HttpClient _httpClient;
    private readonly CapturingLogger<RealJiraMcpClient> _logger;
    private readonly JiraOptions _options;

    public RealJiraMcpClientTests()
    {
        _server = WireMockServer.Start();
        // Attente active que WireMock soit prêt à accepter des connexions.
        // Nécessaire sous charge (deux suites de tests en parallèle) où le démarrage
        // du serveur peut prendre quelques dizaines de millisecondes supplémentaires.
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!_server.IsStarted && DateTime.UtcNow < deadline)
            Thread.Sleep(20);

        _options = new JiraOptions
        {
            Mode = "Real",
            McpUrl = _server.Url!,
            ApiToken = "test-token-secret-xxx",
            CloudId = "test-cloud-123",
            TimeoutSeconds = 2,
        };
        _httpClient = new HttpClient { BaseAddress = new Uri(_server.Url!), Timeout = TimeSpan.FromSeconds(_options.TimeoutSeconds) };
        _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _options.ApiToken);
        _logger = new CapturingLogger<RealJiraMcpClient>();
    }

    public void Dispose()
    {
        _server.Stop();
        _server.Dispose();
        _httpClient.Dispose();
    }

    private RealJiraMcpClient Client() => new(_httpClient, Options.Create(_options), _logger);

    private static string OkResponse(string textPayload) =>
        JsonSerializer.Serialize(new
        {
            jsonrpc = "2.0",
            id = "1",
            result = new
            {
                content = new[] { new { type = "text", text = textPayload } },
                isError = false
            }
        });

    [Fact]
    public async Task CreateEpicAsync_OnSuccessfulResponse_ReturnsIssueKey()
    {
        _server.Given(Request.Create().UsingPost())
               .RespondWith(Response.Create()
                   .WithStatusCode(200)
                   .WithHeader("Content-Type", "application/json")
                   .WithBody(OkResponse("{\"key\":\"PROJ-123\",\"self\":\"https://x\"}")));

        var key = await Client().CreateEpicAsync(new JiraEpicInput("PROJ", "Title", "Desc"));

        key.Key.Should().Be("PROJ-123");
    }

    [Fact]
    public async Task CreateEpicAsync_WhenIssueKeyAppearsInPlainText_ExtractsViaRegex()
    {
        _server.Given(Request.Create().UsingPost())
               .RespondWith(Response.Create()
                   .WithStatusCode(200)
                   .WithBody(OkResponse("Created issue PROJ-987 successfully.")));

        var key = await Client().CreateEpicAsync(new JiraEpicInput("PROJ", "Title", "Desc"));

        key.Key.Should().Be("PROJ-987");
    }

    [Fact]
    public async Task CreateEpicAsync_OnHttp401_ThrowsJiraMcpException_WithExplicitMessage()
    {
        _server.Given(Request.Create().UsingPost())
               .RespondWith(Response.Create().WithStatusCode(401).WithBody("unauthorized"));

        var act = () => Client().CreateEpicAsync(new JiraEpicInput("PROJ", "T", "D"));

        var ex = await act.Should().ThrowAsync<JiraMcpException>();
        ex.Which.Message.Should().Contain("API token");
    }

    [Fact]
    public async Task CreateEpicAsync_OnHttp500_ThrowsJiraMcpException()
    {
        _server.Given(Request.Create().UsingPost())
               .RespondWith(Response.Create().WithStatusCode(500).WithBody("boom"));

        var act = () => Client().CreateEpicAsync(new JiraEpicInput("PROJ", "T", "D"));

        await act.Should().ThrowAsync<JiraMcpException>();
    }

    [Fact]
    public async Task CreateEpicAsync_OnTimeout_ThrowsJiraMcpException()
    {
        _server.Given(Request.Create().UsingPost())
               .RespondWith(Response.Create()
                   .WithStatusCode(200)
                   .WithBody(OkResponse("{\"key\":\"PROJ-1\"}"))
                   .WithDelay(TimeSpan.FromSeconds(5)));

        var act = () => Client().CreateEpicAsync(new JiraEpicInput("PROJ", "T", "D"));

        await act.Should().ThrowAsync<JiraMcpException>();
    }

    [Fact]
    public async Task CreateEpicAsync_OnIsErrorTrue_ThrowsJiraMcpException()
    {
        var body = JsonSerializer.Serialize(new
        {
            jsonrpc = "2.0",
            id = "1",
            result = new { content = new[] { new { type = "text", text = "project not found" } }, isError = true }
        });
        _server.Given(Request.Create().UsingPost())
               .RespondWith(Response.Create().WithStatusCode(200).WithBody(body));

        var act = () => Client().CreateEpicAsync(new JiraEpicInput("PROJ", "T", "D"));

        var ex = await act.Should().ThrowAsync<JiraMcpException>();
        ex.Which.Message.Should().Contain("project not found");
    }

    [Fact]
    public async Task DoesNotLogApiToken()
    {
        _server.Given(Request.Create().UsingPost())
               .RespondWith(Response.Create()
                   .WithStatusCode(200)
                   .WithBody(OkResponse("{\"key\":\"PROJ-1\"}")));

        await Client().CreateEpicAsync(new JiraEpicInput("PROJ", "T", "D"));

        _logger.Entries.Should().NotBeEmpty();
        _logger.Entries.Should().NotContain(e => e.Contains(_options.ApiToken!));
    }

    [Fact]
    public void Constructor_WithMissingCloudId_ThrowsInvalidOperationException()
    {
        var opts = new JiraOptions { Mode = "Real", McpUrl = _server.Url!, ApiToken = "x", CloudId = null };

        Action act = () => new RealJiraMcpClient(_httpClient, Options.Create(opts), _logger);

        act.Should().Throw<InvalidOperationException>().WithMessage("*CloudId*");
    }

    [Fact]
    public async Task UpdateEpicAsync_ReturnsSameIssueKey()
    {
        _server.Given(Request.Create().UsingPost())
               .RespondWith(Response.Create().WithStatusCode(200).WithBody(OkResponse("{\"updated\":true}")));

        var key = await Client().UpdateEpicAsync("PROJ-50", new JiraEpicInput("PROJ", "T", "D"));

        key.Key.Should().Be("PROJ-50");
    }
}

internal sealed class CapturingLogger<T> : ILogger<T>
{
    public List<string> Entries { get; } = new();

    public IDisposable BeginScope<TState>(TState state) where TState : notnull => NullScope.Instance;
    public bool IsEnabled(LogLevel logLevel) => true;
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        Entries.Add(formatter(state, exception));
    }

    private sealed class NullScope : IDisposable
    {
        public static readonly NullScope Instance = new();
        public void Dispose() { }
    }
}
