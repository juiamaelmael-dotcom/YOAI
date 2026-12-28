using OfflineAIAssistant.Data;
using Xunit;

namespace OfflineAIAssistant.Tests;

public class ForeignKeyTests
{
    [Fact]
    public void Foreign_keys_are_enabled_on_every_new_connection()
    {
        using var db = new TestDatabase();

        // Each Scalar call opens a brand-new connection from our factory.
        Assert.Equal(1L, db.Scalar("PRAGMA foreign_keys;"));
        Assert.Equal(1L, db.Scalar("PRAGMA foreign_keys;"));
    }

    [Fact]
    public void Message_for_a_missing_conversation_is_rejected()
    {
        using var db = new TestDatabase();

        SqliteCodes.AssertFails(SqliteCodes.ForeignKey, () => db.InsertMessage("m1", "no-such-conversation", 0));
        Assert.Equal(0, db.Count("messages"));
    }

    [Fact]
    public void Conversation_with_a_missing_model_is_rejected()
    {
        using var db = new TestDatabase();

        SqliteCodes.AssertFails(SqliteCodes.ForeignKey, () => db.InsertConversation("c1", "no-such-model"));
    }

    [Fact]
    public void Model_with_a_missing_license_is_rejected()
    {
        using var db = new TestDatabase();

        SqliteCodes.AssertFails(SqliteCodes.ForeignKey, () => db.InsertModel("m1", "no-such-license"));
    }

    [Fact]
    public async Task Foreign_key_check_finds_nothing_on_valid_data()
    {
        using var db = new TestDatabase();
        db.InsertLicense("lic");
        db.InsertModel("model1", "lic");
        db.InsertConversation("c1", "model1");
        db.InsertMessage("m1", "c1", 0, "model1");

        var info = await new DatabaseDiagnosticsService(db.Factory).RunAsync();

        Assert.Equal(0, info.ForeignKeyViolations);
    }
}
