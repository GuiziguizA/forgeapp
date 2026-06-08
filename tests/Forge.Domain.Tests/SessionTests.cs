using FluentAssertions;
using Forge.Domain.Entities;
using Forge.Domain.Enums;
using Forge.Domain.Exceptions;

namespace Forge.Domain.Tests;

public class SessionTests
{
    // CA1
    [Fact]
    public void Create_WithValidTitle_ReturnsSessionInDraftStatus()
    {
        // Arrange / Act
        var session = Session.Create("My Feature");

        // Assert
        session.Title.Should().Be("My Feature");
        session.Status.Should().Be(SessionStatus.Draft);
        session.CreatedAt.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(2));
    }

    [Fact]
    public void Create_WithEmptyTitle_ThrowsDomainException()
    {
        // Arrange / Act
        var act = () => Session.Create("   ");

        // Assert
        act.Should().Throw<DomainException>().WithMessage("*empty*");
    }

    [Fact]
    public void Create_WithTitleExceeding500Chars_ThrowsDomainException()
    {
        var act = () => Session.Create(new string('x', 501));

        act.Should().Throw<DomainException>().WithMessage("*500*");
    }

    [Fact]
    public void Create_WithInitialContextExceeding4000Chars_ThrowsDomainException()
    {
        var act = () => Session.Create("ok", initialContext: new string('y', Session.InitialContextMaxLength + 1));

        act.Should().Throw<DomainException>().WithMessage("*4000*");
    }

    [Fact]
    public void Create_WithInitialContextAtExactly4000Chars_Succeeds()
    {
        var ctx = new string('z', Session.InitialContextMaxLength);

        var session = Session.Create("ok", initialContext: ctx);

        session.InitialContext.Should().Be(ctx);
    }

    // CA6
    [Fact]
    public void Validate_WhenDraft_TransitionsToValidated()
    {
        // Arrange
        var session = Session.Create("My Feature");

        // Act
        session.Validate();

        // Assert
        session.Status.Should().Be(SessionStatus.Validated);
    }

    [Fact]
    public void Validate_WhenAlreadyValidated_ThrowsDomainException()
    {
        var session = Session.Create("My Feature");
        session.Validate();

        var act = () => session.Validate();

        act.Should().Throw<DomainException>();
    }

    // CA7
    [Fact]
    public void Archive_WhenValidated_TransitionsToArchived()
    {
        // Arrange
        var session = Session.Create("My Feature");
        session.Validate();

        // Act
        session.Archive();

        // Assert
        session.Status.Should().Be(SessionStatus.Archived);
    }

    [Fact]
    public void Archive_WhenDraft_ThrowsDomainException()
    {
        var session = Session.Create("My Feature");

        var act = () => session.Archive();

        act.Should().Throw<DomainException>();
    }
}
