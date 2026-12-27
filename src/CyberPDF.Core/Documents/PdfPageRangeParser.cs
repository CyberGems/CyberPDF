using System.Globalization;

namespace CyberPDF.Core.Documents;

/// <summary>Validation error category for a per-file PDF page-range expression.</summary>
public enum PdfPageRangeError
{
    None,
    Syntax,
    OutOfRange,
}

/// <summary>Parsed representation of a 1-based PDF page-range expression.</summary>
public sealed record PdfPageRangeParseResult(
    bool IsValid,
    bool IsAllPages,
    string? NormalizedRange,
    int? SelectedPageCount,
    PdfPageRangeError Error);

/// <summary>
/// Parses and validates comma-separated 1-based PDF page ranges (for example
/// <c>1-3, 5</c>) compatible with PDFium's <c>FPDF_ImportPages</c> syntax.
/// </summary>
public static class PdfPageRangeParser
{
    public static PdfPageRangeParseResult Parse(string? raw, int? maxPageCount = null)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return new PdfPageRangeParseResult(
                IsValid: true,
                IsAllPages: true,
                NormalizedRange: null,
                SelectedPageCount: maxPageCount,
                Error: PdfPageRangeError.None);
        }

        if (maxPageCount is int maxCheck && maxCheck <= 0)
        {
            return new PdfPageRangeParseResult(false, false, null, null, PdfPageRangeError.OutOfRange);
        }

        var segments = raw.Split(',');
        var normalizedTokens = new List<string>(segments.Length);
        long totalPages = 0;

        foreach (var rawSegment in segments)
        {
            var segment = rawSegment.Trim();
            if (segment.Length == 0)
            {
                return new PdfPageRangeParseResult(false, false, null, null, PdfPageRangeError.Syntax);
            }

            var dashIndex = segment.IndexOf('-');
            if (dashIndex < 0)
            {
                if (!TryParsePositivePage(segment, out var page))
                {
                    return new PdfPageRangeParseResult(false, false, null, null, PdfPageRangeError.Syntax);
                }
                if (maxPageCount is int max && page > max)
                {
                    return new PdfPageRangeParseResult(false, false, null, null, PdfPageRangeError.OutOfRange);
                }
                totalPages += 1;
                normalizedTokens.Add(page.ToString(CultureInfo.InvariantCulture));
            }
            else
            {
                if (segment.IndexOf('-', dashIndex + 1) >= 0)
                {
                    return new PdfPageRangeParseResult(false, false, null, null, PdfPageRangeError.Syntax);
                }
                var startText = segment[..dashIndex].Trim();
                var endText = segment[(dashIndex + 1)..].Trim();
                if (!TryParsePositivePage(startText, out var start) ||
                    !TryParsePositivePage(endText, out var end) ||
                    start > end)
                {
                    return new PdfPageRangeParseResult(false, false, null, null, PdfPageRangeError.Syntax);
                }
                if (maxPageCount is int max && end > max)
                {
                    return new PdfPageRangeParseResult(false, false, null, null, PdfPageRangeError.OutOfRange);
                }
                totalPages += (long)end - start + 1;
                normalizedTokens.Add(
                    start == end
                        ? start.ToString(CultureInfo.InvariantCulture)
                        : string.Create(CultureInfo.InvariantCulture, $"{start}-{end}"));
            }

            if (totalPages > int.MaxValue)
            {
                return new PdfPageRangeParseResult(false, false, null, null, PdfPageRangeError.OutOfRange);
            }
        }

        return new PdfPageRangeParseResult(
            IsValid: true,
            IsAllPages: false,
            NormalizedRange: string.Join(",", normalizedTokens),
            SelectedPageCount: (int)totalPages,
            Error: PdfPageRangeError.None);
    }

    /// <summary>
    /// Returns the sorted complement of <paramref name="raw"/> inside <c>1..pageCount</c>,
    /// formatted as compact ranges (for example <c>"2"</c> in a 6-page document becomes
    /// <c>"1, 3-6"</c>). Returns an empty string when the input is empty, invalid, or
    /// already covers every page.
    /// </summary>
    public static string InvertRange(string? raw, int pageCount)
    {
        if (pageCount <= 0 || string.IsNullOrWhiteSpace(raw))
        {
            return string.Empty;
        }

        var parsed = Parse(raw, pageCount);
        if (!parsed.IsValid || parsed.IsAllPages || string.IsNullOrWhiteSpace(parsed.NormalizedRange))
        {
            return string.Empty;
        }

        var selected = new HashSet<int>();
        foreach (var token in parsed.NormalizedRange.Split(','))
        {
            var dashIndex = token.IndexOf('-');
            if (dashIndex < 0)
            {
                if (int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out var page))
                {
                    selected.Add(page);
                }
            }
            else
            {
                if (int.TryParse(token[..dashIndex], NumberStyles.None, CultureInfo.InvariantCulture, out var start)
                    && int.TryParse(token[(dashIndex + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var end))
                {
                    for (var p = start; p <= end; p++)
                    {
                        selected.Add(p);
                    }
                }
            }
        }

        var complement = new List<int>(Math.Max(0, pageCount - selected.Count));
        for (var p = 1; p <= pageCount; p++)
        {
            if (!selected.Contains(p))
            {
                complement.Add(p);
            }
        }
        return FormatCompactRanges(complement);
    }

    /// <summary>
    /// Sorts distinct positive page numbers and collapses consecutive runs of length
    /// 2 or more into <c>start-end</c>, separated by <c>", "</c>.
    /// </summary>
    public static string FormatCompactRanges(IEnumerable<int> pages)
    {
        var sorted = pages.Where(p => p >= 1).Distinct().Order().ToList();
        if (sorted.Count == 0)
        {
            return string.Empty;
        }

        var parts = new List<string>();
        var runStart = sorted[0];
        var runEnd = sorted[0];
        for (var i = 1; i < sorted.Count; i++)
        {
            if (sorted[i] == runEnd + 1)
            {
                runEnd = sorted[i];
                continue;
            }
            parts.Add(FormatRun(runStart, runEnd));
            runStart = runEnd = sorted[i];
        }
        parts.Add(FormatRun(runStart, runEnd));
        return string.Join(", ", parts);
    }

    /// <summary>
    /// Formats a normalized comma-separated range for compact UI previews, adding
    /// spaces after commas and truncating with <c>…</c> beyond <paramref name="maxSegments"/>.
    /// </summary>
    public static string FormatPreviewSummary(string? normalizedRange, int maxSegments = 6)
    {
        if (string.IsNullOrWhiteSpace(normalizedRange) || maxSegments <= 0)
        {
            return string.Empty;
        }

        var segments = normalizedRange.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (segments.Length == 0)
        {
            return string.Empty;
        }

        if (segments.Length <= maxSegments)
        {
            return string.Join(", ", segments);
        }

        return string.Join(", ", segments.Take(maxSegments)) + ", …";
    }

    private static string FormatRun(int start, int end)
        => start == end
            ? start.ToString(CultureInfo.InvariantCulture)
            : string.Create(CultureInfo.InvariantCulture, $"{start}-{end}");

    private static bool TryParsePositivePage(string text, out int page)
    {
        page = 0;
        if (text.Length == 0)
        {
            return false;
        }
        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out page) && page >= 1;
    }
}
