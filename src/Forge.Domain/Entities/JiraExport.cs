namespace Forge.Domain.Entities;

public class JiraExport
{
    public int Id { get; private set; }
    public int SessionId { get; private set; }
    public int SpecVersionId { get; private set; }
    public int? CaIndex { get; private set; }  // NULL = Epic, 0..N = task by CA index
    public string JiraIssueKey { get; private set; } = string.Empty;
    public string JiraIssueType { get; private set; } = string.Empty;
    public DateTime ExportedAt { get; private set; }

    private JiraExport() { }

    public static JiraExport Create(int sessionId, int specVersionId, int? caIndex, string jiraIssueKey, string jiraIssueType)
    {
        return new JiraExport
        {
            SessionId = sessionId,
            SpecVersionId = specVersionId,
            CaIndex = caIndex,
            JiraIssueKey = jiraIssueKey,
            JiraIssueType = jiraIssueType,
            ExportedAt = DateTime.UtcNow
        };
    }

    public void UpdateKey(string newJiraIssueKey)
    {
        JiraIssueKey = newJiraIssueKey;
        ExportedAt = DateTime.UtcNow;
    }
}
