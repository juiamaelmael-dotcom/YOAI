using Microsoft.Extensions.Time.Testing;
using OfflineAIAssistant.Models;
using OfflineAIAssistant.Services.ModelManagement;
using OfflineAIAssistant.Services.Rag;
using Xunit;

namespace OfflineAIAssistant.Tests;

public class EmbeddingServiceTests
{
    private static (EmbeddingService Service, FakeModelManager Models, FakeEmbeddingBackend Backend) Create(
        TimeSpan? idleUnload = null,
        TimeProvider? timeProvider = null)
    {
        var models = new FakeModelManager();
        var backend = new FakeEmbeddingBackend();
        var service = new EmbeddingService(
            models, backend, new ModelStorageOptions("root"), idleUnload ?? TimeSpan.Zero, timeProvider);
        return (service, models, backend);
    }

    [Fact]
    public async Task The_default_ready_embedding_model_is_found_and_other_models_are_ignored()
    {
        var (service, models, _) = Create();
        models.Models.Add(FakeModelManager.Embedding("chat1", type: DBValues.ModelType.Chat, isDefault: true));
        models.Models.Add(FakeModelManager.Embedding("broken", ready: false));
        models.Models.Add(FakeModelManager.Embedding("first"));
        models.Models.Add(FakeModelManager.Embedding("preferred", isDefault: true));

        Assert.Equal("preferred", await service.FindModelIdAsync());
    }

    [Fact]
    public async Task Without_a_default_the_first_ready_embedding_model_is_used()
    {
        var (service, models, _) = Create();
        models.Models.Add(FakeModelManager.Embedding("first"));
        models.Models.Add(FakeModelManager.Embedding("second"));

        Assert.Equal("first", await service.FindModelIdAsync());
    }

    [Fact]
    public async Task No_embedding_model_means_null_and_an_unavailable_error()
    {
        var (service, models, backend) = Create();
        models.Models.Add(FakeModelManager.Embedding("chat1", type: DBValues.ModelType.Chat));

        Assert.Null(await service.FindModelIdAsync());
        await Assert.ThrowsAsync<EmbeddingUnavailableException>(() => service.PrepareAsync());
        Assert.Equal(0, backend.LoadCalls);
    }

    [Fact]
    public async Task The_model_is_loaded_once_from_the_right_path_and_reused()
    {
        var (service, models, backend) = Create();
        models.Models.Add(FakeModelManager.Embedding("embed1"));

        var id = await service.PrepareAsync();
        await service.EmbedQueryAsync("first question");
        await service.EmbedDocumentsAsync(["a passage", "another passage"]);

        Assert.Equal("embed1", id);
        Assert.Equal(1, backend.LoadCalls);
        Assert.Equal(Path.Combine("root", "models/embed1.gguf"), backend.LoadedPaths[0]);
    }

    [Fact]
    public async Task A_model_the_safety_checks_reject_is_not_loaded()
    {
        var (service, models, backend) = Create();
        models.Models.Add(FakeModelManager.Embedding("embed1"));
        models.BlockingReasons.Add("The model file is missing.");

        var error = await Assert.ThrowsAsync<EmbeddingUnavailableException>(() => service.PrepareAsync());

        Assert.Contains("The model file is missing.", error.Message);
        Assert.Equal(0, backend.LoadCalls);
    }

    [Fact]
    public async Task A_load_failure_is_reported_as_unavailable()
    {
        var (service, models, backend) = Create();
        models.Models.Add(FakeModelManager.Embedding("embed1"));
        backend.FailWith = new InvalidOperationException("native crash");

        var error = await Assert.ThrowsAsync<EmbeddingUnavailableException>(() => service.PrepareAsync());

        Assert.Contains("native crash", error.Message);
    }

    [Fact]
    public async Task Nomic_texts_get_the_task_prefixes()
    {
        var (service, models, backend) = Create();
        models.Models.Add(FakeModelManager.Embedding("embed1"));

        await service.EmbedQueryAsync("what is a cell");
        await service.EmbedDocumentsAsync(["The cell is the basic unit of life."]);

        Assert.Equal(
            new[] { "search_query: what is a cell", "search_document: The cell is the basic unit of life." },
            backend.Models[0].Texts);
    }

    [Fact]
    public async Task An_unknown_model_gets_no_prefixes()
    {
        var (service, models, backend) = Create();
        models.Models.Add(FakeModelManager.Embedding("embed1", name: "some-other-model"));

        await service.EmbedQueryAsync("hello");

        Assert.Equal(new[] { "hello" }, backend.Models[0].Texts);
    }

    [Fact]
    public async Task One_vector_is_returned_per_text_in_order()
    {
        var (service, models, _) = Create();
        models.Models.Add(FakeModelManager.Embedding("embed1"));

        var vectors = await service.EmbedDocumentsAsync(["alpha beta", "gamma delta", "alpha beta"]);

        Assert.Equal(3, vectors.Count);
        Assert.Equal(vectors[0], vectors[2]);
        Assert.NotEqual(vectors[0], vectors[1]);
    }

    [Fact]
    public async Task A_text_that_is_too_long_is_shortened_and_tried_again()
    {
        var (service, models, backend) = Create();
        models.Models.Add(FakeModelManager.Embedding("embed1", name: "unknown"));
        backend.MaxChars = 500;
        await service.PrepareAsync();

        var vector = await service.EmbedQueryAsync(new string('x', 1000));

        Assert.NotNull(vector);
        var tried = backend.Models[0].Texts;
        Assert.True(tried.Count >= 2);
        Assert.Equal(1000, tried[0].Length);
        Assert.True(tried[^1].Length <= 500);
    }

    [Fact]
    public async Task A_text_that_is_always_too_long_fails_with_a_clear_error()
    {
        var (service, models, backend) = Create();
        models.Models.Add(FakeModelManager.Embedding("embed1", name: "unknown"));
        backend.MaxChars = 5;

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.EmbedQueryAsync(new string('x', 1000)));
    }

    [Fact]
    public async Task Unloading_frees_the_model_and_the_next_use_loads_it_again()
    {
        var (service, models, backend) = Create();
        models.Models.Add(FakeModelManager.Embedding("embed1"));
        await service.PrepareAsync();

        await service.UnloadAsync();
        await service.EmbedQueryAsync("again");

        Assert.True(backend.Models[0].Disposed);
        Assert.Equal(2, backend.LoadCalls);
    }

    [Fact]
    public async Task The_model_is_unloaded_after_it_has_been_idle_for_a_while()
    {
        var clock = new FakeTimeProvider();
        var (service, models, backend) = Create(TimeSpan.FromSeconds(10), clock);
        models.Models.Add(FakeModelManager.Embedding("embed1"));

        await service.EmbedQueryAsync("hello");
        var model = Assert.Single(backend.Models);
        clock.Advance(TimeSpan.FromSeconds(10));
        await model.DisposedTask;

        Assert.True(model.Disposed);
    }

    [Fact]
    public async Task Using_the_model_again_postpones_the_idle_unload()
    {
        var clock = new FakeTimeProvider();
        var (service, models, backend) = Create(TimeSpan.FromSeconds(10), clock);
        models.Models.Add(FakeModelManager.Embedding("embed1"));

        await service.EmbedQueryAsync("keep alive 1");
        var model = Assert.Single(backend.Models);
        clock.Advance(TimeSpan.FromSeconds(9));
        await service.EmbedQueryAsync("keep alive 2");
        clock.Advance(TimeSpan.FromSeconds(9));

        Assert.False(model.Disposed);
        Assert.Equal(1, backend.LoadCalls);

        clock.Advance(TimeSpan.FromSeconds(1));
        await model.DisposedTask;
        Assert.True(model.Disposed);
    }

    [Fact]
    public async Task A_cancelled_batch_schedules_idle_unload_after_the_first_text()
    {
        var clock = new FakeTimeProvider();
        var (service, models, backend) = Create(TimeSpan.FromSeconds(10), clock);
        models.Models.Add(FakeModelManager.Embedding("embed1"));
        using var cancellation = new CancellationTokenSource();
        backend.AfterEmbedAsync = (count, _) =>
        {
            if (count == 1)
            {
                cancellation.Cancel();
            }

            return Task.CompletedTask;
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => service.EmbedDocumentsAsync(["one", "two", "three"], cancellation.Token));
        var model = Assert.Single(backend.Models);
        Assert.Single(model.Texts);

        var vector = await service.EmbedQueryAsync("usable after cancellation");
        Assert.Equal(HashingEmbeddingService.Embed("search_query: usable after cancellation"), vector);
        Assert.Equal(2, model.Texts.Count);

        clock.Advance(TimeSpan.FromSeconds(10));
        await model.DisposedTask;

        Assert.True(model.Disposed);
    }

    [Fact]
    public async Task A_waiting_caller_gets_its_result_when_the_active_caller_is_cancelled()
    {
        var (service, models, backend) = Create();
        models.Models.Add(FakeModelManager.Embedding("embed1"));
        var firstStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        backend.AfterEmbedAsync = async (count, cancellationToken) =>
        {
            if (count == 1)
            {
                firstStarted.SetResult();
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }
        };
        using var cancellation = new CancellationTokenSource();

        var cancelledCall = service.EmbedQueryAsync("cancel this", cancellation.Token);
        await firstStarted.Task;
        var waitingCall = service.EmbedQueryAsync("keep this");
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelledCall);
        var result = await waitingCall;

        Assert.Equal(HashingEmbeddingService.Embed("search_query: keep this"), result);
        Assert.Equal(new[] { "search_query: cancel this", "search_query: keep this" }, backend.Models[0].Texts);
    }

    [Fact]
    public async Task An_embedding_failure_schedules_idle_unload()
    {
        var clock = new FakeTimeProvider();
        var (service, models, backend) = Create(TimeSpan.FromSeconds(10), clock);
        backend.EmbedFailure = new InvalidOperationException("embedding failed");
        models.Models.Add(FakeModelManager.Embedding("embed1"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.EmbedQueryAsync("failure"));
        var model = Assert.Single(backend.Models);

        clock.Advance(TimeSpan.FromSeconds(10));
        await model.DisposedTask;

        Assert.True(model.Disposed);
    }

    [Fact]
    public async Task A_different_default_model_replaces_the_loaded_one()
    {
        var (service, models, backend) = Create();
        models.Models.Add(FakeModelManager.Embedding("first", isDefault: true));
        await service.PrepareAsync();

        models.Models.Clear();
        models.Models.Add(FakeModelManager.Embedding("second", isDefault: true));
        var id = await service.PrepareAsync();

        Assert.Equal("second", id);
        Assert.Equal(2, backend.LoadCalls);
        Assert.True(backend.Models[0].Disposed);
    }

    [Fact]
    public async Task Overlapping_requests_are_run_one_at_a_time()
    {
        var (service, models, backend) = Create();
        models.Models.Add(FakeModelManager.Embedding("embed1"));
        var firstStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFirst = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        backend.AfterEmbedAsync = async (count, _) =>
        {
            if (count == 1)
            {
                firstStarted.SetResult();
                await releaseFirst.Task;
            }
        };

        var requests = Enumerable.Range(0, 6).Select(i => service.EmbedQueryAsync("question " + i)).ToList();
        await firstStarted.Task;
        releaseFirst.SetResult();
        await Task.WhenAll(requests);

        Assert.Equal(1, backend.Models[0].MaxConcurrent);
        Assert.Equal(1, backend.LoadCalls);
    }

    [Fact]
    public async Task Cancelling_stops_a_batch_before_the_next_text()
    {
        var (service, models, _) = Create();
        models.Models.Add(FakeModelManager.Embedding("embed1"));
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => service.EmbedDocumentsAsync(["a", "b", "c"], cts.Token));
    }
}
