using Forge.Domain.Enums;

namespace Forge.Domain.Entities;

// RG4: append-only — no Update method
public class Message
{
    public int Id { get; private set; }
    public int SessionId { get; private set; }
    public MessageRole Role { get; private set; }
    public string Content { get; private set; } = string.Empty;
    public int SequenceIndex { get; private set; }
    public DateTime CreatedAt { get; private set; }

    private Message() { }

    public static Message Create(int sessionId, MessageRole role, string content, int sequenceIndex)
    {
        return new Message
        {
            SessionId = sessionId,
            Role = role,
            Content = content,
            SequenceIndex = sequenceIndex,
            CreatedAt = DateTime.UtcNow
        };
    }
}
