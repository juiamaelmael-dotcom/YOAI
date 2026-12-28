using Xunit;

namespace OfflineAIAssistant.Tests;

public class CheckConstraintTests
{
    private static readonly string Hash64 = new('a', 64);

    public static TheoryData<string> InvalidStatements => new()
    {
        // messages
        "INSERT INTO messages (id, conversation_id, seq, role, content) VALUES ('x','c1',0,'robot','hi')",
        "INSERT INTO messages (id, conversation_id, seq, role, content, status) VALUES ('x','c1',0,'user','hi','bogus')",
        "INSERT INTO messages (id, conversation_id, seq, role, content) VALUES ('x','c1',-1,'user','hi')",
        "INSERT INTO messages (id, conversation_id, seq, role, content, token_count) VALUES ('x','c1',0,'user','hi',-5)",

        // conversations
        "INSERT INTO conversations (id, title) VALUES ('c2','')",

        // installed_models
        "INSERT INTO installed_models (id, license_id, name, display_name, file_name, relative_path, size_bytes) VALUES ('x','lic','n','d','f','p',0)",
        "INSERT INTO installed_models (id, license_id, name, display_name, file_name, relative_path, size_bytes, sha256) VALUES ('x','lic','n','d','f','p',10,'abc')",
        "INSERT INTO installed_models (id, license_id, name, display_name, file_name, relative_path, size_bytes, status) VALUES ('x','lic','n','d','f','p',10,'bogus')",
        "INSERT INTO installed_models (id, license_id, name, display_name, model_type, file_name, relative_path, size_bytes) VALUES ('x','lic','n','d','audio','f','p',10)",
        "INSERT INTO installed_models (id, license_id, name, display_name, file_name, relative_path, size_bytes, is_default) VALUES ('x','lic','n','d','f','p',10,2)",

        // licenses
        "INSERT INTO licenses (id, name, commercial_use) VALUES ('l2','other','maybe')",
        "INSERT INTO licenses (id, name, attribution_required) VALUES ('l2','other',5)",

        // documents
        $"INSERT INTO documents (id, display_name, file_type, size_bytes, content_hash, original_path) VALUES ('x','n','exe',10,'{Hash64}','p')",
        "INSERT INTO documents (id, display_name, file_type, size_bytes, content_hash, original_path) VALUES ('x','n','txt',10,'tooshort','p')",
        $"INSERT INTO documents (id, display_name, file_type, size_bytes, content_hash, original_path, status) VALUES ('x','n','txt',10,'{Hash64}','p','bogus')",
        $"INSERT INTO documents (id, display_name, file_type, size_bytes, content_hash, original_path) VALUES ('x','n','txt',-1,'{Hash64}','p')"
    };

    [Theory]
    [MemberData(nameof(InvalidStatements))]
    public void Invalid_values_are_rejected_by_check_constraints(string sql)
    {
        using var db = new TestDatabase();
        db.InsertLicense("lic");
        db.InsertConversation("c1");

        SqliteCodes.AssertFails(SqliteCodes.Check, () => db.Execute(sql));
    }

    [Fact]
    public void Missing_required_values_are_rejected_by_not_null()
    {
        using var db = new TestDatabase();

        SqliteCodes.AssertFails(
            SqliteCodes.NotNull,
            () => db.Execute("INSERT INTO conversations (id, title) VALUES ('c1', NULL)"));
    }

    [Fact]
    public void Duplicate_ids_are_rejected_by_the_primary_key()
    {
        using var db = new TestDatabase();
        db.InsertConversation("c1");

        SqliteCodes.AssertFails(SqliteCodes.PrimaryKey, () => db.InsertConversation("c1"));
    }
}
