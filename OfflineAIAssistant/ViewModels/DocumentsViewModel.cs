using System.Collections.ObjectModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Maui.Devices;
using OfflineAIAssistant.Models;
using OfflineAIAssistant.Services.Dialogs;
using OfflineAIAssistant.Services.Documents;
using OfflineAIAssistant.Services.Navigation;
using OfflineAIAssistant.Services.Rag;

namespace OfflineAIAssistant.ViewModels;

/// <summary>
/// The Documents tab: import files, list them, make them searchable (indexing), show details and delete them.
/// Everything stays on the phone.
/// </summary>
public partial class DocumentsViewModel : BaseViewModel
{
    private const int PreviewChars = 3000;

    private readonly IDocumentImporter _importer;
    private readonly IDocumentManager _manager;
    private readonly IDocumentFilePicker _picker;
    private readonly IDocumentIndexer _indexer;
    private readonly IEmbeddingService _embedding;
    private readonly IDialogService _dialogs;
    private readonly INavigationService _navigation;

    private CancellationTokenSource? _cancellation;
    private ImportedDocument? _selected;
    private IReadOnlyDictionary<string, DocumentIndexStatus> _statuses = new Dictionary<string, DocumentIndexStatus>();

    public DocumentsViewModel(
        IDocumentImporter importer,
        IDocumentManager manager,
        IDocumentFilePicker picker,
        IDocumentIndexer indexer,
        IEmbeddingService embedding,
        IDialogService dialogs,
        INavigationService navigation)
    {
        _importer = importer;
        _manager = manager;
        _picker = picker;
        _indexer = indexer;
        _embedding = embedding;
        _dialogs = dialogs;
        _navigation = navigation;

        Title = "Documents";
        Documents.CollectionChanged += (_, _) => OnPropertyChanged(nameof(IsEmpty));
    }

    public ObservableCollection<DocumentItemViewModel> Documents { get; } = [];

    public bool IsEmpty => Documents.Count == 0;
    public bool IsNotWorking => !IsWorking;
    public bool HasMessage => !string.IsNullOrEmpty(Message);
    public bool HasStorageText => !string.IsNullOrEmpty(StorageText);
    public bool NoSearchModel => !HasSearchModel;
    public bool CanIndexAll => HasSearchModel && !IsWorking && HasUnindexed;
    public bool CanIndexSelected => HasSearchModel && !IsWorking && !_selectedIsIndexed && _selected is not null;

    private bool _selectedIsIndexed;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotWorking))]
    [NotifyPropertyChangedFor(nameof(CanIndexAll))]
    [NotifyPropertyChangedFor(nameof(CanIndexSelected))]
    private bool isWorking;

    [ObservableProperty]
    private string operationText = string.Empty;

    [ObservableProperty]
    private double operationFraction;

    [ObservableProperty]
    private string operationProgressText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMessage))]
    private string message = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStorageText))]
    private string storageText = string.Empty;

    // ----- Document search state -----

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NoSearchModel))]
    [NotifyPropertyChangedFor(nameof(CanIndexAll))]
    [NotifyPropertyChangedFor(nameof(CanIndexSelected))]
    private bool hasSearchModel;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanIndexAll))]
    private bool hasUnindexed;

    [ObservableProperty]
    private string searchSummary = string.Empty;

    // ----- The details panel -----

    [ObservableProperty]
    private bool hasDetails;

    [ObservableProperty]
    private string detailTitle = string.Empty;

    [ObservableProperty]
    private string detailType = string.Empty;

    [ObservableProperty]
    private string detailSize = string.Empty;

    [ObservableProperty]
    private string detailPages = string.Empty;

    [ObservableProperty]
    private string detailChars = string.Empty;

    [ObservableProperty]
    private string detailImported = string.Empty;

    [ObservableProperty]
    private string detailSearch = string.Empty;

    [ObservableProperty]
    private string detailHash = string.Empty;

    [ObservableProperty]
    private string detailPreview = string.Empty;

    [ObservableProperty]
    private string detailPreviewNote = string.Empty;

    // ----- Loading -----

    [RelayCommand]
    private async Task LoadAsync()
    {
        try
        {
            var list = await _manager.ListAsync();

            Documents.Clear();
            foreach (var document in list)
            {
                Documents.Add(new DocumentItemViewModel(document, OpenDetailsAsync));
            }

            var bytes = await _manager.GetStorageBytesAsync();
            StorageText = list.Count == 0 ? string.Empty : $"Documents use {DocumentDisplay.FormatSize(bytes)} on this phone.";

            await RefreshSearchStateAsync();
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            Message = $"Could not load the document list: {ex.Message}";
        }
    }

    /// <summary>Checks whether the search model is installed and how far each document is indexed. Cheap: nothing is loaded.</summary>
    private async Task RefreshSearchStateAsync()
    {
        try
        {
            var modelId = await _embedding.FindModelIdAsync();
            HasSearchModel = modelId is not null;
            _statuses = modelId is null ? new Dictionary<string, DocumentIndexStatus>() : await _indexer.GetStatusAsync();
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            HasSearchModel = false;
            _statuses = new Dictionary<string, DocumentIndexStatus>();
        }

        var searchable = 0;
        foreach (var item in Documents)
        {
            _statuses.TryGetValue(item.Document.Id, out var status);
            item.IndexText = HasSearchModel ? DescribeIndex(status) : string.Empty;
            if (status?.IsIndexed == true)
            {
                searchable++;
            }
        }

        HasUnindexed = HasSearchModel && Documents.Count > searchable;
        SearchSummary = HasSearchModel && Documents.Count > 0
            ? $"{searchable} of {Documents.Count} documents can be searched by the assistant."
            : string.Empty;

        if (_selected is not null)
        {
            ApplySearchDetails(_selected);
        }
    }

    private static string DescribeIndex(DocumentIndexStatus? status)
    {
        if (status is null || status.TotalChunks == 0)
        {
            return "Not searchable yet";
        }

        if (status.IsIndexed)
        {
            return "Searchable";
        }

        var percent = (int)(100.0 * status.EmbeddedChunks / status.TotalChunks);
        return $"Partly indexed ({percent}%)";
    }

    private void ApplySearchDetails(ImportedDocument document)
    {
        _statuses.TryGetValue(document.Id, out var status);
        _selectedIsIndexed = status?.IsIndexed == true;
        DetailSearch = HasSearchModel ? DescribeIndex(status) : "Needs the search model";
        OnPropertyChanged(nameof(CanIndexSelected));
    }

    // ----- Importing -----

    [RelayCommand]
    private async Task ImportAsync()
    {
        if (IsWorking)
        {
            return;
        }

        IReadOnlyList<PickedDocument> files;
        try
        {
            files = await _picker.PickAsync();
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            Message = "The file picker could not be opened.";
            return;
        }

        if (files.Count == 0)
        {
            return;
        }

        _cancellation = new CancellationTokenSource();
        var token = _cancellation.Token;
        IsWorking = true;
        Message = string.Empty;
        DeviceDisplay.Current.KeepScreenOn = true;

        var imported = 0;
        var cancelled = false;
        var problems = new List<string>();

        try
        {
            for (var index = 0; index < files.Count; index++)
            {
                var file = files[index];
                OperationText = files.Count > 1
                    ? $"Importing {index + 1} of {files.Count}: {file.FileName}"
                    : $"Importing {file.FileName}";
                OperationFraction = 0;
                OperationProgressText = string.Empty;

                try
                {
                    await _importer.ImportAsync(
                        file.FileName,
                        file.OpenReadAsync,
                        new Progress<ImportProgress>(OnImportProgress),
                        token);
                    imported++;
                }
                catch (DocumentImportException ex)
                {
                    problems.Add($"{file.FileName}: {ex.Message}");
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    Debug.WriteLine(ex);
                    problems.Add($"{file.FileName}: something went wrong while importing ({ex.Message}).");
                }
            }
        }
        catch (OperationCanceledException)
        {
            cancelled = true;
        }
        finally
        {
            FinishWork();
        }

        var lines = new List<string>();
        if (imported > 0)
        {
            lines.Add(imported == 1 ? "Imported 1 document." : $"Imported {imported} documents.");
            if (HasSearchModel)
            {
                lines.Add("Tap Index documents to let the assistant search them.");
            }
        }

        if (cancelled)
        {
            lines.Add("Import cancelled.");
        }

        lines.AddRange(problems);
        Message = string.Join("\n", lines);
        await LoadAsync();
    }

    private void OnImportProgress(ImportProgress progress)
    {
        OperationFraction = progress.Fraction;
        OperationProgressText = progress.Text;
    }

    // ----- Indexing -----

    [RelayCommand]
    private async Task IndexAllAsync()
    {
        var todo = Documents
            .Select(item => item.Document)
            .Where(document => !(_statuses.TryGetValue(document.Id, out var status) && status.IsIndexed))
            .ToList();
        await RunIndexingAsync(todo);
    }

    [RelayCommand]
    private async Task IndexSelectedAsync()
    {
        var document = _selected;
        if (document is null)
        {
            return;
        }

        CloseDetails();
        await RunIndexingAsync([document]);
    }

    private async Task RunIndexingAsync(IReadOnlyList<ImportedDocument> documents)
    {
        if (IsWorking || documents.Count == 0)
        {
            return;
        }

        _cancellation = new CancellationTokenSource();
        var token = _cancellation.Token;
        IsWorking = true;
        Message = string.Empty;
        DeviceDisplay.Current.KeepScreenOn = true;

        var indexed = 0;
        var cancelled = false;
        var problems = new List<string>();

        try
        {
            for (var index = 0; index < documents.Count; index++)
            {
                var document = documents[index];
                OperationText = documents.Count > 1
                    ? $"Indexing {index + 1} of {documents.Count}: {document.DisplayName}"
                    : $"Indexing {document.DisplayName}";
                OperationFraction = 0;
                OperationProgressText = "Starting the search model...";

                try
                {
                    await _indexer.IndexAsync(document, new Progress<IndexProgress>(OnIndexProgress), token);
                    indexed++;
                }
                catch (EmbeddingUnavailableException ex)
                {
                    // The same problem would stop every other document too.
                    problems.Add(ex.Message);
                    break;
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (InvalidOperationException ex)
                {
                    problems.Add($"{document.DisplayName}: {ex.Message}");
                }
                catch (Exception ex)
                {
                    Debug.WriteLine(ex);
                    problems.Add($"{document.DisplayName}: something went wrong while indexing ({ex.Message}).");
                }
            }
        }
        catch (OperationCanceledException)
        {
            cancelled = true;
        }
        finally
        {
            FinishWork();
        }

        var lines = new List<string>();
        if (indexed > 0)
        {
            lines.Add(indexed == 1 ? "Indexed 1 document. It can now be searched." : $"Indexed {indexed} documents. They can now be searched.");
        }

        if (cancelled)
        {
            lines.Add("Indexing stopped. Progress is saved, so you can continue later.");
        }

        lines.AddRange(problems);
        Message = string.Join("\n", lines);
        await RefreshSearchStateAsync();
    }

    private void OnIndexProgress(IndexProgress progress)
    {
        OperationFraction = progress.Total == 0 ? 0 : (double)progress.Done / progress.Total;
        OperationProgressText = $"{progress.Done} of {progress.Total} passages";
    }

    private void FinishWork()
    {
        DeviceDisplay.Current.KeepScreenOn = false;
        IsWorking = false;
        _cancellation?.Dispose();
        _cancellation = null;
    }

    [RelayCommand]
    private void CancelWork() => _cancellation?.Cancel();

    [RelayCommand]
    private void DismissMessage() => Message = string.Empty;

    [RelayCommand]
    private Task OpenModelsAsync() => _navigation.GoToAsync(Routes.Models);

    // ----- Details -----

    private async Task OpenDetailsAsync(DocumentItemViewModel item)
    {
        var document = item.Document;
        _selected = document;

        DetailTitle = document.DisplayName;
        DetailType = DocumentDisplay.TypeLabel(document.FileType);
        DetailSize = DocumentDisplay.FormatSize(document.SizeBytes);
        DetailPages = document.PageCount?.ToString() ?? "-";
        DetailChars = document.CharCount?.ToString("N0") ?? "-";
        DetailImported = document.ImportedAt.ToLocalTime().ToString("g");
        DetailHash = document.ContentHash;
        DetailPreview = "Loading...";
        DetailPreviewNote = string.Empty;
        ApplySearchDetails(document);
        HasDetails = true;

        try
        {
            var preview = await _manager.ReadPreviewAsync(document, PreviewChars);
            DetailPreview = preview ?? "The extracted text file is missing. Delete this document and import it again.";
            DetailPreviewNote = preview is not null && document.CharCount > PreviewChars
                ? $"Showing the first {PreviewChars:N0} characters."
                : string.Empty;
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            DetailPreview = "The preview could not be loaded.";
        }
    }

    [RelayCommand]
    private void CloseDetails()
    {
        HasDetails = false;
        _selected = null;
        OnPropertyChanged(nameof(CanIndexSelected));
    }

    [RelayCommand]
    private async Task DeleteSelectedAsync()
    {
        var document = _selected;
        if (document is null)
        {
            return;
        }

        try
        {
            var confirmed = await _dialogs.ConfirmAsync(
                "Delete document?",
                $"\"{document.DisplayName}\", its extracted text and its search index will be permanently deleted from this phone.",
                "Delete",
                "Keep");
            if (!confirmed)
            {
                return;
            }

            await _manager.DeleteAsync(document.Id);
            CloseDetails();
            Message = $"Deleted {document.DisplayName}.";
            await LoadAsync();
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            Message = "Could not delete the document.";
        }
    }
}
