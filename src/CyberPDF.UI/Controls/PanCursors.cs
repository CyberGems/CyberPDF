using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace CyberPDF.UI.Controls;

/// <summary>
/// Grab-style pan cursors: an open hand while hovering and a closed hand while
/// dragging, matching the CSS grab/grabbing cursors the suite's web apps use.
/// WinForms has no built-in grab cursor, so both are drawn once into an alpha
/// bitmap and wrapped as process-lifetime cursors with a fingertip hotspot.
/// </summary>
internal static class PanCursors
{
    public static readonly Cursor OpenHand = Create(closed: false, hotspotX: 24, hotspotY: 6);

    public static readonly Cursor ClosedHand = Create(closed: true, hotspotX: 24, hotspotY: 12);

    private const int Size = 48;

    private static Cursor Create(bool closed, int hotspotX, int hotspotY)
    {
        using var bmp = Render(closed);

        // GetHicon preserves the bitmap's alpha; the handle it returns has no
        // hotspot, so its bitmaps are reused to rebuild an icon with one.
        var icon = bmp.GetHicon();
        try
        {
            if (!GetIconInfo(icon, out var info))
            {
                throw new InvalidOperationException("GetIconInfo failed for the pan cursor.");
            }
            try
            {
                info.fIcon = true;
                info.xHotspot = hotspotX;
                info.yHotspot = hotspotY;
                var handle = CreateIconIndirect(ref info);
                if (handle == IntPtr.Zero)
                {
                    throw new InvalidOperationException("CreateIconIndirect failed for the pan cursor.");
                }
                // The Cursor wrapper does not take ownership; the handles are
                // static and live for the whole process on purpose.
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

    private static Bitmap Render(bool closed)
    {
        var bmp = new Bitmap(Size, Size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        foreach (var path in Shapes(closed))
        {
            Stroke(g, path, Color.White, 9f);
            Stroke(g, path, Color.Black, 3.5f);
        }
        return bmp;
    }

    // Two passes per shape: a wide white halo first, then the black core, which
    // is how system cursors stay visible on any background.
    private static void Stroke(Graphics g, GraphicsPath path, Color color, float width)
    {
        using var pen = new Pen(color, width)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round,
        };
        g.DrawPath(pen, path);
    }

    private static IEnumerable<GraphicsPath> Shapes(bool closed)
    {
        if (!closed)
        {
            // Open hand: four upright fingers, thumb at the left, palm below.
            yield return Poly(16, 15, 16, 8, 17.5f, 6, 19, 8, 19, 16);
            yield return Poly(22, 15, 22, 6, 23.5f, 4, 25, 6, 25, 16);
            yield return Poly(28, 15, 28, 7, 29.5f, 5, 31, 7, 31, 16);
            yield return Poly(34, 16, 34, 9, 35.5f, 7.5f, 37, 9, 37, 18);
            yield return Poly(
                16, 22, 12, 27, 11, 32, 13, 38, 18, 42, 27, 43, 34, 40, 38, 33, 37, 15);
            yield return Poly(16, 22, 11, 26, 8, 31, 9, 36, 13, 38);
        }
        else
        {
            // Closed hand: knuckle bumps across the top, rounded fist below.
            yield return Poly(
                13, 18, 13, 13, 15, 11, 17, 13, 17, 17,
                20, 12, 22, 10, 24, 12, 24, 17,
                27, 12, 29, 10, 31, 12, 31, 17,
                34, 13, 36, 11, 38, 13, 38, 20,
                38, 28, 35, 37, 26, 41, 18, 39, 13, 33, 13, 18);
            yield return Poly(13, 24, 9, 26, 8, 31, 10, 35, 13, 34);
        }
    }

    private static GraphicsPath Poly(params float[] points)
    {
        var path = new GraphicsPath();
        var list = new List<PointF>();
        for (var i = 0; i + 1 < points.Length; i += 2)
        {
            list.Add(new PointF(points[i], points[i + 1]));
        }
        path.AddLines(list.ToArray());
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
