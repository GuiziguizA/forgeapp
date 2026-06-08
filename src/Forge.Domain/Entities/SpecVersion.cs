namespace Forge.Domain.Entities;

// RG3: immutable — no Update method exposed
public class SpecVersion
{
    public int Id { get; private set; }
    public int SessionId { get; private set; }
    public int VersionNumber { get; private set; }
    public string Content { get; private set; } = string.Empty;
    public DateTime CreatedAt { get; private set; }

    private SpecVersion() { }

    public static SpecVersion Create(int sessionId, int versionNumber, string content)
    {
        return new SpecVersion
        {
            SessionId = sessionId,
            VersionNumber = versionNumber,
            Content = content,
            CreatedAt = DateTime.UtcNow
        };
    }
}
