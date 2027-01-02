using System.Diagnostics;
using CyberPDF.Common.I18n;
using CyberPDF.Common.Layout;
using CyberPDF.Common.Settings;
using CyberPDF.Core.Diagnostics;
using CyberPDF.Core.Documents;
using CyberPDF.Core.Rendering;
using CyberPDF.UI.Theming;

namespace CyberPDF.UI.Controls;

/// <summary>
/// The left side panel: page thumbnails and the document outline.
/// </summary>
/// <remarks>
/// Thumbnails are rendered as separate pages from the engine queue, with their
/// own small pixel size, so opening the panel never touches the bands the
/// viewer is painting. Only the pages near the scroll position are generated,
/// which keeps a 500 page document from paying for 500 miniatures at once.
///
/// The panel is a single control with two modes instead of two controls that
/// toggle, because a toggling pair leaves both alive and both painting.
/// </remarks>
public sealed class SidePanel : Control
{
    private const int TabHeight = 34;
    private const int ThumbMargin = 10;
    private const int ThumbWidth = 132;
    private const int LabelHeight = 20;
    private const int CacheLimit = 60;

    private readonly PdfEngine _engine;
    private readonly List<ThumbnailSlot> _thumbnails = new();
    private readonly List<BookmarkEntry> _bookmarks = new();
    private readonly List<PersonalBookmark> _personalBookmarks = new();
    private readonly HashSet<int> _personalBookmarkPages = new();
    private readonly Dictionary<int, Bitmap> _thumbCache = new();
    private readonly List<int> _thumbOrder = new();
    private readonly ThinScrollBar _scroll;
    private readonly SmoothScrollPhysics _smooth = new(timeConstantMs: 50.0);
    private readonly System.Windows.Forms.Timer _smoothTimer = new() { Interval = 15 };
    private long _lastSmoothTick;
    private bool _updatingScroll;
    private int _rotation;
    private int _thumbGeneration;
    private bool _darkPageMode;
    private readonly UndoableTextBox _renameBox;
    private const int SplitterWidth = 5;
    private const int DeleteButtonWidth = 22;
    private bool _resizing;
    private bool _hoverSplitter;
    private int _resizeStartX;
    private int _resizeStartWidth;
    private int _renamingPageIndex = -1;
    private bool _cancelingRename;

    private PdfDocument? _document;
    private PdfDocument? _bookmarksLoadedFor;
    private PdfDocument? _bookmarksRequestedFor;
    private int _mode; // 0 = thumbnails, 1 = bookmarks
    private int _currentPage;
    private int _hoverIndex = -1;
    private int _hoverBookmark = -1;
    private bool _hoverBookmarkDelete;
    private int _hoverTab = -1;
    private int _dragCandidatePage = -1;
    private int _draggingPage = -1;
    private int _dropInsertIndex = -1;
    private Point _dragStartPoint;
    private int _dragPointerY;
    private readonly System.Windows.Forms.Timer _dragAutoScrollTimer = new() { Interval = 24 };

    public SidePanel(PdfEngine engine)
    {
        _engine = engine ?? throw new ArgumentNullException(nameof(engine));

        SetStyle(
            ControlStyles.AllPaintingInWmPaint
            | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw
            | ControlStyles.UserPaint
            | ControlStyles.Selectable,
            true);
        BackColor = Theme.Surface;
        TabStop = true;
        AccessibleRole = AccessibleRole.List;
        AccessibleName = Strings.Get("Thumbnails");

        // The app's own thin scrollbar, positioned below the tab header so it
        // never overlaps the tab captions or the right splitter.
        _scroll = new ThinScrollBar { Width = 10, BackColor = Theme.Surface };
        _scroll.ValueChanged += (_, _) =>
        {
            if (!_updatingScroll)
            {
                _smooth.Sync(_scroll.Value);
                _smoothTimer.Stop();
            }
            CancelRenamePersonalBookmark();
            Invalidate();
        };
        _smoothTimer.Tick += OnSmoothScrollTick;
        _dragAutoScrollTimer.Tick += OnDragAutoScrollTick;
        Controls.Add(_scroll);
        LayoutScrollBar();

        _renameBox = new UndoableTextBox
        {
            Visible = false,
            BorderStyle = BorderStyle.FixedSingle,
            Font = new Font("Segoe UI", 9f, FontStyle.Regular, GraphicsUnit.Point),
        };
        _renameBox.KeyDown += (_, ke) =>
        {
            if (ke.KeyCode == Keys.Enter)
            {
                ke.SuppressKeyPress = true;
                ke.Handled = true;
                CommitRenamePersonalBookmark();
            }
            else if (ke.KeyCode == Keys.Escape)
            {
                ke.SuppressKeyPress = true;
                ke.Handled = true;
                CancelRenamePersonalBookmark();
            }
        };
        _renameBox.LostFocus += (_, _) => CommitRenamePersonalBookmark();
        Controls.Add(_renameBox);
    }

    /// <summary>Raised when the user picks a page, from a thumbnail or a bookmark.</summary>
    public event EventHandler<int>? PageRequested;

    /// <summary>Raised when the current tab changes, so the window can rescale it.</summary>
    public event EventHandler? ModeChanged;

    /// <summary>
    /// Raised while the user drags the right edge. The window clamps the width
    /// against its own minimum, because the panel does not know how much room
    /// the document still needs.
    /// </summary>
    public event EventHandler<int>? ResizeRequested;

    /// <summary>Raised once when the drag ends, so the width is written once.</summary>
    public event EventHandler? ResizeCompleted;

    /// <summary>Raised when the user clicks the remove button on a personal bookmark row.</summary>
    public event EventHandler<int>? PersonalBookmarkDeleteRequested;

    /// <summary>Raised when the user renames a personal bookmark inline.</summary>
    public event EventHandler<(int PageIndex, string NewLabel)>? PersonalBookmarkRenameRequested;

    /// <summary>Raised when the user drags a thumbnail to reorder pages in the document.</summary>
    public event EventHandler<(int FromPage, int ToPage)>? PageReorderRequested;

    /// <summary>Raised when the user rotates a single page from the thumbnail context menu.</summary>
    public event EventHandler<(int PageIndex, int DeltaQuarterTurns)>? PageRotateRequested;

    /// <summary>Raised when the user deletes a page from the thumbnail context menu.</summary>
    public event EventHandler<int>? PageDeleteRequested;

    /// <summary>Raised when the user extracts pages from the thumbnail context menu.</summary>
    public event EventHandler<int>? PageExtractRequested;

    /// <summary>Optional builder so the host window can supply Undo/Redo state and shortcut hints.</summary>
    public Func<int, IReadOnlyList<ContextMenuItem>>? ThumbnailContextMenuProvider { get; set; }

    internal ThemedContextMenu? LastThumbnailMenuForTest { get; private set; }

    internal bool IsDraggingPage => _draggingPage >= 0;

    internal int ScrollValue
    {
        get => _scroll.Value;
        set => ApplyScrollValue(value, syncSmooth: true);
    }

    public int Mode => _mode;

    public int BookmarkCount => _bookmarks.Count + _personalBookmarks.Count;

    public int ThumbnailCount => _thumbCache.Count;

    public void SetTab(int mode)
    {
        if (mode == _mode)
        {
            return;
        }
        CancelRenamePersonalBookmark();
        FinishPageDrag(commit: false);
        _mode = mode == 0 ? 0 : 1;
        _hoverBookmark = -1;
        _hoverBookmarkDelete = false;
        AccessibleName = Strings.Get(_mode == 1 ? "Bookmarks" : "Thumbnails");
        _smooth.Sync(0);
        _smoothTimer.Stop();
        _scroll.Value = 0;
        UpdateScrollBar();
        Invalidate();
        ModeChanged?.Invoke(this, EventArgs.Empty);
    }

    public void SetDocument(PdfDocument? document)
    {
        if (ReferenceEquals(_document, document) && document is not null)
        {
            return;
        }
        CancelRenamePersonalBookmark();
        FinishPageDrag(commit: false);
        _document = document;
        _bookmarksLoadedFor = null;
        _bookmarksRequestedFor = null;
        _bookmarks.Clear();
        _personalBookmarks.Clear();
        _personalBookmarkPages.Clear();
        ClearThumbnails();
        _currentPage = 0;
        _hoverBookmark = -1;
        _hoverBookmarkDelete = false;
        _hoverIndex = -1;
        _smooth.Sync(0);
        _smoothTimer.Stop();
        _scroll.Value = 0;

        if (document is null)
        {
            UpdateScrollBar();
            Invalidate();
            return;
        }

        // A4 at the thumbnail width, so the placeholder list has the right
        // height before a single miniature exists. The slot follows the active
        // rotation, so a rotated landscape page gets a landscape thumbnail.
        _thumbnails.Clear();
        for (var i = 0; i < document.PageCount; i++)
        {
            _thumbnails.Add(new ThumbnailSlot(i, ThumbnailHeight(document, i)));
        }

        UpdateScrollBar();
        Invalidate();
    }

    /// <summary>Reads the outline on the PDFium thread and repaints when it lands.</summary>
    public void LoadBookmarks()
    {
        if (_document is null
            || ReferenceEquals(_bookmarksLoadedFor, _document)
            || ReferenceEquals(_bookmarksRequestedFor, _document))
        {
            return;
        }
        var document = _document;
        _bookmarksRequestedFor = document;
        _engine.GetBookmarks(
            document,
            entries =>
            {
                if (IsDisposed || document != _document)
                {
                    return;
                }

                // The engine thread invokes this callback while the UI thread
                // paints and reads _bookmarks, so the mutation is marshaled like
                // every other engine callback.
                BeginInvoke(() =>
                {
                    if (IsDisposed || document != _document)
                    {
                        return;
                    }
                    _bookmarksLoadedFor = document;
                    _bookmarksRequestedFor = null;
                    _bookmarks.Clear();
                    _bookmarks.AddRange(entries);
                    UpdateScrollBar();
                    Invalidate();
                });
            },
            error =>
            {
                try
                {
                    BeginInvoke(() =>
                    {
                        if (!IsDisposed && ReferenceEquals(_bookmarksRequestedFor, document))
                        {
                            _bookmarksRequestedFor = null;
                        }
                    });
                }
                catch (InvalidOperationException)
                {
                    // Window already gone.
                }
                AppLog.Error("Bookmark load failed", error);
            });
    }

    /// <summary>Replaces the personal user bookmarks shown in the panel and thumbnail ribbons.</summary>
    public void SetPersonalBookmarks(IReadOnlyList<PersonalBookmark>? bookmarks)
    {
        _personalBookmarks.Clear();
        _personalBookmarkPages.Clear();
        if (bookmarks is not null)
        {
            foreach (var bookmark in bookmarks.OrderBy(b => b.PageIndex))
            {
                if (bookmark is null || bookmark.PageIndex < 0 || !_personalBookmarkPages.Add(bookmark.PageIndex))
                {
                    continue;
                }
                _personalBookmarks.Add(bookmark);
            }
        }
        UpdateScrollBar();
        Invalidate();
    }

    private int ThumbnailHeight(PdfDocument document, int pageIndex)
    {
        var size = document.GetPageSize(pageIndex);
        var quarterTurn = _rotation is 90 or 270;
        var ratio = quarterTurn
            ? (size.Height <= 0 ? 1f / 1.414f : size.Width / size.Height)
            : (size.Width <= 0 ? 1.414f : size.Height / size.Width);
        return Math.Max(24, (int)Math.Round(ThumbWidth * ratio));
    }

    /// <summary>
    /// Syncs thumbnails with the viewer rotation. Existing miniatures were
    /// rendered at the old orientation and slot sizes, so the cache clears,
    /// heights swap for quarter turns, and the visible ones re-render.
    /// </summary>
    public void SetRotation(int degrees)
    {
        var normalized = ((degrees % 360) + 360) % 360;
        if (_rotation == normalized)
        {
            return;
        }
        _rotation = normalized;
        ClearThumbnails();
        if (_document is not null)
        {
            foreach (var slot in _thumbnails)
            {
                slot.Height = ThumbnailHeight(_document, slot.PageIndex);
            }
            UpdateScrollBar();
            EnsureAround(_currentPage);
            RevealThumbnail(_currentPage);
        }
        Invalidate();
    }

    /// <summary>Syncs the dark page filter so thumbnails match the viewer pages.</summary>
    public void SetDarkPageMode(bool enabled)
    {
        if (_darkPageMode == enabled)
        {
            return;
        }
        _darkPageMode = enabled;
        Invalidate();
    }

    /// <summary>Marks the page the viewport is on; the thumbnail list highlights it.</summary>
    public void SetCurrentPage(int pageIndex)
    {
        if (pageIndex == _currentPage)
        {
            return;
        }
        _currentPage = pageIndex;
        EnsureThumbnail(pageIndex);
        RevealThumbnail(pageIndex);
        Invalidate();
    }

    /// <summary>Scrolls the list so the current thumbnail is on screen.</summary>
    private void RevealThumbnail(int pageIndex)
    {
        if (pageIndex < 0 || pageIndex >= _thumbnails.Count)
        {
            return;
        }
        var top = 0;
        for (var i = 0; i < pageIndex; i++)
        {
            top += _thumbnails[i].Height + LabelHeight + ThumbMargin;
        }
        var visible = Math.Max(1, ClientSize.Height - TabHeight);
        var slotHeight = _thumbnails[pageIndex].Height + LabelHeight + ThumbMargin;
        if (top < _scroll.Value)
        {
            ApplyScrollValue(Math.Max(0, top), syncSmooth: true);
        }
        else if (top + slotHeight > _scroll.Value + visible)
        {
            ApplyScrollValue(Math.Max(0, Math.Min(top, Math.Max(0, ContentHeight - visible))), syncSmooth: true);
        }
    }

    /// <summary>
    /// Generates the miniatures around a page, nearest first. Called when the
    /// scroll position changes, so the panel follows the document instead of
    /// rendering every page up front.
    /// </summary>
    public void EnsureAround(int pageIndex, int radius = 3)
    {
        if (_document is null)
        {
            return;
        }
        EnsureThumbnail(pageIndex);
        for (var offset = 1; offset <= radius; offset++)
        {
            EnsureThumbnail(pageIndex + offset);
            EnsureThumbnail(pageIndex - offset);
        }
    }

    private void EnsureThumbnail(int pageIndex)
    {
        if (_document is null || pageIndex < 0 || pageIndex >= _thumbnails.Count)
        {
            return;
        }
        if (_thumbCache.ContainsKey(pageIndex))
        {
            return;
        }
        if (!_thumbnails[pageIndex].Requested)
        {
            _thumbnails[pageIndex].Requested = true;
        }
        else
        {
            return;
        }

        var document = _document;
        var slot = _thumbnails[pageIndex];
        var generation = _thumbGeneration;

        // Same aspect as the rotated viewer page, at thumbnail width. The LRU
        // in Store bounds the memory, so there is no request-count gate: every
        // page of any document can render as the user scrolls the list.
        var width = ThumbWidth;
        var height = Math.Max(1, slot.Height);
        _engine.Render(
            document,
            pageIndex,
            width,
            height,
            rotation: _rotation,
            onSuccess: result =>
            {
                if (IsDisposed)
                {
                    if (result.CallerOwns)
                    {
                        result.Page.Dispose();
                    }
                    return;
                }

                // Copy on the worker thread while the cached bitmap is still
                // guaranteed alive; a concurrent DropCachedPages on zoom/refit
                // could otherwise free a cache-owned page before BeginInvoke runs.
                Bitmap? copy = null;
                try
                {
                    var page = result.Page;
                    if (!page.IsDisposed)
                    {
                        copy = new Bitmap(page.Width, page.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                        using var graphics = Graphics.FromImage(copy);
                        graphics.Clear(Theme.Paper);
                        graphics.DrawImageUnscaled(page.Bitmap, 0, 0);
                    }
                }
                finally
                {
                    if (result.CallerOwns)
                    {
                        result.Page.Dispose();
                    }
                }

                if (copy is null)
                {
                    return;
                }

                try
                {
                    BeginInvoke(() =>
                    {
                        if (IsDisposed || document != _document || generation != _thumbGeneration)
                        {
                            copy.Dispose();
                            return;
                        }
                        Store(pageIndex, copy);
                    });
                }
                catch (InvalidOperationException)
                {
                    // The window closed while the miniature was rendering.
                    copy.Dispose();
                }
            },
            onError: error =>
            {
                // A failed miniature must be requestable again, or its slot
                // stays blank until the document changes.
                try
                {
                    BeginInvoke(() =>
                    {
                        if (!IsDisposed
                            && document == _document
                            && generation == _thumbGeneration
                            && pageIndex < _thumbnails.Count)
                        {
                            _thumbnails[pageIndex].Requested = false;
                        }
                    });
                }
                catch (InvalidOperationException)
                {
                    // The window closed before the retry could be queued.
                }
                AppLog.Error($"Thumbnail render failed for page {pageIndex}", error);
            });
    }

    private void Store(int pageIndex, Bitmap copy)
    {
        if (_thumbCache.TryGetValue(pageIndex, out var existing))
        {
            existing.Dispose();
        }
        _thumbCache[pageIndex] = copy;
        _thumbOrder.Add(pageIndex);
        while (_thumbOrder.Count > CacheLimit)
        {
            var evicted = _thumbOrder[0];
            _thumbOrder.RemoveAt(0);
            if (evicted == pageIndex)
            {
                continue;
            }
            if (_thumbCache.Remove(evicted, out var bitmap))
            {
                bitmap.Dispose();
            }
            // Evicted pages are requestable again: scrolling back re-renders.
            if (evicted >= 0 && evicted < _thumbnails.Count)
            {
                _thumbnails[evicted].Requested = false;
            }
        }
        Invalidate();
    }

    private void ClearThumbnails()
    {
        // Invalidate in-flight renders so an old orientation cannot land in
        // the cache after a rotation change.
        _thumbGeneration++;
        foreach (var bitmap in _thumbCache.Values)
        {
            bitmap.Dispose();
        }
        _thumbCache.Clear();
        _thumbOrder.Clear();
        foreach (var slot in _thumbnails)
        {
            slot.Requested = false;
        }
    }

    private int ScrollReserve => _scroll.Visible ? _scroll.Width : 0;

    private void LayoutScrollBar()
    {
        var scale = DeviceDpi > 0 ? DeviceDpi / 96f : 1f;
        var barWidth = Math.Max(8, (int)Math.Round(10 * scale));
        var top = TabHeight;
        var left = Math.Max(0, ClientSize.Width - SplitterWidth - barWidth);
        var height = Math.Max(1, ClientSize.Height - top);
        _scroll.Bounds = new Rectangle(left, top, barWidth, height);
    }

    private void UpdateScrollBar()
    {
        var visibleHeight = Math.Max(1, ClientSize.Height - TabHeight);
        var contentHeight = ContentHeight;
        var needsScroll = contentHeight > visibleHeight;
        _scroll.Visible = needsScroll;
        _scroll.Maximum = Math.Max(0, contentHeight);
        _scroll.LargeChange = visibleHeight;
        if (!needsScroll)
        {
            ApplyScrollValue(0, syncSmooth: true);
        }
        else
        {
            var maxOffset = Math.Max(0, contentHeight - visibleHeight);
            if (_scroll.Value > maxOffset)
            {
                ApplyScrollValue(maxOffset, syncSmooth: true);
            }
        }
    }

    private bool IsBookmarks => _mode == 1;

    private int RowHeight => IsBookmarks ? 30 : 0;

    private int ContentHeight
    {
        get
        {
            if (IsBookmarks)
            {
                return Math.Max(0, BuildBookmarkRows().Count * RowHeight + ThumbMargin);
            }
            var total = ThumbMargin;
            foreach (var slot in _thumbnails)
            {
                total += slot.Height + LabelHeight + ThumbMargin;
            }
            return total;
        }
    }

    protected override void OnBackColorChanged(EventArgs e)
    {
        base.OnBackColorChanged(e);
        if (_scroll is not null)
        {
            _scroll.BackColor = BackColor;
            _scroll.Invalidate();
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        LayoutScrollBar();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutScrollBar();
        UpdateScrollBar();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        ThemePainter.PrepareHighQuality(g);
        g.Clear(Theme.Surface);

        DrawTabs(g);

        var state = g.Save();
        g.SetClip(new Rectangle(0, TabHeight, Width, Math.Max(0, Height - TabHeight)));
        if (IsBookmarks)
        {
            DrawBookmarks(g);
        }
        else
        {
            DrawThumbnails(g);
        }
        g.Restore(state);

        // Splitter: a hot strip on the right edge, slightly brighter on hover so
        // it reads as draggable instead of as a plain border.
        var splitterRect = new Rectangle(Width - SplitterWidth, 0, SplitterWidth, Height);
        using (var splitter = new SolidBrush(_hoverSplitter ? Theme.Hover : Theme.Surface))
        {
            g.FillRectangle(splitter, splitterRect);
        }
        using var border = new Pen(Theme.Border);
        g.DrawLine(border, Width - 1, 0, Width - 1, Height);
    }

    private void DrawTabs(Graphics g)
    {
        var tabsWidth = Math.Max(1, Width - SplitterWidth);
        var half = tabsWidth / 2;
        var thumbs = new Rectangle(0, 0, half, TabHeight);
        var marks = new Rectangle(half, 0, tabsWidth - half, TabHeight);

        using (var strip = new SolidBrush(Theme.Bg))
        {
            g.FillRectangle(strip, 0, 0, tabsWidth, TabHeight);
        }

        if (_hoverTab == 0 && _mode != 0)
        {
            using var hover = new SolidBrush(Theme.Hover);
            g.FillRectangle(hover, thumbs);
        }
        else if (_hoverTab == 1 && _mode != 1)
        {
            using var hover = new SolidBrush(Theme.Hover);
            g.FillRectangle(hover, marks);
        }

        var thumbsTitle = Strings.Get("Thumbnails");
        var marksTitle = Strings.Get("Bookmarks");
        _truncatedTabTitles =
        [
            MeasureTruncatedTabTitle(thumbsTitle, thumbs, _mode == 0),
            MeasureTruncatedTabTitle(marksTitle, marks, _mode == 1),
        ];
        DrawTabLabel(g, thumbsTitle, thumbs, _mode == 0);
        DrawTabLabel(g, marksTitle, marks, _mode == 1);

        using var border = new Pen(Theme.Border);
        g.DrawLine(border, 0, TabHeight - 1, tabsWidth, TabHeight - 1);
        using var accent = new Pen(Theme.Accent, 2f);
        if (_mode == 0)
        {
            g.DrawLine(accent, 0, TabHeight - 2, half, TabHeight - 2);
        }
        else
        {
            g.DrawLine(accent, half, TabHeight - 2, tabsWidth, TabHeight - 2);
        }
    }

    private static void DrawTabLabel(Graphics g, string text, Rectangle bounds, bool active)
    {
        using var font = new Font("Segoe UI", 9f, active ? FontStyle.Bold : FontStyle.Regular);
        ThemePainter.DrawCenteredText(g, text, font, active ? Theme.Text : Theme.TextMuted, bounds);
    }

    /// <summary>
    /// Label of the hovered panel tab when its caption is truncated, else null.
    /// Used by the shared tooltip so a clipped tab title stays readable.
    /// </summary>
    public string? HoveredTruncatedTabTitle
    {
        get
        {
            if (_hoverTab is not (0 or 1) || _truncatedTabTitles is null)
            {
                return null;
            }
            return _truncatedTabTitles[_hoverTab];
        }
    }

    private string?[] _truncatedTabTitles = [null, null];

    private static string? MeasureTruncatedTabTitle(string text, Rectangle bounds, bool active)
    {
        using var font = new Font("Segoe UI", 9f, active ? FontStyle.Bold : FontStyle.Regular);
        var size = TextRenderer.MeasureText(text, font);
        return size.Width > bounds.Width ? text : null;
    }

    private void DrawThumbnails(Graphics g)
    {
        var top = TabHeight - _scroll.Value;
        foreach (var slot in _thumbnails)
        {
            var rowTop = top + ThumbMargin;
            var rowHeight = slot.Height + LabelHeight + ThumbMargin;
            top += rowHeight;

            if (top < TabHeight || rowTop > Height)
            {
                continue;
            }

            var left = (Width - SplitterWidth - ScrollReserve - ThumbWidth) / 2;
            var paper = new Rectangle(left, rowTop, ThumbWidth, slot.Height);

            if (_thumbCache.TryGetValue(slot.PageIndex, out var bitmap))
            {
                var attrs = _darkPageMode ? PageViewer.GetDarkImageAttributes() : null;
                if (attrs is null)
                {
                    g.DrawImage(bitmap, paper);
                }
                else
                {
                    g.DrawImage(bitmap, paper, 0, 0, bitmap.Width, bitmap.Height, GraphicsUnit.Pixel, attrs);
                }
            }
            else
            {
                using var placeholder = new SolidBrush(Theme.Canvas);
                g.FillRectangle(placeholder, paper);
                EnsureThumbnail(slot.PageIndex);
            }

            var selected = slot.PageIndex == _currentPage;
            var isDragged = slot.PageIndex == _draggingPage;
            var hovered = slot.PageIndex == _hoverIndex && !selected && _draggingPage < 0;
            var frameColor = isDragged || selected ? Theme.Accent : hovered ? Theme.BorderStrong : Theme.Border;
            using (var pen = new Pen(frameColor, isDragged || selected ? 2f : 1f))
            {
                g.DrawRectangle(pen, paper);
            }
            if (isDragged)
            {
                using var veil = new SolidBrush(Color.FromArgb(95, Theme.Surface));
                g.FillRectangle(veil, paper);
            }

            if (_personalBookmarkPages.Contains(slot.PageIndex))
            {
                DrawBookmarkRibbon(g, paper);
            }

            using var font = new Font("Segoe UI", 8.5f, selected ? FontStyle.Bold : FontStyle.Regular);
            ThemePainter.DrawCenteredText(
                g,
                Strings.Format("PageNumber", slot.PageIndex + 1),
                font,
                selected ? Theme.Text : Theme.TextMuted,
                new Rectangle(left, rowTop + slot.Height, ThumbWidth, LabelHeight));
        }

        if (_draggingPage >= 0 && _dropInsertIndex >= 0
            && _dropInsertIndex != _draggingPage && _dropInsertIndex != _draggingPage + 1)
        {
            var barY = Math.Clamp(InsertBarY(_dropInsertIndex), TabHeight + 2, Math.Max(TabHeight + 2, Height - 4));
            var barLeft = Math.Max(6, (Width - SplitterWidth - ScrollReserve - ThumbWidth) / 2 - 4);
            var barRight = Math.Min(Width - SplitterWidth - ScrollReserve - 6, barLeft + ThumbWidth + 8);
            if (barRight > barLeft + 12)
            {
                using var barPen = new Pen(Theme.Accent, 2f);
                g.DrawLine(barPen, barLeft + 3, barY, barRight - 3, barY);
                using var dotBrush = new SolidBrush(Theme.Accent);
                g.FillEllipse(dotBrush, barLeft, barY - 3, 6, 6);
                g.FillEllipse(dotBrush, barRight - 6, barY - 3, 6, 6);
            }
        }
    }

    private static void DrawBookmarkRibbon(Graphics g, Rectangle paper)
    {
        var x = paper.Right - 13;
        var y = paper.Top;
        var pts = new[]
        {
            new Point(x, y),
            new Point(x + 9, y),
            new Point(x + 9, y + 13),
            new Point(x + 4, y + 9),
            new Point(x, y + 13),
        };
        ThemePainter.PrepareHighQuality(g);
        using var fill = new SolidBrush(Theme.Accent);
        g.FillPolygon(fill, pts);
    }

    private readonly record struct BookmarkListRow(bool IsHeader, bool IsPersonal, int PageIndex, int Depth, string Title);

    private List<BookmarkListRow> BuildBookmarkRows()
    {
        var rows = new List<BookmarkListRow>(_personalBookmarks.Count + _bookmarks.Count + 2);
        if (_personalBookmarks.Count > 0)
        {
            rows.Add(new BookmarkListRow(true, true, -1, 0, Strings.Get("MyBookmarks")));
            foreach (var b in _personalBookmarks)
            {
                var label = string.IsNullOrWhiteSpace(b.Label)
                    ? Strings.Format("BookmarkPageLabel", b.PageIndex + 1)
                    : b.Label;
                rows.Add(new BookmarkListRow(false, true, b.PageIndex, 0, label));
            }
        }

        if (_bookmarks.Count > 0)
        {
            if (_personalBookmarks.Count > 0)
            {
                rows.Add(new BookmarkListRow(true, false, -1, 0, Strings.Get("DocumentOutline")));
            }
            foreach (var entry in _bookmarks)
            {
                rows.Add(new BookmarkListRow(false, false, entry.PageIndex, entry.Depth, entry.Title));
            }
        }

        return rows;
    }

    private static Rectangle DeleteButtonBounds(Rectangle row)
        => new(row.Right - DeleteButtonWidth - 4, row.Top + (row.Height - DeleteButtonWidth) / 2, DeleteButtonWidth, DeleteButtonWidth);

    private void DrawBookmarks(Graphics g)
    {
        var rows = BuildBookmarkRows();
        if (rows.Count == 0)
        {
            using var font = new Font("Segoe UI", 9f);
            ThemePainter.DrawCenteredText(
                g,
                Strings.Get("NoBookmarks"),
                font,
                Theme.TextMuted,
                new Rectangle(ThumbMargin, TabHeight + 40, Width - ThumbMargin * 2 - 12, 60));
            return;
        }

        var top = TabHeight - _scroll.Value;
        for (var i = 0; i < rows.Count; i++)
        {
            var entry = rows[i];
            var row = new Rectangle(0, top, Width - SplitterWidth - ScrollReserve, RowHeight);
            top += RowHeight;

            if (row.Bottom < TabHeight || row.Top > Height)
            {
                continue;
            }

            if (entry.IsHeader)
            {
                using var headerFont = new Font("Segoe UI", 7.75f, FontStyle.Bold);
                using var headerBrush = new SolidBrush(Theme.TextMuted);
                using var sep = new Pen(Theme.Border);
                var headerBounds = new Rectangle(ThumbMargin, row.Top, Math.Max(10, row.Width - ThumbMargin * 2), row.Height);
                TextRenderer.DrawText(g, entry.Title, headerFont, headerBounds, Theme.TextMuted,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                g.DrawLine(sep, ThumbMargin, row.Bottom - 1, row.Right - ThumbMargin, row.Bottom - 1);
                continue;
            }

            if (i == _hoverBookmark)
            {
                using var hover = new SolidBrush(Theme.Hover);
                g.FillRectangle(hover, row);
            }

            var indent = ThumbMargin + entry.Depth * 14;
            if (entry.IsPersonal)
            {
                var iconBox = new Rectangle(indent, row.Top + (row.Height - 14) / 2, 14, 14);
                Icons.Draw(g, IconKind.BookmarkFilled, iconBox, Theme.Accent);
                indent += 18;
            }

            var deleteReserve = entry.IsPersonal ? DeleteButtonWidth + 6 : 6;
            using var font = new Font("Segoe UI", 9f);
            var textBounds = new Rectangle(indent, row.Top, Math.Max(10, row.Width - indent - deleteReserve), row.Height);
            var active = entry.PageIndex == _currentPage;
            using var brush = new SolidBrush(active ? Theme.Text : Theme.TextMuted);
            using var format = new StringFormat
            {
                LineAlignment = StringAlignment.Center,
                Alignment = StringAlignment.Near,
                Trimming = StringTrimming.EllipsisCharacter,
                FormatFlags = StringFormatFlags.NoWrap,
            };
            g.DrawString(entry.Title, font, brush, textBounds, format);

            if (entry.IsPersonal && i == _hoverBookmark)
            {
                var delBounds = DeleteButtonBounds(row);
                if (_hoverBookmarkDelete)
                {
                    using var delBg = new SolidBrush(Theme.Pressed);
                    ThemePainter.FillRounded(g, delBounds, 4, Theme.Pressed);
                }
                Icons.Draw(g, IconKind.Close, Rectangle.Inflate(delBounds, -4, -4), _hoverBookmarkDelete ? Theme.Text : Theme.TextMuted);
            }
        }
    }

    private void BeginRenamePersonalBookmark(int rowIndex, int pageIndex, string currentLabel)
    {
        CancelRenamePersonalBookmark();

        var rowTop = TabHeight - _scroll.Value + rowIndex * RowHeight;
        if (rowTop < TabHeight || rowTop + RowHeight > Height)
        {
            return;
        }

        var left = ThumbMargin + 18;
        var width = Math.Max(48, Width - SplitterWidth - ScrollReserve - left - 6);
        var boxHeight = Math.Max(20, _renameBox.PreferredHeight);
        var top = rowTop + Math.Max(1, (RowHeight - boxHeight) / 2);

        _renamingPageIndex = pageIndex;
        _renameBox.BackColor = Theme.Canvas;
        _renameBox.ForeColor = Theme.Text;
        _renameBox.Bounds = new Rectangle(left, top, width, boxHeight);
        _renameBox.Text = currentLabel;
        _renameBox.Visible = true;
        _renameBox.BringToFront();
        _renameBox.Focus();
        _renameBox.SelectAll();
    }

    private void CommitRenamePersonalBookmark()
    {
        if (_renamingPageIndex < 0 || _cancelingRename)
        {
            return;
        }

        var pageIndex = _renamingPageIndex;
        var trimmed = _renameBox.Text.Trim();
        var finalLabel = string.IsNullOrEmpty(trimmed)
            ? Strings.Format("BookmarkPageLabel", pageIndex + 1)
            : trimmed;

        _cancelingRename = true;
        _renamingPageIndex = -1;
        _renameBox.Visible = false;
        _cancelingRename = false;

        foreach (var item in _personalBookmarks)
        {
            if (item.PageIndex == pageIndex)
            {
                item.Label = finalLabel;
                break;
            }
        }
        Invalidate();
        PersonalBookmarkRenameRequested?.Invoke(this, (pageIndex, finalLabel));
    }

    private void CancelRenamePersonalBookmark()
    {
        if (_renamingPageIndex < 0 && !_renameBox.Visible)
        {
            return;
        }

        _cancelingRename = true;
        _renamingPageIndex = -1;
        _renameBox.Visible = false;
        _cancelingRename = false;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (_renameBox.Visible && !_renameBox.Bounds.Contains(e.Location))
        {
            CommitRenamePersonalBookmark();
        }
        Focus();

        if (e.Button == MouseButtons.Right && IsBookmarks && e.Y >= TabHeight)
        {
            var rows = BuildBookmarkRows();
            var index = (e.Y + _scroll.Value - TabHeight) / RowHeight;
            if (index >= 0 && index < rows.Count && !rows[index].IsHeader && rows[index].IsPersonal)
            {
                var entry = rows[index];
                var menu = ThemedContextMenu.Create(
                    new ContextMenuItem(Strings.Get("RenameBookmark"), () => BeginRenamePersonalBookmark(index, entry.PageIndex, entry.Title), IconKind.Highlight, true),
                    new ContextMenuItem(Strings.Get("RemoveBookmark"), () => PersonalBookmarkDeleteRequested?.Invoke(this, entry.PageIndex), IconKind.Close, true));
                menu.ShowClamped(PointToScreen(e.Location));
            }
            return;
        }

        if (e.Button == MouseButtons.Right && !IsBookmarks && e.Y >= TabHeight)
        {
            var rightClickedPage = PageAt(e.Location);
            if (rightClickedPage >= 0)
            {
                ShowThumbnailContextMenu(rightClickedPage, e.Location);
            }
            return;
        }

        if (e.Button != MouseButtons.Left)
        {
            return;
        }
        if (IsOnSplitter(e.X))
        {
            _resizing = true;
            _resizeStartX = PointToScreen(new Point(e.X, 0)).X;
            _resizeStartWidth = Width;
            Capture = true;
            return;
        }
        if (e.Y < TabHeight)
        {
            SetTab(e.X < Math.Max(1, Width - SplitterWidth) / 2 ? 0 : 1);
            return;
        }

        if (IsBookmarks)
        {
            var rows = BuildBookmarkRows();
            var index = (e.Y + _scroll.Value - TabHeight) / RowHeight;
            if (index >= 0 && index < rows.Count && !rows[index].IsHeader)
            {
                var entry = rows[index];
                if (entry.IsPersonal)
                {
                    var rowY = TabHeight - _scroll.Value + index * RowHeight;
                    var rowRect = new Rectangle(0, rowY, Width - SplitterWidth - ScrollReserve, RowHeight);
                    if (DeleteButtonBounds(rowRect).Contains(e.Location))
                    {
                        PersonalBookmarkDeleteRequested?.Invoke(this, entry.PageIndex);
                        return;
                    }
                }
                PageRequested?.Invoke(this, entry.PageIndex);
            }
            return;
        }

        var page = PageAt(e.Location);
        if (page >= 0)
        {
            if (_thumbnails.Count >= 2)
            {
                _dragCandidatePage = page;
                _dragStartPoint = e.Location;
            }
            else
            {
                _currentPage = page;
                Invalidate();
                PageRequested?.Invoke(this, page);
            }
        }
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if (e.Button != MouseButtons.Left || !IsBookmarks || e.Y < TabHeight)
        {
            return;
        }

        var rows = BuildBookmarkRows();
        var index = (e.Y + _scroll.Value - TabHeight) / RowHeight;
        if (index < 0 || index >= rows.Count || rows[index].IsHeader || !rows[index].IsPersonal)
        {
            return;
        }

        var rowY = TabHeight - _scroll.Value + index * RowHeight;
        var rowRect = new Rectangle(0, rowY, Width - SplitterWidth - ScrollReserve, RowHeight);
        if (!DeleteButtonBounds(rowRect).Contains(e.Location))
        {
            BeginRenamePersonalBookmark(index, rows[index].PageIndex, rows[index].Title);
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);

        if (_resizing)
        {
            var now = PointToScreen(new Point(e.X, 0)).X;
            ResizeRequested?.Invoke(this, _resizeStartWidth + (now - _resizeStartX));
            return;
        }

        if (_dragCandidatePage >= 0 && (e.Button & MouseButtons.Left) != 0 && _draggingPage < 0)
        {
            if (Math.Abs(e.Y - _dragStartPoint.Y) >= 6 || Math.Abs(e.X - _dragStartPoint.X) >= 6)
            {
                _draggingPage = _dragCandidatePage;
                _dragPointerY = e.Y;
                _dropInsertIndex = ComputeDropInsertIndex(e.Y);
                Capture = true;
                Cursor = Cursors.SizeNS;
                _dragAutoScrollTimer.Start();
                Invalidate();
            }
            return;
        }

        if (_draggingPage >= 0)
        {
            _dragPointerY = e.Y;
            var nextInsert = ComputeDropInsertIndex(e.Y);
            if (nextInsert != _dropInsertIndex)
            {
                _dropInsertIndex = nextInsert;
                Invalidate();
            }
            return;
        }

        var onSplitter = IsOnSplitter(e.X);
        if (onSplitter != _hoverSplitter)
        {
            _hoverSplitter = onSplitter;
            Cursor = onSplitter ? Cursors.SizeWE : Cursors.Default;
            Invalidate();
        }
        if (onSplitter)
        {
            return;
        }

        var tab = e.Y < TabHeight ? (e.X < Math.Max(1, Width - SplitterWidth) / 2 ? 0 : 1) : -1;
        if (tab != _hoverTab)
        {
            _hoverTab = tab;
            if (tab >= 0)
            {
                _hoverIndex = -1;
                _hoverBookmark = -1;
                Cursor = Cursors.Hand;
            }
            Invalidate();
        }
        if (tab >= 0)
        {
            return;
        }

        if (IsBookmarks)
        {
            var rows = BuildBookmarkRows();
            var index = e.Y < TabHeight
                ? -1
                : (e.Y + _scroll.Value - TabHeight) / RowHeight;
            if (index >= rows.Count || (index >= 0 && rows[index].IsHeader))
            {
                index = -1;
            }
            var onDelete = false;
            if (index >= 0 && rows[index].IsPersonal)
            {
                var rowY = TabHeight - _scroll.Value + index * RowHeight;
                var rowRect = new Rectangle(0, rowY, Width - SplitterWidth - ScrollReserve, RowHeight);
                onDelete = DeleteButtonBounds(rowRect).Contains(e.Location);
            }
            if (index != _hoverBookmark || onDelete != _hoverBookmarkDelete)
            {
                _hoverBookmark = index;
                _hoverBookmarkDelete = onDelete;
                Cursor = index >= 0 ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
            return;
        }

        var page = PageAt(e.Location);
        if (page != _hoverIndex)
        {
            _hoverIndex = page;
            Cursor = page >= 0 ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (_resizing)
        {
            _resizing = false;
            Capture = false;
            Cursor = Cursors.Default;
            ResizeCompleted?.Invoke(this, EventArgs.Empty);
            return;
        }

        if (_draggingPage >= 0)
        {
            FinishPageDrag(commit: e.Button == MouseButtons.Left);
            return;
        }

        if (_dragCandidatePage >= 0 && e.Button == MouseButtons.Left)
        {
            var clickedPage = _dragCandidatePage;
            _dragCandidatePage = -1;
            var hitPage = PageAt(e.Location);
            if (hitPage == clickedPage)
            {
                _currentPage = clickedPage;
                Invalidate();
                PageRequested?.Invoke(this, clickedPage);
            }
        }
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture && _draggingPage >= 0)
        {
            FinishPageDrag(commit: false);
        }
    }

    protected override bool IsInputKey(Keys keyData) => keyData switch
    {
        Keys.Up or Keys.Down or Keys.Home or Keys.End or Keys.Enter or Keys.Space or Keys.PageUp or Keys.PageDown => true,
        _ => base.IsInputKey(keyData),
    };

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (_draggingPage >= 0 && e.KeyCode == Keys.Escape)
        {
            FinishPageDrag(commit: false);
            e.Handled = true;
            return;
        }
        if (!_renameBox.Visible)
        {
            if (IsBookmarks ? HandleBookmarkNavigationKey(e.KeyCode) : HandleThumbnailNavigationKey(e.KeyCode))
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                return;
            }
        }
        base.OnKeyDown(e);
    }

    private bool HandleThumbnailNavigationKey(Keys key)
    {
        if (_thumbnails.Count == 0)
        {
            return false;
        }
        var last = _thumbnails.Count - 1;
        var next = key switch
        {
            Keys.Up or Keys.PageUp => Math.Max(0, _currentPage - 1),
            Keys.Down or Keys.PageDown => Math.Min(last, _currentPage + 1),
            Keys.Home => 0,
            Keys.End => last,
            _ => -1,
        };
        if (next >= 0)
        {
            if (next != _currentPage)
            {
                _currentPage = next;
                EnsureThumbnail(next);
                RevealThumbnail(next);
                Invalidate();
                PageRequested?.Invoke(this, next);
            }
            return true;
        }
        if (key is Keys.Enter or Keys.Space)
        {
            PageRequested?.Invoke(this, Math.Clamp(_currentPage, 0, last));
            return true;
        }
        return false;
    }

    private bool HandleBookmarkNavigationKey(Keys key)
    {
        var rows = BuildBookmarkRows();
        if (rows.Count == 0)
        {
            return false;
        }
        var current = _hoverBookmark >= 0 && _hoverBookmark < rows.Count && !rows[_hoverBookmark].IsHeader
            ? _hoverBookmark
            : -1;
        var next = current;
        switch (key)
        {
            case Keys.Up:
            case Keys.PageUp:
                for (var i = (current < 0 ? rows.Count : current) - 1; i >= 0; i--)
                {
                    if (!rows[i].IsHeader)
                    {
                        next = i;
                        break;
                    }
                }
                break;
            case Keys.Down:
            case Keys.PageDown:
                for (var i = (current < 0 ? -1 : current) + 1; i < rows.Count; i++)
                {
                    if (!rows[i].IsHeader)
                    {
                        next = i;
                        break;
                    }
                }
                break;
            case Keys.Home:
                next = rows.FindIndex(row => !row.IsHeader);
                break;
            case Keys.End:
                for (var i = rows.Count - 1; i >= 0; i--)
                {
                    if (!rows[i].IsHeader)
                    {
                        next = i;
                        break;
                    }
                }
                break;
            case Keys.Enter:
            case Keys.Space:
                if (current >= 0 && !rows[current].IsHeader)
                {
                    PageRequested?.Invoke(this, rows[current].PageIndex);
                }
                return true;
            default:
                return false;
        }

        if (next >= 0 && next != current)
        {
            _hoverBookmark = next;
            _hoverBookmarkDelete = false;
            RevealBookmarkRow(next);
            Invalidate();
        }
        return true;
    }

    private void RevealBookmarkRow(int rowIndex)
    {
        var rowTop = TabHeight - _scroll.Value + rowIndex * RowHeight;
        var viewTop = TabHeight;
        var viewBottom = Math.Max(viewTop + RowHeight, ClientSize.Height);
        var offset = _scroll.Value;
        if (rowTop < viewTop)
        {
            offset -= viewTop - rowTop;
        }
        else if (rowTop + RowHeight > viewBottom)
        {
            offset += rowTop + RowHeight - viewBottom;
        }
        if (offset != _scroll.Value)
        {
            ApplyScrollValue(offset, syncSmooth: true);
        }
    }

    private void OnDragAutoScrollTick(object? sender, EventArgs e)
    {
        if (_draggingPage < 0 || !_scroll.Visible || IsDisposed)
        {
            _dragAutoScrollTimer.Stop();
            return;
        }

        const int edgeZone = 28;
        var delta = 0;
        if (_dragPointerY < TabHeight + edgeZone)
        {
            delta = -10;
        }
        else if (_dragPointerY > Height - edgeZone)
        {
            delta = 10;
        }

        if (delta == 0)
        {
            return;
        }

        var prev = _scroll.Value;
        ApplyScrollValue(prev + delta, syncSmooth: true);
        if (_scroll.Value != prev)
        {
            _dropInsertIndex = ComputeDropInsertIndex(_dragPointerY);
            Invalidate();
        }
    }

    private void FinishPageDrag(bool commit)
    {
        var from = _draggingPage;
        var insertAt = _dropInsertIndex;
        _dragCandidatePage = -1;
        _draggingPage = -1;
        _dropInsertIndex = -1;
        _dragAutoScrollTimer.Stop();
        if (Capture)
        {
            Capture = false;
        }
        if (Cursor == Cursors.SizeNS)
        {
            Cursor = Cursors.Default;
        }
        Invalidate();

        if (commit && from >= 0 && insertAt >= 0 && insertAt <= _thumbnails.Count)
        {
            var target = insertAt > from ? insertAt - 1 : insertAt;
            if (target != from && target >= 0 && target < _thumbnails.Count)
            {
                PageReorderRequested?.Invoke(this, (from, target));
            }
        }
    }

    private int ComputeDropInsertIndex(int pointerY)
    {
        var top = TabHeight - _scroll.Value;
        for (var i = 0; i < _thumbnails.Count; i++)
        {
            var rowHeight = _thumbnails[i].Height + LabelHeight + ThumbMargin;
            var midY = top + rowHeight / 2;
            if (pointerY < midY)
            {
                return i;
            }
            top += rowHeight;
        }
        return _thumbnails.Count;
    }

    private int InsertBarY(int insertIndex)
    {
        var top = TabHeight - _scroll.Value;
        for (var i = 0; i < insertIndex && i < _thumbnails.Count; i++)
        {
            top += _thumbnails[i].Height + LabelHeight + ThumbMargin;
        }
        return top + ThumbMargin / 2;
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hoverIndex = -1;
        _hoverBookmark = -1;
        _hoverBookmarkDelete = false;
        _hoverTab = -1;
        _hoverSplitter = false;
        Cursor = Cursors.Default;
        Invalidate();
    }

    private bool IsOnSplitter(int x) => x >= Width - SplitterWidth;

    private int MaxScrollOffset => !_scroll.Visible ? 0 : Math.Max(0, _scroll.Maximum - _scroll.LargeChange);

    private void ApplyScrollValue(int offset, bool syncSmooth)
    {
        var clamped = Math.Clamp(offset, 0, MaxScrollOffset);
        if (syncSmooth)
        {
            _smooth.Sync(clamped);
            _smoothTimer.Stop();
        }
        if (clamped == _scroll.Value)
        {
            return;
        }
        _updatingScroll = true;
        try
        {
            _scroll.Value = clamped;
        }
        finally
        {
            _updatingScroll = false;
        }
    }

    private void OnSmoothScrollTick(object? sender, EventArgs e)
    {
        if (IsDisposed || !_smooth.IsActive || !_scroll.Visible)
        {
            _smoothTimer.Stop();
            return;
        }
        var now = Stopwatch.GetTimestamp();
        var elapsedMs = (now - _lastSmoothTick) * 1000.0 / Stopwatch.Frequency;
        _lastSmoothTick = now;

        var next = _smooth.Step(elapsedMs, 0, MaxScrollOffset);
        ApplyScrollValue(next, syncSmooth: false);
        if (!_smooth.IsActive)
        {
            _smoothTimer.Stop();
        }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (e is HandledMouseEventArgs { Handled: true })
        {
            return;
        }
        ScrollByWheel(e.Delta);
        if (e is HandledMouseEventArgs handled)
        {
            handled.Handled = true;
        }
    }

    private void ScrollByWheel(int delta)
    {
        if (!_scroll.Visible || delta == 0)
        {
            return;
        }
        var step = IsBookmarks
            ? Math.Max(60.0, RowHeight * 2.5)
            : Math.Max(60.0, ClientSize.Height / 4.0);
        var impulse = SmoothScrollPhysics.WheelDeltaToPixels(delta, step);
        var next = _smooth.AddImpulse(impulse, _scroll.Value, 0, MaxScrollOffset, immediate: Math.Abs(delta) < 40);
        ApplyScrollValue(next, syncSmooth: false);
        if (_smooth.IsActive && IsHandleCreated && !IsDisposed && !_smoothTimer.Enabled)
        {
            _lastSmoothTick = Stopwatch.GetTimestamp();
            _smoothTimer.Start();
        }
    }

    internal ThemedContextMenu BuildThumbnailContextMenu(int pageIndex)
    {
        if (ThumbnailContextMenuProvider is { } provider)
        {
            return ThemedContextMenu.Create(provider(pageIndex).ToArray());
        }
        var canDelete = _thumbnails.Count > 1;
        return ThemedContextMenu.Create(
            new ContextMenuItem(
                Strings.Get("PageRotateLeft"),
                () => PageRotateRequested?.Invoke(this, (pageIndex, -1)),
                IconKind.RotateLeft),
            new ContextMenuItem(
                Strings.Get("PageRotateRight"),
                () => PageRotateRequested?.Invoke(this, (pageIndex, 1)),
                IconKind.RotateRight),
            new ContextMenuItem(
                Strings.Get("ExtractPages"),
                () => PageExtractRequested?.Invoke(this, pageIndex),
                IconKind.PageExtract),
            ContextMenuItem.Separator(),
            ContextMenuItem.DangerItem(
                Strings.Get("PageDelete"),
                () => PageDeleteRequested?.Invoke(this, pageIndex),
                IconKind.Delete,
                enabled: canDelete));
    }

    internal void ShowThumbnailContextMenuForTest(int pageIndex)
    {
        var idx = Math.Clamp(pageIndex, 0, Math.Max(0, _thumbnails.Count - 1));
        ShowThumbnailContextMenu(idx, new Point(Math.Max(24, Width / 2), TabHeight + 80));
    }

    private void ShowThumbnailContextMenu(int pageIndex, Point clientLocation)
    {
        var menu = BuildThumbnailContextMenu(pageIndex);
        LastThumbnailMenuForTest = menu;
        menu.ShowClamped(PointToScreen(clientLocation));
    }

    private int PageAt(Point location)
    {
        var top = TabHeight - _scroll.Value;
        foreach (var slot in _thumbnails)
        {
            var rowTop = top + ThumbMargin;
            var rowHeight = slot.Height + LabelHeight + ThumbMargin;
            if (location.Y >= rowTop && location.Y <= rowTop + slot.Height + LabelHeight)
            {
                return slot.PageIndex;
            }
            top += rowHeight;
            if (rowTop > Height)
            {
                break;
            }
        }
        return -1;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _smoothTimer.Stop();
            _smoothTimer.Dispose();
            _dragAutoScrollTimer.Stop();
            _dragAutoScrollTimer.Dispose();
            ClearThumbnails();
        }
        base.Dispose(disposing);
    }

    private sealed class ThumbnailSlot
    {
        public ThumbnailSlot(int pageIndex, int height)
        {
            PageIndex = pageIndex;
            Height = height;
        }

        public int PageIndex { get; }

        public int Height { get; set; }

        public bool Requested { get; set; }
    }
}
