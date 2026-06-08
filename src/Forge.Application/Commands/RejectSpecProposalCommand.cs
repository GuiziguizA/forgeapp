using Forge.Application.Exceptions;
using Forge.Application.Interfaces;
using Forge.Domain.Entities;
using Forge.Domain.Enums;
using MediatR;

namespace Forge.Application.Commands;

public record RejectSpecProposalCommand(int SessionId, int ProposalId) : IRequest;

public class RejectSpecProposalCommandHandler : IRequestHandler<RejectSpecProposalCommand>
{
    private readonly ISpecProposalRepository _proposals;

    public RejectSpecProposalCommandHandler(ISpecProposalRepository proposals)
    {
        _proposals = proposals;
    }

    public async Task Handle(RejectSpecProposalCommand request, CancellationToken ct)
    {
        var proposal = await _proposals.GetByIdAsync(request.ProposalId, ct)
            ?? throw new NotFoundException(nameof(SpecProposal), request.ProposalId);

        if (proposal.Status != SpecProposalStatus.Pending)
            throw new Forge.Domain.Exceptions.DomainException(
                $"Cannot reject proposal '{request.ProposalId}' in status '{proposal.Status}'. Only Pending proposals can be rejected.");

        proposal.Reject();
        await _proposals.UpdateAsync(proposal, ct);
    }
}
