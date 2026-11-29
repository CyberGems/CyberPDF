using System.Drawing;
using CyberPDF.UI.Controls;
using Xunit;

namespace CyberPDF.Tests;

public sealed class PanCursorsTests
{
    [Theory]
    [InlineData(96, false)]
    [InlineData(96, true)]
    [InlineData(120, false)]
    [InlineData(120, true)]
    [InlineData(144, false)]
    [InlineData(144, true)]
    [InlineData(192, false)]
    [InlineData(192, true)]
    public void RenderAndCreateCursor_HasValidHotspotAndContrastPixels(int dpi, bool closed)
    {
        using var bmp = PanCursors.RenderBitmap(closed, dpi, out var hotspot);

        Assert.Equal(bmp.Width, bmp.Height);
        Assert.True(bmp.Width >= 32, $"Expected cursor bitmap >= 32px, got {bmp.Width}.");
        Assert.InRange(hotspot.X, 0, bmp.Width - 1);
        Assert.InRange(hotspot.Y, 0, bmp.Height - 1);

        bool hasWhiteInterior = false;
        bool hasBlackOutline = false;
        for (int y = 0; y < bmp.Height; y++)
        {
            for (int x = 0; x < bmp.Width; x++)
            {
                var p = bmp.GetPixel(x, y);
                if (p.A == 255 && p.R == 255 && p.G == 255 && p.B == 255)
                    hasWhiteInterior = true;
                else if (p.A == 255 && p.R == 0 && p.G == 0 && p.B == 0)
                    hasBlackOutline = true;
            }
        }

        Assert.True(hasWhiteInterior, "Cursor should have solid white interior pixels.");
        Assert.True(hasBlackOutline, "Cursor should have solid black outline pixels.");

        var hotspotPixel = bmp.GetPixel(hotspot.X, hotspot.Y);
        Assert.Equal(255, hotspotPixel.A);

        var cursor = closed ? PanCursors.GetClosedHand(dpi) : PanCursors.GetOpenHand(dpi);
        Assert.NotNull(cursor);
        Assert.NotEqual(IntPtr.Zero, cursor.Handle);
        Assert.Equal(hotspot, cursor.HotSpot);
    }

    [Theory]
    [InlineData(96)]
    [InlineData(120)]
    public void OpenAndClosedSprites_AlignAtWristAndShareHotspot(int dpi)
    {
        using var openBmp = PanCursors.RenderBitmap(closed: false, dpi, out var openHotspot);
        using var closedBmp = PanCursors.RenderBitmap(closed: true, dpi, out var closedHotspot);

        Assert.Equal(openHotspot, closedHotspot);

        var (openMaxY, openMinX, openMaxX) = FindWristBottomBounds(openBmp);
        var (closedMaxY, closedMinX, closedMaxX) = FindWristBottomBounds(closedBmp);

        Assert.Equal(openMaxY, closedMaxY);
        Assert.Equal(openMinX, closedMinX);
        Assert.Equal(openMaxX, closedMaxX);
    }

    [Fact]
    public void GetCursors_NormalizesInvalidDpiAndCachesInstances()
    {
        var base96 = PanCursors.GetOpenHand(96);
        Assert.Same(base96, PanCursors.GetOpenHand(0));
        Assert.Same(base96, PanCursors.GetOpenHand(-1));

        var open120First = PanCursors.GetOpenHand(120);
        var open120Second = PanCursors.GetOpenHand(120);
        var closed120 = PanCursors.GetClosedHand(120);

        Assert.Same(open120First, open120Second);
        Assert.NotSame(open120First, closed120);
    }

    private static (int MaxY, int MinX, int MaxX) FindWristBottomBounds(Bitmap bmp)
    {
        int maxY = -1;
        for (int y = bmp.Height - 1; y >= 0; y--)
        {
            for (int x = 0; x < bmp.Width; x++)
            {
                if (bmp.GetPixel(x, y).A > 0)
                {
                    maxY = y;
                    break;
                }
            }
            if (maxY >= 0) break;
        }

        int minX = int.MaxValue;
        int maxX = -1;
        for (int x = 0; x < bmp.Width; x++)
        {
            if (bmp.GetPixel(x, maxY).A > 0)
            {
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
            }
        }
        return (maxY, minX, maxX);
    }
}
