using Forge.Application.DTOs;
using Forge.Application.Exceptions;
using Forge.Application.Interfaces;
using Forge.Domain.Entities;
using MediatR;

namespace Forge.Application.Commands;

public record ValidateSessionCommand(int SessionId) : IRequest<SessionDto>;

public class ValidateSessionCommandHandler : IRequestHandler<ValidateSessionCommand, SessionDto>
{
    private readonly ISessionRepository _sessions;

    public ValidateSessionCommandHandler(ISessionRepository sessions)
        => _sessions = sessions;

    public async Task<SessionDto> Handle(ValidateSessionCommand request, CancellationToken ct)
    {
        var session = await _sessions.GetByIdAsync(request.SessionId, ct)
            ?? throw new NotFoundException(nameof(Session), request.SessionId);

        session.Validate();
        await _sessions.UpdateAsync(session, ct);

        return new SessionDto(session.Id, session.Title, session.Status.ToString(),
            session.JiraProjectKey, session.InitialContext, session.CreatedAt, session.UpdatedAt);
    }
}
