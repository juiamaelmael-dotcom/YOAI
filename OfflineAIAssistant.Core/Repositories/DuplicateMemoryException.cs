namespace OfflineAIAssistant.Repositories;

/// <summary>The same fact is already stored in the same place (the UNIQUE dedupe index refused it).</summary>
public sealed class DuplicateMemoryException : Exception
{
    public DuplicateMemoryException(Exception? inner = null)
        : base("That is already remembered.", inner)
    {
    }
}
