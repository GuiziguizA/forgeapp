namespace Forge.Application.Interfaces;

public record JiraIssueKey(string Key);

public record JiraEpicInput(string ProjectKey, string Title, string Description);

public record JiraTaskInput(string ProjectKey, string EpicKey, string Title, string Description, int CaIndex);

public interface IJiraMcpClient
{
    Task<JiraIssueKey> CreateEpicAsync(JiraEpicInput input, CancellationToken ct = default);
    Task<JiraIssueKey> UpdateEpicAsync(string issueKey, JiraEpicInput input, CancellationToken ct = default);
    Task<JiraIssueKey> CreateTaskAsync(JiraTaskInput input, CancellationToken ct = default);
    Task<JiraIssueKey> UpdateTaskAsync(string issueKey, JiraTaskInput input, CancellationToken ct = default);
    Task<JiraIssueKey?> GetIssueAsync(string issueKey, CancellationToken ct = default);
}
