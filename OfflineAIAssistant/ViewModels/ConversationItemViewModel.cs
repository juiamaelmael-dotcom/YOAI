using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OfflineAIAssistant.Models;

namespace OfflineAIAssistant.ViewModels;

/// <summary>One row in the history drawer. It carries its own commands so the row can be bound without reaching up to the page.</summary>
public partial class ConversationItemViewModel : ObservableObject
{
    public ConversationItemViewModel(
        Conversation conversation,
        bool isCurrent,
        Func<ConversationItemViewModel, Task> open,
        Func<ConversationItemViewModel, Task> rename,
        Func<ConversationItemViewModel, Task> delete)
    {
        Id = conversation.Id;
        Title = conversation.Title;
        UpdatedText = conversation.UpdatedAt.ToLocalTime().ToString("g");
        IsCurrent = isCurrent;

        OpenCommand = new AsyncRelayCommand(() => open(this));
        RenameCommand = new AsyncRelayCommand(() => rename(this));
        DeleteCommand = new AsyncRelayCommand(() => delete(this));
    }

    public string Id { get; }
    public string Title { get; }
    public string UpdatedText { get; }

    [ObservableProperty]
    private bool isCurrent;

    public IAsyncRelayCommand OpenCommand { get; }
    public IAsyncRelayCommand RenameCommand { get; }
    public IAsyncRelayCommand DeleteCommand { get; }
}
