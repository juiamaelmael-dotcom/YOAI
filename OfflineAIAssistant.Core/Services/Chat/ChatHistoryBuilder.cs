using OfflineAIAssistant.Models;

namespace OfflineAIAssistant.Services.Chat;

/// <summary>
/// Turns the messages saved in the database into the list of turns the AI engine reads.
///
/// Rules:
/// - Only finished (complete) assistant replies are sent back to the model.
/// - A question that never got a finished reply (stopped, failed, empty) is dropped as soon as a newer question exists,
///   so the engine never sees two user turns in a row.
/// - After a confirmed "Forget ..." the model starts again with an empty conversation.
/// - Messages that only manage the memory ("Remember that ...", "Forget that ...") and the app's answers to them are left out.
/// - The stored text is used exactly as saved (no trimming or editing). The engine's conversation memory only
///   continues when the history matches what it has already read, character for character.
/// </summary>
public static class ChatHistoryBuilder
{
    /// <summary>
    /// The model name saved with a reply that the app wrote itself, in answer to a "Remember ..." or "Forget ..." message.
    /// </summary>
    public const string MemoryReplySource = "Memory";

    /// <summary>
    /// The model name saved with the app's reply to a "Forget ..." message that really deleted something.
    /// Everything before this reply is no longer sent to the model, so earlier messages (including its own earlier answers)
    /// cannot keep a forgotten fact alive. The messages stay visible on screen.
    /// </summary>
    public const string MemoryForgetSource = "Memory (chat context cleared)";

    public static IReadOnlyList<ChatTurn> Build(IEnumerable<Message> stored)
    {
        var turns = new List<ChatTurn>();

        foreach (var message in stored.OrderBy(m => m.Seq))
        {
            if (message.Role == DBValues.MessageRole.User)
            {
                // The previous question was never answered: forget it.
                if (turns.Count > 0 && turns[^1].Role == DBValues.MessageRole.User)
                {
                    turns.RemoveAt(turns.Count - 1);
                }

                turns.Add(new ChatTurn(DBValues.MessageRole.User, message.Content));
            }
            else if (message.Role == DBValues.MessageRole.Assistant && message.ModelNameSnapshot == MemoryForgetSource)
            {
                turns.Clear();
            }
            else if (message.Role == DBValues.MessageRole.Assistant && message.ModelNameSnapshot == MemoryReplySource)
            {
                // The app answered a "Remember ..." or "Forget ..." message. The model never wrote this reply and must not see the exchange:
                // otherwise it would keep knowing a fact the user told it to forget, or switched off, from the chat history alone.
                if (turns.Count > 0 && turns[^1].Role == DBValues.MessageRole.User)
                {
                    turns.RemoveAt(turns.Count - 1);
                }
            }
            else if (message.Role == DBValues.MessageRole.Assistant
                     && message.Status == DBValues.MessageStatus.Complete
                     && !string.IsNullOrWhiteSpace(message.Content)
                     && turns.Count > 0
                     && turns[^1].Role == DBValues.MessageRole.User)
            {
                turns.Add(new ChatTurn(DBValues.MessageRole.Assistant, message.Content));
            }

            // System messages are ignored: the system prompt is passed to the engine through GenerationOptions.
        }

        return turns;
    }
}
