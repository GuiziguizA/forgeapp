using Forge.Application.DTOs;
using Forge.Application.Exceptions;
using Forge.Application.Interfaces;
using Forge.Domain.Entities;
using MediatR;

namespace Forge.Application.Queries;

public record ListSpecProposalsQuery(int SessionId) : IRequest<IReadOnlyList<SpecProposalDto>>;

public class ListSpecProposalsQueryHandler : IRequestHandler<ListSpecProposalsQuery, IReadOnlyList<SpecProposalDto>>
{
    private readonly ISessionRepository _sessions;
    private readonly ISpecProposalRepository _proposals;

    public ListSpecProposalsQueryHandler(ISessionRepository sessions, ISpecProposalRepository proposals)
    {
        _sessions = sessions;
        _proposals = proposals;
    }

    public async Task<IReadOnlyList<SpecProposalDto>> Handle(ListSpecProposalsQuery request, CancellationToken ct)
    {
        _ = await _sessions.GetByIdAsync(request.SessionId, ct)
            ?? throw new NotFoundException(nameof(Session), request.SessionId);

        var proposals = await _proposals.GetBySessionIdAsync(request.SessionId, ct);
        return proposals
            .Select(p => new SpecProposalDto(
                p.Id,
                p.SessionId,
                p.AssistantMessageId,
                p.BaseSpecHash,
                p.OperationsJson,
                p.Status,
                p.CreatedAt,
                p.AppliedAt,
                p.EditedByUser))
            .ToList();
    }
}
