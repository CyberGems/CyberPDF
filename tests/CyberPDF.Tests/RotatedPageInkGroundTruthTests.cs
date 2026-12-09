using System.Drawing.Imaging;
using CyberPDF.Core.Documents;
using CyberPDF.Core.Rendering;
using CyberPDF.Core.Text;
using Xunit;

namespace CyberPDF.Tests;

/// <summary>
/// Ground truth for page rotation: map extracted char boxes through the
/// reader's transform into the rendered bitmap and require the pixels the
/// reader paints selections over to land on real ink, while empty user-space
/// regions land on blank paper. This ties text extraction, PageTransform and
/// the PDFium render together instead of trusting any of them alone, and it
/// holds for unrotated and /Rotate 90 pages alike.
/// </summary>
public sealed class RotatedPageInkGroundTruthTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"ink-gt-{Guid.NewGuid():N}");

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    public void CharBoxesMapOntoRenderedInk(int rotate)
    {
        Directory.CreateDirectory(_dir);
        var path = PdfWriter.Write(Path.Combine(_dir, $"ink-{rotate}.pdf"), 1, 20, rotate);

        using var engine = new PdfEngine(64 * 1024 * 1024);
        var document = Open(engine, path);
        var layer = TextLayerOf(engine, document);
        var size = document.GetPageSize(0);
        var pageRotation = document.GetPageRotationDegrees(0);

        using var bitmap = Render(engine, document, (int)size.Width, (int)size.Height);
        var transform = PageTransform.ForRotatedPage(size, pageRotation, 0, bitmap.Width, bitmap.Height);

        // The first extracted glyph: its box center must sit on ink. PDFium
        // enumerates rotated pages in a flipped line order, so which line that
        // is does not matter, only that the mapping lands on real glyphs.
        var first = layer.Characters[0];
        var (x, y) = transform.PdfToView((first.Left + first.Right) / 2, (first.Bottom + first.Top) / 2);
        Assert.True(
            HasInkNear(bitmap, x, y),
            $"char 0 box center maps to blank paper at ({x:F1}, {y:F1}) on a /Rotate {rotate} page");

        // The text lines live between x 50 and 340 and y 534 and 808 of the
        // unrotated MediaBox: this region must map to blank paper.
        var (emptyX, emptyY) = transform.PdfToView(500, 100);
        Assert.False(
            HasInkNear(bitmap, emptyX, emptyY),
            $"empty user-space region maps to ink at ({emptyX:F1}, {emptyY:F1}) on a /Rotate {rotate} page");
    }

    private static PdfDocument Open(PdfEngine engine, string path)
    {
        var done = new ManualResetEventSlim(false);
        PdfDocument? document = null;
        engine.OpenDocument(path, null, result =>
        {
            document = result.Document;
            done.Set();
        });
        Assert.True(done.Wait(TimeSpan.FromSeconds(10)), "open timed out");
        return document!;
    }

    private static PageTextLayer TextLayerOf(PdfEngine engine, PdfDocument document)
    {
        var done = new ManualResetEventSlim(false);
        PageTextLayer? layer = null;
        engine.GetTextLayer(document, 0, l =>
        {
            layer = l;
            done.Set();
        });
        Assert.True(done.Wait(TimeSpan.FromSeconds(10)), "text layer timed out");
        return layer!;
    }

    private static Bitmap Render(PdfEngine engine, PdfDocument document, int width, int height)
    {
        var done = new ManualResetEventSlim(false);
        RenderResult result = default;
        engine.Render(document, 0, width, height, 0, r =>
        {
            result = r;
            done.Set();
        }, _ => done.Set());
        Assert.True(done.Wait(TimeSpan.FromSeconds(20)), "render timed out");
        return result.Page.Bitmap;
    }

    /// <summary>True when any pixel of a 5x5 neighborhood around the point is darker than paper.</summary>
    private static bool HasInkNear(Bitmap bitmap, double x, double y)
    {
        var data = bitmap.LockBits(
            new Rectangle(0, 0, bitmap.Width, bitmap.Height),
            ImageLockMode.ReadOnly,
            PixelFormat.Format32bppRgb);
        try
        {
            var pixels = new byte[bitmap.Height * Math.Abs(data.Stride)];
            System.Runtime.InteropServices.Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);

            var centerX = (int)Math.Round(x);
            var centerY = (int)Math.Round(y);
            for (var dy = -2; dy <= 2; dy++)
            {
                for (var dx = -2; dx <= 2; dx++)
                {
                    var px = centerX + dx;
                    var py = centerY + dy;
                    if (px < 0 || py < 0 || px >= bitmap.Width || py >= bitmap.Height)
                    {
                        continue;
                    }

                    var offset = py * data.Stride + px * 4;
                    var blue = pixels[offset];
                    var green = pixels[offset + 1];
                    var red = pixels[offset + 2];
                    if ((blue + green + red) / 3 < 160)
                    {
                        return true;
                    }
                }
            }

            return false;
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }
}