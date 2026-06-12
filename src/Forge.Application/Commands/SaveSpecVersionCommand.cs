using Forge.Application.DTOs;
using Forge.Application.Exceptions;
using Forge.Application.Interfaces;
using Forge.Domain.Entities;
using MediatR;

namespace Forge.Application.Commands;

public record SaveSpecVersionCommand(int SessionId, string Content) : IRequest<SpecVersionDto>;

public class SaveSpecVersionCommandHandler : IRequestHandler<SaveSpecVersionCommand, SpecVersionDto>
{
    private readonly ISessionRepository _sessions;
    private readonly ISpecVersionRepository _specVersions;

    public SaveSpecVersionCommandHandler(ISessionRepository sessions, ISpecVersionRepository specVersions)
    {
        _sessions = sessions;
        _specVersions = specVersions;
    }

    public async Task<SpecVersionDto> Handle(SaveSpecVersionCommand request, CancellationToken ct)
    {
        var session = await _sessions.GetByIdAsync(request.SessionId, ct)
            ?? throw new NotFoundException(nameof(Session), request.SessionId);

        var nextVersion = await _specVersions.GetNextVersionNumberAsync(request.SessionId, ct);
        var specVersion = SpecVersion.Create(request.SessionId, nextVersion, request.Content);
        await _specVersions.AddAsync(specVersion, ct);

        // La version sauvegardée devient aussi le contenu courant (cohérence avec l'affichage).
        session.UpdateCurrentSpecContent(request.Content);
        await _sessions.UpdateAsync(session, ct);

        return new SpecVersionDto(specVersion.Id, specVersion.SessionId,
            specVersion.VersionNumber, specVersion.Content, specVersion.CreatedAt);
    }
}
