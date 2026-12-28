using System.Runtime.CompilerServices;
using System.Text;
using OfflineAIAssistant.Helpers;
using OfflineAIAssistant.Models;
using OfflineAIAssistant.Services.Device;
using OfflineAIAssistant.Services.ModelManagement;

namespace OfflineAIAssistant.Services.Inference;

public sealed class InferenceService : IInferenceService
{
    private readonly IModelManager _models;
    private readonly IDeviceCapabilityManager _device;
    private readonly IInferenceBackend _backend;
    private readonly ModelStorageOptions _storage;

    private readonly SemaphoreSlim _gate = new(1, 1);

    private ILoadedModel? _loaded;
    private ModelLoadOptions? _loadedOptions;
    private PromptFormat _format = PromptFormat.ChatMl;
    private CancellationTokenSource? _activeGeneration;
    private volatile InferenceState _state = InferenceState.Unloaded;

    private List<ChatTurn>? _sessionTurns;
    private PromptFormat _sessionFormat;
    private string? _sessionSystemPrompt;

    public InferenceService(
        IModelManager models,
        IDeviceCapabilityManager device,
        IInferenceBackend backend,
        ModelStorageOptions storage)
    {
        _models = models;
        _device = device;
        _backend = backend;
        _storage = storage;
    }

    public event EventHandler? StateChanged;

    public InferenceState State => _state;
    public string? LoadedModelId { get; private set; }
    public string Diagnostics => _backend.Diagnostics;
    public bool LastRequestContinuedSession { get; private set; }
    public int TokensInSession => _loaded?.TokensInSession ?? 0;

    public async Task LoadAsync(
        string modelId,
        ModelLoadOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        options ??= new ModelLoadOptions();

        CancelActiveGeneration();
        await _gate.WaitAsync(cancellationToken);

        try
        {
            if (_loaded is not null && LoadedModelId == modelId && _loadedOptions == options)
            {
                return;
            }

            UnloadCore();
            SetState(InferenceState.Loading);

            var managed = await _models.GetAsync(modelId, cancellationToken);
            if (managed is null)
            {
                throw new ModelNotLoadableException(["That model is not installed."], []);
            }

            var report = await _device.EvaluateAsync();
            var decision = ModelLoadGate.Evaluate(managed, report);
            var blocking = decision.BlockingReasons.ToList();

            if (report.Info.AvailableRamBytes is long freeRam && freeRam < managed.Model.SizeBytes)
            {
                blocking.Add(
                    $"Not enough free memory to load this model: {ByteSizeFormatter.Format(freeRam)} is free, " +
                    $"but the model file alone is {ByteSizeFormatter.Format(managed.Model.SizeBytes)}. Close other apps and try again.");
            }

            if (blocking.Count > 0)
            {
                throw new ModelNotLoadableException(blocking, decision.Warnings);
            }

            var path = Path.Combine(_storage.RootDirectory, managed.Model.RelativePath);

            try
            {
                _loaded = await _backend.LoadAsync(path, options, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (InferenceException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new InferenceException($"Could not load the model: {ex.Message}", ex);
            }

            _loadedOptions = options;
            LoadedModelId = modelId;
            _format = ModelCatalog.FindById(managed.Model.Name)?.PromptFormat ?? PromptFormat.ChatMl;
            SetState(InferenceState.Ready);
        }
        catch
        {
            if (_loaded is null)
            {
                SetState(InferenceState.Unloaded);
            }

            throw;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task UnloadAsync(CancellationToken cancellationToken = default)
    {
        CancelActiveGeneration();
        await _gate.WaitAsync(cancellationToken);

        try
        {
            UnloadCore();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async IAsyncEnumerable<string> GenerateAsync(
        IReadOnlyList<ChatTurn> conversation,
        GenerationOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(conversation);
        options ??= new GenerationOptions();

        if (!await _gate.WaitAsync(0, cancellationToken))
        {
            throw new InvalidOperationException("The AI is busy with another request.");
        }

        CancellationTokenSource? linked = null;
        var backendCalled = false;
        var completed = false;

        try
        {
            if (_loaded is null || _loadedOptions is null)
            {
                throw new InvalidOperationException("No model is loaded.");
            }

            linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _activeGeneration = linked;
            SetState(InferenceState.Generating);

            var format = options.FormatOverride ?? _format;
            var trimmed = ConversationTrimmer.Trim(
                conversation, _loadedOptions.ContextSize, options.MaxTokens, options.SystemPrompt);

            var startNew = !TryContinueSession(trimmed, format, options, out var text);
            if (startNew)
            {
                text = ChatPromptFormatter.Format(trimmed, format, options.SystemPrompt);
            }

            LastRequestContinuedSession = !startNew;

            var backendOptions = options with { StopSequences = ChatPromptFormatter.StopSequences };
            var filter = new StreamingTextFilter();
            var reply = new StringBuilder();

            backendCalled = true;
            await foreach (var piece in _loaded.GenerateAsync(text, startNew, backendOptions, linked.Token).WithCancellation(linked.Token))
            {
                var visible = options.FilterOutput ? filter.Push(piece) : piece;
                if (visible.Length > 0)
                {
                    reply.Append(visible);
                    yield return visible;
                }
            }

            var tail = options.FilterOutput ? filter.Flush() : string.Empty;
            if (tail.Length > 0)
            {
                reply.Append(tail);
                yield return tail;
            }

            linked.Token.ThrowIfCancellationRequested();

            if (options.FilterOutput && reply.Length > 0)
            {
                _sessionTurns = trimmed.Append(new ChatTurn(DBValues.MessageRole.Assistant, reply.ToString())).ToList();
                _sessionFormat = format;
                _sessionSystemPrompt = options.SystemPrompt;
            }
            else
            {
                ForgetSession();
            }

            completed = true;
        }
        finally
        {
            _activeGeneration = null;
            linked?.Dispose();

            if (backendCalled && !completed)
            {
                ForgetSession();
            }

            if (_loaded is not null)
            {
                SetState(InferenceState.Ready);
            }

            _gate.Release();
        }
    }

    public async Task OnMemoryPressureAsync(MemoryPressure pressure)
    {
        try
        {
            if (pressure == MemoryPressure.MemoryLow)
            {
                CancelActiveGeneration();
                await UnloadAsync();
            }
        }
        catch (Exception)
        {
        }
    }

    private bool TryContinueSession(
        IReadOnlyList<ChatTurn> trimmed,
        PromptFormat format,
        GenerationOptions options,
        out string continuation)
    {
        continuation = string.Empty;

        if (_sessionTurns is null || _loaded is null || _loadedOptions is null)
        {
            return false;
        }

        if (_sessionFormat != format || _sessionSystemPrompt != options.SystemPrompt)
        {
            return false;
        }

        if (trimmed.Count != _sessionTurns.Count + 1)
        {
            return false;
        }

        var newest = trimmed[^1];
        if (newest.Role != DBValues.MessageRole.User)
        {
            return false;
        }

        for (var i = 0; i < _sessionTurns.Count; i++)
        {
            if (trimmed[i] != _sessionTurns[i])
            {
                return false;
            }
        }

        var text = ChatPromptFormatter.FormatContinuation(newest, format);
        var needed = text.Length / ConversationTrimmer.CharsPerTokenEstimate
                     + options.MaxTokens
                     + ConversationTrimmer.SafetyTokens;
        if (_loaded.TokensInSession + needed > _loadedOptions.ContextSize)
        {
            return false;
        }

        continuation = text;
        return true;
    }

    private void ForgetSession()
    {
        _sessionTurns = null;
        _loaded?.ResetSession();
    }

    private void CancelActiveGeneration()
    {
        var generation = _activeGeneration;

        try
        {
            generation?.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }
    }

    private void UnloadCore()
    {
        var loaded = _loaded;
        _loaded = null;
        _loadedOptions = null;
        LoadedModelId = null;
        _sessionTurns = null;

        loaded?.Dispose();
        SetState(InferenceState.Unloaded);
    }

    private void SetState(InferenceState state)
    {
        if (_state == state)
        {
            return;
        }

        _state = state;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }
}
