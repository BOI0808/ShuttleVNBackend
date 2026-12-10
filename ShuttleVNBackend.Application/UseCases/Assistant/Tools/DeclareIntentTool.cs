using System.Text.Json;
using ShuttleVNBackend.Application.Interfaces.Assistant;

namespace ShuttleVNBackend.Application.UseCases.Assistant.Tools;

/// <summary>
///     First tool of every conversation: the model states what the customer is asking for, and the
///     harness derives the tool set from that statement. A declared intent is a single semantic
///     decision the model is good at, unlike guessing from Vietnamese keywords, and it is the only
///     way a reply tool becomes reachable.
/// </summary>
public static class DeclareIntentTool
{
    public const string ToolName = "declare_intent";

    public const string Availability = "availability";
    public const string Policy = "policy";
    public const string UnsupportedAction = "unsupported_action";
    public const string OutOfScope = "out_of_scope";
    public const string Greeting = "greeting";

    public const string InvalidIntentHint =
        "{\"error\":\"invalid_intent\",\"message\":" +
        "\"Tham số intent là bắt buộc và phải là một trong: availability, policy, " +
        "unsupported_action, out_of_scope, greeting. Hãy gọi lại declare_intent.\"}";

    public static readonly ChatToolSpec Spec = new(
        ToolName,
        "Bắt buộc gọi TRƯỚC mọi công cụ khác để khai báo người dùng đang hỏi loại gì. " +
        "availability: hỏi giá cụ thể, khung giờ trống, sân nào còn trống, khung nào rẻ nhất. " +
        "policy: hỏi quy định chung (giờ mở cửa, độ dài slot, cách tính giá, hủy/đổi lịch, " +
        "cách đặt, thanh toán, liên hệ nhân viên). " +
        "unsupported_action: muốn trợ lý đặt/hủy/đổi/thanh toán hộ hoặc đọc dữ liệu cá nhân. " +
        "out_of_scope: không liên quan sân cầu lông ShuttleVN. greeting: chỉ chào hỏi xã giao.",
        new
        {
            type = "object",
            properties = new
            {
                intent = new
                {
                    type = "string",
                    @enum = new[] { Availability, Policy, UnsupportedAction, OutOfScope, Greeting }
                }
            },
            required = new[] { "intent" },
            additionalProperties = false
        });

    /// <summary>
    ///     Unknown or malformed values are rejected so the intent stays server-verifiable.
    /// </summary>
    public static bool TryRead(JsonElement arguments, out AssistantIntent intent)
    {
        intent = default;

        if (arguments.ValueKind != JsonValueKind.Object
            || !arguments.TryGetProperty("intent", out var element)
            || element.ValueKind != JsonValueKind.String)
            return false;

        return TryMap(element.GetString(), out intent);
    }

    /// <summary>
    ///     Tells the model what it may do next, so a rejected tool is corrected in one round.
    /// </summary>
    public static string Acknowledge(AssistantIntent intent)
    {
        var next = intent switch
        {
            AssistantIntent.Availability =>
                "Câu hỏi cần dữ liệu thật. Gọi list_courts và get_court_availability cho ngày phù hợp, " +
                "rồi trả lời đúng theo kết quả. Không dùng answer_faq.",
            AssistantIntent.Policy =>
                "Câu hỏi về quy định. Gọi answer_faq với topic phù hợp. Không tra cứu sân.",
            _ => "Không cần gọi thêm công cụ."
        };

        return JsonSerializer.Serialize(new { intent = WireName(intent), next });
    }

    private static bool TryMap(string? value, out AssistantIntent intent)
    {
        switch (value)
        {
            case Availability:
                intent = AssistantIntent.Availability;
                return true;
            case Policy:
                intent = AssistantIntent.Policy;
                return true;
            case UnsupportedAction:
                intent = AssistantIntent.UnsupportedAction;
                return true;
            case OutOfScope:
                intent = AssistantIntent.OutOfScope;
                return true;
            case Greeting:
                intent = AssistantIntent.Greeting;
                return true;
            default:
                intent = default;
                return false;
        }
    }

    private static string WireName(AssistantIntent intent)
    {
        return intent switch
        {
            AssistantIntent.Availability => Availability,
            AssistantIntent.Policy => Policy,
            AssistantIntent.UnsupportedAction => UnsupportedAction,
            AssistantIntent.OutOfScope => OutOfScope,
            _ => Greeting
        };
    }
}
