using System.Security.Cryptography;
using System.Text;

namespace OfflineAIAssistant.Services.Memory;

/// <summary>Cleaning and comparing the text of memories.</summary>
public static class MemoryText
{
    public const int MaxLength = 500;

    /// <summary>Trims the text and turns every run of spaces and line breaks into one space.</summary>
    public static string Clean(string? text) =>
        string.IsNullOrWhiteSpace(text)
            ? string.Empty
            : string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    /// <summary>
    /// A form of the text for comparing: lower case, only letters and numbers, single spaces.
    /// "I live in Davao." and "i live in DAVAO" have the same key.
    /// </summary>
    public static string Key(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(text.Length);
        var lastWasSpace = true;
        foreach (var c in text)
        {
            if (char.IsLetterOrDigit(c))
            {
                builder.Append(char.ToLowerInvariant(c));
                lastWasSpace = false;
            }
            else if (!lastWasSpace)
            {
                builder.Append(' ');
                lastWasSpace = true;
            }
        }

        return builder.ToString().TrimEnd();
    }

    /// <summary>SHA-256 of the key, as 64 upper-case hex characters. Equal keys give equal hashes.</summary>
    public static string Hash(string? text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Key(text))));

    /// <summary>The words of the key.</summary>
    public static HashSet<string> Words(string? text) =>
        Key(text).Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
}
