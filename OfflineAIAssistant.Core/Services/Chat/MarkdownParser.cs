using System.Text;

namespace OfflineAIAssistant.Services.Chat;

[Flags]
public enum MarkdownStyle
{
    None = 0,
    Bold = 1,
    Italic = 2,
    Code = 4,
    Heading = 8,
}

/// <summary>A piece of text that is shown with one style.</summary>
public sealed record MarkdownRun(string Text, MarkdownStyle Style);

/// <summary>
/// A small Markdown reader for chat replies. It understands what small chat models actually write:
/// **bold**, *italic* / _italic_, `code`, code blocks (```), # headings, - bullets, [text](link) and \* escapes.
/// Anything it does not understand, and any marker that is not closed yet (a reply that is still being written), stays as plain text.
/// </summary>
public static class MarkdownParser
{
    public static IReadOnlyList<MarkdownRun> Parse(string? text)
    {
        var runs = new List<MarkdownRun>();
        if (string.IsNullOrEmpty(text))
        {
            return runs;
        }

        var lines = text.Replace("\r\n", "\n").Split('\n');
        var inFence = false;

        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            var isLast = i == lines.Length - 1;

            if (line.TrimStart().StartsWith("```", StringComparison.Ordinal))
            {
                inFence = !inFence;   // the fence lines themselves are not shown
                continue;
            }

            if (inFence)
            {
                Add(runs, line + (isLast ? string.Empty : "\n"), MarkdownStyle.Code);
                continue;
            }

            ParseLine(line, runs);

            if (!isLast)
            {
                Add(runs, "\n", MarkdownStyle.None);
            }
        }

        return runs;
    }

    private static void ParseLine(string line, List<MarkdownRun> runs)
    {
        var trimmed = line.TrimStart();

        // Heading: "# Title"
        var hashes = 0;
        while (hashes < trimmed.Length && trimmed[hashes] == '#')
        {
            hashes++;
        }

        if (hashes is >= 1 and <= 6 && hashes < trimmed.Length && trimmed[hashes] == ' ')
        {
            ParseInline(trimmed[(hashes + 1)..].Trim(), MarkdownStyle.Heading, runs);
            return;
        }

        // Bullet: "- item", "* item", "+ item"
        if (trimmed.Length > 2 && trimmed[0] is '-' or '*' or '+' && trimmed[1] == ' ')
        {
            var indent = line.Length - trimmed.Length;
            Add(runs, new string(' ', Math.Min(indent, 6)) + "• ", MarkdownStyle.None);
            ParseInline(trimmed[2..], MarkdownStyle.None, runs);
            return;
        }

        // Quote: "> text"
        if (trimmed.StartsWith("> ", StringComparison.Ordinal))
        {
            ParseInline(trimmed[2..], MarkdownStyle.None, runs);
            return;
        }

        ParseInline(line, MarkdownStyle.None, runs);
    }

    private static void ParseInline(string s, MarkdownStyle style, List<MarkdownRun> runs)
    {
        var plain = new StringBuilder();

        void FlushPlain()
        {
            if (plain.Length > 0)
            {
                Add(runs, plain.ToString(), style);
                plain.Clear();
            }
        }

        var i = 0;
        while (i < s.Length)
        {
            var c = s[i];

            // Escape: \* shows a star
            if (c == '\\' && i + 1 < s.Length && "\\`*_[]()#+-.!>".IndexOf(s[i + 1]) >= 0)
            {
                plain.Append(s[i + 1]);
                i += 2;
                continue;
            }

            // `code`
            if (c == '`')
            {
                var end = s.IndexOf('`', i + 1);
                if (end > i + 1)
                {
                    FlushPlain();
                    Add(runs, s.Substring(i + 1, end - i - 1), style | MarkdownStyle.Code);
                    i = end + 1;
                    continue;
                }
            }

            // **bold** / __bold__ and *italic* / _italic_
            if (c is '*' or '_')
            {
                var isDouble = i + 1 < s.Length && s[i + 1] == c;
                var length = isDouble ? 2 : 1;

                if (CanOpen(s, i, length))
                {
                    var end = FindClose(s, i + length, c, length);
                    if (end > 0)
                    {
                        FlushPlain();
                        var inner = s.Substring(i + length, end - (i + length));
                        ParseInline(inner, style | (isDouble ? MarkdownStyle.Bold : MarkdownStyle.Italic), runs);
                        i = end + length;
                        continue;
                    }
                }
            }

            // [text](link): keep the text
            if (c == '[')
            {
                var close = s.IndexOf("](", i + 1, StringComparison.Ordinal);
                if (close > i + 1)
                {
                    var endParen = s.IndexOf(')', close + 2);
                    if (endParen > 0)
                    {
                        FlushPlain();
                        ParseInline(s.Substring(i + 1, close - i - 1), style, runs);
                        i = endParen + 1;
                        continue;
                    }
                }
            }

            plain.Append(c);
            i++;
        }

        FlushPlain();
    }

    /// <summary>A marker opens emphasis only if text follows it directly (so "2 * 3" stays plain), and "_" never inside a word.</summary>
    private static bool CanOpen(string s, int index, int length)
    {
        var next = index + length;
        if (next >= s.Length || char.IsWhiteSpace(s[next]))
        {
            return false;
        }

        return s[index] != '_' || index == 0 || !char.IsLetterOrDigit(s[index - 1]);
    }

    /// <summary>Finds the closing marker, or -1. The text before it must not end with a space.</summary>
    private static int FindClose(string s, int from, char marker, int length)
    {
        for (var j = from + 1; j < s.Length; j++)
        {
            if (s[j] != marker || char.IsWhiteSpace(s[j - 1]))
            {
                continue;
            }

            if (length == 2)
            {
                if (j + 1 < s.Length && s[j + 1] == marker)
                {
                    return j;
                }

                continue;
            }

            var nextIsMarker = j + 1 < s.Length && s[j + 1] == marker;
            var previousIsMarker = s[j - 1] == marker;
            var insideWord = marker == '_' && j + 1 < s.Length && char.IsLetterOrDigit(s[j + 1]);
            if (!nextIsMarker && !previousIsMarker && !insideWord)
            {
                return j;
            }
        }

        return -1;
    }

    /// <summary>Appends a run, joining it with the previous one when the style is the same.</summary>
    private static void Add(List<MarkdownRun> runs, string text, MarkdownStyle style)
    {
        if (text.Length == 0)
        {
            return;
        }

        if (runs.Count > 0 && runs[^1].Style == style)
        {
            runs[^1] = runs[^1] with { Text = runs[^1].Text + text };
        }
        else
        {
            runs.Add(new MarkdownRun(text, style));
        }
    }
}
