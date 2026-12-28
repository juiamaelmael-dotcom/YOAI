namespace OfflineAIAssistant.Services.ModelManagement;

/// <summary>Reports progress immediately on the calling thread (Progress&lt;T&gt; posts to another thread).</summary>
internal sealed class InlineProgress<T> : IProgress<T>
{
    private readonly Action<T> _handler;

    public InlineProgress(Action<T> handler)
    {
        _handler = handler;
    }

    public void Report(T value) => _handler(value);
}
