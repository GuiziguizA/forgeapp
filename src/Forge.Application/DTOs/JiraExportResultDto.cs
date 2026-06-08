namespace Forge.Application.DTOs;

public record JiraExportResultDto(
    string EpicKey,
    IReadOnlyList<string> TaskKeys,
    int Created,
    int Updated);
