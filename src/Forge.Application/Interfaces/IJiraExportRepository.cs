using Forge.Domain.Entities;

namespace Forge.Application.Interfaces;

public interface IJiraExportRepository
{
    Task<IReadOnlyList<JiraExport>> GetBySessionIdAsync(int sessionId, CancellationToken ct = default);
    Task AddRangeAsync(IEnumerable<JiraExport> exports, CancellationToken ct = default);
    Task UpdateAsync(JiraExport export, CancellationToken ct = default);
    Task SaveChangesAsync(CancellationToken ct = default);
}
