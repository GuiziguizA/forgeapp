using Forge.Domain.Entities;

namespace Forge.Application.Interfaces;

public interface IMessageRepository
{
    Task<Message> AddAsync(Message message, CancellationToken ct = default);
    Task<IReadOnlyList<Message>> GetBySessionIdAsync(int sessionId, CancellationToken ct = default);
    Task<int> GetNextSequenceIndexAsync(int sessionId, CancellationToken ct = default);
}
