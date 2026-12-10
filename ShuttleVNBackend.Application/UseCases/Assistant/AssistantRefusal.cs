namespace ShuttleVNBackend.Application.UseCases.Assistant;

/// <summary>
///     Refusal texts keyed by the intent the model already declared. There is no second decision to
///     get wrong, and no wording the model can influence.
/// </summary>
public static class AssistantRefusal
{
    public static string For(AssistantIntent intent)
    {
        return intent switch
        {
            AssistantIntent.Greeting =>
                "Chào bạn! Mình là trợ lý của ShuttleVN. Bạn muốn hỏi về giá sân, khung giờ trống hay cách đặt sân không?",
            AssistantIntent.UnsupportedAction =>
                "Mình chỉ tư vấn, không thực hiện đặt, hủy hay thanh toán. " +
                "Bạn dùng màn Đặt sân / Lịch sử đặt sân trên website hoặc liên hệ nhân viên để được hỗ trợ.",
            _ =>
                "Mình chỉ tư vấn về sân cầu lông ShuttleVN: giá, khung giờ trống, cách đặt sân và các câu hỏi thường gặp. " +
                "Bạn muốn hỏi gì về sân không?"
        };
    }
}
