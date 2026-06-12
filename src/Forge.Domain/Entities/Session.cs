using Forge.Domain.Enums;
using Forge.Domain.Exceptions;

namespace Forge.Domain.Entities;

public class Session
{
    public int Id { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public SessionStatus Status { get; private set; }
    public string? JiraProjectKey { get; private set; }
    public string? InitialContext { get; private set; }
    public string? CurrentSpecContent { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    // EF Core constructor
    private Session() { }

    public const int InitialContextMaxLength = 4000;

    public static Session Create(string title, string? jiraProjectKey = null, string? initialContext = null)
    {
        if (string.IsNullOrWhiteSpace(title))
            throw new DomainException("Session title cannot be empty.");
        if (title.Length > 500)
            throw new DomainException("Session title cannot exceed 500 characters.");
        if (initialContext is not null && initialContext.Length > InitialContextMaxLength)
            throw new DomainException(
                $"Session initial context cannot exceed {InitialContextMaxLength} characters.");

        var now = DateTime.UtcNow;
        return new Session
        {
            Title = title.Trim(),
            Status = SessionStatus.Draft,
            JiraProjectKey = jiraProjectKey,
            InitialContext = string.IsNullOrWhiteSpace(initialContext) ? null : initialContext.Trim(),
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    // RG2: draft → validated
    public void Validate()
    {
        if (Status != SessionStatus.Draft)
            throw new DomainException($"Cannot validate a session in status '{Status}'.");
        Status = SessionStatus.Validated;
        UpdatedAt = DateTime.UtcNow;
    }

    // RG2: validated → archived
    public void Archive()
    {
        if (Status != SessionStatus.Validated)
            throw new DomainException($"Cannot archive a session in status '{Status}'.");
        Status = SessionStatus.Archived;
        UpdatedAt = DateTime.UtcNow;
    }

    // Dévalidation : validated → draft (rouvrir une session validée pour continuer à travailler).
    // Archived reste terminal (une session archivée ne se rouvre pas).
    public void ReturnToDraft()
    {
        if (Status != SessionStatus.Validated)
            throw new DomainException($"Cannot revert a session in status '{Status}' to Draft.");
        Status = SessionStatus.Draft;
        UpdatedAt = DateTime.UtcNow;
    }

    public void UpdateCurrentSpecContent(string newContent)
    {
        CurrentSpecContent = newContent;
        UpdatedAt = DateTime.UtcNow;
    }

    public void Touch()
    {
        UpdatedAt = DateTime.UtcNow;
    }
}
