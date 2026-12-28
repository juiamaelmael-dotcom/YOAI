namespace OfflineAIAssistant.Services.ModelManagement;

/// <summary>A problem importing a model file, with a message that is safe to show to the user.</summary>
public sealed class ModelImportException : Exception
{
    public ModelImportException(string message, Exception? inner = null) : base(message, inner)
    {
    }
}
