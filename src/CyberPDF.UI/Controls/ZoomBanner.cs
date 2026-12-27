using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using CyberPDF.Common.I18n;
using CyberPDF.UI.Theming;

namespace CyberPDF.UI.Controls;

/// <summary>
/// Non-activating, click-through floating HUD window owned by <see cref="MainWindow"/>
/// that reports zoom changes (with a logarithmic meter), rotation angles, and
/// view-mode transitions with Win11 DWM rounding and smooth opacity fade-out.
/// </summary>
public sealed class ZoomBanner : Form
{
    private const int AutoHideMs = 1350;
    private const int FadeIntervalMs = 15;
    private const double FadeStep = 1.0 / 12.0; // ~180 ms total fade-out

    private const int WmMouseActivate = 0x0021;
    private const int MaNoActivate = 3;
    private const int WmNcHitTest = 0x0084;
    private const int HtTransparent = -1;

    private const int WsExNoActivate = 0x08000000;
    private const int WsExToolWindow = 0x00000080;
    private const int WsExTransparent = 0x00000020;

    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpShowWindow = 0x0040;
    private const uint SwpHideWindow = 0x0080;

    private readonly Form? _owner;
    private readonly System.Windows.Forms.Timer _hideTimer;
    private readonly System.Windows.Forms.Timer _fadeTimer;
    private Font _percentFont;
    private Font _badgeFont;
    private float _scale = 1f;
    private float _zoom = ZoomSlider.DefaultZoom;
    private string _primaryText = string.Empty;
    private string? _modeBadge;
    private IconKind _icon = IconKind.ZoomIn;
    private bool _showMeter = true;
    private bool _pinnedForDrag;
    private bool _fadingOut;
    private bool _usesDwmRounding;
    private bool _paintingForCapture;
    private Size _roundedSize;
    private Control? _lastAnchorViewer;
    private int _lastTopOffsetPx;

    public ZoomBanner(Form? owner = null)
    {
        _owner = owner;
        SetStyle(
            ControlStyles.UserPaint
            | ControlStyles.AllPaintingInWmPaint
            | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw,
            true);

        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        MinimizeBox = false;
        MaximizeBox = false;
        DoubleBuffered = true;
        TabStop = false;
        AccessibleRole = AccessibleRole.StatusBar;
        BackColor = Theme.TooltipSurface;

        _percentFont = CreatePercentFont(1f);
        _badgeFont = CreateBadgeFont(1f);

        _hideTimer = new System.Windows.Forms.Timer { Interval = AutoHideMs };
        _hideTimer.Tick += (_, _) =>
        {
            _hideTimer.Stop();
            if (!_pinnedForDrag)
            {
                StartFadeOut();
            }
        };

        _fadeTimer = new System.Windows.Forms.Timer { Interval = FadeIntervalMs };
        _fadeTimer.Tick += (_, _) =>
        {
            if (IsDisposed)
            {
                _fadeTimer.Stop();
                return;
            }
            var next = Opacity - FadeStep;
            if (next <= 0.02)
            {
                _fadeTimer.Stop();
                _fadingOut = false;
                HideNoActivate();
                Opacity = 1.0;
                return;
            }
            Opacity = next;
        };
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= WsExNoActivate | WsExToolWindow | WsExTransparent;
            cp.ClassStyle |= TrayMenuChrome.CsDropShadow;
            if (_owner is { IsDisposed: false, IsHandleCreated: true })
            {
                cp.Parent = _owner.Handle;
            }
            return cp;
        }
    }

    public float ScaleFactor
    {
        get => _scale;
        set
        {
            var clamped = Math.Max(0.5f, value);
            if (Math.Abs(_scale - clamped) <= 0.001f)
            {
                return;
            }
            _scale = clamped;
            RebuildFonts();
            if (IsActuallyVisible)
            {
                UpdateDimensions();
                ApplyAnchorPosition(forceResize: true);
                ApplyRoundingIfNeeded(force: true);
                Invalidate();
            }
        }
    }

    public float Zoom => _zoom;

    public string? ModeBadge => _modeBadge;

    public string DisplayText => _primaryText;

    public bool ShowsMeter => _showMeter;

    public bool IsPinnedForDrag => _pinnedForDrag;

    public bool IsFadingOut => _fadingOut;

    public bool IsActuallyVisible => !IsDisposed && IsHandleCreated && IsWindowVisible(Handle);

    public void ApplyTheme()
    {
        if (IsDisposed)
        {
            return;
        }
        BackColor = Theme.TooltipSurface;
        if (IsHandleCreated && Width > 0 && Height > 0)
        {
            ApplyRoundingIfNeeded(force: true);
        }
        Invalidate();
    }

    public void PositionOver(Control viewer, int topOffsetPx)
    {
        _lastAnchorViewer = viewer;
        _lastTopOffsetPx = topOffsetPx;
        if (IsActuallyVisible)
        {
            ApplyAnchorPosition(forceResize: false);
        }
    }

    public void ShowZoom(float zoom, string? modeBadge = null, IconKind icon = IconKind.ZoomIn, bool holdOpen = false)
    {
        _zoom = Math.Clamp(zoom, ZoomSlider.MinZoom, ZoomSlider.MaxZoom);
        _primaryText = Strings.Format("ZoomPercent", (int)Math.Round(_zoom * 100));
        _modeBadge = string.IsNullOrWhiteSpace(modeBadge) ? null : modeBadge.Trim();
        _icon = icon;
        _showMeter = true;
        AccessibleName = _modeBadge is null ? _primaryText : $"{_primaryText} · {_modeBadge}";
        RevealBanner(holdOpen);
    }

    public void ShowStatus(string text, IconKind icon, bool holdOpen = false)
    {
        _primaryText = text.Trim();
        _modeBadge = null;
        _icon = icon;
        _showMeter = false;
        AccessibleName = _primaryText;
        RevealBanner(holdOpen);
    }

    public void ReleaseHold()
    {
        _pinnedForDrag = false;
        if (IsActuallyVisible)
        {
            _hideTimer.Stop();
            _hideTimer.Start();
        }
    }

    public void DismissImmediate()
    {
        _pinnedForDrag = false;
        _hideTimer.Stop();
        _fadeTimer.Stop();
        _fadingOut = false;
        HideNoActivate();
        if (!IsDisposed && IsHandleCreated && Math.Abs(Opacity - 1.0) > 0.001)
        {
            Opacity = 1.0;
        }
    }

    public void StartFadeOutForTest() => StartFadeOut();

    /// <summary>
    /// Paints the banner card directly onto a target graphics surface with crisp
    /// anti-aliased rounded corners (used by the screenshot probe to avoid
    /// child-region artifacts while keeping the real paint path).
    /// </summary>
    public void PaintInto(Graphics g)
    {
        if (IsDisposed || Width <= 4 || Height <= 4)
        {
            return;
        }
        var previous = _paintingForCapture;
        _paintingForCapture = true;
        try
        {
            DrawBanner(g);
        }
        finally
        {
            _paintingForCapture = previous;
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmMouseActivate)
        {
            m.Result = new IntPtr(MaNoActivate);
            return;
        }
        if (m.Msg == WmNcHitTest)
        {
            m.Result = new IntPtr(HtTransparent);
            return;
        }
        base.WndProc(ref m);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        // Fully painted in OnPaint to avoid background flashes.
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        DrawBanner(e.Graphics);
    }

    private void RevealBanner(bool holdOpen)
    {
        if (IsDisposed)
        {
            return;
        }

        _pinnedForDrag = holdOpen;
        _hideTimer.Stop();
        _fadeTimer.Stop();
        _fadingOut = false;

        var wasVisible = IsActuallyVisible;
        EnsureHandleCreated();
        if (Math.Abs(Opacity - 1.0) > 0.001)
        {
            Opacity = 1.0;
        }

        UpdateDimensions();
        var target = ComputeAnchorLocation();
        if (!wasVisible)
        {
            if (target is { } pt)
            {
                SetWindowPos(Handle, IntPtr.Zero, pt.X, pt.Y, Width, Height, SwpNoActivate | SwpNoZOrder);
            }
            else
            {
                SetWindowPos(Handle, IntPtr.Zero, Left, Top, Width, Height, SwpNoActivate | SwpNoZOrder);
            }
            ApplyRoundingIfNeeded(force: true);
            SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, SwpNoActivate | SwpShowWindow | SwpNoMove | SwpNoSize | SwpNoZOrder);
        }
        else
        {
            if (target is { } pt)
            {
                SetWindowPos(Handle, IntPtr.Zero, pt.X, pt.Y, Width, Height, SwpNoActivate | SwpNoZOrder);
            }
            else
            {
                SetWindowPos(Handle, IntPtr.Zero, 0, 0, Width, Height, SwpNoActivate | SwpNoMove | SwpNoZOrder);
            }
            ApplyRoundingIfNeeded(force: false);
        }

        Invalidate();
        if (!holdOpen)
        {
            _hideTimer.Start();
        }
    }

    private void StartFadeOut()
    {
        if (IsDisposed || !IsActuallyVisible)
        {
            _fadeTimer.Stop();
            _fadingOut = false;
            return;
        }
        _fadingOut = true;
        _fadeTimer.Stop();
        _fadeTimer.Start();
    }

    private void HideNoActivate()
    {
        if (!IsDisposed && IsHandleCreated)
        {
            SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, SwpNoActivate | SwpHideWindow | SwpNoMove | SwpNoSize | SwpNoZOrder);
        }
    }

    private void EnsureHandleCreated()
    {
        if (!IsHandleCreated)
        {
            _ = Handle;
        }
    }

    private Point? ComputeAnchorLocation()
    {
        if (_lastAnchorViewer is not { IsDisposed: false, IsHandleCreated: true } viewer)
        {
            return null;
        }
        if (viewer.ClientSize.Width <= 0)
        {
            return null;
        }
        var margin = S(14);
        var localX = Math.Max(margin, (viewer.ClientSize.Width - Width) / 2);
        return viewer.PointToScreen(new Point(localX, _lastTopOffsetPx));
    }

    private void ApplyAnchorPosition(bool forceResize)
    {
        if (IsDisposed || !IsHandleCreated)
        {
            return;
        }
        var target = ComputeAnchorLocation();
        if (target is not { } pt)
        {
            return;
        }
        var flags = SwpNoActivate | SwpNoZOrder | (forceResize ? 0u : SwpNoSize);
        SetWindowPos(Handle, IntPtr.Zero, pt.X, pt.Y, Width, Height, flags);
    }

    private void ApplyRoundingIfNeeded(bool force)
    {
        if (!IsHandleCreated || IsDisposed || Width <= 0 || Height <= 0)
        {
            return;
        }
        if (!force && _roundedSize == Size)
        {
            return;
        }
        _usesDwmRounding = TrayMenuChrome.ApplyWindowRounding(this, S(11), Theme.TooltipBorder);
        _roundedSize = Size;
    }

    private void RebuildFonts()
    {
        _percentFont.Dispose();
        _badgeFont.Dispose();
        _percentFont = CreatePercentFont(_scale);
        _badgeFont = CreateBadgeFont(_scale);
    }

    private static Font CreatePercentFont(float scale)
        => new("Segoe UI", 14f * scale, FontStyle.Bold, GraphicsUnit.Pixel);

    private static Font CreateBadgeFont(float scale)
        => new("Segoe UI", 9.5f * scale, FontStyle.Bold, GraphicsUnit.Pixel);

    private int S(int px) => Math.Max(1, (int)Math.Round(px * _scale));

    private static int MeasureSingleLine(string text, Font font)
    {
        if (string.IsNullOrEmpty(text))
        {
            return 0;
        }
        return TextRenderer.MeasureText(
            text,
            font,
            Size.Empty,
            TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
    }

    private void UpdateDimensions()
    {
        var padX = S(14);
        var iconSize = S(15);
        var iconGap = S(8);
        var textW = MeasureSingleLine(_primaryText, _percentFont);

        int nextWidth;
        int nextHeight;
        if (_showMeter)
        {
            var rowContentW = iconSize + iconGap + textW;
            if (_modeBadge is not null)
            {
                var badgeW = MeasureSingleLine(_modeBadge, _badgeFont) + S(14);
                rowContentW += S(10) + badgeW;
            }
            nextWidth = Math.Clamp(padX * 2 + rowContentW, S(140), S(290));
            nextHeight = S(50);
        }
        else
        {
            var rowContentW = iconSize + iconGap + textW;
            nextWidth = Math.Clamp(padX * 2 + rowContentW, S(96), S(290));
            nextHeight = S(38);
        }

        var nextSize = new Size(nextWidth, nextHeight);
        if (Size != nextSize)
        {
            Size = nextSize;
        }
    }

    private void DrawBanner(Graphics g)
    {
        if (Width <= 4 || Height <= 4)
        {
            return;
        }

        ThemePainter.PrepareHighQuality(g);
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;

        var radius = S(11);
        if (_usesDwmRounding && !_paintingForCapture)
        {
            var fullRect = new Rectangle(0, 0, Width, Height);
            using (var bgBrush = new LinearGradientBrush(
                fullRect,
                Theme.TooltipSurfaceTop,
                Theme.TooltipSurface,
                LinearGradientMode.Vertical))
            {
                g.FillRectangle(bgBrush, fullRect);
            }
            if (Width > radius * 2 + 4)
            {
                using var specPen = new Pen(Theme.TooltipSpecularity, 1f);
                g.DrawLine(specPen, radius, 0, Width - radius, 0);
            }
        }
        else
        {
            var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
            using var path = ThemePainter.RoundedRect(bounds, radius);
            using (var bgBrush = new LinearGradientBrush(
                bounds,
                Theme.TooltipSurfaceTop,
                Theme.TooltipSurface,
                LinearGradientMode.Vertical))
            {
                g.FillPath(bgBrush, path);
            }

            var state = g.Save();
            g.SetClip(path, CombineMode.Intersect);
            if (Width > radius * 2 + 4)
            {
                using var specPen = new Pen(Theme.TooltipSpecularity, 1f);
                g.DrawLine(specPen, radius, 1, Width - radius, 1);
            }
            g.Restore(state);

            using var borderPen = new Pen(Theme.TooltipBorder, 1f);
            g.DrawPath(borderPen, path);
        }

        var padX = S(14);
        var iconSize = S(15);
        var iconGap = S(8);
        var accentInk = Theme.CurrentTheme == Common.Settings.AppTheme.Gray ? Theme.Text : Theme.Accent;
        var primaryW = MeasureSingleLine(_primaryText, _percentFont);

        if (!_showMeter)
        {
            var rowH = S(22);
            var rowTop = (Height - rowH) / 2;
            var groupW = iconSize + iconGap + primaryW;
            var maxGroupW = Math.Max(1, Width - padX * 2);
            var startX = groupW <= maxGroupW ? (Width - groupW) / 2 : padX;

            var iconRect = new Rectangle(startX, rowTop + (rowH - iconSize) / 2, iconSize, iconSize);
            Icons.Draw(g, _icon, iconRect, accentInk, 1.55f);

            var textX = iconRect.Right + iconGap;
            var textRect = new Rectangle(textX, rowTop, Math.Max(1, Width - padX - textX), rowH);
            TextRenderer.DrawText(
                g,
                _primaryText,
                _percentFont,
                textRect,
                Theme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            return;
        }

        var topRowTop = S(9);
        var topRowH = S(22);
        var badgeGap = S(10);
        var badgeW = 0;
        if (_modeBadge is not null)
        {
            badgeW = MeasureSingleLine(_modeBadge, _badgeFont) + S(14);
        }

        var totalRowW = iconSize + iconGap + primaryW + (_modeBadge is not null ? badgeGap + badgeW : 0);
        var availableW = Math.Max(1, Width - padX * 2);
        var rowStartX = totalRowW <= availableW ? (Width - totalRowW) / 2 : padX;

        var zoomIconRect = new Rectangle(rowStartX, topRowTop + (topRowH - iconSize) / 2, iconSize, iconSize);
        Icons.Draw(g, _icon, zoomIconRect, accentInk, 1.55f);

        var percentX = zoomIconRect.Right + iconGap;
        if (_modeBadge is not null)
        {
            var badgeH = S(18);
            var badgeX = totalRowW <= availableW
                ? percentX + primaryW + badgeGap
                : Width - padX - badgeW;
            var badgeRect = new Rectangle(
                badgeX,
                topRowTop + (topRowH - badgeH) / 2,
                badgeW,
                badgeH);
            ThemePainter.FillRounded(g, badgeRect, S(5), Theme.Selection);
            ThemePainter.DrawRounded(g, badgeRect, S(5), Theme.Accent, 1f);
            TextRenderer.DrawText(
                g,
                _modeBadge,
                _badgeFont,
                badgeRect,
                accentInk,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);

            var percentRect = new Rectangle(
                percentX,
                topRowTop,
                Math.Max(1, badgeRect.Left - badgeGap - percentX),
                topRowH);
            TextRenderer.DrawText(
                g,
                _primaryText,
                _percentFont,
                percentRect,
                Theme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        }
        else
        {
            var percentRect = new Rectangle(
                percentX,
                topRowTop,
                Math.Max(1, Width - padX - percentX),
                topRowH);
            TextRenderer.DrawText(
                g,
                _primaryText,
                _percentFont,
                percentRect,
                Theme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        }

        // Bottom logarithmic scale meter with 100% center detent and pip.
        var trackH = Math.Max(3, S(4));
        var trackY = Height - S(11);
        var trackLeft = padX;
        var trackWidth = Math.Max(20, Width - padX * 2);
        var trackRect = new RectangleF(trackLeft, trackY, trackWidth, trackH);
        var trackRadius = trackH / 2f;

        using (var railPath = CreateRoundedRectF(trackRect, trackRadius))
        using (var railBrush = new SolidBrush(Theme.SwitchOffBg))
        {
            g.FillPath(railBrush, railPath);
        }

        var normalized = ZoomSlider.ZoomToNormalized(_zoom);
        var fillX = trackLeft + trackWidth * normalized;
        var fillW = Math.Max(0f, fillX - trackLeft);
        if (fillW > 0.5f)
        {
            var fillRect = new RectangleF(trackLeft, trackY, Math.Min(trackWidth, fillW), trackH);
            using var fillPath = CreateRoundedRectF(fillRect, Math.Min(trackRadius, fillRect.Width / 2f));
            using var fillBrush = new SolidBrush(Theme.Accent);
            g.FillPath(fillBrush, fillPath);
        }

        var detentX = trackLeft + trackWidth * 0.5f;
        using (var detentPen = new Pen(Theme.BorderStrong, Math.Max(1f, 1f * _scale)))
        {
            g.DrawLine(detentPen, detentX, trackY - S(2), detentX, trackY + trackH + S(2));
        }

        var pipD = S(8);
        var pipR = pipD / 2f;
        var pipCenterY = trackY + trackH / 2f;
        var pipRect = new RectangleF(fillX - pipR, pipCenterY - pipR, pipD, pipD);
        using (var pipBrush = new SolidBrush(Theme.Accent))
        using (var pipRing = new Pen(Theme.TooltipSurface, Math.Max(1.25f, 1.5f * _scale)))
        {
            g.FillEllipse(pipBrush, pipRect);
            g.DrawEllipse(pipRing, pipRect);
        }
    }

    private static GraphicsPath CreateRoundedRectF(RectangleF rect, float radius)
    {
        var path = new GraphicsPath();
        var d = Math.Min(Math.Min(rect.Width, rect.Height), Math.Max(0.5f, radius * 2f));
        if (rect.Width <= 0.5f || rect.Height <= 0.5f)
        {
            path.AddRectangle(rect);
            return path;
        }
        path.AddArc(rect.Left, rect.Top, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Top, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.Left, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _hideTimer.Stop();
            _hideTimer.Dispose();
            _fadeTimer.Stop();
            _fadeTimer.Dispose();
            _percentFont.Dispose();
            _badgeFont.Dispose();
        }
        base.Dispose(disposing);
    }

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(
        IntPtr hWnd,
        IntPtr hWndInsertAfter,
        int x,
        int y,
        int cx,
        int cy,
        uint uFlags);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);
}
