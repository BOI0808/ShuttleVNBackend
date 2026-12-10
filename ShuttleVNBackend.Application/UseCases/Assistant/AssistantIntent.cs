namespace ShuttleVNBackend.Application.UseCases.Assistant;

/// <summary>
///     What the customer is asking for, declared by the model before it may use any tool. The
///     harness derives the available tool set from this value, so correctness never depends on
///     matching Vietnamese wording against a keyword list.
/// </summary>
public enum AssistantIntent
{
    /// <summary>Needs real data: specific prices, free slots, cheapest slot.</summary>
    Availability = 0,

    /// <summary>Needs a fixed policy answer: opening hours, slot length, cancellation, payment.</summary>
    Policy = 1,

    /// <summary>Wants the assistant to mutate data or read personal data.</summary>
    UnsupportedAction = 2,

    /// <summary>Not about the ShuttleVN badminton facility.</summary>
    OutOfScope = 3,

    /// <summary>Greeting only.</summary>
    Greeting = 4
}
