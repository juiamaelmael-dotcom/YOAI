using Microsoft.Data.Sqlite;
using OfflineAIAssistant.Models;
using OfflineAIAssistant.Repositories;
using DbValues = OfflineAIAssistant.Models.DBValues;
using Xunit;

namespace OfflineAIAssistant.Tests;

public class ModelAndLicenseRepositoryTests
{
    private static readonly DateTimeOffset Created = new(2026, 12, 3, 0, 0, 0, TimeSpan.Zero);

    // Test fixtures only: these are placeholder names, not real models or real license terms.
    private static License License(string id) => new(
        id, "Test license " + id, null, null, DbValues.CommercialUse.Unverified, false, null, null, Created);

    private static InstalledModel Model(string id, string licenseId) => new(
        Id: id,
        LicenseId: licenseId,
        Name: "test-model-" + id,
        DisplayName: "Test model " + id,
        ModelType: DbValues.ModelType.Chat,
        Format: DbValues.ModelFormat.Gguf,
        Quantization: null,
        ParameterCount: null,
        ContextLength: null,
        FileName: id + ".gguf",
        RelativePath: "models/" + id + ".gguf",
        SizeBytes: 1000,
        DownloadedBytes: 0,
        Sha256: null,
        SourceUrl: null,
        Status: DbValues.ModelStatus.Downloading,
        IsDefault: false,
        InstalledAt: null,
        LastUsedAt: null,
        CreatedAt: Created);

    [Fact]
    public async Task Licenses_and_models_round_trip()
    {
        using var db = new TestDatabase();
        var licenses = new LicenseRepository(db.Factory);
        var models = new InstalledModelRepository(db.Factory);
        var license = License("lic");
        var model = Model("m1", "lic");

        await licenses.AddAsync(license);
        await models.AddAsync(model);

        Assert.Equal(license, await licenses.GetByIdAsync("lic"));
        Assert.Equal(model, await models.GetByIdAsync("m1"));
        Assert.Single(await models.ListAsync());
    }

    [Fact]
    public async Task Status_update_sets_installed_at_only_once()
    {
        using var db = new TestDatabase();
        await new LicenseRepository(db.Factory).AddAsync(License("lic"));
        var models = new InstalledModelRepository(db.Factory);
        await models.AddAsync(Model("m1", "lic"));

        await models.UpdateStatusAsync("m1", DbValues.ModelStatus.Verifying, 500);
        Assert.Null((await models.GetByIdAsync("m1"))!.InstalledAt);

        await models.UpdateStatusAsync("m1", DbValues.ModelStatus.Installed, 1000);
        var installedAt = (await models.GetByIdAsync("m1"))!.InstalledAt;
        Assert.NotNull(installedAt);

        await models.UpdateStatusAsync("m1", DbValues.ModelStatus.Installed, 1000);
        Assert.Equal(installedAt, (await models.GetByIdAsync("m1"))!.InstalledAt);
    }

    [Fact]
    public async Task A_license_in_use_cannot_be_deleted_through_the_repository()
    {
        using var db = new TestDatabase();
        var licenses = new LicenseRepository(db.Factory);
        var models = new InstalledModelRepository(db.Factory);
        await licenses.AddAsync(License("lic"));
        await models.AddAsync(Model("m1", "lic"));

        var exception = await Assert.ThrowsAsync<SqliteException>(() => licenses.DeleteAsync("lic"));
        Assert.Equal(SqliteCodes.ForeignKeyRestrict, exception.SqliteExtendedErrorCode);

        await models.DeleteAsync("m1");
        Assert.True(await licenses.DeleteAsync("lic"));
    }

    [Fact]
    public async Task Deleting_a_model_keeps_conversations_and_messages()
    {
        using var db = new TestDatabase();
        await new LicenseRepository(db.Factory).AddAsync(License("lic"));
        var models = new InstalledModelRepository(db.Factory);
        var conversations = new ConversationRepository(db.Factory);
        var messages = new MessageRepository(db.Factory);
        await models.AddAsync(Model("m1", "lic"));
        await conversations.AddAsync(new Conversation("c1", "Chat", "m1", Created, Created));
        await messages.AddAsync(new NewMessage("c1", DbValues.MessageRole.Assistant, "answer", ModelId: "m1", ModelNameSnapshot: "Test model m1"));

        await models.DeleteAsync("m1");

        Assert.Null((await conversations.GetByIdAsync("c1"))!.ModelId);
        var stored = await messages.ListByConversationAsync("c1");
        Assert.Single(stored);
        Assert.Null(stored[0].ModelId);
        Assert.Equal("Test model m1", stored[0].ModelNameSnapshot);
    }

    [Fact]
    public async Task Setting_the_default_clears_the_previous_default_of_the_same_type()
    {
        using var db = new TestDatabase();
        await new LicenseRepository(db.Factory).AddAsync(License("lic"));
        var models = new InstalledModelRepository(db.Factory);
        await models.AddAsync(Model("m1", "lic"));
        await models.AddAsync(Model("m2", "lic"));

        Assert.True(await models.SetDefaultAsync("m1"));
        Assert.True(await models.SetDefaultAsync("m2"));

        var list = await models.ListAsync();
        Assert.Equal(new[] { "m2" }, list.Where(model => model.IsDefault).Select(model => model.Id));
        Assert.False(await models.SetDefaultAsync("missing"));
        Assert.Equal(1, list.Count(model => model.IsDefault));
    }

    [Fact]
    public async Task A_verified_checksum_can_be_recorded_and_a_malformed_one_is_rejected()
    {
        using var db = new TestDatabase();
        await new LicenseRepository(db.Factory).AddAsync(License("lic"));
        var models = new InstalledModelRepository(db.Factory);
        await models.AddAsync(Model("m1", "lic"));
        var hash = new string('a', 64);

        Assert.True(await models.SetChecksumAsync("m1", hash));
        Assert.Equal(hash, (await models.GetByIdAsync("m1"))!.Sha256);
        Assert.False(await models.SetChecksumAsync("missing", hash));

        var exception = await Assert.ThrowsAsync<SqliteException>(() => models.SetChecksumAsync("m1", "abc"));
        Assert.Equal(SqliteCodes.Check, exception.SqliteExtendedErrorCode);
    }
}
