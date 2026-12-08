using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ShuttleVNBackend.Application.Exceptions;
using ShuttleVNBackend.Application.Interfaces.Assistant;
using ShuttleVNBackend.Application.UseCases.Assistant;

namespace ShuttleVNBackend.Infrastructure.Assistant;

public sealed class OpenAiCompatibleChatClient(
    HttpClient httpClient,
    IOptions<AssistantOptions> options,
    ILogger<OpenAiCompatibleChatClient> logger) : IChatCompletionClient
{
    private const int MaxErrorBodyChars = 8192;
    private const int MaxErrorSummaryChars = 512;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly JsonObject _extraBody = ParseExtraBody(options.Value.ExtraBody);

    private readonly AssistantOptions _settings = options.Value;

    public async IAsyncEnumerable<ChatStreamEvent> StreamAsync(
        ChatCompletionRequest request,
        [EnumeratorCancellation] CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_settings.BaseUrl)
            || string.IsNullOrWhiteSpace(_settings.Model)
            || string.IsNullOrWhiteSpace(_settings.ApiKey))
        {
            logger.LogWarning("Assistant provider configuration incomplete (BaseUrl set: {HasBaseUrl}, Model set: {HasModel}, ApiKey set: {HasApiKey})",
                !string.IsNullOrWhiteSpace(_settings.BaseUrl),
                !string.IsNullOrWhiteSpace(_settings.Model),
                !string.IsNullOrWhiteSpace(_settings.ApiKey));
            throw new AssistantUnavailableException();
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(_settings.TimeoutSeconds));

        var (response, body) = await OpenResponseAsync(request, timeout.Token, ct);
        using var upstreamResponse = response;
        using var reader = new StreamReader(body, Encoding.UTF8);
        var accumulator = new ToolCallAccumulator();
        var finished = false;

        while (await ReadEventDataAsync(reader, timeout.Token, ct) is { } data)
        {
            if (data.Trim() == "[DONE]")
            {
                finished = true;
                break;
            }

            ChatStreamEvent? emitted;
            try
            {
                using var chunk = JsonDocument.Parse(data);
                var root = chunk.RootElement;
                if (root.ValueKind != JsonValueKind.Object)
                {
                    throw new JsonException();
                }

                if (root.TryGetProperty("error", out var error) && error.ValueKind != JsonValueKind.Null)
                {
                    logger.LogWarning("Upstream AI provider returned an SSE error: {ErrorSummary}",
                        SummarizeError(error));
                    throw new AssistantUnavailableException();
                }

                emitted = ParseChunk(root, accumulator, out var choiceFinished);
                finished |= choiceFinished;
            }
            catch (JsonException)
            {
                logger.LogWarning("Upstream AI provider returned malformed SSE data");
                throw new AssistantUnavailableException();
            }

            if (emitted is not null)
            {
                yield return emitted;
            }
        }

        if (!finished)
        {
            logger.LogWarning("Upstream AI provider closed its SSE stream before completion");
            throw new AssistantUnavailableException();
        }

        if (accumulator.HasCalls)
        {
            yield return new ChatStreamEvent.ToolCallsReady(accumulator.Build());
        }
    }

    private async Task<(HttpResponseMessage Response, Stream Body)> OpenResponseAsync(
        ChatCompletionRequest request,
        CancellationToken timeoutToken,
        CancellationToken ct)
    {
        HttpResponseMessage? response = null;

        try
        {
            using var httpRequest = new HttpRequestMessage(
                HttpMethod.Post,
                $"{_settings.BaseUrl.TrimEnd('/')}/chat/completions");
            httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _settings.ApiKey);
            httpRequest.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
            httpRequest.Content = JsonContent.Create(BuildPayload(request), options: Json);

            response = await httpClient.SendAsync(
                httpRequest, HttpCompletionOption.ResponseHeadersRead, timeoutToken);

            if (!response.IsSuccessStatusCode)
            {
                var summary = await ReadErrorSummaryAsync(response.Content, timeoutToken, ct);
                logger.LogWarning("Upstream AI provider returned HTTP {StatusCode}: {ErrorSummary}",
                    (int)response.StatusCode, summary);
                throw new AssistantUnavailableException();
            }

            if (!string.Equals(response.Content.Headers.ContentType?.MediaType,
                    "text/event-stream", StringComparison.OrdinalIgnoreCase))
            {
                logger.LogWarning("Upstream AI provider returned a successful response without an SSE content type");
                throw new AssistantUnavailableException();
            }

            return (response, await response.Content.ReadAsStreamAsync(timeoutToken));
        }
        catch (Exception ex) when (IsTransportFailure(ex, ct))
        {
            response?.Dispose();
            logger.LogWarning("Upstream AI provider request failed: {ErrorType}", ex.GetType().Name);
            throw new AssistantUnavailableException();
        }
        catch
        {
            response?.Dispose();
            throw;
        }
    }

    private async Task<string> ReadErrorSummaryAsync(
        HttpContent content,
        CancellationToken timeoutToken,
        CancellationToken ct)
    {
        try
        {
            using var reader = new StreamReader(await content.ReadAsStreamAsync(timeoutToken));
            var buffer = new char[MaxErrorBodyChars];
            var length = await reader.ReadBlockAsync(buffer.AsMemory(), timeoutToken);
            using var document = JsonDocument.Parse(new string(buffer, 0, length));
            var root = document.RootElement;
            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("error", out var error))
            {
                return SummarizeError(error);
            }

            return SummarizeError(root);
        }
        catch (Exception ex) when (ex is JsonException || IsTransportFailure(ex, ct))
        {
            return "No readable structured error body";
        }
    }

    private string SummarizeError(JsonElement error)
    {
        // Only log known error fields. Providers can also return request or generation data.
        var summary = string.Join(" | ", new[] { "type", "code", "param", "message" }
            .Select(field => error.ValueKind == JsonValueKind.Object
                             && error.TryGetProperty(field, out var value)
                             && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null)
            .Where(value => !string.IsNullOrWhiteSpace(value)));

        if (summary.Length == 0)
        {
            return "No structured error details";
        }

        var redacted = summary.Replace(_settings.ApiKey, "[redacted]", StringComparison.Ordinal);
        return new string(redacted.Take(MaxErrorSummaryChars)
            .Select(character => char.IsControl(character) ? ' ' : character)
            .ToArray());
    }

    private static bool IsTransportFailure(Exception exception, CancellationToken ct) =>
        exception is HttpRequestException or IOException or OperationCanceledException
        && !ct.IsCancellationRequested;

    private JsonObject BuildPayload(ChatCompletionRequest request)
    {
        var payload = JsonSerializer.SerializeToNode(new
        {
            model = _settings.Model,
            stream = true,
            temperature = _settings.Temperature,
            max_tokens = _settings.MaxTokens,
            messages = request.Messages.Select(ToPayloadMessage).ToList(),
            tools = request.Tools.Count == 0
                ? null
                : request.Tools.Select(t => new
                {
                    type = "function",
                    function = new { name = t.Name, description = t.Description, parameters = t.Parameters }
                }).ToList(),
            tool_choice = request.Tools.Count == 0 ? null : request.ToolChoice
        }, Json)!.AsObject();

        foreach (var (key, value) in _extraBody) payload[key] = value?.DeepClone();

        return payload;
    }

    private static JsonObject ParseExtraBody(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];

        try
        {
            return JsonNode.Parse(json) is JsonObject body ? body : [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static object ToPayloadMessage(ChatCompletionMessage message)
    {
        return new
        {
            role = message.Role,
            content = message.Content,
            tool_call_id = message.ToolCallId,
            tool_calls = message.ToolCalls?.Select(c => new
            {
                id = c.Id,
                type = "function",
                function = new { name = c.Name, arguments = c.Arguments }
            }).ToList()
        };
    }

    private static ChatStreamEvent? ParseChunk(
        JsonElement root,
        ToolCallAccumulator accumulator,
        out bool finished)
    {
        finished = false;
        if (!root.TryGetProperty("choices", out var choices)
            || choices.ValueKind != JsonValueKind.Array
            || choices.GetArrayLength() == 0)
        {
            return null;
        }

        var choice = choices[0];
        if (choice.ValueKind != JsonValueKind.Object)
        {
            throw new JsonException();
        }

        finished = choice.TryGetProperty("finish_reason", out var finishReason)
                   && finishReason.ValueKind == JsonValueKind.String;
        if (!choice.TryGetProperty("delta", out var delta) || delta.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        accumulator.Read(delta);

        return delta.TryGetProperty("content", out var content)
               && content.ValueKind == JsonValueKind.String
               && content.GetString() is { Length: > 0 } text
            ? new ChatStreamEvent.TextDelta(text)
            : null;
    }

    private async Task<string?> ReadEventDataAsync(
        StreamReader reader,
        CancellationToken timeoutToken,
        CancellationToken ct)
    {
        try
        {
            var builder = new StringBuilder();
            while (await reader.ReadLineAsync(timeoutToken) is { } line)
            {
                if (line.Length == 0 && builder.Length > 0)
                {
                    return builder.ToString();
                }

                if (line.StartsWith("data:", StringComparison.Ordinal))
                {
                    if (builder.Length > 0)
                    {
                        builder.Append('\n');
                    }

                    builder.Append(line.AsSpan(5).TrimStart());
                }
            }

            return builder.Length > 0 ? builder.ToString() : null;
        }
        catch (Exception ex) when (IsTransportFailure(ex, ct))
        {
            logger.LogWarning("Upstream AI provider stream read failed: {ErrorType}", ex.GetType().Name);
            throw new AssistantUnavailableException();
        }
    }
}
