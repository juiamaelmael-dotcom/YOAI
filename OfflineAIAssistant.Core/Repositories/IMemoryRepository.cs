using OfflineAIAssistant.Models;

namespace OfflineAIAssistant.Repositories;

public interface IMemoryRepository
{
    /// <exception cref="DuplicateMemoryException">The same fact is already stored in this place.</exception>
    Task<MemoryEntry> AddAsync(NewMemory memory, CancellationToken cancellationToken = default);

    Task<MemoryEntry?> GetAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>All global memories, plus the memories of the given conversation (if any), oldest first. Includes disabled ones.</summary>
    Task<IReadOnlyList<MemoryEntry>> ListAsync(string? conversationId, CancellationToken cancellationToken = default);

    /// <exception cref="DuplicateMemoryException">Another memory in the same place already has this text.</exception>
    Task<bool> UpdateContentAsync(string id, string content, string contentHash, CancellationToken cancellationToken = default);

    Task<bool> SetEnabledAsync(string id, bool enabled, CancellationToken cancellationToken = default);

    Task<bool> DeleteAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>Deletes all global memories (scope "global"), or all memories of one conversation (scope "conversation").</summary>
    Task<int> DeleteAllAsync(string scope, string? conversationId, CancellationToken cancellationToken = default);
}
