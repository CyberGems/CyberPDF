namespace CyberPDF.Core.Text;

/// <summary>
/// A uniform grid over the character boxes of one <see cref="PageTextLayer"/>,
/// built once when the layer is created so point and rectangle queries stop
/// being linear scans of every glyph.
/// </summary>
/// <remarks>
/// Each character sits in every cell its box, expanded by
/// <see cref="BuildTolerance"/>, overlaps. A query only has to look at the
/// cells it touches: any glyph whose expanded box can contain or reach the
/// query point or rectangle is guaranteed to sit in one of them, so the
/// candidate set is a superset of the exact one and callers filter with the
/// original predicates.
/// <para>
/// Cells keep character positions in insertion (array) order and multi-cell
/// queries merge them back into that order, so tie-breaking stays identical to
/// the linear scans the grid replaces. Characters whose span exceeds
/// <see cref="MaxCellsPerCharacter"/> cells land in an overflow list that every
/// query scans instead, which keeps pathological glyphs correct and bounded.
/// </para>
/// <para>
/// <see cref="Build"/> returns null for layers it cannot index exactly (any
/// non-finite box, or an extent that would need an absurd grid) and callers
/// fall back to their linear path.
/// </para>
/// </remarks>
internal sealed class TextGrid
{
    /// <summary>
    /// Padding baked into every indexed box. A HitTest tolerance at or below
    /// this value can be answered from the grid; anything larger needs the
    /// linear path.
    /// </summary>
    public const double BuildTolerance = 3;

    private const double BaseCellSize = 32;
    private const double MaxCellSize = 4096;
    private const int MaxSlots = 1 << 18;
    private const int MaxCellsPerCharacter = 36;

    private readonly double _cellSize;
    private readonly int _cols;
    private readonly int _rows;
    private readonly List<int>?[] _cells;
    private readonly List<int> _overflow;

    private TextGrid(
        double cellSize,
        double minX, double minY, double maxX, double maxY,
        int cols, int rows,
        List<int>?[] cells,
        List<int> overflow)
    {
        _cellSize = cellSize;
        MinX = minX;
        MinY = minY;
        MaxX = maxX;
        MaxY = maxY;
        _cols = cols;
        _rows = rows;
        _cells = cells;
        _overflow = overflow;
    }

    /// <summary>Left edge of the indexed extent, including build tolerance.</summary>
    public double MinX { get; }

    /// <summary>Bottom edge of the indexed extent, including build tolerance.</summary>
    public double MinY { get; }

    /// <summary>Right edge of the indexed extent, including build tolerance.</summary>
    public double MaxX { get; }

    /// <summary>Top edge of the indexed extent, including build tolerance.</summary>
    public double MaxY { get; }

    public static TextGrid? Build(TextCharacter[] characters)
    {
        if (characters.Length == 0)
        {
            return null;
        }

        // Extent of every expanded box, plus the largest single dimension: the
        // cell size keys off it so one giant glyph cannot force tens of
        // thousands of cells for the whole layer.
        var minX = double.MaxValue;
        var minY = double.MaxValue;
        var maxX = double.MinValue;
        var maxY = double.MinValue;
        var maxDim = 0.0;
        foreach (var c in characters)
        {
            if (!IsFinite(c))
            {
                // A pathological layer keeps the linear path rather than being
                // indexed with holes in it.
                return null;
            }

            minX = Math.Min(minX, c.Left - BuildTolerance);
            minY = Math.Min(minY, c.Bottom - BuildTolerance);
            maxX = Math.Max(maxX, c.Right + BuildTolerance);
            maxY = Math.Max(maxY, c.Top + BuildTolerance);
            maxDim = Math.Max(maxDim, Math.Max(c.Width, c.Height));
        }

        var cell = Math.Clamp(Math.Max(BaseCellSize, maxDim / 4), BaseCellSize, MaxCellSize);
        var cols = Columns(maxX - minX, cell);
        var rows = Rows(maxY - minY, cell);
        while ((long)cols * rows > MaxSlots && cell < MaxCellSize)
        {
            cell = Math.Min(cell * 2, MaxCellSize);
            cols = Columns(maxX - minX, cell);
            rows = Rows(maxY - minY, cell);
        }
        if ((long)cols * rows > MaxSlots)
        {
            return null;
        }

        var cells = new List<int>?[cols * rows];
        var overflow = new List<int>();

        int ColOf(double x) => (int)Math.Floor((x - minX) / cell);
        int RowOf(double y) => (int)Math.Floor((y - minY) / cell);

        for (var i = 0; i < characters.Length; i++)
        {
            var c = characters[i];
            var c0 = Math.Clamp(ColOf(c.Left - BuildTolerance), 0, cols - 1);
            var c1 = Math.Clamp(ColOf(c.Right + BuildTolerance), 0, cols - 1);
            var r0 = Math.Clamp(RowOf(c.Bottom - BuildTolerance), 0, rows - 1);
            var r1 = Math.Clamp(RowOf(c.Top + BuildTolerance), 0, rows - 1);

            if ((c1 - c0 + 1) * (r1 - r0 + 1) > MaxCellsPerCharacter)
            {
                overflow.Add(i);
                continue;
            }

            for (var r = r0; r <= r1; r++)
            {
                for (var col = c0; col <= c1; col++)
                {
                    var slot = r * cols + col;
                    var list = cells[slot] ??= new List<int>();
                    list.Add(i);
                }
            }
        }

        return new TextGrid(cell, minX, minY, maxX, maxY, cols, rows, cells, overflow);
    }

    /// <summary>
    /// Positions of every character whose expanded box overlaps the cell that
    /// contains the point. Returns an empty list when the point sits outside
    /// the indexed extent, which is exactly when no expanded box can contain
    /// it either.
    /// </summary>
    public List<int> QueryPoint(double x, double y)
    {
        var col = ColumnOf(x);
        var row = RowOf(y);
        List<int>? cellList = null;
        if ((uint)col < (uint)_cols && (uint)row < (uint)_rows)
        {
            cellList = _cells[row * _cols + col];
        }

        if (_overflow.Count == 0)
        {
            return cellList ?? new List<int>();
        }

        var result = new List<int>();
        if (cellList is not null)
        {
            result.AddRange(cellList);
        }
        result.AddRange(_overflow);
        return SortedDistinct(result);
    }

    /// <summary>
    /// Positions of every character whose expanded box overlaps any cell the
    /// rectangle touches, merged back into ascending position order. The caller
    /// still applies its exact predicate: this set is a superset by design.
    /// </summary>
    public List<int> Query(double left, double bottom, double right, double top)
    {
        var c0 = Math.Clamp(ColumnOf(left), 0, _cols - 1);
        var c1 = Math.Clamp(ColumnOf(right), 0, _cols - 1);
        var r0 = Math.Clamp(RowOf(bottom), 0, _rows - 1);
        var r1 = Math.Clamp(RowOf(top), 0, _rows - 1);

        List<int> result;
        if (c0 > c1 || r0 > r1)
        {
            result = new List<int>();
        }
        else
        {
            result = new List<int>();
            for (var r = r0; r <= r1; r++)
            {
                for (var col = c0; col <= c1; col++)
                {
                    if (_cells[r * _cols + col] is { } cellList)
                    {
                        result.AddRange(cellList);
                    }
                }
            }
        }

        if (_overflow.Count > 0)
        {
            result.AddRange(_overflow);
        }
        return result.Count == 0 ? result : SortedDistinct(result);
    }

    private int ColumnOf(double x) => (int)Math.Floor((x - MinX) / _cellSize);

    private int RowOf(double y) => (int)Math.Floor((y - MinY) / _cellSize);

    private static int Columns(double width, double cell) => Math.Max(1, (int)Math.Ceiling(width / cell));

    private static int Rows(double height, double cell) => Math.Max(1, (int)Math.Ceiling(height / cell));

    private static bool IsFinite(in TextCharacter c)
        => double.IsFinite(c.Left) && double.IsFinite(c.Right)
        && double.IsFinite(c.Bottom) && double.IsFinite(c.Top);

    private static List<int> SortedDistinct(List<int> values)
    {
        values.Sort();
        var write = 0;
        for (var read = 0; read < values.Count; read++)
        {
            if (write == 0 || values[read] != values[write - 1])
            {
                values[write++] = values[read];
            }
        }
        if (write < values.Count)
        {
            values.RemoveRange(write, values.Count - write);
        }
        return values;
    }
}