using System.Text;
using LLama;
using LLama.Common;
using LLama.Native;
using OfflineAIAssistant.Models;

namespace OfflineAIAssistant.Services.Inference;

/// <summary>The only class that loads models through LLamaSharp (and therefore through the native library).</summary>
public sealed class LlamaSharpBackend : IInferenceBackend
{
    private const int MaxLogCharacters = 6000;

    private static readonly object LogLock = new();
    private static readonly StringBuilder NativeLog = new();

    static LlamaSharpBackend()
    {
        // Records which native library is loaded and any engine messages. Must run before the first native call.
        try
        {
            NativeLibraryConfig.All.WithLogCallback(delegate (LLamaLogLevel level, string message)
            {
                lock (LogLock)
                {
                    NativeLog.Append(level).Append(": ").Append(message);
                    if (NativeLog.Length > MaxLogCharacters * 2)
                    {
                        NativeLog.Remove(0, NativeLog.Length - MaxLogCharacters);
                    }
                }
            });
        }
        catch (Exception ex)
        {
            lock (LogLock)
            {
                NativeLog.AppendLine("Could not attach the native log: " + ex.Message);
            }
        }
    }

    public string Diagnostics
    {
        get
        {
            lock (LogLock)
            {
                var text = NativeLog.ToString();
                return text.Length <= MaxLogCharacters ? text : text[^MaxLogCharacters..];
            }
        }
    }

    public async Task<ILoadedModel> LoadAsync(string modelPath, ModelLoadOptions options, CancellationToken cancellationToken)
    {
        try
        {
            var parameters = new ModelParams(modelPath)
            {
                ContextSize = (uint)options.ContextSize,
                GpuLayerCount = 0,
                Threads = options.Threads,
                BatchThreads = options.Threads
            };

            // Loading blocks for a while, so it runs on a background thread.
            var weights = await Task.Run(() => LLamaWeights.LoadFromFile(parameters), cancellationToken);

            if (cancellationToken.IsCancellationRequested)
            {
                weights.Dispose();
                cancellationToken.ThrowIfCancellationRequested();
            }

            return new LlamaSharpLoadedModel(weights, parameters);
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
            throw new InferenceException($"Could not load the model: {ex.Message}", ex);
        }
    }

}
