using Forge.Application.Commands;
using Forge.Application.DTOs;
using Forge.Application.Exceptions;
using Forge.Application.Queries;
using Forge.Domain.Exceptions;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace Forge.Api.Controllers;

[ApiController]
[Route("api/sessions")]
public class SessionsController : ControllerBase
{
    private readonly IMediator _mediator;

    public SessionsController(IMediator mediator) => _mediator = mediator;

    // CA1
    [HttpPost]
    [ProducesResponseType(typeof(SessionDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Create([FromBody] CreateSessionRequest request, CancellationToken ct)
    {
        try
        {
            var result = await _mediator.Send(new CreateSessionCommand(request.Title, request.JiraProjectKey, request.InitialContext), ct);
            return CreatedAtAction(nameof(GetById), new { id = result.Id }, result);
        }
        catch (DomainException ex)
        {
            return UnprocessableEntity(new { error = ex.Message });
        }
    }

    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(SessionDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(int id, CancellationToken ct)
    {
        try
        {
            var result = await _mediator.Send(new GetSessionQuery(id), ct);
            return Ok(result);
        }
        catch (NotFoundException ex)
        {
            return NotFound(new { error = ex.Message });
        }
    }

    // CA11: paginated list, sorted by UpdatedAt DESC, archived excluded by default
    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<SessionDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> List(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] bool includeArchived = false,
        CancellationToken ct = default)
    {
        var result = await _mediator.Send(new ListSessionsQuery(page, pageSize, includeArchived), ct);
        return Ok(result);
    }

    // CA6
    [HttpPatch("{id:int}/validate")]
    [ProducesResponseType(typeof(SessionDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Validate(int id, CancellationToken ct)
    {
        try
        {
            var result = await _mediator.Send(new ValidateSessionCommand(id), ct);
            return Ok(result);
        }
        catch (NotFoundException ex) { return NotFound(new { error = ex.Message }); }
        catch (DomainException ex) { return UnprocessableEntity(new { error = ex.Message }); }
    }

    // Dévalidation : Validated/Archived → Draft (rouvrir pour continuer à travailler)
    [HttpPatch("{id:int}/revert-to-draft")]
    [ProducesResponseType(typeof(SessionDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> RevertToDraft(int id, CancellationToken ct)
    {
        try
        {
            var result = await _mediator.Send(new RevertSessionToDraftCommand(id), ct);
            return Ok(result);
        }
        catch (NotFoundException ex) { return NotFound(new { error = ex.Message }); }
        catch (DomainException ex) { return UnprocessableEntity(new { error = ex.Message }); }
    }

    // CA7
    [HttpPatch("{id:int}/archive")]
    [ProducesResponseType(typeof(SessionDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Archive(int id, CancellationToken ct)
    {
        try
        {
            var result = await _mediator.Send(new ArchiveSessionCommand(id), ct);
            return Ok(result);
        }
        catch (NotFoundException ex) { return NotFound(new { error = ex.Message }); }
        catch (DomainException ex) { return UnprocessableEntity(new { error = ex.Message }); }
    }
}

public record CreateSessionRequest(string Title, string? JiraProjectKey = null, string? InitialContext = null);
