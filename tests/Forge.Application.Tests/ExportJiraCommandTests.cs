using FluentAssertions;
using Forge.Application.Commands;
using Forge.Application.Exceptions;
using Forge.Application.Interfaces;
using Forge.Domain.Entities;
using Forge.Domain.Enums;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Forge.Application.Tests;

public class ExportJiraCommandTests
{
    private readonly ISessionRepository _sessions = Substitute.For<ISessionRepository>();
    private readonly ISpecVersionRepository _specVersions = Substitute.For<ISpecVersionRepository>();
    private readonly IJiraExportRepository _jiraExports = Substitute.For<IJiraExportRepository>();
    private readonly IJiraMcpClient _jiraClient = Substitute.For<IJiraMcpClient>();

    private ExportJiraCommandHandler CreateHandler() =>
        new(_sessions, _specVersions, _jiraExports, _jiraClient, NullLogger<ExportJiraCommandHandler>.Instance);

    private static string BuildSpecWith(int caCount)
    {
        var lines = Enumerable.Range(1, caCount)
            .Select(i => $"- **CA{i}** — Given something WHEN action THEN outcome");
        return string.Join("\n", lines);
    }

    // CA12
    [Fact]
    public async Task Handle_FirstExport_CreatesEpicAndFiveTasks()
    {
        // Arrange
        var session = Session.Create("My Feature");
        session.Validate();
        _sessions.GetByIdAsync(1, default).Returns(session);

        var spec = SpecVersion.Create(1, 1, BuildSpecWith(5));
        _specVersions.GetLatestAsync(1, default).Returns(spec);
        _jiraExports.GetBySessionIdAsync(1, default).Returns(new List<JiraExport>());

        _jiraClient.CreateEpicAsync(Arg.Any<JiraEpicInput>(), default)
            .Returns(new JiraIssueKey("PROJ-1"));
        _jiraClient.CreateTaskAsync(Arg.Any<JiraTaskInput>(), default)
            .Returns(ci => new JiraIssueKey($"PROJ-{ci.Arg<JiraTaskInput>().CaIndex + 2}"));

        // Act
        var result = await CreateHandler().Handle(new ExportJiraCommand(1, "PROJ"), default);

        // Assert
        result.EpicKey.Should().Be("PROJ-1");
        result.TaskKeys.Should().HaveCount(5);
        result.Created.Should().Be(6); // 1 epic + 5 tasks
        result.Updated.Should().Be(0);
    }

    // CA13: re-export is idempotent — updates existing, creates new
    [Fact]
    public async Task Handle_ReExport_UpdatesExistingAndCreatesNew()
    {
        // Arrange
        var session = Session.Create("My Feature");
        session.Validate();
        _sessions.GetByIdAsync(1, default).Returns(session);

        var spec = SpecVersion.Create(1, 2, BuildSpecWith(6)); // 6th CA added
        _specVersions.GetLatestAsync(1, default).Returns(spec);

        // 5 existing exports (epic + 4 tasks mapped as CA0..CA4)
        var existing = new List<JiraExport>
        {
            JiraExport.Create(1, 1, null, "PROJ-1", "Epic"),   // Epic
            JiraExport.Create(1, 1, 0, "PROJ-2", "Task"),
            JiraExport.Create(1, 1, 1, "PROJ-3", "Task"),
            JiraExport.Create(1, 1, 2, "PROJ-4", "Task"),
            JiraExport.Create(1, 1, 3, "PROJ-5", "Task"),
            JiraExport.Create(1, 1, 4, "PROJ-6", "Task"),
        };
        _jiraExports.GetBySessionIdAsync(1, default).Returns(existing);

        _jiraClient.UpdateEpicAsync(Arg.Any<string>(), Arg.Any<JiraEpicInput>(), default)
            .Returns(ci => new JiraIssueKey(ci.Arg<string>()));
        _jiraClient.UpdateTaskAsync(Arg.Any<string>(), Arg.Any<JiraTaskInput>(), default)
            .Returns(ci => new JiraIssueKey(ci.Arg<string>()));
        _jiraClient.CreateTaskAsync(Arg.Any<JiraTaskInput>(), default)
            .Returns(new JiraIssueKey("PROJ-7"));

        // Act
        var result = await CreateHandler().Handle(new ExportJiraCommand(1, "PROJ"), default);

        // Assert
        result.Created.Should().Be(1); // only the 6th task
        result.Updated.Should().Be(6); // epic + 5 existing tasks

        await _jiraClient.Received(1).CreateTaskAsync(Arg.Any<JiraTaskInput>(), default);
        await _jiraClient.Received(5).UpdateTaskAsync(Arg.Any<string>(), Arg.Any<JiraTaskInput>(), default);
        await _jiraClient.Received(1).UpdateEpicAsync(Arg.Any<string>(), Arg.Any<JiraEpicInput>(), default);
    }

    // CA14: draft session cannot be exported
    [Fact]
    public async Task Handle_SessionIsDraft_ThrowsInvalidOperationException()
    {
        var session = Session.Create("My Feature"); // draft
        _sessions.GetByIdAsync(1, default).Returns(session);

        var act = async () => await CreateHandler().Handle(new ExportJiraCommand(1, "PROJ"), default);

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*Validated*");

        await _jiraClient.DidNotReceive().CreateEpicAsync(Arg.Any<JiraEpicInput>(), default);
    }

    // CA15: MCP failure → no partial state, exception propagates
    [Fact]
    public async Task Handle_JiraMcpFails_ThrowsJiraMcpExceptionWithNoDbCommit()
    {
        // Arrange
        var session = Session.Create("My Feature");
        session.Validate();
        _sessions.GetByIdAsync(1, default).Returns(session);

        var spec = SpecVersion.Create(1, 1, BuildSpecWith(3));
        _specVersions.GetLatestAsync(1, default).Returns(spec);
        _jiraExports.GetBySessionIdAsync(1, default).Returns(new List<JiraExport>());

        // Simulate MCP failure on CreateEpic
        _jiraClient.CreateEpicAsync(Arg.Any<JiraEpicInput>(), default)
            .ThrowsAsync(new JiraMcpException("Connection timeout"));

        // Act
        var act = async () => await CreateHandler().Handle(new ExportJiraCommand(1, "PROJ"), default);

        // Assert — CA15: exception propagates, SaveChanges never called
        await act.Should().ThrowAsync<JiraMcpException>();
        await _jiraExports.DidNotReceive().SaveChangesAsync(default);
    }
}
