using System.Diagnostics;
using CyberPDF.Core.Documents;
using CyberPDF.Core.Rendering;
using CyberPDF.Core.Text;
using Xunit;

namespace CyberPDF.Tests;

/// <summary>
/// Integration tests for <see cref="PdfEngine"/>, the queue that serializes
/// every PDFium call onto one thread. They exercise the public API against a
/// real document; the assembly-level parallelization disable keeps them off the
/// other PDFium tests.
/// </summary>
public sealed class PdfEngineTests : IDisposable
{
    private readonly string _tempDir;
    private readonly PdfEngine _engine;

    public PdfEngineTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"cyberpdf-engine-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        _engine = new PdfEngine(8 * 1024 * 1024);
    }

    public void Dispose()
    {
        _engine.Dispose();
        try
        {
            Directory.Delete(_tempDir, recursive: true);
        }
        catch (IOException)
        {
            // A leaked lock must not fail the whole suite run.
        }
    }

    private string WriteDoc(int pages, int rotate = 0)
        => PdfWriter.Write(Path.Combine(_tempDir, $"doc-{Guid.NewGuid():N}.pdf"), pages, 20, rotate);

    /// <summary>Opens a document and waits for the pump thread callback.</summary>
    private PdfOpenResult OpenDoc(string path)
    {
        var done = new ManualResetEventSlim(false);
        PdfOpenResult? result = null;
        _engine.OpenDocument(path, null, opened =>
        {
            result = opened;
            done.Set();
        });
        Assert.True(done.Wait(TimeSpan.FromSeconds(10)), "engine open callback timed out");
        return result!;
    }

    /// <summary>Runs one engine request that returns a queue flag and waits for its callback.</summary>
    private static T WaitForResult<T>(Func<Action<T>, bool> request)
        where T : class
    {
        var done = new ManualResetEventSlim(false);
        T? received = null;
        var queued = request(value =>
        {
            received = value;
            done.Set();
        });
        Assert.True(queued, "engine request was not queued");
        Assert.True(done.Wait(TimeSpan.FromSeconds(10)), "engine callback timed out");
        return received!;
    }

    [Fact]
    public void Open_SucceedsForValidDocument()
    {
        var document = OpenDoc(WriteDoc(pages: 3)).Document!;

        Assert.Equal(3, document.PageCount);
    }

    [Fact]
    public void Open_FailsForGarbageFile()
    {
        var path = Path.Combine(_tempDir, $"garbage-{Guid.NewGuid():N}.pdf");
        File.WriteAllText(path, "this is not a pdf");

        var result = OpenDoc(path);

        Assert.False(result.Success);
        Assert.Equal(PdfOpenError.InvalidFormat, result.Error);
    }

    [Fact]
    public void Render_ReturnsRequestedSizeAndCallerOwnership()
    {
        var document = OpenDoc(WriteDoc(pages: 2)).Document!;

        RenderResult result = default;
        Exception? failure = null;
        var done = new ManualResetEventSlim(false);
        var queued = _engine.Render(
            document,
            pageIndex: 1,
            300,
            200,
            rotation: 0,
            onSuccess: rendered =>
            {
                result = rendered;
                done.Set();
            },
            onError: error =>
            {
                failure = error;
                done.Set();
            });
        Assert.True(queued, "engine request was not queued");
        Assert.True(done.Wait(TimeSpan.FromSeconds(10)), "engine callback timed out");
        Assert.Null(failure);

        Assert.True(result.CallerOwns);
        Assert.Equal(300, result.Page.Width);
        Assert.Equal(200, result.Page.Height);

        // The caller owns one reference and the cache retains its own: the
        // pixels only die after the caller releases and the cache entry goes.
        result.Page.Dispose();
        Assert.False(result.Page.IsDisposed);
        _engine.DropCachedPages();

        // A follow-up item guarantees the pump has processed the clear.
        _ = WaitForResult<PageTextLayer>(completed => _engine.GetTextLayer(document, 0, completed));
        Assert.True(result.Page.IsDisposed);
    }

    [Fact]
    public void Render_WithCacheDisabledReturnsSoleOwnershipAndSkipsCache()
    {
        var document = OpenDoc(WriteDoc(pages: 1)).Document!;

        RenderResult result = default;
        Exception? failure = null;
        var done = new ManualResetEventSlim(false);
        var queued = _engine.Render(
            document,
            pageIndex: 0,
            120,
            80,
            rotation: 0,
            onSuccess: rendered =>
            {
                result = rendered;
                done.Set();
            },
            onError: error =>
            {
                failure = error;
                done.Set();
            },
            cache: false);
        Assert.True(queued, "engine request was not queued");
        Assert.True(done.Wait(TimeSpan.FromSeconds(10)), "engine callback timed out");
        Assert.Null(failure);
        Assert.True(result.CallerOwns);
        Assert.Equal(0, _engine.Cache.Count);
        Assert.Equal(0, _engine.Cache.CurrentBytes);

        // No cache reference exists, so the caller can detach the pixels
        // without copying and dispose the page wrapper independently.
        var bitmap = result.Page.TakeBitmap();
        result.Page.Dispose();
        Assert.True(result.Page.IsDisposed);
        Assert.Equal(120, bitmap.Width);
        Assert.Equal(80, bitmap.Height);
        bitmap.Dispose();
    }

    [Fact]
    public void Render_FailsForInvalidPage()
    {
        var document = OpenDoc(WriteDoc(pages: 2)).Document!;

        Exception? failure = null;
        var done = new ManualResetEventSlim(false);
        var queued = _engine.Render(
            document,
            pageIndex: 99,
            100,
            100,
            rotation: 0,
            onSuccess: _ => done.Set(),
            onError: error =>
            {
                failure = error;
                done.Set();
            });
        Assert.True(queued);
        Assert.True(done.Wait(TimeSpan.FromSeconds(10)), "render error callback timed out");
        Assert.NotNull(failure);
    }

    [Fact]
    public void TextLayer_ArrivesThroughQueue()
    {
        var document = OpenDoc(WriteDoc(pages: 2)).Document!;

        var layer = WaitForResult<PageTextLayer>(
            completed => _engine.GetTextLayer(document, 0, completed));

        Assert.NotEmpty(layer.Characters);
        Assert.NotEmpty(layer.Text.Trim());
    }

    [Fact]
    public void TextExtractionCapsPathologicalPages()
    {
        // 600k glyphs across 40 text shows: the layer must come back capped
        // instead of putting a hundreds-of-megabytes array and a million
        // native calls on the shared engine thread.
        var path = Path.Combine(_tempDir, $"huge-{Guid.NewGuid():N}.pdf");
        WriteHugeTextDoc(path, 600_000);

        var document = OpenDoc(path).Document!;
        var layer = WaitForResult<PageTextLayer>(
            completed => _engine.GetTextLayer(document, 0, completed));

        Assert.Equal(500_000, layer.Characters.Count);
    }

    /// <summary>
    /// A one-page document with 40 separate text shows. A single show cannot
    /// cross the cap: PDFium stops extracting one text object at 32767 glyphs,
    /// so the characters have to be spread over many objects to exceed it.
    /// </summary>
    private static void WriteHugeTextDoc(string path, int glyphs)
    {
        var content = new System.Text.StringBuilder();
        var perObject = Math.Max(1, glyphs / 40);
        var glyphRun = new string('a', perObject);
        for (var i = 0; i < 40; i++)
        {
            // One Append(string) per line: chained Appends with mixed argument
            // types trip CA1830 on some analyzer versions.
            content.Append(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "BT /F1 11 Tf 20 {0} Td ({1}) Tj ET\n", 800 - i * 14, glyphRun));
        }
        var contentBytes = System.Text.Encoding.ASCII.GetBytes(content.ToString());
        var objects = new SortedDictionary<int, byte[]>
        {
            [1] = System.Text.Encoding.ASCII.GetBytes("<</Type/Catalog/Pages 2 0 R>>"),
            [2] = System.Text.Encoding.ASCII.GetBytes("<</Type/Pages/Kids[3 0 R]/Count 1>>"),
            [3] = System.Text.Encoding.ASCII.GetBytes(
                "<</Type/Page/Parent 2 0 R/MediaBox[0 0 595 842]" +
                "/Resources<</Font<</F1 5 0 R>>>>/Contents 4 0 R>>"),
            [5] = System.Text.Encoding.ASCII.GetBytes("<</Type/Font/Subtype/Type1/BaseFont/Helvetica>>"),
        };

        var stream = new List<byte>();
        stream.AddRange(System.Text.Encoding.ASCII.GetBytes($"<</Length {contentBytes.Length}>>stream\n"));
        stream.AddRange(contentBytes);
        stream.AddRange(System.Text.Encoding.ASCII.GetBytes("\nendstream"));
        objects[4] = stream.ToArray();

        using var output = new FileStream(path, FileMode.Create, FileAccess.Write);
        output.Write(System.Text.Encoding.ASCII.GetBytes("%PDF-1.7\n"));
        var offsets = new Dictionary<int, long>();
        foreach (var (id, body) in objects)
        {
            offsets[id] = output.Position;
            output.Write(System.Text.Encoding.ASCII.GetBytes($"{id} 0 obj\n"));
            output.Write(body);
            output.Write(System.Text.Encoding.ASCII.GetBytes("\nendobj\n"));
        }
        var xref = output.Position;
        var maxId = objects.Keys.Max();
        output.Write(System.Text.Encoding.ASCII.GetBytes($"xref\n0 {maxId + 1}\n0000000000 65535 f \n"));
        for (var id = 1; id <= maxId; id++)
        {
            output.Write(System.Text.Encoding.ASCII.GetBytes($"{offsets[id]:D10} 00000 n \n"));
        }
        output.Write(System.Text.Encoding.ASCII.GetBytes($"trailer\n<</Size {maxId + 1}/Root 1 0 R>>\nstartxref\n{xref}\n%%EOF\n"));
    }

    [Fact]
    public void RotatedPageCopiedTextMatchesUnrotatedReadingOrder()
    {
        // PDFium flips the line enumeration of rotated pages; the extractor
        // restores the document's reading order, so copying text from a
        // /Rotate 90 document yields the same text as the unrotated copy of
        // the same content stream, and a full-page selection copies in that
        // order too.
        var plain = OpenDoc(WriteDoc(pages: 1)).Document!;
        var rotated = OpenDoc(WriteDoc(pages: 1, rotate: 90)).Document!;

        var plainLayer = WaitForResult<PageTextLayer>(completed => _engine.GetTextLayer(plain, 0, completed));
        var rotatedLayer = WaitForResult<PageTextLayer>(completed => _engine.GetTextLayer(rotated, 0, completed));

        Assert.StartsWith("Page 1 line 1:", plainLayer.Text);
        Assert.Equal(plainLayer.Text, rotatedLayer.Text);

        var selection = new TextSelection(0, 0, rotatedLayer.Characters.Count);
        Assert.Equal(plainLayer.Text, TextSelectionEngine.BuildText(rotatedLayer, selection));
    }

    [Fact]
    public void SidewaysStoredScanCopiesInDisplayReadingOrder()
    {
        // A landscape scan stored in a portrait MediaBox draws its text lines
        // as columns in user space and relies on /Rotate 90 to display them
        // upright. The reading order a copier must produce is the authored one,
        // line by line, not the user-space row clustering a horizontal document
        // gets: clustering sideways glyphs by their baseline shreds every line.
        var path = Path.Combine(_tempDir, $"sideways-{Guid.NewGuid():N}.pdf");
        WriteSidewaysTextDoc(path, 5);

        var document = OpenDoc(path).Document!;
        var layer = WaitForResult<PageTextLayer>(
            completed => _engine.GetTextLayer(document, 0, completed));

        Assert.StartsWith("Line 1 of the sideways scan", layer.Text);
        var first = layer.Text.IndexOf("Line 1 of the sideways scan", StringComparison.Ordinal);
        var last = layer.Text.IndexOf("Line 5 of the sideways scan", StringComparison.Ordinal);
        Assert.True(first >= 0 && last > first, $"sideways lines out of order: first={first} last={last}");
    }

    /// <summary>
    /// A portrait page with /Rotate 90 whose text lines are drawn as columns in
    /// user space (rotated text matrix), the shape a landscape scan takes when
    /// stored upright-rotated.
    /// </summary>
    private static void WriteSidewaysTextDoc(string path, int lines)
    {
        var content = new System.Text.StringBuilder();
        for (var i = 1; i <= lines; i++)
        {
            content.Append(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "BT /F1 11 Tf 0 1 -1 0 {0} 100 Tm (Line {1} of the sideways scan) Tj ET\n",
                50 + (i - 1) * 14, i));
        }
        var contentBytes = System.Text.Encoding.ASCII.GetBytes(content.ToString());
        var objects = new SortedDictionary<int, byte[]>
        {
            [1] = System.Text.Encoding.ASCII.GetBytes("<</Type/Catalog/Pages 2 0 R>>"),
            [2] = System.Text.Encoding.ASCII.GetBytes($"<</Type/Pages/Kids[3 0 R]/Count 1>>"),
            [3] = System.Text.Encoding.ASCII.GetBytes(
                "<</Type/Page/Parent 2 0 R/MediaBox[0 0 595 842]/Rotate 90" +
                "/Resources<</Font<</F1 5 0 R>>>>/Contents 4 0 R>>"),
            [5] = System.Text.Encoding.ASCII.GetBytes("<</Type/Font/Subtype/Type1/BaseFont/Helvetica>>"),
        };

        var stream = new List<byte>();
        stream.AddRange(System.Text.Encoding.ASCII.GetBytes($"<</Length {contentBytes.Length}>>stream\n"));
        stream.AddRange(contentBytes);
        stream.AddRange(System.Text.Encoding.ASCII.GetBytes("\nendstream"));
        objects[4] = stream.ToArray();

        using var output = new FileStream(path, FileMode.Create, FileAccess.Write);
        output.Write(System.Text.Encoding.ASCII.GetBytes("%PDF-1.7\n"));
        var offsets = new Dictionary<int, long>();
        foreach (var (id, body) in objects)
        {
            offsets[id] = output.Position;
            output.Write(System.Text.Encoding.ASCII.GetBytes($"{id} 0 obj\n"));
            output.Write(body);
            output.Write(System.Text.Encoding.ASCII.GetBytes("\nendobj\n"));
        }
        var xref = output.Position;
        var maxId = objects.Keys.Max();
        output.Write(System.Text.Encoding.ASCII.GetBytes($"xref\n0 {maxId + 1}\n0000000000 65535 f \n"));
        for (var id = 1; id <= maxId; id++)
        {
            output.Write(System.Text.Encoding.ASCII.GetBytes($"{offsets[id]:D10} 00000 n \n"));
        }
        output.Write(System.Text.Encoding.ASCII.GetBytes($"trailer\n<</Size {maxId + 1}/Root 1 0 R>>\nstartxref\n{xref}\n%%EOF\n"));
    }

    [Fact]
    public void ThrowingRenderCallbackReleasesTheRefAndKeepsThePumpAlive()
    {
        var document = OpenDoc(WriteDoc(pages: 1)).Document!;
        RenderedPage? captured = null;

        Assert.True(_engine.Render(document, 0, 64, 64, 0, r =>
        {
            // The callback takes ownership of the page when it returns
            // normally; throwing here must release it instead of stranding it.
            captured = r.Page;
            throw new InvalidOperationException("callback boom");
        }, _ => { }));

        // The pump is sequential, so a later request completing proves the
        // throwing item was processed and the pump survived it.
        var layer = WaitForResult<PageTextLayer>(
            completed => _engine.GetTextLayer(document, 0, completed));
        Assert.NotNull(layer);

        Assert.NotNull(captured);
        // The cache still owns its ref, so the bitmap is alive at this point.
        Assert.False(captured!.IsDisposed);

        // Closing the document drops the cache's ref on the pump thread. Only
        // then should the bitmap be fully released: a stranded caller ref from
        // the throwing callback would keep it alive forever.
        _engine.CloseDocument(document);

        var closeSeen = Stopwatch.StartNew();
        while (!document.IsDisposed && closeSeen.Elapsed < TimeSpan.FromSeconds(10))
        {
            Thread.Sleep(20);
        }
        Assert.True(document.IsDisposed, "CloseDocument did not run");

        Assert.True(captured.IsDisposed, "a throwing callback stranded the caller's bitmap ref");
    }

    [Fact]
    public void TextLayerBoxesStayInUnrotatedSpaceOnRotatedPages()
    {
        // Measured against PDFium: char boxes stay in the pre-rotation user
        // space (the 595x842 MediaBox) even when /Rotate 90 makes the reported
        // page size 842x595, and the line order flips with the rotation. The
        // selection pipeline normalizes by the pre-rotation size because of
        // this; if a future pdfium moves the boxes into display space, the
        // extent check catches the drift: display boxes would reach x = 808.
        var document = OpenDoc(WriteDoc(pages: 1, rotate: 90)).Document!;

        var layer = WaitForResult<PageTextLayer>(
            completed => _engine.GetTextLayer(document, 0, completed));

        Assert.Equal(1209, layer.Characters.Count);
        foreach (var c in layer.Characters)
        {
            Assert.True(c.Right <= 595.5 && c.Top <= 842.5,
                $"char box ({c.Left}, {c.Right}, {c.Bottom}, {c.Top}) exceeds the unrotated 595x842 MediaBox");
        }
    }

    [Fact]
    public void BulkTextExtraction_YieldsToInteractiveWork()
    {
        var document = OpenDoc(WriteDoc(pages: 2)).Document!;
        var order = new List<string>();
        var done = new ManualResetEventSlim(false);
        const int bulkCount = 50;

        void Record(string entry)
        {
            lock (order)
            {
                order.Add(entry);
                if (order.Count == bulkCount + 2)
                {
                    done.Set();
                }
            }
        }

        // The pump blocks inside the blocker until the test thread has queued
        // the whole burst, so no machine speed can interleave: the queue order
        // at release is fixed by construction. A plain FIFO would still have
        // run the interactive render last. The waits are generous because the
        // only thing they guard against is a starved thread, not a design
        // race; the burst is small enough to enqueue in well under a
        // millisecond even on a loaded machine.
        var release = new ManualResetEventSlim(false);
        try
        {
            Assert.True(_engine.Render(document, 0, 64, 64, 0, _ =>
            {
                release.Wait(TimeSpan.FromSeconds(30));
                Record("blocker");
            }, _ => Record("blocker-failed")));

            for (var i = 0; i < bulkCount; i++)
            {
                Assert.True(_engine.GetTextLayer(document, 0, _ => Record("text"), null, bulk: true));
            }
            Assert.True(_engine.Render(document, 0, 64, 64, 0, _ => Record("late"), _ => Record("late-failed")));
        }
        finally
        {
            release.Set();
        }

        Assert.True(done.Wait(TimeSpan.FromSeconds(30)), "queued work did not complete");

        lock (order)
        {
            Assert.Equal("blocker", order[0]);
            Assert.Equal("late", order[1]);
            Assert.All(order.Skip(2), entry => Assert.Equal("text", entry));
        }
    }

    [Fact]
    public void EveryCallbackRunsOnTheSameEngineThread()
    {
        var document = OpenDoc(WriteDoc(pages: 3)).Document!;

        var done = new ManualResetEventSlim(false);
        var threadIds = new List<int>();
        // Three valid pages plus two invalid ones: every callback, success or
        // error, must come from the same engine thread.
        void Record()
        {
            lock (threadIds)
            {
                threadIds.Add(Environment.CurrentManagedThreadId);
                if (threadIds.Count == 5)
                {
                    done.Set();
                }
            }
        }

        for (var i = 0; i < 5; i++)
        {
            _engine.Render(
                document,
                pageIndex: i,
                120,
                160,
                rotation: 0,
                onSuccess: _ => Record(),
                onError: _ => Record());
        }
        Assert.True(done.Wait(TimeSpan.FromSeconds(10)), "queued renders did not complete");

        Assert.Single(threadIds.Distinct());
        Assert.NotEqual(Environment.CurrentManagedThreadId, threadIds[0]);
    }

    [Fact]
    public void CloseAfterDispose_StillDisposesTheDocument()
    {
        var document = OpenDoc(WriteDoc(pages: 1)).Document!;

        _engine.Dispose();
        // The disposed engine must not crash and the document must still be
        // released: either the pump drains the close or the direct fallback
        // disposes it.
        _engine.CloseDocument(document);

        Assert.True(document.IsDisposed);
    }

    [Fact]
    public void CloseDocument_DoesNotDisposeWhileThePumpIsStillRunning()
    {
        var document = OpenDoc(WriteDoc(pages: 1)).Document!;
        var entered = new ManualResetEventSlim(false);
        var release = new ManualResetEventSlim(false);

        // A render whose callback parks the pump thread: Dispose's two-second
        // join times out while the engine thread is still inside a request.
        Assert.True(_engine.Render(document, 0, 64, 64, 0, _ =>
        {
            entered.Set();
            release.Wait(TimeSpan.FromSeconds(10));
        }, _ =>
        {
            entered.Set();
            release.Set();
        }));
        Assert.True(entered.Wait(TimeSpan.FromSeconds(10)), "render callback did not start");

        _engine.Dispose();
        _engine.CloseDocument(document);

        // Disposing here would race FPDF_CloseDocument against whatever the
        // pump is still touching; the document must survive until the pump
        // exits, and letting the process reclaim it is the accepted cost.
        Assert.False(document.IsDisposed);

        release.Set();
        Thread.Sleep(300);
    }

    [Fact]
    public void Render_AfterDisposeIsRejected()
    {
        var document = OpenDoc(WriteDoc(pages: 1)).Document!;

        _engine.Dispose();
        Assert.False(_engine.Render(document, 0, 100, 100, rotation: 0, onSuccess: _ => { }));
    }
}
