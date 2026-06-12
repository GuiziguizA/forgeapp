namespace Forge.Application.DTOs;

public record SessionDto(
    int Id,
    string Title,
    string Status,
    string? JiraProjectKey,
    string? InitialContext,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    string? CurrentSpecContent = null);
