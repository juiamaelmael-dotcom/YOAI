using OfflineAIAssistant.Models;
using OfflineAIAssistant.Services.ModelManagement;
using OfflineAIAssistant.Services.Rag;
using Xunit;

namespace OfflineAIAssistant.Tests;

public class EmbeddingCatalogTests
{
    [Fact]
    public void The_nomic_entry_uses_the_verified_size_and_checksum()
    {
        var entry = ModelCatalog.FindById("nomic-embed-text-v1.5-q8_0");

        Assert.NotNull(entry);
        Assert.Equal(DBValues.ModelType.Embedding, entry!.ModelType);
        Assert.Equal(146146432, entry.SizeBytes);
        Assert.Equal("3E24342164B3D94991BA9692FDC0DD08E3FD7362E0AACC396A9A5C54A544C3B7", entry.Sha256);
        Assert.Equal("nomic-embed-text-v1.5.Q8_0.gguf", entry.FileName);
        Assert.Equal("Apache-2.0", entry.LicenseName);
    }

    [Fact]
    public void The_wizard_list_contains_only_chat_models_and_still_starts_with_the_fast_one()
    {
        Assert.All(ModelCatalog.ChatModels, entry => Assert.Equal(DBValues.ModelType.Chat, entry.ModelType));
        Assert.Equal("Fast", ModelCatalog.Default.Label);
        Assert.DoesNotContain(ModelCatalog.ChatModels, entry => entry.Id == "nomic-embed-text-v1.5-q8_0");
    }

    [Fact]
    public void The_embedding_list_contains_the_nomic_model()
    {
        Assert.Contains(ModelCatalog.EmbeddingModels, entry => entry.Id == "nomic-embed-text-v1.5-q8_0");
        Assert.All(ModelCatalog.EmbeddingModels, entry => Assert.Equal(DBValues.ModelType.Embedding, entry.ModelType));
    }

    [Fact]
    public void Importing_by_file_name_in_the_wizard_ignores_embedding_files()
    {
        Assert.Null(ModelCatalog.FindChatByFileName("nomic-embed-text-v1.5.Q8_0.gguf"));
        Assert.NotNull(ModelCatalog.FindByFileName("nomic-embed-text-v1.5.Q8_0.gguf"));
        Assert.NotNull(ModelCatalog.FindChatByFileName("QWEN3.5-0.8B-Q4_0.GGUF"));
    }

    [Fact]
    public void Every_embedding_model_has_a_profile_and_nomic_has_its_task_prefixes()
    {
        var nomic = EmbeddingProfiles.For("nomic-embed-text-v1.5-q8_0");

        Assert.Equal("search_query: ", nomic.QueryPrefix);
        Assert.Equal("search_document: ", nomic.DocumentPrefix);
        Assert.True(nomic.ContextSize >= 512);
        Assert.Equal(EmbeddingProfiles.Default, EmbeddingProfiles.For("unknown-model"));
    }
}
