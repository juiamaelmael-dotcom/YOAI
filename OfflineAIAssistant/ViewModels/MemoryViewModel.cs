using System.Collections.ObjectModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OfflineAIAssistant.Models;
using OfflineAIAssistant.Services.Chat;
using OfflineAIAssistant.Services.Dialogs;
using OfflineAIAssistant.Services.Memory;

namespace OfflineAIAssistant.ViewModels;

/// <summary>
/// The Memory screen: the facts the assistant was asked to remember. The user can add, edit, switch off, delete and clear them,
/// and switch memory off completely. Everything is stored on the phone.
/// </summary>
public partial class MemoryViewModel : BaseViewModel
{
    private readonly IMemoryService _memory;
    private readonly ICurrentConversationState _current;
    private readonly IDialogService _dialogs;
    private readonly IPromptService _prompts;
    private readonly ChatContextResetter _resetter;

    public MemoryViewModel(
        IMemoryService memory,
        ICurrentConversationState current,
        IDialogService dialogs,
        IPromptService prompts,
        ChatContextResetter resetter)
    {
        _memory = memory;
        _current = current;
        _dialogs = dialogs;
        _prompts = prompts;
        _resetter = resetter;

        Title = "Memory";
        memoryEnabled = Preferences.Default.Get(MemorySettings.EnabledKey, true);   // the field, so the change handler does not run
        Items.CollectionChanged += (_, _) => OnPropertyChanged(nameof(IsEmpty));
    }

    public ObservableCollection<MemoryItemViewModel> Items { get; } = [];

    public bool IsEmpty => Items.Count == 0;
    public bool HasMessage => !string.IsNullOrEmpty(Message);

    /// <summary>The switch "Use memory in chats". Remembered between app starts.</summary>
    [ObservableProperty]
    private bool memoryEnabled;

    [ObservableProperty]
    private string newText = string.Empty;

    /// <summary>True when a conversation is open, so "this chat only" is possible.</summary>
    [ObservableProperty]
    private bool hasConversation;

    /// <summary>The "Only for this chat" switch next to the text box.</summary>
    [ObservableProperty]
    private bool addToThisChat;

    [ObservableProperty]
    private string conversationTitle = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMessage))]
    private string message = string.Empty;

    /// <summary>The system prompt the assistant receives with the next message, so the user can see exactly what it is told.</summary>
    [ObservableProperty]
    private string promptPreview = string.Empty;

    public async Task SetMemoryEnabledAsync(bool value)
    {
        if (MemoryEnabled == value)
        {
            return;
        }

        MemoryEnabled = value;
        Preferences.Default.Set(MemorySettings.EnabledKey, value);
        await RefreshPreviewAsync();

        if (!value)
        {
            await ForgetChatContextAsync();
        }
    }

    /// <summary>
    /// A fact that is no longer used must also stop living on in the earlier messages of the open chat
    /// (the model reads its own earlier answers again with every message). So the open chat starts over for the model.
    /// The messages stay visible on screen.
    /// </summary>
    private async Task ForgetChatContextAsync()
    {
        var conversationId = _current.ConversationId;
        if (conversationId is null)
        {
            Debug.WriteLine("Memory context reset skipped: no current conversation ID.");
            return;
        }

        try
        {
            await _resetter.ClearAsync(conversationId);
            Debug.WriteLine($"Memory context reset marker saved: conversation={conversationId}.");
            Message = "This chat no longer uses its earlier messages, so it cannot repeat what was switched off or deleted.";
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Memory context reset failed: conversation={conversationId}.");
            Debug.WriteLine(ex);
            Message = "Could not clear this chat's earlier context. Please try again.";
        }
    }

    private async Task RefreshPreviewAsync()
    {
        try
        {
            var block = MemoryEnabled ? await _memory.BuildPromptBlockAsync(_current.ConversationId) : null;
            PromptPreview = ChatPrompts.Build(block);
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            PromptPreview = string.Empty;
        }
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        try
        {
            HasConversation = _current.ConversationId is not null;
            ConversationTitle = _current.Title ?? string.Empty;
            if (!HasConversation)
            {
                AddToThisChat = false;
            }

            var entries = await _memory.ListAsync(_current.ConversationId);
            Items.Clear();
            foreach (var entry in entries.OrderByDescending(e => e.CreatedAt))
            {
                Items.Add(new MemoryItemViewModel(entry, EditAsync, DeleteAsync, ToggledAsync));
            }

            await RefreshPreviewAsync();
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            Message = "Could not load the memory.";
        }
    }

    [RelayCommand]
    private async Task AddAsync()
    {
        try
        {
            var thisChat = AddToThisChat && HasConversation;
            await _memory.AddAsync(
                thisChat ? MemoryScope.Conversation : MemoryScope.Global,
                thisChat ? _current.ConversationId : null,
                NewText);

            NewText = string.Empty;
            Message = string.Empty;
            await LoadAsync();
        }
        catch (MemoryException ex)
        {
            Message = ex.Message;
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            Message = "Could not save the memory.";
        }
    }

    private async Task EditAsync(MemoryItemViewModel item)
    {
        try
        {
            var answer = await _prompts.AskTextAsync(
                "Edit memory", "Change what is remembered.", "Save", "Cancel", item.Content, MemoryText.MaxLength);
            if (answer is null)
            {
                return;
            }

            await _memory.UpdateAsync(item.Id, answer);
            Message = string.Empty;
            await ForgetChatContextAsync();
            await LoadAsync();
        }
        catch (MemoryException ex)
        {
            Message = ex.Message;
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            Message = "Could not change the memory.";
        }
    }

    private async Task DeleteAsync(MemoryItemViewModel item)
    {
        try
        {
            var confirmed = await _dialogs.ConfirmAsync(
                "Delete memory?", $"\"{item.Content}\" will be forgotten.", "Delete", "Keep");
            if (!confirmed)
            {
                return;
            }

            await _memory.DeleteAsync(item.Id);
            await ForgetChatContextAsync();
            await LoadAsync();
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            Message = "Could not delete the memory.";
        }
    }

    private async Task ToggledAsync(MemoryItemViewModel item)
    {
        try
        {
            await _memory.SetEnabledAsync(item.Id, item.IsEnabled);
            await RefreshPreviewAsync();
            if (!item.IsEnabled)
            {
                await ForgetChatContextAsync();
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            Message = "Could not change the memory.";
        }
    }

    [RelayCommand]
    private async Task DeleteEverywhereAsync()
    {
        await ClearAsync(MemoryScope.Global, null, "Delete all memories that apply everywhere?");
    }

    [RelayCommand]
    private async Task DeleteThisChatAsync()
    {
        if (_current.ConversationId is not null)
        {
            await ClearAsync(MemoryScope.Conversation, _current.ConversationId, "Delete all memories of this chat?");
        }
    }

    private async Task ClearAsync(string scope, string? conversationId, string question)
    {
        try
        {
            if (!await _dialogs.ConfirmAsync(question, "This cannot be undone.", "Delete", "Keep"))
            {
                return;
            }

            var count = await _memory.DeleteAllAsync(scope, conversationId);
            await ForgetChatContextAsync();
            Message = (count == 1 ? "Deleted 1 memory. " : $"Deleted {count} memories. ") + Message;
            await LoadAsync();
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            Message = "Could not delete the memories.";
        }
    }

    [RelayCommand]
    private void DismissMessage() => Message = string.Empty;
}
