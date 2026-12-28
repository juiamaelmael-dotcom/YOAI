using OfflineAIAssistant.Services.Legal;
using OfflineAIAssistant.Services.ModelManagement;
using Xunit;

namespace OfflineAIAssistant.Tests;

public class LegalCatalogTests
{
    [Fact]
    public void Every_entry_names_a_license_and_has_a_secure_link()
    {
        foreach (var entry in LegalCatalog.Libraries.Concat(LegalCatalog.Models))
        {
            Assert.False(string.IsNullOrWhiteSpace(entry.Name));
            Assert.False(string.IsNullOrWhiteSpace(entry.License), $"{entry.Name} has no license.");
            Assert.StartsWith("https://", entry.Url);
            Assert.False(string.IsNullOrWhiteSpace(entry.Use), $"{entry.Name} has no description.");
        }
    }

    [Fact]
    public void Library_names_are_not_listed_twice()
    {
        var names = LegalCatalog.Libraries.Select(entry => entry.Name).ToList();

        Assert.Equal(names.Count, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Theory]
    [InlineData("LLamaSharp")]
    [InlineData("llama.cpp")]
    [InlineData("PdfPig")]
    [InlineData("Google ML Kit Text Recognition")]
    [InlineData("SQLite")]
    public void The_libraries_that_ship_in_the_app_are_listed(string name)
    {
        Assert.Contains(LegalCatalog.Libraries, entry => entry.Name == name);
    }

    [Fact]
    public void Every_downloadable_model_is_listed_with_the_license_of_the_catalog()
    {
        Assert.Equal(ModelCatalog.All.Count, LegalCatalog.Models.Count);
        foreach (var catalogEntry in ModelCatalog.All)
        {
            Assert.Contains(
                LegalCatalog.Models,
                notice => notice.Name.StartsWith(catalogEntry.DisplayName, StringComparison.Ordinal) && notice.License == catalogEntry.LicenseName);
        }
    }

    [Fact]
    public void Every_downloadable_model_has_a_license_that_allows_the_app_to_offer_it()
    {
        // The licenses were checked by hand (Phase 12). A new model with another license must be reviewed before it is added.
        var allowed = new[] { "Apache-2.0", "MIT" };

        Assert.All(ModelCatalog.All, entry => Assert.Contains(entry.LicenseName, allowed));
    }

    [Fact]
    public void The_privacy_points_state_the_main_facts()
    {
        var text = string.Join(" ", LegalCatalog.PrivacyPoints);

        Assert.Contains("only on this phone", text);
        Assert.Contains("Hugging Face", text);
        Assert.Contains("without an internet connection", text);
    }
}
