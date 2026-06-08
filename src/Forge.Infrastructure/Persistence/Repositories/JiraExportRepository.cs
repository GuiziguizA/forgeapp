using Forge.Application.Interfaces;
using Forge.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Forge.Infrastructure.Persistence.Repositories;

public class JiraExportRepository : IJiraExportRepository
{
    private readonly ForgeDbContext _db;

    public JiraExportRepository(ForgeDbContext db) => _db = db;

    public async Task<IReadOnlyList<JiraExport>> GetBySessionIdAsync(int sessionId, CancellationToken ct = default)
        => await _db.JiraExports.AsNoTracking()
            .Where(e => e.SessionId == sessionId)
            .ToListAsync(ct);

    public async Task AddRangeAsync(IEnumerable<JiraExport> exports, CancellationToken ct = default)
    {
        _db.JiraExports.AddRange(exports);
        // SaveChanges is called by SaveChangesAsync — deferred to allow batching
        await Task.CompletedTask;
    }

    public Task UpdateAsync(JiraExport export, CancellationToken ct = default)
    {
        _db.JiraExports.Update(export);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken ct = default)
        => _db.SaveChangesAsync(ct);
}
