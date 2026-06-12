using Forge.Application.DTOs;
using Forge.Application.Exceptions;
using Forge.Application.Interfaces;
using Forge.Domain.Entities;
using MediatR;

namespace Forge.Application.Queries;

public record GetSessionQuery(int SessionId) : IRequest<SessionDto>;

public class GetSessionQueryHandler : IRequestHandler<GetSessionQuery, SessionDto>
{
    private readonly ISessionRepository _sessions;

    public GetSessionQueryHandler(ISessionRepository sessions)
        => _sessions = sessions;

    public async Task<SessionDto> Handle(GetSessionQuery request, CancellationToken ct)
    {
        var session = await _sessions.GetByIdAsync(request.SessionId, ct)
            ?? throw new NotFoundException(nameof(Session), request.SessionId);

        return new SessionDto(session.Id, session.Title, session.Status.ToString(),
            session.JiraProjectKey, session.InitialContext, session.CreatedAt, session.UpdatedAt,
            session.CurrentSpecContent);
    }
}
