using Forge.Application.Exceptions;
using Forge.Application.Interfaces;
using Microsoft.Extensions.Logging;

namespace Forge.Infrastructure.Jira;

/// <summary>
/// In-memory fake for IJiraMcpClient.
/// Used by default until ADR-007 is resolved and RealJiraMcpClient is implemented.
/// Set SimulateFailureNext = true to trigger a JiraMcpException on the next call (for CA15 tests).
/// </summary>
public class FakeJiraMcpClient : IJiraMcpClient
{
    private readonly ILogger<FakeJiraMcpClient> _logger;

    public bool SimulateFailureNext { get; set; }

    // Recorded calls for test assertions
    public List<(string Method, object Input)> RecordedCalls { get; } = new();

    public FakeJiraMcpClient(ILogger<FakeJiraMcpClient> logger) => _logger = logger;

    public Task<JiraIssueKey> CreateEpicAsync(JiraEpicInput input, CancellationToken ct = default)
    {
        ThrowIfSimulatingFailure();
        var key = $"FAKE-EPIC-{Guid.NewGuid():N}";
        RecordedCalls.Add(("CreateEpic", input));
        _logger.LogInformation("FakeJiraMcpClient.CreateEpic Key={Key}", key);
        return Task.FromResult(new JiraIssueKey(key));
    }

    public Task<JiraIssueKey> UpdateEpicAsync(string issueKey, JiraEpicInput input, CancellationToken ct = default)
    {
        ThrowIfSimulatingFailure();
        RecordedCalls.Add(("UpdateEpic", (issueKey, input)));
        _logger.LogInformation("FakeJiraMcpClient.UpdateEpic Key={Key}", issueKey);
        return Task.FromResult(new JiraIssueKey(issueKey));
    }

    public Task<JiraIssueKey> CreateTaskAsync(JiraTaskInput input, CancellationToken ct = default)
    {
        ThrowIfSimulatingFailure();
        var key = $"FAKE-TASK-{Guid.NewGuid():N}";
        RecordedCalls.Add(("CreateTask", input));
        _logger.LogInformation("FakeJiraMcpClient.CreateTask Key={Key} CaIndex={CaIndex}", key, input.CaIndex);
        return Task.FromResult(new JiraIssueKey(key));
    }

    public Task<JiraIssueKey> UpdateTaskAsync(string issueKey, JiraTaskInput input, CancellationToken ct = default)
    {
        ThrowIfSimulatingFailure();
        RecordedCalls.Add(("UpdateTask", (issueKey, input)));
        _logger.LogInformation("FakeJiraMcpClient.UpdateTask Key={Key} CaIndex={CaIndex}", issueKey, input.CaIndex);
        return Task.FromResult(new JiraIssueKey(issueKey));
    }

    public Task<JiraIssueKey?> GetIssueAsync(string issueKey, CancellationToken ct = default)
    {
        RecordedCalls.Add(("GetIssue", issueKey));
        return Task.FromResult<JiraIssueKey?>(new JiraIssueKey(issueKey));
    }

    private void ThrowIfSimulatingFailure()
    {
        if (!SimulateFailureNext) return;
        SimulateFailureNext = false;
        throw new JiraMcpException("Simulated MCP failure for testing (CA15).");
    }
}
