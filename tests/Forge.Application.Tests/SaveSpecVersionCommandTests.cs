using FluentAssertions;
using Forge.Application.Commands;
using Forge.Application.Exceptions;
using Forge.Application.Interfaces;
using Forge.Domain.Entities;
using Forge.Domain.Enums;
using NSubstitute;

namespace Forge.Application.Tests;

public class SaveSpecVersionCommandTests
{
    private readonly ISessionRepository _sessions = Substitute.For<ISessionRepository>();
    private readonly ISpecVersionRepository _specVersions = Substitute.For<ISpecVersionRepository>();

    private SaveSpecVersionCommandHandler CreateHandler()
        => new(_sessions, _specVersions);

    // CA4
    [Fact]
    public async Task Handle_FirstSave_CreatesVersionNumberOne()
    {
        // Arrange
        var session = Session.Create("My Session");
        _sessions.GetByIdAsync(1, default).Returns(session);
        _specVersions.GetNextVersionNumberAsync(1, default).Returns(1);
        _specVersions.AddAsync(Arg.Any<SpecVersion>(), default)
            .Returns(ci => ci.Arg<SpecVersion>());

        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(new SaveSpecVersionCommand(1, "# Spec content"), default);

        // Assert
        result.VersionNumber.Should().Be(1);
        result.Content.Should().Be("# Spec content");
    }

    // CA4: subsequent save increments version
    [Fact]
    public async Task Handle_SubsequentSave_IncrementsVersionNumber()
    {
        // Arrange
        var session = Session.Create("My Session");
        _sessions.GetByIdAsync(1, default).Returns(session);
        _specVersions.GetNextVersionNumberAsync(1, default).Returns(3);
        _specVersions.AddAsync(Arg.Any<SpecVersion>(), default)
            .Returns(ci => ci.Arg<SpecVersion>());

        // Act
        var result = await CreateHandler().Handle(new SaveSpecVersionCommand(1, "# v3"), default);

        // Assert
        result.VersionNumber.Should().Be(3);
    }

    // CA9: save completes quickly (not a timing test — just validates handler doesn't block)
    [Fact]
    public async Task Handle_LargeSpec_CompletesWithinReasonableTime()
    {
        // Arrange
        var session = Session.Create("Perf Session");
        var largeContent = new string('x', 5000);
        _sessions.GetByIdAsync(1, default).Returns(session);
        _specVersions.GetNextVersionNumberAsync(1, default).Returns(1);
        _specVersions.AddAsync(Arg.Any<SpecVersion>(), default)
            .Returns(ci => ci.Arg<SpecVersion>());

        var sw = System.Diagnostics.Stopwatch.StartNew();

        // Act
        await CreateHandler().Handle(new SaveSpecVersionCommand(1, largeContent), default);

        // Assert — CA9: < 500ms (excluding network, pure handler logic)
        sw.Stop();
        sw.ElapsedMilliseconds.Should().BeLessThan(500);
    }

    [Fact]
    public async Task Handle_SessionNotFound_ThrowsNotFoundException()
    {
        _sessions.GetByIdAsync(99, default).Returns((Session?)null);

        var act = async () => await CreateHandler().Handle(new SaveSpecVersionCommand(99, "content"), default);

        await act.Should().ThrowAsync<NotFoundException>();
    }
}
