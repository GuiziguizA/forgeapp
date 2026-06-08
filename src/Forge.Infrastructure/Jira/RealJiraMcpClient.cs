using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Forge.Application.Exceptions;
using Forge.Application.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Forge.Infrastructure.Jira;

/// <summary>
/// HTTP/JSON-RPC 2.0 client for the Atlassian Rovo MCP Server (ADR-007).
/// Endpoint: https://mcp.atlassian.com/v1/mcp/authv2
/// Auth: Bearer ATLASSIAN_API_TOKEN
/// </summary>
public class RealJiraMcpClient : IJiraMcpClient
{
    private static readonly Regex IssueKeyPattern = new(@"\b([A-Z][A-Z0-9_]+-\d+)\b", RegexOptions.Compiled);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _http;
    private readonly JiraOptions _options;
    private readonly ILogger<RealJiraMcpClient> _logger;

    public RealJiraMcpClient(HttpClient http, IOptions<JiraOptions> options, ILogger<RealJiraMcpClient> logger)
    {
        _http = http;
        _options = options.Value;
        _logger = logger;

        if (string.IsNullOrWhiteSpace(_options.CloudId))
            throw new InvalidOperationException("Jira:CloudId (ATLASSIAN_CLOUD_ID) is required when Jira:Mode=Real.");
    }

    public Task<JiraIssueKey> CreateEpicAsync(JiraEpicInput input, CancellationToken ct = default) =>
        CallCreateIssueAsync("Epic", input.ProjectKey, input.Title, input.Description, parentKey: null, ct);

    public Task<JiraIssueKey> UpdateEpicAsync(string issueKey, JiraEpicInput input, CancellationToken ct = default) =>
        CallEditIssueAsync(issueKey, input.Title, input.Description, ct);

    public Task<JiraIssueKey> CreateTaskAsync(JiraTaskInput input, CancellationToken ct = default) =>
        CallCreateIssueAsync("Task", input.ProjectKey, input.Title, input.Description, input.EpicKey, ct);

    public Task<JiraIssueKey> UpdateTaskAsync(string issueKey, JiraTaskInput input, CancellationToken ct = default) =>
        CallEditIssueAsync(issueKey, input.Title, input.Description, ct);

    public async Task<JiraIssueKey?> GetIssueAsync(string issueKey, CancellationToken ct = default)
    {
        try
        {
            var args = new Dictionary<string, object>
            {
                ["cloudId"] = _options.CloudId!,
                ["issueKey"] = issueKey,
            };
            var text = await CallToolAsync("getJiraIssue", args, ct);
            return new JiraIssueKey(ExtractIssueKey(text) ?? issueKey);
        }
        catch (JiraMcpException ex) when (ex.Message.Contains("404", StringComparison.Ordinal))
        {
            return null;
        }
    }

    private async Task<JiraIssueKey> CallCreateIssueAsync(
        string issueType, string projectKey, string title, string description, string? parentKey, CancellationToken ct)
    {
        var args = new Dictionary<string, object>
        {
            ["cloudId"] = _options.CloudId!,
            ["projectKey"] = projectKey,
            ["issueType"] = issueType,
            ["summary"] = title,
            ["description"] = description,
        };
        if (!string.IsNullOrEmpty(parentKey))
            args["parentKey"] = parentKey;

        var text = await CallToolAsync("createJiraIssue", args, ct);
        var key = ExtractIssueKey(text)
            ?? throw new JiraMcpException($"Impossible d'extraire l'issueKey de la réponse MCP: {Truncate(text, 200)}");
        return new JiraIssueKey(key);
    }

    private async Task<JiraIssueKey> CallEditIssueAsync(string issueKey, string title, string description, CancellationToken ct)
    {
        var args = new Dictionary<string, object>
        {
            ["cloudId"] = _options.CloudId!,
            ["issueKey"] = issueKey,
            ["summary"] = title,
            ["description"] = description,
        };
        await CallToolAsync("editJiraIssue", args, ct);
        return new JiraIssueKey(issueKey);
    }

    private async Task<string> CallToolAsync(string toolName, Dictionary<string, object> arguments, CancellationToken ct)
    {
        var request = new McpJsonRpcRequest(
            Jsonrpc: "2.0",
            Id: Guid.NewGuid().ToString("N"),
            Method: "tools/call",
            Params: new McpToolCallParams(toolName, arguments));

        var payload = JsonSerializer.Serialize(request, JsonOptions);
        using var content = new StringContent(payload, Encoding.UTF8, "application/json");

        _logger.LogInformation("JiraMcpClient.Request method={Tool} cloudId={CloudId}", toolName, _options.CloudId);
        var started = System.Diagnostics.Stopwatch.StartNew();

        HttpResponseMessage response;
        try
        {
            response = await _http.PostAsync(string.Empty, content, ct);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            _logger.LogError(ex, "JiraMcpClient.Error method={Tool} reason=timeout", toolName);
            throw new JiraMcpException($"Timeout calling Jira MCP tool '{toolName}' after {_options.TimeoutSeconds}s.", ex);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "JiraMcpClient.Error method={Tool} reason=network", toolName);
            throw new JiraMcpException($"Network error calling Jira MCP tool '{toolName}'.", ex);
        }

        var body = await response.Content.ReadAsStringAsync(ct);

        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            _logger.LogError("JiraMcpClient.Error method={Tool} statusCode={StatusCode}", toolName, (int)response.StatusCode);
            throw new JiraMcpException(
                $"API token Atlassian invalide ou non autorisé pour Rovo MCP (HTTP {(int)response.StatusCode}). Vérifie ATLASSIAN_API_TOKEN et l'activation du mode API token côté admin Atlassian.");
        }

        if (!response.IsSuccessStatusCode)
        {
            _logger.LogError("JiraMcpClient.Error method={Tool} statusCode={StatusCode}", toolName, (int)response.StatusCode);
            throw new JiraMcpException($"HTTP {(int)response.StatusCode} from Jira MCP tool '{toolName}': {Truncate(body, 300)}");
        }

        McpJsonRpcResponse? rpc;
        try
        {
            rpc = JsonSerializer.Deserialize<McpJsonRpcResponse>(body, JsonOptions);
        }
        catch (JsonException ex)
        {
            throw new JiraMcpException($"Invalid JSON-RPC response from Jira MCP tool '{toolName}': {Truncate(body, 200)}", ex);
        }

        if (rpc?.Error is { } err)
            throw new JiraMcpException($"Jira MCP returned JSON-RPC error {err.Code}: {err.Message}");

        if (rpc?.Result is { IsError: true } errorResult)
        {
            var msg = string.Join(" | ", errorResult.Content?.Select(c => c.Text) ?? Array.Empty<string>());
            throw new JiraMcpException($"Jira MCP tool '{toolName}' returned isError=true: {Truncate(msg, 300)}");
        }

        var text = rpc?.Result?.Content?.FirstOrDefault()?.Text ?? string.Empty;
        _logger.LogInformation("JiraMcpClient.Response method={Tool} durationMs={DurationMs}", toolName, started.ElapsedMilliseconds);
        return text;
    }

    private static string? ExtractIssueKey(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;

        try
        {
            using var doc = JsonDocument.Parse(text);
            if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                doc.RootElement.TryGetProperty("key", out var keyProp) &&
                keyProp.ValueKind == JsonValueKind.String)
            {
                return keyProp.GetString();
            }
        }
        catch (JsonException) { /* fall through to regex */ }

        var match = IssueKeyPattern.Match(text);
        return match.Success ? match.Groups[1].Value : null;
    }

    private static string Truncate(string s, int max) =>
        s.Length <= max ? s : s[..max] + "…";
}
