using System.Text.Json;
using Forge.Application.DTOs;
using Forge.Application.Exceptions;
using Forge.Application.Interfaces;
using Forge.Application.Services;
using Forge.Domain.Entities;
using MediatR;

namespace Forge.Application.Queries;

/// <summary>
/// Calcule le diff d'une proposition (par opération) contre la spec courante de la session,
/// pour affichage merge-request dans le panneau Spécification.
/// </summary>
public record GetSpecProposalDiffQuery(int SessionId, int ProposalId) : IRequest<SpecProposalDiffDto>;

public class GetSpecProposalDiffQueryHandler : IRequestHandler<GetSpecProposalDiffQuery, SpecProposalDiffDto>
{
    private readonly ISpecProposalRepository _proposals;
    private readonly ISessionRepository _sessions;
    private readonly SpecOperationApplier _applier;

    public GetSpecProposalDiffQueryHandler(
        ISpecProposalRepository proposals,
        ISessionRepository sessions,
        SpecOperationApplier applier)
    {
        _proposals = proposals;
        _sessions = sessions;
        _applier = applier;
    }

    public async Task<SpecProposalDiffDto> Handle(GetSpecProposalDiffQuery request, CancellationToken ct)
    {
        var proposal = await _proposals.GetByIdAsync(request.ProposalId, ct)
            ?? throw new NotFoundException(nameof(SpecProposal), request.ProposalId);

        var session = await _sessions.GetByIdAsync(request.SessionId, ct)
            ?? throw new NotFoundException(nameof(Session), request.SessionId);

        var currentContent = session.CurrentSpecContent ?? string.Empty;
        var hashMatchesCurrent = SpecHasher.Compute(currentContent) == proposal.BaseSpecHash;

        SpecOperationsDto ops;
        try
        {
            ops = SpecOperationsParser.Parse(proposal.OperationsJson);
        }
        catch (JsonException ex)
        {
            throw new SpecOperationException($"Invalid operations JSON: {ex.Message}", ex);
        }

        var hunks = _applier.ComputeHunks(currentContent, ops);

        return new SpecProposalDiffDto(
            proposal.Id,
            currentContent,
            proposal.BaseSpecHash,
            hashMatchesCurrent,
            hunks);
    }
}
