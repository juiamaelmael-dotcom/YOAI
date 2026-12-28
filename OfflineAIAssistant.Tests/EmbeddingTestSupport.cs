using OfflineAIAssistant.Models;
using OfflineAIAssistant.Services.Inference;
using OfflineAIAssistant.Services.ModelManagement;
using OfflineAIAssistant.Services.Rag;

namespace OfflineAIAssistant.Tests;

/// <summary>A stand-in for the native embedding library that records what it was asked to do.</summary>
internal sealed class FakeEmbeddingBackend : IEmbeddingBackend
{
    public List<string> LoadedPaths { get; } = [];
    public List<FakeLoadedEmbeddingModel> Models { get; } = [];
    public int LoadCalls => LoadedPaths.Count;
    public Exception? FailWith { get; set; }
    public Exception? EmbedFailure { get; set; }
    public Func<int, CancellationToken, Task>? AfterEmbedAsync { get; set; }

    /// <summary>Texts longer than this many characters (prefix included) are reported as "too long".</summary>
    public int MaxChars { get; set; } = int.MaxValue;

    public Task<ILoadedEmbeddingModel> LoadAsync(string modelPath, int contextSize, CancellationToken cancellationToken)
    {
        LoadedPaths.Add(modelPath);
        if (FailWith is not null)
        {
            throw FailWith;
        }

        var model = new FakeLoadedEmbeddingModel(MaxChars)
        {
            FailWith = EmbedFailure,
            AfterEmbedAsync = AfterEmbedAsync,
        };
        Models.Add(model);
        return Task.FromResult<ILoadedEmbeddingModel>(model);
    }
}

internal sealed class FakeLoadedEmbeddingModel : ILoadedEmbeddingModel
{
    private readonly int _maxChars;
    private int _running;
    private int _embedCount;
    private readonly TaskCompletionSource _disposedCompletion = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public FakeLoadedEmbeddingModel(int maxChars)
    {
        _maxChars = maxChars;
    }

    public List<string> Texts { get; } = [];
    public bool Disposed { get; private set; }
    public int MaxConcurrent { get; private set; }
    public Exception? FailWith { get; set; }
    public Func<int, CancellationToken, Task>? AfterEmbedAsync { get; set; }
    public Task DisposedTask => _disposedCompletion.Task;

    public async Task<float[]> EmbedAsync(string text, CancellationToken cancellationToken)
    {
        MaxConcurrent = Math.Max(MaxConcurrent, Interlocked.Increment(ref _running));
        try
        {
            Texts.Add(text);
            var count = Interlocked.Increment(ref _embedCount);
            if (AfterEmbedAsync is not null)
            {
                await AfterEmbedAsync(count, cancellationToken);
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (FailWith is not null)
            {
                throw FailWith;
            }

            if (text.Length > _maxChars)
            {
                throw new EmbeddingInputTooLongException("too long");
            }

            return HashingEmbeddingService.Embed(text);
        }
        finally
        {
            Interlocked.Decrement(ref _running);
        }
    }

    public void Dispose()
    {
        Disposed = true;
        _disposedCompletion.TrySetResult();
    }
}

/// <summary>A model manager that only knows the models it is given.</summary>
internal sealed class FakeModelManager : IModelManager
{
    public List<ManagedModel> Models { get; } = [];
    public List<string> BlockingReasons { get; } = [];

    public static ManagedModel Embedding(
        string id,
        string name = "nomic-embed-text-v1.5-q8_0",
        bool isDefault = false,
        bool ready = true,
        string type = DBValues.ModelType.Embedding) =>
        new(
            new InstalledModel(
                id, "lic", name, "Model " + id, type, DBValues.ModelFormat.Gguf, "Q8_0", null, null,
                id + ".gguf", "models/" + id + ".gguf", 1000, 1000, "abc", null,
                ready ? DBValues.ModelStatus.Installed : DBValues.ModelStatus.Failed,
                isDefault, null, null, new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero)),
            null,
            ready ? ModelFileState.Present : ModelFileState.Missing,
            ready ? 1000 : 0,
            0);

    public Task<IReadOnlyList<ManagedModel>> ListAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ManagedModel>>(Models.ToList());

    public Task<ManagedModel?> GetAsync(string id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Models.FirstOrDefault(model => model.Model.Id == id));

    public Task<LoadDecision> CheckBeforeLoadAsync(string id, CancellationToken cancellationToken = default) =>
        Task.FromResult(new LoadDecision(BlockingReasons.Count == 0, BlockingReasons.ToList(), []));

    public Task<ManagedModel?> GetDefaultAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<bool> SetDefaultAsync(string id, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<IntegrityResult> VerifyIntegrityAsync(string id, IProgress<double>? progress = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task RemoveAsync(string id, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<StorageSummary> GetStorageSummaryAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<IReadOnlyList<OrphanFile>> FindOrphansAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<long> DeleteOrphansAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
}
