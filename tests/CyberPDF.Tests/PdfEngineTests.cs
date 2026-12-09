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

    private string WriteDoc(int pages)
        => PdfWriter.Write(Path.Combine(_tempDir, $"doc-{Guid.NewGuid():N}.pdf"), pages);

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
    public void BulkTextExtraction_YieldsToInteractiveWork()
    {
        var document = OpenDoc(WriteDoc(pages: 2)).Document!;
        var order = new List<string>();
        var done = new ManualResetEventSlim(false);

        void Record(string entry)
        {
            lock (order)
            {
                order.Add(entry);
                if (order.Count == 202)
                {
                    done.Set();
                }
            }
        }

        // While this render occupies the pump, the test thread queues a burst
        // of bulk extractions plus one interactive render behind it. The
        // blocker takes milliseconds, the burst microseconds, so the queue
        // order when the pump comes back for work is deterministic: the
        // interactive render must run before any bulk extraction, and a plain
        // FIFO would have run it last.
        Assert.True(_engine.Render(document, 0, 1024, 1024, 0, _ => Record("blocker"), _ => Record("blocker-failed")));
        for (var i = 0; i < 200; i++)
        {
            Assert.True(_engine.GetTextLayer(document, 0, _ => Record("text"), null, bulk: true));
        }
        Assert.True(_engine.Render(document, 0, 64, 64, 0, _ => Record("late"), _ => Record("late-failed")));

        Assert.True(done.Wait(TimeSpan.FromSeconds(10)), "queued work did not complete");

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
    public void Render_AfterDisposeIsRejected()
    {
        var document = OpenDoc(WriteDoc(pages: 1)).Document!;

        _engine.Dispose();
        Assert.False(_engine.Render(document, 0, 100, 100, rotation: 0, onSuccess: _ => { }));
    }
}
