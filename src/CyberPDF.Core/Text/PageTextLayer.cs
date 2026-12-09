using System.Text;
using CyberPDF.Core.Documents;
using CyberPDF.Core.Interop;

namespace CyberPDF.Core.Text;

/// <summary>A single character with its position in PDF page space.</summary>
public readonly record struct TextCharacter(
    int Index,
    int UnicodeScalar,
    double Left,
    double Right,
    double Bottom,
    double Top)
{
    public double Width => Right - Left;

    public double Height => Top - Bottom;

    public bool IsWhitespace => UnicodeScalar is ' ' or '\t' or '\r' or '\n';
}

/// <summary>
/// The text layer of one page: the characters PDFium extracted plus their
/// geometry. This is what makes selection and search possible without
/// re-rendering anything.
/// </summary>
/// <remarks>
/// Positions are in PDF points, origin at the bottom-left of the page, matching
/// PDFium. The UI converts them to the page's rendered rectangle.
/// </remarks>
public sealed class PageTextLayer
{
    private readonly TextCharacter[] _characters;
    private readonly string _text;
    private readonly TextGrid? _grid;

    private PageTextLayer(TextCharacter[] characters, string text, PageSize size)
    {
        _characters = characters;
        _text = text;
        Size = size;
        _grid = TextGrid.Build(characters);
    }

    public PageSize Size { get; }

    /// <summary>Plain text of the page, in reading order as PDFium reports it.</summary>
    public string Text => _text;

    public IReadOnlyList<TextCharacter> Characters => _characters;

    public bool IsEmpty => _characters.Length == 0;

    internal static PageTextLayer Create(TextCharacter[] characters, PageSize size)
    {
        var builder = new System.Text.StringBuilder(characters.Length);
        foreach (var c in characters)
        {
            AppendUnicode(builder, c.UnicodeScalar);
        }
        return new PageTextLayer(characters, builder.ToString(), size);
    }

    private static void AppendUnicode(System.Text.StringBuilder builder, int scalar)
    {
        if (scalar <= 0)
        {
            // PDFium reports 0 for glyphs with no Unicode mapping.
            return;
        }
        if (scalar <= 0xFFFF)
        {
            builder.Append((char)scalar);
            return;
        }
        if (Rune.IsValid(scalar))
        {
            builder.Append(char.ConvertFromUtf32(scalar));
        }
    }

    /// <summary>
    /// Finds the character at a point in PDF page space. Returns null when the
    /// point is outside every glyph.
    /// </summary>
    /// <remarks>
    /// A glyph whose box actually contains the point always wins over one that
    /// only matched through the tolerance. Without that ordering, a
    /// slightly-larger neighbour within tolerance could be returned instead of
    /// the character under the cursor.
    /// <para>
    /// The grid indexes every box expanded by <see cref="TextGrid.BuildTolerance"/>,
    /// so any tolerance at or below that value is answered from the cells the
    /// point touches; a larger tolerance falls back to the linear scan, which is
    /// the only path that sees boxes the grid never indexed.
    /// </para>
    /// </remarks>
    public TextCharacter? HitTest(double x, double y, double tolerance = 3)
    {
        if (_grid is not null && tolerance <= TextGrid.BuildTolerance)
        {
            TextCharacter? exact = null;
            var exactArea = double.MaxValue;
            TextCharacter? near = null;
            var nearArea = double.MaxValue;

            foreach (var position in _grid.QueryPoint(x, y))
            {
                var candidate = _characters[position];
                if (!HasGeometry(candidate))
                {
                    continue;
                }
                var inside = x >= candidate.Left && x <= candidate.Right
                    && y >= candidate.Bottom && y <= candidate.Top;
                var close = x >= candidate.Left - tolerance && x <= candidate.Right + tolerance
                    && y >= candidate.Bottom - tolerance && y <= candidate.Top + tolerance;
                if (!close)
                {
                    continue;
                }

                var area = Math.Max(candidate.Width, 0.01) * Math.Max(candidate.Height, 0.01);
                if (inside)
                {
                    if (area < exactArea)
                    {
                        exactArea = area;
                        exact = candidate;
                    }
                }
                else if (area < nearArea)
                {
                    nearArea = area;
                    near = candidate;
                }
            }

            return exact ?? near;
        }

        return HitTestLinear(x, y, tolerance);
    }

    private TextCharacter? HitTestLinear(double x, double y, double tolerance)
    {
        TextCharacter? exact = null;
        var exactArea = double.MaxValue;
        TextCharacter? near = null;
        var nearArea = double.MaxValue;

        foreach (var candidate in _characters)
        {
            if (!HasGeometry(candidate))
            {
                continue;
            }
            var inside = x >= candidate.Left && x <= candidate.Right
                && y >= candidate.Bottom && y <= candidate.Top;
            var close = x >= candidate.Left - tolerance && x <= candidate.Right + tolerance
                && y >= candidate.Bottom - tolerance && y <= candidate.Top + tolerance;
            if (!close)
            {
                continue;
            }

            var area = Math.Max(candidate.Width, 0.01) * Math.Max(candidate.Height, 0.01);
            if (inside)
            {
                if (area < exactArea)
                {
                    exactArea = area;
                    exact = candidate;
                }
            }
            else if (area < nearArea)
            {
                nearArea = area;
                near = candidate;
            }
        }

        return exact ?? near;
    }

    /// <summary>
    /// Character indices whose boxes intersect the given rectangle. The UI uses
    /// this to paint the selection highlight.
    /// </summary>
    public List<int> CharactersIn(double left, double bottom, double right, double top)
    {
        if (_grid is not null)
        {
            // Grid candidates are the superset whose expanded boxes touch the
            // rectangle; the exact predicate below is the original one, and the
            // positions arrive in ascending order, so the output matches the
            // linear scan exactly.
            var result = new List<int>();
            foreach (var position in _grid.Query(left, bottom, right, top))
            {
                var c = _characters[position];
                if (!HasGeometry(c))
                {
                    continue;
                }
                if (c.Right < left || c.Left > right || c.Top < bottom || c.Bottom > top)
                {
                    continue;
                }
                result.Add(c.Index);
            }
            return result;
        }

        var fallback = new List<int>();
        foreach (var c in _characters)
        {
            if (!HasGeometry(c))
            {
                continue;
            }
            if (c.Right < left || c.Left > right || c.Top < bottom || c.Bottom > top)
            {
                continue;
            }
            fallback.Add(c.Index);
        }
        return fallback;
    }

    /// <summary>
    /// Characters whose box extraction failed come back as (0, 0, 0, 0), which
    /// under the clamped-area scoring would win every hit test near the page
    /// origin and leak into any selection rectangle touching it. They stay in
    /// the text stream for range selection, but no query ever sees them.
    /// </summary>
    private static bool HasGeometry(in TextCharacter c) => !(c.Width <= 0 && c.Height <= 0);

    /// <summary>
    /// Grid candidates within a square around a point, for callers that score
    /// distance themselves. Null when the layer has no grid and the caller must
    /// scan every character.
    /// </summary>
    internal IReadOnlyList<int>? CandidateIndices(double left, double bottom, double right, double top)
        => _grid?.Query(left, bottom, right, top);

    /// <summary>
    /// Index of the glyph whose box the point crosses vertically and that sits
    /// closest to it horizontally (smallest area wins ties), or -1 when no such
    /// glyph exists. An on-line glyph always outranks any distance fallback, so
    /// a hit here is the final answer for drag selection.
    /// </summary>
    internal int BestOnLineCharacterIndex(double x, double y)
    {
        var best = -1;
        var bestDx = double.MaxValue;
        var bestArea = double.MaxValue;

        void Score(TextCharacter candidate)
        {
            if (candidate.Width <= 0 && candidate.Height <= 0)
            {
                return;
            }
            var dy = Math.Max(0, Math.Max(candidate.Bottom - y, y - candidate.Top));
            if (dy != 0)
            {
                return;
            }
            var dx = Math.Max(0, Math.Max(candidate.Left - x, x - candidate.Right));
            var area = Math.Max(candidate.Width, 0.01) * Math.Max(candidate.Height, 0.01);
            if (dx < bestDx || (dx == bestDx && area < bestArea))
            {
                bestDx = dx;
                bestArea = area;
                best = candidate.Index;
            }
        }

        if (_grid is null)
        {
            foreach (var candidate in _characters)
            {
                Score(candidate);
            }
            return best;
        }

        if (y < _grid.MinY || y > _grid.MaxY)
        {
            // Every indexed box starts below the tolerance-expanded extent, so
            // no glyph can cross this horizontal line.
            return -1;
        }

        foreach (var position in _grid.Query(_grid.MinX - 1, y, _grid.MaxX + 1, y))
        {
            Score(_characters[position]);
        }
        return best;
    }

    public static PageTextLayer Empty(PageSize size) => new(Array.Empty<TextCharacter>(), string.Empty, size);
}
