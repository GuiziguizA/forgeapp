using Forge.Domain.Enums;

namespace Forge.Application.DTOs;

public record SpecProposalDto(
    int Id,
    int SessionId,
    int AssistantMessageId,
    string BaseSpecHash,
    string OperationsJson,
    SpecProposalStatus Status,
    DateTime CreatedAt,
    DateTime? AppliedAt,
    bool EditedByUser
);
