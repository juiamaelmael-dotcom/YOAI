using System.Text;
using OfflineAIAssistant.Models;
using OfflineAIAssistant.Repositories;
using OfflineAIAssistant.Services.Documents;
using OfflineAIAssistant.Services.Rag;

namespace OfflineAIAssistant.Tests;

/// <summary>
/// A stand-in for the real embedding model. Every word is hashed to one position of a long vector,
/// so two texts that share words get similar vectors. Good enough to test retrieval without a real model.
/// </summary>
internal sealed class HashingEmbeddingService : IEmbeddingService
{
    public const int Dimensions = 1024;

    /// <summary>The model id this fake reports. Set to null to simulate "no embedding model installed".</summary>
    public string? ModelId { get; set; } = "embed1";

    public int PrepareCalls { get; private set; }
    public int QueryCalls { get; private set; }
    public int BatchCalls { get; private set; }
    public int DocumentsEmbedded { get; private set; }

    /// <summary>Called at the start of every document batch with the batch number (1, 2, 3...).</summary>
    public Action<int>? OnBatch { get; set; }
    public Action<int, int>? OnTextInBatch { get; set; }

    public Task<string?> FindModelIdAsync(CancellationToken cancellationToken = default) => Task.FromResult(ModelId);

    public Task<string> PrepareAsync(CancellationToken cancellationToken = default)
    {
        PrepareCalls++;
        return ModelId is null
            ? throw new EmbeddingUnavailableException("No embedding model is installed.")
            : Task.FromResult(ModelId);
    }

    public Task<float[]> EmbedQueryAsync(string text, CancellationToken cancellationToken = default)
    {
        QueryCalls++;
        return Task.FromResult(Embed(text));
    }

    public Task<IReadOnlyList<float[]>> EmbedDocumentsAsync(
        IReadOnlyList<string> texts, CancellationToken cancellationToken = default)
    {
        BatchCalls++;
        OnBatch?.Invoke(BatchCalls);

        var vectors = new List<float[]>(texts.Count);
        for (var i = 0; i < texts.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            vectors.Add(Embed(texts[i]));
            DocumentsEmbedded++;
            OnTextInBatch?.Invoke(BatchCalls, i + 1);
            cancellationToken.ThrowIfCancellationRequested();
        }

        return Task.FromResult<IReadOnlyList<float[]>>(vectors);
    }

    public Task UnloadAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public static float[] Embed(string text)
    {
        var vector = new float[Dimensions];
        var token = new StringBuilder();

        void Flush()
        {
            if (token.Length >= 2)
            {
                vector[(int)(Fnv(token.ToString()) % Dimensions)] += 1f;
            }

            token.Clear();
        }

        foreach (var c in text)
        {
            if (char.IsLetterOrDigit(c))
            {
                token.Append(char.ToLowerInvariant(c));
            }
            else
            {
                Flush();
            }
        }

        Flush();

        // A text without any word would give an all-zero vector, which cannot be searched.
        if (vector.All(value => value == 0f))
        {
            vector[0] = 1f;
        }

        return vector;
    }

    private static uint Fnv(string value)
    {
        var hash = 2166136261u;
        foreach (var c in value)
        {
            hash ^= c;
            hash *= 16777619u;
        }

        return hash;
    }
}

/// <summary>Everything the RAG tests need, wired together over a throw-away database and folder.</summary>
internal sealed class RagHarness : IDisposable
{
    public RagHarness()
    {
        Db = new TestDatabase();
        Dir = new TempDirectory();

        Db.InsertLicense("lic");
        Db.InsertModel("embed1", "lic", modelType: "embedding", isDefault: true);
        Db.InsertModel("embed2", "lic", modelType: "embedding");

        var options = new DocumentStorageOptions(Dir.FullPath);
        Documents = new DocumentRepository(Db.Factory);
        Chunks = new ChunkRepository(Db.Factory);
        Embedder = new HashingEmbeddingService();
        Importer = new DocumentImporter(
            Documents,
            options,
            new IDocumentTextExtractor[]
            {
                new PlainTextExtractor(DBValues.DocumentType.Txt),
                new PlainTextExtractor(DBValues.DocumentType.MarkDown),
                new PdfTextExtractor(),
            });
        Manager = new DocumentManager(Documents, options);
        Indexer = new DocumentIndexer(Chunks, Manager, Embedder);
        Retriever = new DocumentRetriever(Chunks, Embedder);
    }

    public TestDatabase Db { get; }
    public TempDirectory Dir { get; }
    public DocumentRepository Documents { get; }
    public ChunkRepository Chunks { get; }
    public HashingEmbeddingService Embedder { get; }
    public DocumentImporter Importer { get; }
    public DocumentManager Manager { get; }
    public DocumentIndexer Indexer { get; }
    public DocumentRetriever Retriever { get; }

    public Task<ImportedDocument> ImportTextAsync(string fileName, string text) =>
        Importer.ImportAsync(fileName, () => Task.FromResult<Stream>(new MemoryStream(Encoding.UTF8.GetBytes(text))));

    public Task<ImportedDocument> ImportPdfAsync(string fileName, params string[] pages) =>
        Importer.ImportAsync(fileName, () => Task.FromResult<Stream>(new MemoryStream(PdfTextExtractorTests.BuildPdf(pages))));

    public void Dispose()
    {
        Dir.Dispose();
        Db.Dispose();
    }
}

/// <summary>A progress reporter that runs immediately (the built-in Progress class delivers updates later).</summary>
internal sealed class SyncProgress<T> : IProgress<T>
{
    private readonly Action<T> _action;

    public SyncProgress(Action<T> action)
    {
        _action = action;
    }

    public void Report(T value) => _action(value);
}
