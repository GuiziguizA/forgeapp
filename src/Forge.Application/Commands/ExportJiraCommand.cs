using Forge.Application.DTOs;
using Forge.Application.Exceptions;
using Forge.Application.Interfaces;
using Forge.Application.Services;
using Forge.Domain.Entities;
using Forge.Domain.Enums;
using MediatR;
using Microsoft.Extensions.Logging;

namespace Forge.Application.Commands;

public record ExportJiraCommand(int SessionId, string ProjectKey) : IRequest<JiraExportResultDto>;

public class ExportJiraCommandHandler : IRequestHandler<ExportJiraCommand, JiraExportResultDto>
{
    private const string EpicKey = "epic";

    private readonly ISessionRepository _sessions;
    private readonly ISpecVersionRepository _specVersions;
    private readonly IJiraExportRepository _jiraExports;
    private readonly IJiraMcpClient _jiraClient;
    private readonly ILogger<ExportJiraCommandHandler> _logger;

    public ExportJiraCommandHandler(
        ISessionRepository sessions,
        ISpecVersionRepository specVersions,
        IJiraExportRepository jiraExports,
        IJiraMcpClient jiraClient,
        ILogger<ExportJiraCommandHandler> logger)
    {
        _sessions = sessions;
        _specVersions = specVersions;
        _jiraExports = jiraExports;
        _jiraClient = jiraClient;
        _logger = logger;
    }

    public async Task<JiraExportResultDto> Handle(ExportJiraCommand request, CancellationToken ct)
    {
        var session = await _sessions.GetByIdAsync(request.SessionId, ct)
            ?? throw new NotFoundException(nameof(Session), request.SessionId);

        // CA14: export only allowed from validated state
        if (session.Status != SessionStatus.Validated)
            throw new InvalidOperationException(
                $"Session must be in 'Validated' state to export. Current status: {session.Status}.");

        var latestSpec = await _specVersions.GetLatestAsync(request.SessionId, ct)
            ?? throw new InvalidOperationException("No spec version found for this session.");

        var existingExports = await _jiraExports.GetBySessionIdAsync(request.SessionId, ct);

        // Use string key: "epic" for Epic, "0","1",... for tasks — avoids int? notnull constraint
        var existingByKey = BuildExportIndex(existingExports);

        var criteria = SpecParser.ExtractCriteria(latestSpec.Content);

        _logger.LogInformation(
            "JiraMcp.ExportStart SessionId={SessionId} ProjectKey={ProjectKey} CaCount={CaCount} ExistingMappings={ExistingMappings}",
            request.SessionId, request.ProjectKey, criteria.Count, existingExports.Count);

        // All MCP calls happen BEFORE any DB write — CA15: no partial state on error
        var epicJiraKey = await UpsertEpicAsync(
            session.Title, latestSpec.Content, request.ProjectKey,
            existingByKey.GetValueOrDefault(EpicKey), ct);

        var taskJiraKeys = new List<string>();
        var newExports = new List<JiraExport>();
        var toUpdate = new List<JiraExport>();
        int created = 0, updated = 0;

        // Resolve epic DB record
        if (existingByKey.TryGetValue(EpicKey, out var existingEpicExport))
        {
            existingEpicExport.UpdateKey(epicJiraKey);
            toUpdate.Add(existingEpicExport);
            updated++;
        }
        else
        {
            newExports.Add(JiraExport.Create(request.SessionId, latestSpec.Id, null, epicJiraKey, "Epic"));
            created++;
        }

        for (int i = 0; i < criteria.Count; i++)
        {
            var taskInput = new JiraTaskInput(
                request.ProjectKey, epicJiraKey,
                TruncateTitle(criteria[i]), criteria[i], i);

            var indexKey = i.ToString();
            JiraIssueKey taskResult;

            if (existingByKey.TryGetValue(indexKey, out var existingTaskExport))
            {
                taskResult = await _jiraClient.UpdateTaskAsync(existingTaskExport.JiraIssueKey, taskInput, ct);
                existingTaskExport.UpdateKey(taskResult.Key);
                toUpdate.Add(existingTaskExport);
                updated++;
            }
            else
            {
                taskResult = await _jiraClient.CreateTaskAsync(taskInput, ct);
                newExports.Add(JiraExport.Create(request.SessionId, latestSpec.Id, i, taskResult.Key, "Task"));
                created++;
            }

            taskJiraKeys.Add(taskResult.Key);
            _logger.LogInformation("JiraMcp.TaskUpsert TaskKey={TaskKey} CaIndex={CaIndex}", taskResult.Key, i);
        }

        // Single commit — CA15
        if (newExports.Count > 0)
            await _jiraExports.AddRangeAsync(newExports, ct);
        foreach (var e in toUpdate)
            await _jiraExports.UpdateAsync(e, ct);
        await _jiraExports.SaveChangesAsync(ct);

        _logger.LogInformation(
            "JiraMcp.ExportComplete SessionId={SessionId} Created={Created} Updated={Updated}",
            request.SessionId, created, updated);

        return new JiraExportResultDto(epicJiraKey, taskJiraKeys.AsReadOnly(), created, updated);
    }

    private static Dictionary<string, JiraExport> BuildExportIndex(IReadOnlyList<JiraExport> exports)
    {
        var dict = new Dictionary<string, JiraExport>();
        foreach (var e in exports)
            dict[e.CaIndex.HasValue ? e.CaIndex.Value.ToString() : EpicKey] = e;
        return dict;
    }

    private async Task<string> UpsertEpicAsync(
        string title, string specContent, string projectKey,
        JiraExport? existing, CancellationToken ct)
    {
        var input = new JiraEpicInput(projectKey, title, specContent);
        if (existing != null)
        {
            var key = await _jiraClient.UpdateEpicAsync(existing.JiraIssueKey, input, ct);
            _logger.LogInformation("JiraMcp.EpicUpsert EpicKey={EpicKey} Operation=update", key.Key);
            return key.Key;
        }

        var created = await _jiraClient.CreateEpicAsync(input, ct);
        _logger.LogInformation("JiraMcp.EpicUpsert EpicKey={EpicKey} Operation=create", created.Key);
        return created.Key;
    }

    private static string TruncateTitle(string ca)
    {
        const int max = 200;
        return ca.Length <= max ? ca : ca[..max];
    }
}
