using CommunityToolkit.Mvvm.ComponentModel;
using OfflineAIAssistant.Helpers;
using OfflineAIAssistant.Models;

namespace OfflineAIAssistant.ViewModels;

/// <summary>One chat bubble. The text of a reply grows while the model is writing, so the properties notify the screen.</summary>
public partial class MessageItemViewModel : ObservableObject
{
    private MessageItemViewModel(string role)
    {
        Role = role;
    }

    /// <summary>A bubble for a message that is already saved.</summary>
    public MessageItemViewModel(Message message)
    {
        Role = message.Role;
        Apply(message);
    }

    /// <summary>An empty assistant bubble that is waiting for the model to start writing.</summary>
    public static MessageItemViewModel CreatePending() =>
        new(DBValues.MessageRole.Assistant) { IsStreaming = true };

    public string Role { get; }
    public bool IsUser => Role == DBValues.MessageRole.User;
    public bool IsAssistant => !IsUser;

    /// <summary>The database id. Null until the message has been saved.</summary>
    public string? Id { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasText))]
    [NotifyPropertyChangedFor(nameof(ShowThinking))]
    private string text = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNote))]
    private string? note;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMeta))]
    private string? meta;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowThinking))]
    private bool isStreaming;

    /// <summary>For example "Sources: [1] biology.txt". Shown only for replies that used documents (not saved with the message yet).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSources))]
    private string? sourcesText;

    /// <summary>The reply with Markdown shown as bold, italic, code and bullets. Only assistant replies use it.</summary>
    [ObservableProperty]
    private FormattedString? formatted;

    partial void OnTextChanged(string value)
    {
        if (IsAssistant)
        {
            Formatted = MarkdownFormatter.Format(value);
        }
    }

    public bool HasText => Text.Length > 0;
    public bool HasNote => !string.IsNullOrEmpty(Note);
    public bool HasMeta => !string.IsNullOrEmpty(Meta);
    public bool HasSources => !string.IsNullOrEmpty(SourcesText);
    public bool ShowThinking => IsStreaming && Text.Length == 0;

    /// <summary>Copies the saved message into the bubble (used when a live reply has just been saved).</summary>
    public void Apply(Message message)
    {
        Id = message.Id;
        Text = message.Content;
        IsStreaming = message.Status == DBValues.MessageStatus.Streaming;

        Note = message.Status switch
        {
            DBValues.MessageStatus.Cancelled => "Stopped before the reply was finished.",
            DBValues.MessageStatus.Error => string.IsNullOrWhiteSpace(message.ErrorMessage)
                ? "The reply failed."
                : "Error: " + message.ErrorMessage,
            _ => null,
        };

        Meta = IsAssistant ? message.ModelNameSnapshot : null;
    }
}
