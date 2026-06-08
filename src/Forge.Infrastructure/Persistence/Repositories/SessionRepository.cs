using Forge.Application.Interfaces;
using Forge.Domain.Entities;
using Forge.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Forge.Infrastructure.Persistence.Repositories;

public class SessionRepository : ISessionRepository
{
    private readonly ForgeDbContext _db;

    public SessionRepository(ForgeDbContext db) => _db = db;

    public async Task<Session> AddAsync(Session session, CancellationToken ct = default)
    {
        _db.Sessions.Add(session);
        await _db.SaveChangesAsync(ct);
        return session;
    }

    public Task<Session?> GetByIdAsync(int id, CancellationToken ct = default)
        => _db.Sessions.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, ct);

    public async Task<(IReadOnlyList<Session> Items, int TotalCount)> ListAsync(
        SessionStatus? statusFilter,
        int page,
        int pageSize,
        CancellationToken ct = default)
    {
        // statusFilter = Archived means "exclude archived" (CA7)
        var query = _db.Sessions.AsNoTracking();

        if (statusFilter == SessionStatus.Archived)
            query = query.Where(s => s.Status != SessionStatus.Archived);

        var total = await query.CountAsync(ct);

        var items = await query
            .OrderByDescending(s => s.UpdatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return (items, total);
    }

    public async Task UpdateAsync(Session session, CancellationToken ct = default)
    {
        _db.Sessions.Update(session);
        await _db.SaveChangesAsync(ct);
    }
}
