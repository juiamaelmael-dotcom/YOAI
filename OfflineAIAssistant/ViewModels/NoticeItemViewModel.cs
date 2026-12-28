using CommunityToolkit.Mvvm.Input;
using OfflineAIAssistant.Services.Legal;

namespace OfflineAIAssistant.ViewModels;

/// <summary>One library or model on the Legal screen. It carries its own command so the row can be bound without reaching up to the page.</summary>
public sealed class NoticeItemViewModel
{
    public NoticeItemViewModel(NoticeEntry entry, Func<string, Task> open)
    {
        Name = entry.Version is null ? entry.Name : $"{entry.Name} {entry.Version}";
        License = "License: " + entry.License;
        Use = entry.Use;
        OpenCommand = new AsyncRelayCommand(() => open(entry.Url));
    }

    public string Name { get; }
    public string License { get; }
    public string Use { get; }
    public IAsyncRelayCommand OpenCommand { get; }
}
