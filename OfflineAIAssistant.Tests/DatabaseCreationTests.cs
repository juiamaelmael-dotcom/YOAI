using OfflineAIAssistant.Data;
using Xunit;

namespace OfflineAIAssistant.Tests;

public class DatabaseCreationTests
{
    [Fact]
    public async Task Migrations_create_exactly_the_current_tables()
    {
        using var db = new TestDatabase();
        var info = await new DatabaseDiagnosticsService(db.Factory).RunAsync();

        Assert.Equal(
            new[] { "conversations", "document_chunks", "documents", "installed_models", "licenses", "memory_entries", "messages" },
            info.Tables);
    }

    [Fact]
    public async Task Schema_version_is_the_latest_and_wal_mode_is_on()
    {
        using var db = new TestDatabase();
        var info = await new DatabaseDiagnosticsService(db.Factory).RunAsync();

        Assert.Equal(EmbeddedMigrations.Load()[^1].Version, info.SchemaVersion);
        Assert.Equal("wal", info.JournalMode);
    }

    [Fact]
    public void Expected_indexes_exist()
    {
        using var db = new TestDatabase();
        var indexes = db.QueryStrings("SELECT name FROM sqlite_master WHERE type = 'index'");

        Assert.Contains("ux_installed_models_default", indexes);
        Assert.Contains("ix_installed_models_status", indexes);
        Assert.Contains("ix_installed_models_license", indexes);
        Assert.Contains("ix_conversations_updated", indexes);
        Assert.Contains("ix_messages_model", indexes);
        Assert.Contains("ix_documents_imported", indexes);
        Assert.Contains("ix_document_chunks_model", indexes);
        Assert.Contains("ux_memory_entries_dedupe", indexes);
        Assert.Contains("ix_memory_entries_conversation", indexes);
    }
}
