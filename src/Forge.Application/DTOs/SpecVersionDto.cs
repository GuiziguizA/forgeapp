namespace Forge.Application.DTOs;

public record SpecVersionDto(
    int Id,
    int SessionId,
    int VersionNumber,
    string Content,
    DateTime CreatedAt);
