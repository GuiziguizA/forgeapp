using Forge.Application.DTOs;
using Forge.Application.Exceptions;
using Forge.Application.Interfaces;
using Forge.Domain.Entities;
using MediatR;

namespace Forge.Application.Commands;

public record RevertSessionToDraftCommand(int SessionId) : IRequest<SessionDto>;

public class RevertSessionToDraftCommandHandler : IRequestHandler<RevertSessionToDraftCommand, SessionDto>
{
    private readonly ISessionRepository _sessions;

    public RevertSessionToDraftCommandHandler(ISessionRepository sessions)
        => _sessions = sessions;

    public async Task<SessionDto> Handle(RevertSessionToDraftCommand request, CancellationToken ct)
    {
        var session = await _sessions.GetByIdAsync(request.SessionId, ct)
            ?? throw new NotFoundException(nameof(Session), request.SessionId);

        session.ReturnToDraft();
        await _sessions.UpdateAsync(session, ct);

        return new SessionDto(session.Id, session.Title, session.Status.ToString(),
            session.JiraProjectKey, session.InitialContext, session.CreatedAt, session.UpdatedAt,
            session.CurrentSpecContent);
    }
}
