namespace OfflineAIAssistant.Services.Chat;

/// <summary>Creates and cleans up conversation titles. The database requires a non-empty title.</summary>
public static class ConversationTitle
{
    public const string Default = "New conversation";
    public const int GeneratedMaxLength = 40;
    public const int RenameMaxLength = 80;

    /// <summary>Makes a short title from the first message: whitespace collapsed, cut at a word boundary, "…" added when shortened.</summary>
    public static string FromFirstMessage(string? text, int maxLength = GeneratedMaxLength)
    {
        var clean = CollapseWhitespace(text);
        if (clean.Length == 0)
        {
            return Default;
        }

        if (clean.Length <= maxLength)
        {
            return clean;
        }

        var cut = maxLength;

        // If the cut falls in the middle of a word, step back to the previous space (when that does not lose too much).
        if (clean[cut] != ' ')
        {
            var lastSpace = clean.LastIndexOf(' ', cut - 1);
            if (lastSpace > maxLength / 2)
            {
                cut = lastSpace;
            }
        }

        cut = AvoidSplittingSurrogatePair(clean, cut);
        return clean[..cut].TrimEnd() + "…";
    }

    /// <summary>Cleans a title typed by the user. Returns null when nothing is left. Long titles are cut without "…".</summary>
    public static string? Normalize(string? text, int maxLength = RenameMaxLength)
    {
        var clean = CollapseWhitespace(text);
        if (clean.Length == 0)
        {
            return null;
        }

        if (clean.Length > maxLength)
        {
            clean = clean[..AvoidSplittingSurrogatePair(clean, maxLength)].TrimEnd();
        }

        return clean;
    }

    private static string CollapseWhitespace(string? text) =>
        string.IsNullOrWhiteSpace(text)
            ? string.Empty
            : string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    private static int AvoidSplittingSurrogatePair(string text, int cut) =>
        cut > 0 && cut < text.Length && char.IsHighSurrogate(text[cut - 1]) ? cut - 1 : cut;
}
