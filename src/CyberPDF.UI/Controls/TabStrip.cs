using CyberPDF.Common.I18n;
using CyberPDF.UI.Theming;

namespace CyberPDF.UI.Controls;

/// <summary>One open document tab displayed in <see cref="TabStrip"/>.</summary>
public sealed record DocumentTabItem(string Key, string Title, string FullPath, bool IsUnsaved = false);

/// <summary>
/// Document tab strip modeled on the suite's tab bars (CyberViewer): fixed
/// width tabs inside a smoothly scrolling viewport, edge chevrons that appear
/// only while the strip overflows, pointer drag reorder with a previewed
/// insertion, per-tab and empty-strip context menus, wheel and keyboard
/// navigation, and a count button that opens the tab switcher.
/// </summary>
public sealed class TabStrip : Control
{
    private const int TabWidthNominal = 182;
    private const int TabWidthMin = 110;
    private const int TabWidthMax = 230;
    private const int DragThreshold = 6;
    private const int SlideAnimationMs = 130;

    private readonly List<DocumentTabItem> _tabs = new();
    private readonly List<Rectangle> _tabRects = new();
    private readonly List<Rectangle> _closeRects = new();
    private readonly List<Rectangle> _textRects = new();
    private readonly List<float> _visualX = new();
    private readonly List<int> _previewOrder = new();
    private readonly List<int> _slideStartX = new();

    private readonly System.Windows.Forms.Timer _animationTimer;
    private readonly System.Windows.Forms.Timer _holdScrollTimer;
    private readonly System.Windows.Forms.Timer _hoverRevealTimer;
    private int _holdScrollDirection;
    private int _pendingRevealTab = -1;
    private bool _suppressRevealUntilMove;
    private Point? _revealOrigin;

    private Rectangle _viewport;
    private Rectangle _chevronLeftRect;
    private Rectangle _chevronRightRect;
    private Rectangle _addRect;
    private Rectangle _listRect;
    private int _scrollOffset;
    private int _scrollTarget;
    private bool _overflowing;
    private int _activeIndex = -1;

    private int _hoverTab = -1;
    private int _hoverClose = -1;
    private bool _hoverAdd;
    private bool _hoverList;
    private bool _hoverChevronLeft;
    private bool _hoverChevronRight;

    private (int Index, Point Point)? _dragPending;
    private (int Index, int GrabOffset, int MouseX)? _drag;
    private int _dropIndex = -1;
    private long _slideStartTick;

    public TabStrip()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint
            | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw
            | ControlStyles.UserPaint,
            true);
        BackColor = Theme.Bg;
        Height = 32;
        Visible = false;
        TabStop = true;
        AllowDrop = true;

        _animationTimer = new System.Windows.Forms.Timer { Interval = 16 };
        _animationTimer.Tick += (_, _) => StepAnimation();
        _holdScrollTimer = new System.Windows.Forms.Timer { Interval = 40 };
        _holdScrollTimer.Tick += (_, _) => StepHoldScroll();
        _hoverRevealTimer = new System.Windows.Forms.Timer { Interval = TabStripHoverReveal.HoverRevealDelayMs };
        _hoverRevealTimer.Tick += (_, _) => OnHoverRevealTick();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _animationTimer.Dispose();
            _holdScrollTimer.Dispose();
            _hoverRevealTimer.Dispose();
        }
        base.Dispose(disposing);
    }

    public event EventHandler<int>? TabSelected;

    public event EventHandler<int>? TabCloseRequested;

    public event EventHandler? NewTabRequested;

    /// <summary>Raised with (fromIndex, toIndex) after a drag reorder preview is dropped.</summary>
    public event EventHandler<(int From, int To)>? TabReorderRequested;

    public event EventHandler<int>? CloseOthersRequested;

    public event EventHandler<int>? CloseRightRequested;

    public event EventHandler? ReopenClosedRequested;

    public event EventHandler? OpenDocumentRequested;

    public event EventHandler? CloseAllRequested;

    public event EventHandler? SwitcherRequested;

    /// <summary>Raised with the dropped PDF paths and the insertion index.</summary>
    public event EventHandler<(string[] Paths, int Index)>? FilesDroppedAt;

    private bool _fileDragActive;
    private int _fileDropIndex = -1;
    private readonly HashSet<int> _duplicateTabs = new();
    private ThemedToolTip? _toolTip;

    internal void AttachToolTip(ThemedToolTip toolTip) => _toolTip = toolTip;

    /// <summary>Whether the closed-tab stack has entries, so Reopen is offered.</summary>
    public bool CanReopenClosed { get; set; }

    /// <summary>True when at least one document path is open in two tabs.</summary>
    public bool HasDuplicateTabs => _tabs
        .GroupBy(tab => tab.FullPath, StringComparer.OrdinalIgnoreCase)
        .Any(group => group.Count() > 1);

    /// <summary>Screen-space anchor for the switcher popup, below the count button.</summary>
    public Point SwitcherAnchor => PointToScreen(new Point(_listRect.Left, _listRect.Bottom + 2));

    public void SetTabs(IReadOnlyList<DocumentTabItem> tabs, int activeIndex)
    {
        _tabs.Clear();
        _tabs.AddRange(tabs);
        _activeIndex = tabs.Count == 0 ? -1 : Math.Clamp(activeIndex, 0, tabs.Count - 1);
        EndDrag(commit: false);
        _dragPending = null;
        _previewOrder.Clear();
        for (var i = 0; i < _tabs.Count; i++)
        {
            _previewOrder.Add(i);
        }
        _visualX.Clear();
        _slideStartX.Clear();
        while (_visualX.Count < _tabs.Count)
        {
            _visualX.Add(SlotX(_visualX.Count));
        }
        while (_slideStartX.Count < _tabs.Count)
        {
            _slideStartX.Add(SlotX(_slideStartX.Count));
        }
        Visible = _tabs.Count > 0;
        _toolTip?.Dismiss();
        ResetHoverReveal();
        RevealActiveTab();
        Invalidate();
    }

    // --- Layout -------------------------------------------------------------

    // Named apart from Control.Scale(float) on purpose: hiding an inherited
    // member with the same name is a trap for whoever reads this next.
    private float ScaleFactor => DeviceDpi <= 0 ? 1f : DeviceDpi / 96f;

    private int Scaled(int value) => (int)Math.Round(value * ScaleFactor);

    private int TabWidth => Math.Clamp(Scaled(TabWidthNominal), Scaled(TabWidthMin), Scaled(TabWidthMax));

    private int ContentWidth => Scaled(6) + _tabs.Count * TabWidth + Scaled(4);

    private int MaxScroll => !_overflowing ? 0 : Math.Max(0, ContentWidth - _viewport.Width);

    /// <summary>
    /// Computes the strip layout: while tabs plus the plus button fit before
    /// the count pill, the plus button rides right after the last tab; once
    /// they would clip, edge chevrons appear and the plus button anchors next
    /// to the count pill.
    /// </summary>
    private void LayoutRegions()
    {
        var padX = Scaled(6);
        var rightPad = Scaled(8);
        var buttonSize = Scaled(28);
        var chevronSize = Scaled(22);
        var gap = Scaled(4);
        using var countFont = new Font("Segoe UI", 8.5f, FontStyle.Bold, GraphicsUnit.Point);
        var listW = Scaled(34) + TextRenderer.MeasureText(_tabs.Count.ToString(System.Globalization.CultureInfo.InvariantCulture), countFont).Width;

        _listRect = new Rectangle(Width - rightPad - listW, (Height - Scaled(28)) / 2, listW, Scaled(28));
        var anchoredAddLeft = _listRect.Left - gap - buttonSize;
        var tabsEndX = _tabs.Count == 0 ? padX : SlotX(_tabs.Count - 1) + TabWidth - Scaled(2);
        var inlineAddLeft = _tabs.Count == 0 ? padX : tabsEndX + gap;

        _overflowing = inlineAddLeft > anchoredAddLeft;
        if (_overflowing)
        {
            _addRect = new Rectangle(anchoredAddLeft, (Height - buttonSize) / 2, buttonSize, buttonSize);
            var viewportLeft = padX + chevronSize + Scaled(2);
            var viewportRight = _addRect.Left - gap - chevronSize - Scaled(1);
            _viewport = new Rectangle(viewportLeft, 0, Math.Max(1, viewportRight - viewportLeft), Height);
            var chevronY = (Height - Scaled(28)) / 2;
            _chevronLeftRect = new Rectangle(Math.Max(0, _viewport.Left - chevronSize - Scaled(1)), chevronY, chevronSize, Scaled(28));
            _chevronRightRect = new Rectangle(_viewport.Right + Scaled(1), chevronY, chevronSize, Scaled(28));
            _scrollOffset = Math.Clamp(_scrollOffset, 0, MaxScroll);
            _scrollTarget = Math.Clamp(_scrollTarget, 0, MaxScroll);
        }
        else
        {
            _addRect = new Rectangle(inlineAddLeft, (Height - buttonSize) / 2, buttonSize, buttonSize);
            var viewportRight = Math.Max(padX + 1, _addRect.Left - gap);
            _viewport = new Rectangle(padX, 0, Math.Max(1, viewportRight - padX), Height);
            _chevronLeftRect = Rectangle.Empty;
            _chevronRightRect = Rectangle.Empty;
            _scrollOffset = 0;
            _scrollTarget = 0;
        }
    }

    /// <summary>Layout x (content coordinates) of the tab at a preview position.</summary>
    private int SlotX(int previewPosition) => Scaled(6) + previewPosition * TabWidth;

    private void BeginSlides()
    {
        // Current visual positions become the start of a 130 ms slide, like the
        // web bar's transition when slots change during a drag.
        while (_visualX.Count < _tabs.Count)
        {
            _visualX.Add(SlotX(_visualX.Count));
        }
        while (_slideStartX.Count < _tabs.Count)
        {
            _slideStartX.Add(SlotX(_slideStartX.Count));
        }
        for (var tabIndex = 0; tabIndex < _tabs.Count; tabIndex++)
        {
            _slideStartX[tabIndex] = (int)_visualX[tabIndex];
        }
        _slideStartTick = Environment.TickCount64;
        StartAnimation();
    }

    // --- Painting -----------------------------------------------------------

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        ThemePainter.PrepareHighQuality(g);
        g.Clear(Theme.Bg);

        using var borderPen = new Pen(Theme.Border);
        g.DrawLine(borderPen, 0, Height - 1, Width, Height - 1);
        _tabRects.Clear();
        while (_tabRects.Count < _tabs.Count)
        {
            _tabRects.Add(Rectangle.Empty);
        }
        _closeRects.Clear();
        while (_closeRects.Count < _tabs.Count)
        {
            _closeRects.Add(Rectangle.Empty);
        }
        _textRects.Clear();
        while (_textRects.Count < _tabs.Count)
        {
            _textRects.Add(Rectangle.Empty);
        }

        if (_tabs.Count == 0 && !_fileDragActive)
        {
            _addRect = Rectangle.Empty;
            _listRect = Rectangle.Empty;
            _chevronLeftRect = Rectangle.Empty;
            _chevronRightRect = Rectangle.Empty;
            return;
        }

        LayoutRegions();

        var activeTop = Scaled(2);
        var activeH = Height - activeTop;
        var inactiveTop = Scaled(6);
        var inactiveH = Height - inactiveTop;
        var iconSize = Scaled(13);
        var closeSize = Scaled(16);

        using var activeFont = new Font("Segoe UI", 8.75f, FontStyle.Bold, GraphicsUnit.Point);
        using var normalFont = new Font("Segoe UI", 8.75f, FontStyle.Regular, GraphicsUnit.Point);

        var slideProgress = SlideProgress();
        var dragging = _drag is not null;
        _duplicateTabs.Clear();
        foreach (var group in _tabs
            .Select((tab, index) => (tab.FullPath, index))
            .GroupBy(pair => pair.FullPath, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() > 1))
        {
            foreach (var (_, index) in group)
            {
                _duplicateTabs.Add(index);
            }
        }

        // Clip the tab band so tabs slide under the chevrons, not over them.
        var state = g.Save();
        g.SetClip(new Rectangle(_viewport.Left, 0, _viewport.Width, Height));

        for (var position = 0; position < _previewOrder.Count; position++)
        {
            var tabIndex = _previewOrder[position];
            var targetX = SlotX(position);
            var startX = _slideStartX[tabIndex];
            var visualX = startX + ((targetX - startX) * slideProgress);
            _visualX[tabIndex] = visualX;

            var isActive = tabIndex == _activeIndex;
            var isHovered = tabIndex == _hoverTab && !dragging;
            var tabTop = isActive ? activeTop : inactiveTop;
            var tabHeight = isActive ? activeH : inactiveH;

            var isDragSource = dragging && tabIndex == _drag!.Value.Index;
            if (isDragSource)
            {
                continue;
            }
            var rect = new Rectangle(
                (int)Math.Round(visualX) - _scrollOffset,
                tabTop,
                TabWidth - Scaled(2),
                tabHeight);
            if (rect.Right >= _viewport.Left && rect.Left <= _viewport.Right)
            {
                _tabRects[tabIndex] = rect;
            }

            if (isActive)
            {
                ThemePainter.FillRoundedTop(g, rect, Scaled(6), Theme.Surface);
                using var accent = new SolidBrush(Theme.Accent);
                g.FillRectangle(accent, rect.X + Scaled(1), rect.Y, rect.Width - Scaled(2), Scaled(2));
                ThemePainter.DrawRoundedTop(g, rect, Scaled(6), Color.FromArgb(70, Theme.Accent));
            }
            else if (isHovered)
            {
                ThemePainter.FillRoundedTop(g, rect, Scaled(6), Theme.TabInactiveHoverFill);
                ThemePainter.DrawRoundedTop(g, rect, Scaled(6), Theme.Border);
            }
            else
            {
                // Inactive tabs sit slightly shorter with a softer wash so the
                // active tab stands proud without losing the hairline contour.
                ThemePainter.FillRoundedTop(g, rect, Scaled(6), Theme.TabInactiveFill);
                ThemePainter.DrawRoundedTop(g, rect, Scaled(6), Theme.TabInactiveBorder);
            }

            var docIconRect = new Rectangle(
                rect.X + Scaled(8),
                rect.Y + (rect.Height - iconSize) / 2,
                iconSize,
                iconSize);
            Icons.Draw(g, IconKind.Document, docIconRect, isActive ? Theme.Accent : Theme.TextMuted, 1.4f);

            if (_duplicateTabs.Contains(tabIndex))
            {
                var dupSize = Scaled(11);
                var dupRect = new Rectangle(
                    docIconRect.Right + Scaled(4),
                    docIconRect.Y + (iconSize - dupSize) / 2,
                    dupSize,
                    dupSize);
                Icons.Draw(g, IconKind.Copy, dupRect, Theme.Accent, 1.5f);
            }

            var closeRect = new Rectangle(
                rect.Right - closeSize - Scaled(6),
                rect.Y + (rect.Height - closeSize) / 2,
                closeSize,
                closeSize);
            _closeRects[tabIndex] = closeRect;
            if (tabIndex == _hoverClose)
            {
                ThemePainter.FillRounded(g, closeRect, 4, Theme.Pressed);
            }
            var closeGlyphRect = Rectangle.Inflate(closeRect, -Scaled(3), -Scaled(3));
            Icons.Draw(g, IconKind.Close, closeGlyphRect, tabIndex == _hoverClose ? Theme.Text : Theme.TextMuted, 1.35f);

            var textRight = closeRect.Left - Scaled(4);
            if (_tabs[tabIndex].IsUnsaved)
            {
                var dotSize = Math.Max(5, Scaled(6));
                var dotRect = new Rectangle(closeRect.Left - dotSize - Scaled(6), rect.Y + (rect.Height - dotSize) / 2, dotSize, dotSize);
                using var dotBrush = new SolidBrush(Theme.Accent);
                g.FillEllipse(dotBrush, dotRect);
                textRight = dotRect.Left - Scaled(5);
            }

            var textX = docIconRect.Right + Scaled(6);
            var textW = Math.Max(Scaled(10), textRight - textX);
            var textRect = new Rectangle(textX, rect.Y, textW, rect.Height);
            _textRects[tabIndex] = textRect;
            TextRenderer.DrawText(
                g,
                _tabs[tabIndex].Title,
                isActive ? activeFont : normalFont,
                textRect,
                isActive ? Theme.Text : Theme.TextMuted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

        }

        DragGhostRectForTest = Rectangle.Empty;
        if (dragging && _dropIndex >= 0 && _tabs.Count > 0)
        {
            // Subtle landing slot placeholder drawn under the carried ghost so
            // the destination is clear without slicing a vertical line over the tab.
            var slotIndex = Math.Clamp(_dropIndex, 0, _tabs.Count - 1);
            var slotIsActive = _drag is { } d && d.Index == _activeIndex;
            var slotRect = new Rectangle(
                SlotX(slotIndex) - _scrollOffset,
                slotIsActive ? activeTop : inactiveTop,
                TabWidth - Scaled(2),
                slotIsActive ? activeH : inactiveH);
            ThemePainter.FillRoundedTop(g, slotRect, Scaled(6), Color.FromArgb(24, Theme.Accent));
            ThemePainter.DrawRoundedTop(g, slotRect, Scaled(6), Color.FromArgb(110, Theme.Accent), 1f);
        }

        if (_fileDragActive && _fileDropIndex >= 0)
        {
            var dropX = SlotX(_fileDropIndex) - _scrollOffset + Scaled(1);
            using var marker = new Pen(Theme.Accent, Scaled(3));
            g.DrawLine(marker, dropX, Scaled(3), dropX, Height - 2);
        }

        if (dragging && _drag is { } dragGhost && !_viewport.IsEmpty)
        {
            // The floating tab follows the pointer, strictly clamped to the
            // occupied tab band so it can never slide over or past the + button.
            var tabOuterW = TabWidth - Scaled(2);
            var occupiedRight = _tabs.Count > 0
                ? Math.Min(_viewport.Right, SlotX(_tabs.Count - 1) - _scrollOffset + tabOuterW)
                : _viewport.Right;
            var maxGhostLeft = Math.Max(_viewport.Left, occupiedRight - tabOuterW);
            var ghostLeft = Math.Clamp(
                dragGhost.MouseX - dragGhost.GrabOffset,
                _viewport.Left,
                maxGhostLeft);
            var ghostIndex = dragGhost.Index;
            var ghostIsActive = _activeIndex == ghostIndex;
            var ghostRect = new Rectangle(
                ghostLeft,
                ghostIsActive ? activeTop : inactiveTop,
                tabOuterW,
                ghostIsActive ? activeH : inactiveH);
            DragGhostRectForTest = ghostRect;
            ThemePainter.FillRoundedTop(g, ghostRect, Scaled(6), ghostIsActive ? Theme.Surface : Theme.SurfaceAlt);
            if (ghostIsActive)
            {
                using var accent = new SolidBrush(Theme.Accent);
                g.FillRectangle(accent, ghostRect.X + Scaled(1), ghostRect.Y, ghostRect.Width - Scaled(2), Scaled(2));
            }
            ThemePainter.DrawRoundedTop(g, ghostRect, Scaled(6), Theme.Accent, 1.5f);
            var docIconRect = new Rectangle(
                ghostRect.X + Scaled(8),
                ghostRect.Y + (ghostRect.Height - iconSize) / 2,
                iconSize,
                iconSize);
            Icons.Draw(g, IconKind.Document, docIconRect, ghostIsActive ? Theme.Accent : Theme.Text, 1.4f);
            var ghostClose = new Rectangle(
                ghostRect.Right - closeSize - Scaled(6),
                ghostRect.Y + (ghostRect.Height - closeSize) / 2,
                closeSize,
                closeSize);
            Icons.Draw(g, IconKind.Close, Rectangle.Inflate(ghostClose, -Scaled(3), -Scaled(3)), Theme.TextMuted, 1.35f);
            var ghostTextRight = ghostClose.Left - Scaled(4);
            if (_tabs[ghostIndex].IsUnsaved)
            {
                var dotSize = Math.Max(5, Scaled(6));
                var dotRect = new Rectangle(ghostClose.Left - dotSize - Scaled(6), ghostRect.Y + (ghostRect.Height - dotSize) / 2, dotSize, dotSize);
                using var dotBrush = new SolidBrush(Theme.Accent);
                g.FillEllipse(dotBrush, dotRect);
                ghostTextRight = dotRect.Left - Scaled(5);
            }
            var ghostText = new Rectangle(
                docIconRect.Right + Scaled(6),
                ghostRect.Y,
                Math.Max(Scaled(10), ghostTextRight - docIconRect.Right - Scaled(6)),
                ghostRect.Height);
            TextRenderer.DrawText(
                g,
                _tabs[ghostIndex].Title,
                ghostIsActive ? activeFont : normalFont,
                ghostText,
                Theme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }

        g.Restore(state);

        DrawChevron(g, _chevronLeftRect, IconKind.ChevronLeft, _hoverChevronLeft, canScroll: _scrollOffset > 1);
        DrawChevron(g, _chevronRightRect, IconKind.ChevronRight, _hoverChevronRight, canScroll: _scrollOffset < MaxScroll - 1);

        // The plus tile is a quiet dashed outline at rest; hover warms the
        // outline and adds a faint wash instead of a solid block.
        if (!_addRect.IsEmpty)
        {
            if (_hoverAdd)
            {
                ThemePainter.FillRounded(g, _addRect, Scaled(6), Color.FromArgb(80, Theme.Hover));
            }
            var outline = Rectangle.Inflate(_addRect, -Scaled(1), -Scaled(1));
            ThemePainter.DrawRoundedDashed(
                g,
                outline,
                Scaled(6),
                _hoverAdd ? Theme.Accent : Theme.BorderStrong,
                1f,
                3f * ScaleFactor,
                3f * ScaleFactor);
        }
        var plusRect = Rectangle.Inflate(_addRect, -Scaled(7), -Scaled(7));
        Icons.Draw(g, IconKind.Plus, plusRect, _hoverAdd ? Theme.Text : Theme.TextMuted, 1.5f);

        var listBack = _hoverList ? Theme.Hover : Theme.SurfaceAlt;
        ThemePainter.FillRounded(g, _listRect, Scaled(6), listBack);
        using var countFont = new Font("Segoe UI", 8.5f, FontStyle.Bold, GraphicsUnit.Point);
        var iconSize12 = Scaled(12);
        var iconRect = new Rectangle(_listRect.Right - iconSize12 - Scaled(8), (_listRect.Height - iconSize12) / 2, iconSize12, iconSize12);
        Icons.Draw(g, IconKind.ChevronDown, iconRect, _hoverList ? Theme.Text : Theme.TextMuted, 1.6f);
        TextRenderer.DrawText(
            g,
            _tabs.Count.ToString(System.Globalization.CultureInfo.InvariantCulture),
            countFont,
            new Rectangle(_listRect.Left + Scaled(8), 0, iconRect.Left - _listRect.Left - Scaled(12), _listRect.Height),
            Theme.Text,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }

    private void DrawChevron(Graphics g, Rectangle rect, IconKind kind, bool hovered, bool canScroll)
    {
        if (rect.IsEmpty || !_overflowing)
        {
            return;
        }
        var ink = !canScroll ? Color.FromArgb(80, Theme.TextMuted) : hovered ? Theme.Text : Theme.TextMuted;
        if (hovered && canScroll)
        {
            ThemePainter.FillRounded(g, rect, 4, Theme.Hover);
        }
        Icons.Draw(g, kind, Rectangle.Inflate(rect, -Scaled(4), -Scaled(4)), ink, 1.45f);
    }

    private float SlideProgress()
    {
        var elapsed = Environment.TickCount64 - _slideStartTick;
        var t = Math.Clamp(elapsed / (float)SlideAnimationMs, 0f, 1f);
        // Ease-out quad, matching the web bar's 130 ms ease transition.
        return 1f - (1f - t) * (1f - t);
    }

    // --- Animation ----------------------------------------------------------

    private void StartAnimation()
    {
        if (!_animationTimer.Enabled)
        {
            _animationTimer.Start();
        }
    }

    private void StepAnimation()
    {
        var invalidate = false;

        if (_scrollOffset != _scrollTarget)
        {
            var distance = _scrollTarget - _scrollOffset;
            var step = Math.Abs(distance) < 0.5 ? distance : (int)Math.Round(distance * 0.22);
            if (step == 0)
            {
                step = Math.Sign(distance);
            }
            _scrollOffset = Math.Clamp(_scrollOffset + step, 0, MaxScroll);
            invalidate = true;
        }

        if (_drag is { } drag)
        {
            // Edge auto-scroll while dragging: faster the closer to the edge,
            // scaled like the web bar's 10 px per frame ramp.
            var edge = Math.Max(1, Scaled(28));
            if (drag.MouseX < _viewport.Left + edge)
            {
                var closeness = 1f - ((drag.MouseX - _viewport.Left) / edge);
                ShiftScroll(-1 * (int)Math.Ceiling(10 * closeness));
                invalidate = true;
            }
            else if (drag.MouseX > _viewport.Right - edge)
            {
                var closeness = 1f - ((_viewport.Right - drag.MouseX) / edge);
                ShiftScroll((int)Math.Ceiling(10 * closeness));
                invalidate = true;
            }
        }

        var slideProgress = SlideProgress();
        for (var position = 0; position < _previewOrder.Count; position++)
        {
            var tabIndex = _previewOrder[position];
            var targetX = SlotX(position);
            var startX = _slideStartX[tabIndex];
            var visualX = startX + ((targetX - startX) * slideProgress);
            if (Math.Abs(_visualX[tabIndex] - targetX) > 0.5f)
            {
                _visualX[tabIndex] = visualX;
                invalidate = true;
            }
        }

        if (invalidate)
        {
            Invalidate();
        }

        var scrollSettled = _scrollOffset == _scrollTarget;
        var slidesSettled = _drag is not null
            || _previewOrder.All(position => Math.Abs(_visualX[_previewOrder[position]] - SlotX(position)) <= 0.5f);
        if (scrollSettled && slidesSettled)
        {
            _animationTimer.Stop();
        }
    }

    private void ShiftScroll(int amount)
    {
        _scrollTarget = Math.Clamp(_scrollTarget + amount, 0, MaxScroll);
        _scrollOffset = Math.Clamp(_scrollOffset + amount, 0, MaxScroll);
    }

    // --- Hit testing --------------------------------------------------------

    private int TabAt(Point location)
    {
        for (var i = 0; i < _tabRects.Count; i++)
        {
            if (!_tabRects[i].IsEmpty && _tabRects[i].Contains(location))
            {
                return i;
            }
        }
        return -1;
    }

    private int CloseAt(Point location)
    {
        for (var i = 0; i < _closeRects.Count; i++)
        {
            if (!_closeRects[i].IsEmpty && _closeRects[i].Contains(location))
            {
                return i;
            }
        }
        return -1;
    }

    private bool InViewport(Point location) => location.X >= _viewport.Left && location.X <= _viewport.Right;

    // --- Mouse and keyboard -------------------------------------------------

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);

        if (_drag is { } drag)
        {
            StopHoverRevealTimer();
            _drag = (drag.Index, drag.GrabOffset, e.X);
            UpdateDropPreview();
            StartAnimation();
            return;
        }

        if (_dragPending is { } pending)
        {
            StopHoverRevealTimer();
            var moved = Math.Abs(e.X - pending.Point.X) > Scaled(DragThreshold)
                || Math.Abs(e.Y - pending.Point.Y) > Scaled(DragThreshold);
            if (moved)
            {
                BeginDrag(pending.Index, e.Location);
            }
            return;
        }

        if (_suppressRevealUntilMove &&
            (_revealOrigin is null ||
             Math.Abs(e.X - _revealOrigin.Value.X) >= TabStripHoverReveal.MoveThreshold ||
             Math.Abs(e.Y - _revealOrigin.Value.Y) >= TabStripHoverReveal.MoveThreshold))
        {
            _suppressRevealUntilMove = false;
            _revealOrigin = null;
        }

        var hoverTab = TabAt(e.Location);
        var hoverClose = CloseAt(e.Location);
        var hoverAdd = !_addRect.IsEmpty && _addRect.Contains(e.Location);
        var hoverList = !_listRect.IsEmpty && _listRect.Contains(e.Location);
        var hoverChevronLeft = _overflowing && _chevronLeftRect.Contains(e.Location);
        var hoverChevronRight = _overflowing && _chevronRightRect.Contains(e.Location);

        if (hoverTab != _hoverTab || hoverClose != _hoverClose || hoverAdd != _hoverAdd
            || hoverList != _hoverList || hoverChevronLeft != _hoverChevronLeft || hoverChevronRight != _hoverChevronRight)
        {
            var tabChanged = hoverTab != _hoverTab;
            var closeChanged = hoverClose != _hoverClose;
            _hoverTab = hoverTab;
            _hoverClose = hoverClose;
            _hoverAdd = hoverAdd;
            _hoverList = hoverList;
            _hoverChevronLeft = hoverChevronLeft;
            _hoverChevronRight = hoverChevronRight;
            if (tabChanged || closeChanged)
            {
                UpdateHoverToolTip();
            }
            if (tabChanged)
            {
                StopHoverRevealTimer();
                if (hoverTab >= 0 && _overflowing && !_suppressRevealUntilMove && !_holdScrollTimer.Enabled && _scrollOffset == _scrollTarget)
                {
                    _pendingRevealTab = hoverTab;
                    _hoverRevealTimer.Start();
                }
            }
            Cursor = hoverTab >= 0 || hoverAdd || hoverList || hoverChevronLeft || hoverChevronRight
                ? Cursors.Hand
                : Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _toolTip?.Dismiss();
        ResetHoverReveal();
        _hoverTab = -1;
        _hoverClose = -1;
        _hoverAdd = false;
        _hoverList = false;
        _hoverChevronLeft = false;
        _hoverChevronRight = false;
        Cursor = Cursors.Default;
        StopHoldScroll();
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        _toolTip?.Dismiss();
        StopHoverRevealTimer();
        Focus();

        var tabIndex = TabAt(e.Location);
        if (e.Button == MouseButtons.Middle && tabIndex >= 0)
        {
            TabCloseRequested?.Invoke(this, tabIndex);
            return;
        }

        if (e.Button == MouseButtons.Right)
        {
            if (tabIndex >= 0)
            {
                ShowTabContextMenu(tabIndex);
            }
            else if (InViewport(e.Location))
            {
                ShowBarContextMenu();
            }
            return;
        }

        if (e.Button == MouseButtons.Left)
        {
            if (!_addRect.IsEmpty && _addRect.Contains(e.Location))
            {
                NewTabRequested?.Invoke(this, EventArgs.Empty);
                return;
            }
            if (!_listRect.IsEmpty && _listRect.Contains(e.Location))
            {
                SwitcherRequested?.Invoke(this, EventArgs.Empty);
                return;
            }
            if (_overflowing && _chevronLeftRect.Contains(e.Location) && _scrollOffset > 1)
            {
                ScrollByViewport(-1);
                StartHoldScroll(-1);
                return;
            }
            if (_overflowing && _chevronRightRect.Contains(e.Location) && _scrollOffset < MaxScroll - 1)
            {
                ScrollByViewport(1);
                StartHoldScroll(1);
                return;
            }
            if (tabIndex >= 0 && !_closeRects[tabIndex].IsEmpty && _closeRects[tabIndex].Contains(e.Location))
            {
                TabCloseRequested?.Invoke(this, tabIndex);
                return;
            }
            if (tabIndex >= 0 && _tabs.Count >= 2)
            {
                // Drag stays pending until the pointer moves past the
                // threshold, so a plain press remains a click.
                _dragPending = (tabIndex, e.Location);
            }
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        StopHoldScroll();

        if (_drag is { } drag)
        {
            // Releasing over the strip commits the previewed order; anywhere
            // else hands the tab back to its original slot.
            var overStrip = e.Y >= -Scaled(10) && e.Y <= Height + Scaled(10);
            var from = drag.Index;
            var to = overStrip ? _previewOrder.IndexOf(from) : from;
            EndDrag(commit: false);
            if (to != from)
            {
                TabReorderRequested?.Invoke(this, (from, to));
            }
            return;
        }

        if (_dragPending is { } pending && e.Button == MouseButtons.Left)
        {
            _dragPending = null;
            if (TabAt(e.Location) == pending.Index && !_closeRects[pending.Index].Contains(e.Location))
            {
                TabSelected?.Invoke(this, pending.Index);
            }
        }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        StopHoverRevealTimer();
        if (_tabs.Count == 0 || MaxScroll <= 0)
        {
            return;
        }
        // The strip is horizontal: the wheel scrolls it, and Ctrl+Wheel stays
        // free so page zoom keeps working over the strip's edge.
        if (ModifierKeys.HasFlag(Keys.Control))
        {
            return;
        }
        _scrollTarget = Math.Clamp(_scrollTarget + e.Delta, 0, MaxScroll);
        StartAnimation();
    }

    // --- File drop into a slot ----------------------------------------------

    /// <summary>
    /// Makes the strip visible as a landing zone while a file drag is over the
    /// window and no tabs exist, so the drop position is visible up front.
    /// </summary>
    public void ShowFileDropPreview()
    {
        _fileDragActive = true;
        _fileDropIndex = _tabs.Count;
        Visible = true;
        Invalidate();
    }

    /// <summary>Hides the landing preview and restores normal visibility.</summary>
    public void HideFileDropPreview()
    {
        _fileDragActive = false;
        _fileDropIndex = -1;
        Visible = _tabs.Count > 0;
        Invalidate();
    }

    /// <summary>Accepts PDF files dropped over the strip and marks the slot line.</summary>
    private void HandleFileDrag(DragEventArgs e, bool committing)
    {
        var files = e.Data?.GetData(DataFormats.FileDrop) as string[];
        var hasPdf = files is not null && files.Any(f => f.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase));
        if (!hasPdf)
        {
            e.Effect = DragDropEffects.None;
            if (!_fileDragActive)
            {
                return;
            }
            _fileDragActive = false;
            _fileDropIndex = -1;
            Invalidate();
            return;
        }

        e.Effect = DragDropEffects.Copy;
        _fileDragActive = true;
        UpdateFileDropIndex(PointToClient(new Point(e.X, e.Y)).X);
        if (committing && _fileDropIndex >= 0)
        {
            var paths = files!.Where(f => f.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)).ToArray();
            var index = _fileDropIndex;
            _fileDragActive = false;
            _fileDropIndex = -1;
            FilesDroppedAt?.Invoke(this, (paths, index));
        }
        Invalidate();
    }

    /// <summary>Insertion boundary from the pointer x, like previewTabDrop.</summary>
    private void UpdateFileDropIndex(int x)
    {
        if (_tabs.Count == 0)
        {
            _fileDropIndex = 0;
            return;
        }
        var contentX = x - _viewport.Left + _scrollOffset;
        var index = (int)Math.Floor(((contentX - Scaled(6)) + TabWidth / 2.0) / TabWidth);
        _fileDropIndex = Math.Clamp(index, 0, _tabs.Count);
    }

    protected override void OnDragEnter(DragEventArgs drgevent)
    {
        base.OnDragEnter(drgevent);
        HandleFileDrag(drgevent, committing: false);
    }

    protected override void OnDragOver(DragEventArgs drgevent)
    {
        base.OnDragOver(drgevent);
        HandleFileDrag(drgevent, committing: false);
    }

    protected override void OnDragLeave(EventArgs e)
    {
        base.OnDragLeave(e);
        if (_fileDragActive)
        {
            _fileDragActive = false;
            _fileDropIndex = -1;
            Invalidate();
        }
    }

    protected override void OnDragDrop(DragEventArgs drgevent)
    {
        base.OnDragDrop(drgevent);
        HandleFileDrag(drgevent, committing: true);
    }

    protected override bool IsInputKey(Keys keyData) => keyData switch
    {
        Keys.Left or Keys.Right or Keys.Home or Keys.End or Keys.Delete => true,
        _ => base.IsInputKey(keyData),
    };

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape && _drag is not null)
        {
            EndDrag(commit: false);
            e.Handled = true;
            return;
        }
        if (_tabs.Count > 0 && _activeIndex >= 0)
        {
            switch (e.KeyCode)
            {
                case Keys.Left:
                    ActivateClamped(_activeIndex - 1);
                    e.Handled = true;
                    break;
                case Keys.Right:
                    ActivateClamped(_activeIndex + 1);
                    e.Handled = true;
                    break;
                case Keys.Home:
                    ActivateClamped(0);
                    e.Handled = true;
                    break;
                case Keys.End:
                    ActivateClamped(_tabs.Count - 1);
                    e.Handled = true;
                    break;
                case Keys.Delete:
                    TabCloseRequested?.Invoke(this, _activeIndex);
                    e.Handled = true;
                    break;
            }
        }
        base.OnKeyDown(e);
    }

    private void ActivateClamped(int index)
    {
        var clamped = Math.Clamp(index, 0, _tabs.Count - 1);
        if (clamped != _activeIndex)
        {
            _activeIndex = clamped;
            TabSelected?.Invoke(this, clamped);
        }
        RevealActiveTab();
        Invalidate();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (_drag is null)
        {
            RevealActiveTab();
        }
        Invalidate();
    }

    private void StopHoverRevealTimer()
    {
        _hoverRevealTimer.Stop();
        _pendingRevealTab = -1;
    }

    private void ResetHoverReveal()
    {
        StopHoverRevealTimer();
        _suppressRevealUntilMove = false;
        _revealOrigin = null;
    }

    private void OnHoverRevealTick()
    {
        _hoverRevealTimer.Stop();
        var tabIndex = _pendingRevealTab;
        _pendingRevealTab = -1;
        if (tabIndex < 0 || tabIndex != _hoverTab || tabIndex >= _tabRects.Count || _tabRects[tabIndex].IsEmpty)
        {
            return;
        }
        if (!_overflowing || _drag is not null || _holdScrollTimer.Enabled || _suppressRevealUntilMove || _scrollOffset != _scrollTarget)
        {
            return;
        }

        var rect = _tabRects[tabIndex];
        var delta = TabStripHoverReveal.ComputeClippedTabScrollDelta(
            rect.Left,
            rect.Right,
            _viewport.Left,
            _viewport.Right,
            Scaled(TabStripHoverReveal.DefaultPadding));
        if (delta == 0)
        {
            return;
        }

        _suppressRevealUntilMove = true;
        _revealOrigin = PointToClient(Cursor.Position);
        _scrollTarget = Math.Clamp(_scrollTarget + delta, 0, MaxScroll);
        StartAnimation();
    }

    /// <summary>One 3/4 viewport step per click, animated like the web bar.</summary>
    private void ScrollByViewport(int direction)
    {
        StopHoverRevealTimer();
        _scrollTarget = Math.Clamp(_scrollTarget + (int)(direction * _viewport.Width * 0.75), 0, MaxScroll);
        StartAnimation();
    }

    /// <summary>Hold-to-scroll: repeated steps while a chevron is held down.</summary>
    private void StartHoldScroll(int direction)
    {
        StopHoverRevealTimer();
        _holdScrollDirection = direction;
        _holdScrollTimer.Start();
    }

    private void StopHoldScroll()
    {
        _holdScrollDirection = 0;
        _holdScrollTimer.Stop();
    }

    private void StepHoldScroll()
    {
        if (_holdScrollDirection == 0 || MaxScroll <= 0)
        {
            _holdScrollTimer.Stop();
            return;
        }
        ShiftScroll(_holdScrollDirection * Scaled(14));
        Invalidate();
    }

    // --- Drag reorder -------------------------------------------------------

    private void BeginDrag(int index, Point location)
    {
        if (_tabs.Count < 2)
        {
            _dragPending = null;
            return;
        }
        _toolTip?.Dismiss();
        StopHoverRevealTimer();
        var rect = !_tabRects[index].IsEmpty
            ? _tabRects[index]
            : new Rectangle(SlotX(index) - _scrollOffset, 0, TabWidth, Height);
        _drag = (index, Math.Max(0, location.X - rect.Left), location.X);
        _dragPending = null;
        Capture = true;
        Cursor = Cursors.Hand;
        UpdateDropPreview();
        StartAnimation();
    }

    private void UpdateDropPreview()
    {
        if (_drag is not { } drag)
        {
            return;
        }

        // Ghost center in content coordinates drives the insertion preview.
        var ghostLeft = drag.MouseX - drag.GrabOffset;
        var ghostCenter = ghostLeft + TabWidth / 2 + _scrollOffset;

        var orderWithoutDrag = _previewOrder.Where(i => i != drag.Index).ToList();
        var dropPosition = orderWithoutDrag.Count;
        for (var position = 0; position < orderWithoutDrag.Count; position++)
        {
            var slotCenter = SlotX(position) + TabWidth / 2;
            if (ghostCenter < slotCenter)
            {
                dropPosition = position;
                break;
            }
        }

        var newOrder = new List<int>(orderWithoutDrag);
        newOrder.Insert(Math.Min(dropPosition, newOrder.Count), drag.Index);

        if (!newOrder.SequenceEqual(_previewOrder))
        {
            // Current visuals become the slide start, then the previewed order
            // moves the other tabs into their new slots with the transition.
            BeginSlides();
            _previewOrder.Clear();
            _previewOrder.AddRange(newOrder);
            Invalidate();
        }

        // The indicator sits on the landing slot of the dragged tab.
        _dropIndex = _previewOrder.IndexOf(drag.Index);
    }

    private void EndDrag(bool commit)
    {
        if (!commit && _previewOrder.Where((tab, position) => tab != position).Any())
        {
            // Hand the tabs back to their original slots.
            BeginSlides();
            _previewOrder.Clear();
            _previewOrder.AddRange(Enumerable.Range(0, _tabs.Count));
        }
        _drag = null;
        _dragPending = null;
        _dropIndex = -1;
        Capture = false;
        Cursor = Cursors.Default;
        BeginSlides();
        Invalidate();
    }

    /// <summary>Reveals the active tab instantly, like revealActiveTab.</summary>
    private void RevealActiveTab()
    {
        if (_activeIndex < 0 || _tabs.Count == 0 || Width <= 0)
        {
            return;
        }
        LayoutRegions();
        var left = SlotX(_activeIndex);
        var right = left + TabWidth;
        if (left - Scaled(6) < _scrollOffset)
        {
            _scrollOffset = Math.Max(0, left - Scaled(6));
            _scrollTarget = _scrollOffset;
        }
        else if (right > _scrollOffset + _viewport.Width)
        {
            _scrollOffset = Math.Min(MaxScroll, right - _viewport.Width + Scaled(2));
            _scrollTarget = _scrollOffset;
        }
    }

    /// <summary>Full title of the hovered tab when its caption is truncated, else null.</summary>
    public string? HoveredTruncatedTitle
    {
        get
        {
            if (_hoverTab < 0 || _hoverTab >= _tabs.Count || _hoverTab >= _textRects.Count || _textRects[_hoverTab].IsEmpty)
            {
                return null;
            }
            return IsTitleTruncated(_hoverTab) ? _tabs[_hoverTab].Title : null;
        }
    }

    private bool IsTitleTruncated(int tabIndex)
    {
        if (tabIndex < 0 || tabIndex >= _tabs.Count || tabIndex >= _textRects.Count || _textRects[tabIndex].IsEmpty)
        {
            return false;
        }
        var title = _tabs[tabIndex].Title;
        using var font = new Font("Segoe UI", 8.75f, FontStyle.Bold, GraphicsUnit.Point);
        var size = TextRenderer.MeasureText(title, font, new Size(_textRects[tabIndex].Width, int.MaxValue), TextFormatFlags.Left | TextFormatFlags.NoPadding);
        return size.Width > _textRects[tabIndex].Width;
    }

    internal (string? Text, string? Shortcut) ResolveHoverToolTip(int tabIndex)
    {
        if (tabIndex < 0 || tabIndex >= _tabs.Count)
        {
            return (null, null);
        }
        var tab = _tabs[tabIndex];
        var truncated = IsTitleTruncated(tabIndex);
        if (tab.IsUnsaved)
        {
            var tag = Strings.Get("TabUnsavedTag");
            var shortcut = tabIndex == _activeIndex ? "Ctrl+S" : null;
            var text = truncated ? $"{tab.Title} · {tag}" : tag;
            return (text, shortcut);
        }
        return truncated ? (tab.Title, null) : (null, null);
    }

    private void UpdateHoverToolTip()
    {
        if (_toolTip is null)
        {
            return;
        }
        if (_hoverTab >= 0 && _hoverClose < 0 && _drag is null && _hoverTab < _tabRects.Count && !_tabRects[_hoverTab].IsEmpty)
        {
            var (text, shortcut) = ResolveHoverToolTip(_hoverTab);
            if (text is not null)
            {
                _toolTip.ScheduleRegion(this, _tabRects[_hoverTab], text, shortcut);
                return;
            }
        }
        _toolTip.Dismiss();
    }

    // --- Context menus ------------------------------------------------------

    internal ThemedContextMenu? LastMenuForTest { get; private set; }

    internal Rectangle DragGhostRectForTest { get; private set; }

    internal bool IsDraggingForTest => _drag is not null;

    internal void BeginDragAndPaintForTest(int index, int mouseX)
    {
        RealizeLayoutForTest();
        if (index < 0 || index >= _tabs.Count)
        {
            return;
        }
        var rect = _tabRects[index].IsEmpty
            ? new Rectangle(SlotX(index) - _scrollOffset, 0, TabWidth, Height)
            : _tabRects[index];
        BeginDrag(index, new Point(rect.Left + rect.Width / 2, rect.Height / 2));
        if (_drag is { } drag)
        {
            _drag = (drag.Index, drag.GrabOffset, mouseX);
            UpdateDropPreview();
        }
        using var scratch = new Bitmap(Math.Max(1, Width), Math.Max(1, Height), System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        DrawToBitmap(scratch, new Rectangle(0, 0, Width, Height));
    }

    internal void EndDragForTest() => EndDrag(commit: false);

    internal void SetHoverAddForTest(bool hovered)
    {
        if (_hoverAdd == hovered)
        {
            return;
        }
        _hoverAdd = hovered;
        Invalidate();
    }

    internal Rectangle AddButtonRectForTest
    {
        get
        {
            RealizeLayoutForTest();
            return _addRect;
        }
    }

    internal Rectangle ListButtonRectForTest
    {
        get
        {
            RealizeLayoutForTest();
            return _listRect;
        }
    }

    internal bool IsOverflowingForTest
    {
        get
        {
            RealizeLayoutForTest();
            return _overflowing;
        }
    }

    internal Rectangle TabRectForTest(int index)
    {
        RealizeLayoutForTest();
        return index >= 0 && index < _tabRects.Count ? _tabRects[index] : Rectangle.Empty;
    }

    /// <summary>
    /// The probe can run before the strip has painted; a covered window never
    /// receives WM_PAINT, so the probe realizes the strip through DrawToBitmap
    /// to make the hit rectangles exist.
    /// </summary>
    internal void RealizeLayoutForTest()
    {
        if (!_tabRects.All(rect => rect.IsEmpty))
        {
            return;
        }
        using var scratch = new Bitmap(Math.Max(1, Width), Math.Max(1, Height), System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        DrawToBitmap(scratch, new Rectangle(0, 0, Width, Height));
    }

    internal void ShowTabContextMenuForTest()
    {
        RealizeLayoutForTest();
        if (_tabRects.All(rect => rect.IsEmpty))
        {
            return;
        }
        ShowTabContextMenu(0);
    }

    private void ShowTabContextMenu(int tabIndex)
    {
        var rect = !_tabRects[tabIndex].IsEmpty
            ? _tabRects[tabIndex]
            : new Rectangle(SlotX(tabIndex) - _scrollOffset, 0, TabWidth, Height);
        var menu = ThemedContextMenu.Create(
            new ContextMenuItem(Strings.Get("TabsClose"), () => TabCloseRequested?.Invoke(this, tabIndex), IconKind.Close),
            new ContextMenuItem(Strings.Get("TabsCloseOthers"), () => CloseOthersRequested?.Invoke(this, tabIndex), IconKind.Close, enabled: _tabs.Count > 1),
            new ContextMenuItem(Strings.Get("TabsCloseRight"), () => CloseRightRequested?.Invoke(this, tabIndex), IconKind.Close, enabled: tabIndex < _tabs.Count - 1),
            new ContextMenuItem(Strings.Get("TabsCloseAll"), () => CloseAllRequested?.Invoke(this, EventArgs.Empty), IconKind.Close),
            ContextMenuItem.Separator(),
            new ContextMenuItem(Strings.Get("TabsReopen"), () => ReopenClosedRequested?.Invoke(this, EventArgs.Empty), IconKind.Reload, enabled: CanReopenClosed));
        LastMenuForTest = menu;
        menu.ShowClamped(PointToScreen(new Point(rect.Left + Scaled(8), Height)));
    }

    private void ShowBarContextMenu()
    {
        var client = PointToClient(Cursor.Position);
        var menu = ThemedContextMenu.Create(
            new ContextMenuItem(Strings.Get("Open"), () => OpenDocumentRequested?.Invoke(this, EventArgs.Empty), IconKind.Open),
            new ContextMenuItem(Strings.Get("NewTab"), () => NewTabRequested?.Invoke(this, EventArgs.Empty), IconKind.Plus),
            ContextMenuItem.Separator(),
            new ContextMenuItem(Strings.Get("TabsReopen"), () => ReopenClosedRequested?.Invoke(this, EventArgs.Empty), IconKind.Reload, enabled: CanReopenClosed),
            new ContextMenuItem(Strings.Get("TabsCloseAll"), () => CloseAllRequested?.Invoke(this, EventArgs.Empty), IconKind.Close, enabled: _tabs.Count > 0));
        menu.ShowClamped(PointToScreen(new Point(client.X, Height)));
    }
}
