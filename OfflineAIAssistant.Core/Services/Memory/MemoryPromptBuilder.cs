using System.Text;
using OfflineAIAssistant.Models;

namespace OfflineAIAssistant.Services.Memory;

public static class MemoryPromptBuilder
{
    /// <summary>
    /// About 200 tokens. The phone reads roughly 6 tokens per second, so this costs about 30 seconds once per chat session
    /// (the chat remembers what it has read, as long as the memory text does not change between messages).
    /// </summary>
    public const int DefaultMaxChars = 800;

    private const string Header = "Things the user told you to remember (their own words):";

    /// <summary>
    /// Builds the memory text for the system prompt. Each fact is shown as the user wrote it, in quotes, so a small model
    /// understands that "I" and "my" mean the user. Disabled entries are left out. When there is not enough room, the newest
    /// entries win. The text does not depend on the question, so it stays the same from message to message.
    /// </summary>
    /// <returns>Null if nothing is left to remember.</returns>
    public static string? Build(IEnumerable<MemoryEntry> entries, int maxChars = DefaultMaxChars)
    {
        var chosen = new List<MemoryEntry>();
        var used = Header.Length;

        foreach (var entry in entries.Where(e => e.IsEnabled).OrderByDescending(e => e.CreatedAt).ThenByDescending(e => e.Id))
        {
            var line = entry.Content.Length + 5;   // line break, "- " and two quotation marks
            if (used + line > maxChars)
            {
                continue;   // a shorter, older entry may still fit
            }

            chosen.Add(entry);
            used += line;
        }

        if (chosen.Count == 0)
        {
            return null;
        }

        var builder = new StringBuilder(Header);
        foreach (var entry in chosen.OrderBy(e => e.CreatedAt).ThenBy(e => e.Id))
        {
            builder.Append("\n- \"").Append(entry.Content).Append('"');
        }

        return builder.ToString();
    }

    /// <summary>Puts the memory text after the base system prompt.</summary>
    public static string Compose(string basePrompt, string? memoryBlock) =>
        string.IsNullOrEmpty(memoryBlock) ? basePrompt : basePrompt + "\n\n" + memoryBlock;
}
