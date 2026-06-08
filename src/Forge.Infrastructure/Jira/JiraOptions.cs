namespace Forge.Infrastructure.Jira;

public class JiraOptions
{
    public string Mode { get; set; } = "Fake";
    public string McpUrl { get; set; } = "https://mcp.atlassian.com/v1/mcp/authv2";
    /// <summary>
    /// Atlassian API token. Set via environment variable Jira__ApiToken (ATLASSIAN_API_TOKEN).
    /// Never commit this value. Required when Jira:Mode = Real.
    /// </summary>
    public string? ApiToken { get; set; }
    /// <summary>
    /// Atlassian Cloud ID (tenant). Set via environment variable Jira__CloudId (ATLASSIAN_CLOUD_ID).
    /// Obtain it from: GET https://api.atlassian.com/oauth/token/accessible-resources
    /// </summary>
    public string? CloudId { get; set; }
    public int TimeoutSeconds { get; set; } = 30;
}
