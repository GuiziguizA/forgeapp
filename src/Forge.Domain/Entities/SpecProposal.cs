using Forge.Domain.Enums;
using Forge.Domain.Exceptions;

namespace Forge.Domain.Entities;

public class SpecProposal
{
    public int Id { get; private set; }
    public int SessionId { get; private set; }
    public int AssistantMessageId { get; private set; }
    public string BaseSpecHash { get; private set; } = string.Empty;
    public string OperationsJson { get; private set; } = string.Empty;
    public SpecProposalStatus Status { get; private set; }
    public bool EditedByUser { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime? AppliedAt { get; private set; }

    // EF Core constructor
    private SpecProposal() { }

    public static SpecProposal Create(int sessionId, int assistantMessageId, string baseSpecHash, string operationsJson)
    {
        if (sessionId <= 0)
            throw new DomainException("SessionId must be a positive integer.");
        if (assistantMessageId <= 0)
            throw new DomainException("AssistantMessageId must be a positive integer.");
        if (string.IsNullOrWhiteSpace(baseSpecHash))
            throw new DomainException("BaseSpecHash cannot be empty.");
        if (baseSpecHash.Length != 64 || !IsHex(baseSpecHash))
            throw new DomainException("BaseSpecHash must be a 64-character lowercase hex string (SHA-256).");
        if (string.IsNullOrWhiteSpace(operationsJson))
            throw new DomainException("OperationsJson cannot be empty.");

        return new SpecProposal
        {
            SessionId = sessionId,
            AssistantMessageId = assistantMessageId,
            BaseSpecHash = baseSpecHash,
            OperationsJson = operationsJson,
            Status = SpecProposalStatus.Pending,
            EditedByUser = false,
            CreatedAt = DateTime.UtcNow
        };
    }

    // Pending → Accepted
    public void Accept(bool editedByUser = false)
    {
        if (Status != SpecProposalStatus.Pending)
            throw new DomainException($"Cannot accept a proposal in status '{Status}'. Only Pending proposals can be accepted.");

        Status = SpecProposalStatus.Accepted;
        EditedByUser = editedByUser;
        AppliedAt = DateTime.UtcNow;
    }

    // Pending → Rejected
    public void Reject()
    {
        if (Status != SpecProposalStatus.Pending)
            throw new DomainException($"Cannot reject a proposal in status '{Status}'. Only Pending proposals can be rejected.");

        Status = SpecProposalStatus.Rejected;
    }

    public void UpdateOperations(string newJson)
    {
        if (Status != SpecProposalStatus.Pending)
            throw new DomainException($"Cannot update operations on a proposal in status '{Status}'.");
        if (string.IsNullOrWhiteSpace(newJson))
            throw new DomainException("OperationsJson cannot be empty.");

        OperationsJson = newJson;
    }

    private static bool IsHex(string s)
        => s.All(c => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F'));
}
