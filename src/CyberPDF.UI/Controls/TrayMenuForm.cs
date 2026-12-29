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
    Section,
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

    /// <summary>Uppercase, non-interactive group caption.</summary>
    public static TrayMenuRow Section(string text)
        => new(TrayRowKind.Section, text, enabled: false);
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
        Action? onFooterClick = null,
        bool autoSizeWidth = false)
    {
        Id = id;
        Width = width;
        Rows = rows ?? [];
        SuiteApps = suiteApps ?? [];
        ShowSuiteBrandHeader = showSuiteBrandHeader;
        OnBrandClick = onBrandClick;
        FooterButtonText = footerButtonText;
        OnFooterClick = onFooterClick;
        AutoSizeWidth = autoSizeWidth;
    }

    public string Id { get; }
    public int Width { get; }
    public IReadOnlyList<TrayMenuRow> Rows { get; }
    public IReadOnlyList<TraySuiteEntry> SuiteApps { get; }
    public bool ShowSuiteBrandHeader { get; }
    public Action? OnBrandClick { get; }
    public string? FooterButtonText { get; }
    public Action? OnFooterClick { get; }
    public bool AutoSizeWidth { get; }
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
    private const int HoverOpenDelayMs = 35;
    private const int HoverSwitchDelayMs = 15;
    private const int HoverCloseDelayMs = 160;

    private readonly TrayMenuModel _model;
    private float _scale;
    private Font _rowFont = null!;
    private readonly ThemedToolTip _toolTip = new();
    private readonly System.Windows.Forms.Timer _hoverOpenTimer = new() { Interval = HoverOpenDelayMs };
    private readonly System.Windows.Forms.Timer _hoverCloseTimer = new() { Interval = HoverCloseDelayMs };
    private readonly List<RowSlot> _rowSlots = [];
    private readonly Dictionary<string, TrayFlyoutForm> _flyoutCache = new(StringComparer.Ordinal);

    private Rectangle _headerHitRect;
    private Rectangle _headerBrandBounds;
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

        ApplyScale(ResolveScaleFactor());
        ApplyTheme();
    }

    internal TrayFlyoutForm? ActiveFlyoutForTest => _activeFlyout;
    internal Rectangle HeaderBrandBoundsForTest => _headerBrandBounds;
    internal static int HoverOpenDelayMsForTest => HoverOpenDelayMs;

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
        var targetScale = TrayMenuChrome.ResolveMonitorScale(cursorScreen, ResolveScaleFactor());
        if (Math.Abs(targetScale - _scale) > 0.001f)
        {
            ApplyScale(targetScale);
        }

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
        foreach (var flyout in _flyoutCache.Values)
        {
            if (!flyout.IsDisposed)
            {
                flyout.ApplyTheme();
            }
        }
        Invalidate();
    }

    internal void OpenFlyoutForTest(string flyoutId)
    {
        for (var i = 0; i < _rowSlots.Count; i++)
        {
            if (_rowSlots[i].Row.Flyout?.Id == flyoutId)
            {
                OpenFlyoutForRow(i, instant: true);
                return;
            }
        }
    }

    /// <summary>Captures the open flyout for the --tray-menu visual QA probe.</summary>
    internal void CaptureFlyoutForProbe(string flyoutId, string path)
    {
        OpenFlyoutForTest(flyoutId);
        var flyout = _activeFlyout;
        if (flyout is null || !flyout.Visible)
        {
            return;
        }
        using var bitmap = new Bitmap(Math.Max(1, flyout.Width), Math.Max(1, flyout.Height), System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        flyout.DrawToBitmap(bitmap, new Rectangle(0, 0, flyout.Width, flyout.Height));
        var dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }
        bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
        Console.WriteLine($"saved {Path.GetFullPath(path)} ({bitmap.Width}x{bitmap.Height})");
        CloseFlyout();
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
        DisposeFlyoutCache();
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

    internal bool IsTooltipVisibleForTest => _toolTip.IsVisibleForTest;

    internal IntPtr TooltipHandleForTest => _toolTip.WindowHandleForTest;

    internal bool SuppressExternalDeactivateForTest { get; set; }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        TrayMenuChrome.ApplyWindowRounding(this, S(14));
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (IsHandleCreated)
        {
            TrayMenuChrome.ApplyWindowRounding(this, S(14));
        }
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        if (e.DeviceDpiNew > 0)
        {
            ApplyScale(e.DeviceDpiNew / 96f);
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
                _hoverOpenTimer.Interval = _activeFlyout is { Visible: true } ? HoverSwitchDelayMs : HoverOpenDelayMs;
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
            if (_activeFlyout is { Visible: true } && _activeFlyout.HandleKeyDown(e.KeyCode))
            {
                e.Handled = true;
                return;
            }
            MoveSelection(e.KeyCode == Keys.Down ? 1 : -1);
            e.Handled = true;
            return;
        }

        if (e.KeyCode == Keys.Apps)
        {
            if (_hoveredRowIndex >= 0 && _hoveredRowIndex < _rowSlots.Count && _rowSlots[_hoveredRowIndex].Row.Flyout is not null)
            {
                OpenFlyoutForRow(_hoveredRowIndex);
                e.Handled = true;
                return;
            }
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

        if (e.KeyCode is Keys.Enter or Keys.Space)
        {
            if (_activeFlyout is { Visible: true } && _activeFlyout.HandleKeyDown(e.KeyCode))
            {
                e.Handled = true;
                return;
            }
            if (_hoveredRowIndex >= 0 && _hoveredRowIndex < _rowSlots.Count)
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
        }

        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        ThemePainter.PrepareHighQuality(g);
        var radius = S(14);
        TrayMenuChrome.DrawCardFrame(g, Width, Height, radius);

        // 1. Header: left-aligned [Icon Tile] CyberPDF [vX.Y.Z badge]   [x]
        if (_headerHovered)
        {
            ThemePainter.FillRounded(g, _headerHitRect, S(8), Theme.TrayRowHover);
        }

        const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;
        var tileSize = S(28);
        var isCyberName = _model.AppName.StartsWith("Cyber", StringComparison.Ordinal) && _model.AppName.Length > 5;
        var hasVersion = !string.IsNullOrEmpty(_model.Version);

        using var fallbackNameFont = isCyberName ? null : new Font("Segoe UI", 14f * _scale, FontStyle.Bold, GraphicsUnit.Pixel);
        var nameW = isCyberName
            ? BrandIconPainter.MeasureWordmark(g, 14.5f * _scale, GraphicsUnit.Pixel, "Cyber", _model.AppName[5..]).Width
            : TextRenderer.MeasureText(g, _model.AppName, fallbackNameFont!, Size.Empty, flags).Width;

        using var verFont = hasVersion ? new Font("Segoe UI Semibold", 10.5f * _scale, FontStyle.Regular, GraphicsUnit.Pixel) : null;
        var verText = hasVersion ? $"v{_model.Version}" : string.Empty;
        var badgeW = hasVersion
            ? Math.Max(S(26), TextRenderer.MeasureText(g, verText, verFont!, Size.Empty, flags).Width + S(12))
            : 0;
#if DEBUG
        using var devFont = new Font("Segoe UI Semibold", 9.5f * _scale, FontStyle.Bold, GraphicsUnit.Pixel);
        var devW = hasVersion
            ? Math.Max(S(24), TextRenderer.MeasureText(g, "Dev", devFont, Size.Empty, flags).Width + S(10))
            : 0;
        var devGap = S(6);
#else
        var devW = 0;
        var devGap = 0;
#endif

        var tileGap = S(9);
        var badgeGap = S(8);
        var startX = _headerHitRect.X + S(2);
        var maxRight = _closeHitRect.Left - S(6);
        var fullGroupW = tileSize + tileGap + nameW + (hasVersion ? badgeGap + badgeW + (devW > 0 ? devGap + devW : 0) : 0);
        var showBadge = hasVersion && (startX + fullGroupW <= maxRight);
        var groupW = showBadge ? fullGroupW : tileSize + tileGap + nameW;
        _headerBrandBounds = new Rectangle(startX, _headerHitRect.Y, groupW, _headerHitRect.Height);

        var tileRect = new Rectangle(
            startX,
            _headerHitRect.Y + (_headerHitRect.Height - tileSize) / 2,
            tileSize,
            tileSize);
        ThemePainter.FillRounded(g, tileRect, S(8), Theme.SurfaceAlt);
        ThemePainter.DrawRounded(g, tileRect, S(8), Theme.Border, 1f);
        var imgPad = S(4);
        BrandIconPainter.Draw(g, new Rectangle(tileRect.X + imgPad, tileRect.Y + imgPad, tileSize - imgPad * 2, tileSize - imgPad * 2));

        var textX = tileRect.Right + tileGap;
        if (isCyberName)
        {
            var headerSurface = _headerHovered ? Theme.TrayRowHover : Theme.TrayCardTop;
            BrandIconPainter.DrawWordmark(
                g,
                textX,
                _headerHitRect.Y,
                _headerHitRect.Height,
                14.5f * _scale,
                GraphicsUnit.Pixel,
                headerSurface,
                "Cyber",
                _model.AppName[5..]);
        }
        else
        {
            TextRenderer.DrawText(
                g,
                _model.AppName,
                fallbackNameFont!,
                new Rectangle(textX, _headerHitRect.Y, nameW, _headerHitRect.Height),
                Theme.Text,
                flags);
        }

        if (showBadge)
        {
            var badge = new Rectangle(
                textX + nameW + badgeGap,
                _headerHitRect.Y + (_headerHitRect.Height - S(18)) / 2,
                badgeW,
                S(18));
            if (badge.Right <= _closeHitRect.Left - S(4))
            {
                ThemePainter.FillRounded(g, badge, S(5), Theme.TrayVersionPillFill);
                ThemePainter.DrawRounded(g, badge, S(5), Theme.TrayVersionPillBorder, 1f);
                TextRenderer.DrawText(g, verText, verFont!, badge, Theme.TrayVersionPillText, flags | TextFormatFlags.HorizontalCenter);
            }
#if DEBUG
            if (devW > 0)
            {
                var devBadge = new Rectangle(
                    badge.Right + devGap,
                    _headerHitRect.Y + (_headerHitRect.Height - S(18)) / 2,
                    devW,
                    S(18));
                if (devBadge.Right <= _closeHitRect.Left - S(4))
                {
                    var devTextColor = Theme.IsDark
                        ? Color.FromArgb(255, 183, 77)
                        : Color.FromArgb(180, 83, 9);
                    var devBorderColor = Theme.IsDark
                        ? Color.FromArgb(102, 255, 183, 77)
                        : Color.FromArgb(90, 180, 83, 9);
                    ThemePainter.FillRounded(g, devBadge, S(5), Theme.TrayVersionPillFill);
                    ThemePainter.DrawRounded(g, devBadge, S(5), devBorderColor, 1f);
                    TextRenderer.DrawText(g, "Dev", devFont, devBadge, devTextColor, flags | TextFormatFlags.HorizontalCenter);
                }
            }
#endif
        }

        if (_closeHovered)
        {
            ThemePainter.FillRounded(g, _closeHitRect, S(7), Theme.TrayRowHover);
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
        ThemePainter.FillRounded(g, _statusCardRect, S(9), Theme.SurfaceAlt);
        ThemePainter.DrawRounded(g, _statusCardRect, S(9), Theme.Border, 1f);
        var dotSize = S(7);
        var dotRect = new Rectangle(
            _statusCardRect.X + S(12),
            _statusCardRect.Y + (_statusCardRect.Height - dotSize) / 2,
            dotSize,
            dotSize);
        if (_model.StatusActive)
        {
            var haloSize = S(13);
            var haloRect = new Rectangle(
                dotRect.X - (haloSize - dotSize) / 2,
                dotRect.Y - (haloSize - dotSize) / 2,
                haloSize,
                haloSize);
            using var haloBrush = new SolidBrush(Theme.TrayStatusGlow);
            g.FillEllipse(haloBrush, haloRect);
        }
        var dotColor = _model.StatusActive ? Theme.StatusSuccess : Theme.TextMuted;
        using (var dotBrush = new SolidBrush(dotColor))
        {
            g.FillEllipse(dotBrush, dotRect);
        }

        using var statusFont = new Font("Segoe UI Semibold", 11.5f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
        var statusTextX = dotRect.Right + S(9);
        TextRenderer.DrawText(
            g,
            _model.StatusText,
            statusFont,
            new Rectangle(statusTextX, _statusCardRect.Y, Math.Max(0, _statusCardRect.Right - statusTextX - S(12)), _statusCardRect.Height),
            _model.StatusActive ? Theme.Text : Theme.TextMuted,
            flags | TextFormatFlags.EndEllipsis);

        // 3. Action rows & separators
        for (var i = 0; i < _rowSlots.Count; i++)
        {
            var slot = _rowSlots[i];
            var highlighted = i == _hoveredRowIndex || i == _activeFlyoutRowIndex;
            var pressed = i == _pressedRowIndex;
            TrayMenuChrome.DrawMenuRow(g, slot.Bounds, slot.Row, _rowFont, highlighted, pressed, _scale, _opensLeft);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _hoverOpenTimer.Dispose();
            _hoverCloseTimer.Dispose();
            CloseFlyout();
            DisposeFlyoutCache();
            _toolTip.Dispose();
            _rowFont?.Dispose();
        }
        base.Dispose(disposing);
    }

    private void ApplyScale(float newScale)
    {
        _scale = newScale > 0f ? newScale : 1f;
        var oldFont = _rowFont;
        _rowFont = new Font("Segoe UI Semibold", 12.5f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
        oldFont?.Dispose();
        BuildLayout();
        Invalidate();
    }

    private void BuildLayout()
    {
        _rowSlots.Clear();
        var padX = S(TrayMenuMetrics.CardPadding);
        var width = S(TrayMenuMetrics.CardWidth);
        var innerW = width - padX * 2;
        var y = S(8);

        var headerH = S(TrayMenuMetrics.HeaderRowHeight);
        var closeSize = S(24);
        _closeHitRect = new Rectangle(width - S(10) - closeSize, y + (headerH - closeSize) / 2, closeSize, closeSize);
        _headerHitRect = new Rectangle(padX, y, _closeHitRect.Left - S(6) - padX, headerH);
        y += headerH + S(6);

        var statusH = S(TrayMenuMetrics.StatusRowHeight);
        _statusCardRect = new Rectangle(padX + S(2), y, innerW - S(4), statusH);
        y += statusH + S(7);

        var actionH = S(TrayMenuMetrics.CommandRowHeight);
        var emptyH = S(28);
        var sectionH = S(TrayMenuMetrics.SectionRowHeight);
        var sepH = S(TrayMenuMetrics.SeparatorHeight);

        foreach (var row in _model.Rows)
        {
            var rowH = row.Kind switch
            {
                TrayRowKind.Separator => sepH,
                TrayRowKind.EmptyHint => emptyH,
                TrayRowKind.Section => sectionH,
                _ => actionH,
            };
            _rowSlots.Add(new RowSlot(row, new Rectangle(padX, y, innerW, rowH)));
            y += rowH;
        }

        ClientSize = new Size(width, y + S(10));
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

    private void OpenFlyoutForRow(int rowIndex, bool instant = false)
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

        var hadOpenFlyout = _activeFlyout is { Visible: true };
        CloseFlyout();

        var area = Screen.FromControl(this).WorkingArea;
        if (!_flyoutCache.TryGetValue(flyoutModel.Id, out var flyout) || flyout.IsDisposed)
        {
            flyout = new TrayFlyoutForm(this, flyoutModel, _scale, area);
            _flyoutCache[flyoutModel.Id] = flyout;
        }
        else
        {
            flyout.SyncScale(_scale, area);
        }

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
        _activeFlyout = flyout;
        _activeFlyoutRowIndex = rowIndex;
        flyout.PresentAt(fx, fy, opensLeft, animate: !instant && !hadOpenFlyout);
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
            old.HideImmediate();
        }
        if (!IsDisposed)
        {
            Invalidate();
        }
    }

    private void DisposeFlyoutCache()
    {
        foreach (var flyout in _flyoutCache.Values)
        {
            if (!flyout.IsDisposed)
            {
                flyout.Close();
                flyout.Dispose();
            }
        }
        _flyoutCache.Clear();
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
        if (SuppressExternalDeactivateForTest && active is null)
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
    private const int AnimIntervalMs = 15;
    private const int AnimTotalFrames = 5;

    private readonly TrayMenuForm _ownerMenu;
    private readonly TrayFlyoutModel _model;
    private float _scale;
    private Font _rowFont = null!;
    private Rectangle _workArea;
    private readonly ThemedToolTip _toolTip = new();
    private readonly System.Windows.Forms.Timer _animTimer = new() { Interval = AnimIntervalMs };
    private readonly List<FlyoutSlot> _slots = [];
    private readonly Image?[] _suiteIcons;
    private readonly Image? _suiteBrandLogo;

    private int _animFrame;
    private int _animStartX;
    private int _animTargetX;
    private int _animTargetY;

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

    public TrayFlyoutForm(TrayMenuForm ownerMenu, TrayFlyoutModel model, float scale, Rectangle workArea)
    {
        _ownerMenu = ownerMenu;
        _model = model;
        _scale = scale;
        _workArea = workArea;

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

        _suiteIcons = new Image?[_model.SuiteApps.Count];
        for (var i = 0; i < _model.SuiteApps.Count; i++)
        {
            _suiteIcons[i] = TrayMenuChrome.LoadEmbeddedImage($"Assets.Suite.{_model.SuiteApps[i].Slug}.png");
        }

        _suiteBrandLogo = TrayMenuChrome.LoadEmbeddedImage("Assets.cybergems-logo.png");
        _animTimer.Tick += (_, _) => AdvanceEntranceAnimation();

        ApplyScale(_scale);
        ApplyTheme();
    }

    internal IReadOnlyList<TrayMenuRow> RowsForTest => _model.Rows;
    internal Rectangle ScrollThumbRectForTest => _scrollThumbRect;
    internal Font RowFontForTest => _rowFont;
    internal float ScaleForTest => _scale;
    internal int HoveredSlotForTest => _hoveredSlot;

    internal void SyncScale(float scale, Rectangle workArea)
    {
        _workArea = workArea;
        if (Math.Abs(scale - _scale) > 0.001f)
        {
            ApplyScale(scale);
        }
    }

    internal void PresentAt(int targetX, int targetY, bool opensLeft, bool animate)
    {
        _animTimer.Stop();
        _animTargetX = targetX;
        _animTargetY = targetY;

        if (!animate || !SystemInformation.IsMenuAnimationEnabled)
        {
            Opacity = 1.0;
            Location = new Point(targetX, targetY);
            if (!Visible)
            {
                Show(_ownerMenu);
            }
            Invalidate();
            return;
        }

        _animFrame = 0;
        _animStartX = targetX + (opensLeft ? S(4) : -S(4));
        Opacity = 0.40;
        Location = new Point(_animStartX, targetY);
        if (!Visible)
        {
            Show(_ownerMenu);
        }
        Invalidate();
        _animTimer.Start();
    }

    internal void HideImmediate()
    {
        _animTimer.Stop();
        _hoveredSlot = -1;
        _pressedSlot = -1;
        _brandHovered = false;
        _footerHovered = false;
        _scrollHovered = false;
        _toolTip.Dismiss();
        if (Visible)
        {
            Hide();
        }
        Opacity = 1.0;
    }

    internal bool HandleKeyDown(Keys keyCode)
    {
        if (keyCode is Keys.Down or Keys.Up)
        {
            if (_slots.Count == 0)
            {
                return false;
            }
            var delta = keyCode == Keys.Down ? 1 : -1;
            var start = _hoveredSlot;
            for (var step = 1; step <= _slots.Count; step++)
            {
                var idx = ((start + step * delta) % _slots.Count + _slots.Count) % _slots.Count;
                if (IsSlotInteractive(idx))
                {
                    _hoveredSlot = idx;
                    EnsureSlotVisible(idx);
                    Invalidate();
                    return true;
                }
            }
            return false;
        }

        if (keyCode is Keys.Enter or Keys.Space && _hoveredSlot >= 0 && _hoveredSlot < _slots.Count && IsSlotInteractive(_hoveredSlot))
        {
            var slot = _slots[_hoveredSlot];
            if (slot.SuiteEntry is { } entry)
            {
                var url = entry.Url;
                _ownerMenu.DismissAll();
                OpenUrlSafely(url);
                return true;
            }
            if (slot.Row?.OnClick is { } click)
            {
                _ownerMenu.DismissAll();
                click();
                return true;
            }
        }

        return false;
    }

    private void AdvanceEntranceAnimation()
    {
        if (IsDisposed || !Visible)
        {
            _animTimer.Stop();
            return;
        }

        _animFrame++;
        var t = Math.Clamp(_animFrame / (double)AnimTotalFrames, 0.0, 1.0);
        var eased = 1.0 - Math.Pow(1.0 - t, 3.0);
        Opacity = 0.40 + 0.60 * eased;
        var currentX = (int)Math.Round(_animStartX + (_animTargetX - _animStartX) * eased);
        Location = new Point(currentX, _animTargetY);
        if (_animFrame >= AnimTotalFrames)
        {
            _animTimer.Stop();
            Opacity = 1.0;
            Location = new Point(_animTargetX, _animTargetY);
        }
    }

    private void EnsureSlotVisible(int idx)
    {
        if (_maxScroll <= 0 || idx < 0 || idx >= _slots.Count)
        {
            return;
        }
        var bounds = _slots[idx].Bounds;
        var viewTop = _listViewport.Top + _scrollOffset;
        var viewBottom = _listViewport.Bottom + _scrollOffset;
        if (bounds.Top < viewTop)
        {
            _scrollOffset = Math.Clamp(bounds.Top - _listViewport.Top, 0, _maxScroll);
            UpdateScrollThumbRect();
        }
        else if (bounds.Bottom > viewBottom)
        {
            _scrollOffset = Math.Clamp(bounds.Bottom - _listViewport.Bottom, 0, _maxScroll);
            UpdateScrollThumbRect();
        }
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
        TrayMenuChrome.ApplyWindowRounding(this, S(14));
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (IsHandleCreated)
        {
            TrayMenuChrome.ApplyWindowRounding(this, S(14));
        }
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        if (e.DeviceDpiNew > 0)
        {
            ApplyScale(e.DeviceDpiNew / 96f);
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
        TrayMenuChrome.DrawCardFrame(g, Width, Height, S(14));

        // Suite flyout keeps ONLY the right-aligned CyberGems brand button (no left title).
        if (_model.ShowSuiteBrandHeader && !_brandHitRect.IsEmpty)
        {
            if (_brandHovered)
            {
                ThemePainter.FillRounded(g, _brandHitRect, S(6), Theme.TrayRowHover);
            }
            var gemSize = S(16);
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

            using var brandFont = new Font("Segoe UI Semibold", 12f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
            var labelX = gemRect.Right + S(6);
            TextRenderer.DrawText(
                g,
                "CyberGems",
                brandFont,
                new Rectangle(labelX, _brandHitRect.Y, Math.Max(0, _brandHitRect.Right - labelX - S(4)), _brandHitRect.Height),
                _brandHovered ? Theme.Text : Theme.TextMuted,
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);

            TrayMenuChrome.DrawGradientDivider(g, _brandDividerRect.Left, _brandDividerRect.Right, _brandDividerRect.Top);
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
                TrayMenuChrome.DrawMenuRow(g, shifted, row, _rowFont, highlighted, pressed, _scale, noEllipsis: _model.AutoSizeWidth);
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
            TrayMenuChrome.DrawGradientDivider(g, _footerDividerRect.Left, _footerDividerRect.Right, _footerDividerRect.Top);
            var fill = _footerHovered ? Theme.TrayFooterPillHover : Theme.TrayFooterPillFill;
            var border = _footerHovered ? Theme.Accent : Theme.TrayFooterPillBorder;
            ThemePainter.FillRounded(g, _footerHitRect, S(8), fill);
            ThemePainter.DrawRounded(g, _footerHitRect, S(8), border, 1f);

            using var btnFont = new Font("Segoe UI Semibold", 11.5f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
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
            _animTimer.Dispose();
            _toolTip.Dispose();
            _rowFont?.Dispose();
        }
        base.Dispose(disposing);
    }

    private void ApplyScale(float newScale)
    {
        _scale = newScale > 0f ? newScale : 1f;
        var oldFont = _rowFont;
        _rowFont = new Font("Segoe UI", 12f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
        oldFont?.Dispose();
        BuildLayout();
        Invalidate();
    }

    private void BuildLayout()
    {
        _slots.Clear();
        var padX = S(TrayMenuMetrics.CardPadding);
        var width = S(_model.Width);
        if (_model.AutoSizeWidth && _model.SuiteApps.Count == 0 && _model.Rows.Count > 0)
        {
            // A Help row must never be clipped: grow the card to the longest
            // localized label at the owner monitor's DPI, without calling
            // Screen.FromControl(this) before the handle exists (which would
            // trigger early HWND creation and let WinForms rescale ClientSize
            // independently of the precomputed row bounds). Because _rowFont
            // uses GraphicsUnit.Pixel, GDI measures exact pixel width regardless
            // of the HDC DPI.
            var longestPx = _model.Rows
                .Where(row => row.Kind == TrayRowKind.Action)
                .Select(row => TextRenderer.MeasureText(
                    row.Text,
                    _rowFont,
                    Size.Empty,
                    TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width)
                .DefaultIfEmpty(0)
                .Max();
            var neededPx = padX * 2 + S(TrayMenuMetrics.CommandTextX) + longestPx + S(TrayMenuMetrics.CommandReserve) + S(8);
            var minWidthPx = S(_model.Width);
            var maxWidthPx = Math.Max(minWidthPx, _workArea.Width - S(16));
            width = Math.Clamp(Math.Max(minWidthPx, neededPx), minWidthPx, maxWidthPx);
        }
        var innerW = width - padX * 2;
        var y = S(6);

        if (_model.ShowSuiteBrandHeader)
        {
            y = S(7);
            using (var brandFont = new Font("Segoe UI Semibold", 12f * _scale, FontStyle.Regular, GraphicsUnit.Pixel))
            {
                var labelW = TextRenderer.MeasureText(
                    "CyberGems",
                    brandFont,
                    Size.Empty,
                    TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
                var gemSize = S(16);
                var pillW = S(6) + gemSize + S(6) + labelW + S(8);
                var pillH = S(26);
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
            var rowH = S(40);
            var contentH = _model.SuiteApps.Count * rowH;
            var maxViewportH = rowH * 7;
            var viewportH = Math.Min(contentH, maxViewportH);
            _maxScroll = Math.Max(0, contentH - viewportH);
            var rowRightInset = _maxScroll > 0 ? S(12) : 0;

            for (var i = 0; i < _model.SuiteApps.Count; i++)
            {
                _slots.Add(new FlyoutSlot(null, _model.SuiteApps[i], i, new Rectangle(itemX, y, itemW - rowRightInset, rowH)));
                y += rowH;
            }
            _listViewport = new Rectangle(0, listTop, width, viewportH);
            y = listTop + viewportH;
        }
        else
        {
            var actionH = S(TrayMenuMetrics.FlyoutRowHeight);
            var emptyH = S(28);
            var sectionH = S(TrayMenuMetrics.SectionRowHeight);
            var sepH = S(TrayMenuMetrics.SeparatorHeight);
            foreach (var row in _model.Rows)
            {
                var rowH = row.Kind switch
                {
                    TrayRowKind.Separator => sepH,
                    TrayRowKind.EmptyHint => emptyH,
                    TrayRowKind.Section => sectionH,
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
        UpdateScrollThumbRect();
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
        _scrollThumbRect = new Rectangle(ClientSize.Width - S(9), thumbY, S(4), thumbH);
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
            var pill = new Rectangle(bounds.X, bounds.Y + S(1), bounds.Width, Math.Max(1, bounds.Height - S(2)));
            ThemePainter.FillRounded(g, pill, S(8), pressed ? Theme.TrayRowPressed : Theme.TrayRowHover);
        }

        var iconSize = S(20);
        var iconRect = new Rectangle(bounds.X + S(10), bounds.Y + (bounds.Height - iconSize) / 2, iconSize, iconSize);
        if (Theme.TraySuiteIconGlow.A > 0)
        {
            var glowRect = Rectangle.Inflate(iconRect, S(3), S(3));
            ThemePainter.FillRounded(g, glowRect, S(6), Theme.TraySuiteIconGlow);
        }
        if (icon is not null)
        {
            g.DrawImage(icon, iconRect);
        }
        else
        {
            Icons.Draw(g, IconKind.Gem, iconRect, highlighted ? Theme.Accent : Theme.TextMuted, 1.4f);
        }

        var textX = iconRect.Right + S(10);
        var textW = Math.Max(0, bounds.Right - textX - S(8));
        using var nameFont = new Font("Segoe UI Semibold", 12f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
        using var descFont = new Font("Segoe UI", 10.5f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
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
            new Rectangle(textX, bounds.Y + S(21), textW, S(14)),
            Theme.TextMuted,
            flags);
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
    private const int DwmWindowBorderColor = 34;
    private const int DwmRound = 2;

    private static readonly Dictionary<string, Image?> ImageCache = new(StringComparer.OrdinalIgnoreCase);

    public static Image? LoadEmbeddedImage(string suffix)
    {
        lock (ImageCache)
        {
            if (ImageCache.TryGetValue(suffix, out var cached))
            {
                return cached;
            }
            Image? loaded = null;
            try
            {
                var assembly = Assembly.GetExecutingAssembly();
                var name = assembly.GetManifestResourceNames()
                    .FirstOrDefault(n => n.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));
                if (name is not null)
                {
                    // GDI+ reads the stream for the whole lifetime of the image, so the
                    // manifest stream is handed over as-is: copying it into a
                    // disposable MemoryStream disposed the bytes under the image.
                    var stream = assembly.GetManifestResourceStream(name);
                    if (stream is not null)
                    {
                        loaded = Image.FromStream(stream);
                    }
                }
            }
            catch
            {
                loaded = null;
            }
            ImageCache[suffix] = loaded;
            return loaded;
        }
    }

    public static bool ApplyWindowRounding(Control window, int radiusPx, Color? borderColor = null)
    {
        if (window.IsDisposed || !window.IsHandleCreated || window.Width <= 0 || window.Height <= 0)
        {
            return false;
        }

        var pref = DwmRound;
        if (DwmSetWindowAttribute(window.Handle, DwmWindowCornerPreference, ref pref, sizeof(int)) == 0)
        {
            if (borderColor is { } color)
            {
                var colorRef = color.R | (color.G << 8) | (color.B << 16);
                _ = DwmSetWindowAttribute(window.Handle, DwmWindowBorderColor, ref colorRef, sizeof(int));
            }
            return true;
        }

        // Fall back to a rounded window region on Windows 10.
        var hRgn = CreateRoundRectRgn(0, 0, window.Width + 1, window.Height + 1, radiusPx * 2, radiusPx * 2);
        if (hRgn != IntPtr.Zero)
        {
            var previous = window.Region;
            window.Region = Region.FromHrgn(hRgn);
            DeleteObject(hRgn);
            previous?.Dispose();
        }
        return false;
    }

    public static void DrawCardFrame(Graphics g, int width, int height, int radius)
    {
        var bounds = new Rectangle(0, 0, Math.Max(1, width - 1), Math.Max(1, height - 1));
        using var path = ThemePainter.RoundedRect(bounds, radius);

        using (var bgBrush = new LinearGradientBrush(bounds, Theme.TrayCardTop, Theme.TraySurface, LinearGradientMode.Vertical))
        {
            g.FillPath(bgBrush, path);
        }

        var state = g.Save();
        g.SetClip(path, CombineMode.Intersect);
        if (Theme.TrayAmbientGlow.A > 0)
        {
            var glowRect = new Rectangle(-width / 5, -height / 4, Math.Max(2, width * 7 / 5), Math.Max(2, height / 2));
            using var glowPath = new GraphicsPath();
            glowPath.AddEllipse(glowRect);
            using var glowBrush = new PathGradientBrush(glowPath)
            {
                CenterColor = Theme.TrayAmbientGlow,
                SurroundColors = [Color.Transparent],
            };
            g.FillPath(glowBrush, glowPath);
        }

        if (width > radius * 2 + 2)
        {
            using var specPen = new Pen(Theme.TrayTopSpecularity, 1f);
            g.DrawLine(specPen, radius, 1, width - radius, 1);
        }
        g.Restore(state);

        using var borderPen = new Pen(Theme.TrayCardBorder, 1.25f);
        g.DrawPath(borderPen, path);
    }

    public static void DrawGradientDivider(Graphics g, int left, int right, int y)
    {
        var span = right - left;
        if (span <= 2)
        {
            return;
        }
        using var brush = new LinearGradientBrush(
            new Point(left, y),
            new Point(right, y),
            Color.Transparent,
            Color.Transparent);
        brush.InterpolationColors = new ColorBlend
        {
            Colors = [Color.Transparent, Theme.Border, Theme.Border, Color.Transparent],
            Positions = [0f, 0.15f, 0.85f, 1f],
        };
        using var pen = new Pen(brush, 1f);
        g.DrawLine(pen, left, y, right, y);
    }

    public static void DrawMenuRow(
        Graphics g,
        Rectangle bounds,
        TrayMenuRow row,
        Font baseFont,
        bool highlighted,
        bool pressed,
        float scale,
        bool opensLeft = true,
        bool noEllipsis = false)
    {
        int S(int px) => (int)Math.Round(px * scale);

        if (row.Kind == TrayRowKind.Separator)
        {
            var y = bounds.Y + bounds.Height / 2;
            var inset = S(12);
            DrawGradientDivider(g, bounds.X + inset, bounds.Right - inset, y);
            return;
        }

        var flags =
            TextFormatFlags.NoPadding
            | TextFormatFlags.SingleLine
            | TextFormatFlags.VerticalCenter
            | TextFormatFlags.PreserveGraphicsClipping;
        if (!noEllipsis)
        {
            flags |= TextFormatFlags.EndEllipsis;
        }

        if (row.Kind == TrayRowKind.Section)
        {
            using var sectionFont = new Font(baseFont.FontFamily, 10f * scale, FontStyle.Bold, GraphicsUnit.Pixel);
            var textXSection = bounds.X + S(TrayMenuMetrics.IconInset);
            TextRenderer.DrawText(
                g,
                TrayMenuText.SectionLabel(row.Text),
                sectionFont,
                new Rectangle(textXSection, bounds.Y + S(4), Math.Max(0, bounds.Right - textXSection - S(4)), Math.Max(1, bounds.Height - S(4))),
                Theme.TextMuted,
                flags);
            return;
        }

        if (row.Kind == TrayRowKind.EmptyHint)
        {
            using var hintFont = new Font(baseFont.FontFamily, 11.5f * scale, FontStyle.Italic, GraphicsUnit.Pixel);
            var textXHint = bounds.X + S(TrayMenuMetrics.IconInset);
            TextRenderer.DrawText(
                g,
                row.Text,
                hintFont,
                new Rectangle(textXHint, bounds.Y, Math.Max(0, bounds.Right - textXHint - S(10)), bounds.Height),
                Theme.TextMuted,
                flags);
            return;
        }

        if (row.Enabled && (highlighted || pressed))
        {
            var pill = new Rectangle(bounds.X, bounds.Y + S(1), bounds.Width, Math.Max(1, bounds.Height - S(2)));
            var fill = row.Danger
                ? (pressed ? Theme.TrayDangerRowPressed : Theme.TrayDangerRowHover)
                : (pressed ? Theme.TrayRowPressed : Theme.TrayRowHover);
            ThemePainter.FillRounded(g, pill, S(8), fill);
        }

        var slotX = bounds.X + S(TrayMenuMetrics.IconInset);
        var slotW = S(TrayMenuMetrics.IconSlotWidth);
        if (row.Icon != IconKind.None)
        {
            var glyphSize = S(TrayMenuMetrics.IconGlyphSize);
            var iconRect = new Rectangle(
                slotX + (slotW - glyphSize) / 2,
                bounds.Y + (bounds.Height - glyphSize) / 2,
                glyphSize,
                glyphSize);
            var iconColor = row.Danger ? Theme.DangerHover
                : row.HeartAccent ? Theme.DonateHeart
                : (highlighted && row.Enabled) ? Theme.Accent
                : row.Enabled ? Theme.TextMuted
                : Color.FromArgb(128, Theme.TextMuted);
            Icons.Draw(g, row.Icon, iconRect, iconColor, 1.45f);
        }

        var textX = row.Icon != IconKind.None ? bounds.X + S(TrayMenuMetrics.CommandTextX) : slotX;
        var rightReserve = row.Flyout is not null ? S(TrayMenuMetrics.ArrowReserve) : S(TrayMenuMetrics.CommandReserve);
        var textRect = new Rectangle(textX, bounds.Y, Math.Max(0, bounds.Right - textX - rightReserve), bounds.Height);
        var textColor = row.Enabled ? Theme.Text : Theme.TextMuted;
        TextRenderer.DrawText(g, row.Text, baseFont, textRect, textColor, flags);

        if (row.Flyout is not null)
        {
            var chevSize = S(10);
            var nudge = highlighted ? (opensLeft ? -S(1) : S(1)) : 0;
            var chevRect = new Rectangle(
                bounds.Right - S(10) - chevSize + nudge,
                bounds.Y + (bounds.Height - chevSize) / 2,
                chevSize,
                chevSize);
            var chevIcon = opensLeft ? IconKind.ChevronLeft : IconKind.ChevronRight;
            Icons.Draw(g, chevIcon, chevRect, highlighted ? Theme.Accent : Theme.TextMuted, 1.5f);
        }
    }

    private const uint MonitorDefaultToNearest = 2;
    private const int MdtEffectiveDpi = 0;

    public static float ResolveMonitorScale(Point screenPoint, float fallbackScale)
    {
        try
        {
            var monitor = MonitorFromPoint(new NativePoint { X = screenPoint.X, Y = screenPoint.Y }, MonitorDefaultToNearest);
            if (monitor != IntPtr.Zero
                && GetDpiForMonitor(monitor, MdtEffectiveDpi, out var dpiX, out _) == 0
                && dpiX > 0)
            {
                return dpiX / 96f;
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            // Fall back to the form's reported DPI on older Windows builds.
        }
        return fallbackScale > 0f ? fallbackScale : 1f;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(NativePoint pt, uint flags);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom, int widthEllipse, int heightEllipse);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(IntPtr hObject);
}
