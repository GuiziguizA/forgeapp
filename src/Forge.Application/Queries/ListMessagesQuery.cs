using Forge.Application.DTOs;
using Forge.Application.Exceptions;
using Forge.Application.Interfaces;
using Forge.Domain.Entities;
using MediatR;

namespace Forge.Application.Queries;

public record ListMessagesQuery(int SessionId) : IRequest<IReadOnlyList<MessageDto>>;

public class ListMessagesQueryHandler : IRequestHandler<ListMessagesQuery, IReadOnlyList<MessageDto>>
{
    private readonly ISessionRepository _sessions;
    private readonly IMessageRepository _messages;

    public ListMessagesQueryHandler(ISessionRepository sessions, IMessageRepository messages)
    {
        _sessions = sessions;
        _messages = messages;
    }

    public async Task<IReadOnlyList<MessageDto>> Handle(ListMessagesQuery request, CancellationToken ct)
    {
        _ = await _sessions.GetByIdAsync(request.SessionId, ct)
            ?? throw new NotFoundException(nameof(Session), request.SessionId);

        var messages = await _messages.GetBySessionIdAsync(request.SessionId, ct);
        return messages
            .Select(m => new MessageDto(m.Id, m.SessionId, m.Role.ToString(),
                m.Content, m.SequenceIndex, m.CreatedAt))
            .ToList();
    }
}
