using OfflineAIAssistant.Models;

namespace OfflineAIAssistant.Services.Memory;

/// <summary>
/// Carries out "Remember ..." and "Forget ..." messages and writes the replies the user sees.
/// The AI model is not involved, so these commands are instant and work even when no chat model is installed.
/// Forgetting is split in two steps so the screen can ask for confirmation in between.
/// </summary>
public sealed class MemoryCommandHandler
{
    public const string MemoryOff = "Memory is switched off, so I did not save that. You can turn it on in Settings, under Memory.";
    public const string NothingToForget = "I could not find anything like that in my memory.";
    public const string Kept = "Okay, I will keep it.";

    private const int MaxListed = 5;

    private readonly IMemoryService _memory;

    public MemoryCommandHandler(IMemoryService memory)
    {
        _memory = memory;
    }

    /// <summary>Saves the fact and returns the reply.</summary>
    public async Task<string> RememberAsync(MemoryCommand command, string conversationId, CancellationToken cancellationToken = default)
    {
        if (command.Kind != MemoryCommandKind.Remember)
        {
            throw new ArgumentException("This is not a remember command.", nameof(command));
        }

        var thisChatOnly = command.Scope == MemoryScope.Conversation;

        try
        {
            var entry = await _memory.AddAsync(
                command.Scope,
                thisChatOnly ? conversationId : null,
                command.Text,
                MemorySource.User,
                cancellationToken);

            return thisChatOnly
                ? $"Okay, I will remember that in this chat: {entry.Content}"
                : $"Okay, I will remember that: {entry.Content}";
        }
        catch (MemoryException ex) when (ex.Error == MemoryError.Duplicate)
        {
            return "I already remember that.";
        }
        catch (MemoryException ex)
        {
            return ex.Message;
        }
    }

    /// <summary>The memories a "forget" message points at. Nothing is deleted yet.</summary>
    public Task<IReadOnlyList<MemoryEntry>> FindToForgetAsync(
        MemoryCommand command, string conversationId, CancellationToken cancellationToken = default) =>
        _memory.FindMatchesAsync(command.Text, conversationId, cancellationToken);

    /// <summary>Deletes the memories (after the user said yes) and returns the reply.</summary>
    public async Task<string> ForgetAsync(IReadOnlyList<MemoryEntry> entries, CancellationToken cancellationToken = default)
    {
        var deleted = 0;
        foreach (var entry in entries)
        {
            if (await _memory.DeleteAsync(entry.Id, cancellationToken))
            {
                deleted++;
            }
        }

        return deleted switch
        {
            0 => NothingToForget,
            1 => "Okay, I have forgotten that.",
            _ => $"Okay, I have forgotten {deleted} things.",
        };
    }

    /// <summary>The text of the confirmation question: the memories that would be deleted.</summary>
    public static string DescribeForConfirmation(IReadOnlyList<MemoryEntry> entries)
    {
        var lines = entries.Take(MaxListed).Select(entry =>
            entry.Scope == MemoryScope.Conversation ? $"- {entry.Content} (this chat only)" : $"- {entry.Content}");
        var text = string.Join("\n", lines);

        return entries.Count > MaxListed
            ? text + $"\n...and {entries.Count - MaxListed} more."
            : text;
    }
}
