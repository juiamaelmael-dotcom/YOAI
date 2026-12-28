using System.Text.RegularExpressions;
using OfflineAIAssistant.Models;

namespace OfflineAIAssistant.Services.Memory;

public enum MemoryCommandKind
{
    Remember,
    Forget,
}

/// <param name="Scope">MemoryScope.Global, or MemoryScope.Conversation for "remember for this chat ...".</param>
/// <param name="Text">What to remember or forget, cleaned.</param>
public sealed record MemoryCommand(MemoryCommandKind Kind, string Scope, string Text);

/// <summary>
/// Recognizes chat messages that are memory commands, so the app can handle them without asking the AI model:
///   "Remember that I live in Davao."          -> remember (global)
///   "Remember for this chat: the budget is 5k" -> remember (this conversation only)
///   "Forget that I live in Davao."            -> forget
/// A message only counts if it starts with the command and is not a question.
/// </summary>
public static partial class MemoryCommandParser
{
    [GeneratedRegex(@"^\s*(?:please\s+)?remember\s+for\s+this\s+(?:chat|conversation)\s*[:,-]?\s*(?:that\s+)?(?<text>.+)$",
        RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex RememberHere();

    [GeneratedRegex(@"^\s*(?:please\s+)?remember\b\s*(?:that\b|[:,-])?\s*(?<text>.+)$",
        RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex RememberGlobal();

    [GeneratedRegex(@"^\s*(?:please\s+)?forget\b\s+(?:about\s+)?(?:that\b\s*)?(?<text>.+)$",
        RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex Forget();

    /// <returns>The command, or null if the message is an ordinary message.</returns>
    public static MemoryCommand? Parse(string? message)
    {
        if (string.IsNullOrWhiteSpace(message) || message.TrimEnd().EndsWith('?'))
        {
            return null;
        }

        if (TryMatch(RememberHere(), message, out var text))
        {
            return new MemoryCommand(MemoryCommandKind.Remember, MemoryScope.Conversation, text);
        }

        if (TryMatch(RememberGlobal(), message, out text))
        {
            return new MemoryCommand(MemoryCommandKind.Remember, MemoryScope.Global, text);
        }

        if (TryMatch(Forget(), message, out text))
        {
            return new MemoryCommand(MemoryCommandKind.Forget, MemoryScope.Global, text);
        }

        return null;
    }

    /// <summary>"Remember that" or "forget it" on their own say nothing about what to remember or forget.</summary>
    private static readonly HashSet<string> EmptyPhrases = new(StringComparer.Ordinal) { "", "that", "it", "this", "them" };

    private static bool TryMatch(Regex regex, string message, out string text)
    {
        var match = regex.Match(message);
        text = match.Success ? MemoryText.Clean(match.Groups["text"].Value) : string.Empty;
        return match.Success && !EmptyPhrases.Contains(MemoryText.Key(text));
    }
}
