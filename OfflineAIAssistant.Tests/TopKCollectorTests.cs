using OfflineAIAssistant.Services.Rag;
using Xunit;

namespace OfflineAIAssistant.Tests;

public class TopKCollectorTests
{
    [Fact]
    public void Keeps_only_the_best_items_sorted_best_first()
    {
        var collector = new TopKCollector<string>(3);
        foreach (var (name, score) in new[] { ("a", 0.1f), ("b", 0.9f), ("c", 0.5f), ("d", 0.7f), ("e", 0.3f) })
        {
            collector.Add(name, score);
        }

        var result = collector.ToSortedList();

        Assert.Equal(new[] { "b", "d", "c" }, result.Select(r => r.Item));
        Assert.Equal(new[] { 0.9f, 0.7f, 0.5f }, result.Select(r => r.Score));
    }

    [Fact]
    public void Returns_everything_when_fewer_than_k_items_were_added()
    {
        var collector = new TopKCollector<int>(10);
        collector.Add(1, 0.2f);
        collector.Add(2, 0.8f);

        Assert.Equal(new[] { 2, 1 }, collector.ToSortedList().Select(r => r.Item));
    }

    [Fact]
    public void A_worse_item_never_replaces_a_better_one()
    {
        var collector = new TopKCollector<string>(1);
        collector.Add("best", 1f);
        collector.Add("worse", 0.5f);

        Assert.Equal("best", Assert.Single(collector.ToSortedList()).Item);
    }

    [Fact]
    public void K_must_be_at_least_one()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new TopKCollector<int>(0));
    }
}
