using OfflineAIAssistant.Models;

namespace OfflineAIAssistant.Services.Inference;

/// <summary>
/// Keeps a conversation small enough for the model's memory by dropping the oldest turns.
/// It uses a rough estimate (3 characters per token) instead of the real tokenizer. This is a provisional value.
/// </summary>
public static class ConversationTrimmer
{
    public const int CharsPerTokenEstimate = 3;
    public const int SafetyTokens = 64;
    private const int PerTurnOverheadChars = 16;

    public static IReadOnlyList<ChatTurn> Trim(
        IReadOnlyList<ChatTurn> turns,
        int contextSizeTokens,
        int maxNewTokens,
        string? systemPrompt = null)
    {
        var budgetChars = (contextSizeTokens - maxNewTokens - SafetyTokens) * CharsPerTokenEstimate;
        if (budgetChars <= 0)
        {
            throw new InferenceException("The reply length is larger than the model's memory. Choose a shorter reply length.");
        }

        var system = turns.Where(t => t.Role == DBValues.MessageRole.System).ToList();
        var conversation = turns.Where(t => t.Role != DBValues.MessageRole.System).ToList();

        if (conversation.Count == 0)
        {
            throw new InferenceException("There is nothing to answer.");
        }

        long fixedChars = Size(system);
        if (system.Count == 0 && !string.IsNullOrWhiteSpace(systemPrompt))
        {
            fixedChars += systemPrompt.Length + PerTurnOverheadChars;
        }

        // Drop the oldest turns, but always keep the newest one.
        while (conversation.Count > 1 && fixedChars + Size(conversation) > budgetChars)
        {
            conversation.RemoveAt(0);
        }

        // A conversation should not start with the assistant talking.
        while (conversation.Count > 1 && conversation[0].Role == DBValues.MessageRole.Assistant)
        {
            conversation.RemoveAt(0);
        }

        if (fixedChars + Size(conversation) > budgetChars)
        {
            throw new InferenceException("This message is too long for the model's memory. Please shorten it.");
        }

        return system.Concat(conversation).ToList();
    }

    private static long Size(IEnumerable<ChatTurn> turns) =>
        turns.Sum(t => (long)t.Content.Length + PerTurnOverheadChars);
}
