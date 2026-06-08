using FluentAssertions;
using Forge.Application.Commands;
using Forge.Application.Interfaces;
using Forge.Domain.Entities;
using NSubstitute;

namespace Forge.Application.Tests;

public class CreateSessionCommandTests
{
    private readonly ISessionRepository _sessions = Substitute.For<ISessionRepository>();

    private CreateSessionCommandHandler CreateHandler() => new(_sessions);

    // CA1 + Q3: InitialContext est stocké comme métadonnée de session, pas comme message user
    [Fact]
    public async Task CreateSession_WithInitialContext_PersistsContext()
    {
        // Arrange
        _sessions.AddAsync(Arg.Any<Session>(), default)
            .Returns(ci => Task.FromResult(ci.Arg<Session>()));

        var handler = CreateHandler();
        var command = new CreateSessionCommand("Feature X", null, "Contexte métier : portail B2B");

        // Act
        var result = await handler.Handle(command, default);

        // Assert — le DTO expose le contexte
        result.InitialContext.Should().Be("Contexte métier : portail B2B");

        // Assert — la session persistée porte bien le contexte
        await _sessions.Received(1).AddAsync(
            Arg.Is<Session>(s => s.InitialContext == "Contexte métier : portail B2B"),
            default);
    }

    [Fact]
    public async Task CreateSession_WithoutInitialContext_InitialContextIsNull()
    {
        // Arrange
        _sessions.AddAsync(Arg.Any<Session>(), default)
            .Returns(ci => Task.FromResult(ci.Arg<Session>()));

        var handler = CreateHandler();
        var command = new CreateSessionCommand("Feature Y");

        // Act
        var result = await handler.Handle(command, default);

        // Assert
        result.InitialContext.Should().BeNull();
    }
}
