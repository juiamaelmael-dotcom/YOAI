using Xunit;

namespace OfflineAIAssistant.Tests;

public class UniqueConstraintTests
{
    private static readonly string HashA = new('a', 64);
    private static readonly string HashB = new('b', 64);

    [Fact]
    public void License_names_must_be_unique()
    {
        using var db = new TestDatabase();
        db.InsertLicense("l1", "same-name");

        SqliteCodes.AssertFails(SqliteCodes.Unique, () => db.InsertLicense("l2", "same-name"));
    }

    [Fact]
    public void Message_order_within_a_conversation_must_be_unique()
    {
        using var db = new TestDatabase();
        db.InsertConversation("c1");
        db.InsertMessage("m1", "c1", 0);

        SqliteCodes.AssertFails(SqliteCodes.Unique, () => db.InsertMessage("m2", "c1", 0));
    }

    [Fact]
    public void The_same_order_number_is_allowed_in_different_conversations()
    {
        using var db = new TestDatabase();
        db.InsertConversation("c1");
        db.InsertConversation("c2");
        db.InsertMessage("m1", "c1", 0);

        db.InsertMessage("m2", "c2", 0);

        Assert.Equal(2, db.Count("messages"));
    }

    [Fact]
    public void Model_file_paths_must_be_unique()
    {
        using var db = new TestDatabase();
        db.InsertLicense("lic");
        db.InsertModel("m1", "lic", "models/same.bin");

        SqliteCodes.AssertFails(SqliteCodes.Unique, () => db.InsertModel("m2", "lic", "models/same.bin"));
    }

    [Fact]
    public void Only_one_default_model_per_type_is_allowed()
    {
        using var db = new TestDatabase();
        db.InsertLicense("lic");
        db.InsertModel("m1", "lic", modelType: "chat", isDefault: true);

        SqliteCodes.AssertFails(SqliteCodes.Unique, () => db.InsertModel("m2", "lic", modelType: "chat", isDefault: true));
    }

    [Fact]
    public void Defaults_for_different_types_and_non_defaults_are_allowed()
    {
        using var db = new TestDatabase();
        db.InsertLicense("lic");
        db.InsertModel("m1", "lic", modelType: "chat", isDefault: true);

        db.InsertModel("m2", "lic", modelType: "embedding", isDefault: true);
        db.InsertModel("m3", "lic", modelType: "chat", isDefault: false);

        Assert.Equal(3, db.Count("installed_models"));
    }

    [Fact]
    public void Document_content_hashes_must_be_unique()
    {
        using var db = new TestDatabase();
        db.InsertDocument("d1", HashA);

        SqliteCodes.AssertFails(SqliteCodes.Unique, () => db.InsertDocument("d2", HashA));

        db.InsertDocument("d3", HashB);
        Assert.Equal(2, db.Count("documents"));
    }
}
