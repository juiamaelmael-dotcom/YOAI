using LLama;
using LLama.Common;
using LLama.Extensions;
using OfflineAIAssistant.Services.Rag;

namespace OfflineAIAssistant.Services.Inference;

/// <summary>
/// Loads an embedding model through LLamaSharp. Together with LlamaSharpBackend, this is the only code that touches LLamaSharp.
/// (LlamaSharpBackend also sets up the native library log in its static constructor, which runs before any native call.)
/// </summary>
public sealed class LlamaSharpEmbeddingBackend : IEmbeddingBackend
{
    // Makes sure the chat backend's static setup (native log) has run before the first native call from here.
    private static readonly Type NativeSetup = typeof(LlamaSharpBackend);

    public async Task<ILoadedEmbeddingModel> LoadAsync(string modelPath, int contextSize, CancellationToken cancellationToken)
    {
        _ = NativeSetup;

        try
        {
            // An embedding model reads the whole text in one step, so the batch sizes must be as large as the context.
            // LLamaEmbedder requires BatchSize and UBatchSize to be equal.
            var parameters = new ModelParams(modelPath)
            {
                ContextSize = (uint)contextSize,
                BatchSize = (uint)contextSize,
                UBatchSize = (uint)contextSize,
                GpuLayerCount = 0,
                Embeddings = true,
            };

            var weights = await Task.Run(() => LLamaWeights.LoadFromFile(parameters), cancellationToken);

            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                return new LlamaSharpEmbeddingModel(weights, new LLamaEmbedder(weights, parameters));
            }
            catch
            {
                weights.Dispose();
                throw;
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or TypeInitializationException)
        {
            throw new InferenceException("The AI engine could not start on this phone.", ex);
        }
        catch (Exception ex)
        {
            throw new InferenceException($"Could not load the search model: {ex.Message}", ex);
        }
    }
}

internal sealed class LlamaSharpEmbeddingModel : ILoadedEmbeddingModel
{
    private readonly LLamaWeights _weights;
    private readonly LLamaEmbedder _embedder;

    public LlamaSharpEmbeddingModel(LLamaWeights weights, LLamaEmbedder embedder)
    {
        _weights = weights;
        _embedder = embedder;
    }

    public async Task<float[]> EmbedAsync(string text, CancellationToken cancellationToken)
    {
        IReadOnlyList<float[]> vectors;
        try
        {
            vectors = await _embedder.GetEmbeddings(text, cancellationToken);
        }
        catch (ArgumentException ex) when (ex.Message.Contains("longer than the context window", StringComparison.OrdinalIgnoreCase))
        {
            throw new EmbeddingInputTooLongException("The text is longer than the embedding model can read at once.", ex);
        }

        return vectors.Count switch
        {
            0 => throw new InvalidOperationException("The embedding model returned no vector."),
            1 => vectors[0],
            _ => Average(vectors),   // a model without pooling returns one vector per token: use their average
        };
    }

    public void Dispose()
    {
        _embedder.Dispose();
        _weights.Dispose();
    }

    private static float[] Average(IReadOnlyList<float[]> vectors)
    {
        var result = new float[vectors[0].Length];
        foreach (var vector in vectors)
        {
            for (var i = 0; i < result.Length; i++)
            {
                result[i] += vector[i];
            }
        }

        for (var i = 0; i < result.Length; i++)
        {
            result[i] /= vectors.Count;
        }

        return result;
    }
}
