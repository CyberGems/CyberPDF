using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text;
using CyberPDF.Common.Settings;
using CyberPDF.Core.Documents;
using CyberPDF.Core.Rendering;
using CyberPDF.UI.Controls;
using CyberPDF.UI.Theming;
using Xunit;

namespace CyberPDF.Tests;

public sealed class SidePanelThumbnailRotationTests
{
    private static void RunOnSta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null)
        {
            ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }

    private static T Field<T>(object instance, string name)
        => (T)instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(instance)!;

    [Fact]
    public void SidePanelThumbnailsFollowViewerRotationWithMatchingAspectAndPixels()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"cyberpdf-thumb-rotate-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var previousTheme = Theme.CurrentTheme;
        try
        {
            Theme.Apply(AppTheme.Default, AccentTints.Cyan);
            var pdfPath = Path.Combine(tempDir, "red-corner.pdf");
            WriteRedCornerPdf(pdfPath);
            RunOnSta(() =>
            {
                using var engine = new PdfEngine(8 * 1024 * 1024);
                var document = OpenSync(engine, pdfPath);
                try
                {
                    using var panel = new SidePanel(engine) { Size = new Size(190, 700) };
                    panel.CreateControl();
                    panel.SetDocument(document);
                    panel.SetCurrentPage(0);
                    panel.EnsureAround(0);

                    var portrait = WaitThumbnail(panel, 0);
                    Assert.Equal(132, portrait.Width);
                    Assert.Equal(187, SlotHeight(panel, 0));
                    Assert.True(portrait.Height == 187);
                    Assert.True(IsRed(portrait.GetPixel(6, 6)), "Unrotated top-left should hold the red block.");
                    Assert.False(IsRed(portrait.GetPixel(portrait.Width - 6, 6)));

                    panel.SetRotation(90);
                    Assert.Equal(93, SlotHeight(panel, 0));
                    Assert.Equal(0, panel.ThumbnailCount);
                    var clockwise = WaitThumbnail(panel, 0);
                    Assert.Equal(132, clockwise.Width);
                    Assert.Equal(93, clockwise.Height);
                    Assert.True(IsRed(clockwise.GetPixel(clockwise.Width - 6, 5)), "Clockwise rotation should move the red block to top-right.");
                    Assert.False(IsRed(clockwise.GetPixel(6, 5)));

                    panel.SetRotation(270);
                    var counterClockwise = WaitThumbnail(panel, 0);
                    Assert.Equal(132, counterClockwise.Width);
                    Assert.Equal(93, counterClockwise.Height);
                    Assert.True(IsRed(counterClockwise.GetPixel(6, counterClockwise.Height - 5)), "Counter-clockwise rotation should move the red block to bottom-left.");
                    Assert.False(IsRed(counterClockwise.GetPixel(counterClockwise.Width - 6, counterClockwise.Height - 5)));

                    panel.SetRotation(360);
                    Assert.Equal(187, SlotHeight(panel, 0));
                    var restored = WaitThumbnail(panel, 0);
                    Assert.Equal(132, restored.Width);
                    Assert.Equal(187, restored.Height);
                    Assert.True(IsRed(restored.GetPixel(6, 6)));
                }
                finally
                {
                    engine.CloseDocument(document);
                }
            });
        }
        finally
        {
            Theme.Apply(previousTheme);
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void SidePanelRespectsDocumentRotateEntryWithoutViewerRotation()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"cyberpdf-thumb-docrotate-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var pdfPath = Path.Combine(tempDir, "rotated-document.pdf");
            WriteRedCornerPdf(pdfPath, rotate: 90);
            RunOnSta(() =>
            {
                using var engine = new PdfEngine(8 * 1024 * 1024);
                var document = OpenSync(engine, pdfPath);
                try
                {
                    using var panel = new SidePanel(engine) { Size = new Size(190, 700) };
                    panel.CreateControl();
                    panel.SetDocument(document);
                    panel.SetCurrentPage(0);
                    panel.EnsureAround(0);

                    Assert.Equal(93, SlotHeight(panel, 0));
                    var thumbnail = WaitThumbnail(panel, 0);
                    Assert.Equal(132, thumbnail.Width);
                    Assert.Equal(93, thumbnail.Height);
                    Assert.True(IsRed(thumbnail.GetPixel(thumbnail.Width - 6, 5)), "Page /Rotate 90 should render as the rotated top-right corner.");
                    Assert.False(IsRed(thumbnail.GetPixel(6, 5)));
                }
                finally
                {
                    engine.CloseDocument(document);
                }
            });
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    private static PdfDocument OpenSync(PdfEngine engine, string path)
    {
        PdfDocument? opened = null;
        using var done = new ManualResetEventSlim(false);
        engine.OpenDocument(path, null, result =>
        {
            opened = result.Document;
            done.Set();
        });
        Assert.True(done.Wait(TimeSpan.FromSeconds(10)), "Document open timed out.");
        Assert.NotNull(opened);
        return opened!;
    }

    private static Bitmap WaitThumbnail(SidePanel panel, int pageIndex)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (DateTime.UtcNow < deadline)
        {
            Application.DoEvents();
            var cache = Field<Dictionary<int, Bitmap>>(panel, "_thumbCache");
            if (cache.TryGetValue(pageIndex, out var bitmap))
            {
                return bitmap;
            }
            Thread.Sleep(25);
        }
        Assert.Fail("Thumbnail did not render in time.");
        throw new InvalidOperationException();
    }

    private static int SlotHeight(SidePanel panel, int pageIndex)
    {
        var slots = Field<IList>(panel, "_thumbnails");
        var slot = slots[pageIndex]!;
        return (int)slot.GetType().GetProperty("Height")!.GetValue(slot)!;
    }

    private static bool IsRed(Color color) => color.R > 170 && color.G < 90 && color.B < 90;

    private static void WriteRedCornerPdf(string path, int rotate = 0)
    {
        var content = "1 0 0 rg\n0 792 120 50 re f\n";
        var rotateEntry = rotate == 0 ? "" : $"/Rotate {rotate}";
        var objects = new[]
        {
            "<</Type/Catalog/Pages 2 0 R>>",
            "<</Type/Pages/Kids[3 0 R]/Count 1>>",
            $"<</Type/Page/Parent 2 0 R/MediaBox[0 0 595 842]{rotateEntry}/Contents 4 0 R>>",
            $"<</Length {Encoding.ASCII.GetByteCount(content)}>>stream\n{content}endstream",
        };
        var body = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        for (var i = 0; i < objects.Length; i++)
        {
            offsets.Add(Encoding.ASCII.GetByteCount(body.ToString()));
            body.Append(CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }
        var xref = Encoding.ASCII.GetByteCount(body.ToString());
        body.Append(CultureInfo.InvariantCulture, $"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets)
        {
            body.Append(CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n");
        }
        body.Append(CultureInfo.InvariantCulture, $"trailer\n<</Size {objects.Length + 1}/Root 1 0 R>>\nstartxref\n{xref}\n%%EOF\n");
        File.WriteAllText(path, body.ToString(), Encoding.ASCII);
    }
}
