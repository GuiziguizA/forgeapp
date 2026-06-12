using FluentAssertions;
using Forge.Application.Commands;
using Forge.Application.Exceptions;
using Forge.Application.Interfaces;
using Forge.Domain.Entities;
using Forge.Domain.Enums;
using Forge.Domain.Exceptions;
using NSubstitute;

namespace Forge.Application.Tests;

public class SessionTransitionTests
{
    private readonly ISessionRepository _sessions = Substitute.For<ISessionRepository>();

    // CA6
    [Fact]
    public async Task ValidateSession_WhenDraft_ReturnsValidatedStatus()
    {
        // Arrange
        var session = Session.Create("My Feature");
        _sessions.GetByIdAsync(1, default).Returns(session);

        var handler = new ValidateSessionCommandHandler(_sessions);

        // Act
        var result = await handler.Handle(new ValidateSessionCommand(1), default);

        // Assert
        result.Status.Should().Be("Validated");
        await _sessions.Received(1).UpdateAsync(Arg.Is<Session>(s => s.Status == SessionStatus.Validated), default);
    }

    // CA6: cannot validate a non-draft session
    [Fact]
    public async Task ValidateSession_AlreadyValidated_ThrowsDomainException()
    {
        var session = Session.Create("My Feature");
        session.Validate();
        _sessions.GetByIdAsync(1, default).Returns(session);

        var handler = new ValidateSessionCommandHandler(_sessions);

        var act = async () => await handler.Handle(new ValidateSessionCommand(1), default);

        await act.Should().ThrowAsync<DomainException>();
    }

    // CA7
    [Fact]
    public async Task ArchiveSession_WhenValidated_ReturnsArchivedStatus()
    {
        // Arrange
        var session = Session.Create("My Feature");
        session.Validate();
        _sessions.GetByIdAsync(1, default).Returns(session);

        var handler = new ArchiveSessionCommandHandler(_sessions);

        // Act
        var result = await handler.Handle(new ArchiveSessionCommand(1), default);

        // Assert
        result.Status.Should().Be("Archived");
        await _sessions.Received(1).UpdateAsync(Arg.Is<Session>(s => s.Status == SessionStatus.Archived), default);
    }

    // Dévalidation : Validated → Draft
    [Fact]
    public async Task RevertToDraft_WhenValidated_ReturnsDraftStatus()
    {
        var session = Session.Create("My Feature");
        session.Validate();
        _sessions.GetByIdAsync(1, default).Returns(session);

        var handler = new RevertSessionToDraftCommandHandler(_sessions);

        var result = await handler.Handle(new RevertSessionToDraftCommand(1), default);

        result.Status.Should().Be("Draft");
        await _sessions.Received(1).UpdateAsync(Arg.Is<Session>(s => s.Status == SessionStatus.Draft), default);
    }

    // Archived est terminal : pas de dévalidation
    [Fact]
    public async Task RevertToDraft_WhenArchived_ThrowsDomainException()
    {
        var session = Session.Create("My Feature");
        session.Validate();
        session.Archive();
        _sessions.GetByIdAsync(1, default).Returns(session);

        var handler = new RevertSessionToDraftCommandHandler(_sessions);

        var act = async () => await handler.Handle(new RevertSessionToDraftCommand(1), default);

        await act.Should().ThrowAsync<DomainException>();
    }
}
