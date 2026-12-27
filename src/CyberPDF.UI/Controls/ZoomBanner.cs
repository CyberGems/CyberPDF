using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using CyberPDF.Common.I18n;
using CyberPDF.UI.Theming;

namespace CyberPDF.UI.Controls;

/// <summary>
/// Non-activating, click-through floating HUD window owned by <see cref="MainWindow"/>
/// that reports zoom changes (with a logarithmic meter), rotation angles,
/// view-mode transitions, and dark page mode toggles with Win11 DWM rounding,
/// permanent layered opacity fade-out, and smooth size morphing.
/// </summary>
public sealed class ZoomBanner : Form
{
    private const int AutoHideMs = 1350;
    private const int FadeInIntervalMs = 15;
    private const int FadeInSteps = 6; // ~90 ms ease-out cubic
    private const int FadeIntervalMs = 15;
    private const int FadeAlphaStep = 21; // ~180 ms total fade-out (12 frames)
    private const int MorphIntervalMs = 15;
    private const int MorphDurationSteps = 6; // ~90 ms ease-out cubic

    private const int WmMouseActivate = 0x0021;
    private const int MaNoActivate = 3;
    private const int WmNcHitTest = 0x0084;
    private const int HtTransparent = -1;

    private const int WsExNoActivate = 0x08000000;
    private const int WsExToolWindow = 0x00000080;
    private const int WsExTransparent = 0x00000020;
    private const int WsExLayered = 0x00080000;

    private const uint LwaAlpha = 0x00000002;
    private const int GwlHwndParent = -8;
    private const uint GwHwndPrev = 3;

    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpShowWindow = 0x0040;
    private const uint SwpHideWindow = 0x0080;
    private const uint SwpNoOwnerZOrder = 0x0200;

    private readonly Form? _owner;
    private readonly System.Windows.Forms.Timer _hideTimer;
    private readonly System.Windows.Forms.Timer _fadeInTimer;
    private readonly System.Windows.Forms.Timer _fadeTimer;
    private readonly System.Windows.Forms.Timer _morphTimer;
    private Font _percentFont;
    private Font _badgeFont;
    private float _scale = 1f;
    private float _zoom = ZoomSlider.DefaultZoom;
    private string _primaryText = string.Empty;
    private string? _modeBadge;
    private IconKind _icon = IconKind.ZoomIn;
    private bool _showMeter = true;
    private bool _mutedIcon;
    private Color? _iconColor;
    private bool _pinnedForDrag;
    private bool _fadingIn;
    private int _fadeInStep;
    private byte _fadeInStartAlpha;
    private bool _fadingOut;
    private bool _isMorphing;
    private int _morphStep;
    private Size _morphStartSize;
    private Size _targetSize;
    private byte _alpha = 255;
    private bool _usesDwmRounding;
    private bool _hasAppliedRounding;
    private bool _paintingForCapture;
    private Size _roundedSize;
    private Control? _lastAnchorViewer;
    private int _lastBottomMarginPx = 14;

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

        _fadeInTimer = new System.Windows.Forms.Timer { Interval = FadeInIntervalMs };
        _fadeInTimer.Tick += (_, _) =>
        {
            if (IsDisposed || !_fadingIn)
            {
                _fadeInTimer.Stop();
                _fadingIn = false;
                return;
            }
            _fadeInStep++;
            if (_fadeInStep >= FadeInSteps)
            {
                _fadeInTimer.Stop();
                _fadingIn = false;
                SetAlpha(255);
                return;
            }
            var t = Math.Clamp(_fadeInStep / (double)FadeInSteps, 0.0, 1.0);
            var inv = 1.0 - t;
            var ease = 1.0 - inv * inv * inv; // ease-out cubic
            var alpha = (int)Math.Round(_fadeInStartAlpha + (255 - _fadeInStartAlpha) * ease);
            SetAlpha((byte)Math.Clamp(alpha, 0, 255));
        };

        _fadeTimer = new System.Windows.Forms.Timer { Interval = FadeIntervalMs };
        _fadeTimer.Tick += (_, _) =>
        {
            if (IsDisposed)
            {
                _fadeTimer.Stop();
                return;
            }
            var next = _alpha - FadeAlphaStep;
            if (next <= 6)
            {
                _fadeTimer.Stop();
                _fadingOut = false;
                HideNoActivate();
                SetAlpha(255);
                return;
            }
            SetAlpha((byte)next);
        };

        _morphTimer = new System.Windows.Forms.Timer { Interval = MorphIntervalMs };
        _morphTimer.Tick += (_, _) =>
        {
            if (IsDisposed || !_isMorphing)
            {
                _morphTimer.Stop();
                _isMorphing = false;
                return;
            }

            _morphStep++;
            var t = Math.Clamp(_morphStep / (double)MorphDurationSteps, 0.0, 1.0);
            var inv = 1.0 - t;
            var ease = 1.0 - inv * inv * inv; // ease-out cubic

            var stepW = _morphStep >= MorphDurationSteps
                ? _targetSize.Width
                : (int)Math.Round(_morphStartSize.Width + (_targetSize.Width - _morphStartSize.Width) * ease);
            var stepH = _morphStep >= MorphDurationSteps
                ? _targetSize.Height
                : (int)Math.Round(_morphStartSize.Height + (_targetSize.Height - _morphStartSize.Height) * ease);
            var stepSize = new Size(Math.Max(1, stepW), Math.Max(1, stepH));

            ApplyWindowBounds(stepSize, showWindow: false, forceZOrder: false);
            if (!_usesDwmRounding)
            {
                ApplyRoundingIfNeeded(force: false);
            }
            Invalidate();

            if (_morphStep >= MorphDurationSteps)
            {
                _morphTimer.Stop();
                _isMorphing = false;
            }
        };
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            // Permanent WS_EX_LAYERED avoids WinForms toggling the layered style
            // via Form.Opacity and re-parenting the HWND onto ParkingWindow.
            cp.ExStyle |= WsExNoActivate | WsExToolWindow | WsExTransparent | WsExLayered;
            if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
            {
                cp.ClassStyle |= TrayMenuChrome.CsDropShadow;
            }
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
                StopMorph();
                _targetSize = ComputeDimensions();
                ApplyWindowBounds(_targetSize, showWindow: false, forceZOrder: false);
                ApplyRoundingIfNeeded(force: true);
                Invalidate();
            }
        }
    }

    public float Zoom => _zoom;

    public string? ModeBadge => _modeBadge;

    public string DisplayText => _primaryText;

    public bool ShowsMeter => _showMeter;

    public Color? CustomIconColor => _iconColor;

    public bool IsPinnedForDrag => _pinnedForDrag;

    public bool IsFadingIn => _fadingIn;

    public bool IsFadingOut => _fadingOut;

    public bool IsMorphing => _isMorphing;

    public Size TargetSize => _targetSize;

    public double CurrentOpacity => _alpha / 255.0;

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

    public void PositionOver(Control viewer, int bottomMarginPx)
    {
        _lastAnchorViewer = viewer;
        _lastBottomMarginPx = Math.Max(0, bottomMarginPx);
        if (IsActuallyVisible)
        {
            ApplyAnchorPosition();
        }
    }

    public void ShowZoom(float zoom, string? modeBadge = null, IconKind icon = IconKind.ZoomIn, bool holdOpen = false)
    {
        _zoom = Math.Clamp(zoom, ZoomSlider.MinZoom, ZoomSlider.MaxZoom);
        _primaryText = Strings.Format("ZoomPercent", (int)Math.Round(_zoom * 100));
        _modeBadge = string.IsNullOrWhiteSpace(modeBadge) ? null : modeBadge.Trim();
        _icon = icon;
        _showMeter = true;
        _mutedIcon = false;
        _iconColor = null;
        AccessibleName = _modeBadge is null ? _primaryText : $"{_primaryText} · {_modeBadge}";
        RevealBanner(holdOpen);
    }

    public void ShowStatus(string text, IconKind icon, bool holdOpen = false, bool mutedIcon = false, Color? iconColor = null)
    {
        _primaryText = text.Trim();
        _modeBadge = null;
        _icon = icon;
        _showMeter = false;
        _mutedIcon = mutedIcon;
        _iconColor = iconColor;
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
        _fadeInTimer.Stop();
        _fadingIn = false;
        _fadeTimer.Stop();
        _fadingOut = false;
        StopMorph();
        HideNoActivate();
        if (!IsDisposed && IsHandleCreated && _alpha != 255)
        {
            SetAlpha(255);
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

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        EnsureOwnerAttached();
        SetAlpha(255);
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
        EnsureOwnerAttached();

        var shouldFadeIn = false;
        if (holdOpen)
        {
            StopFadeIn();
            SetAlpha(255);
        }
        else if (!wasVisible)
        {
            StopFadeIn();
            SetAlpha(0);
            shouldFadeIn = true;
        }
        else if (!_fadingIn && _alpha < 255)
        {
            _fadeInStartAlpha = _alpha;
            _fadeInStep = 0;
            _fadingIn = true;
            _fadeInTimer.Stop();
            _fadeInTimer.Start();
        }

        var nextTarget = ComputeDimensions();
        _targetSize = nextTarget;

        if (!wasVisible)
        {
            StopMorph();
            ApplyWindowBounds(nextTarget, showWindow: false, forceZOrder: true);
            ApplyRoundingIfNeeded(force: !_hasAppliedRounding);
            var insertAfter = ComputeInsertAfter(out var keepZOrder);
            var showFlags = SwpNoActivate | SwpNoOwnerZOrder | SwpShowWindow | SwpNoMove | SwpNoSize;
            if (keepZOrder)
            {
                showFlags |= SwpNoZOrder;
            }
            SetWindowPos(Handle, insertAfter, 0, 0, 0, 0, showFlags);
            if (shouldFadeIn)
            {
                _fadeInStartAlpha = 0;
                _fadeInStep = 0;
                _fadingIn = true;
                _fadeInTimer.Stop();
                _fadeInTimer.Start();
            }
        }
        else if (!holdOpen && Size != nextTarget)
        {
            _morphStartSize = Size;
            _morphStep = 0;
            _isMorphing = true;
            var insertAfter = ComputeInsertAfter(out var keepZOrder);
            if (!keepZOrder)
            {
                SetWindowPos(
                    Handle,
                    insertAfter,
                    0,
                    0,
                    0,
                    0,
                    SwpNoActivate | SwpNoOwnerZOrder | SwpNoMove | SwpNoSize);
            }
            _morphTimer.Stop();
            _morphTimer.Start();
        }
        else
        {
            StopMorph();
            ApplyWindowBounds(nextTarget, showWindow: false, forceZOrder: true);
            ApplyRoundingIfNeeded(force: false);
        }

        Invalidate();
        if (!holdOpen)
        {
            _hideTimer.Start();
        }
    }

    private void StopFadeIn()
    {
        _fadeInTimer.Stop();
        _fadingIn = false;
        _fadeInStep = 0;
    }

    private void StopMorph()
    {
        _morphTimer.Stop();
        _isMorphing = false;
        _morphStep = 0;
    }

    private void StartFadeOut()
    {
        StopFadeIn();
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
            SetWindowPos(
                Handle,
                IntPtr.Zero,
                0,
                0,
                0,
                0,
                SwpNoActivate | SwpNoOwnerZOrder | SwpHideWindow | SwpNoMove | SwpNoSize | SwpNoZOrder);
        }
    }

    private void EnsureHandleCreated()
    {
        if (!IsHandleCreated)
        {
            _ = Handle;
        }
    }

    private void EnsureOwnerAttached()
    {
        if (IsDisposed || !IsHandleCreated || _owner is not { IsDisposed: false, IsHandleCreated: true })
        {
            return;
        }
        if (GetWindowLongPtrSafe(Handle, GwlHwndParent) != _owner.Handle)
        {
            SetWindowLongPtrSafe(Handle, GwlHwndParent, _owner.Handle);
        }
    }

    private IntPtr ComputeInsertAfter(out bool keepZOrder)
    {
        if (_owner is not { IsDisposed: false, IsHandleCreated: true })
        {
            keepZOrder = false;
            return IntPtr.Zero;
        }
        var prev = GetWindow(_owner.Handle, GwHwndPrev);
        if (prev == Handle)
        {
            keepZOrder = true;
            return IntPtr.Zero;
        }
        keepZOrder = false;
        return prev;
    }

    private void SetAlpha(byte alpha)
    {
        _alpha = alpha;
        if (!IsDisposed && IsHandleCreated)
        {
            _ = SetLayeredWindowAttributes(Handle, 0, alpha, LwaAlpha);
        }
    }

    private Point? ComputeAnchorLocation(Size forSize)
    {
        if (_lastAnchorViewer is not { IsDisposed: false, IsHandleCreated: true } viewer)
        {
            return null;
        }
        if (viewer.ClientSize.Width <= 0 || viewer.ClientSize.Height <= 0)
        {
            return null;
        }
        var margin = S(14);
        var localX = Math.Max(margin, (viewer.ClientSize.Width - forSize.Width) / 2);
        var localY = Math.Max(margin, viewer.ClientSize.Height - forSize.Height - _lastBottomMarginPx);
        return viewer.PointToScreen(new Point(localX, localY));
    }

    private void ApplyAnchorPosition()
    {
        if (IsDisposed || !IsHandleCreated)
        {
            return;
        }
        EnsureOwnerAttached();
        var target = ComputeAnchorLocation(Size);
        if (target is not { } pt)
        {
            return;
        }
        var insertAfter = ComputeInsertAfter(out var keepZOrder);
        var flags = SwpNoActivate | SwpNoOwnerZOrder | SwpNoSize;
        if (keepZOrder)
        {
            flags |= SwpNoZOrder;
        }
        SetWindowPos(Handle, insertAfter, pt.X, pt.Y, 0, 0, flags);
    }

    private void ApplyWindowBounds(Size nextSize, bool showWindow, bool forceZOrder)
    {
        if (IsDisposed || !IsHandleCreated)
        {
            return;
        }
        var target = ComputeAnchorLocation(nextSize);
        var x = target?.X ?? Left;
        var y = target?.Y ?? Top;

        var insertAfter = IntPtr.Zero;
        var keepZOrder = true;
        if (forceZOrder)
        {
            insertAfter = ComputeInsertAfter(out keepZOrder);
        }

        var flags = SwpNoActivate | SwpNoOwnerZOrder;
        if (keepZOrder)
        {
            flags |= SwpNoZOrder;
        }
        if (showWindow)
        {
            flags |= SwpShowWindow;
        }
        SetWindowPos(Handle, insertAfter, x, y, nextSize.Width, nextSize.Height, flags);
    }

    private void ApplyRoundingIfNeeded(bool force)
    {
        if (!IsHandleCreated || IsDisposed || Width <= 0 || Height <= 0)
        {
            return;
        }
        if (!force && _hasAppliedRounding && (_usesDwmRounding || _roundedSize == Size))
        {
            return;
        }
        _usesDwmRounding = TrayMenuChrome.ApplyWindowRounding(this, S(11), Theme.TooltipBorder);
        _hasAppliedRounding = true;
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

    private Size ComputeDimensions()
    {
        var padX = S(14);
        var iconSize = S(15);
        var iconGap = S(8);
        var textW = MeasureSingleLine(_primaryText, _percentFont);

        if (_showMeter)
        {
            // Keep the zoom card and bottom meter a constant width across all
            // percentages (10%..800%) and optional mode badges so dragging the
            // slider never makes the banner jump left or right.
            var maxPercentW = MeasureSingleLine(Strings.Format("ZoomPercent", 888), _percentFont);
            var maxBadgeTextW = Math.Max(
                MeasureSingleLine(Strings.Get("FitWidth"), _badgeFont),
                Math.Max(
                    MeasureSingleLine(Strings.Get("FitPage"), _badgeFont),
                    MeasureSingleLine(Strings.Get("ZoomReset"), _badgeFont)));
            if (_modeBadge is not null)
            {
                maxBadgeTextW = Math.Max(maxBadgeTextW, MeasureSingleLine(_modeBadge, _badgeFont));
            }
            var maxBadgeW = maxBadgeTextW + S(14);
            var rowContentW = iconSize + iconGap + maxPercentW + S(10) + maxBadgeW;
            return new Size(Math.Clamp(padX * 2 + rowContentW, S(210), S(290)), S(50));
        }
        else
        {
            var rowContentW = iconSize + iconGap + textW;
            return new Size(Math.Clamp(padX * 2 + rowContentW, S(96), S(320)), S(38));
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
            var iconInk = _iconColor is { } custom
                ? ResolveCustomIconInk(custom)
                : (_mutedIcon ? Theme.TextMuted : accentInk);
            Icons.Draw(g, _icon, iconRect, iconInk, 1.55f);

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

    private static Color ResolveCustomIconInk(Color swatch)
    {
        var r = (int)swatch.R;
        var g = (int)swatch.G;
        var b = (int)swatch.B;
        if (Theme.CurrentTheme == Common.Settings.AppTheme.Light)
        {
            var luminance = (0.299 * r + 0.587 * g + 0.114 * b) / 255.0;
            var blend = luminance > 0.58 ? 0.30 : (luminance > 0.48 ? 0.18 : 0.0);
            if (blend > 0.0)
            {
                var ink = Theme.Text;
                r = (int)Math.Round(r + (ink.R - r) * blend);
                g = (int)Math.Round(g + (ink.G - g) * blend);
                b = (int)Math.Round(b + (ink.B - b) * blend);
            }
        }
        return Color.FromArgb(255, Math.Clamp(r, 0, 255), Math.Clamp(g, 0, 255), Math.Clamp(b, 0, 255));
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
            _fadeInTimer.Stop();
            _fadeInTimer.Dispose();
            _fadeTimer.Stop();
            _fadeTimer.Dispose();
            _morphTimer.Stop();
            _morphTimer.Dispose();
            _percentFont.Dispose();
            _badgeFont.Dispose();
        }
        base.Dispose(disposing);
    }

    private static IntPtr GetWindowLongPtrSafe(IntPtr hWnd, int nIndex)
        => IntPtr.Size == 8 ? GetWindowLongPtr64(hWnd, nIndex) : new IntPtr(GetWindowLong32(hWnd, nIndex));

    private static IntPtr SetWindowLongPtrSafe(IntPtr hWnd, int nIndex, IntPtr dwNewLong)
        => IntPtr.Size == 8 ? SetWindowLongPtr64(hWnd, nIndex, dwNewLong) : new IntPtr(SetWindowLong32(hWnd, nIndex, dwNewLong.ToInt32()));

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

    [DllImport("user32.dll")]
    private static extern bool SetLayeredWindowAttributes(IntPtr hWnd, uint crKey, byte bAlpha, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong32(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static extern int SetWindowLong32(IntPtr hWnd, int nIndex, int dwNewLong);
}
