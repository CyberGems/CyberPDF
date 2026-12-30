using CyberPDF.Core.Documents;
using CyberPDF.Core.Interop;

namespace CyberPDF.Core.Text;

/// <summary>
/// Extracts the text layer of a page. Must run on the render thread: it touches
/// the same PDFium document handle as rendering.
/// </summary>
public static class TextExtractor
{
    /// <summary>
    /// Sanity cap on the characters of one page. FPDFText_CountChars is
    /// document-controlled and every character costs a struct plus two native
    /// calls on the shared engine thread, so a pathological page must not turn
    /// into a hundreds-of-megabytes spike that stalls every other request.
    /// The page beyond the cap keeps the first <see cref="MaxCharacters"/>
    /// glyphs: selection and search stay usable on it instead of failing.
    /// </summary>
    private const int MaxCharacters = 500_000;

    /// <summary>
    /// Builds the text layer for one page. A page without extractable text (a
    /// scan, for example) returns an empty layer, never null.
    /// </summary>
    public static PageTextLayer Extract(PdfDocument document, int pageIndex)
    {
        ArgumentNullException.ThrowIfNull(document);

        if ((uint)pageIndex >= (uint)document.PageCount)
        {
            throw new ArgumentOutOfRangeException(nameof(pageIndex));
        }

        var size = document.GetPageSize(pageIndex);
        var pageHandle = PdfiumNative.FPDF_LoadPage(document.Handle, pageIndex);
        if (pageHandle == IntPtr.Zero)
        {
            return PageTextLayer.Empty(size);
        }

        using var page = new SafePdfPage(pageHandle);

        var textHandle = PdfiumNative.FPDFText_LoadPage(page.DangerousGetHandle());
        if (textHandle == IntPtr.Zero)
        {
            return PageTextLayer.Empty(size);
        }

        using var textPage = new SafePdfTextPage(textHandle);
        var count = PdfiumNative.FPDFText_CountChars(textPage.DangerousGetHandle());
        if (count <= 0)
        {
            return PageTextLayer.Empty(size);
        }
        if (count > MaxCharacters)
        {
            count = MaxCharacters;
        }

        var characters = new TextCharacter[count];
        var handle = textPage.DangerousGetHandle();
        for (var i = 0; i < count; i++)
        {
            var unicode = PdfiumNative.FPDFText_GetUnicode(handle, i);
            // PDFium returns 0 for unmapped glyphs; anything beyond the Unicode
            // range is corrupt data and must not wrap when stored as an int.
            var scalar = unicode <= 0x10FFFF ? (int)unicode : 0;
            if (!PdfiumNative.FPDFText_GetCharBox(handle, i, out var left, out var right, out var bottom, out var top))
            {
                // A character without a box still belongs in the text stream, so
                // it can be selected as part of a range; it just has no area.
                characters[i] = new TextCharacter(i, scalar, 0, 0, 0, 0);
                continue;
            }

            characters[i] = new TextCharacter(i, scalar, left, right, bottom, top);
        }

        characters = RestoreDocumentReadingOrder(characters);

        return PageTextLayer.Create(characters, size);
    }

    /// <summary>A character whose box extraction failed: no geometry at all.</summary>
    private static bool IsZeroBox(in TextCharacter c) => c.Width <= 0 && c.Height <= 0;

    /// <summary>
    /// PDFium enumerates the characters of a page whose /Rotate is not zero in
    /// an order that flips the document's own line sequence, and copied text
    /// inherited the flip. Restore the document's reading order: lines top to
    /// bottom in the page's user space, characters left to right within each
    /// line, ties keeping the extraction order. The unrotated case already
    /// comes in this order and passes through unchanged.
    /// </summary>
    private static TextCharacter[] RestoreDocumentReadingOrder(TextCharacter[] characters)
    {
        if (characters.Length < 2)
        {
            return characters;
        }

        // The clustering axis and the band come from the glyphs themselves:
        // upright Latin text is taller than wide and its lines stack along the
        // vertical axis, but sideways-stored text (a landscape scan in a
        // portrait MediaBox, displayed upright by /Rotate) swaps the aspect and
        // its "lines" are columns. Detect the shape of the page and cluster
        // along the matching axis, or the columns shred into bands.
        var widths = new List<double>(characters.Length);
        var heights = new List<double>(characters.Length);
        foreach (var c in characters)
        {
            if (c.Height > 0)
            {
                heights.Add(c.Height);
            }
            if (c.Width > 0)
            {
                widths.Add(c.Width);
            }
        }
        if (heights.Count == 0 || widths.Count == 0)
        {
            return characters;
        }
        heights.Sort();
        widths.Sort();
        var medianHeight = heights[heights.Count / 2];
        var medianWidth = widths[widths.Count / 2];
        var sideways = medianWidth > medianHeight;

        var band = (sideways ? medianWidth : medianHeight) * 0.6;
        if (band <= 0)
        {
            return characters;
        }

        // PDFium's newlines between lines carry no geometry and land wherever
        // its enumeration puts them on rotated pages. They are structural, not
        // content: drop them from the reorder and re-synthesize one CRLF pair
        // at every line transition, which is what the unrotated extraction
        // already yields.
        var isStructural = new bool[characters.Length];
        for (var i = 0; i < characters.Length; i++)
        {
            isStructural[i] = characters[i].UnicodeScalar is '\r' or '\n';
        }

        // Pass one: walk the clustering axis (top to bottom for upright text,
        // left to right for columns) and label each glyph with the line it
        // belongs to, starting a new line whenever the gap exceeds a band.
        // The baseline (Bottom) is the key for upright text, not the top:
        // whitespace boxes carry no height, so their top does not sit on the
        // line's top and would split every space into a line of its own.
        // Whitespace and failed boxes take no part in the clustering at all:
        // a space box sits off the line's axis in either orientation and would
        // open a phantom line of its own; they trail the nearest preceding
        // glyph and keep their place inside the line by their read key.
        var byPrimary = characters
            .Select((c, index) => (Character: c, Index: index))
            .Where(x => !isStructural[x.Index] && !IsZeroBox(x.Character) && !x.Character.IsWhitespace)
            .OrderBy(x => sideways ? x.Character.Left : -x.Character.Bottom)
            .ThenBy(x => x.Index)
            .ToArray();

        var lineOf = new int[characters.Length];
        var line = 0;
        var anchor = double.NaN;
        foreach (var item in byPrimary)
        {
            var primary = sideways ? item.Character.Left : item.Character.Bottom;
            if (double.IsNaN(anchor) || Math.Abs(anchor - primary) > band)
            {
                line++;
                anchor = primary;
            }
            lineOf[item.Index] = line;
        }

        // Failed boxes carry no line of their own: they trail the nearest
        // preceding glyph in extraction order. Leading whitespace belongs to
        // the first real line (line numbering starts at one), never to a
        // synthetic line zero that would insert a newline before the text.
        var lastLine = 1;
        for (var i = 0; i < characters.Length; i++)
        {
            if (isStructural[i])
            {
                continue;
            }
            if (IsZeroBox(characters[i]) || characters[i].IsWhitespace)
            {
                lineOf[i] = lastLine;
            }
            else
            {
                lastLine = lineOf[i];
            }
        }

        // Pass two: lines in document order and glyphs in the reading direction
        // inside each line (left to right for upright text, bottom to top for
        // columns, which is how the display runs them), with Index reassigned
        // to the new position so selections, search and the clipboard all agree
        // with the order of the text.
        var ordered = characters
            .Select((c, index) => (Character: c, Index: index))
            .Where(x => !isStructural[x.Index])
            .OrderBy(x => lineOf[x.Index])
            .ThenBy(x => IsZeroBox(x.Character)
                ? double.MaxValue
                : (sideways ? x.Character.Bottom : x.Character.Left))
            .ThenBy(x => x.Index)
            .ToArray();

        var result = new List<TextCharacter>(ordered.Length + 2);
        var previousLine = -1;
        foreach (var item in ordered)
        {
            if (previousLine != -1 && lineOf[item.Index] != previousLine)
            {
                result.Add(new TextCharacter(-1, '\r', 0, 0, 0, 0));
                result.Add(new TextCharacter(-1, '\n', 0, 0, 0, 0));
            }
            previousLine = lineOf[item.Index];
            result.Add(item.Character);
        }

        var final = new TextCharacter[result.Count];
        for (var i = 0; i < result.Count; i++)
        {
            final[i] = result[i] with { Index = i };
        }
        return final;
    }
}
