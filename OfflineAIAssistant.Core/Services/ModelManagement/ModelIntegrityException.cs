namespace OfflineAIAssistant.Services.ModelManagement;

public sealed class ModelIntegrityException : Exception
{
    public ModelIntegrityException(string expectedSha256, string actualSha256)
        : base("The downloaded file failed its integrity check.")
    {
        ExpectedSha256 = expectedSha256;
        ActualSha256 = actualSha256;
    }

    public string ExpectedSha256 { get; }
    public string ActualSha256 { get; }
}
