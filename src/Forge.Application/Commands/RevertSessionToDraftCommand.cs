using Forge.Application.DTOs;
using Forge.Application.Exceptions;
using Forge.Application.Interfaces;
using Forge.Domain.Entities;
using MediatR;

namespace Forge.Application.Commands;

/// <summary>
/// Dévalide une session (Validated → Draft) pour reprendre le travail.
/// Décision (revue 2026-06-12) : les éventuelles propositions Pending de la session
/// ne sont PAS touchées. Le contenu courant ne peut pas changer pendant l'état Validated
/// (édition et restore exigent Draft), donc une proposition Pending reste cohérente après
/// dévalidation ; et la concurrence optimiste (BaseSpecHash) bloque tout apply périmé (409).
/// </summary>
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
