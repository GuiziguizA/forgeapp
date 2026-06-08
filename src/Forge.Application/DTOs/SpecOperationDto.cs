using System.Text.Json.Serialization;

namespace Forge.Application.DTOs;

/// <summary>
/// Représente une opération unitaire du JSON-ops (ADR-012).
/// Les propriétés correspondent exactement aux champs du JSON Schema.
/// </summary>
public record SpecOperationDto(
    [property: JsonPropertyName("op")] string Op,
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("section")] string? Section,
    [property: JsonPropertyName("id")] string? Id,
    [property: JsonPropertyName("content")] string? Content,
    [property: JsonPropertyName("position")] string? Position
);

/// <summary>
/// Enveloppe le tableau d'opérations JSON-ops issu de Claude (ADR-012).
/// </summary>
public record SpecOperationsDto(
    [property: JsonPropertyName("operations")] List<SpecOperationDto> Operations
);
