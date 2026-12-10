using System.Text.Json;
using ShuttleVNBackend.Application.UseCases.Assistant.Tools;

namespace ShuttleVNBackend.Application.UseCases.Assistant;

/// <summary>
///     Maps a declared intent to the tools the harness offers next. The model answers "what is the
///     customer asking for"; the harness answers "what may that kind of question touch". No
///     Vietnamese keyword list sits in the decision path, so unusual phrasing cannot dodge a rule.
/// </summary>
public static class AssistantIntentRouter
{
    private static readonly string[] LookupToolNames =
    [
        ListCourtsTool.ToolName, CourtAvailabilityTool.ToolName
    ];

    private static readonly string[] PolicyToolNames = [AnswerFaqTool.ToolName];

    /// <summary>
    ///     Tools reachable for this intent. Before the declaration that is only the declaration
    ///     itself, so the model cannot answer from memory on round 0.
    /// </summary>
    public static IReadOnlyList<string> ToolNamesFor(AssistantIntent? intent)
    {
        return intent switch
        {
            null => [DeclareIntentTool.ToolName],
            AssistantIntent.Availability => LookupToolNames,
            AssistantIntent.Policy => PolicyToolNames,
            _ => []
        };
    }

    public static bool AllowsTool(string toolName, AssistantIntent? intent)
    {
        return intent switch
        {
            // Before the intent is known, the only legal tool is the declaration itself.
            null => toolName == DeclareIntentTool.ToolName,
            AssistantIntent.Availability => LookupToolNames.Contains(toolName),
            AssistantIntent.Policy => toolName == AnswerFaqTool.ToolName,
            _ => false
        };
    }

    /// <summary>
    ///     A refusal or a greeting is written by the harness, so the turn ends as soon as it is
    ///     declared. Data and policy questions still need one more round.
    /// </summary>
    public static bool IsRefusal(AssistantIntent intent)
    {
        return intent is AssistantIntent.UnsupportedAction
            or AssistantIntent.OutOfScope
            or AssistantIntent.Greeting;
    }

    /// <summary>
    ///     Tool message sent back after an out-of-intent tool call, so the model corrects itself in
    ///     one round instead of ending the turn with a rejected answer.
    /// </summary>
    public static string CorrectionHint(AssistantIntent? intent)
    {
        var message = intent switch
        {
            null => "Phải gọi declare_intent trước khi dùng bất kỳ công cụ nào khác.",
            AssistantIntent.Availability =>
                "Câu hỏi đã khai báo là availability: chỉ được dùng list_courts và get_court_availability, " +
                "rồi trả lời bằng văn bản dựa trên kết quả.",
            AssistantIntent.Policy =>
                "Câu hỏi đã khai báo là policy: chỉ được dùng answer_faq.",
            _ => "Câu hỏi này không cần gọi thêm công cụ."
        };

        return JsonSerializer.Serialize(new { error = "tool_not_allowed_for_intent", message });
    }
}
