using OfflineAIAssistant.Models;
using OfflineAIAssistant.Services.ModelManagement;

namespace OfflineAIAssistant.Services.Rag;

/// <summary>
/// Finds the installed embedding model, runs the same safety checks as for the chat model, loads it on demand,
/// keeps it loaded while it is being used, and frees its memory after a short idle time.
/// Only one text is embedded at a time.
/// </summary>
public sealed class EmbeddingService : IEmbeddingService
{
    /// <summary>How many times a text that is too long is shortened before giving up.</summary>
    private const int MaxShortenAttempts = 4;

    private static readonly TimeSpan DefaultIdleUnload = TimeSpan.FromSeconds(60);

    private readonly IModelManager _models;
    private readonly IEmbeddingBackend _backend;
    private readonly ModelStorageOptions _storage;
    private readonly TimeSpan _idleUnload;
    private readonly TimeProvider _timeProvider;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private ILoadedEmbeddingModel? _loaded;
    private string? _loadedModelId;
    private EmbeddingProfile _profile = EmbeddingProfiles.Default;
    private CancellationTokenSource? _idleTimer;

    public EmbeddingService(
        IModelManager models,
        IEmbeddingBackend backend,
        ModelStorageOptions storage,
        TimeSpan? idleUnload = null,
        TimeProvider? timeProvider = null)
    {
        _models = models;
        _backend = backend;
        _storage = storage;
        _idleUnload = idleUnload ?? DefaultIdleUnload;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public async Task<string?> FindModelIdAsync(CancellationToken cancellationToken = default) =>
        (await FindModelAsync(cancellationToken))?.Model.Id;

    public async Task<string> PrepareAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            return await EnsureLoadedAsync(cancellationToken);
        }
        finally
        {
            if (_loaded is not null)
            {
                ScheduleIdleUnload();
            }

            _gate.Release();
        }
    }

    public async Task<float[]> EmbedQueryAsync(string text, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(text);

        await _gate.WaitAsync(cancellationToken);
        try
        {
            await EnsureLoadedAsync(cancellationToken);
            return await EmbedWithPrefixAsync(_profile.QueryPrefix, text, cancellationToken);
        }
        finally
        {
            if (_loaded is not null)
            {
                ScheduleIdleUnload();
            }

            _gate.Release();
        }
    }

    public async Task<IReadOnlyList<float[]>> EmbedDocumentsAsync(
        IReadOnlyList<string> texts, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(texts);

        await _gate.WaitAsync(cancellationToken);
        try
        {
            await EnsureLoadedAsync(cancellationToken);

            var vectors = new List<float[]>(texts.Count);
            foreach (var text in texts)
            {
                cancellationToken.ThrowIfCancellationRequested();
                vectors.Add(await EmbedWithPrefixAsync(_profile.DocumentPrefix, text, cancellationToken));
            }

            return vectors;
        }
        finally
        {
            if (_loaded is not null)
            {
                ScheduleIdleUnload();
            }

            _gate.Release();
        }
    }

    public async Task UnloadAsync(CancellationToken cancellationToken = default)
    {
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

    // ----- Everything below runs while the gate is held -----

    private async Task<ManagedModel?> FindModelAsync(CancellationToken cancellationToken)
    {
        var ready = (await _models.ListAsync(cancellationToken))
            .Where(model => model.IsReady && model.Model.ModelType == DBValues.ModelType.Embedding)
            .ToList();

        return ready.FirstOrDefault(model => model.Model.IsDefault) ?? ready.FirstOrDefault();
    }

    private async Task<string> EnsureLoadedAsync(CancellationToken cancellationToken)
    {
        var managed = await FindModelAsync(cancellationToken)
                      ?? throw new EmbeddingUnavailableException(
                          "Document search needs the search model. Download it on the Models tab first.");

        var modelId = managed.Model.Id;
        if (_loaded is not null && _loadedModelId == modelId)
        {
            return modelId;
        }

        UnloadCore();

        var decision = await _models.CheckBeforeLoadAsync(modelId, cancellationToken);
        if (decision.BlockingReasons.Count > 0)
        {
            throw new EmbeddingUnavailableException(
                "The search model cannot be used: " + string.Join(" ", decision.BlockingReasons));
        }

        var profile = EmbeddingProfiles.For(managed.Model.Name);
        var path = Path.Combine(_storage.RootDirectory, managed.Model.RelativePath);

        try
        {
            _loaded = await _backend.LoadAsync(path, profile.ContextSize, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new EmbeddingUnavailableException($"The search model could not be loaded: {ex.Message}", ex);
        }

        _loadedModelId = modelId;
        _profile = profile;
        return modelId;
    }

    /// <summary>Embeds prefix + text. If the model says the text is too long, the text is shortened and tried again.</summary>
    private async Task<float[]> EmbedWithPrefixAsync(string prefix, string text, CancellationToken cancellationToken)
    {
        var current = text;

        for (var attempt = 0; attempt <= MaxShortenAttempts; attempt++)
        {
            try
            {
                return await _loaded!.EmbedAsync(prefix + current, cancellationToken);
            }
            catch (EmbeddingInputTooLongException) when (attempt < MaxShortenAttempts && current.Length > 20)
            {
                var keep = (int)(current.Length * 0.6);
                if (keep > 0 && char.IsHighSurrogate(current[keep - 1]))
                {
                    keep--;
                }

                current = current[..keep];
            }
            catch (EmbeddingInputTooLongException ex)
            {
                throw new InvalidOperationException("A piece of text is too long for the search model, even after shortening it.", ex);
            }
        }

        throw new InvalidOperationException("A piece of text is too long for the search model.");
    }

    private void UnloadCore()
    {
        CancelIdleTimer();
        _loaded?.Dispose();
        _loaded = null;
        _loadedModelId = null;
    }

    private void CancelIdleTimer()
    {
        _idleTimer?.Cancel();
        _idleTimer?.Dispose();
        _idleTimer = null;
    }

    private void ScheduleIdleUnload()
    {
        CancelIdleTimer();
        if (_idleUnload <= TimeSpan.Zero)
        {
            return;
        }

        var timer = new CancellationTokenSource();
        _idleTimer = timer;
        _ = UnloadAfterIdleAsync(timer);
    }

    private async Task UnloadAfterIdleAsync(CancellationTokenSource timer)
    {
        try
        {
            await Task.Delay(_idleUnload, _timeProvider, timer.Token);
            await _gate.WaitAsync();
            try
            {
                // Only unload if nothing has been used since this timer was started.
                if (ReferenceEquals(_idleTimer, timer))
                {
                    UnloadCore();
                }
            }
            finally
            {
                _gate.Release();
            }
        }
        catch (OperationCanceledException)
        {
            // Used again before the idle time ran out.
        }
        catch (ObjectDisposedException)
        {
            // The timer was replaced while waiting.
        }
    }
}
