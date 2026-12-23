using System.Drawing.Drawing2D;
using System.Globalization;
using CyberPDF.Common.Settings;

namespace CyberPDF.UI.Theming;

/// <summary>
/// Paints CyberPDF's sanitized vector brand mark and suite-standard two-tone
/// wordmark using calibrated <see cref="BrandPalettes"/> colors. Geometry comes
/// from <c>_Branding/svg/cyberpdf.svg</c> (<c>viewBox 0 0 426 426</c>, with the
/// covered duplicate background path omitted) inside a symmetric padded
/// <c>442 × 442</c> canvas so borders never clip at any DPI or size.
/// </summary>
public static class BrandIconPainter
{
    private const float CanvasSize = 442f;
    private const float CanvasOffset = 8f;

    private const TextFormatFlags WordmarkFlags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;

    private static readonly CachedLayer[] Layers =
    [
        // Outer document silhouette, folded corner, and PDF badge frame.
        BuildPathLayer(
            "M61 36l0 170 -24 0c-5,0 -10,6 -10,10l0 122c0,5 5,10 10,10l24 0 0 43c0,16 13,31 28,31l273 0c15,0 28,-15 28,-30l0 -268c-3,-1 -3,-1 -5,-3l-32 -26c-12,-10 -23,-21 -36,-30 -3,-3 -5,-5 -8,-8l-46 -38c-2,-2 -16,-14 -18,-14l-156 0c-15,0 -28,14 -28,31z",
            FillMode.Alternate,
            BrandRole.Accent),
        // Inner dark document body.
        BuildPathLayer(
            "M244 11c2,11 -2,113 1,117 1,2 117,0 138,1l1 249c0,40 -13,37 -48,37l-209 0c-58,0 -62,6 -59,-66 7,-1 181,-1 201,-1 54,0 51,6 51,-30l0 -80c0,-38 3,-32 -49,-32 -21,0 -196,1 -203,-1 -2,-40 -1,-95 -1,-138 0,-12 -2,-34 3,-44 7,-12 18,-12 35,-12 18,0 130,-1 139,0z",
            FillMode.Alternate,
            BrandRole.Base),
        // Letter P (counter punched out with nonzero winding).
        BuildPathLayer(
            "M98 230l-33 0 0 0 -11 0 0 95 23 0 0 -29 21 0c18,0 32,-15 32,-33 0,-18 -14,-33 -32,-33l0 0zm0 43l-21 0 0 -20 21 0c5,0 10,4 10,10 0,5 -5,10 -10,10l0 0z",
            FillMode.Winding,
            BrandRole.Base),
        // Letter D (counter punched out with nonzero winding).
        BuildPathLayer(
            "M175 325c26,0 48,-21 48,-48 0,-26 -22,-47 -48,-47l-36 0 0 95 36 0zm0 -72c14,0 25,11 25,24 0,14 -11,25 -25,25l-13 0 0 -49 13 0z",
            FillMode.Winding,
            BrandRole.Base),
        // Letter F polygon.
        BuildPolygonLayer(
            [
                new PointF(255f, 289f),
                new PointF(284f, 289f),
                new PointF(284f, 266f),
                new PointF(255f, 266f),
                new PointF(255f, 253f),
                new PointF(296f, 253f),
                new PointF(296f, 230f),
                new PointF(233f, 230f),
                new PointF(233f, 325f),
                new PointF(255f, 325f),
            ],
            FillMode.Winding,
            BrandRole.Base),
        // Top horizontal accent bar.
        BuildPathLayer(
            "M109 88c0,7 4,13 8,13l72 0c11,0 13,-26 -1,-26l-69 0c-6,0 -10,5 -10,13z",
            FillMode.Alternate,
            BrandRole.Accent),
    ];

    /// <summary>
    /// Resolves the high-contrast luminous icon accent for the active theme:
    /// <see cref="BrandPalette.Bright"/> on dark themes and <see cref="BrandPalette.Tab"/>
    /// on Light so dark "PDF" letters and the top bar clear 6:1 contrast across all 30 palettes.
    /// </summary>
    public static Color ResolveAccent(AppTheme theme, BrandPalette palette) =>
        theme == AppTheme.Light ? palette.Tab : palette.Bright;

    /// <summary>Draws the adaptive CyberPDF brand icon using the active theme and tint.</summary>
    public static void Draw(Graphics g, Rectangle bounds) => Draw(g, bounds, Theme.CurrentTheme, Theme.Brand);

    /// <summary>Draws the adaptive CyberPDF brand icon using the supplied theme and calibrated palette.</summary>
    public static void Draw(Graphics g, Rectangle bounds, AppTheme theme, BrandPalette palette)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }

        var accent = ResolveAccent(theme, palette);
        var side = Math.Min(bounds.Width, bounds.Height);
        var offsetX = bounds.X + (bounds.Width - side) / 2f;
        var offsetY = bounds.Y + (bounds.Height - side) / 2f;
        var scale = side / CanvasSize;

        var state = g.Save();
        var oldSmoothing = g.SmoothingMode;
        var oldPixelOffset = g.PixelOffsetMode;
        try
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TranslateTransform(offsetX, offsetY);
            g.ScaleTransform(scale, scale);
            g.TranslateTransform(CanvasOffset, CanvasOffset);

            foreach (var layer in Layers)
            {
                var color = layer.Role == BrandRole.Accent ? accent : palette.Base;
                using var path = new GraphicsPath(layer.Points, layer.Types, layer.FillMode);
                using var brush = new SolidBrush(color);
                g.FillPath(brush, path);
            }
        }
        finally
        {
            g.SmoothingMode = oldSmoothing;
            g.PixelOffsetMode = oldPixelOffset;
            g.Restore(state);
        }
    }

    /// <summary>Measures the combined pixel size of the two-tone wordmark.</summary>
    public static Size MeasureWordmark(
        Graphics g,
        float fontSize,
        GraphicsUnit unit,
        string prefix = "Cyber",
        string suffix = "PDF")
    {
        using var prefixFont = CreatePrefixFont(fontSize, unit);
        using var suffixFont = CreateSuffixFont(fontSize, unit);
        var left = TextRenderer.MeasureText(g, prefix, prefixFont, new Size(int.MaxValue, int.MaxValue), WordmarkFlags);
        var right = TextRenderer.MeasureText(g, suffix, suffixFont, new Size(int.MaxValue, int.MaxValue), WordmarkFlags);
        return new Size(left.Width + right.Width, Math.Max(left.Height, right.Height));
    }

    /// <summary>
    /// Draws the suite-standard two-tone wordmark vertically centered within
    /// <paramref name="y"/>..<paramref name="y"/>+<paramref name="height"/> and
    /// returns the combined horizontal advance width.
    /// </summary>
    public static int DrawWordmark(
        Graphics g,
        int x,
        int y,
        int height,
        float fontSize,
        GraphicsUnit unit,
        Color surfaceColor,
        string prefix = "Cyber",
        string suffix = "PDF")
    {
        using var prefixFont = CreatePrefixFont(fontSize, unit);
        using var suffixFont = CreateSuffixFont(fontSize, unit);
        var left = TextRenderer.MeasureText(g, prefix, prefixFont, new Size(int.MaxValue, int.MaxValue), WordmarkFlags);
        var right = TextRenderer.MeasureText(g, suffix, suffixFont, new Size(int.MaxValue, int.MaxValue), WordmarkFlags);
        var textH = Math.Max(left.Height, right.Height);
        var textY = y + (height - textH) / 2;

        TextRenderer.DrawText(g, prefix, prefixFont, new Point(x, textY), Theme.WordmarkPrefix(surfaceColor), WordmarkFlags);
        TextRenderer.DrawText(g, suffix, suffixFont, new Point(x + left.Width, textY), Theme.WordmarkSuffix, WordmarkFlags);
        return left.Width + right.Width;
    }

    /// <summary>Draws the suite-standard two-tone wordmark centered inside <paramref name="bounds"/>.</summary>
    public static void DrawWordmarkCentered(
        Graphics g,
        Rectangle bounds,
        float fontSize,
        GraphicsUnit unit,
        Color surfaceColor,
        string prefix = "Cyber",
        string suffix = "PDF")
    {
        var size = MeasureWordmark(g, fontSize, unit, prefix, suffix);
        var startX = bounds.X + (bounds.Width - size.Width) / 2;
        DrawWordmark(g, startX, bounds.Y, bounds.Height, fontSize, unit, surfaceColor, prefix, suffix);
    }

    private static Font CreatePrefixFont(float fontSize, GraphicsUnit unit) =>
        new("Segoe UI Semibold", fontSize, FontStyle.Regular, unit);

    private static Font CreateSuffixFont(float fontSize, GraphicsUnit unit) =>
        new("Segoe UI", fontSize, FontStyle.Bold, unit);

    private static CachedLayer BuildPolygonLayer(PointF[] points, FillMode fillMode, BrandRole role)
    {
        using var path = new GraphicsPath(fillMode);
        path.AddPolygon(points);
        var data = path.PathData;
        return new CachedLayer(data.Points!, data.Types!, fillMode, role);
    }

    private static CachedLayer BuildPathLayer(string pathData, FillMode fillMode, BrandRole role)
    {
        using var path = ParseSvgPath(pathData, fillMode);
        var data = path.PathData;
        return new CachedLayer(data.Points!, data.Types!, fillMode, role);
    }

    private static GraphicsPath ParseSvgPath(string d, FillMode fillMode)
    {
        var path = new GraphicsPath(fillMode);
        var index = 0;
        var command = '\0';
        var curX = 0f;
        var curY = 0f;
        var startX = 0f;
        var startY = 0f;
        var inSubpath = false;

        while (true)
        {
            SkipSeparators(d, ref index);
            if (index >= d.Length)
            {
                break;
            }

            if (char.IsLetter(d[index]))
            {
                command = d[index++];
            }

            switch (command)
            {
                case 'M':
                case 'm':
                {
                    var relative = command == 'm';
                    var x = ReadNumber(d, ref index);
                    var y = ReadNumber(d, ref index);
                    if (relative)
                    {
                        curX += x;
                        curY += y;
                    }
                    else
                    {
                        curX = x;
                        curY = y;
                    }
                    if (inSubpath)
                    {
                        path.StartFigure();
                    }
                    startX = curX;
                    startY = curY;
                    inSubpath = true;
                    // Subsequent coordinate pairs after M/m act as L/l per SVG specification.
                    command = relative ? 'l' : 'L';
                    break;
                }

                case 'L':
                case 'l':
                {
                    var relative = command == 'l';
                    var x = ReadNumber(d, ref index);
                    var y = ReadNumber(d, ref index);
                    var nextX = relative ? curX + x : x;
                    var nextY = relative ? curY + y : y;
                    if (nextX != curX || nextY != curY)
                    {
                        path.AddLine(curX, curY, nextX, nextY);
                    }
                    curX = nextX;
                    curY = nextY;
                    break;
                }

                case 'C':
                case 'c':
                {
                    var relative = command == 'c';
                    var x1 = ReadNumber(d, ref index);
                    var y1 = ReadNumber(d, ref index);
                    var x2 = ReadNumber(d, ref index);
                    var y2 = ReadNumber(d, ref index);
                    var x = ReadNumber(d, ref index);
                    var y = ReadNumber(d, ref index);
                    var cp1X = relative ? curX + x1 : x1;
                    var cp1Y = relative ? curY + y1 : y1;
                    var cp2X = relative ? curX + x2 : x2;
                    var cp2Y = relative ? curY + y2 : y2;
                    var endX = relative ? curX + x : x;
                    var endY = relative ? curY + y : y;
                    path.AddBezier(curX, curY, cp1X, cp1Y, cp2X, cp2Y, endX, endY);
                    curX = endX;
                    curY = endY;
                    break;
                }

                case 'Z':
                case 'z':
                    if (inSubpath)
                    {
                        path.CloseFigure();
                        inSubpath = false;
                    }
                    curX = startX;
                    curY = startY;
                    command = '\0';
                    break;

                default:
                    throw new FormatException($"Unsupported SVG path command '{command}' at index {index}.");
            }
        }

        return path;
    }

    private static void SkipSeparators(string s, ref int index)
    {
        while (index < s.Length && (char.IsWhiteSpace(s[index]) || s[index] == ','))
        {
            index++;
        }
    }

    private static float ReadNumber(string s, ref int index)
    {
        SkipSeparators(s, ref index);
        var start = index;
        if (index < s.Length && (s[index] == '-' || s[index] == '+'))
        {
            index++;
        }
        var seenDot = false;
        while (index < s.Length)
        {
            var ch = s[index];
            if (char.IsAsciiDigit(ch))
            {
                index++;
            }
            else if (ch == '.' && !seenDot)
            {
                seenDot = true;
                index++;
            }
            else
            {
                break;
            }
        }

        if (index == start)
        {
            throw new FormatException($"Expected number in SVG path at index {index}.");
        }

        return float.Parse(s.AsSpan(start, index - start), NumberStyles.Float, CultureInfo.InvariantCulture);
    }

    private enum BrandRole
    {
        Base,
        Accent,
    }

    private sealed record CachedLayer(PointF[] Points, byte[] Types, FillMode FillMode, BrandRole Role);
}
