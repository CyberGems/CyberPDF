using System.Drawing.Drawing2D;
using System.Reflection;
using System.Runtime.InteropServices;
using CyberPDF.Common.Shell;
using CyberPDF.UI.Theming;

namespace CyberPDF.UI.Controls;

internal enum TrayRowKind
{
    Action,
    Separator,
    EmptyHint,
}

internal sealed record TraySuiteEntry(
    string Slug,
    string Name,
    string Description,
    string Url);

internal sealed class TrayMenuRow
{
    private TrayMenuRow(
        TrayRowKind kind,
        string text = "",
        IconKind icon = IconKind.None,
        Action? onClick = null,
        TrayFlyoutModel? flyout = null,
        bool enabled = true,
        bool danger = false,
        bool heartAccent = false,
        string? tooltip = null)
    {
        Kind = kind;
        Text = text;
        Icon = icon;
        OnClick = onClick;
        Flyout = flyout;
        Enabled = enabled;
        Danger = danger;
        HeartAccent = heartAccent;
        Tooltip = tooltip;
    }

    public TrayRowKind Kind { get; }
    public string Text { get; }
    public IconKind Icon { get; }
    public Action? OnClick { get; }
    public TrayFlyoutModel? Flyout { get; }
    public bool Enabled { get; }
    public bool Danger { get; }
    public bool HeartAccent { get; }
    public string? Tooltip { get; }

    public static TrayMenuRow Action(
        string text,
        IconKind icon,
        Action? onClick,
        bool enabled = true,
        bool danger = false,
        bool heartAccent = false,
        string? tooltip = null)
        => new(TrayRowKind.Action, text, icon, onClick, null, enabled, danger, heartAccent, tooltip);

    public static TrayMenuRow Submenu(
        string text,
        IconKind icon,
        TrayFlyoutModel flyout)
        => new(TrayRowKind.Action, text, icon, null, flyout, enabled: true);

    public static TrayMenuRow Separator()
        => new(TrayRowKind.Separator);

    public static TrayMenuRow EmptyHint(string text)
        => new(TrayRowKind.EmptyHint, text, enabled: false);
}

internal sealed class TrayFlyoutModel
{
    public TrayFlyoutModel(
        string id,
        int width,
        IReadOnlyList<TrayMenuRow>? rows = null,
        IReadOnlyList<TraySuiteEntry>? suiteApps = null,
        bool showSuiteBrandHeader = false,
        Action? onBrandClick = null,
        string? footerButtonText = null,
        Action? onFooterClick = null)
    {
        Id = id;
        Width = width;
        Rows = rows ?? [];
        SuiteApps = suiteApps ?? [];
        ShowSuiteBrandHeader = showSuiteBrandHeader;
        OnBrandClick = onBrandClick;
        FooterButtonText = footerButtonText;
        OnFooterClick = onFooterClick;
    }

    public string Id { get; }
    public int Width { get; }
    public IReadOnlyList<TrayMenuRow> Rows { get; }
    public IReadOnlyList<TraySuiteEntry> SuiteApps { get; }
    public bool ShowSuiteBrandHeader { get; }
    public Action? OnBrandClick { get; }
    public string? FooterButtonText { get; }
    public Action? OnFooterClick { get; }
}

internal sealed class TrayMenuModel
{
    public TrayMenuModel(
        string appName,
        string version,
        string statusText,
        bool statusActive,
        IReadOnlyList<TrayMenuRow> rows,
        Action? onHeaderClick,
        string headerTooltip,
        string closeTooltip)
    {
        AppName = appName;
        Version = version;
        StatusText = statusText;
        StatusActive = statusActive;
        Rows = rows;
        OnHeaderClick = onHeaderClick;
        HeaderTooltip = headerTooltip;
        CloseTooltip = closeTooltip;
    }

    public string AppName { get; }
    public string Version { get; }
    public string StatusText { get; }
    public bool StatusActive { get; }
    public IReadOnlyList<TrayMenuRow> Rows { get; }
    public Action? OnHeaderClick { get; }
    public string HeaderTooltip { get; }
    public string CloseTooltip { get; }
}

/// <summary>
/// Custom-painted floating card tray menu with side-by-side hover flyouts,
/// matching the CyberGems suite visual design across Default, Gray, and Light themes.
/// </summary>
internal sealed class TrayMenuForm : Form
{
    private const int HoverOpenDelayMs = 100;
    private const int HoverCloseDelayMs = 200;

    private readonly TrayMenuModel _model;
    private readonly float _scale;
    private readonly ThemedToolTip _toolTip = new();
    private readonly System.Windows.Forms.Timer _hoverOpenTimer = new() { Interval = HoverOpenDelayMs };
    private readonly System.Windows.Forms.Timer _hoverCloseTimer = new() { Interval = HoverCloseDelayMs };
    private readonly List<RowSlot> _rowSlots = [];

    private Rectangle _headerHitRect;
    private Rectangle _closeHitRect;
    private Rectangle _statusCardRect;

    private int _hoveredRowIndex = -1;
    private int _pressedRowIndex = -1;
    private bool _headerHovered;
    private bool _closeHovered;
    private int _pendingFlyoutRowIndex = -1;

    private TrayFlyoutForm? _activeFlyout;
    private int _activeFlyoutRowIndex = -1;
    private bool _opensLeft = true;
    private bool _closing;

    public TrayMenuForm(TrayMenuModel model)
    {
        _model = model;
        SetStyle(
            ControlStyles.AllPaintingInWmPaint
            | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw
            | ControlStyles.UserPaint,
            true);

        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        MinimizeBox = false;
        MaximizeBox = false;
        TopMost = true;
        KeyPreview = true;
        AutoScaleMode = AutoScaleMode.None;
        Font = new Font("Segoe UI", 9.25f, FontStyle.Regular, GraphicsUnit.Point);

        _scale = ResolveScaleFactor();

        _hoverOpenTimer.Tick += (_, _) =>
        {
            _hoverOpenTimer.Stop();
            if (_pendingFlyoutRowIndex >= 0 && _pendingFlyoutRowIndex < _rowSlots.Count)
            {
                OpenFlyoutForRow(_pendingFlyoutRowIndex);
            }
        };
        _hoverCloseTimer.Tick += (_, _) =>
        {
            _hoverCloseTimer.Stop();
            if (!IsDisposed && _activeFlyout is { Visible: true } && !_activeFlyout.IsPointerInside)
            {
                CloseFlyout();
            }
        };

        BuildLayout();
        ApplyTheme();
    }

    internal TrayFlyoutForm? ActiveFlyoutForTest => _activeFlyout;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= TrayMenuChrome.WsExToolWindow;
            cp.ClassStyle |= TrayMenuChrome.CsDropShadow;
            return cp;
        }
    }

    public void PresentAtCursor(Point cursorScreen)
    {
        var area = Screen.FromPoint(cursorScreen).WorkingArea;
        var (left, top) = TrayMenuPosition.Clamp(
            cursorScreen.X,
            cursorScreen.Y,
            Width,
            Height,
            area.Left,
            area.Top,
            area.Right,
            area.Bottom);
        Location = new Point(left, top);
        _opensLeft = left + Width / 2 >= area.Left + area.Width / 2;
        if (!Visible)
        {
            Show();
        }
        Activate();
    }

    public void ApplyTheme()
    {
        BackColor = Theme.TraySurface;
        ForeColor = Theme.Text;
        _activeFlyout?.ApplyTheme();
        Invalidate();
    }

    internal void OpenFlyoutForTest(string flyoutId)
    {
        for (var i = 0; i < _rowSlots.Count; i++)
        {
            if (_rowSlots[i].Row.Flyout?.Id == flyoutId)
            {
                OpenFlyoutForRow(i);
                return;
            }
        }
    }

    internal void CancelCloseTimer() => _hoverCloseTimer.Stop();

    internal void ScheduleCloseFromFlyout()
    {
        _hoverOpenTimer.Stop();
        _hoverCloseTimer.Stop();
        _hoverCloseTimer.Start();
    }

    internal void DismissAll()
    {
        if (_closing || IsDisposed)
        {
            return;
        }
        _closing = true;
        _hoverOpenTimer.Stop();
        _hoverCloseTimer.Stop();
        CloseFlyout();
        Close();
    }

    internal void OnChildDeactivated()
    {
        BeginInvoke(CheckDeactivation);
    }

    internal void TriggerRecentTooltipForTest()
    {
        for (var i = 0; i < _rowSlots.Count; i++)
        {
            if (!string.IsNullOrWhiteSpace(_rowSlots[i].Row.Tooltip))
            {
                UpdateHoveredTooltip(i, headerHover: false, closeHover: false);
                _toolTip.ShowPendingRegionForTest();
                return;
            }
        }
    }

    internal void TriggerHeaderTooltipForTest()
    {
        UpdateHoveredTooltip(rowIndex: -1, headerHover: true, closeHover: false);
        _toolTip.ShowPendingRegionForTest();
    }

    internal void DismissTooltipForTest() => _toolTip.Dismiss();

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        TrayMenuChrome.ApplyWindowRounding(this, S(13));
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (IsHandleCreated)
        {
            TrayMenuChrome.ApplyWindowRounding(this, S(13));
        }
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        BeginInvoke(CheckDeactivation);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var headerHover = _headerHitRect.Contains(e.Location);
        var closeHover = _closeHitRect.Contains(e.Location);
        var rowIndex = HitTestRow(e.Location);

        var changed = headerHover != _headerHovered
            || closeHover != _closeHovered
            || rowIndex != _hoveredRowIndex;

        _headerHovered = headerHover;
        _closeHovered = closeHover;
        _hoveredRowIndex = rowIndex;

        var activeCursor = closeHover || headerHover || (rowIndex >= 0 && _rowSlots[rowIndex].Row.Kind == TrayRowKind.Action && _rowSlots[rowIndex].Row.Enabled)
            ? Cursors.Hand
            : Cursors.Default;
        if (Cursor != activeCursor)
        {
            Cursor = activeCursor;
        }

        if (rowIndex >= 0 && _rowSlots[rowIndex].Row.Flyout is not null)
        {
            _hoverCloseTimer.Stop();
            if (_activeFlyoutRowIndex != rowIndex)
            {
                _pendingFlyoutRowIndex = rowIndex;
                _hoverOpenTimer.Stop();
                _hoverOpenTimer.Start();
            }
        }
        else if (rowIndex >= 0 || headerHover || closeHover || _statusCardRect.Contains(e.Location))
        {
            _hoverOpenTimer.Stop();
            _pendingFlyoutRowIndex = -1;
            if (_activeFlyout is not null)
            {
                _hoverCloseTimer.Stop();
                _hoverCloseTimer.Start();
            }
        }

        UpdateHoveredTooltip(rowIndex, headerHover, closeHover);

        if (changed)
        {
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _headerHovered = false;
        _closeHovered = false;
        _hoveredRowIndex = -1;
        _pressedRowIndex = -1;
        _hoverOpenTimer.Stop();
        _toolTip.Dismiss();
        if (_activeFlyout is not null)
        {
            _hoverCloseTimer.Stop();
            _hoverCloseTimer.Start();
        }
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left)
        {
            return;
        }
        _pressedRowIndex = HitTestRow(e.Location);
        if (_pressedRowIndex >= 0)
        {
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left)
        {
            return;
        }

        _pressedRowIndex = -1;

        if (_closeHitRect.Contains(e.Location))
        {
            DismissAll();
            return;
        }

        if (_headerHitRect.Contains(e.Location))
        {
            var headerAction = _model.OnHeaderClick;
            DismissAll();
            headerAction?.Invoke();
            return;
        }

        var idx = HitTestRow(e.Location);
        if (idx < 0)
        {
            Invalidate();
            return;
        }

        var row = _rowSlots[idx].Row;
        if (!row.Enabled || row.Kind != TrayRowKind.Action)
        {
            return;
        }

        if (row.Flyout is not null)
        {
            if (_activeFlyoutRowIndex == idx)
            {
                CloseFlyout();
            }
            else
            {
                OpenFlyoutForRow(idx);
            }
            Invalidate();
            return;
        }

        var action = row.OnClick;
        DismissAll();
        action?.Invoke();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape)
        {
            if (_activeFlyout is { Visible: true })
            {
                CloseFlyout();
                e.Handled = true;
                return;
            }
            DismissAll();
            e.Handled = true;
            return;
        }

        if (e.KeyCode is Keys.Down or Keys.Up)
        {
            MoveSelection(e.KeyCode == Keys.Down ? 1 : -1);
            e.Handled = true;
            return;
        }

        if ((e.KeyCode == Keys.Left && _opensLeft) || (e.KeyCode == Keys.Right && !_opensLeft))
        {
            if (_hoveredRowIndex >= 0 && _hoveredRowIndex < _rowSlots.Count && _rowSlots[_hoveredRowIndex].Row.Flyout is not null)
            {
                OpenFlyoutForRow(_hoveredRowIndex);
                e.Handled = true;
                return;
            }
        }

        if ((e.KeyCode == Keys.Right && _opensLeft) || (e.KeyCode == Keys.Left && !_opensLeft))
        {
            if (_activeFlyout is not null)
            {
                CloseFlyout();
                e.Handled = true;
                return;
            }
        }

        if (e.KeyCode is Keys.Enter or Keys.Space && _hoveredRowIndex >= 0 && _hoveredRowIndex < _rowSlots.Count)
        {
            var row = _rowSlots[_hoveredRowIndex].Row;
            if (row.Enabled && row.Kind == TrayRowKind.Action)
            {
                if (row.Flyout is not null)
                {
                    OpenFlyoutForRow(_hoveredRowIndex);
                }
                else
                {
                    var action = row.OnClick;
                    DismissAll();
                    action?.Invoke();
                }
                e.Handled = true;
                return;
            }
        }

        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        ThemePainter.PrepareHighQuality(g);
        var radius = S(13);
        TrayMenuChrome.DrawCardFrame(g, Width, Height, radius);

        // 1. Header: [Icon Badge] CyberPDF vX.Y.Z           [x]
        if (_headerHovered)
        {
            ThemePainter.FillRounded(g, _headerHitRect, S(7), Theme.Hover);
        }

        var badgeSize = S(24);
        var badgeRect = new Rectangle(
            _headerHitRect.X + S(4),
            _headerHitRect.Y + (_headerHitRect.Height - badgeSize) / 2,
            badgeSize,
            badgeSize);
        ThemePainter.FillRounded(g, badgeRect, S(6), Theme.SurfaceAlt);
        ThemePainter.DrawRounded(g, badgeRect, S(6), Theme.Border, 1f);
        var imgPad = S(3);
        BrandIconPainter.Draw(g, new Rectangle(badgeRect.X + imgPad, badgeRect.Y + imgPad, badgeSize - imgPad * 2, badgeSize - imgPad * 2));

        var textX = badgeRect.Right + S(8);
        using var verFont = new Font("Segoe UI", 8.25f, FontStyle.Regular, GraphicsUnit.Point);
        const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;

        int nameW;
        if (_model.AppName.StartsWith("Cyber", StringComparison.Ordinal) && _model.AppName.Length > 5)
        {
            var headerSurface = _headerHovered ? Theme.Hover : Theme.TraySurface;
            nameW = BrandIconPainter.DrawWordmark(
                g,
                textX,
                _headerHitRect.Y,
                _headerHitRect.Height,
                13.5f * _scale,
                GraphicsUnit.Pixel,
                headerSurface,
                "Cyber",
                _model.AppName[5..]);
        }
        else
        {
            using var nameFont = new Font("Segoe UI", 10f, FontStyle.Bold, GraphicsUnit.Point);
            nameW = TextRenderer.MeasureText(g, _model.AppName, nameFont, Size.Empty, flags).Width;
            TextRenderer.DrawText(
                g,
                _model.AppName,
                nameFont,
                new Rectangle(textX, _headerHitRect.Y, nameW, _headerHitRect.Height),
                Theme.Text,
                flags);
        }

        if (!string.IsNullOrEmpty(_model.Version))
        {
            var verText = $"v{_model.Version}";
            var verX = textX + nameW + S(5);
            var verW = Math.Max(0, _headerHitRect.Right - verX - S(4));
            TextRenderer.DrawText(
                g,
                verText,
                verFont,
                new Rectangle(verX, _headerHitRect.Y + S(1), verW, _headerHitRect.Height),
                Theme.TextMuted,
                flags | TextFormatFlags.EndEllipsis);
        }

        if (_closeHovered)
        {
            ThemePainter.FillRounded(g, _closeHitRect, S(6), Theme.Hover);
        }
        var closeIconSize = S(10);
        Icons.Draw(
            g,
            IconKind.Close,
            new Rectangle(
                _closeHitRect.X + (_closeHitRect.Width - closeIconSize) / 2,
                _closeHitRect.Y + (_closeHitRect.Height - closeIconSize) / 2,
                closeIconSize,
                closeIconSize),
            _closeHovered ? Theme.Text : Theme.TextMuted,
            1.45f);

        // 2. Status pill card
        ThemePainter.FillRounded(g, _statusCardRect, S(8), Theme.SurfaceAlt);
        ThemePainter.DrawRounded(g, _statusCardRect, S(8), Theme.Border, 1f);
        var dotSize = S(7);
        var dotRect = new Rectangle(
            _statusCardRect.X + S(10),
            _statusCardRect.Y + (_statusCardRect.Height - dotSize) / 2,
            dotSize,
            dotSize);
        var dotColor = _model.StatusActive ? Theme.StatusSuccess : Theme.TextMuted;
        using (var dotBrush = new SolidBrush(dotColor))
        {
            g.FillEllipse(dotBrush, dotRect);
        }

        using var statusFont = new Font("Segoe UI", 8.5f, FontStyle.Bold, GraphicsUnit.Point);
        var statusTextX = dotRect.Right + S(8);
        TextRenderer.DrawText(
            g,
            _model.StatusText,
            statusFont,
            new Rectangle(statusTextX, _statusCardRect.Y, Math.Max(0, _statusCardRect.Right - statusTextX - S(10)), _statusCardRect.Height),
            _model.StatusActive ? Theme.Text : Theme.TextMuted,
            flags | TextFormatFlags.EndEllipsis);

        // 3. Action rows & separators
        for (var i = 0; i < _rowSlots.Count; i++)
        {
            var slot = _rowSlots[i];
            var highlighted = i == _hoveredRowIndex || i == _activeFlyoutRowIndex;
            var pressed = i == _pressedRowIndex;
            TrayMenuChrome.DrawMenuRow(g, slot.Bounds, slot.Row, Font, highlighted, pressed, _scale);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _hoverOpenTimer.Dispose();
            _hoverCloseTimer.Dispose();
            CloseFlyout();
            _toolTip.Dispose();
        }
        base.Dispose(disposing);
    }

    private void BuildLayout()
    {
        _rowSlots.Clear();
        var padX = S(TrayMenuMetrics.CardPadding);
        var width = S(TrayMenuMetrics.CardWidth);
        var innerW = width - padX * 2;
        var y = S(8);

        var headerH = S(36);
        var closeSize = S(24);
        _closeHitRect = new Rectangle(width - S(10) - closeSize, y + (headerH - closeSize) / 2, closeSize, closeSize);
        _headerHitRect = new Rectangle(padX, y, _closeHitRect.Left - S(6) - padX, headerH);
        y += headerH + S(5);

        var statusH = S(30);
        _statusCardRect = new Rectangle(padX + S(2), y, innerW - S(4), statusH);
        y += statusH + S(6);

        var actionH = S(31);
        var emptyH = S(28);
        var sepH = S(9);

        foreach (var row in _model.Rows)
        {
            var rowH = row.Kind switch
            {
                TrayRowKind.Separator => sepH,
                TrayRowKind.EmptyHint => emptyH,
                _ => actionH,
            };
            _rowSlots.Add(new RowSlot(row, new Rectangle(padX, y, innerW, rowH)));
            y += rowH;
        }

        ClientSize = new Size(width, y + S(8));
    }

    private int HitTestRow(Point point)
    {
        for (var i = 0; i < _rowSlots.Count; i++)
        {
            if (_rowSlots[i].Bounds.Contains(point))
            {
                return i;
            }
        }
        return -1;
    }

    private void UpdateHoveredTooltip(int rowIndex, bool headerHover, bool closeHover)
    {
        if (closeHover && !string.IsNullOrWhiteSpace(_model.CloseTooltip))
        {
            _toolTip.ScheduleRegion(this, _closeHitRect, _model.CloseTooltip);
            return;
        }

        if (headerHover && !string.IsNullOrWhiteSpace(_model.HeaderTooltip))
        {
            _toolTip.ScheduleRegion(this, _headerHitRect, _model.HeaderTooltip);
            return;
        }

        if (rowIndex >= 0 && rowIndex < _rowSlots.Count && !string.IsNullOrWhiteSpace(_rowSlots[rowIndex].Row.Tooltip))
        {
            _toolTip.ScheduleRegion(this, _rowSlots[rowIndex].Bounds, _rowSlots[rowIndex].Row.Tooltip!);
            return;
        }

        _toolTip.Dismiss();
    }

    private void MoveSelection(int delta)
    {
        if (_rowSlots.Count == 0)
        {
            return;
        }
        var start = _hoveredRowIndex;
        for (var step = 1; step <= _rowSlots.Count; step++)
        {
            var idx = ((start + step * delta) % _rowSlots.Count + _rowSlots.Count) % _rowSlots.Count;
            var row = _rowSlots[idx].Row;
            if (row.Kind == TrayRowKind.Action && row.Enabled)
            {
                _hoveredRowIndex = idx;
                Invalidate();
                return;
            }
        }
    }

    private void OpenFlyoutForRow(int rowIndex)
    {
        if (rowIndex < 0 || rowIndex >= _rowSlots.Count)
        {
            return;
        }
        var flyoutModel = _rowSlots[rowIndex].Row.Flyout;
        if (flyoutModel is null)
        {
            CloseFlyout();
            return;
        }
        if (_activeFlyout is not null && _activeFlyoutRowIndex == rowIndex && _activeFlyout.Visible)
        {
            return;
        }

        CloseFlyout();
        var flyout = new TrayFlyoutForm(this, flyoutModel, _scale);
        var area = Screen.FromControl(this).WorkingArea;
        var (fx, fy, opensLeft) = TrayMenuPosition.PlaceFlyout(
            Left,
            Top,
            Width,
            Height,
            flyout.Width,
            flyout.Height,
            S(TrayMenuMetrics.FlyoutGap),
            area.Left,
            area.Top,
            area.Right,
            area.Bottom);

        _opensLeft = opensLeft;
        flyout.Location = new Point(fx, fy);
        flyout.Show(this);

        _activeFlyout = flyout;
        _activeFlyoutRowIndex = rowIndex;
        Invalidate();
    }

    private void CloseFlyout()
    {
        if (_activeFlyout is null)
        {
            return;
        }
        var old = _activeFlyout;
        _activeFlyout = null;
        _activeFlyoutRowIndex = -1;
        if (!old.IsDisposed)
        {
            old.Close();
            old.Dispose();
        }
        if (!IsDisposed)
        {
            Invalidate();
        }
    }

    private void CheckDeactivation()
    {
        if (_closing || IsDisposed)
        {
            return;
        }
        var active = ActiveForm;
        if (ReferenceEquals(active, this) || (_activeFlyout is not null && ReferenceEquals(active, _activeFlyout)))
        {
            return;
        }
        DismissAll();
    }

    private float ResolveScaleFactor()
        => DeviceDpi <= 0 ? 1f : DeviceDpi / 96f;

    private int S(int px) => (int)Math.Round(px * _scale);

    private readonly record struct RowSlot(TrayMenuRow Row, Rectangle Bounds);
}

/// <summary>
/// Side-by-side submenu card owned by <see cref="TrayMenuForm"/> (Recents, Help, or Suite).
/// Help and Recents render with no redundant title header; Suite renders with only the
/// right-aligned clickable CyberGems brand button and scrollable sister-app list.
/// </summary>
internal sealed class TrayFlyoutForm : Form
{
    private readonly TrayMenuForm _ownerMenu;
    private readonly TrayFlyoutModel _model;
    private readonly float _scale;
    private readonly ThemedToolTip _toolTip = new();
    private readonly List<FlyoutSlot> _slots = [];
    private readonly List<Image> _ownedImages = [];
    private readonly Image?[] _suiteIcons;
    private readonly Image? _suiteBrandLogo;

    private Rectangle _brandHitRect;
    private Rectangle _brandDividerRect;
    private Rectangle _listViewport;
    private Rectangle _footerDividerRect;
    private Rectangle _footerHitRect;
    private Rectangle _scrollThumbRect;

    private int _scrollOffset;
    private int _maxScroll;
    private int _hoveredSlot = -1;
    private int _pressedSlot = -1;
    private bool _brandHovered;
    private bool _footerHovered;
    private bool _scrollHovered;

    public TrayFlyoutForm(TrayMenuForm ownerMenu, TrayFlyoutModel model, float scale)
    {
        _ownerMenu = ownerMenu;
        _model = model;
        _scale = scale;

        SetStyle(
            ControlStyles.AllPaintingInWmPaint
            | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw
            | ControlStyles.UserPaint,
            true);

        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        MinimizeBox = false;
        MaximizeBox = false;
        TopMost = true;
        AutoScaleMode = AutoScaleMode.None;
        Font = new Font("Segoe UI", 9.25f, FontStyle.Regular, GraphicsUnit.Point);

        _suiteIcons = new Image?[_model.SuiteApps.Count];
        for (var i = 0; i < _model.SuiteApps.Count; i++)
        {
            var img = TrayMenuChrome.LoadEmbeddedImage($"Assets.Suite.{_model.SuiteApps[i].Slug}.png");
            _suiteIcons[i] = img;
            if (img is not null)
            {
                _ownedImages.Add(img);
            }
        }

        _suiteBrandLogo = TrayMenuChrome.LoadEmbeddedImage("Assets.cybergems-logo.png");
        if (_suiteBrandLogo is not null)
        {
            _ownedImages.Add(_suiteBrandLogo);
        }

        BuildLayout();
        ApplyTheme();
    }

    internal bool IsPointerInside
    {
        get
        {
            if (IsDisposed || !Visible)
            {
                return false;
            }
            var pt = PointToClient(Cursor.Position);
            return ClientRectangle.Contains(pt);
        }
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= TrayMenuChrome.WsExToolWindow;
            cp.ClassStyle |= TrayMenuChrome.CsDropShadow;
            return cp;
        }
    }

    public void ApplyTheme()
    {
        BackColor = Theme.TraySurface;
        ForeColor = Theme.Text;
        Invalidate();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        TrayMenuChrome.ApplyWindowRounding(this, S(13));
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (IsHandleCreated)
        {
            TrayMenuChrome.ApplyWindowRounding(this, S(13));
        }
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        _ownerMenu.OnChildDeactivated();
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        _ownerMenu.CancelCloseTimer();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hoveredSlot = -1;
        _pressedSlot = -1;
        _brandHovered = false;
        _footerHovered = false;
        _scrollHovered = false;
        _toolTip.Dismiss();
        _ownerMenu.ScheduleCloseFromFlyout();
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        _ownerMenu.CancelCloseTimer();

        var brandHover = !_brandHitRect.IsEmpty && _brandHitRect.Contains(e.Location);
        var footerHover = !_footerHitRect.IsEmpty && _footerHitRect.Contains(e.Location);
        var scrollHover = !_scrollThumbRect.IsEmpty && _scrollThumbRect.Contains(e.Location);
        var slotIdx = HitTestSlot(e.Location);

        var changed = brandHover != _brandHovered
            || footerHover != _footerHovered
            || scrollHover != _scrollHovered
            || slotIdx != _hoveredSlot;

        _brandHovered = brandHover;
        _footerHovered = footerHover;
        _scrollHovered = scrollHover;
        _hoveredSlot = slotIdx;

        var interactive = brandHover || footerHover || (slotIdx >= 0 && IsSlotInteractive(slotIdx));
        Cursor = interactive ? Cursors.Hand : Cursors.Default;

        UpdateSlotTooltip(slotIdx);

        if (changed)
        {
            Invalidate();
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left)
        {
            return;
        }
        _pressedSlot = HitTestSlot(e.Location);
        if (_pressedSlot >= 0)
        {
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left)
        {
            return;
        }

        _pressedSlot = -1;

        if (!_brandHitRect.IsEmpty && _brandHitRect.Contains(e.Location))
        {
            var action = _model.OnBrandClick;
            _ownerMenu.DismissAll();
            action?.Invoke();
            return;
        }

        if (!_footerHitRect.IsEmpty && _footerHitRect.Contains(e.Location))
        {
            var action = _model.OnFooterClick;
            _ownerMenu.DismissAll();
            action?.Invoke();
            return;
        }

        var idx = HitTestSlot(e.Location);
        if (idx < 0 || !IsSlotInteractive(idx))
        {
            Invalidate();
            return;
        }

        var slot = _slots[idx];
        if (slot.SuiteEntry is { } entry)
        {
            var url = entry.Url;
            _ownerMenu.DismissAll();
            OpenUrlSafely(url);
            return;
        }

        if (slot.Row?.OnClick is { } click)
        {
            _ownerMenu.DismissAll();
            click();
        }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (_maxScroll <= 0)
        {
            return;
        }
        var step = S(36);
        var delta = e.Delta > 0 ? -step : step;
        var next = Math.Clamp(_scrollOffset + delta, 0, _maxScroll);
        if (next != _scrollOffset)
        {
            _scrollOffset = next;
            UpdateScrollThumbRect();
            _hoveredSlot = HitTestSlot(PointToClient(Cursor.Position));
            Invalidate();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        ThemePainter.PrepareHighQuality(g);
        TrayMenuChrome.DrawCardFrame(g, Width, Height, S(13));

        // Suite flyout keeps ONLY the right-aligned CyberGems brand button (no left title).
        if (_model.ShowSuiteBrandHeader && !_brandHitRect.IsEmpty)
        {
            if (_brandHovered)
            {
                ThemePainter.FillRounded(g, _brandHitRect, S(6), Theme.Hover);
            }
            var gemSize = S(13);
            var gemRect = new Rectangle(
                _brandHitRect.X + S(6),
                _brandHitRect.Y + (_brandHitRect.Height - gemSize) / 2,
                gemSize,
                gemSize);
            if (_suiteBrandLogo is not null)
            {
                g.DrawImage(_suiteBrandLogo, gemRect);
            }
            else
            {
                Icons.Draw(g, IconKind.Gem, gemRect, Theme.Accent, 1.5f);
            }

            using var brandFont = new Font("Segoe UI", 8.75f, FontStyle.Bold, GraphicsUnit.Point);
            var labelX = gemRect.Right + S(6);
            TextRenderer.DrawText(
                g,
                "CyberGems",
                brandFont,
                new Rectangle(labelX, _brandHitRect.Y, Math.Max(0, _brandHitRect.Right - labelX - S(4)), _brandHitRect.Height),
                _brandHovered ? Theme.Text : Theme.TextMuted,
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);

            DrawDividerLine(g, _brandDividerRect);
        }

        // Scrollable items / rows
        var clipState = g.Save();
        g.SetClip(_listViewport);
        for (var i = 0; i < _slots.Count; i++)
        {
            var slot = _slots[i];
            var shifted = new Rectangle(slot.Bounds.X, slot.Bounds.Y - _scrollOffset, slot.Bounds.Width, slot.Bounds.Height);
            if (shifted.Bottom <= _listViewport.Top || shifted.Top >= _listViewport.Bottom)
            {
                continue;
            }
            var highlighted = i == _hoveredSlot;
            var pressed = i == _pressedSlot;

            if (slot.SuiteEntry is { } entry)
            {
                DrawSuiteRow(g, shifted, entry, _suiteIcons[slot.SuiteIndex], highlighted, pressed);
            }
            else if (slot.Row is { } row)
            {
                TrayMenuChrome.DrawMenuRow(g, shifted, row, Font, highlighted, pressed, _scale);
            }
        }
        g.Restore(clipState);

        // Sleek scrollbar thumb when suite list overflows
        if (_maxScroll > 0 && !_scrollThumbRect.IsEmpty)
        {
            ThemePainter.FillRounded(
                g,
                _scrollThumbRect,
                S(2),
                _scrollHovered ? Theme.ScrollThumbHover : Theme.ScrollThumb);
        }

        // Bottom All apps pill button
        if (!string.IsNullOrEmpty(_model.FooterButtonText) && !_footerHitRect.IsEmpty)
        {
            DrawDividerLine(g, _footerDividerRect);
            var fill = _footerHovered ? Color.FromArgb(28, Theme.Accent) : Theme.SurfaceAlt;
            var border = _footerHovered ? Theme.Accent : Theme.Border;
            ThemePainter.FillRounded(g, _footerHitRect, S(8), fill);
            ThemePainter.DrawRounded(g, _footerHitRect, S(8), border, 1f);

            using var btnFont = new Font("Segoe UI", 8.75f, FontStyle.Bold, GraphicsUnit.Point);
            const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;
            var textW = TextRenderer.MeasureText(g, _model.FooterButtonText, btnFont, Size.Empty, flags).Width;
            var iconSize = S(11);
            var contentW = iconSize + S(6) + textW;
            var startX = _footerHitRect.X + Math.Max(S(8), (_footerHitRect.Width - contentW) / 2);

            Icons.Draw(
                g,
                IconKind.ArrowRight,
                new Rectangle(startX, _footerHitRect.Y + (_footerHitRect.Height - iconSize) / 2, iconSize, iconSize),
                Theme.Accent,
                1.6f);
            TextRenderer.DrawText(
                g,
                _model.FooterButtonText,
                btnFont,
                new Rectangle(startX + iconSize + S(6), _footerHitRect.Y, textW + S(4), _footerHitRect.Height),
                Theme.Accent,
                flags);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _toolTip.Dispose();
            foreach (var img in _ownedImages)
            {
                img.Dispose();
            }
            _ownedImages.Clear();
        }
        base.Dispose(disposing);
    }

    private void BuildLayout()
    {
        _slots.Clear();
        var padX = S(TrayMenuMetrics.CardPadding);
        var width = S(_model.Width);
        var innerW = width - padX * 2;
        var y = S(6);

        if (_model.ShowSuiteBrandHeader)
        {
            y = S(7);
            using (var tmp = Graphics.FromHwnd(IntPtr.Zero))
            using (var brandFont = new Font("Segoe UI", 8.75f, FontStyle.Bold, GraphicsUnit.Point))
            {
                var labelW = TextRenderer.MeasureText(
                    tmp,
                    "CyberGems",
                    brandFont,
                    Size.Empty,
                    TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
                var pillW = S(6) + S(13) + S(6) + labelW + S(8);
                var pillH = S(24);
                _brandHitRect = new Rectangle(width - S(10) - pillW, y, pillW, pillH);
                y += pillH + S(4);
            }
            _brandDividerRect = new Rectangle(S(12), y, width - S(24), S(1));
            y += S(6);
        }

        var listTop = y;
        var itemX = padX;
        var itemW = innerW;

        if (_model.SuiteApps.Count > 0)
        {
            var rowH = S(42);
            var contentH = _model.SuiteApps.Count * rowH;
            var maxViewportH = rowH * 7;
            var viewportH = Math.Min(contentH, maxViewportH);
            _maxScroll = Math.Max(0, contentH - viewportH);
            var rowRightInset = _maxScroll > 0 ? S(8) : 0;

            for (var i = 0; i < _model.SuiteApps.Count; i++)
            {
                _slots.Add(new FlyoutSlot(null, _model.SuiteApps[i], i, new Rectangle(itemX, y, itemW - rowRightInset, rowH)));
                y += rowH;
            }
            _listViewport = new Rectangle(0, listTop, width, viewportH);
            y = listTop + viewportH;
            UpdateScrollThumbRect();
        }
        else
        {
            var actionH = S(30);
            var emptyH = S(28);
            var sepH = S(9);
            foreach (var row in _model.Rows)
            {
                var rowH = row.Kind switch
                {
                    TrayRowKind.Separator => sepH,
                    TrayRowKind.EmptyHint => emptyH,
                    _ => actionH,
                };
                _slots.Add(new FlyoutSlot(row, null, -1, new Rectangle(itemX, y, itemW, rowH)));
                y += rowH;
            }
            _listViewport = new Rectangle(0, listTop, width, y - listTop);
            _maxScroll = 0;
        }

        if (!string.IsNullOrEmpty(_model.FooterButtonText))
        {
            y += S(4);
            _footerDividerRect = new Rectangle(S(12), y, width - S(24), S(1));
            y += S(7);
            var btnH = S(30);
            _footerHitRect = new Rectangle(S(10), y, width - S(20), btnH);
            y += btnH + S(8);
        }
        else
        {
            y += S(7);
        }

        ClientSize = new Size(width, y);
    }

    private void UpdateScrollThumbRect()
    {
        if (_maxScroll <= 0 || _listViewport.Height <= 0)
        {
            _scrollThumbRect = Rectangle.Empty;
            return;
        }
        var totalH = _listViewport.Height + _maxScroll;
        var trackTop = _listViewport.Top + S(2);
        var trackH = Math.Max(S(24), _listViewport.Height - S(4));
        var thumbH = Math.Max(S(26), (int)Math.Round(trackH * (_listViewport.Height / (double)totalH)));
        var ratio = _scrollOffset / (double)_maxScroll;
        var thumbY = trackTop + (int)Math.Round((trackH - thumbH) * ratio);
        _scrollThumbRect = new Rectangle(Width - S(8), thumbY, S(4), thumbH);
    }

    private int HitTestSlot(Point point)
    {
        if (!_listViewport.Contains(point))
        {
            return -1;
        }
        var contentPt = new Point(point.X, point.Y + _scrollOffset);
        for (var i = 0; i < _slots.Count; i++)
        {
            if (_slots[i].Bounds.Contains(contentPt))
            {
                return i;
            }
        }
        return -1;
    }

    private bool IsSlotInteractive(int idx)
    {
        var slot = _slots[idx];
        return slot.SuiteEntry is not null || (slot.Row is { Kind: TrayRowKind.Action, Enabled: true });
    }

    private void UpdateSlotTooltip(int slotIdx)
    {
        if (slotIdx >= 0 && slotIdx < _slots.Count && !string.IsNullOrWhiteSpace(_slots[slotIdx].Row?.Tooltip))
        {
            var b = _slots[slotIdx].Bounds;
            var shifted = new Rectangle(b.X, b.Y - _scrollOffset, b.Width, b.Height);
            _toolTip.ScheduleRegion(this, shifted, _slots[slotIdx].Row!.Tooltip!);
            return;
        }

        _toolTip.Dismiss();
    }

    private void DrawSuiteRow(
        Graphics g,
        Rectangle bounds,
        TraySuiteEntry entry,
        Image? icon,
        bool highlighted,
        bool pressed)
    {
        if (highlighted || pressed)
        {
            ThemePainter.FillRounded(g, bounds, S(7), pressed ? Theme.Pressed : Theme.Hover);
        }

        var iconSize = S(20);
        var iconRect = new Rectangle(bounds.X + S(8), bounds.Y + (bounds.Height - iconSize) / 2, iconSize, iconSize);
        if (icon is not null)
        {
            g.DrawImage(icon, iconRect);
        }
        else
        {
            Icons.Draw(g, IconKind.Gem, iconRect, highlighted ? Theme.Accent : Theme.TextMuted, 1.4f);
        }

        var textX = iconRect.Right + S(9);
        var textW = Math.Max(0, bounds.Right - textX - S(8));
        using var nameFont = new Font("Segoe UI", 9f, FontStyle.Bold, GraphicsUnit.Point);
        using var descFont = new Font("Segoe UI", 7.75f, FontStyle.Regular, GraphicsUnit.Point);
        const TextFormatFlags flags =
            TextFormatFlags.NoPadding
            | TextFormatFlags.SingleLine
            | TextFormatFlags.EndEllipsis
            | TextFormatFlags.PreserveGraphicsClipping;

        TextRenderer.DrawText(
            g,
            entry.Name,
            nameFont,
            new Rectangle(textX, bounds.Y + S(5), textW, S(16)),
            Theme.Text,
            flags);
        TextRenderer.DrawText(
            g,
            entry.Description,
            descFont,
            new Rectangle(textX, bounds.Y + S(21), textW, S(15)),
            Theme.TextMuted,
            flags);
    }

    private static void DrawDividerLine(Graphics g, Rectangle rect)
    {
        using var pen = new Pen(Theme.Border, 1f);
        g.DrawLine(pen, rect.Left, rect.Top, rect.Right, rect.Top);
    }

    private static void OpenUrlSafely(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return;
        }
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch
        {
            // Non-critical external launch failure.
        }
    }

    private int S(int px) => (int)Math.Round(px * _scale);

    private readonly record struct FlyoutSlot(TrayMenuRow? Row, TraySuiteEntry? SuiteEntry, int SuiteIndex, Rectangle Bounds);
}

internal static class TrayMenuChrome
{
    public const int WsExToolWindow = 0x00000080;
    public const int CsDropShadow = 0x00020000;
    private const int DwmWindowCornerPreference = 33;
    private const int DwmRound = 2;

    public static Image? LoadEmbeddedImage(string suffix)
    {
        try
        {
            var assembly = Assembly.GetExecutingAssembly();
            var name = assembly.GetManifestResourceNames()
                .FirstOrDefault(n => n.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));
            if (name is null)
            {
                return null;
            }
            // GDI+ reads the stream for the whole lifetime of the image, so the
            // manifest stream is handed over as-is: copying it into a
            // disposable MemoryStream disposed the bytes under the image.
            var stream = assembly.GetManifestResourceStream(name);
            if (stream is null)
            {
                return null;
            }
            return Image.FromStream(stream);
        }
        catch
        {
            return null;
        }
    }

    public static void ApplyWindowRounding(Form form, int radiusPx)
    {
        if (form.IsDisposed || !form.IsHandleCreated || form.Width <= 0 || form.Height <= 0)
        {
            return;
        }

        var pref = DwmRound;
        if (DwmSetWindowAttribute(form.Handle, DwmWindowCornerPreference, ref pref, sizeof(int)) == 0)
        {
            return;
        }

        // Fall back to a rounded window region on Windows 10.
        var hRgn = CreateRoundRectRgn(0, 0, form.Width + 1, form.Height + 1, radiusPx * 2, radiusPx * 2);
        if (hRgn != IntPtr.Zero)
        {
            var previous = form.Region;
            form.Region = Region.FromHrgn(hRgn);
            DeleteObject(hRgn);
            previous?.Dispose();
        }
    }

    public static void DrawCardFrame(Graphics g, int width, int height, int radius)
    {
        var bgBounds = new Rectangle(0, 0, Math.Max(1, width - 1), Math.Max(1, height - 1));
        ThemePainter.FillRounded(g, bgBounds, radius, Theme.TraySurface);
        var borderBounds = new Rectangle(0, 0, Math.Max(1, width - 1), Math.Max(1, height - 1));
        ThemePainter.DrawRounded(g, borderBounds, radius, Theme.BorderStrong, 1.25f);
    }

    public static void DrawMenuRow(
        Graphics g,
        Rectangle bounds,
        TrayMenuRow row,
        Font baseFont,
        bool highlighted,
        bool pressed,
        float scale)
    {
        int S(int px) => (int)Math.Round(px * scale);

        if (row.Kind == TrayRowKind.Separator)
        {
            var y = bounds.Y + bounds.Height / 2;
            var inset = S(6);
            using var pen = new Pen(Theme.Border, 1f);
            g.DrawLine(pen, bounds.X + inset, y, Math.Max(bounds.X + inset, bounds.Right - inset), y);
            return;
        }

        const TextFormatFlags flags =
            TextFormatFlags.NoPadding
            | TextFormatFlags.SingleLine
            | TextFormatFlags.VerticalCenter
            | TextFormatFlags.EndEllipsis
            | TextFormatFlags.PreserveGraphicsClipping;

        if (row.Kind == TrayRowKind.EmptyHint)
        {
            using var hintFont = new Font(baseFont.FontFamily, 8.75f, FontStyle.Italic, GraphicsUnit.Point);
            TextRenderer.DrawText(
                g,
                row.Text,
                hintFont,
                new Rectangle(bounds.X + S(10), bounds.Y, Math.Max(0, bounds.Width - S(20)), bounds.Height),
                Theme.TextMuted,
                flags);
            return;
        }

        if (row.Enabled && (highlighted || pressed))
        {
            ThemePainter.FillRounded(g, bounds, S(7), pressed ? Theme.Pressed : Theme.Hover);
        }

        var iconSize = S(14);
        var iconX = bounds.X + S(9);
        if (row.Icon != IconKind.None)
        {
            var iconRect = new Rectangle(iconX, bounds.Y + (bounds.Height - iconSize) / 2, iconSize, iconSize);
            var iconColor = row.Danger ? Theme.DangerHover
                : row.HeartAccent ? Theme.DonateHeart
                : (highlighted && row.Enabled) ? Theme.Accent
                : row.Enabled ? Theme.TextMuted
                : Color.FromArgb(128, Theme.TextMuted);
            Icons.Draw(g, row.Icon, iconRect, iconColor, 1.45f);
        }

        var textX = row.Icon != IconKind.None ? iconX + iconSize + S(9) : bounds.X + S(10);
        var rightReserve = row.Flyout is not null ? S(22) : S(8);
        var textRect = new Rectangle(textX, bounds.Y, Math.Max(0, bounds.Right - textX - rightReserve), bounds.Height);
        var textColor = row.Enabled ? Theme.Text : Theme.TextMuted;
        TextRenderer.DrawText(g, row.Text, baseFont, textRect, textColor, flags);

        if (row.Flyout is not null)
        {
            var chevSize = S(10);
            var chevRect = new Rectangle(
                bounds.Right - S(8) - chevSize,
                bounds.Y + (bounds.Height - chevSize) / 2,
                chevSize,
                chevSize);
            Icons.Draw(g, IconKind.ChevronRight, chevRect, highlighted ? Theme.Accent : Theme.TextMuted, 1.5f);
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom, int widthEllipse, int heightEllipse);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(IntPtr hObject);
}
