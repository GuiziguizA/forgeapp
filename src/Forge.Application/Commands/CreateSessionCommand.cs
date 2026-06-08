using Forge.Application.DTOs;
using Forge.Application.Exceptions;
using Forge.Application.Interfaces;
using Forge.Domain.Entities;
using MediatR;

namespace Forge.Application.Commands;

public record CreateSessionCommand(string Title, string? JiraProjectKey = null, string? InitialContext = null) : IRequest<SessionDto>;

public class CreateSessionCommandHandler : IRequestHandler<CreateSessionCommand, SessionDto>
{
    private readonly ISessionRepository _sessions;

    public CreateSessionCommandHandler(ISessionRepository sessions)
        => _sessions = sessions;

    public async Task<SessionDto> Handle(CreateSessionCommand request, CancellationToken ct)
    {
        var session = Session.Create(request.Title, request.JiraProjectKey, request.InitialContext);
        await _sessions.AddAsync(session, ct);
        return session.ToDto();
    }
}

file static class SessionMappingExtensions
{
    public static SessionDto ToDto(this Session s) =>
        new(s.Id, s.Title, s.Status.ToString(), s.JiraProjectKey, s.InitialContext, s.CreatedAt, s.UpdatedAt);
}
