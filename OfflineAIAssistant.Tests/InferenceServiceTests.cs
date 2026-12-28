using System.Runtime.CompilerServices;
using System.Text;
using OfflineAIAssistant.Models;
using OfflineAIAssistant.Repositories;
using OfflineAIAssistant.Services.Device;
using OfflineAIAssistant.Services.Inference;
using OfflineAIAssistant.Services.ModelManagement;
using Xunit;

namespace OfflineAIAssistant.Tests;

public class InferenceServiceTests
{
    private const long Gib = 1024L * 1024L * 1024L;

    private static readonly IReadOnlyList<ChatTurn> Question = new[] { new ChatTurn(DBValues.MessageRole.User, "Hi") };

    private static async Task<string> CollectAsync(IAsyncEnumerable<string> stream)
    {
        var text = new StringBuilder();
        await foreach (var piece in stream)
        {
            text.Append(piece);
        }

        return text.ToString();
    }

    private sealed class Rig : IDisposable
    {
        public Rig()
        {
            Db = new TestDatabase();
            Backend = new FakeBackend();
            Device = new FakeDeviceManager();

            var storage = new ModelStorageOptions(ModelSeeder.Root(Db));
            var models = new ModelManager(
                new InstalledModelRepository(Db.Factory),
                new LicenseRepository(Db.Factory),
                Device,
                Db.Factory,
                storage);

            Service = new InferenceService(models, Device, Backend, storage);
        }

        public TestDatabase Db { get; }
        public FakeBackend Backend { get; }
        public FakeDeviceManager Device { get; }
        public InferenceService Service { get; }

        public void Dispose() => Db.Dispose();
    }

    // ----- Loading -----

    [Fact]
    public async Task Loading_an_installed_model_makes_the_engine_ready()
    {
        using var rig = new Rig();
        await ModelSeeder.SeedAsync(rig.Db, "a");

        await rig.Service.LoadAsync("a");

        Assert.Equal(InferenceState.Ready, rig.Service.State);
        Assert.Equal("a", rig.Service.LoadedModelId);
        Assert.Single(rig.Backend.Loaded);
        Assert.EndsWith("a.gguf", rig.Backend.Loaded[0].Path);
    }

    [Fact]
    public async Task Loading_the_same_model_twice_loads_it_once()
    {
        using var rig = new Rig();
        await ModelSeeder.SeedAsync(rig.Db, "a");

        await rig.Service.LoadAsync("a");
        await rig.Service.LoadAsync("a");

        Assert.Single(rig.Backend.Loaded);
    }

    [Fact]
    public async Task A_model_that_fails_the_pre_load_checks_is_not_loaded()
    {
        using var rig = new Rig();
        await ModelSeeder.SeedAsync(rig.Db, "gone", withFile: false);

        var exception = await Assert.ThrowsAsync<ModelNotLoadableException>(() => rig.Service.LoadAsync("gone"));

        Assert.NotEmpty(exception.Reasons);
        Assert.Equal(InferenceState.Unloaded, rig.Service.State);
        Assert.Empty(rig.Backend.Loaded);
    }

    [Fact]
    public async Task An_unknown_model_is_rejected()
    {
        using var rig = new Rig();

        await Assert.ThrowsAsync<ModelNotLoadableException>(() => rig.Service.LoadAsync("nope"));

        Assert.Equal(InferenceState.Unloaded, rig.Service.State);
    }

    [Fact]
    public async Task Not_enough_free_memory_blocks_loading()
    {
        using var rig = new Rig();
        await ModelSeeder.SeedAsync(rig.Db, "a");
        rig.Device.FreeRam = 5;   // the seeded model file is 20 bytes

        await Assert.ThrowsAsync<ModelNotLoadableException>(() => rig.Service.LoadAsync("a"));

        Assert.Empty(rig.Backend.Loaded);
    }

    [Fact]
    public async Task An_unsupported_phone_blocks_loading()
    {
        using var rig = new Rig();
        await ModelSeeder.SeedAsync(rig.Db, "a");
        rig.Device.Tier = DeviceTier.Unsupported;

        await Assert.ThrowsAsync<ModelNotLoadableException>(() => rig.Service.LoadAsync("a"));
    }

    [Fact]
    public async Task Engine_failures_leave_the_engine_unloaded_with_a_friendly_error()
    {
        using var rig = new Rig();
        await ModelSeeder.SeedAsync(rig.Db, "a");

        rig.Backend.LoadFailure = new InferenceException("boom");
        await Assert.ThrowsAsync<InferenceException>(() => rig.Service.LoadAsync("a"));
        Assert.Equal(InferenceState.Unloaded, rig.Service.State);

        rig.Backend.LoadFailure = new IOException("disk");
        await Assert.ThrowsAsync<InferenceException>(() => rig.Service.LoadAsync("a"));
        Assert.Equal(InferenceState.Unloaded, rig.Service.State);
    }

    [Fact]
    public async Task Loading_another_model_unloads_the_first()
    {
        using var rig = new Rig();
        await ModelSeeder.SeedAsync(rig.Db, "a");
        await ModelSeeder.SeedAsync(rig.Db, "b");

        await rig.Service.LoadAsync("a");
        await rig.Service.LoadAsync("b");

        Assert.True(rig.Backend.Loaded[0].Disposed);
        Assert.False(rig.Backend.Loaded[1].Disposed);
        Assert.Equal("b", rig.Service.LoadedModelId);
    }

    [Fact]
    public async Task Unloading_releases_the_model()
    {
        using var rig = new Rig();
        await ModelSeeder.SeedAsync(rig.Db, "a");
        await rig.Service.LoadAsync("a");

        await rig.Service.UnloadAsync();

        Assert.True(rig.Backend.Loaded[0].Disposed);
        Assert.Equal(InferenceState.Unloaded, rig.Service.State);
        Assert.Null(rig.Service.LoadedModelId);
    }

    // ----- Generating -----

    [Fact]
    public async Task Generated_text_is_filtered_and_the_engine_returns_to_ready()
    {
        using var rig = new Rig();
        await ModelSeeder.SeedAsync(rig.Db, "a");
        await rig.Service.LoadAsync("a");
        rig.Backend.Pieces = new[] { "<think>\n\n</think>\n\n", "Hel", "lo", "<|im_end|>" };

        var seenStates = new List<InferenceState>();
        var text = new StringBuilder();
        await foreach (var piece in rig.Service.GenerateAsync(Question))
        {
            seenStates.Add(rig.Service.State);
            text.Append(piece);
        }

        Assert.Equal("Hello", text.ToString());
        Assert.All(seenStates, state => Assert.Equal(InferenceState.Generating, state));
        Assert.Equal(InferenceState.Ready, rig.Service.State);
    }

    [Fact]
    public async Task State_changes_are_reported_in_order()
    {
        using var rig = new Rig();
        await ModelSeeder.SeedAsync(rig.Db, "a");
        var states = new List<InferenceState>();
        rig.Service.StateChanged += (sender, args) => states.Add(rig.Service.State);

        await rig.Service.LoadAsync("a");
        await CollectAsync(rig.Service.GenerateAsync(Question));
        await rig.Service.UnloadAsync();

        Assert.Equal(
            new[]
            {
                InferenceState.Loading,
                InferenceState.Ready,
                InferenceState.Generating,
                InferenceState.Ready,
                InferenceState.Unloaded
            },
            states);
    }

    [Fact]
    public async Task The_prompt_follows_the_model_s_catalog_format_and_the_override()
    {
        using var rig = new Rig();
        var catalogId = ModelCatalog.All[0].Id;
        await ModelSeeder.SeedAsync(rig.Db, catalogId);
        await rig.Service.LoadAsync(catalogId);

        await CollectAsync(rig.Service.GenerateAsync(Question, new GenerationOptions(SystemPrompt: "Be brief.")));
        var withCatalogFormat = rig.Backend.Loaded[0].LastPrompt!;
        var stopSequences = rig.Backend.Loaded[0].LastOptions!.StopSequences!;

        await CollectAsync(rig.Service.GenerateAsync(Question, new GenerationOptions(FormatOverride: PromptFormat.ChatMl)));
        var withOverride = rig.Backend.Loaded[0].LastPrompt!;

        Assert.EndsWith("<|im_start|>assistant\n<think>\n\n</think>\n\n", withCatalogFormat);
        Assert.Contains("Be brief.", withCatalogFormat);
        Assert.Contains("<|im_end|>", stopSequences);
        Assert.EndsWith("<|im_start|>assistant\n", withOverride);
        Assert.DoesNotContain("<think>", withOverride);
    }

    [Fact]
    public async Task Generating_without_a_loaded_model_fails()
    {
        using var rig = new Rig();

        await Assert.ThrowsAsync<InvalidOperationException>(() => CollectAsync(rig.Service.GenerateAsync(Question)));
    }

    [Fact]
    public async Task Cancelling_stops_generation_and_returns_to_ready()
    {
        using var rig = new Rig();
        await ModelSeeder.SeedAsync(rig.Db, "a");
        await rig.Service.LoadAsync("a");
        rig.Backend.HangAfterFirstPiece = true;

        using var cancellation = new CancellationTokenSource();
        await using var enumerator = rig.Service.GenerateAsync(Question, null, cancellation.Token).GetAsyncEnumerator(cancellation.Token);

        Assert.True(await enumerator.MoveNextAsync());
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await enumerator.MoveNextAsync());

        Assert.Equal(InferenceState.Ready, rig.Service.State);
    }

    [Fact]
    public async Task An_engine_that_ends_quietly_when_cancelled_still_reports_the_cancellation()
    {
        using var rig = new Rig();
        await ModelSeeder.SeedAsync(rig.Db, "a");
        await rig.Service.LoadAsync("a");
        rig.Backend.HangAfterFirstPiece = true;
        rig.Backend.EndQuietlyOnCancel = true;

        using var cancellation = new CancellationTokenSource();
        await using var enumerator = rig.Service.GenerateAsync(Question, null, cancellation.Token).GetAsyncEnumerator(cancellation.Token);

        Assert.True(await enumerator.MoveNextAsync());
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await enumerator.MoveNextAsync());

        Assert.Equal(InferenceState.Ready, rig.Service.State);
    }

    [Fact]
    public async Task Raw_output_mode_skips_the_filter()
    {
        using var rig = new Rig();
        await ModelSeeder.SeedAsync(rig.Db, "a");
        await rig.Service.LoadAsync("a");
        rig.Backend.Pieces = new[] { "<think>x</think>", "Hi" };

        var text = await CollectAsync(rig.Service.GenerateAsync(Question, new GenerationOptions(FilterOutput: false)));

        Assert.Equal("<think>x</think>Hi", text);
    }

    [Fact]
    public async Task A_second_request_while_one_is_running_is_rejected()
    {
        using var rig = new Rig();
        await ModelSeeder.SeedAsync(rig.Db, "a");
        await rig.Service.LoadAsync("a");
        rig.Backend.HangAfterFirstPiece = true;

        using var cancellation = new CancellationTokenSource();
        await using var first = rig.Service.GenerateAsync(Question, null, cancellation.Token).GetAsyncEnumerator(cancellation.Token);
        Assert.True(await first.MoveNextAsync());

        await Assert.ThrowsAsync<InvalidOperationException>(() => CollectAsync(rig.Service.GenerateAsync(Question)));

        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await first.MoveNextAsync());
    }

    // ----- Background and memory pressure -----

    [Fact]
    public async Task Backgrounding_allows_generation_to_finish_and_keeps_the_model_loaded()
    {
        using var rig = new Rig();
        await ModelSeeder.SeedAsync(rig.Db, "a");
        await rig.Service.LoadAsync("a");
        rig.Backend.HangAfterFirstPiece = true;

        await using var enumerator = rig.Service.GenerateAsync(Question).GetAsyncEnumerator();
        Assert.True(await enumerator.MoveNextAsync());
        var reply = new StringBuilder(enumerator.Current);
        rig.Backend.HangAfterFirstPiece = false;

        await rig.Service.OnMemoryPressureAsync(MemoryPressure.AppBackgrounded);
        while (await enumerator.MoveNextAsync())
        {
            reply.Append(enumerator.Current);
        }

        Assert.Equal("Hello world", reply.ToString());
        Assert.Equal(InferenceState.Ready, rig.Service.State);
        Assert.False(rig.Backend.Loaded[0].Disposed);
    }

    [Fact]
    public async Task Low_memory_cancels_generation_and_unloads_the_model()
    {
        using var rig = new Rig();
        await ModelSeeder.SeedAsync(rig.Db, "a");
        await rig.Service.LoadAsync("a");
        rig.Backend.HangAfterFirstPiece = true;

        await using var enumerator = rig.Service.GenerateAsync(Question).GetAsyncEnumerator();
        Assert.True(await enumerator.MoveNextAsync());

        // The unload waits for the generation to finish, which happens when the consumer next reads.
        var pressure = rig.Service.OnMemoryPressureAsync(MemoryPressure.MemoryLow);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await enumerator.MoveNextAsync());
        await pressure;

        Assert.Equal(InferenceState.Unloaded, rig.Service.State);
        Assert.True(rig.Backend.Loaded[0].Disposed);
    }

    [Fact]
    public async Task Low_memory_with_nothing_loaded_does_nothing()
    {
        using var rig = new Rig();

        await rig.Service.OnMemoryPressureAsync(MemoryPressure.MemoryLow);

        Assert.Equal(InferenceState.Unloaded, rig.Service.State);
    }

    [Fact]
    public async Task A_follow_up_message_adds_to_the_conversation_memory_instead_of_starting_over()
    {
        using var rig = new Rig();
        await ModelSeeder.SeedAsync(rig.Db, "a");
        await rig.Service.LoadAsync("a");

        var firstReply = await AskAsync(rig.Service, new[] { User("Hi") });
        await AskAsync(rig.Service, new[] { User("Hi"), Assistant(firstReply), User("And you?") });

        var calls = rig.Backend.Loaded[0].Calls;
        Assert.Equal(2, calls.Count);
        Assert.True(calls[0].StartNew);
        Assert.False(calls[1].StartNew);
        Assert.Equal(ChatPromptFormatter.FormatContinuation(User("And you?"), PromptFormat.ChatMl), calls[1].Text);
        Assert.True(rig.Service.LastRequestContinuedSession);
    }

    [Fact]
    public async Task A_changed_history_starts_a_new_conversation_memory()
    {
        using var rig = new Rig();
        await ModelSeeder.SeedAsync(rig.Db, "a");
        await rig.Service.LoadAsync("a");

        var firstReply = await AskAsync(rig.Service, new[] { User("Hi") });
        await AskAsync(rig.Service, new[] { User("Hello again"), Assistant(firstReply), User("And you?") });

        var calls = rig.Backend.Loaded[0].Calls;
        Assert.True(calls[1].StartNew);
        Assert.Contains("Hello again", calls[1].Text);
        Assert.False(rig.Service.LastRequestContinuedSession);
    }

    [Fact]
    public async Task A_cancelled_answer_makes_the_next_request_start_fresh()
    {
        using var rig = new Rig();
        await ModelSeeder.SeedAsync(rig.Db, "a");
        await rig.Service.LoadAsync("a");
        rig.Backend.HangAfterFirstPiece = true;

        using var cancellation = new CancellationTokenSource();
        await using (var enumerator = rig.Service.GenerateAsync(new[] { User("Hi") }, null, cancellation.Token).GetAsyncEnumerator(cancellation.Token))
        {
            Assert.True(await enumerator.MoveNextAsync());
            cancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await enumerator.MoveNextAsync());
        }

        rig.Backend.HangAfterFirstPiece = false;
        await AskAsync(rig.Service, new[] { User("Hi"), Assistant("partial"), User("Next") });

        var model = rig.Backend.Loaded[0];
        Assert.True(model.Calls[^1].StartNew);
        Assert.True(model.ResetCount >= 1);
    }

    [Fact]
    public async Task A_different_prompt_format_starts_a_new_conversation_memory()
    {
        using var rig = new Rig();
        await ModelSeeder.SeedAsync(rig.Db, "a");
        await rig.Service.LoadAsync("a");

        var reply = await AskAsync(rig.Service, new[] { User("Hi") });
        await AskAsync(
            rig.Service,
            new[] { User("Hi"), Assistant(reply), User("Next") },
            new GenerationOptions(FormatOverride: PromptFormat.ChatMlNoThink));

        Assert.True(rig.Backend.Loaded[0].Calls[1].StartNew);
    }

    [Fact]
    public async Task A_full_conversation_memory_starts_fresh()
    {
        using var rig = new Rig();
        await ModelSeeder.SeedAsync(rig.Db, "a");
        await rig.Service.LoadAsync("a");
        rig.Backend.TokensAddedPerReply = 2000;

        var reply = await AskAsync(rig.Service, new[] { User("Hi") });
        await AskAsync(rig.Service, new[] { User("Hi"), Assistant(reply), User("Next") });

        Assert.True(rig.Backend.Loaded[0].Calls[1].StartNew);
    }

    [Fact]
    public async Task Raw_output_mode_does_not_remember_the_conversation()
    {
        using var rig = new Rig();
        await ModelSeeder.SeedAsync(rig.Db, "a");
        await rig.Service.LoadAsync("a");

        var reply = await AskAsync(rig.Service, new[] { User("Hi") }, new GenerationOptions(FilterOutput: false));
        await AskAsync(rig.Service, new[] { User("Hi"), Assistant(reply), User("Next") });

        Assert.True(rig.Backend.Loaded[0].Calls[1].StartNew);
    }

    private static ChatTurn User(string text) => new(DBValues.MessageRole.User, text);
    private static ChatTurn Assistant(string text) => new(DBValues.MessageRole.Assistant, text);

    private static async Task<string> AskAsync(
        InferenceService service, IReadOnlyList<ChatTurn> turns, GenerationOptions? options = null) =>
        await CollectAsync(service.GenerateAsync(turns, options));

    // ----- Fakes -----

    private sealed class FakeBackend : IInferenceBackend
    {
        public string Diagnostics => string.Empty;
        public List<FakeLoadedModel> Loaded { get; } = new();
        public Exception? LoadFailure { get; set; }
        public IReadOnlyList<string> Pieces { get; set; } = new[] { "Hello", " world" };
        public bool HangAfterFirstPiece { get; set; }
        public bool EndQuietlyOnCancel { get; set; }
        public int TokensAddedPerReply { get; set; } = 10;

        public Task<ILoadedModel> LoadAsync(string modelPath, ModelLoadOptions options, CancellationToken cancellationToken)
        {
            if (LoadFailure is not null)
            {
                throw LoadFailure;
            }

            var model = new FakeLoadedModel(modelPath, this);
            Loaded.Add(model);
            return Task.FromResult<ILoadedModel>(model);
        }
    }

    private sealed class FakeLoadedModel : ILoadedModel
    {
        private readonly FakeBackend _backend;

        public FakeLoadedModel(string path, FakeBackend backend)
        {
            Path = path;
            _backend = backend;
        }

        public string Path { get; }
        public bool Disposed { get; private set; }
        public int TokensInSession { get; private set; }
        public int ResetCount { get; private set; }
        public List<(string Text, bool StartNew)> Calls { get; } = new();
        public GenerationOptions? LastOptions { get; private set; }
        public string? LastPrompt => Calls.Count == 0 ? null : Calls[^1].Text;

        public void ResetSession()
        {
            ResetCount++;
            TokensInSession = 0;
        }

        public async IAsyncEnumerable<string> GenerateAsync(
            string text,
            bool startNewSession,
            GenerationOptions options,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            Calls.Add((text, startNewSession));
            LastOptions = options;

            if (startNewSession)
            {
                TokensInSession = 0;
            }

            var first = true;

            foreach (var piece in _backend.Pieces)
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return piece;

                if (first && _backend.HangAfterFirstPiece)
                {
                    var cancelled = false;

                    try
                    {
                        await Task.Delay(Timeout.Infinite, cancellationToken);
                    }
                    catch (OperationCanceledException) when (_backend.EndQuietlyOnCancel)
                    {
                        cancelled = true;
                    }

                    if (cancelled)
                    {
                        yield break;
                    }
                }

                first = false;
            }

            TokensInSession += _backend.TokensAddedPerReply;
        }

        public void Dispose() => Disposed = true;
    }

    private sealed class FakeDeviceManager : IDeviceCapabilityManager
    {
        public DeviceTier Tier { get; set; } = DeviceTier.Recommended;
        public long? FreeRam { get; set; } = 6 * Gib;

        public Task<DeviceCapabilityReport> EvaluateAsync()
        {
            var info = new DeviceInfoSnapshot(
                "Test", "Device", "16", 36, new[] { "arm64-v8a" }, 8, 11 * Gib, FreeRam, false, 225 * Gib, 50 * Gib);
            return Task.FromResult(new DeviceCapabilityReport(info, Tier, ModelCategory.Standard, Array.Empty<string>()));
        }
    }
}
