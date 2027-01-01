using System.Drawing.Printing;
using System.Threading;
using CyberPDF.Core.Documents;
using CyberPDF.Core.Rendering;
using CyberPDF.UI.Services;
using Xunit;

namespace CyberPDF.Tests;

/// <summary>
/// The streaming print pipeline, tested without a printer: memory stays
/// bounded regardless of page count, a moved-on page is released immediately,
/// a spooler redraw of the current page stays valid, and a failed or cancelled
/// render aborts the job instead of printing blanks.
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
    public void PrintPageSourceStreamsWithBoundedLookaheadAndReleasesPages()
    {
        var gate = new object();
        var rendered = new List<Bitmap>();
        var source = new PdfPrintService.PrintPageSource(0, 19, (int pageIndex, CancellationToken cancellationToken, out Exception? failure) =>
        {
            failure = null;
            var bitmap = new Bitmap(80, 60);
            lock (gate)
            {
                rendered.Add(bitmap);
            }
            return bitmap;
        });

        source.Start();

        // Capacity is one look-ahead page: page 1 waits in the queue while
        // page 2 rasterizes in the producer, and page 3 cannot start yet.
        Assert.True(
            SpinWait.SpinUntil(() =>
            {
                lock (gate)
                {
                    return rendered.Count >= 2;
                }
            }, 5000),
            "producer did not render the initial look-ahead pages");
        Thread.Sleep(100);
        lock (gate)
        {
            Assert.Equal(2, rendered.Count);
        }

        var cursor = new PdfPrintService.PrintPageCursor();
        Bitmap first;
        lock (gate)
        {
            first = rendered[0];
        }

        var argsOne = CreateArgs();
        PdfPrintService.HandlePrintPage(source, cursor, argsOne);
        Assert.True(argsOne.HasMorePages);
        Assert.Equal(1, cursor.Index);
        Assert.False(IsDisposed(first));

        // A spooler redraw of the current page must not meet a disposed bitmap.
        cursor.Index = 0;
        var redraw = CreateArgs();
        PdfPrintService.HandlePrintPage(source, cursor, redraw);
        Assert.True(redraw.HasMorePages);
        Assert.Equal(1, cursor.Index);
        Assert.False(IsDisposed(first));

        var argsTwo = CreateArgs();
        PdfPrintService.HandlePrintPage(source, cursor, argsTwo);
        Assert.True(argsTwo.HasMorePages);
        Assert.Equal(2, cursor.Index);
        Assert.True(IsDisposed(first));

        for (var page = 2; page < 20; page++)
        {
            var args = CreateArgs();
            PdfPrintService.HandlePrintPage(source, cursor, args);
            Assert.Equal(page + 1 < 20, args.HasMorePages);
        }
        Assert.Equal(20, cursor.Index);

        var exhausted = CreateArgs();
        PdfPrintService.HandlePrintPage(source, cursor, exhausted);
        Assert.False(exhausted.HasMorePages);

        source.Dispose();

        lock (gate)
        {
            Assert.Equal(20, rendered.Count);
            Assert.All(rendered, bitmap => Assert.True(IsDisposed(bitmap)));
        }
    }

    [Fact]
    public void HandlePrintPageCancelsJobOnRenderFailureAndReleasesPage()
    {
        var pageOneStarted = new ManualResetEventSlim(false);
        var allowFailure = new ManualResetEventSlim(false);
        var created = new List<Bitmap>();
        var source = new PdfPrintService.PrintPageSource(0, 2, (int pageIndex, CancellationToken cancellationToken, out Exception? failure) =>
        {
            if (pageIndex == 0)
            {
                failure = null;
                var bitmap = new Bitmap(40, 40);
                created.Add(bitmap);
                return bitmap;
            }
            if (pageIndex == 1)
            {
                pageOneStarted.Set();
                allowFailure.Wait(5000);
                failure = new InvalidOperationException("boom");
                return null;
            }
            failure = null;
            var later = new Bitmap(40, 40);
            created.Add(later);
            return later;
        });

        source.Start();
        var cursor = new PdfPrintService.PrintPageCursor();
        var argsOne = CreateArgs();
        PdfPrintService.HandlePrintPage(source, cursor, argsOne);
        Assert.True(argsOne.HasMorePages);
        Assert.True(pageOneStarted.Wait(5000));

        allowFailure.Set();
        var argsTwo = CreateArgs();
        PdfPrintService.HandlePrintPage(source, cursor, argsTwo);

        Assert.True(argsTwo.Cancel);
        Assert.False(argsTwo.HasMorePages);
        Assert.IsType<InvalidOperationException>(source.Failure);

        source.Dispose();
        Assert.All(created, bitmap => Assert.True(IsDisposed(bitmap)));
    }

    [Fact]
    public async Task DisposeCancelsInFlightRenderAndDisposesBufferedPages()
    {
        var pageOneStarted = new ManualResetEventSlim(false);
        var created = new List<Bitmap>();
        var source = new PdfPrintService.PrintPageSource(0, 4, (int pageIndex, CancellationToken cancellationToken, out Exception? failure) =>
        {
            if (pageIndex == 0)
            {
                failure = null;
                var bitmap = new Bitmap(40, 40);
                created.Add(bitmap);
                return bitmap;
            }

            pageOneStarted.Set();
            cancellationToken.WaitHandle.WaitOne(5000);
            failure = new OperationCanceledException(cancellationToken);
            return null;
        });

        source.Start();
        Assert.True(pageOneStarted.Wait(5000));

        await source.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Single(created);
        Assert.True(IsDisposed(created[0]));
    }

    [Fact]
    public void RenderPageReturnsNullWhenTheEngineRefusesWork()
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

        // A disposed engine refuses the render: the job aborts with an error
        // instead of printing a blank page.
        var bitmap = PdfPrintService.RenderPage(opener, document!, 0, 0, CancellationToken.None, out var failure);
        Assert.Null(bitmap);
        Assert.NotNull(failure);
        document!.Dispose();
    }

    [Fact]
    public void RenderPageRasterizesAndAppliesViewerRotation()
    {
        Directory.CreateDirectory(_dir);
        var path = PdfWriter.Write(Path.Combine(_dir, "rotated.pdf"), 1);
        using var engine = new PdfEngine(8 * 1024 * 1024);
        var open = new ManualResetEventSlim(false);
        PdfDocument? document = null;
        engine.OpenDocument(path, null, result =>
        {
            document = result.Document;
            open.Set();
        });
        Assert.True(open.Wait(TimeSpan.FromSeconds(10)), "open timed out");

        var bitmap = PdfPrintService.RenderPage(engine, document!, 0, 90, CancellationToken.None, out var failure);

        Assert.NotNull(bitmap);
        Assert.Null(failure);
        // A4 is 595 x 842 pt; at 2 px/pt rotated 90 degrees the axes swap.
        Assert.Equal(1684, bitmap!.Width);
        Assert.Equal(1190, bitmap.Height);
        // Print rasters are one-off: they must not occupy the engine's page
        // cache or evict the interactive tiles behind a long print job.
        Assert.Equal(0, engine.Cache.Count);
        Assert.Equal(0, engine.Cache.CurrentBytes);
        bitmap.Dispose();
        engine.CloseDocument(document!);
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
