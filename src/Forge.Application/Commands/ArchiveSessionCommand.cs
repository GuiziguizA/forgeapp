using Forge.Application.DTOs;
using Forge.Application.Exceptions;
using Forge.Application.Interfaces;
using Forge.Domain.Entities;
using MediatR;

namespace Forge.Application.Commands;

public record ArchiveSessionCommand(int SessionId) : IRequest<SessionDto>;

public class ArchiveSessionCommandHandler : IRequestHandler<ArchiveSessionCommand, SessionDto>
{
    private readonly ISessionRepository _sessions;

    public ArchiveSessionCommandHandler(ISessionRepository sessions)
        => _sessions = sessions;

    public async Task<SessionDto> Handle(ArchiveSessionCommand request, CancellationToken ct)
    {
        var session = await _sessions.GetByIdAsync(request.SessionId, ct)
            ?? throw new NotFoundException(nameof(Session), request.SessionId);

        session.Archive();
        await _sessions.UpdateAsync(session, ct);

        return new SessionDto(session.Id, session.Title, session.Status.ToString(),
            session.JiraProjectKey, session.InitialContext, session.CreatedAt, session.UpdatedAt);
    }
}
