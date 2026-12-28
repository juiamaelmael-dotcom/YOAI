namespace OfflineAIAssistant.Services.Dialogs;

public sealed class PromptService : IPromptService
{
    public async Task<string?> AskTextAsync(
        string title, string message, string accept, string cancel, string initialValue, int maxLength)
    {
        var page = Shell.Current?.CurrentPage ?? Application.Current?.Windows.FirstOrDefault()?.Page;
        if (page is null)
        {
            return null;
        }

        return await page.DisplayPromptAsync(
            title,
            message,
            accept,
            cancel,
            placeholder: null,
            maxLength: maxLength,
            keyboard: Keyboard.Text,
            initialValue: initialValue);
    }
}
