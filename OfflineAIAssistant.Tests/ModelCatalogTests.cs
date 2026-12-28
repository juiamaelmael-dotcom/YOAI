using OfflineAIAssistant.Models;
using OfflineAIAssistant.Services.ModelManagement;
using Xunit;

namespace OfflineAIAssistant.Tests;

public class ModelCatalogTests
{
    [Fact]
    public void Entries_have_unique_ids_and_file_names()
    {
        Assert.Equal(ModelCatalog.All.Count, ModelCatalog.All.Select(e => e.Id).Distinct().Count());
        Assert.Equal(ModelCatalog.All.Count, ModelCatalog.All.Select(e => e.FileName).Distinct().Count());
    }

    [Fact]
    public void Every_checksum_is_64_hex_characters()
    {
        foreach (var entry in ModelCatalog.All)
        {
            Assert.Matches("^[0-9A-Fa-f]{64}$", entry.Sha256);
        }
    }

    [Fact]
    public void Every_download_uses_https_and_ends_with_the_file_name()
    {
        foreach (var entry in ModelCatalog.All)
        {
            var uri = new Uri(entry.DownloadUrl);
            Assert.Equal("https", uri.Scheme);
            Assert.EndsWith(entry.FileName, uri.AbsolutePath);
        }
    }

    [Fact]
    public void Every_entry_is_a_gguf_with_a_size_and_a_license()
    {
        foreach (var entry in ModelCatalog.All)
        {
            Assert.EndsWith(".gguf", entry.FileName);
            Assert.True(entry.SizeBytes > 0);
            Assert.False(string.IsNullOrWhiteSpace(entry.LicenseName));
            Assert.False(string.IsNullOrWhiteSpace(entry.LicenseUrl));
        }
    }

    [Fact]
    public void Entries_can_be_found_by_file_name_ignoring_letter_case()
    {
        var entry = ModelCatalog.All[0];

        Assert.Same(entry, ModelCatalog.FindByFileName(entry.FileName.ToUpperInvariant()));
        Assert.Null(ModelCatalog.FindByFileName("something-else.gguf"));
    }

    [Fact]
    public void The_default_model_is_the_fast_one()
    {
        Assert.Equal("Fast", ModelCatalog.Default.Label);
    }

    [Fact]
    public void Sizes_and_checksums_match_the_values_verified_on_the_test_files()
    {
        var fast = ModelCatalog.All.Single(e => e.Id == "qwen3.5-0.8b-q4_0");
        Assert.Equal(563036064, fast.SizeBytes);
        Assert.Equal("57D1997790D1744FBA5B40A7317DF71EA5E2ACEE28C47E78F0CCE39C0703F8CF", fast.Sha256);

        var balanced = ModelCatalog.All.Single(e => e.Id == "qwen3.5-2b-q4_k_m");
        Assert.Equal(1270808032, balanced.SizeBytes);
        Assert.Equal("0BFE35AFC9F05B7FAC3FA04925E051AC7939A42A8A17EA11AFC99701BEA826CC", balanced.Sha256);

        var advanced = ModelCatalog.All.Single(e => e.Id == "qwen3.5-4b-q4_k_m");
        Assert.Equal(2707513696, advanced.SizeBytes);
        Assert.Equal("25082A7DD3776CC3C741C6347D3BD04523F05796607B3FBC32FA3A25DFA1418C", advanced.Sha256);
    }

    [Fact]
    public void Entries_can_be_found_by_id_and_use_the_no_think_chat_format()
    {
        foreach (var entry in ModelCatalog.All)
        {
            Assert.Same(entry, ModelCatalog.FindById(entry.Id));
            Assert.Equal(PromptFormat.ChatMlNoThink, entry.PromptFormat);
        }

        Assert.Null(ModelCatalog.FindById("unknown"));
    }
}
