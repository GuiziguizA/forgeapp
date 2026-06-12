using Forge.Application.DTOs;
using Forge.Application.Exceptions;
using Forge.Application.Interfaces;
using Forge.Domain.Entities;
using Forge.Domain.Enums;
using Forge.Domain.Exceptions;
using MediatR;

namespace Forge.Application.Commands;

/// <summary>
/// Charge le contenu d'une version existante comme spec courante de travail
/// (ex. « reprendre depuis V3 »). La session doit être Draft (sinon, la dévalider d'abord).
/// Non destructif : aucune nouvelle version n'est créée tant que l'utilisateur ne sauvegarde pas.
/// </summary>
public record RestoreSpecVersionCommand(int SessionId, int VersionId) : IRequest<RestoreSpecVersionResultDto>;

public record RestoreSpecVersionResultDto(int SessionId, int VersionNumber, string CurrentSpecContent);

public class RestoreSpecVersionCommandHandler : IRequestHandler<RestoreSpecVersionCommand, RestoreSpecVersionResultDto>
{
    private readonly ISessionRepository _sessions;
    private readonly ISpecVersionRepository _specVersions;

    public RestoreSpecVersionCommandHandler(ISessionRepository sessions, ISpecVersionRepository specVersions)
    {
        _sessions = sessions;
        _specVersions = specVersions;
    }

    public async Task<RestoreSpecVersionResultDto> Handle(RestoreSpecVersionCommand request, CancellationToken ct)
    {
        var session = await _sessions.GetByIdAsync(request.SessionId, ct)
            ?? throw new NotFoundException(nameof(Session), request.SessionId);

        if (session.Status != SessionStatus.Draft)
            throw new DomainException(
                $"Cannot load a version into a session in status '{session.Status}'. Revert it to Draft first.");

        var version = await _specVersions.GetByIdAsync(request.VersionId, ct);
        if (version is null || version.SessionId != request.SessionId)
            throw new NotFoundException(nameof(SpecVersion), request.VersionId);

        session.UpdateCurrentSpecContent(version.Content);
        await _sessions.UpdateAsync(session, ct);

        return new RestoreSpecVersionResultDto(session.Id, version.VersionNumber, version.Content);
    }
}
