using OfflineAIAssistant.Models;

namespace OfflineAIAssistant.Services.Memory;

public enum MemoryError
{
    Empty,
    TooLong,
    Duplicate,
    NotFound,
    InvalidScope,
}

/// <summary>A memory request that cannot be done. The message can be shown to the user.</summary>
public sealed class MemoryException : Exception
{
    public MemoryException(MemoryError error, string message, Exception? inner = null) : base(message, inner)
    {
        Error = error;
    }

    public MemoryError Error { get; }
}

public interface IMemoryService
{
    /// <exception cref="MemoryException">Empty, too long, a duplicate, or the scope and conversation do not fit together.</exception>
    Task<MemoryEntry> AddAsync(
        string scope,
        string? conversationId,
        string content,
        string source = MemorySource.User,
        CancellationToken cancellationToken = default);

    /// <exception cref="MemoryException">Not found, empty, too long, or a duplicate.</exception>
    Task<MemoryEntry> UpdateAsync(string id, string content, CancellationToken cancellationToken = default);

    Task<bool> SetEnabledAsync(string id, bool enabled, CancellationToken cancellationToken = default);

    Task<bool> DeleteAsync(string id, CancellationToken cancellationToken = default);

    Task<int> DeleteAllAsync(string scope, string? conversationId, CancellationToken cancellationToken = default);

    /// <summary>All global memories plus the memories of one conversation, oldest first, including disabled ones.</summary>
    Task<IReadOnlyList<MemoryEntry>> ListAsync(string? conversationId, CancellationToken cancellationToken = default);

    /// <summary>Memories that say what the text says, for "forget that ..." requests. Best match first.</summary>
    Task<IReadOnlyList<MemoryEntry>> FindMatchesAsync(string text, string? conversationId, CancellationToken cancellationToken = default);

    /// <summary>The text to add to the system prompt, or null if there is nothing enabled to remember.</summary>
    Task<string?> BuildPromptBlockAsync(
        string? conversationId,
        int maxChars = MemoryPromptBuilder.DefaultMaxChars,
        CancellationToken cancellationToken = default);
}
