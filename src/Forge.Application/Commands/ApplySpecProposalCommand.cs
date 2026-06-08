using System.Text.Json;
using Forge.Application.DTOs;
using Forge.Application.Exceptions;
using Forge.Application.Interfaces;
using Forge.Application.Services;
using Forge.Domain.Entities;
using Forge.Domain.Enums;
using MediatR;

namespace Forge.Application.Commands;

public record ApplySpecProposalCommand(
    int SessionId,
    int ProposalId,
    string? EditedOperationsJson
) : IRequest<ApplySpecProposalResultDto>;

public class ApplySpecProposalCommandHandler : IRequestHandler<ApplySpecProposalCommand, ApplySpecProposalResultDto>
{
    private readonly ISpecProposalRepository _proposals;
    private readonly ISessionRepository _sessions;
    private readonly SpecOperationApplier _applier;

    public ApplySpecProposalCommandHandler(
        ISpecProposalRepository proposals,
        ISessionRepository sessions,
        SpecOperationApplier applier)
    {
        _proposals = proposals;
        _sessions = sessions;
        _applier = applier;
    }

    public async Task<ApplySpecProposalResultDto> Handle(ApplySpecProposalCommand request, CancellationToken ct)
    {
        // 1. Charge la proposition
        var proposal = await _proposals.GetByIdAsync(request.ProposalId, ct)
            ?? throw new NotFoundException(nameof(SpecProposal), request.ProposalId);

        // 2. Guard : statut Pending
        if (proposal.Status != SpecProposalStatus.Pending)
            throw new Forge.Domain.Exceptions.DomainException(
                $"Cannot apply proposal '{request.ProposalId}' in status '{proposal.Status}'. Only Pending proposals can be applied.");

        // 3. Charge la session
        var session = await _sessions.GetByIdAsync(request.SessionId, ct)
            ?? throw new NotFoundException(nameof(Session), request.SessionId);

        // 4. Guard RG7 / ADR-016 : session doit être Draft
        if (session.Status != SessionStatus.Draft)
            throw new Forge.Domain.Exceptions.DomainException(
                "Session is frozen, cannot apply spec changes.");

        // 5. Contrôle concurrence optimiste D2 : hash courant == baseSpecHash
        var currentContent = session.CurrentSpecContent ?? string.Empty;
        var currentHash = SpecHasher.Compute(currentContent);
        if (proposal.BaseSpecHash != currentHash)
            throw new SpecConflictException();

        // 6. Parse les opérations (editées ou originales)
        var opsJson = request.EditedOperationsJson ?? proposal.OperationsJson;
        SpecOperationsDto ops;
        try
        {
            ops = ParseOperations(opsJson);
        }
        catch (JsonException ex)
        {
            throw new SpecOperationException($"Invalid operations JSON: {ex.Message}", ex);
        }

        // 7. Applique les opérations
        var newContent = _applier.Apply(currentContent, ops);

        // 8. Met à jour la session
        session.UpdateCurrentSpecContent(newContent);
        await _sessions.UpdateAsync(session, ct);

        // 9. Accepte la proposition
        var editedByUser = request.EditedOperationsJson != null;
        proposal.Accept(editedByUser);
        await _proposals.UpdateAsync(proposal, ct);

        return new ApplySpecProposalResultDto(proposal.Id, newContent);
    }

    private static SpecOperationsDto ParseOperations(string opsJson)
    {
        // Accepte soit le JSON complet { "operations": [...] } soit le tableau seul [...]
        var trimmed = opsJson.Trim();

        if (trimmed.StartsWith("["))
        {
            var ops = JsonSerializer.Deserialize<List<SpecOperationDto>>(trimmed,
                new JsonSerializerOptions(JsonSerializerDefaults.Web))
                ?? throw new JsonException("Operations array deserialized to null.");
            return new SpecOperationsDto(ops);
        }

        // JSON complet — peut contenir baseSpecHash et operations
        using var doc = JsonDocument.Parse(trimmed);
        if (doc.RootElement.TryGetProperty("operations", out var opsElement))
        {
            var ops = JsonSerializer.Deserialize<List<SpecOperationDto>>(
                opsElement.GetRawText(),
                new JsonSerializerOptions(JsonSerializerDefaults.Web))
                ?? throw new JsonException("'operations' property deserialized to null.");
            return new SpecOperationsDto(ops);
        }

        throw new JsonException("JSON does not contain an 'operations' property.");
    }
}
