using OfflineAIAssistant.Services.Chat;

namespace OfflineAIAssistant.Helpers;

/// <summary>Turns parsed Markdown into the formatted text a Label can show.</summary>
public static class MarkdownFormatter
{
    private const double HeadingSize = 17;

    public static FormattedString Format(string? markdown)
    {
        var formatted = new FormattedString();

        foreach (var run in MarkdownParser.Parse(markdown))
        {
            var span = new Span { Text = run.Text };

            var attributes = FontAttributes.None;
            if (run.Style.HasFlag(MarkdownStyle.Bold) || run.Style.HasFlag(MarkdownStyle.Heading))
            {
                attributes |= FontAttributes.Bold;
            }

            if (run.Style.HasFlag(MarkdownStyle.Italic))
            {
                attributes |= FontAttributes.Italic;
            }

            span.FontAttributes = attributes;

            if (run.Style.HasFlag(MarkdownStyle.Code))
            {
                span.FontFamily = "monospace";
                var isDarkTheme = Application.Current?.RequestedTheme == AppTheme.Dark;
                span.BackgroundColor = Application.Current?.Resources.TryGetValue(
                    isDarkTheme ? "CodeSurfaceDark" : "CodeSurfaceLight",
                    out var codeSurface) == true
                        ? codeSurface as Color
                        : null;
            }

            if (run.Style.HasFlag(MarkdownStyle.Heading))
            {
                span.FontSize = HeadingSize;
            }

            formatted.Spans.Add(span);
        }

        return formatted;
    }
}
