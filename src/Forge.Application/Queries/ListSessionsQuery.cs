using Forge.Application.DTOs;
using Forge.Application.Interfaces;
using Forge.Domain.Enums;
using MediatR;

namespace Forge.Application.Queries;

public record ListSessionsQuery(
    int Page = 1,
    int PageSize = 10,
    bool IncludeArchived = false) : IRequest<PagedResult<SessionDto>>;

public class ListSessionsQueryHandler : IRequestHandler<ListSessionsQuery, PagedResult<SessionDto>>
{
    private readonly ISessionRepository _sessions;

    public ListSessionsQueryHandler(ISessionRepository sessions)
        => _sessions = sessions;

    public async Task<PagedResult<SessionDto>> Handle(ListSessionsQuery request, CancellationToken ct)
    {
        // CA7: filter out archived unless explicitly requested
        SessionStatus? statusFilter = request.IncludeArchived ? null : SessionStatus.Archived;

        var (items, total) = await _sessions.ListAsync(statusFilter, request.Page, request.PageSize, ct);

        var dtos = items
            .Select(s => new SessionDto(s.Id, s.Title, s.Status.ToString(),
                s.JiraProjectKey, s.InitialContext, s.CreatedAt, s.UpdatedAt))
            .ToList();

        return new PagedResult<SessionDto>(dtos, total, request.Page, request.PageSize);
    }
}
