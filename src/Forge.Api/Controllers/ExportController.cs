using Forge.Application.Commands;
using Forge.Application.DTOs;
using Forge.Application.Exceptions;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace Forge.Api.Controllers;

[ApiController]
[Route("api/sessions/{sessionId:int}/export")]
public class ExportController : ControllerBase
{
    private readonly IMediator _mediator;
    private readonly ILogger<ExportController> _logger;

    public ExportController(IMediator mediator, ILogger<ExportController> logger)
    {
        _mediator = mediator;
        _logger = logger;
    }

    // CA12, CA13, CA14, CA15
    [HttpPost]
    [ProducesResponseType(typeof(JiraExportResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Export(int sessionId, [FromBody] ExportRequest request, CancellationToken ct)
    {
        _logger.LogInformation("ExportController.ExportTriggered SessionId={SessionId} ProjectKey={ProjectKey}",
            sessionId, request.ProjectKey);
        try
        {
            var result = await _mediator.Send(new ExportJiraCommand(sessionId, request.ProjectKey ?? string.Empty), ct);
            return Ok(result);
        }
        catch (NotFoundException ex)
        {
            return NotFound(new { error = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            // CA14: draft session export attempt
            return UnprocessableEntity(new { error = ex.Message });
        }
        catch (Application.Exceptions.JiraMcpException ex)
        {
            // CA15: MCP failure — no partial state
            return StatusCode(StatusCodes.Status502BadGateway, new { error = ex.Message });
        }
    }
}

public record ExportRequest(string? ProjectKey);
