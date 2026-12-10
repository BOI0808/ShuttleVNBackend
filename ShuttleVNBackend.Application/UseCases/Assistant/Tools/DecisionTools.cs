using System.Text.Json;
using ShuttleVNBackend.Application.Interfaces.Assistant;

namespace ShuttleVNBackend.Application.UseCases.Assistant.Tools;

/// <summary>
///     Tool whose user-facing sentence is written by the harness: the model picks the branch,
///     never the wording, so injection cannot reshape a refusal or a policy answer.
/// </summary>
public interface IAssistantReplyTool : IAssistantTool
{
    string BuildReply(JsonElement arguments);
}

/// <summary>
///     Answers a known FAQ topic from the server catalog. Reachable only when the declared intent
///     is <see cref="AssistantIntent.Policy" />.
/// </summary>
public sealed class AnswerFaqTool : IAssistantReplyTool
{
    public const string ToolName = "answer_faq";

    private static readonly object Schema = new
    {
        type = "object",
        properties = new
        {
            topic = new
            {
                type = "string",
                @enum = AssistantFaq.Topics,
                description =
                    "Chủ đề câu hỏi thường gặp. Chỉ dùng pricing_rule khi người dùng hỏi cách tính giá; " +
                    "câu hỏi giá bao nhiêu phải khai báo intent availability và tra get_court_availability."
            }
        },
        required = new[] { "topic" },
        additionalProperties = false
    };

    public string Name => ToolName;

    public string Description =>
        "Trả lời câu hỏi thường gặp về ShuttleVN: giờ mở cửa, độ dài slot, cách tính giá, hủy/đổi, cách đặt, thanh toán, liên hệ nhân viên. " +
        "KHÔNG dùng công cụ này cho giá cụ thể hay khung giờ trống.";

    public object Parameters => Schema;

    public Task<ToolOutcome> ExecuteAsync(JsonElement arguments, CancellationToken ct)
    {
        return Task.FromResult(new ToolOutcome(false, new { topic = ReadTopic(arguments) }));
    }

    public string BuildReply(JsonElement arguments)
    {
        return AssistantFaq.Answer(ReadTopic(arguments));
    }

    private static string? ReadTopic(JsonElement arguments)
    {
        return arguments.ValueKind == JsonValueKind.Object
               && arguments.TryGetProperty("topic", out var topic)
               && topic.ValueKind == JsonValueKind.String
            ? topic.GetString()
            : null;
    }
}