using System.Text;
using OfflineAIAssistant.Models;

namespace OfflineAIAssistant.Services.Rag;

/// <param name="UserTurn">The text that replaces the user's message for this one question: instructions, numbered excerpts, then the question.</param>
/// <param name="UsedPassages">The passages that made it into the prompt, in the order of their numbers [1], [2], ...</param>
public sealed record RagPrompt(string UserTurn, IReadOnlyList<RetrievedPassage> UsedPassages);

/// <summary>
/// Builds the prompt for a question that should be answered from documents, and the "Sources" line shown under the reply.
/// The excerpts are numbered so the reader can match them to the Sources line. The model is not asked to cite them: a small model copied "[1]" into unrelated answers.
/// </summary>
public static class RagPromptBuilder
{
    /// <summary>
    /// About 300 tokens. The phone reads roughly 6 to 7 tokens per second, so every 100 tokens of excerpts
    /// adds about 15 seconds before the first word. With the usual 1000-character passages this means one passage per question.
    /// </summary>
    public const int DefaultMaxContextChars = 1200;

    /// <summary>Returns null when there is nothing to add (no usable passages).</summary>
    /// <param name="passages">Best first.</param>
    public static RagPrompt? Build(string question, IReadOnlyList<RetrievedPassage> passages, int maxContextChars = DefaultMaxContextChars)
    {
        ArgumentNullException.ThrowIfNull(question);
        ArgumentNullException.ThrowIfNull(passages);

        var used = new List<RetrievedPassage>();
        var excerpts = new StringBuilder();
        var remaining = maxContextChars;
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var passage in passages)
        {
            var content = passage.Content.Trim();
            if (content.Length == 0 || !seen.Add(content))
            {
                continue;   // empty or the same text twice
            }

            var header = $"[{used.Count + 1}] {Describe(passage)}\n";
            var needed = header.Length + content.Length + 2;

            if (needed > remaining)
            {
                if (used.Count > 0)
                {
                    break;   // keep only whole passages after the first one
                }

                // The best passage alone is longer than the budget: cut it at a word boundary.
                content = Shorten(content, Math.Max(remaining - header.Length - 2, 0));
                if (content.Length == 0)
                {
                    continue;
                }
            }

            excerpts.Append(header).Append(content).Append("\n\n");
            remaining -= header.Length + content.Length + 2;
            used.Add(passage with { Content = content });
        }

        if (used.Count == 0)
        {
            return null;
        }

        var turn =
            "Answer using these excerpts from the user's documents. " +
            "If they do not contain the answer, say so.\n\n" +
            excerpts +
            "Question: " + question;

        return new RagPrompt(turn, used);
    }

    /// <summary>For example: "Sources: [1] biology.txt · [2] guide.pdf, page 7". Empty if nothing was used.</summary>
    public static string FormatSources(IReadOnlyList<RetrievedPassage> used) =>
        used.Count == 0
            ? string.Empty
            : "Sources: " + string.Join(" · ", used.Select((passage, i) => $"[{i + 1}] {Describe(passage)}"));

    /// <summary>Replaces the text of the last user turn (the question) and keeps everything before it.</summary>
    public static IReadOnlyList<ChatTurn> ReplaceLastUserTurn(IReadOnlyList<ChatTurn> turns, string content)
    {
        if (turns.Count == 0 || turns[^1].Role != DBValues.MessageRole.User)
        {
            throw new ArgumentException("The conversation must end with a user turn.", nameof(turns));
        }

        var result = turns.ToList();
        result[^1] = result[^1] with { Content = content };
        return result;
    }

    private static string Describe(RetrievedPassage passage) =>
        passage.PageNumber is { } page ? $"{passage.DocumentName}, page {page}" : passage.DocumentName;

    private static string Shorten(string text, int maxChars)
    {
        if (text.Length <= maxChars)
        {
            return text;
        }

        if (maxChars <= 0)
        {
            return string.Empty;
        }

        var cut = maxChars;
        var lastSpace = text.LastIndexOf(' ', cut - 1);
        if (lastSpace > maxChars / 2)
        {
            cut = lastSpace;
        }

        if (cut > 0 && char.IsHighSurrogate(text[cut - 1]))
        {
            cut--;
        }

        return text[..cut].TrimEnd() + "…";
    }
}
