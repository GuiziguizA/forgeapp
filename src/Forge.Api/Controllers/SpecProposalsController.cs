using Forge.Application.Commands;
using Forge.Application.DTOs;
using Forge.Application.Exceptions;
using Forge.Application.Queries;
using Forge.Domain.Exceptions;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace Forge.Api.Controllers;

[ApiController]
[Route("api/sessions/{sessionId:int}/spec-proposals")]
public class SpecProposalsController : ControllerBase
{
    private readonly IMediator _mediator;

    public SpecProposalsController(IMediator mediator) => _mediator = mediator;

    // CA2 / CA4
    [HttpPost("{id:int}/accept")]
    [ProducesResponseType(typeof(ApplySpecProposalResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Accept(
        int sessionId,
        int id,
        [FromBody] AcceptSpecProposalRequest? request,
        CancellationToken ct)
    {
        try
        {
            var result = await _mediator.Send(
                new ApplySpecProposalCommand(sessionId, id, request?.EditedOperationsJson),
                ct);
            return Ok(result);
        }
        catch (NotFoundException ex) { return NotFound(new { error = ex.Message }); }
        catch (SpecConflictException ex) { return Conflict(new { error = ex.Message }); }
        catch (DomainException ex) { return UnprocessableEntity(new { error = ex.Message }); }
        catch (SpecOperationException ex) { return BadRequest(new { error = ex.Message }); }
    }

    // CA3
    [HttpPost("{id:int}/reject")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Reject(int sessionId, int id, CancellationToken ct)
    {
        try
        {
            await _mediator.Send(new RejectSpecProposalCommand(sessionId, id), ct);
            return NoContent();
        }
        catch (NotFoundException ex) { return NotFound(new { error = ex.Message }); }
        catch (DomainException ex) { return UnprocessableEntity(new { error = ex.Message }); }
    }

    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<SpecProposalDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> List(int sessionId, CancellationToken ct)
    {
        try
        {
            var result = await _mediator.Send(new ListSpecProposalsQuery(sessionId), ct);
            return Ok(result);
        }
        catch (NotFoundException ex) { return NotFound(new { error = ex.Message }); }
    }

    // Diff merge-request d'une proposition contre la spec courante (vue Spécification).
    [HttpGet("{id:int}/diff")]
    [ProducesResponseType(typeof(SpecProposalDiffDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Diff(int sessionId, int id, CancellationToken ct)
    {
        try
        {
            var result = await _mediator.Send(new GetSpecProposalDiffQuery(sessionId, id), ct);
            return Ok(result);
        }
        catch (NotFoundException ex) { return NotFound(new { error = ex.Message }); }
        catch (SpecOperationException ex) { return BadRequest(new { error = ex.Message }); }
    }
}

public record AcceptSpecProposalRequest(string? EditedOperationsJson);
