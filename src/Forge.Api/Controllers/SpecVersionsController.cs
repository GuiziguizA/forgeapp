using Forge.Application.Commands;
using Forge.Application.DTOs;
using Forge.Application.Exceptions;
using Forge.Application.Queries;
using Forge.Domain.Exceptions;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace Forge.Api.Controllers;

[ApiController]
[Route("api/sessions/{sessionId:int}/spec-versions")]
public class SpecVersionsController : ControllerBase
{
    private readonly IMediator _mediator;

    public SpecVersionsController(IMediator mediator) => _mediator = mediator;

    // CA4
    [HttpPost]
    [ProducesResponseType(typeof(SpecVersionDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Save(int sessionId, [FromBody] SaveSpecVersionRequest request, CancellationToken ct)
    {
        try
        {
            var result = await _mediator.Send(new SaveSpecVersionCommand(sessionId, request.Content ?? string.Empty), ct);
            return CreatedAtAction(nameof(List), new { sessionId }, result);
        }
        catch (NotFoundException ex)
        {
            return NotFound(new { error = ex.Message });
        }
    }

    // CA5
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<SpecVersionDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> List(int sessionId, CancellationToken ct)
    {
        try
        {
            var result = await _mediator.Send(new ListSpecVersionsQuery(sessionId), ct);
            return Ok(result);
        }
        catch (NotFoundException ex)
        {
            return NotFound(new { error = ex.Message });
        }
    }

    // Charger une version comme spec courante de travail (« reprendre depuis V3 »)
    [HttpPost("{versionId:int}/restore")]
    [ProducesResponseType(typeof(RestoreSpecVersionResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Restore(int sessionId, int versionId, CancellationToken ct)
    {
        try
        {
            var result = await _mediator.Send(new RestoreSpecVersionCommand(sessionId, versionId), ct);
            return Ok(result);
        }
        catch (NotFoundException ex) { return NotFound(new { error = ex.Message }); }
        catch (DomainException ex) { return UnprocessableEntity(new { error = ex.Message }); }
    }
}

public record SaveSpecVersionRequest(string? Content);
