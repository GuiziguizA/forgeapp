using Forge.Domain.Entities;
using Forge.Domain.Enums;

namespace Forge.Application.Interfaces;

public interface ISessionRepository
{
    Task<Session> AddAsync(Session session, CancellationToken ct = default);
    Task<Session?> GetByIdAsync(int id, CancellationToken ct = default);
    Task<(IReadOnlyList<Session> Items, int TotalCount)> ListAsync(
        SessionStatus? statusFilter,
        int page,
        int pageSize,
        CancellationToken ct = default);
    Task UpdateAsync(Session session, CancellationToken ct = default);
}
