using OfflineAIAssistant.Models;
using OfflineAIAssistant.Repositories;

namespace OfflineAIAssistant.Services.Memory;

public sealed class MemoryService : IMemoryService
{
    /// <summary>A "forget" phrase matches a memory when at least this share of its words appears in the memory.</summary>
    private const double MatchShare = 0.8;

    private readonly IMemoryRepository _repository;

    public MemoryService(IMemoryRepository repository)
    {
        _repository = repository;
    }

    public async Task<MemoryEntry> AddAsync(
        string scope,
        string? conversationId,
        string content,
        string source = MemorySource.User,
        CancellationToken cancellationToken = default)
    {
        ValidateScope(scope, conversationId);
        var clean = ValidateContent(content);

        try
        {
            return await _repository.AddAsync(
                new NewMemory(scope, conversationId, clean, MemoryText.Hash(clean), source), cancellationToken);
        }
        catch (DuplicateMemoryException ex)
        {
            throw new MemoryException(MemoryError.Duplicate, "That is already remembered.", ex);
        }
    }

    public async Task<MemoryEntry> UpdateAsync(string id, string content, CancellationToken cancellationToken = default)
    {
        var clean = ValidateContent(content);

        try
        {
            if (!await _repository.UpdateContentAsync(id, clean, MemoryText.Hash(clean), cancellationToken))
            {
                throw new MemoryException(MemoryError.NotFound, "That memory no longer exists.");
            }
        }
        catch (DuplicateMemoryException ex)
        {
            throw new MemoryException(MemoryError.Duplicate, "Something with the same meaning is already remembered.", ex);
        }

        return await _repository.GetAsync(id, cancellationToken)
               ?? throw new MemoryException(MemoryError.NotFound, "That memory no longer exists.");
    }

    public Task<bool> SetEnabledAsync(string id, bool enabled, CancellationToken cancellationToken = default) =>
        _repository.SetEnabledAsync(id, enabled, cancellationToken);

    public Task<bool> DeleteAsync(string id, CancellationToken cancellationToken = default) =>
        _repository.DeleteAsync(id, cancellationToken);

    public Task<int> DeleteAllAsync(string scope, string? conversationId, CancellationToken cancellationToken = default)
    {
        ValidateScope(scope, conversationId);
        return _repository.DeleteAllAsync(scope, conversationId, cancellationToken);
    }

    public Task<IReadOnlyList<MemoryEntry>> ListAsync(string? conversationId, CancellationToken cancellationToken = default) =>
        _repository.ListAsync(conversationId, cancellationToken);

    public async Task<IReadOnlyList<MemoryEntry>> FindMatchesAsync(
        string text, string? conversationId, CancellationToken cancellationToken = default)
    {
        var wanted = MemoryText.Words(text);
        if (wanted.Count == 0)
        {
            return [];
        }

        var entries = await _repository.ListAsync(conversationId, cancellationToken);
        return entries
            .Select(entry =>
            {
                var words = MemoryText.Words(entry.Content);
                return (Entry: entry, Share: (double)wanted.Count(word => words.Contains(word)) / wanted.Count);
            })
            .Where(match => match.Share >= MatchShare)
            .OrderByDescending(match => match.Share)
            .ThenByDescending(match => match.Entry.CreatedAt)
            .Select(match => match.Entry)
            .ToList();
    }

    public async Task<string?> BuildPromptBlockAsync(
        string? conversationId,
        int maxChars = MemoryPromptBuilder.DefaultMaxChars,
        CancellationToken cancellationToken = default) =>
        MemoryPromptBuilder.Build(await _repository.ListAsync(conversationId, cancellationToken), maxChars);

    private static void ValidateScope(string scope, string? conversationId)
    {
        var valid = scope == MemoryScope.Global
            ? conversationId is null
            : scope == MemoryScope.Conversation && !string.IsNullOrEmpty(conversationId);

        if (!valid)
        {
            throw new MemoryException(
                MemoryError.InvalidScope,
                "Global memory has no conversation, and conversation memory needs one.");
        }
    }

    private static string ValidateContent(string content)
    {
        var clean = MemoryText.Clean(content);
        if (MemoryText.Key(clean).Length == 0)
        {
            throw new MemoryException(MemoryError.Empty, "A memory needs some text (at least one letter or number).");
        }

        if (clean.Length > MemoryText.MaxLength)
        {
            throw new MemoryException(
                MemoryError.TooLong, $"A memory can have at most {MemoryText.MaxLength} characters. This one has {clean.Length}.");
        }

        return clean;
    }
}
