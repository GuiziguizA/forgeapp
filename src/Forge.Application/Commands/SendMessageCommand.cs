using Forge.Application.DTOs;
using Forge.Application.Exceptions;
using Forge.Application.Interfaces;
using Forge.Domain.Entities;
using Forge.Domain.Enums;
using MediatR;

namespace Forge.Application.Commands;

public record SendMessageCommand(int SessionId, string Content) : IRequest<MessageDto>;

public class SendMessageCommandHandler : IRequestHandler<SendMessageCommand, MessageDto>
{
    private readonly ISessionRepository _sessions;
    private readonly IMessageRepository _messages;

    public SendMessageCommandHandler(ISessionRepository sessions, IMessageRepository messages)
    {
        _sessions = sessions;
        _messages = messages;
    }

    public async Task<MessageDto> Handle(SendMessageCommand request, CancellationToken ct)
    {
        var session = await _sessions.GetByIdAsync(request.SessionId, ct)
            ?? throw new NotFoundException(nameof(Session), request.SessionId);

        var nextIndex = await _messages.GetNextSequenceIndexAsync(request.SessionId, ct);
        var message = Message.Create(request.SessionId, MessageRole.User, request.Content, nextIndex);
        await _messages.AddAsync(message, ct);

        session.Touch();
        await _sessions.UpdateAsync(session, ct);

        return new MessageDto(message.Id, message.SessionId, message.Role.ToString(),
            message.Content, message.SequenceIndex, message.CreatedAt);
    }
}
