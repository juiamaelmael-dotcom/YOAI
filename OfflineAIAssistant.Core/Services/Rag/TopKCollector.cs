namespace OfflineAIAssistant.Services.Rag;

/// <summary>Keeps only the k best-scoring items while a long list is scanned, so memory use stays small.</summary>
public sealed class TopKCollector<T>
{
    private readonly int _k;
    private readonly PriorityQueue<(T Item, float Score), float> _queue = new();

    public TopKCollector(int k)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(k, 1);
        _k = k;
    }

    public int Count => _queue.Count;

    public void Add(T item, float score)
    {
        if (_queue.Count < _k)
        {
            _queue.Enqueue((item, score), score);
        }
        else if (score > _queue.Peek().Score)
        {
            // The queue's top is the worst item kept so far. Replace it.
            _queue.EnqueueDequeue((item, score), score);
        }
    }

    /// <summary>The kept items, best first.</summary>
    public IReadOnlyList<(T Item, float Score)> ToSortedList() =>
        _queue.UnorderedItems.Select(entry => entry.Element).OrderByDescending(entry => entry.Score).ToList();
}
