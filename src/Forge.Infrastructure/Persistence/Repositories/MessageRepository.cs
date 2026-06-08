using Forge.Application.Interfaces;
using Forge.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Forge.Infrastructure.Persistence.Repositories;

public class MessageRepository : IMessageRepository
{
    private readonly ForgeDbContext _db;

    public MessageRepository(ForgeDbContext db) => _db = db;

    public async Task<Message> AddAsync(Message message, CancellationToken ct = default)
    {
        _db.Messages.Add(message);
        await _db.SaveChangesAsync(ct);
        return message;
    }

    public async Task<IReadOnlyList<Message>> GetBySessionIdAsync(int sessionId, CancellationToken ct = default)
        => await _db.Messages.AsNoTracking()
            .Where(m => m.SessionId == sessionId)
            .OrderBy(m => m.SequenceIndex)
            .ToListAsync(ct);

    public async Task<int> GetNextSequenceIndexAsync(int sessionId, CancellationToken ct = default)
    {
        var max = await _db.Messages
            .Where(m => m.SessionId == sessionId)
            .MaxAsync(m => (int?)m.SequenceIndex, ct);
        return (max ?? -1) + 1;
    }
}
