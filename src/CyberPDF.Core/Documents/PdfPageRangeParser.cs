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
