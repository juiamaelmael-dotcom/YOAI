namespace OfflineAIAssistant.Services.Inference;

/// <summary>The model failed the safety checks that run before loading.</summary>
public sealed class ModelNotLoadableException : Exception
{
    public ModelNotLoadableException(IReadOnlyList<string> reasons, IReadOnlyList<string> warnings)
        : base(string.Join(" ", reasons))
    {
        Reasons = reasons;
        Warnings = warnings;
    }

    public IReadOnlyList<string> Reasons { get; }
    public IReadOnlyList<string> Warnings { get; }
}
