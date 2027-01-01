using System.Collections.Concurrent;
using System.Drawing.Drawing2D;
using System.Drawing.Printing;
using CyberPDF.Common.I18n;
using CyberPDF.Core.Diagnostics;
using CyberPDF.Core.Documents;
using CyberPDF.Core.Rendering;
using CyberPDF.UI.Controls;

namespace CyberPDF.UI.Services;

/// <summary>
/// Prints an open PDF document. Pages stream one at a time through a bounded
/// look-ahead buffer instead of being prerendered as one large list, so memory
/// stays flat from the first page to the last. The PrintPage callback only
/// paints a rendered bitmap while a background producer waits on the serialized
/// PDFium worker; a failed or cancelled render aborts the job with an error
/// instead of emitting blank pages, and every bitmap is released exactly once.
/// </summary>
public static class PdfPrintService
{
    private const int MaxPrintPixelDimension = 4096;

    /// <summary>Print raster density in pixels per PDF point (200 DPI is 2 px/pt).</summary>
    private const float PrintPixelsPerPoint = 2f;

    private const int RenderTimeoutSeconds = 15;

    /// <summary>
    /// Ready pages kept ahead of the page being drawn. One buffered page lets
    /// the next page rasterize while the current one is sent without allowing
    /// memory to grow with the number of selected pages.
    /// </summary>
    private const int BufferedPages = 1;

    public static async Task PrintAsync(
        IWin32Window owner,
        PdfEngine engine,
        PdfDocument document,
        string? documentPath,
        int userRotation)
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(document);
        if (document.PageCount <= 0)
        {
            return;
        }

        using var printDoc = new PrintDocument
        {
            DocumentName = string.IsNullOrWhiteSpace(documentPath)
                ? Strings.Get("AppTitle")
                : Path.GetFileName(documentPath),
        };
        printDoc.PrinterSettings.MinimumPage = 1;
        printDoc.PrinterSettings.MaximumPage = document.PageCount;
        printDoc.PrinterSettings.FromPage = 1;
        printDoc.PrinterSettings.ToPage = document.PageCount;

        // Suggest the orientation from the first page, but the dialog decides:
        // nothing overrides the user's choice once it is made.
        var firstSize = document.GetPageSize(0);
        printDoc.DefaultPageSettings.Landscape = firstSize.Width > firstSize.Height;

        using var dialog = new PrintDialog
        {
            Document = printDoc,
            UseEXDialog = true,
            AllowSomePages = true,
        };

        if (dialog.ShowDialog(owner) != DialogResult.OK)
        {
            return;
        }

        var fromPage = 1;
        var toPage = document.PageCount;
        if (printDoc.PrinterSettings.PrintRange == PrintRange.SomePages)
        {
            fromPage = Math.Clamp(printDoc.PrinterSettings.FromPage, 1, document.PageCount);
            toPage = Math.Clamp(printDoc.PrinterSettings.ToPage, fromPage, document.PageCount);
        }

        var source = new PrintPageSource(
            fromPage - 1,
            toPage - 1,
            (int pageIndex, CancellationToken cancellationToken, out Exception? failure) =>
                RenderPage(engine, document, pageIndex, userRotation, cancellationToken, out failure));
        var cursor = new PrintPageCursor();
        printDoc.PrintPage += (_, e) => HandlePrintPage(source, cursor, e);

        Exception? failure;
        try
        {
            source.Start();
            printDoc.Print();
            failure = source.Failure;
        }
        catch (Exception ex) when (ex is InvalidPrinterException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            failure = ex;
        }
        finally
        {
            await source.DisposeAsync();
        }

        if (failure is not null)
        {
            AppLog.Error("Printing failed", failure);
            ThemedMessageBox.Show(owner, Strings.Get("PrintError"), Strings.Get("ErrorTitle"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    /// <summary>
    /// The print job's page cursor, extracted from the lambda so the page
    /// handler can be unit-tested without a printer or a spooler.
    /// </summary>
    internal sealed class PrintPageCursor
    {
        public int Index;
    }

    internal delegate Bitmap? PrintPageRenderer(int pageIndex, CancellationToken cancellationToken, out Exception? failure);

    /// <summary>
    /// Sequential page stream shared by the print producer and the PrintPage
    /// handler. Only the active page and one look-ahead page are alive at a
    /// time; moving to the next page releases the previous bitmap immediately.
    /// </summary>
    internal sealed class PrintPageSource : IDisposable, IAsyncDisposable
    {
        private sealed record PrintPageItem(int PageIndex, Bitmap Bitmap);

        private readonly int _firstIndex;
        private readonly int _lastIndex;
        private readonly PrintPageRenderer _renderer;
        private readonly BlockingCollection<PrintPageItem> _queue =
            new(new ConcurrentQueue<PrintPageItem>(), boundedCapacity: BufferedPages);
        private readonly CancellationTokenSource _cancellation = new();
        private readonly object _consumeGate = new();
        private readonly object _failureGate = new();

        private Task? _producer;
        private Bitmap? _current;
        private int _currentIndex = -1;
        private Exception? _failure;
        private int _disposeState;

        public PrintPageSource(int firstIndex, int lastIndex, PrintPageRenderer renderer)
        {
            ArgumentNullException.ThrowIfNull(renderer);
            ArgumentOutOfRangeException.ThrowIfLessThan(lastIndex, firstIndex);
            _firstIndex = firstIndex;
            _lastIndex = lastIndex;
            _renderer = renderer;
        }

        public int PageCount => _lastIndex - _firstIndex + 1;

        public Exception? Failure
        {
            get
            {
                lock (_failureGate)
                {
                    return _failure;
                }
            }
        }

        public void Start()
        {
            if (_producer is not null)
            {
                throw new InvalidOperationException("The print source has already started.");
            }
            _producer = Task.Run(RenderLoop);
        }

        public bool TryGetPage(int pageNumber, out Bitmap? bitmap, out Exception? failure)
        {
            bitmap = null;
            failure = null;
            lock (_consumeGate)
            {
                if (Volatile.Read(ref _disposeState) != 0)
                {
                    failure = new ObjectDisposedException(nameof(PrintPageSource));
                    return false;
                }
                if (pageNumber < 0 || pageNumber >= PageCount)
                {
                    failure = new ArgumentOutOfRangeException(nameof(pageNumber));
                    RecordFailure(failure);
                    return false;
                }

                var pageIndex = _firstIndex + pageNumber;
                if (_currentIndex == pageIndex && _current is not null)
                {
                    bitmap = _current;
                    return true;
                }
                if (pageIndex < _currentIndex)
                {
                    failure = new InvalidOperationException("Print pages cannot be requested after they were released.");
                    RecordFailure(failure);
                    return false;
                }

                // Release the previous page before waiting for the next one so
                // the active + look-ahead bound is never exceeded.
                _current?.Dispose();
                _current = null;
                _currentIndex = -1;

                if (Failure is { } recorded)
                {
                    failure = recorded;
                    return false;
                }

                PrintPageItem item;
                try
                {
                    item = _queue.Take(_cancellation.Token);
                }
                catch (OperationCanceledException)
                {
                    failure = Failure ?? new OperationCanceledException("Printing was cancelled.", _cancellation.Token);
                    return false;
                }
                catch (InvalidOperationException)
                {
                    failure = Failure ?? new InvalidOperationException($"Print rendering ended before page {pageIndex + 1} was ready.");
                    return false;
                }

                if (item.PageIndex != pageIndex)
                {
                    item.Bitmap.Dispose();
                    failure = new InvalidOperationException($"Received print page {item.PageIndex} while waiting for {pageIndex}.");
                    RecordFailure(failure);
                    return false;
                }

                _current = item.Bitmap;
                _currentIndex = pageIndex;
                bitmap = item.Bitmap;
                return true;
            }
        }

        public void Dispose()
            => DisposeAsync().AsTask().GetAwaiter().GetResult();

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposeState, 1) != 0)
            {
                return;
            }

            _cancellation.Cancel();
            var producer = _producer;
            if (producer is not null)
            {
                try
                {
                    await producer.ConfigureAwait(false);
                }
                catch (Exception)
                {
                    // The producer reports render failures through Failure and
                    // must never keep shutdown from releasing its bitmaps.
                }
            }

            while (_queue.TryTake(out var item))
            {
                item.Bitmap.Dispose();
            }
            lock (_consumeGate)
            {
                _current?.Dispose();
                _current = null;
                _currentIndex = -1;
            }
            _queue.Dispose();
            _cancellation.Dispose();
        }

        private void RenderLoop()
        {
            try
            {
                for (var pageIndex = _firstIndex; pageIndex <= _lastIndex; pageIndex++)
                {
                    var token = _cancellation.Token;
                    token.ThrowIfCancellationRequested();

                    Bitmap? bitmap;
                    Exception? failure;
                    try
                    {
                        bitmap = _renderer(pageIndex, token, out failure);
                    }
                    catch (Exception ex)
                    {
                        bitmap = null;
                        failure = ex;
                    }

                    if (_cancellation.IsCancellationRequested)
                    {
                        bitmap?.Dispose();
                        return;
                    }
                    if (bitmap is null)
                    {
                        RecordFailure(failure ?? new InvalidOperationException($"Print render failed for page {pageIndex}."));
                        return;
                    }

                    try
                    {
                        _queue.Add(new PrintPageItem(pageIndex, bitmap), token);
                    }
                    catch (Exception ex) when (ex is OperationCanceledException or InvalidOperationException or ObjectDisposedException)
                    {
                        bitmap.Dispose();
                        return;
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Cancellation during shutdown or after an aborted job.
            }
            catch (Exception ex)
            {
                RecordFailure(ex);
            }
            finally
            {
                try
                {
                    _queue.CompleteAdding();
                }
                catch (ObjectDisposedException)
                {
                    // The consumer already disposed the source after cancelling.
                }
            }
        }

        private void RecordFailure(Exception error)
        {
            lock (_failureGate)
            {
                _failure ??= error;
            }
            try
            {
                _cancellation.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // Shutdown already cancelled the token source.
            }
        }
    }

    /// <summary>
    /// Paints one page from the streaming source. The current page stays valid
    /// for a spooler redraw of the same page; advancing to the next page
    /// releases it. A render failure cancels the job instead of emitting a
    /// blank page.
    /// </summary>
    internal static void HandlePrintPage(PrintPageSource source, PrintPageCursor cursor, PrintPageEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(cursor);
        ArgumentNullException.ThrowIfNull(e);

        if (e.Graphics is null || cursor.Index >= source.PageCount)
        {
            e.HasMorePages = false;
            return;
        }

        if (!source.TryGetPage(cursor.Index, out var bitmap, out _) || bitmap is null)
        {
            e.Cancel = true;
            e.HasMorePages = false;
            return;
        }

        var target = e.MarginBounds.Width > 0 && e.MarginBounds.Height > 0
            ? e.MarginBounds
            : e.PageBounds;
        var fitRatio = Math.Min(
            target.Width / Math.Max(1f, bitmap.Width),
            target.Height / Math.Max(1f, bitmap.Height));
        var drawWidth = Math.Max(1f, bitmap.Width * fitRatio);
        var drawHeight = Math.Max(1f, bitmap.Height * fitRatio);
        var drawX = target.X + (target.Width - drawWidth) / 2f;
        var drawY = target.Y + (target.Height - drawHeight) / 2f;

        e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        e.Graphics.DrawImage(bitmap, drawX, drawY, drawWidth, drawHeight);

        cursor.Index++;
        e.HasMorePages = cursor.Index < source.PageCount;
    }

    /// <summary>
    /// Renders one requested page once at print density, honoring the viewer
    /// rotation. Returns null with <paramref name="failure"/> set when the
    /// engine refuses, exceeds the timeout or the job is cancelled.
    /// </summary>
    internal static Bitmap? RenderPage(
        PdfEngine engine,
        PdfDocument document,
        int pageIndex,
        int userRotation,
        CancellationToken cancellationToken,
        out Exception? failure)
    {
        failure = null;
        var size = document.GetPageSize(pageIndex);
        // Quarter turns swap the page axes for the raster size.
        var swap = userRotation is 90 or 270;
        var baseWidth = swap ? size.Height : size.Width;
        var baseHeight = swap ? size.Width : size.Height;
        var rasterWidth = Math.Clamp((int)Math.Round(baseWidth * PrintPixelsPerPoint), 1, MaxPrintPixelDimension);
        var rasterHeight = Math.Clamp((int)Math.Round(baseHeight * PrintPixelsPerPoint), 1, MaxPrintPixelDimension);

        var slot = new RenderSlot();
        var queued = engine.Render(
            document,
            pageIndex,
            rasterWidth,
            rasterHeight,
            rotation: userRotation,
            onSuccess: result =>
            {
                Bitmap? owned = null;
                Exception? copyFailure = null;
                try
                {
                    owned = result.CallerOwns
                        ? result.Page.TakeBitmap()
                        : new Bitmap(result.Page.Bitmap);
                }
                catch (Exception ex)
                {
                    copyFailure = ex;
                }
                finally
                {
                    if (result.CallerOwns)
                    {
                        result.Page.Dispose();
                    }
                }
                slot.Complete(owned, copyFailure);
            },
            onError: ex => slot.Complete(null, ex),
            cache: false);

        if (!queued)
        {
            failure = new InvalidOperationException("The engine did not accept the print render request.");
            return null;
        }

        if (cancellationToken.IsCancellationRequested)
        {
            slot.Abandon();
            failure = new OperationCanceledException("Print rendering was cancelled.", cancellationToken);
            return null;
        }

        try
        {
            if (!slot.Task.Wait(TimeSpan.FromSeconds(RenderTimeoutSeconds), cancellationToken))
            {
                slot.Abandon();
                failure = new TimeoutException($"Print rendering timed out for page {pageIndex + 1}.");
                return null;
            }

            var bitmap = slot.Task.GetAwaiter().GetResult();
            if (cancellationToken.IsCancellationRequested)
            {
                bitmap.Dispose();
                failure = new OperationCanceledException("Print rendering was cancelled.", cancellationToken);
                return null;
            }
            return bitmap;
        }
        catch (OperationCanceledException)
        {
            slot.Abandon();
            failure = new OperationCanceledException("Print rendering was cancelled.", cancellationToken);
            return null;
        }
        catch (Exception ex)
        {
            slot.Abandon();
            failure = ex is AggregateException { InnerException: not null } aggregate
                ? aggregate.InnerException
                : ex;
            return null;
        }
    }

    /// <summary>
    /// Bridges the engine callback to a waitable result. If the consumer times
    /// out or cancels, a late callback disposes its bitmap instead of leaking it.
    /// </summary>
    private sealed class RenderSlot
    {
        private readonly object _gate = new();
        private readonly TaskCompletionSource<Bitmap> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private bool _abandoned;

        public Task<Bitmap> Task => _completion.Task;

        public void Complete(Bitmap? bitmap, Exception? error)
        {
            var dispose = false;
            lock (_gate)
            {
                if (_abandoned)
                {
                    dispose = true;
                }
                else if (error is not null)
                {
                    if (!_completion.TrySetException(error))
                    {
                        dispose = bitmap is not null;
                    }
                }
                else if (bitmap is not null)
                {
                    if (!_completion.TrySetResult(bitmap))
                    {
                        dispose = true;
                    }
                }
                else
                {
                    _completion.TrySetException(new InvalidOperationException("Print rendering returned no bitmap."));
                }
            }
            if (dispose)
            {
                bitmap?.Dispose();
            }
        }

        public void Abandon()
        {
            Bitmap? completedBitmap = null;
            lock (_gate)
            {
                _abandoned = true;
                if (_completion.Task.IsCompletedSuccessfully)
                {
                    completedBitmap = _completion.Task.Result;
                }
            }
            completedBitmap?.Dispose();
        }
    }
}
