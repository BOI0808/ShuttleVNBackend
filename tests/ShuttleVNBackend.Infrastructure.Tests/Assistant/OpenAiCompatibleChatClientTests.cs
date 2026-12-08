using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ShuttleVNBackend.Application.Exceptions;
using ShuttleVNBackend.Application.Interfaces.Assistant;
using ShuttleVNBackend.Application.UseCases.Assistant;
using ShuttleVNBackend.Infrastructure.Assistant;

namespace ShuttleVNBackend.Infrastructure.Tests.Assistant;

public class OpenAiCompatibleChatClientTests
{
    private const string TestKey = "test-assistant-key";
    private static readonly ChatCompletionRequest Request = new([new("user", "Hello")], []);

    [Theory]
    [InlineData(400)]
    [InlineData(401)]
    [InlineData(402)]
    [InlineData(404)]
    [InlineData(429)]
    [InlineData(500)]
    public async Task NonSuccess_LogsStatusAndRedactsKey(int status)
    {
        var json = JsonSerializer.Serialize(new
        {
            error = new
            {
                code = "invalid_request",
                message = $"Rejected credential {TestKey}\nAnother line",
                failed_generation = "Private generation"
            }
        });
        using var httpClient = new HttpClient(new StubHandler((HttpStatusCode)status, json, "application/json"));
        var logger = new RecordingLogger();

        var exception = await Assert.ThrowsAsync<AssistantUnavailableException>(
            () => ReadAsync(CreateClient(httpClient, logger)));

        Assert.Equal(503, exception.StatusCode);
        Assert.DoesNotContain("Rejected credential", exception.Message);
        var log = Assert.Single(logger.Messages);
        Assert.Contains($"HTTP {status}", log);
        Assert.Contains("invalid_request", log);
        Assert.Contains("Rejected credential [redacted] Another line", log);
        Assert.DoesNotContain(TestKey, log);
        Assert.DoesNotContain("Private generation", log);
    }

    [Fact]
    public async Task CompletedStream_ReassemblesToolArgumentsAcrossEvents()
    {
        const string sse = """
            : keepalive

            data: {"choices":[{"delta":{"tool_calls":[{"index":0,"id":"call_1","function":{"name":"list_courts","arguments":"{"}}]}}]}

            data: {"choices":[{"delta":{"tool_calls":[{"index":0,"function":{"arguments":"}"}}]},"finish_reason":"tool_calls"}]}

            data: {"choices":[]}

            data: [DONE]
            """;
        using var httpClient = new HttpClient(new StubHandler(HttpStatusCode.OK, sse, "text/event-stream"));
        var logger = new RecordingLogger();

        var events = await ReadAsync(CreateClient(httpClient, logger));

        var toolCalls = Assert.IsType<ChatStreamEvent.ToolCallsReady>(Assert.Single(events));
        Assert.Equal(new ChatToolCall("call_1", "list_courts", "{}"), Assert.Single(toolCalls.Calls));
        Assert.Empty(logger.Messages);
    }

    [Theory]
    [InlineData("text/event-stream", "data: {", "malformed SSE")]
    [InlineData("text/event-stream", "data: {\"choices\":[{\"delta\":{\"content\":\"partial\"}}]}",
        "before completion")]
    [InlineData("text/event-stream", "data: {\"error\":{\"message\":\"Provider failed\"}}", "Provider failed")]
    [InlineData("application/json", "{}", "without an SSE content type")]
    public async Task InvalidStream_SurfacesSafeUnavailableError(string mediaType, string body, string diagnostic)
    {
        using var httpClient = new HttpClient(new StubHandler(HttpStatusCode.OK, body, mediaType));
        var logger = new RecordingLogger();

        await Assert.ThrowsAsync<AssistantUnavailableException>(
            () => ReadAsync(CreateClient(httpClient, logger)));

        Assert.Contains(diagnostic, Assert.Single(logger.Messages));
    }

    [Fact]
    public async Task StalledStream_UsesAssistantTimeoutAfterHeadersArrive()
    {
        using var httpClient = new HttpClient(new StalledStreamHandler());
        var logger = new RecordingLogger();

        await Assert.ThrowsAsync<AssistantUnavailableException>(
            () => ReadAsync(CreateClient(httpClient, logger, timeoutSeconds: 1)));

        Assert.Contains("stream read failed", Assert.Single(logger.Messages));
    }

    private static OpenAiCompatibleChatClient CreateClient(
        HttpClient httpClient,
        RecordingLogger logger,
        int timeoutSeconds = 30) =>
        new(httpClient,
            Options.Create(new AssistantOptions
            {
                BaseUrl = "https://provider.example/v1",
                Model = "test-model",
                ApiKey = TestKey,
                TimeoutSeconds = timeoutSeconds
            }),
            logger);

    private static async Task<List<ChatStreamEvent>> ReadAsync(OpenAiCompatibleChatClient client)
    {
        var events = new List<ChatStreamEvent>();
        await foreach (var chatEvent in client.StreamAsync(Request, CancellationToken.None))
        {
            events.Add(chatEvent);
        }

        return events;
    }

    private sealed class StubHandler(HttpStatusCode status, string body, string mediaType) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(status)
            {
                Content = new StringContent(body, Encoding.UTF8, mediaType)
            });
    }

    private sealed class StalledStreamHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var content = new StreamContent(new StalledStream());
            content.Headers.ContentType = new MediaTypeHeaderValue("text/event-stream");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        }
    }

    private sealed class StalledStream : MemoryStream
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return 0;
        }
    }

    private sealed class RecordingLogger : ILogger<OpenAiCompatibleChatClient>
    {
        public List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            Messages.Add(formatter(state, exception));
    }
}
