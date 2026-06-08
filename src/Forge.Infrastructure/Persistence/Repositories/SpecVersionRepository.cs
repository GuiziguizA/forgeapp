using Forge.Application.Interfaces;
using Forge.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Forge.Infrastructure.Persistence.Repositories;

// ADR-006: no UpdateAsync — SpecVersion is immutable
public class SpecVersionRepository : ISpecVersionRepository
{
    private readonly ForgeDbContext _db;

    public SpecVersionRepository(ForgeDbContext db) => _db = db;

    public async Task<SpecVersion> AddAsync(SpecVersion specVersion, CancellationToken ct = default)
    {
        _db.SpecVersions.Add(specVersion);
        await _db.SaveChangesAsync(ct);
        return specVersion;
    }

    public async Task<IReadOnlyList<SpecVersion>> GetBySessionIdAsync(int sessionId, CancellationToken ct = default)
        => await _db.SpecVersions.AsNoTracking()
            .Where(v => v.SessionId == sessionId)
            .OrderByDescending(v => v.VersionNumber)
            .ToListAsync(ct);

    public Task<SpecVersion?> GetByIdAsync(int id, CancellationToken ct = default)
        => _db.SpecVersions.AsNoTracking().FirstOrDefaultAsync(v => v.Id == id, ct);

    public Task<SpecVersion?> GetLatestAsync(int sessionId, CancellationToken ct = default)
        => _db.SpecVersions.AsNoTracking()
            .Where(v => v.SessionId == sessionId)
            .OrderByDescending(v => v.VersionNumber)
            .FirstOrDefaultAsync(ct);

    public async Task<int> GetNextVersionNumberAsync(int sessionId, CancellationToken ct = default)
    {
        var max = await _db.SpecVersions
            .Where(v => v.SessionId == sessionId)
            .MaxAsync(v => (int?)v.VersionNumber, ct);
        return (max ?? 0) + 1;
    }
}
