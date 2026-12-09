using System.Drawing.Printing;
using CyberPDF.Core.Documents;
using CyberPDF.Core.Rendering;
using CyberPDF.UI.Services;
using Xunit;

namespace CyberPDF.Tests;

/// <summary>
/// The print job's page handler and bitmap release, tested without a printer:
/// a spooler redraw must never meet a disposed bitmap, an exhausted job must
/// leave every bitmap to the single release after the job, and a refused
/// render must abort with null instead of printing blanks.
/// </summary>
public sealed class PdfPrintServiceTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"print-seams-{Guid.NewGuid():N}");
    private readonly List<IDisposable> _created = new();

    public void Dispose()
    {
        foreach (var disposable in _created)
        {
            disposable.Dispose();
        }
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
        }
    }

    [Fact]
    public void HandlePrintPageDrawsEachPageOnceAndNeverDisposes()
    {
        var first = new Bitmap(80, 60);
        var second = new Bitmap(40, 40);
        _created.Add(first);
        _created.Add(second);
        var rendered = new List<Bitmap> { first, second };
        var cursor = new PdfPrintService.PrintPageCursor();

        var argsOne = CreateArgs();
        PdfPrintService.HandlePrintPage(rendered, cursor, argsOne);
        Assert.True(argsOne.HasMorePages);

        // A spooler redraw of the same page must not meet a disposed bitmap.
        cursor.Index = 0;
        var redraw = CreateArgs();
        PdfPrintService.HandlePrintPage(rendered, cursor, redraw);
        Assert.True(redraw.HasMorePages);

        var argsTwo = CreateArgs();
        PdfPrintService.HandlePrintPage(rendered, cursor, argsTwo);
        Assert.False(argsTwo.HasMorePages);

        // Exhausted job: no throw, and the bitmaps are still alive for the
        // single release after the job ends.
        var argsThree = CreateArgs();
        PdfPrintService.HandlePrintPage(rendered, cursor, argsThree);
        Assert.False(argsThree.HasMorePages);
        Assert.True(first.Width > 0 && second.Width > 0);

        PdfPrintService.ReleasePrintBitmaps(rendered);
        Assert.True(IsDisposed(first));
        Assert.True(IsDisposed(second));
    }

    [Fact]
    public void PrerenderReturnsNullWhenTheEngineRefusesWork()
    {
        Directory.CreateDirectory(_dir);
        var path = PdfWriter.Write(Path.Combine(_dir, "p.pdf"), 2);
        using var opener = new PdfEngine(8 * 1024 * 1024);
        var open = new ManualResetEventSlim(false);
        PdfDocument? document = null;
        opener.OpenDocument(path, null, result =>
        {
            document = result.Document;
            open.Set();
        });
        Assert.True(open.Wait(TimeSpan.FromSeconds(10)), "open timed out");
        opener.Dispose();

        // A disposed engine refuses the render: the job aborts with null and
        // the caller owns the error dialog, never blank pages.
        Assert.Null(PdfPrintService.Prerender(opener, document!, 0, 1, 0));
        document!.Dispose();
    }

    private PrintPageEventArgs CreateArgs()
    {
        var surface = new Bitmap(200, 200);
        var graphics = Graphics.FromImage(surface);
        _created.Add(surface);
        _created.Add(graphics);
        return new PrintPageEventArgs(
            graphics,
            new Rectangle(0, 0, 200, 200),
            new Rectangle(0, 0, 200, 200),
            new PageSettings());
    }

    private static bool IsDisposed(Bitmap bitmap)
    {
        try
        {
            _ = bitmap.Width;
            return false;
        }
        catch (Exception)
        {
            return true;
        }
    }
}