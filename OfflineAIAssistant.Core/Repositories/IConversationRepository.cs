using OfflineAIAssistant.Models;

namespace OfflineAIAssistant.Repositories;

public interface IConversationRepository
{
    Task AddAsync(Conversation conversation, CancellationToken cancellationToken = default);
    Task<Conversation?> GetByIdAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>Most recently updated first.</summary>
    Task<IReadOnlyList<Conversation>> ListAsync(CancellationToken cancellationToken = default);

    Task<bool> RenameAsync(string id, string title, CancellationToken cancellationToken = default);
    Task<bool> SetModelAsync(string id, string? modelId, CancellationToken cancellationToken = default);

    /// <summary>Also deletes the conversation's messages (CASCADE).</summary>
    Task<bool> DeleteAsync(string id, CancellationToken cancellationToken = default);
}
