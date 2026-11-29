using System.Collections.Concurrent;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace CyberPDF.UI.Controls;

/// <summary>
/// Grab-style pan cursors: an open hand while hovering and a closed fist while
/// dragging, matching Chromium's CSS grab/grabbing cursors used across the suite.
/// WinForms has no built-in grab cursor, so crisp DPI-scaled cursors are built
/// once per (state, DPI) and cached for the process lifetime.
/// </summary>
internal static class PanCursors
{
    private const int SmCxCursor = 13;

    private static readonly ConcurrentDictionary<(bool Closed, int DpiBucket), Cursor> Cache = new();

    private static readonly Color CreaseDark = Color.FromArgb(0xFF, 0x38, 0x38, 0x38);
    private static readonly Color CreaseMid = Color.FromArgb(0xFF, 0x78, 0x78, 0x78);
    private static readonly Color CreaseLight = Color.FromArgb(0xFF, 0xC8, 0xC8, 0xC8);

    // 120 DPI (125%): pixel-matched 18x18 open hand and 14x14 closed fist inside a 32x32 cursor.
    // Both anchor their 7px wrist base at x=13..19, y=24 with a shared palm hotspot at (16, 17).
    private static readonly string[] Open120 =
    [
        ".........KK.......",
        ".....KK.KWWKKK....",
        "....KWLKKWWKWWK...",
        "....KWWMDWWKWWK...",
        "....KMWLMWWKWWKKK.",
        ".....KWLMWWKWWDMwK".Replace('w', 'W'),
        ".....KWWMWWKWWKWWK",
        ".....KWWDWWDWWDWLK",
        ".KKK.KWWWWWLWLMWMK",
        "KWWMDMWWWWWWWWWWK.",
        "KWWWWMWWWWWWWWWWK.",
        ".KWWWWKWWWWWWWWLK.",
        "..KLWWWWWWWWWWWK..",
        "...KLWWWWWWWWWWK..",
        "....KWWWWWWWWWK...",
        ".....KWWWWWWWWK...",
        ".....KLWWWWWLK....",
        "......KKKKKKK.....",
    ];

    private static readonly string[] Closed120 =
    [
        "......KK......",
        "...KKDWWKKK...",
        "..KWWMWWDWWK..",
        "..KWWDWWDWWDK.",
        "..KWWWWWLWLMWK",
        ".KMWWWWWWWWWWK",
        "KWMWWWWWWWWWWK",
        "KWWKWWWWWWWWLK",
        "KWWWWWWWWWWWK.",
        "KLWWWWWWWWWWK.",
        ".KWWWWWWWWWK..",
        "..KWWWWWWWWK..",
        "..KLWWWWWLK...",
        "...KKKKKKK....",
    ];

    // 96 DPI (100%): pixel-crafted 16x16 open hand and 13x13 closed fist inside a 32x32 cursor.
    // Both anchor their 6px wrist base at x=13..18, y=23 with a shared palm hotspot at (16, 16).
    private static readonly string[] Open96 =
    [
        "........KK......",
        "....KK.KWWKK....",
        "...KWWKKWWKWWK..",
        "...KWWDKWWKWWKK.",
        "...KWWKMWWKWWKWK",
        "....KWWDWWDWWDWK",
        "....KWWMWWDWWDWK",
        ".KK.KWWWWWLWLMWK",
        "KWWDMWWWWWWWWWK.",
        "KWWWMKWWWWWWWWK.",
        ".KWWWKWWWWWWWLK.",
        "..KLWWWWWWWWWWK.",
        "...KWWWWWWWWWK..",
        "....KWWWWWWWWK..",
        "....KLWWWWWLK...",
        ".....KKKKKKK....",
    ];

    private static readonly string[] Closed96 =
    [
        ".....KK......",
        "..KKDWWKKK...",
        ".KWWMWWDWWK..",
        ".KWWDWWDWWDK.",
        ".KWWWWWLWLMWK",
        "KMWWWWWWWWWWK",
        "KWWKWWWWWWWLK",
        "KWWWWWWWWWWK.",
        "KLWWWWWWWWWK.",
        ".KWWWWWWWWK..",
        ".KWWWWWWWWK..",
        ".KLWWWWWLK...",
        "..KKKKKKK....",
    ];

    public static Cursor GetOpenHand(int dpi) => GetOrCreate(closed: false, dpi);

    public static Cursor GetClosedHand(int dpi) => GetOrCreate(closed: true, dpi);

    private static Cursor GetOrCreate(bool closed, int dpi)
    {
        var bucket = NormalizeDpi(dpi);
        return Cache.GetOrAdd((closed, bucket), static key => CreateCursor(key.Closed, key.DpiBucket));
    }

    private static int NormalizeDpi(int dpi)
    {
        if (dpi <= 0)
        {
            return 96;
        }
        return dpi switch
        {
            <= 108 => 96,
            <= 132 => 120,
            _ => dpi,
        };
    }

    private static int GetCursorSize(int dpi)
    {
        try
        {
            var metric = GetSystemMetricsForDpi(SmCxCursor, (uint)dpi);
            if (metric is >= 32 and <= 128)
            {
                return metric;
            }
        }
        catch (EntryPointNotFoundException)
        {
            // Fallback for older Windows builds without GetSystemMetricsForDpi.
        }

        return dpi switch
        {
            <= 120 => 32,
            <= 144 => 48,
            _ => 64,
        };
    }

    private static Cursor CreateCursor(bool closed, int dpi)
    {
        using var bmp = RenderBitmap(closed, dpi, out var hotspot);

        // GetHicon preserves the bitmap's alpha; rebuild through CreateIconIndirect
        // with fIcon = false so Windows honors the palm hotspot.
        var icon = bmp.GetHicon();
        try
        {
            if (!GetIconInfo(icon, out var info))
            {
                throw new InvalidOperationException("GetIconInfo failed for the pan cursor.");
            }
            try
            {
                info.fIcon = false;
                info.xHotspot = hotspot.X;
                info.yHotspot = hotspot.Y;
                var handle = CreateIconIndirect(ref info);
                if (handle == IntPtr.Zero)
                {
                    throw new InvalidOperationException("CreateIconIndirect failed for the pan cursor.");
                }
                // The Cursor wrapper does not take ownership; cached handles stay
                // alive for the process lifetime intentionally.
                return new Cursor(handle);
            }
            finally
            {
                _ = DeleteObject(info.hbmMask);
                _ = DeleteObject(info.hbmColor);
            }
        }
        finally
        {
            _ = DestroyIcon(icon);
        }
    }

    internal static Bitmap RenderBitmap(bool closed, int dpi, out Point hotspot)
    {
        var effectiveDpi = NormalizeDpi(dpi);
        var size = GetCursorSize(effectiveDpi);
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);

        if (effectiveDpi <= 108)
        {
            var offset = (size - 32) / 2;
            hotspot = new Point(16 + offset, 16 + offset);
            DrawSprite(bmp, closed ? Closed96 : Open96, (closed ? 10 : 8) + offset, (closed ? 11 : 8) + offset);
            return bmp;
        }

        if (effectiveDpi <= 132)
        {
            var offset = (size - 32) / 2;
            hotspot = new Point(16 + offset, 17 + offset);
            DrawSprite(bmp, closed ? Closed120 : Open120, (closed ? 10 : 7) + offset, (closed ? 11 : 7) + offset);
            return bmp;
        }

        hotspot = new Point(size / 2, size / 2);
        DrawVector(bmp, closed, size, effectiveDpi);
        return bmp;
    }

    private static void DrawSprite(Bitmap bmp, string[] rows, int originX, int originY)
    {
        for (var y = 0; y < rows.Length; y++)
        {
            var row = rows[y];
            for (var x = 0; x < row.Length; x++)
            {
                var color = row[x] switch
                {
                    'K' => Color.Black,
                    'D' => CreaseDark,
                    'M' => CreaseMid,
                    'L' => CreaseLight,
                    'W' => Color.White,
                    _ => Color.Transparent,
                };
                if (color.A != 0)
                {
                    bmp.SetPixel(originX + x, originY + y, color);
                }
            }
        }
    }

    private static void DrawVector(Bitmap bmp, bool closed, int canvasSize, int dpi)
    {
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        // Design space is centered at (0, 0) where (0, 0) is the palm hotspot,
        // scaled relative to a 16-unit hand height at 96 DPI.
        var scale = dpi / 96f;
        var center = canvasSize / 2f;
        g.TranslateTransform(center, center);
        g.ScaleTransform(scale, scale);

        var outlineWidth = 0.9f;

        using var outlinePen = new Pen(Color.Black, outlineWidth)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round,
        };
        using var creasePen = new Pen(Color.FromArgb(215, 0, 0, 0), 0.78f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round,
        };

        using var silhouette = BuildVectorSilhouette(closed);
        g.FillPath(Brushes.White, silhouette);
        g.DrawPath(outlinePen, silhouette);

        foreach (var crease in BuildVectorCreases(closed))
        {
            using (crease)
            {
                g.DrawPath(creasePen, crease);
            }
        }
    }

    private static GraphicsPath BuildVectorSilhouette(bool closed)
    {
        var path = new GraphicsPath();
        if (!closed)
        {
            // Open hand silhouette in 96-DPI units matching Open120 proportions
            // (chunky rounded fingers, angled thumb on left, tapered palm, 6u wrist base).
            path.AddLines(new PointF[]
            {
                // Wrist bottom -> left palm -> thumb
                new(-2.8f, 6.6f),
                new(-3.6f, 4.4f),
                new(-6.6f, 1.8f),
                new(-7.4f, 0.8f),
                new(-7.3f, -0.1f),
                new(-6.3f, -0.4f),
                new(-5.1f, 0.2f),
                new(-3.8f, 1.4f),
                // Index finger
                new(-3.8f, -4.4f),
                new(-3.4f, -5.6f),
                new(-2.1f, -5.6f),
                new(-1.6f, -4.4f),
                new(-1.5f, -2.5f),
                // Middle finger
                new(-1.4f, -5.8f),
                new(-0.9f, -6.8f),
                new(0.4f, -6.8f),
                new(0.9f, -5.8f),
                new(1.0f, -2.6f),
                // Ring finger
                new(1.1f, -5.2f),
                new(1.6f, -6.2f),
                new(2.9f, -6.2f),
                new(3.4f, -5.1f),
                new(3.4f, -2.1f),
                // Pinky finger
                new(3.6f, -3.5f),
                new(4.1f, -4.4f),
                new(5.3f, -4.3f),
                new(5.7f, -3.2f),
                // Right palm & wrist
                new(5.4f, 1.6f),
                new(4.4f, 4.4f),
                new(3.2f, 6.6f),
            });
            path.CloseFigure();
        }
        else
        {
            // Closed fist silhouette: tucked thumb on left, 4 low rounded knuckles across top,
            // sharing the exact same wrist base (-2.8..3.2, y=6.6) as the open hand.
            path.AddLines(new PointF[]
            {
                new(-2.8f, 6.6f),
                new(-3.9f, 4.5f),
                // Tucked thumb
                new(-5.1f, 2.5f),
                new(-5.2f, 0.7f),
                new(-4.5f, -0.1f),
                new(-3.7f, 0.1f),
                // Index knuckle
                new(-3.7f, -1.7f),
                new(-3.1f, -2.5f),
                new(-1.9f, -2.5f),
                new(-1.4f, -1.9f),
                // Middle knuckle
                new(-1.1f, -2.8f),
                new(-0.5f, -3.4f),
                new(0.7f, -3.4f),
                new(1.2f, -2.6f),
                // Ring knuckle
                new(1.5f, -2.5f),
                new(2.5f, -2.7f),
                new(3.3f, -2.2f),
                new(3.5f, -1.5f),
                // Pinky knuckle
                new(3.9f, -1.6f),
                new(4.8f, -1.4f),
                new(5.3f, -0.5f),
                // Right palm & wrist
                new(5.0f, 2.2f),
                new(4.2f, 4.5f),
                new(3.2f, 6.6f),
            });
            path.CloseFigure();
        }
        return path;
    }

    private static IEnumerable<GraphicsPath> BuildVectorCreases(bool closed)
    {
        if (!closed)
        {
            // Finger separation clefts & inner thumb web
            yield return Line(-1.55f, -2.5f, -1.45f, -0.4f);
            yield return Line(1.05f, -2.6f, 1.0f, -0.4f);
            yield return Line(3.5f, -2.1f, 3.4f, -0.2f);
            yield return Line(-3.8f, 1.4f, -2.6f, 2.7f);
        }
        else
        {
            // Curled knuckle clefts & tucked thumb fold
            yield return Line(-1.35f, -1.9f, -1.35f, -0.2f);
            yield return Line(1.3f, -2.5f, 1.3f, -0.3f);
            yield return Line(3.6f, -1.5f, 3.6f, -0.1f);
            yield return Line(-3.7f, 0.1f, -2.8f, 2.3f);
        }
    }

    private static GraphicsPath Line(float x1, float y1, float x2, float y2)
    {
        var path = new GraphicsPath();
        path.AddLine(x1, y1, x2, y2);
        return path;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IconInfo
    {
        public bool fIcon;
        public int xHotspot;
        public int yHotspot;
        public IntPtr hbmMask;
        public IntPtr hbmColor;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int GetSystemMetricsForDpi(int nIndex, uint dpi);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetIconInfo(IntPtr hIcon, out IconInfo pIconInfo);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr CreateIconIndirect(ref IconInfo pIconInfo);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    [DllImport("gdi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(IntPtr hObject);
}
