using System.Text;
using CyberPDF.Common.I18n;

namespace CyberPDF.Common.Settings;

/// <summary>
/// Formats a document's local annotations as a standalone Markdown file that
/// can be shared without touching the PDF. Sections are separated so callers
/// can export highlights, bookmarks or both.
/// </summary>
public static class AnnotationExporter
{
    private static (string Open, string Close) QuoteMarks => Strings.Current.Code switch
    {
        "de" => ("\u201e", "\u201c"),
        "es" or "fr" or "it" => ("\u00ab", "\u00bb"),
        _ => ("\u201c", "\u201d"),
    };

    public static string BuildMarkdown(
        string documentTitle,
        DocumentAnnotations annotations,
        bool includeHighlights,
        bool includeBookmarks)
    {
        ArgumentNullException.ThrowIfNull(annotations);

        var title = string.IsNullOrWhiteSpace(documentTitle)
            ? Strings.Get("AppTitle")
            : EscapeInline(documentTitle);
        var builder = new StringBuilder();
        builder.Append("# ")
            .Append(Strings.Get("ExportAnnotationsFileTitle"))
            .Append(": ")
            .Append(title)
            .Append("\n\n");
        builder.Append(Strings.Get("ExportAnnotationsFileIntro")).Append("\n\n");

        var wroteSection = false;
        if (includeHighlights && annotations.Highlights.Count > 0)
        {
            builder.Append("## ")
                .Append(Strings.Get("ExportAnnotationsHighlightsHeading"))
                .Append("\n\n");
            var quotes = QuoteMarks;
            foreach (var highlight in annotations.Highlights
                .OrderBy(h => h.PageIndex)
                .ThenBy(h => h.Start)
                .ThenBy(h => h.Length)
                .ThenBy(h => h.Snippet, StringComparer.Ordinal))
            {
                var pageLabel = Strings.Format("BookmarkPageLabel", highlight.PageIndex + 1);
                var colorLabel = Strings.Get(HighlightColorKey(highlight.Color));
                var snippet = string.IsNullOrWhiteSpace(highlight.Snippet)
                    ? "…"
                    : EscapeInline(highlight.Snippet);
                builder.Append("- **")
                    .Append(pageLabel)
                    .Append("** (")
                    .Append(colorLabel)
                    .Append("): ")
                    .Append(quotes.Open)
                    .Append(snippet)
                    .Append(quotes.Close)
                    .Append('\n');
            }
            wroteSection = true;
        }

        if (includeBookmarks && annotations.Bookmarks.Count > 0)
        {
            if (wroteSection)
            {
                builder.Append('\n');
            }
            builder.Append("## ")
                .Append(Strings.Get("ExportAnnotationsBookmarksHeading"))
                .Append("\n\n");
            foreach (var bookmark in annotations.Bookmarks
                .OrderBy(b => b.PageIndex)
                .ThenBy(b => b.Label, StringComparer.Ordinal))
            {
                var pageLabel = Strings.Format("BookmarkPageLabel", bookmark.PageIndex + 1);
                var label = bookmark.Label?.Trim() ?? string.Empty;
                builder.Append("- **").Append(pageLabel).Append("**");
                if (label.Length > 0 && !string.Equals(label, pageLabel, StringComparison.OrdinalIgnoreCase))
                {
                    builder.Append(": ").Append(EscapeInline(label));
                }
                builder.Append('\n');
            }
            wroteSection = true;
        }

        return builder.ToString().TrimEnd() + "\n";
    }

    private static string HighlightColorKey(string? color)
        => HighlightColors.Normalize(color) switch
        {
            HighlightColors.Green => "HighlightGreen",
            HighlightColors.Blue => "HighlightBlue",
            HighlightColors.Pink => "HighlightPink",
            _ => "HighlightYellow",
        };

    private static string EscapeInline(string text)
    {
        var collapsed = CollapseWhitespace(text);
        var builder = new StringBuilder(collapsed.Length + 8);
        foreach (var ch in collapsed)
        {
            if (ch is '\\' or '*' or '_' or '`' or '[' or ']' or '<' or '>' or '#')
            {
                builder.Append('\\');
            }
            builder.Append(ch);
        }
        return builder.ToString();
    }

    private static string CollapseWhitespace(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(text.Length);
        var pendingSpace = false;
        foreach (var ch in text.Trim())
        {
            if (char.IsWhiteSpace(ch))
            {
                pendingSpace = builder.Length > 0;
                continue;
            }
            if (pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = false;
            }
            builder.Append(ch);
        }
        return builder.ToString();
    }
}
