namespace OfflineAIAssistant.Services.Inference;

/// <summary>A problem running the AI engine, with a message that is safe to show to the user.</summary>
public sealed class InferenceException : Exception
{
    public InferenceException(string message, Exception? inner = null) : base(message, inner)
    {
    }
}
