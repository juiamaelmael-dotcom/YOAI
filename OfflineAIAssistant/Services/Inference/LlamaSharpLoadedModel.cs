using System.Runtime.CompilerServices;
using LLama;
using LLama.Common;
using LLama.Exceptions;
using LLama.Native;
using LLama.Sampling;
using OfflineAIAssistant.Models;

namespace OfflineAIAssistant.Services.Inference;

/// <summary>
/// A model plus (optionally) a conversation memory that survives between messages.
/// The memory is only ever added to, never edited, so a mismatch just means starting a new one.
/// </summary>
internal sealed class LlamaSharpLoadedModel : ILoadedModel
{
    private const int PromptChunkSize = 32;

    private readonly LLamaWeights _weights;
    private readonly ModelParams _parameters;
    private readonly LLamaBatch _batch = new();

    private LLamaContext? _context;
    private int _tokensInSession;

    public LlamaSharpLoadedModel(LLamaWeights weights, ModelParams parameters)
    {
        _weights = weights;
        _parameters = parameters;
    }

    public int TokensInSession => _tokensInSession;

    public void ResetSession()
    {
        _context?.Dispose();
        _context = null;
        _tokensInSession = 0;
        _batch.Clear();
    }

    public async IAsyncEnumerable<string> GenerateAsync(
        string text,
        bool startNewSession,
        GenerationOptions options,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await using var enumerator = GenerateCoreAsync(text, startNewSession, options, cancellationToken)
            .GetAsyncEnumerator(cancellationToken);

        while (true)
        {
            string piece;

            try
            {
                if (!await enumerator.MoveNextAsync())
                {
                    break;
                }

                piece = enumerator.Current;
            }
            catch (OperationCanceledException)
            {
                ResetSession();
                throw;
            }
            catch (Exception ex)
            {
                ResetSession();
                throw new InferenceException($"The AI engine stopped unexpectedly: {ex.Message}", ex);
            }

            yield return piece;
        }
    }

    private async IAsyncEnumerable<string> GenerateCoreAsync(
        string text,
        bool startNewSession,
        GenerationOptions options,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (startNewSession || _context is null)
        {
            ResetSession();
            _context = _weights.CreateContext(_parameters);
        }

        var context = _context;
        var inferenceParams = new InferenceParams
        {
            MaxTokens = options.MaxTokens,
            AntiPrompts = options.StopSequences ?? Array.Empty<string>(),
            SamplingPipeline = new DefaultSamplingPipeline()
        };

        var sampler = inferenceParams.SamplingPipeline;
        sampler.Reset();

        var decoder = new StreamingTokenDecoder(context) { DecodeSpecialTokens = false };
        var antiprompts = new AntipromptProcessor(inferenceParams.AntiPrompts);
        var tokens = context.Tokenize(text, addBos: startNewSession, special: true).ToList();
        if (tokens.Count == 0)
        {
            yield break;
        }

        var contextSize = (int)context.ContextSize;
        if (_tokensInSession + tokens.Count + 1 >= contextSize)
        {
            throw new InferenceException("The conversation is too long for the model's memory.");
        }

        for (var offset = 0; offset < tokens.Count; offset += PromptChunkSize)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var chunk = tokens.GetRange(offset, Math.Min(PromptChunkSize, tokens.Count - offset));
            var (result, _, past) = await context.DecodeAsync(chunk, LLamaSeqId.Zero, _batch, _tokensInSession);
            if (result != DecodeResult.Ok)
            {
                throw new LLamaDecodeError(result);
            }

            _tokensInSession = past;
        }

        var maxTokens = inferenceParams.MaxTokens < 0 ? int.MaxValue : inferenceParams.MaxTokens;

        for (var i = 0; i < maxTokens && !cancellationToken.IsCancellationRequested; i++)
        {
            var id = sampler.Sample(context.NativeHandle, _batch.TokenCount - 1);
            if (id.IsEndOfGeneration(_weights.Vocab))
            {
                break;
            }

            decoder.Add(id);
            var decoded = decoder.Read();
            yield return decoded;

            if (antiprompts.Add(decoded))
            {
                break;
            }

            if (_tokensInSession + 1 >= contextSize)
            {
                break;
            }

            _batch.Clear();
            _batch.Add(id, _tokensInSession++, LLamaSeqId.Zero, true);

            var returnCode = await context.DecodeAsync(_batch, cancellationToken);
            if (returnCode != DecodeResult.Ok)
            {
                throw new LLamaDecodeError(returnCode);
            }
        }
    }

    public void Dispose()
    {
        ResetSession();
        _weights.Dispose();
    }
}
