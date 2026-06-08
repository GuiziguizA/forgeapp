using Forge.Application.Interfaces;
using Forge.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Forge.Infrastructure.Persistence.Repositories;

public class SpecProposalRepository : ISpecProposalRepository
{
    private readonly ForgeDbContext _db;

    public SpecProposalRepository(ForgeDbContext db) => _db = db;

    public async Task<SpecProposal> AddAsync(SpecProposal proposal, CancellationToken ct = default)
    {
        _db.SpecProposals.Add(proposal);
        await _db.SaveChangesAsync(ct);
        return proposal;
    }

    public Task<SpecProposal?> GetByIdAsync(int id, CancellationToken ct = default)
        => _db.SpecProposals.FirstOrDefaultAsync(p => p.Id == id, ct);

    public async Task<IReadOnlyList<SpecProposal>> GetBySessionIdAsync(int sessionId, CancellationToken ct = default)
        => await _db.SpecProposals
            .Where(p => p.SessionId == sessionId)
            .OrderByDescending(p => p.CreatedAt)
            .ToListAsync(ct);

    public async Task UpdateAsync(SpecProposal proposal, CancellationToken ct = default)
    {
        _db.SpecProposals.Update(proposal);
        await _db.SaveChangesAsync(ct);
    }
}
