namespace OfflineAIAssistant.Data;

public sealed class MigrationException : Exception
{
    public MigrationException(int version, string message, Exception? inner = null)
        : base(message, inner)
    {
        Version = version;
    }

    /// <summary>The migration version that failed (or the database version that was rejected).</summary>
    public int Version { get; }
}