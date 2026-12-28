using System.Text;
using OfflineAIAssistant.Services.ModelManagement;
using Xunit;

namespace OfflineAIAssistant.Tests;

public class Sha256VerifierTests
{
    // The SHA-256 of the three characters "abc" is a standard published test value.
    private const string AbcHash = "BA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD";

    [Fact]
    public async Task Computes_the_known_hash_of_a_small_file()
    {
        using var dir = new TempDirectory();
        var path = dir.Combine("abc.txt");
        await File.WriteAllBytesAsync(path, Encoding.ASCII.GetBytes("abc"));

        var hash = await Sha256Verifier.ComputeHexAsync(path);

        Assert.Equal(AbcHash, hash);
    }

    [Fact]
    public async Task Reports_progress_up_to_one()
    {
        using var dir = new TempDirectory();
        var path = dir.Combine("data.bin");
        await File.WriteAllBytesAsync(path, new byte[3 * 1024 * 1024]);
        var progress = new ListProgress<double>();

        await Sha256Verifier.ComputeHexAsync(path, progress);

        Assert.NotEmpty(progress.Reports);
        Assert.Equal(1.0, progress.Reports[^1]);
    }

    [Fact]
    public void Matching_ignores_letter_case()
    {
        Assert.True(Sha256Verifier.Matches(AbcHash, AbcHash.ToLowerInvariant()));
        Assert.False(Sha256Verifier.Matches(AbcHash, new string('0', 64)));
    }
}
