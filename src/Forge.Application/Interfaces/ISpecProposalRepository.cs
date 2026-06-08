using Forge.Domain.Entities;

namespace Forge.Application.Interfaces;

public interface ISpecProposalRepository
{
    Task<SpecProposal> AddAsync(SpecProposal proposal, CancellationToken ct = default);
    Task<SpecProposal?> GetByIdAsync(int id, CancellationToken ct = default);
    Task<IReadOnlyList<SpecProposal>> GetBySessionIdAsync(int sessionId, CancellationToken ct = default);
    Task UpdateAsync(SpecProposal proposal, CancellationToken ct = default);
}
