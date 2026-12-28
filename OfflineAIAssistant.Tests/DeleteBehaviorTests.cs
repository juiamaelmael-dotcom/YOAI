using Xunit;

namespace OfflineAIAssistant.Tests;

public class DeleteBehaviorTests
{
    [Fact]
    public void Deleting_a_conversation_cascades_to_its_messages_only()
    {
        using var db = new TestDatabase();
        db.InsertConversation("c1");
        db.InsertConversation("c2");
        db.InsertMessage("m1", "c1", 0);
        db.InsertMessage("m2", "c1", 1);
        db.InsertMessage("m3", "c2", 0);

        db.Execute("DELETE FROM conversations WHERE id = 'c1'");

        Assert.Equal(1, db.Count("messages"));
        Assert.Equal(1, db.Count("conversations"));
    }

    [Fact]
    public void Deleting_a_model_sets_model_id_to_null_and_keeps_history()
    {
        using var db = new TestDatabase();
        db.InsertLicense("lic");
        db.InsertModel("model1", "lic");
        db.InsertConversation("c1", "model1");
        db.InsertMessage("m1", "c1", 0, "model1", "Model model1");

        db.Execute("DELETE FROM installed_models WHERE id = 'model1'");

        Assert.Equal(1, db.Count("messages"));
        Assert.Equal(1, db.Count("conversations"));
        Assert.Equal(DBNull.Value, db.Scalar("SELECT model_id FROM messages WHERE id = 'm1'"));
        Assert.Equal(DBNull.Value, db.Scalar("SELECT model_id FROM conversations WHERE id = 'c1'"));
        Assert.Equal("Model model1", db.Scalar("SELECT model_name_snapshot FROM messages WHERE id = 'm1'"));
    }

    [Fact]
    public void Deleting_a_license_in_use_is_restricted()
    {
        using var db = new TestDatabase();
        db.InsertLicense("lic");
        db.InsertModel("model1", "lic");

        SqliteCodes.AssertFails(SqliteCodes.ForeignKeyRestrict, () => db.Execute("DELETE FROM licenses WHERE id = 'lic'"));

        Assert.Equal(1, db.Count("licenses"));
        Assert.Equal(1, db.Count("installed_models"));
    }

    [Fact]
    public void A_license_can_be_deleted_once_no_model_uses_it()
    {
        using var db = new TestDatabase();
        db.InsertLicense("lic");
        db.InsertModel("model1", "lic");

        db.Execute("DELETE FROM installed_models WHERE id = 'model1'");
        db.Execute("DELETE FROM licenses WHERE id = 'lic'");

        Assert.Equal(0, db.Count("licenses"));
    }
}
