using Forge.Application.Commands;
using Forge.Application.DTOs;
using Forge.Application.Exceptions;
using Forge.Application.Queries;
using Forge.Application.Services;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace Forge.Api.Controllers;

[ApiController]
[Route("api/sessions/{sessionId:int}/messages")]
public class MessagesController : ControllerBase
{
    private readonly IMediator _mediator;
    private readonly ClaudeStreamService _streamService;
    private readonly ILogger<MessagesController> _logger;

    public MessagesController(
        IMediator mediator,
        ClaudeStreamService streamService,
        ILogger<MessagesController> logger)
    {
        _mediator = mediator;
        _streamService = streamService;
        _logger = logger;
    }

    // CA2
    [HttpPost]
    [ProducesResponseType(typeof(MessageDto), StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Send(int sessionId, [FromBody] SendMessageRequest request, CancellationToken ct)
    {
        try
        {
            _logger.LogInformation("MessagesController.SendMessage SessionId={SessionId} ContentLength={ContentLength}",
                sessionId, request.Content?.Length ?? 0);
            var result = await _mediator.Send(new SendMessageCommand(sessionId, request.Content ?? string.Empty), ct);
            return Accepted(result);
        }
        catch (NotFoundException ex)
        {
            return NotFound(new { error = ex.Message });
        }
    }

    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<MessageDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> List(int sessionId, CancellationToken ct)
    {
        try
        {
            var result = await _mediator.Send(new ListMessagesQuery(sessionId), ct);
            return Ok(result);
        }
        catch (NotFoundException ex)
        {
            return NotFound(new { error = ex.Message });
        }
    }

    // CA3: SSE streaming endpoint (ADR-003)
    [HttpGet("stream")]
    public async Task Stream(int sessionId, CancellationToken ct)
    {
        Response.ContentType = "text/event-stream";
        Response.Headers["Cache-Control"] = "no-cache";
        Response.Headers["X-Accel-Buffering"] = "no";

        try
        {
            await foreach (var item in _streamService.StreamAsync(sessionId, ct))
            {
                if (item.Error is not null)
                {
                    await Response.WriteAsync($"event: error\ndata: {System.Text.Json.JsonSerializer.Serialize(new { message = item.Error })}\n\n", ct);
                    await Response.Body.FlushAsync(ct);
                    return;
                }

                if (item.ProposalId.HasValue)
                {
                    // ADR-013: 4th SSE event type — proposition JSON-ops detected
                    var proposalPayload = System.Text.Json.JsonSerializer.Serialize(new
                    {
                        proposalId = item.ProposalId.Value,
                        messageId = item.ProposalMessageId!.Value,
                        operationsJson = item.OperationsJson,
                        baseSpecHash = item.BaseSpecHash,
                    });
                    await Response.WriteAsync($"event: proposal\ndata: {proposalPayload}\n\n", ct);
                    await Response.Body.FlushAsync(ct);
                    return;
                }

                if (item.CompletedMessageId.HasValue)
                {
                    await Response.WriteAsync($"event: complete\ndata: {System.Text.Json.JsonSerializer.Serialize(new { messageId = item.CompletedMessageId.Value })}\n\n", ct);
                    await Response.Body.FlushAsync(ct);
                    return;
                }

                if (item.Token is not null)
                {
                    await Response.WriteAsync($"data: {item.Token}\n\n", ct);
                    await Response.Body.FlushAsync(ct);
                }
            }
        }
        catch (Application.Exceptions.ClaudeException ex)
        {
            // CA10: error from Claude → SSE error event, no partial assistant message persisted
            _logger.LogError(ex, "ClaudeRunner.Error SessionId={SessionId}", sessionId);
            var errorPayload = System.Text.Json.JsonSerializer.Serialize(new { message = $"Claude error (exit {ex.ExitCode}): {ex.StderrSnippet}" });
            await Response.WriteAsync($"event: error\ndata: {errorPayload}\n\n", ct);
            await Response.Body.FlushAsync(ct);
        }
        catch (NotFoundException ex)
        {
            var errorPayload = System.Text.Json.JsonSerializer.Serialize(new { message = ex.Message });
            await Response.WriteAsync($"event: error\ndata: {errorPayload}\n\n", ct);
            await Response.Body.FlushAsync(ct);
        }
        catch (System.Collections.Generic.KeyNotFoundException ex)
        {
            // Profil d'agent introuvable pour la phase (config agents/ incomplète) :
            // erreur actionnable via SSE plutôt qu'un stream avorté (revue finale Bloc A, I-1).
            _logger.LogError(ex, "AgentProfile.Missing SessionId={SessionId}", sessionId);
            var errorPayload = System.Text.Json.JsonSerializer.Serialize(new { message = $"Configuration d'agent manquante : {ex.Message}" });
            await Response.WriteAsync($"event: error\ndata: {errorPayload}\n\n", ct);
            await Response.Body.FlushAsync(ct);
        }
    }
}

public record SendMessageRequest(string? Content);
