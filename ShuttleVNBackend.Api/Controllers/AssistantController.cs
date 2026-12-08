using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ShuttleVNBackend.Api.Common;
using ShuttleVNBackend.Api.DTOs.Common;
using ShuttleVNBackend.Application.DTOs.Assistant;
using ShuttleVNBackend.Application.Exceptions;
using ShuttleVNBackend.Application.UseCases.Assistant.Services;

namespace ShuttleVNBackend.Api.Controllers;

[ApiController]
[Route("api/assistant")]
[AllowAnonymous]
public class AssistantController(AssistantChatService assistantChatService) : ControllerBase
{
    private static readonly JsonSerializerOptions StreamJson = new(JsonSerializerDefaults.Web);

    [HttpPost("chat")]
    [EnableRateLimiting(AssistantRateLimit.PolicyName)]
    public async Task<ActionResult<ApiResponse<AssistantChatResponse>>> Chat(
        [FromBody] AssistantChatRequest request,
        CancellationToken ct)
    {
        var response = await assistantChatService.ChatAsync(request, ct);
        return Ok(ApiResponseFactory.Success(response));
    }

    [HttpPost("chat/stream")]
    [EnableRateLimiting(AssistantRateLimit.PolicyName)]
    public async Task<IActionResult> ChatStream(
        [FromBody] AssistantChatRequest request,
        CancellationToken ct)
    {
        try
        {
            await foreach (var streamEvent in assistantChatService.StreamAsync(request, ct))
            {
                if (!Response.HasStarted)
                {
                    Response.ContentType = "text/event-stream";
                    Response.Headers.CacheControl = "no-cache";
                    Response.Headers["X-Accel-Buffering"] = "no";
                }

                var (name, data) = Map(streamEvent);
                await WriteEventAsync(name, data, ct);
            }
        }
        catch (AppException ex)
        {
            await WriteErrorAsync(ex, ct);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            await WriteErrorAsync(new AssistantUnavailableException(), ct);
        }

        return new EmptyResult();
    }

    private async Task WriteErrorAsync(AppException exception, CancellationToken ct)
    {
        if (Response.HasStarted)
        {
            await WriteEventAsync("error", JsonSerializer.Serialize(
                new { code = exception.Code, message = exception.Message }, StreamJson), ct);
            return;
        }

        Response.StatusCode = exception.StatusCode;
        var errors = exception is ValidationException validation
            ? validation.Errors
            : new Dictionary<string, string[]>();
        await Response.WriteAsJsonAsync(
            ApiResponseFactory.Failure<object>(exception.Message, errors), ct);
    }

    private static (string Name, string Data) Map(AssistantStreamEvent streamEvent)
    {
        return streamEvent switch
        {
            AssistantStreamEvent.ToolStarted tool =>
                ("tool", JsonSerializer.Serialize(new { name = tool.Name, status = "done" }, StreamJson)),
            AssistantStreamEvent.TextDelta delta =>
                ("delta", JsonSerializer.Serialize(new { text = delta.Text }, StreamJson)),
            AssistantStreamEvent.Done done =>
                ("done", JsonSerializer.Serialize(new { reply = done.Reply }, StreamJson)),
            _ => throw new InvalidOperationException("Unsupported assistant stream event.")
        };
    }

    private async Task WriteEventAsync(string name, string data, CancellationToken ct)
    {
        await Response.WriteAsync($"event: {name}\ndata: {data}\n\n", ct);
        await Response.Body.FlushAsync(ct);
    }
}
