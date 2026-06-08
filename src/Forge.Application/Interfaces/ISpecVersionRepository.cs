using Forge.Domain.Entities;

namespace Forge.Application.Interfaces;

// ADR-006: no UpdateAsync — SpecVersion is immutable
public interface ISpecVersionRepository
{
    Task<SpecVersion> AddAsync(SpecVersion specVersion, CancellationToken ct = default);
    Task<IReadOnlyList<SpecVersion>> GetBySessionIdAsync(int sessionId, CancellationToken ct = default);
    Task<SpecVersion?> GetByIdAsync(int id, CancellationToken ct = default);
    Task<SpecVersion?> GetLatestAsync(int sessionId, CancellationToken ct = default);
    Task<int> GetNextVersionNumberAsync(int sessionId, CancellationToken ct = default);
}
