using Forge.Application.Commands;
using Forge.Application.DTOs;
using Forge.Application.Exceptions;
using Forge.Application.Queries;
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
}

public record SaveSpecVersionRequest(string? Content);
