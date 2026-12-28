using System.Text;

namespace OfflineAIAssistant.Services.Inference;

/// <summary>
/// Cleans the model's output as it streams: removes reasoning blocks, stray chat markers, and leading blank space.
/// Text can arrive in tiny pieces, so anything that might be the start of a marker is held back until it is clear.
/// </summary>
public sealed class StreamingTextFilter
{
    private const string ThinkOpen = "<think>";
    private const string ThinkClose = "</think>";

    private static readonly string[] Markers =
    {
        ThinkOpen,
        ThinkClose,
        "<|im_end|>",
        "<|im_start|>",
        "<|endoftext|>"
    };

    private readonly StringBuilder _pending = new();
    private bool _insideThink;
    private bool _trimLeadingWhitespace = true;

    /// <summary>Adds the next piece of model output and returns the text that is safe to show now.</summary>
    public string Push(string piece)
    {
        _pending.Append(piece);
        return Drain(flush: false);
    }

    /// <summary>Call when the output has ended. Returns whatever was being held back.</summary>
    public string Flush() => Drain(flush: true);

    private string Drain(bool flush)
    {
        var output = new StringBuilder();
        var text = _pending.ToString();
        _pending.Clear();

        while (text.Length > 0)
        {
            if (_insideThink)
            {
                var close = text.IndexOf(ThinkClose, StringComparison.Ordinal);
                if (close >= 0)
                {
                    text = text[(close + ThinkClose.Length)..];
                    _insideThink = false;
                    _trimLeadingWhitespace = true;
                    continue;
                }

                // Still reasoning: drop it, but keep a possible beginning of the closing tag.
                if (!flush)
                {
                    _pending.Append(PartialMarkerAtEnd(text, new[] { ThinkClose }));
                }

                break;
            }

            var (index, marker) = FindEarliestMarker(text);
            if (index >= 0)
            {
                Emit(output, text[..index]);
                text = text[(index + marker.Length)..];

                if (marker == ThinkOpen)
                {
                    _insideThink = true;
                }

                // Every other marker is simply dropped.
                continue;
            }

            // No complete marker: hold back anything that might be the start of one.
            var held = flush ? string.Empty : PartialMarkerAtEnd(text, Markers);
            Emit(output, text[..^held.Length]);
            _pending.Append(held);
            break;
        }

        return output.ToString();
    }

    private void Emit(StringBuilder output, string segment)
    {
        if (segment.Length == 0)
        {
            return;
        }

        if (_trimLeadingWhitespace)
        {
            segment = segment.TrimStart();
            if (segment.Length == 0)
            {
                return;
            }

            _trimLeadingWhitespace = false;
        }

        output.Append(segment);
    }

    private static (int Index, string Marker) FindEarliestMarker(string text)
    {
        var bestIndex = -1;
        var bestMarker = string.Empty;

        foreach (var marker in Markers)
        {
            var index = text.IndexOf(marker, StringComparison.Ordinal);
            if (index >= 0 && (bestIndex < 0 || index < bestIndex))
            {
                bestIndex = index;
                bestMarker = marker;
            }
        }

        return (bestIndex, bestMarker);
    }

    /// <summary>The longest ending of the text that is the beginning (but not all) of one of the markers.</summary>
    private static string PartialMarkerAtEnd(string text, IEnumerable<string> markers)
    {
        var best = 0;

        foreach (var marker in markers)
        {
            var longest = Math.Min(marker.Length - 1, text.Length);
            for (var length = longest; length > best; length--)
            {
                if (text.EndsWith(marker[..length], StringComparison.Ordinal))
                {
                    best = length;
                    break;
                }
            }
        }

        return best == 0 ? string.Empty : text[^best..];
    }
}
