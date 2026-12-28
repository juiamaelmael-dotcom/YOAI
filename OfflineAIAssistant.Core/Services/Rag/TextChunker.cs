namespace OfflineAIAssistant.Services.Rag;

/// <param name="TargetChars">Maximum chunk length in characters (about 4 characters per token, so 1000 is roughly 250 tokens).</param>
/// <param name="OverlapChars">How far a chunk reaches back into the previous one, so a sentence on a boundary is not lost.</param>
public sealed record ChunkingOptions(int TargetChars = 1000, int OverlapChars = 150);

public sealed record TextChunk(int Index, string Content, int CharStart, int CharEnd, int? PageNumber);

/// <summary>
/// Cuts a document's text into overlapping chunks.
/// - A chunk never crosses a PDF page (pages are separated by a form feed character).
/// - Cuts prefer paragraph breaks, then sentence ends, then line breaks, then spaces; only text without any of these is cut hard.
/// - Offsets always point into the original text, so text[CharStart..CharEnd] equals Content.
/// </summary>
public static class TextChunker
{
    public const char PageSeparator = '\f';

    /// <param name="paged">True for PDF text, where '\f' separates pages and page numbers are recorded.</param>
    public static IEnumerable<TextChunk> Split(string text, bool paged, ChunkingOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        options ??= new ChunkingOptions();

        if (options.TargetChars < 200)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "TargetChars must be at least 200.");
        }

        if (options.OverlapChars < 0 || options.OverlapChars >= options.TargetChars / 2)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "OverlapChars must be at least 0 and less than half of TargetChars.");
        }

        return SplitCore(text, paged, options);
    }

    private static IEnumerable<TextChunk> SplitCore(string text, bool paged, ChunkingOptions options)
    {
        var index = 0;
        var pageNumber = 1;
        var segmentStart = 0;

        while (segmentStart <= text.Length)
        {
            var segmentEnd = paged ? text.IndexOf(PageSeparator, segmentStart) : -1;
            if (segmentEnd < 0)
            {
                segmentEnd = text.Length;
            }

            foreach (var (start, end) in SplitSegment(text, segmentStart, segmentEnd, options))
            {
                yield return new TextChunk(index++, text[start..end], start, end, paged ? pageNumber : null);
            }

            if (segmentEnd >= text.Length)
            {
                yield break;
            }

            segmentStart = segmentEnd + 1;
            pageNumber++;
        }
    }

    private static IEnumerable<(int Start, int End)> SplitSegment(string text, int from, int to, ChunkingOptions options)
    {
        var position = from;

        while (true)
        {
            while (position < to && char.IsWhiteSpace(text[position]))
            {
                position++;
            }

            if (position >= to)
            {
                yield break;
            }

            var end = to - position > options.TargetChars
                ? FindBreak(text, position, position + options.TargetChars, options.TargetChars)
                : to;

            var trimmedEnd = end;
            while (trimmedEnd > position && char.IsWhiteSpace(text[trimmedEnd - 1]))
            {
                trimmedEnd--;
            }

            yield return (position, trimmedEnd);

            if (end >= to || IsBlank(text, end, to))
            {
                yield break;
            }

            position = AlignToWordStart(text, end - options.OverlapChars, end);
        }
    }

    /// <summary>Finds where to end a chunk that starts at <paramref name="start"/> and may not be longer than <paramref name="limit"/>.</summary>
    private static int FindBreak(string text, int start, int limit, int target)
    {
        var lower = start + target / 2;
        var paragraph = -1;
        var sentence = -1;
        var line = -1;
        var space = -1;

        for (var i = limit; i > lower; i--)
        {
            var previous = text[i - 1];

            if (paragraph < 0 && previous == '\n' && i >= 2 && text[i - 2] == '\n')
            {
                paragraph = i;
            }

            if (sentence < 0 && IsSentenceEnd(previous) && i < text.Length && char.IsWhiteSpace(text[i]))
            {
                sentence = i;
            }

            if (line < 0 && previous == '\n')
            {
                line = i;
            }

            if (space < 0 && char.IsWhiteSpace(previous))
            {
                space = i;
            }

            if (paragraph >= 0)
            {
                break;   // the best kind of break, found closest to the limit
            }
        }

        foreach (var candidate in new[] { paragraph, sentence, line, space })
        {
            if (candidate > lower)
            {
                return candidate;
            }
        }

        // No break at all (for example a very long unbroken string): cut hard, but never inside an emoji or other surrogate pair.
        return char.IsHighSurrogate(text[limit - 1]) ? limit - 1 : limit;
    }

    private static bool IsSentenceEnd(char c) => c is '.' or '!' or '?' or '…' or '。' or '！' or '？';

    /// <summary>Moves a chunk start that falls inside a word forward to the next whitespace, so chunks begin at word boundaries.</summary>
    private static int AlignToWordStart(string text, int candidate, int end)
    {
        if (candidate <= 0 || candidate >= end)
        {
            return Math.Max(candidate, 0);
        }

        if (char.IsWhiteSpace(text[candidate]) || char.IsWhiteSpace(text[candidate - 1]))
        {
            return candidate;
        }

        var i = candidate;
        while (i < end && !char.IsWhiteSpace(text[i]))
        {
            i++;
        }

        if (i < end)
        {
            return i;
        }

        // The whole overlap is one unbroken word: keep the cut, but not inside a surrogate pair.
        return char.IsLowSurrogate(text[candidate]) ? candidate + 1 : candidate;
    }

    private static bool IsBlank(string text, int from, int to)
    {
        for (var i = from; i < to; i++)
        {
            if (!char.IsWhiteSpace(text[i]))
            {
                return false;
            }
        }

        return true;
    }
}
