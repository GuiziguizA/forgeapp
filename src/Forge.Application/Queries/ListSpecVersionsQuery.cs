using Forge.Application.DTOs;
using Forge.Application.Exceptions;
using Forge.Application.Interfaces;
using Forge.Domain.Entities;
using MediatR;

namespace Forge.Application.Queries;

public record ListSpecVersionsQuery(int SessionId) : IRequest<IReadOnlyList<SpecVersionDto>>;

public class ListSpecVersionsQueryHandler : IRequestHandler<ListSpecVersionsQuery, IReadOnlyList<SpecVersionDto>>
{
    private readonly ISessionRepository _sessions;
    private readonly ISpecVersionRepository _specVersions;

    public ListSpecVersionsQueryHandler(ISessionRepository sessions, ISpecVersionRepository specVersions)
    {
        _sessions = sessions;
        _specVersions = specVersions;
    }

    public async Task<IReadOnlyList<SpecVersionDto>> Handle(ListSpecVersionsQuery request, CancellationToken ct)
    {
        _ = await _sessions.GetByIdAsync(request.SessionId, ct)
            ?? throw new NotFoundException(nameof(Session), request.SessionId);

        var versions = await _specVersions.GetBySessionIdAsync(request.SessionId, ct);
        return versions
            .Select(v => new SpecVersionDto(v.Id, v.SessionId, v.VersionNumber, v.Content, v.CreatedAt))
            .ToList();
    }
}
