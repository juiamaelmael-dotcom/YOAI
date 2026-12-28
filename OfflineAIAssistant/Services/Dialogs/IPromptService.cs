namespace OfflineAIAssistant.Services.Dialogs;

/// <summary>Asks the user to type a short piece of text (for example a new conversation name).</summary>
public interface IPromptService
{
    /// <returns>The text the user typed, or null if they cancelled.</returns>
    Task<string?> AskTextAsync(string title, string message, string accept, string cancel, string initialValue, int maxLength);
}
