using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OfflineAIAssistant.Models;

namespace OfflineAIAssistant.ViewModels;

/// <summary>One row on the Memory screen. It carries its own commands so the row can be bound without reaching up to the page.</summary>
public partial class MemoryItemViewModel : ObservableObject
{
    private readonly Func<MemoryItemViewModel, Task> _toggled;
    private bool _loading = true;

    public MemoryItemViewModel(
        MemoryEntry entry,
        Func<MemoryItemViewModel, Task> edit,
        Func<MemoryItemViewModel, Task> delete,
        Func<MemoryItemViewModel, Task> toggled)
    {
        Id = entry.Id;
        Content = entry.Content;
        ScopeText = entry.Scope == MemoryScope.Conversation ? "This chat only" : "Everywhere";
        isEnabled = entry.IsEnabled;   // the field: no change notification while the row is being built
        _toggled = toggled;
        _loading = false;

        EditCommand = new AsyncRelayCommand(() => edit(this));
        DeleteCommand = new AsyncRelayCommand(() => delete(this));
    }

    public string Id { get; }
    public string Content { get; }
    public string ScopeText { get; }

    [ObservableProperty]
    private bool isEnabled;

    public IAsyncRelayCommand EditCommand { get; }
    public IAsyncRelayCommand DeleteCommand { get; }

    public async Task SetEnabledAsync(bool value)
    {
        if (_loading || IsEnabled == value)
        {
            return;
        }

        IsEnabled = value;
        await _toggled(this);
    }
}
