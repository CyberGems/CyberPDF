using CyberPDF.Core.Documents;
using CyberPDF.Core.Rendering;
using Xunit;

namespace CyberPDF.Tests;

public sealed class PdfEngineDisposeCallbackTests : IDisposable
{
    private readonly string _directory;
    private readonly PdfEngine _engine;

    public PdfEngineDisposeCallbackTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), "cyberpdf-engine-dispose-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _engine = new PdfEngine(4 * 1024 * 1024);
    }

    public void Dispose()
    {
        _engine.Dispose();
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    [Fact]
    public void RenderAgainstAClosedDocumentInvokesOnErrorInsteadOfHanging()
    {
        var path = PdfWriter.Write(Path.Combine(_directory, "doc.pdf"), pages: 1);
        PdfOpenResult? opened = null;
        using var openDone = new ManualResetEventSlim();
        _engine.OpenDocument(path, null, result =>
        {
            opened = result;
            openDone.Set();
        });
        Assert.True(openDone.Wait(TimeSpan.FromSeconds(10)));
        var document = opened!.Document!;

        _engine.CloseDocument(document);

        Exception? error = null;
        using var failed = new ManualResetEventSlim();
        var queued = _engine.Render(
            document,
            0,
            100,
            100,
            0,
            _ => { },
            ex =>
            {
                error = ex;
                failed.Set();
            });
        Assert.True(queued);
        Assert.True(failed.Wait(TimeSpan.FromSeconds(10)), "render callback never settled");
        Assert.IsType<ObjectDisposedException>(error);
    }

    [Fact]
    public void ConcurrentDocumentDisposeReleasesOnlyOnce()
    {
        var path = PdfWriter.Write(Path.Combine(_directory, "doc.pdf"), pages: 1);
        var document = PdfDocument.Open(path).Document!;

        Parallel.Invoke(document.Dispose, document.Dispose);

        Assert.True(document.IsDisposed);
    }
}
