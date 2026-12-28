namespace OfflineAIAssistant.Services.Chat;

public static class ChatPrompts
{
    public const string Base = "You are a helpful, friendly assistant. Answer clearly and keep replies reasonably short.";

    private const string NothingKnown =
        "You know nothing about the user except what they tell you in this conversation. " +
        "If you are asked about something you were not told, say that you do not know.";

    private const string UseNotes =
        "When the user asks about themselves, answer from these notes and speak to them as \"you\". " +
        "Do not make up other facts about the user.";

    /// <summary>The system prompt when nothing is remembered.</summary>
    public const string System = Base + " " + NothingKnown;

    /// <summary>
    /// The complete system prompt. Changing its text makes the engine read the conversation again once,
    /// so the text must be the same from message to message while the remembered facts do not change.
    /// With remembered facts the "you know nothing" sentence is replaced, so the two instructions cannot contradict each other.
    /// </summary>
    public static string Build(string? memoryBlock) =>
        string.IsNullOrEmpty(memoryBlock)
            ? System
            : Base + "\n\n" + memoryBlock + "\n\n" + UseNotes;
}
