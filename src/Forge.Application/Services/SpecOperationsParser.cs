using System.Text.Json;
using Forge.Application.DTOs;

namespace Forge.Application.Services;

/// <summary>
/// Parse le JSON-ops d'une proposition vers un <see cref="SpecOperationsDto"/>.
/// Accepte soit le tableau seul <c>[...]</c>, soit l'enveloppe <c>{ "operations": [...] }</c>.
/// Centralise la logique partagée entre l'application (accept) et le calcul de diff.
/// </summary>
public static class SpecOperationsParser
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static SpecOperationsDto Parse(string opsJson)
    {
        var trimmed = opsJson.Trim();

        if (trimmed.StartsWith("["))
        {
            var ops = JsonSerializer.Deserialize<List<SpecOperationDto>>(trimmed, JsonOptions)
                ?? throw new JsonException("Operations array deserialized to null.");
            return new SpecOperationsDto(ops);
        }

        using var doc = JsonDocument.Parse(trimmed);
        if (doc.RootElement.TryGetProperty("operations", out var opsElement))
        {
            var ops = JsonSerializer.Deserialize<List<SpecOperationDto>>(opsElement.GetRawText(), JsonOptions)
                ?? throw new JsonException("'operations' property deserialized to null.");
            return new SpecOperationsDto(ops);
        }

        throw new JsonException("JSON does not contain an 'operations' property.");
    }
}
