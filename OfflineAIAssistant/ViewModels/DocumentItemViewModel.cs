using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OfflineAIAssistant.Models;
using OfflineAIAssistant.Services.Documents;

namespace OfflineAIAssistant.ViewModels;

/// <summary>One row in the document list. It carries its own command so the row can be bound without reaching up to the page.</summary>
public partial class DocumentItemViewModel : ObservableObject
{
    public DocumentItemViewModel(ImportedDocument document, Func<DocumentItemViewModel, Task> open)
    {
        Document = document;
        Title = document.DisplayName;
        Summary = DocumentDisplay.Summary(document);
        ImportedText = "Imported " + document.ImportedAt.ToLocalTime().ToString("g");
        OpenCommand = new AsyncRelayCommand(() => open(this));
    }

    public ImportedDocument Document { get; }
    public string Title { get; }
    public string Summary { get; }
    public string ImportedText { get; }
    public IAsyncRelayCommand OpenCommand { get; }

    /// <summary>For example "Searchable" or "Partly indexed (40%)". Empty when document search is not set up.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasIndexText))]
    private string indexText = string.Empty;

    public bool HasIndexText => !string.IsNullOrEmpty(IndexText);
}
