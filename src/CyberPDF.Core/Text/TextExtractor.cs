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
            if (!PdfiumNative.FPDFText_GetCharBox(handle, i, out var left, out var right, out var bottom, out var top))
            {
                // A character without a box still belongs in the text stream, so
                // it can be selected as part of a range; it just has no area.
                characters[i] = new TextCharacter(i, (int)unicode, 0, 0, 0, 0);
                continue;
            }

            characters[i] = new TextCharacter(i, (int)unicode, left, right, bottom, top);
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

        // Line bands come from the median-ish glyph height: taller text gets
        // taller bands so two real lines never merge into one.
        var heights = new List<double>(characters.Length);
        foreach (var c in characters)
        {
            if (c.Height > 0)
            {
                heights.Add(c.Height);
            }
        }
        if (heights.Count == 0)
        {
            return characters;
        }
        heights.Sort();
        var band = heights[heights.Count / 2] * 0.6;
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

        // Pass one: walk top to bottom and label each glyph with the line it
        // belongs to, starting a new line whenever the gap exceeds a band.
        // The baseline (Bottom) is the clustering key, not the top: whitespace
        // boxes carry no height, so their top does not sit on the line's top
        // and would split every space into a line of its own.
        var byBaseline = characters
            .Select((c, index) => (Character: c, Index: index))
            .Where(x => !isStructural[x.Index] && !IsZeroBox(x.Character))
            .OrderByDescending(x => x.Character.Bottom)
            .ThenBy(x => x.Index)
            .ToArray();

        var lineOf = new int[characters.Length];
        var line = 0;
        var anchor = double.NaN;
        foreach (var item in byBaseline)
        {
            if (double.IsNaN(anchor) || Math.Abs(anchor - item.Character.Bottom) > band)
            {
                line++;
                anchor = item.Character.Bottom;
            }
            lineOf[item.Index] = line;
        }

        // Failed boxes carry no line of their own: they trail the nearest
        // preceding glyph in extraction order.
        var lastLine = 0;
        for (var i = 0; i < characters.Length; i++)
        {
            if (isStructural[i])
            {
                continue;
            }
            if (IsZeroBox(characters[i]))
            {
                lineOf[i] = lastLine;
            }
            else
            {
                lastLine = lineOf[i];
            }
        }

        // Pass two: lines in document order, glyphs left to right inside each
        // line, and reassign Index to the new position so selections, search
        // and the clipboard all agree with the order of the text.
        var ordered = characters
            .Select((c, index) => (Character: c, Index: index))
            .Where(x => !isStructural[x.Index])
            .OrderBy(x => lineOf[x.Index])
            .ThenBy(x => IsZeroBox(x.Character) ? double.MaxValue : x.Character.Left)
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
