using System.Collections.Concurrent;
using CyberPDF.Core.Diagnostics;
using CyberPDF.Core.Documents;
using CyberPDF.Core.Interop;
using CyberPDF.Core.Text;

namespace CyberPDF.Core.Rendering;

/// <summary>
/// The only legal entry point to PDFium. Every native call runs on one dedicated
/// thread, because the engine is not thread-safe: concurrent calls from two
/// threads crash inside PDFium with an illegal instruction, not a managed
/// exception. The UI talks to this class and never touches a handle.
/// </summary>
/// <remarks>
/// Ownership rule: a document is opened, rendered, measured and disposed here.
/// Callers receive it only to name it, and must hand it back through
/// <see cref="CloseDocument"/> instead of disposing it themselves.
/// </remarks>
public sealed class PdfEngine : IDisposable
{
    /// <summary>
    /// Work the user is waiting on: opens, renders, closes, cache clears.
    /// </summary>
    private readonly BlockingCollection<WorkItem> _work = new(new ConcurrentQueue<WorkItem>());

    /// <summary>
    /// Bulk extractions a search queued for pages nobody has looked at yet.
    /// The pump only takes from here once the interactive queue is empty, so a
    /// thousand-page text scan can never starve the render of visible pages.
    /// </summary>
    private readonly ConcurrentQueue<WorkItem> _bulk = new();

    /// <summary>
    /// Wake-up hint for the pump, set by every enqueue and by shutdown. The
    /// pump only ever reads the queues themselves, so a spurious wake-up costs
    /// one empty check and a lost one would deadlock the engine.
    /// </summary>
    private readonly ManualResetEventSlim _workSignal = new(false);
    private readonly Thread _thread;
    private readonly PageBitmapCache _cache;
    private volatile bool _disposed;

    /// <summary>
    /// Documents closed after shutdown started, when the pump may still be
    /// inside a native call on them. They are disposed only once the pump has
    /// exited; direct disposal from the caller would race PDFium.
    /// </summary>
    private readonly ConcurrentQueue<PdfDocument> _shutdownDocuments = new();

    /// <summary>Guards resource disposal so only one path tears down the engine.</summary>
    private int _disposeState;
    private int _resourcesDisposed;

    /// <summary>
    /// True once the pump thread has left its loop. Only then is a native call
    /// on the engine thread impossible, which is what makes disposing a
    /// document from the caller's thread safe.
    /// </summary>
    private volatile bool _pumpFinished;

    public PdfEngine(long cacheBudgetBytes)
    {
        _cache = new PageBitmapCache(cacheBudgetBytes);
        _thread = new Thread(Pump)
        {
            IsBackground = true,
            Name = "CyberPDF.Pdfium",
            // Below normal so rendering never competes with the UI thread for a
            // core; the user waits on the first visible page, nothing else.
            Priority = ThreadPriority.BelowNormal,
        };
        _thread.SetApartmentState(ApartmentState.MTA);
        _thread.Start();
    }

    public PageBitmapCache Cache => _cache;

    /// <summary>True while the engine accepts work.</summary>
    public bool IsRunning => !_disposed;

    /// <summary>
    /// Opens a document on the PDFium thread. The returned document is owned by
    /// the engine; use <see cref="CloseDocument"/> when done with it.
    /// </summary>
    public void OpenDocument(string path, string? password, Action<PdfOpenResult> completed)
    {
        ArgumentNullException.ThrowIfNull(completed);
        Enqueue(new OpenWorkItem(path, password, completed));
    }

    /// <summary>
    /// Queues a page render. All callbacks run on the PDFium thread and the
    /// return value is false when the engine is shutting down. When
    /// <paramref name="tileOffsetY"/> is set the bitmap holds one horizontal
    /// band of a taller page: <paramref name="pixelHeight"/> is the band height
    /// and <paramref name="fullPixelHeight"/> the whole page, which is what
    /// PDFium needs to place the slice. Pass <paramref name="cache"/> false
    /// for one-off rasters such as print pages: PDFium still renders on its
    /// thread, but the result is not looked up in or stored in the page cache,
    /// so a long print job cannot hold tens of megabytes of print-only pixels
    /// and evict interactive viewer tiles.
    /// </summary>
    public bool Render(
        PdfDocument document,
        int pageIndex,
        int pixelWidth,
        int pixelHeight,
        int rotation,
        Action<RenderResult> onSuccess,
        Action<Exception>? onError = null,
        int tileOffsetY = 0,
        int fullPixelHeight = 0,
        bool cache = true)
    {
        ArgumentNullException.ThrowIfNull(document);
        return Enqueue(new RenderWorkItem(
            document, pageIndex, pixelWidth, pixelHeight, rotation,
            onSuccess, onError, tileOffsetY, fullPixelHeight, cache));
    }

    /// <summary>
    /// Extracts the text layer on the PDFium thread. Bulk extractions, the ones
    /// a full-document search queues for pages nobody has looked at yet, go to
    /// the background queue and yield to every interactive request; the default
    /// is interactive because the caller usually needs the layer of a page the
    /// user can see or is about to select from.
    /// </summary>
    public bool GetTextLayer(PdfDocument document, int pageIndex, Action<PageTextLayer> completed, Action<Exception>? onError = null, bool bulk = false)
    {
        ArgumentNullException.ThrowIfNull(document);
        return Enqueue(new TextWorkItem(document, pageIndex, completed, onError), bulk);
    }

    /// <summary>
    /// Reads the document outline on the PDFium thread.
    /// </summary>
    public bool GetBookmarks(PdfDocument document, Action<IReadOnlyList<BookmarkEntry>> completed, Action<Exception>? onError = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        return Enqueue(new BookmarkWorkItem(document, completed, onError));
    }

    /// <summary>
    /// Reads link annotations for a single page on the PDFium thread.
    /// </summary>
    public bool GetLinks(PdfDocument document, int pageIndex, Action<PageLinkLayer> completed, Action<Exception>? onError = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        return Enqueue(new LinkWorkItem(document, pageIndex, completed, onError));
    }

    /// <summary>
    /// Reads document metadata fields on the PDFium thread.
    /// </summary>
    public bool GetMetadata(PdfDocument document, Action<PdfMetadata> completed, Action<Exception>? onError = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        return Enqueue(new MetadataWorkItem(document, completed, onError));
    }

    /// <summary>
    /// Opens a PDF briefly on the PDFium thread to read its page count, then
    /// disposes it immediately. Reports <c>(null, error)</c> when the file
    /// cannot be opened (for example <see cref="PdfOpenError.PasswordRequired"/>).
    /// </summary>
    public bool ProbePageCount(string path, string? password, Action<int?, PdfOpenError> completed)
    {
        ArgumentNullException.ThrowIfNull(completed);
        return Enqueue(new ProbePageCountWorkItem(path, password, completed));
    }

    /// <summary>
    /// Merges one or more PDF documents into <paramref name="outputPath"/> on
    /// the dedicated PDFium thread.
    /// </summary>
    public bool MergeDocuments(
        IReadOnlyList<PdfMergeSource> sources,
        string outputPath,
        Action<PdfMergeResult> completed,
        Action<Exception>? onError = null)
    {
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(completed);
        return Enqueue(new MergeWorkItem(sources, outputPath, completed, onError));
    }

    /// <summary>
    /// Reorders pages in an open PDF into <paramref name="outputPath"/> on the
    /// dedicated PDFium thread and returns the reopened document.
    /// </summary>
    public bool ReorderPages(
        PdfDocument sourceDocument,
        int fromIndex,
        int toIndex,
        string outputPath,
        Action<PdfReorderResult> completed,
        Action<Exception>? onError = null)
    {
        ArgumentNullException.ThrowIfNull(sourceDocument);
        ArgumentNullException.ThrowIfNull(completed);
        return Enqueue(new PageEditWorkItem(
            () => PdfMerger.ReorderPages(sourceDocument, fromIndex, toIndex, outputPath),
            completed,
            onError));
    }

    /// <summary>
    /// Rotates a single page by <paramref name="deltaQuarterTurns"/> into
    /// <paramref name="outputPath"/> on the dedicated PDFium thread and returns
    /// the reopened document.
    /// </summary>
    public bool RotatePage(
        PdfDocument sourceDocument,
        int pageIndex,
        int deltaQuarterTurns,
        string outputPath,
        Action<PdfReorderResult> completed,
        Action<Exception>? onError = null)
    {
        ArgumentNullException.ThrowIfNull(sourceDocument);
        ArgumentNullException.ThrowIfNull(completed);
        return Enqueue(new PageEditWorkItem(
            () => PdfMerger.RotatePage(sourceDocument, pageIndex, deltaQuarterTurns, outputPath),
            completed,
            onError));
    }

    /// <summary>
    /// Removes a single page into <paramref name="outputPath"/> on the
    /// dedicated PDFium thread and returns the reopened document.
    /// </summary>
    public bool DeletePage(
        PdfDocument sourceDocument,
        int pageIndex,
        string outputPath,
        Action<PdfReorderResult> completed,
        Action<Exception>? onError = null)
    {
        ArgumentNullException.ThrowIfNull(sourceDocument);
        ArgumentNullException.ThrowIfNull(completed);
        return Enqueue(new PageEditWorkItem(
            () => PdfMerger.DeletePage(sourceDocument, pageIndex, outputPath),
            completed,
            onError));
    }

    /// <summary>
    /// Extracts the requested 1-based <paramref name="pageRange"/> from an open
    /// PDF into <paramref name="outputPath"/> on the dedicated PDFium thread.
    /// </summary>
    public bool ExtractPages(
        PdfDocument sourceDocument,
        string? pageRange,
        string outputPath,
        Action<PdfMergeResult> completed,
        Action<Exception>? onError = null)
    {
        ArgumentNullException.ThrowIfNull(sourceDocument);
        ArgumentNullException.ThrowIfNull(completed);
        return Enqueue(new ExtractPagesWorkItem(sourceDocument, pageRange, outputPath, completed, onError));
    }

    /// <summary>
    /// Destroys the document on the PDFium thread, after every request already
    /// queued for it. Closing from the UI thread would race the renderer.
    /// </summary>
    public void CloseDocument(PdfDocument document)
    {
        if (document is null)
        {
            return;
        }
        if (_disposed)
        {
            // Shutdown has started: the pump may still be inside a native call
            // on this document, so it cannot be disposed from this thread yet.
            // The pump's finally drains this queue after its last native call.
            _shutdownDocuments.Enqueue(document);
            if (_pumpFinished)
            {
                DrainShutdownDocuments();
            }
            return;
        }
        if (!Enqueue(new CloseWorkItem(document)))
        {
            _shutdownDocuments.Enqueue(document);
            if (_pumpFinished)
            {
                DrainShutdownDocuments();
            }
        }
    }

    /// <summary>
    /// Drops every cached band on the PDFium thread. A zoom, rotation or size
    /// change produces new cache keys for the same pages, so the previous
    /// generation is unreachable and would only be evicted by filling the whole
    /// byte budget first.
    /// </summary>
    public void DropCachedPages()
    {
        Enqueue(new ClearCacheWorkItem());
    }

    private bool Enqueue(WorkItem item) => Enqueue(item, bulk: false);

    private bool Enqueue(WorkItem item, bool bulk)
    {
        if (_disposed)
        {
            return false;
        }
        if (bulk)
        {
            _bulk.Enqueue(item);
            SignalWork();
            return true;
        }
        try
        {
            _work.Add(item);
            SignalWork();
            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException)
        {
            return false;
        }
    }

    private void SignalWork()
    {
        try
        {
            _workSignal.Set();
        }
        catch (ObjectDisposedException)
        {
            // Shutdown already tore the signal down; the pump is exiting.
        }
    }

    /// <summary>
    /// Takes the next unit of work: the interactive queue first, the bulk queue
    /// only when nothing the user waits on is left.
    /// </summary>
    private bool TryTakeNext(out WorkItem item)
    {
        if (_work.TryTake(out var interactive))
        {
            item = interactive;
            return true;
        }
        if (_bulk.TryDequeue(out var bulk))
        {
            item = bulk;
            return true;
        }
        item = null!;
        return false;
    }

    private void Pump()
    {
        try
        {
            while (true)
            {
                if (!TryTakeNext(out var item))
                {
                    // Reset before the second look: an enqueue between the two
                    // checks leaves its item in the queue, and one after the
                    // reset re-arms the signal for the wait below, so no wakeup
                    // is ever lost.
                    _workSignal.Reset();
                    if (!TryTakeNext(out item))
                    {
                        if (_disposed)
                        {
                            break;
                        }
                        _workSignal.Wait();
                        continue;
                    }
                }

                if (item.IsCanceled || _disposed)
                {
                    // Canceling a CloseWorkItem disposes its document; other
                    // items settle without running any native call.
                    item.Cancel();
                    continue;
                }
                try
                {
                    item.Run(this);
                }
                catch (Exception ex)
                {
                    // A managed exception escaping here would kill the thread and
                    // leave the UI waiting forever, so every failure is reported.
                    AppLog.Error($"PDFium work item failed ({item.GetType().Name})", ex);
                    try
                    {
                        item.Fail(ex);
                    }
                    catch (Exception failEx)
                    {
                        // A throwing onError callback must not kill the pump
                        // either; the failure is already on the log.
                        AppLog.Error($"PDFium failure callback threw ({item.GetType().Name})", failEx);
                    }
                }
            }
        }
        catch (ObjectDisposedException)
        {
            // Defensive: Dispose only tears resources down after the pump has
            // finished, so this should not be reachable anymore. If it is, the
            // process is exiting and pending callers already gave up.
        }
        finally
        {
            // From this point no native call can be in flight on the engine
            // thread, which is what CloseDocument and the shutdown queue rely
            // on. Resources are disposed here when Dispose could not join the
            // thread in time, so the cache is never dismantled under a render.
            _pumpFinished = true;
            DisposeResources();
            DrainShutdownDocuments();
        }
    }

    private void DisposeResources()
    {
        if (Interlocked.Exchange(ref _resourcesDisposed, 1) != 0)
        {
            return;
        }
        try
        {
            _work.Dispose();
        }
        catch (ObjectDisposedException)
        {
        }
        try
        {
            _workSignal.Dispose();
        }
        catch (ObjectDisposedException)
        {
        }
        _cache.Dispose();
    }

    private void DrainShutdownDocuments()
    {
        while (_shutdownDocuments.TryDequeue(out var document))
        {
            document.Dispose();
        }
    }

    public void Dispose()
    {
        // Only one caller may start shutdown; a concurrent second call returns
        // instead of racing past an unsynchronized _disposed check.
        if (Interlocked.Exchange(ref _disposeState, 1) != 0)
        {
            return;
        }
        _disposed = true;
        try
        {
            _work.CompleteAdding();
        }
        catch (ObjectDisposedException)
        {
        }
        // Wake the pump so it can observe the shutdown flag and leave instead
        // of sleeping on an empty queue.
        SignalWork();

        // If the pump is inside a long native call the join expires; the pump's
        // finally then disposes the queues and cache once the call returns, so
        // nothing is torn down while PDFium is still using it.
        var joined = _thread.Join(TimeSpan.FromSeconds(2));
        if (joined || _pumpFinished)
        {
            DisposeResources();
            DrainShutdownDocuments();
        }
    }

    // --- Work items ---------------------------------------------------------

    private abstract class WorkItem
    {
        private int _settled;

        public bool IsCanceled { get; private set; }

        public abstract void Run(PdfEngine engine);

        public virtual void Fail(Exception error)
        {
        }

        public void Cancel()
        {
            IsCanceled = true;
            if (Interlocked.Exchange(ref _settled, 1) != 0)
            {
                return;
            }
            OnCanceled();
        }

        protected virtual void OnCanceled()
        {
        }

        protected bool TrySettle() => Interlocked.Exchange(ref _settled, 1) == 0;
    }

    private sealed class OpenWorkItem : WorkItem
    {
        private readonly string _path;
        private readonly string? _password;
        private readonly Action<PdfOpenResult> _completed;

        public OpenWorkItem(string path, string? password, Action<PdfOpenResult> completed)
        {
            _path = path;
            _password = password;
            _completed = completed;
        }

        public override void Run(PdfEngine engine)
        {
            var result = PdfDocument.Open(_path, _password);
            if (!TrySettle())
            {
                result.Document?.Dispose();
                return;
            }
            _completed(result);
        }

        public override void Fail(Exception error)
        {
            if (TrySettle())
            {
                _completed(PdfOpenResult.FromException(error));
            }
        }

        protected override void OnCanceled()
        {
            // Nothing was opened yet when the item is canceled.
        }
    }

    private sealed class RenderWorkItem : WorkItem
    {
        /// <summary>
        /// Guard rail against a zoom or crop combination that would ask for a
        /// bitmap larger than any sane texture or memory budget.
        /// </summary>
        private const int MaxDimension = 16384;

        private readonly PdfDocument _document;
        private readonly int _pageIndex;
        private readonly int _pixelWidth;
        private readonly int _pixelHeight;
        private readonly int _rotation;
        private readonly Action<RenderResult> _onSuccess;
        private readonly Action<Exception>? _onError;
        private readonly int _tileOffsetY;
        private readonly int _fullPixelHeight;
        private readonly bool _cacheResult;

        public RenderWorkItem(
            PdfDocument document,
            int pageIndex,
            int pixelWidth,
            int pixelHeight,
            int rotation,
            Action<RenderResult> onSuccess,
            Action<Exception>? onError,
            int tileOffsetY,
            int fullPixelHeight,
            bool cacheResult)
        {
            _document = document;
            _pageIndex = pageIndex;
            _pixelWidth = pixelWidth;
            _pixelHeight = pixelHeight;
            _rotation = NormalizeRotation(rotation);
            _onSuccess = onSuccess;
            _onError = onError;
            _tileOffsetY = tileOffsetY;
            _fullPixelHeight = fullPixelHeight > 0 ? fullPixelHeight : pixelHeight;
            _cacheResult = cacheResult;
        }

        private CacheKey Key => new(_pageIndex, _pixelWidth, _pixelHeight, _rotation, _tileOffsetY, _fullPixelHeight, _document.Id);

        public override void Run(PdfEngine engine)
        {
            if (_pixelWidth <= 0 || _pixelHeight <= 0
                || _pixelWidth > MaxDimension || _pixelHeight > MaxDimension)
            {
                throw new InvalidOperationException(
                    $"Render size {_pixelWidth}x{_pixelHeight} is outside the supported range.");
            }
            if (_tileOffsetY < 0
                || _fullPixelHeight < _pixelHeight
                || (long)_tileOffsetY + _pixelHeight > _fullPixelHeight)
            {
                throw new InvalidOperationException(
                    $"Render band {_tileOffsetY}+{_pixelHeight} does not fit in a {_fullPixelHeight}px page.");
            }
            if (_document.IsDisposed)
            {
                // The viewer may have raced a close. Fail the item so callers
                // that track in-flight work (PageViewer's _inFlight set) settle
                // instead of waiting forever for a callback that never comes.
                Fail(new ObjectDisposedException(nameof(PdfDocument)));
                return;
            }

            var cache = engine._cache;
            if (_cacheResult && cache.TryGetRetained(Key, out var cached) && cached is not null)
            {
                if (TrySettle())
                {
                    try
                    {
                        _onSuccess(new RenderResult(cached, callerOwns: true));
                    }
                    catch
                    {
                        // The caller never took ownership of the ref, so without
                        // this the bitmap would outlive the process.
                        cached.Dispose();
                        throw;
                    }
                }
                else
                {
                    cached.Dispose();
                }
                return;
            }

            var pageHandle = PdfiumNative.FPDF_LoadPage(_document.Handle, _pageIndex);
            if (pageHandle == IntPtr.Zero)
            {
                throw new InvalidOperationException($"Page {_pageIndex} could not be loaded.");
            }

            using var page = new SafePdfPage(pageHandle);

            // RenderedPage paints straight into the System.Drawing bitmap, so the
            // pixels exist exactly once. A separate native bitmap plus a copy
            // doubled the memory of every visible band.
            var rendered = RenderedPage.Render(
                pageHandle,
                _pixelWidth,
                _pixelHeight,
                _rotation,
                _tileOffsetY,
                _fullPixelHeight);

            if (IsCanceled)
            {
                rendered.Dispose();
                return;
            }

            // Cache acquires its own ref when stored; the caller always owns the
            // initial ref so eviction on the worker thread cannot dispose pixels
            // while PageViewer still holds them. Print rasters opt out of the
            // cache entirely and stay with their caller.
            if (_cacheResult)
            {
                _ = cache.AddAndRetain(Key, rendered);
            }
            if (TrySettle())
            {
                try
                {
                    _onSuccess(new RenderResult(rendered, callerOwns: true));
                }
                catch
                {
                    // Same rule as the cache-hit path: a callback that throws
                    // must not strand the caller's ref.
                    rendered.Dispose();
                    throw;
                }
            }
            else
            {
                rendered.Dispose();
            }
        }

        public override void Fail(Exception error)
        {
            if (TrySettle())
            {
                _onError?.Invoke(error);
            }
        }

        private static int NormalizeRotation(int rotation)
        {
            var normalized = ((rotation % 360) + 360) % 360;
            return normalized % 90 == 0 ? normalized : 0;
        }
    }

    private sealed class TextWorkItem : WorkItem
    {
        private readonly PdfDocument _document;
        private readonly int _pageIndex;
        private readonly Action<PageTextLayer> _completed;
        private readonly Action<Exception>? _onError;

        public TextWorkItem(PdfDocument document, int pageIndex, Action<PageTextLayer> completed, Action<Exception>? onError)
        {
            _document = document;
            _pageIndex = pageIndex;
            _completed = completed;
            _onError = onError;
        }

        public override void Run(PdfEngine engine)
        {
            if (_document.IsDisposed)
            {
                Fail(new ObjectDisposedException(nameof(PdfDocument)));
                return;
            }
            var layer = TextExtractor.Extract(_document, _pageIndex);
            if (TrySettle())
            {
                _completed(layer);
            }
        }

        public override void Fail(Exception error)
        {
            if (TrySettle())
            {
                _onError?.Invoke(error);
            }
        }
    }

    private sealed class BookmarkWorkItem : WorkItem
    {
        private readonly PdfDocument _document;
        private readonly Action<IReadOnlyList<BookmarkEntry>> _completed;
        private readonly Action<Exception>? _onError;

        public BookmarkWorkItem(PdfDocument document, Action<IReadOnlyList<BookmarkEntry>> completed, Action<Exception>? onError)
        {
            _document = document;
            _completed = completed;
            _onError = onError;
        }

        public override void Run(PdfEngine engine)
        {
            if (_document.IsDisposed)
            {
                Fail(new ObjectDisposedException(nameof(PdfDocument)));
                return;
            }
            var bookmarks = BookmarkReader.Read(_document);
            if (TrySettle())
            {
                _completed(bookmarks);
            }
        }

        public override void Fail(Exception error)
        {
            if (TrySettle())
            {
                _onError?.Invoke(error);
            }
        }
    }

    private sealed class LinkWorkItem : WorkItem
    {
        private readonly PdfDocument _document;
        private readonly int _pageIndex;
        private readonly Action<PageLinkLayer> _completed;
        private readonly Action<Exception>? _onError;

        public LinkWorkItem(PdfDocument document, int pageIndex, Action<PageLinkLayer> completed, Action<Exception>? onError)
        {
            _document = document;
            _pageIndex = pageIndex;
            _completed = completed;
            _onError = onError;
        }

        public override void Run(PdfEngine engine)
        {
            if (_document.IsDisposed)
            {
                Fail(new ObjectDisposedException(nameof(PdfDocument)));
                return;
            }
            var links = LinkReader.Read(_document, _pageIndex);
            if (TrySettle())
            {
                _completed(links);
            }
        }

        public override void Fail(Exception error)
        {
            if (TrySettle())
            {
                _onError?.Invoke(error);
            }
        }
    }

    private sealed class MetadataWorkItem : WorkItem
    {
        private readonly PdfDocument _document;
        private readonly Action<PdfMetadata> _completed;
        private readonly Action<Exception>? _onError;

        public MetadataWorkItem(PdfDocument document, Action<PdfMetadata> completed, Action<Exception>? onError)
        {
            _document = document;
            _completed = completed;
            _onError = onError;
        }

        public override void Run(PdfEngine engine)
        {
            if (_document.IsDisposed)
            {
                Fail(new ObjectDisposedException(nameof(PdfDocument)));
                return;
            }
            var metadata = MetadataReader.Read(_document);
            if (TrySettle())
            {
                _completed(metadata);
            }
        }

        public override void Fail(Exception error)
        {
            if (TrySettle())
            {
                _onError?.Invoke(error);
            }
        }
    }

    private sealed class ClearCacheWorkItem : WorkItem
    {
        public override void Run(PdfEngine engine)
        {
            engine._cache.Clear();
            TrySettle();
        }
    }

    private sealed class CloseWorkItem : WorkItem
    {
        private readonly PdfDocument _document;

        public CloseWorkItem(PdfDocument document) => _document = document;

        public override void Run(PdfEngine engine)
        {
            engine._cache.RemovePagesOf(_document);
            _document.Dispose();
            TrySettle();
        }

        public override void Fail(Exception error) => _document.Dispose();

        protected override void OnCanceled() => _document.Dispose();
    }

    private sealed class ProbePageCountWorkItem : WorkItem
    {
        private readonly string _path;
        private readonly string? _password;
        private readonly Action<int?, PdfOpenError> _completed;

        public ProbePageCountWorkItem(string path, string? password, Action<int?, PdfOpenError> completed)
        {
            _path = path;
            _password = password;
            _completed = completed;
        }

        public override void Run(PdfEngine engine)
        {
            var result = PdfDocument.Open(_path, _password);
            int? count = null;
            var error = result.Error;
            if (result.Success && result.Document is not null)
            {
                using (result.Document)
                {
                    count = result.Document.PageCount;
                    error = PdfOpenError.None;
                }
            }
            if (TrySettle())
            {
                _completed(count, error);
            }
        }

        public override void Fail(Exception error)
        {
            if (TrySettle())
            {
                _completed(null, PdfOpenError.Unknown);
            }
        }
    }

    private sealed class MergeWorkItem : WorkItem
    {
        private readonly IReadOnlyList<PdfMergeSource> _sources;
        private readonly string _outputPath;
        private readonly Action<PdfMergeResult> _completed;
        private readonly Action<Exception>? _onError;

        public MergeWorkItem(
            IReadOnlyList<PdfMergeSource> sources,
            string outputPath,
            Action<PdfMergeResult> completed,
            Action<Exception>? onError)
        {
            _sources = sources;
            _outputPath = outputPath;
            _completed = completed;
            _onError = onError;
        }

        public override void Run(PdfEngine engine)
        {
            var result = PdfMerger.Merge(_sources, _outputPath);
            if (TrySettle())
            {
                _completed(result);
            }
        }

        public override void Fail(Exception error)
        {
            if (TrySettle())
            {
                if (_onError is not null)
                {
                    _onError(error);
                }
                else
                {
                    _completed(PdfMergeResult.Fail(_outputPath, PdfOpenError.Unknown, error.Message));
                }
            }
        }
    }

    private sealed class PageEditWorkItem : WorkItem
    {
        private readonly Func<PdfReorderResult> _operation;
        private readonly Action<PdfReorderResult> _completed;
        private readonly Action<Exception>? _onError;

        public PageEditWorkItem(
            Func<PdfReorderResult> operation,
            Action<PdfReorderResult> completed,
            Action<Exception>? onError)
        {
            _operation = operation;
            _completed = completed;
            _onError = onError;
        }

        public override void Run(PdfEngine engine)
        {
            var result = _operation();
            if (TrySettle())
            {
                _completed(result);
            }
            else if (result.Document is not null)
            {
                result.Document.Dispose();
            }
        }

        public override void Fail(Exception error)
        {
            if (TrySettle())
            {
                if (_onError is not null)
                {
                    _onError(error);
                }
                else
                {
                    _completed(PdfReorderResult.Fail(error.Message));
                }
            }
        }
    }

    private sealed class ExtractPagesWorkItem : WorkItem
    {
        private readonly PdfDocument _sourceDocument;
        private readonly string? _pageRange;
        private readonly string _outputPath;
        private readonly Action<PdfMergeResult> _completed;
        private readonly Action<Exception>? _onError;

        public ExtractPagesWorkItem(
            PdfDocument sourceDocument,
            string? pageRange,
            string outputPath,
            Action<PdfMergeResult> completed,
            Action<Exception>? onError)
        {
            _sourceDocument = sourceDocument;
            _pageRange = pageRange;
            _outputPath = outputPath;
            _completed = completed;
            _onError = onError;
        }

        public override void Run(PdfEngine engine)
        {
            var result = PdfMerger.ExtractPages(_sourceDocument, _pageRange, _outputPath);
            if (TrySettle())
            {
                _completed(result);
            }
        }

        public override void Fail(Exception error)
        {
            if (TrySettle())
            {
                if (_onError is not null)
                {
                    _onError(error);
                }
                else
                {
                    _completed(PdfMergeResult.Fail(_outputPath, PdfOpenError.Unknown, error.Message));
                }
            }
        }
    }
}
