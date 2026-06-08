namespace Forge.Application.DTOs;

public record MessageDto(
    int Id,
    int SessionId,
    string Role,
    string Content,
    int SequenceIndex,
    DateTime CreatedAt);
