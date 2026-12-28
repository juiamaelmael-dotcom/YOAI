using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OfflineAIAssistant.Data;
using OfflineAIAssistant.Models;
using OfflineAIAssistant.Repositories;
using OfflineAIAssistant.Services.Chat;
using OfflineAIAssistant.Services.Dialogs;
using OfflineAIAssistant.Services.Documents;
using OfflineAIAssistant.Services.Inference;
using OfflineAIAssistant.Services.ModelManagement;
using OfflineAIAssistant.Services.Navigation;
using OfflineAIAssistant.Services.Memory;
using OfflineAIAssistant.Services.Rag;
using Microsoft.Maui.Storage;

namespace OfflineAIAssistant.ViewModels;

/// <summary>
/// The main chat screen: conversation history drawer, message list, model selector and the Send/Stop flow.
/// The AI engine and the database do the heavy work; this class coordinates them and keeps the screen up to date.
/// </summary>
public partial class ChatViewModel : BaseViewModel
{
    private const int MaxReplyTokens = 512;
    private const int ContextSize = 2048;
    private static int InferenceThreads => Math.Clamp(Environment.ProcessorCount, 1, 6);
    private const string NewChatTitle = "New chat";

    // Document search. These two values are provisional: they are tuned from real scores on the phone.
    private const string UseDocumentsKey = "chat.use_documents";
    private const int MaxPassages = 3;
    private const double MinPassageScore = 0.60;

    private readonly IInferenceService _inference;
    private readonly IBackgroundWorkService _backgroundWork;
    private readonly IModelManager _models;
    private readonly IConversationRepository _conversations;
    private readonly IMessageRepository _messages;
    private readonly ChatRequestBuilder _chatRequests;
    private readonly IDialogService _dialogs;
    private readonly IPromptService _prompts;
    private readonly INavigationService _navigation;
    private readonly IDocumentRetriever _retriever;
    private readonly IDocumentIndexer _indexer;
    private readonly IDocumentImporter _importer;
    private readonly IDocumentManager _documentManager;
    private readonly IChatImagePicker _chatImagePicker;
    private readonly IEmbeddingService _embedding;
    private readonly IMemoryService _memory;
    private readonly MemoryCommandHandler _commands;
    private readonly ICurrentConversationState _currentConversation;

    private readonly Dictionary<string, string> _idsByName = new();
    private readonly Dictionary<string, string> _namesById = new();

    private Conversation? _conversation;      // null = a new chat that has not been saved yet
    private CancellationTokenSource? _generation;
    private string? _defaultModelName;
    private bool _started;

    public ChatViewModel(
        IInferenceService inference,
        IBackgroundWorkService backgroundWork,
        IModelManager models,
        IConversationRepository conversations,
        IMessageRepository messages,
        ChatRequestBuilder chatRequests,
        IDialogService dialogs,
        IPromptService prompts,
        INavigationService navigation,
        IDocumentRetriever retriever,
        IDocumentIndexer indexer,
        IDocumentImporter importer,
        IDocumentManager documentManager,
        IChatImagePicker chatImagePicker,
        IEmbeddingService embedding,
        IMemoryService memory,
        MemoryCommandHandler commands,
        ICurrentConversationState currentConversation)
    {
        _inference = inference;
        _backgroundWork = backgroundWork;
        _models = models;
        _conversations = conversations;
        _messages = messages;
        _chatRequests = chatRequests;
        _dialogs = dialogs;
        _prompts = prompts;
        _navigation = navigation;
        _retriever = retriever;
        _indexer = indexer;
        _importer = importer;
        _documentManager = documentManager;
        _chatImagePicker = chatImagePicker;
        _embedding = embedding;
        _memory = memory;
        _commands = commands;
        _currentConversation = currentConversation;

        Title = NewChatTitle;
        useDocuments = Preferences.Default.Get(UseDocumentsKey, true);   // the field, so the change handler does not run
        ModelStatusText = "Checking models...";

        Messages.CollectionChanged += (_, _) => OnPropertyChanged(nameof(IsEmpty));
        History.CollectionChanged += (_, _) => OnPropertyChanged(nameof(NoHistory));
    }

    // ----- Data shown on screen -----

    public ObservableCollection<MessageItemViewModel> Messages { get; } = [];
    public ObservableCollection<ConversationItemViewModel> History { get; } = [];
    public ObservableCollection<string> ModelNames { get; } = [];

    public bool IsEmpty => Messages.Count == 0;
    public bool NoHistory => History.Count == 0;
    public bool NoModels => !HasModels;
    public bool IsNotGenerating => !IsGenerating;
    public bool HasError => !string.IsNullOrEmpty(ErrorText);
    public bool HasResponseInfo => !string.IsNullOrEmpty(ResponseInfoText);

    [ObservableProperty]
    private string inputText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string? errorText;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasResponseInfo))]
    private string? responseInfoText;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotGenerating))]
    [NotifyPropertyChangedFor(nameof(CanAttachPhoto))]
    private bool isGenerating;

    [ObservableProperty]
    private bool isHistoryOpen;

    [ObservableProperty]
    private bool isModelLoading;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NoModels))]
    private bool hasModels;

    [ObservableProperty]
    private string modelStatusText = string.Empty;

    [ObservableProperty]
    private string? selectedModelName;

    // ----- Document search state -----

    public bool ShowDocumentsHint => !CanUseDocuments && !string.IsNullOrEmpty(DocumentsHint);

    /// <summary>The "Use my documents" switch. Remembered between app starts.</summary>
    [ObservableProperty]
    private bool useDocuments;

    /// <summary>True when the search model is installed and at least one document is fully indexed.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowDocumentsHint))]
    private bool canUseDocuments;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowDocumentsHint))]
    private string documentsHint = string.Empty;

    [ObservableProperty]
    private bool isSearching;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPhotoStatus))]
    private string photoStatusText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanAttachPhoto))]
    private bool isPhotoProcessing;

    public bool HasPhotoStatus => !string.IsNullOrEmpty(PhotoStatusText);
    public bool CanAttachPhoto => !IsGenerating && !IsPhotoProcessing;

    // ----- Memory state -----

    private static bool MemoryEnabled => Preferences.Default.Get(MemorySettings.EnabledKey, true);

    /// <summary>For example "Memory: 3 facts in use." Empty when there is nothing to say.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMemoryStatus))]
    private string memoryStatusText = string.Empty;

    public bool HasMemoryStatus => !string.IsNullOrEmpty(MemoryStatusText);

    partial void OnUseDocumentsChanged(bool value) => Preferences.Default.Set(UseDocumentsKey, value);

    partial void OnIsSearchingChanged(bool value) => UpdateModelStatus();

    /// <summary>Raised when the message list should scroll to the newest message. The page handles it.</summary>
    public event EventHandler? ScrollToEndRequested;

    private string? SelectedModelId =>
        SelectedModelName is not null && _idsByName.TryGetValue(SelectedModelName, out var id) ? id : null;

    partial void OnSelectedModelNameChanged(string? value) => UpdateModelStatus();

    partial void OnIsGeneratingChanged(bool value) => UpdateModelStatus();

    // ----- Screen lifetime (the engine outlives the page, so the page must unsubscribe) -----

    public async Task AttachAsync()
    {
        _inference.StateChanged -= OnStateChanged;
        _inference.StateChanged += OnStateChanged;

        try
        {
            await RefreshModelsAsync();
            await RefreshDocumentsStateAsync();
            await RefreshMemoryStatusAsync();
            var all = await RefreshHistoryAsync();

            if (!_started)
            {
                _started = true;
                var latest = all.FirstOrDefault();
                if (latest is not null)
                {
                    await OpenConversationAsync(latest);
                }
                else
                {
                    ShowNewChat();
                }
            }

            await ReloadCurrentMessagesAsync();
            UpdateModelStatus();
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            ErrorText = "Could not load your conversations.";
        }
    }

    /// <summary>
    /// Shows messages that were added while this screen was not visible, such as the notice that
    /// "Memory changed, so I no longer use the earlier messages of this chat."
    /// </summary>
    private async Task ReloadCurrentMessagesAsync()
    {
        if (_conversation is null || IsGenerating)
        {
            return;
        }

        var stored = (await _messages.ListByConversationAsync(_conversation.Id))
            .Where(message => message.Role != DBValues.MessageRole.System)
            .ToList();
        if (stored.Count == Messages.Count)
        {
            return;
        }

        Messages.Clear();
        foreach (var message in stored)
        {
            Messages.Add(new MessageItemViewModel(message));
        }

        RequestScroll();
    }

    public void Detach() => _inference.StateChanged -= OnStateChanged;

    private void OnStateChanged(object? sender, EventArgs e) => MainThread.BeginInvokeOnMainThread(UpdateModelStatus);

    // ----- Models -----

    private async Task RefreshModelsAsync()
    {
        var ready = (await _models.ListAsync())
            .Where(m => m.IsReady && m.Model.ModelType == DBValues.ModelType.Chat)
            .Select(m => m.Model)
            .ToList();

        _idsByName.Clear();
        _namesById.Clear();
        foreach (var model in ready)
        {
            _idsByName[model.DisplayName] = model.Id;
            _namesById[model.Id] = model.DisplayName;
        }

        var names = ready.Select(m => m.DisplayName).ToList();
        _defaultModelName = ready.FirstOrDefault(m => m.IsDefault)?.DisplayName ?? names.FirstOrDefault();

        // Only touch the list when it really changed: resetting a Picker's items clears its selection.
        if (!names.SequenceEqual(ModelNames))
        {
            ModelNames.Clear();
            foreach (var name in names)
            {
                ModelNames.Add(name);
            }
        }

        HasModels = names.Count > 0;

        var previous = SelectedModelName;
        SelectedModelName = previous is not null && names.Contains(previous) ? previous : _defaultModelName;
    }

    private void SelectModelFor(string? modelId)
    {
        SelectedModelName = modelId is not null && _namesById.TryGetValue(modelId, out var name)
            ? name
            : _defaultModelName;
    }

    private void UpdateModelStatus()
    {
        if (!HasModels)
        {
            ModelStatusText = "No model installed.";
            return;
        }

        var id = SelectedModelId;
        if (IsModelLoading)
        {
            ModelStatusText = $"{SelectedModelName}: loading...";
        }
        else if (IsSearching)
        {
            ModelStatusText = "Searching your documents...";
        }
        else if (IsGenerating)
        {
            ModelStatusText = $"{SelectedModelName}: answering...";
        }
        else if (id is not null && _inference.LoadedModelId == id)
        {
            ModelStatusText = $"{SelectedModelName}: ready (works offline)";
        }
        else
        {
            ModelStatusText = $"{SelectedModelName}: loads when you send a message";
        }
    }

    private async Task EnsureModelLoadedAsync(string modelId, CancellationToken cancellationToken)
    {
        if (_inference.State == InferenceState.Ready && _inference.LoadedModelId == modelId)
        {
            return;
        }

        IsModelLoading = true;
        UpdateModelStatus();
        try
        {
            await _inference.LoadAsync(
                modelId,
                new ModelLoadOptions(ContextSize: ContextSize, Threads: InferenceThreads),
                cancellationToken);
        }
        finally
        {
            IsModelLoading = false;
            UpdateModelStatus();
        }
    }

    /// <summary>Checks whether document search can be offered. Cheap: nothing is loaded.</summary>
    private async Task RefreshDocumentsStateAsync()
    {
        try
        {
            var modelId = await _embedding.FindModelIdAsync();
            if (modelId is null)
            {
                CanUseDocuments = false;
                DocumentsHint = string.Empty;
                return;
            }

            var searchable = (await _indexer.GetStatusAsync()).Values.Count(status => status.IsIndexed);
            CanUseDocuments = searchable > 0;
            DocumentsHint = searchable switch
            {
                0 => "Index documents on the Documents tab to chat with them.",
                1 => "1 document can be searched.",
                _ => $"{searchable} documents can be searched.",
            };
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            CanUseDocuments = false;
            DocumentsHint = string.Empty;
        }
    }

    // ----- Photo attachment -----

    [RelayCommand]
    private async Task AddPhotoAsync(CancellationToken cancellationToken)
    {
        if (!CanAttachPhoto)
        {
            return;
        }

        ErrorText = null;
        IsPhotoProcessing = true;
        PhotoStatusText = "Choose a photo...";

        try
        {
            var photo = await _chatImagePicker.PickAsync();
            if (photo is null)
            {
                PhotoStatusText = string.Empty;
                return;
            }

            PhotoStatusText = "Reading text from photo...";
            ImportedDocument document;
            try
            {
                document = await _importer.ImportAsync(
                    photo.FileName,
                    photo.OpenReadAsync,
                    new Progress<ImportProgress>(progress => PhotoStatusText = progress.Text),
                    cancellationToken);
            }
            catch (DocumentImportException ex) when (ex.Error == DocumentImportError.Duplicate)
            {
                var contentHash = await GetPhotoHashAsync(photo, cancellationToken);
                var existingDocument = (await _documentManager.ListAsync(cancellationToken))
                    .FirstOrDefault(item => string.Equals(item.ContentHash, contentHash, StringComparison.OrdinalIgnoreCase));
                if (existingDocument is null)
                {
                    throw;
                }

                document = existingDocument;
            }

            if (await _embedding.FindModelIdAsync(cancellationToken) is null)
            {
                PhotoStatusText = "Photo text saved. Install a document search model to index it for chat.";
                return;
            }

            PhotoStatusText = "Indexing photo...";
            var progress = new Progress<IndexProgress>(item =>
                PhotoStatusText = item.Total == 0
                    ? "Indexing photo..."
                    : $"Indexing photo... {item.Done}/{item.Total}");
            await _indexer.IndexAsync(document, progress, cancellationToken);
            await RefreshDocumentsStateAsync();
            if (CanUseDocuments)
            {
                UseDocuments = true;
                PhotoStatusText = "Photo is ready. Ask a question about it.";
            }
            else
            {
                PhotoStatusText = "Photo text was saved, but indexing is not available right now.";
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            PhotoStatusText = "Photo import cancelled.";
        }
        catch (DocumentImportException ex)
        {
            ErrorText = ex.Message;
            PhotoStatusText = string.Empty;
        }
        catch (EmbeddingUnavailableException ex)
        {
            Debug.WriteLine(ex);
            PhotoStatusText = "Photo text saved, but the search model is unavailable. Try indexing it from Documents later.";
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            ErrorText = $"Could not add the photo: {ex.Message}";
            PhotoStatusText = string.Empty;
        }
        finally
        {
            IsPhotoProcessing = false;
        }
    }

    private static async Task<string> GetPhotoHashAsync(PickedDocument photo, CancellationToken cancellationToken)
    {
        await using var stream = await photo.OpenReadAsync();
        return Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken));
    }

    // ----- Sending -----

    [RelayCommand]
    private async Task SendAsync()
    {
        if (IsGenerating)
        {
            return;
        }

        var text = InputText.Trim();
        if (text.Length == 0)
        {
            return;
        }

        // "Remember that ..." and "Forget that ..." are handled by the app itself. They need no chat model.
        var memoryCommand = MemoryCommandParser.Parse(text);
        if (memoryCommand is not null)
        {
            await HandleMemoryCommandAsync(text, memoryCommand);
            return;
        }

        var modelId = SelectedModelId;
        var modelName = SelectedModelName;
        if (modelId is null || modelName is null)
        {
            ErrorText = "Install a model on the Models tab first.";
            return;
        }

        ErrorText = null;
        IsGenerating = true;
        _generation = new CancellationTokenSource();
        var token = _generation.Token;
        var backgroundWorkStarted = false;

        try
        {
            _backgroundWork.Start($"Generating a reply with {modelName}");
            backgroundWorkStarted = true;
            _backgroundWork.UpdateProgress(0, 0, "Preparing your reply...");

            // 1. Make sure the model is loaded. If this fails, nothing has been saved and the typed text stays in the box.
            try
            {
                await EnsureModelLoadedAsync(modelId, token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (ModelNotLoadableException ex)
            {
                ErrorText = "This model cannot be loaded: " + ex.Message;
                return;
            }
            catch (InferenceException ex)
            {
                ErrorText = ex.Message;
                return;
            }

            // 2. Save the user's message.
            var conversation = await EnsureConversationAsync(text, modelId);
            var userMessage = await _messages.AddAsync(new NewMessage(conversation.Id, DBValues.MessageRole.User, text));
            Messages.Add(new MessageItemViewModel(userMessage));
            InputText = string.Empty;
            RequestScroll();

            // Build the request from persisted history and the current memory preference.
            var request = await _chatRequests.BuildAsync(conversation.Id, MemoryEnabled, token);
            await StreamReplyAsync(conversation, request, text, UseDocuments && CanUseDocuments, modelId, modelName, token);

            await RefreshHistoryAsync();
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            ErrorText = "Something went wrong while saving or sending your message.";
        }
        finally
        {
            try
            {
                if (backgroundWorkStarted)
                {
                    _backgroundWork.Stop();
                }
            }
            finally
            {
                _generation?.Dispose();
                _generation = null;
                IsGenerating = false;
            }
        }
    }

    private async Task<Conversation> EnsureConversationAsync(string firstMessage, string modelId)
    {
        if (_conversation is not null)
        {
            if (_conversation.ModelId != modelId)
            {
                await _conversations.SetModelAsync(_conversation.Id, modelId);
                _conversation = _conversation with { ModelId = modelId };
            }

            return _conversation;
        }

        return await CreateConversationAsync(firstMessage, modelId);
    }

    private async Task<Conversation> CreateConversationAsync(string firstMessage, string? modelId)
    {
        var now = DbTime.Now();
        var created = new Conversation(
            Guid.NewGuid().ToString("N"),
            ConversationTitle.FromFirstMessage(firstMessage),
            modelId,
            now,
            now);

        await _conversations.AddAsync(created);
        _conversation = created;
        Title = created.Title;
        SyncCurrentConversation();
        return created;
    }

    private async Task StreamReplyAsync(
        Conversation conversation,
        ChatRequest request,
        string question,
        bool useDocuments,
        string modelId,
        string modelName,
        CancellationToken token)
    {
        var bubble = MessageItemViewModel.CreatePending();
        Messages.Add(bubble);
        RequestScroll();

        var reply = new StringBuilder();
        var watch = Stopwatch.StartNew();
        TimeSpan? firstText = null;
        var status = DBValues.MessageStatus.Complete;
        string? error = null;
        string? retrievalNote = null;
        string? memoryNote = request.MemoryFactCount == 0
            ? null
            : $"Memory in the prompt: {request.MemoryFactCount} fact(s).";
        string? sourcesText = null;
        var sendTurns = request.Turns;

        try
        {
            if (useDocuments)
            {
                // Find passages that match the question and put them in front of it (for this one question only).
                var (prompt, note) = await SearchDocumentsAsync(question, token);
                retrievalNote = note;
                ResponseInfoText = note;
                if (prompt is not null)
                {
                    // A document question is answered on its own: earlier messages are not sent. Reading them again would add
                    // many seconds (the phone reads about 6 tokens per second) and the excerpts already carry what is needed.
                    sendTurns = [new ChatTurn(DBValues.MessageRole.User, prompt.UserTurn)];
                    sourcesText = RagPromptBuilder.FormatSources(prompt.UsedPassages);
                }

                watch.Restart();   // "first text after" should not include the document search
            }

            var earlierTurnCount = Math.Max(0, sendTurns.Count - 1);
            var historyNote =
                $"Sent {earlierTurnCount} earlier turn(s). History cleared by marker: {(request.HistoryClearedByMarker ? "yes" : "no")}.";
            Debug.WriteLine($"Chat request: {sendTurns.Count} turn(s); {earlierTurnCount} earlier turn(s); history cleared by marker: {request.HistoryClearedByMarker}.");
            Debug.WriteLine($"Chat system prompt:\n{request.SystemPrompt}");

            ResponseInfoText = string.Join("\n", new[] { retrievalNote, memoryNote, historyNote }.Where(line => line is not null));

            var options = new GenerationOptions(
                MaxTokens: MaxReplyTokens,
                SystemPrompt: request.SystemPrompt);

            _backgroundWork.UpdateProgress(0, 0, "Generating your reply...");
            await foreach (var piece in _inference.GenerateAsync(sendTurns, options, token))
            {
                firstText ??= watch.Elapsed;
                reply.Append(piece);
                bubble.Text = reply.ToString();
                RequestScroll();
            }

            if (string.IsNullOrWhiteSpace(reply.ToString()))
            {
                status = DBValues.MessageStatus.Error;
                error = "The model did not produce any text. Please try again.";
            }
        }
        catch (OperationCanceledException)
        {
            status = DBValues.MessageStatus.Cancelled;
        }
        catch (InferenceException ex)
        {
            status = DBValues.MessageStatus.Error;
            error = ex.Message;
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            status = DBValues.MessageStatus.Error;
            error = "The reply failed unexpectedly.";
        }

        watch.Stop();
        var replyText = reply.ToString();

        // A stopped reply with no text at all leaves nothing worth keeping.
        if (status == DBValues.MessageStatus.Cancelled && string.IsNullOrWhiteSpace(replyText))
        {
            Messages.Remove(bubble);
            return;
        }

        try
        {
            // CancellationToken.None: the reply must be saved even if generation was cancelled.
            var saved = await _messages.AddAsync(
                new NewMessage(
                    conversation.Id,
                    DBValues.MessageRole.Assistant,
                    replyText,
                    status,
                    ModelId: modelId,
                    ModelNameSnapshot: modelName,
                    ErrorMessage: error),
                CancellationToken.None);

            bubble.Apply(saved);
            if (sourcesText is not null && !string.IsNullOrWhiteSpace(replyText))
            {
                bubble.SourcesText = sourcesText;
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            bubble.IsStreaming = false;
            ErrorText = "The reply could not be saved to the database.";
        }

        if (firstText is not null)
        {
            var seconds = firstText.Value.TotalSeconds;
            bubble.Meta = $"{modelName} · first text after {seconds:0.0} s";
            var earlierTurnCount = Math.Max(0, sendTurns.Count - 1);
            var historyNote =
                $"Sent {earlierTurnCount} earlier turn(s). History cleared by marker: {(request.HistoryClearedByMarker ? "yes" : "no")}.";
            var generationNote =
                $"First text after {seconds:0.0} s. Memory {(_inference.LastRequestContinuedSession ? "continued" : "started fresh")} " +
                $"({_inference.TokensInSession} tokens).";
            ResponseInfoText = string.Join("\n", new[] { retrievalNote, memoryNote, historyNote, generationNote }.Where(line => line is not null));
        }

        RequestScroll();
    }

    /// <summary>
    /// Looks for passages in the indexed documents that match the question.
    /// Never throws (except when cancelled): if the search fails, the question is simply answered without documents.
    /// The note explains what happened, including the scores, so the threshold can be tuned.
    /// </summary>
    private async Task<(RagPrompt? Prompt, string Note)> SearchDocumentsAsync(string question, CancellationToken token)
    {
        IsSearching = true;
        var watch = Stopwatch.StartNew();
        try
        {
            var passages = await _retriever.RetrieveAsync(question, new RetrievalOptions(TopK: MaxPassages), token);
            var seconds = watch.Elapsed.TotalSeconds;

            if (passages.Count == 0)
            {
                return (null, $"Document search ({seconds:0.0} s): no indexed passages found.");
            }

            var relevant = passages.Where(passage => passage.Score >= MinPassageScore).ToList();
            var prompt = relevant.Count == 0 ? null : RagPromptBuilder.Build(question, relevant);
            if (prompt is null)
            {
                return (null, $"Document search ({seconds:0.0} s): nothing relevant (best score {passages[0].Score:0.00}, needs {MinPassageScore:0.00}).");
            }

            var scores = string.Join(", ", prompt.UsedPassages.Select(passage => passage.Score.ToString("0.00")));
            return (prompt, $"Document search ({seconds:0.0} s): {prompt.UsedPassages.Count} passage(s), scores {scores}.");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (EmbeddingUnavailableException ex)
        {
            return (null, "Document search is not available: " + ex.Message);
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            return (null, "Document search failed: " + ex.Message);
        }
        finally
        {
            IsSearching = false;
        }
    }

    // ----- Memory -----

    private void SyncCurrentConversation() => _currentConversation.Set(_conversation?.Id, _conversation?.Title);

    [RelayCommand]
    private Task OpenMemoryAsync() => _navigation.GoToAsync(Routes.Memory);

    private async Task RefreshMemoryStatusAsync()
    {
        try
        {
            var enabled = (await _memory.ListAsync(_conversation?.Id)).Count(entry => entry.IsEnabled);
            MemoryStatusText = !MemoryEnabled
                ? (enabled > 0 ? "Memory is switched off." : string.Empty)
                : enabled switch
                {
                    0 => string.Empty,
                    1 => "Memory: 1 fact in use.",
                    _ => $"Memory: {enabled} facts in use.",
                };
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            MemoryStatusText = string.Empty;
        }
    }

    /// <summary>
    /// "Remember that ...", "Remember for this chat: ..." and "Forget that ...": the app answers itself, instantly.
    /// Both messages are saved in the conversation like any other message.
    /// </summary>
    private async Task HandleMemoryCommandAsync(string text, MemoryCommand command)
    {
        IsGenerating = true;   // blocks a second send and switching conversations while this runs
        try
        {
            ErrorText = null;
            var conversation = _conversation ?? await CreateConversationAsync(text, SelectedModelId);

            var userMessage = await _messages.AddAsync(new NewMessage(conversation.Id, DBValues.MessageRole.User, text));
            Messages.Add(new MessageItemViewModel(userMessage));
            InputText = string.Empty;
            RequestScroll();

            string reply;
            var replySource = ChatHistoryBuilder.MemoryReplySource;
            if (!MemoryEnabled)
            {
                reply = MemoryCommandHandler.MemoryOff;
            }
            else if (command.Kind == MemoryCommandKind.Remember)
            {
                reply = await _commands.RememberAsync(command, conversation.Id);
            }
            else
            {
                var matches = await _commands.FindToForgetAsync(command, conversation.Id);
                if (matches.Count == 0)
                {
                    reply = MemoryCommandHandler.NothingToForget;
                }
                else
                {
                    var confirmed = await _dialogs.ConfirmAsync(
                        "Forget this?", MemoryCommandHandler.DescribeForConfirmation(matches), "Forget", "Keep");
                    reply = confirmed ? await _commands.ForgetAsync(matches) : MemoryCommandHandler.Kept;

                    // After a real deletion the model must not see the earlier messages any more, or it would keep
                    // repeating the forgotten fact from its own earlier answers.
                    if (confirmed && reply != MemoryCommandHandler.NothingToForget)
                    {
                        replySource = ChatHistoryBuilder.MemoryForgetSource;
                    }
                }
            }

            var saved = await _messages.AddAsync(
                new NewMessage(
                    conversation.Id,
                    DBValues.MessageRole.Assistant,
                    reply,
                    DBValues.MessageStatus.Complete,
                    ModelNameSnapshot: replySource));
            Messages.Add(new MessageItemViewModel(saved));
            RequestScroll();

            await RefreshHistoryAsync();
            await RefreshMemoryStatusAsync();
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            ErrorText = "Something went wrong while handling that memory request.";
        }
        finally
        {
            IsGenerating = false;
        }
    }

    [RelayCommand]
    private void Stop()
    {
        try
        {
            _generation?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // The reply had just finished.
        }
    }

    [RelayCommand]
    private void DismissError() => ErrorText = null;

    [RelayCommand]
    private Task OpenModelsAsync() => _navigation.GoToAsync(Routes.Models);

    // ----- Conversations -----

    [RelayCommand]
    private async Task NewChatAsync()
    {
        if (IsGenerating)
        {
            IsHistoryOpen = false;
            ErrorText = "Wait for the reply to finish, or tap Stop, before starting a new chat.";
            return;
        }

        ShowNewChat();
        IsHistoryOpen = false;
        await RefreshHistoryAsync();
    }

    private void ShowNewChat()
    {
        _conversation = null;
        Messages.Clear();
        Title = NewChatTitle;
        SyncCurrentConversation();
        ErrorText = null;
        ResponseInfoText = null;
        SelectedModelName = _defaultModelName;
        MarkCurrent();
    }

    private async Task OpenConversationAsync(Conversation conversation)
    {
        var stored = await _messages.ListByConversationAsync(conversation.Id);

        _conversation = conversation;
        Title = conversation.Title;
        SyncCurrentConversation();
        ErrorText = null;
        ResponseInfoText = null;

        Messages.Clear();
        foreach (var message in stored.Where(m => m.Role != DBValues.MessageRole.System))
        {
            Messages.Add(new MessageItemViewModel(message));
        }

        SelectModelFor(conversation.ModelId);
        MarkCurrent();
        RequestScroll();
    }

    private async Task OpenFromHistoryAsync(ConversationItemViewModel item)
    {
        if (IsGenerating)
        {
            IsHistoryOpen = false;
            ErrorText = "Wait for the reply to finish, or tap Stop, before switching conversations.";
            return;
        }

        try
        {
            var conversation = await _conversations.GetByIdAsync(item.Id);
            if (conversation is null)
            {
                await RefreshHistoryAsync();
                return;
            }

            await OpenConversationAsync(conversation);
            IsHistoryOpen = false;
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            ErrorText = "Could not open that conversation.";
        }
    }

    private async Task RenameAsync(ConversationItemViewModel item)
    {
        try
        {
            var answer = await _prompts.AskTextAsync(
                "Rename conversation", "Enter a new name.", "Save", "Cancel", item.Title, ConversationTitle.RenameMaxLength);
            if (answer is null)
            {
                return;
            }

            var title = ConversationTitle.Normalize(answer);
            if (title is null)
            {
                ErrorText = "A conversation needs a name.";
                IsHistoryOpen = false;
                return;
            }

            await _conversations.RenameAsync(item.Id, title);

            if (_conversation is not null && _conversation.Id == item.Id)
            {
                _conversation = _conversation with { Title = title };
                Title = title;
                SyncCurrentConversation();
            }

            await RefreshHistoryAsync();
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            ErrorText = "Could not rename the conversation.";
        }
    }

    private async Task DeleteAsync(ConversationItemViewModel item)
    {
        if (IsGenerating && _conversation is not null && _conversation.Id == item.Id)
        {
            IsHistoryOpen = false;
            ErrorText = "Tap Stop before deleting the conversation that is being answered.";
            return;
        }

        try
        {
            var confirmed = await _dialogs.ConfirmAsync(
                "Delete conversation?",
                $"\"{item.Title}\" and all its messages will be permanently deleted from this phone.",
                "Delete",
                "Cancel");
            if (!confirmed)
            {
                return;
            }

            await _conversations.DeleteAsync(item.Id);

            if (_conversation is not null && _conversation.Id == item.Id)
            {
                ShowNewChat();
            }

            await RefreshHistoryAsync();
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            ErrorText = "Could not delete the conversation.";
        }
    }

    [RelayCommand]
    private async Task ToggleHistoryAsync()
    {
        IsHistoryOpen = !IsHistoryOpen;
        if (IsHistoryOpen)
        {
            try
            {
                await RefreshHistoryAsync();
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
                ErrorText = "Could not load your conversations.";
            }
        }
    }

    [RelayCommand]
    private void CloseHistory() => IsHistoryOpen = false;

    private async Task<IReadOnlyList<Conversation>> RefreshHistoryAsync()
    {
        var all = await _conversations.ListAsync();

        History.Clear();
        foreach (var conversation in all)
        {
            History.Add(new ConversationItemViewModel(
                conversation,
                _conversation is not null && conversation.Id == _conversation.Id,
                OpenFromHistoryAsync,
                RenameAsync,
                DeleteAsync));
        }

        return all;
    }

    private void MarkCurrent()
    {
        foreach (var item in History)
        {
            item.IsCurrent = _conversation is not null && item.Id == _conversation.Id;
        }
    }

    private void RequestScroll() => ScrollToEndRequested?.Invoke(this, EventArgs.Empty);
}
