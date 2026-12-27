using System.Drawing.Drawing2D;
using CyberPDF.Common.I18n;
using CyberPDF.UI.Theming;

namespace CyberPDF.UI.Controls;

/// <summary>
/// Non-activating floating zoom HUD card anchored inside the viewer whenever
/// the user changes zoom through the slider, presets, custom input, fit modes,
/// or keyboard/wheel shortcuts.
/// </summary>
public sealed class ZoomBanner : Control
{
    private const int AutoHideMs = 1350;
    private const int WmMouseActivate = 0x0021;
    private const int MaNoActivate = 3;
    private const int WmNcHitTest = 0x0084;
    private const int HtTransparent = -1;

    private readonly System.Windows.Forms.Timer _hideTimer;
    private Font _percentFont;
    private Font _badgeFont;
    private float _scale = 1f;
    private float _zoom = ZoomSlider.DefaultZoom;
    private string? _modeBadge;
    private IconKind _icon = IconKind.ZoomIn;
    private bool _pinnedForDrag;
    private Region? _roundedRegion;

    public ZoomBanner()
    {
        SetStyle(
            ControlStyles.UserPaint
            | ControlStyles.AllPaintingInWmPaint
            | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw,
            true);
        TabStop = false;
        Visible = false;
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
                Visible = false;
            }
        };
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
            if (Visible)
            {
                UpdateDimensions();
                Invalidate();
            }
        }
    }

    public float Zoom => _zoom;

    public string? ModeBadge => _modeBadge;

    public bool IsPinnedForDrag => _pinnedForDrag;

    public void ApplyTheme()
    {
        BackColor = Theme.TooltipSurface;
        Invalidate();
    }

    public void ShowZoom(float zoom, string? modeBadge = null, IconKind icon = IconKind.ZoomIn, bool holdOpen = false)
    {
        _zoom = Math.Clamp(zoom, ZoomSlider.MinZoom, ZoomSlider.MaxZoom);
        _modeBadge = string.IsNullOrWhiteSpace(modeBadge) ? null : modeBadge.Trim();
        _icon = icon;
        _pinnedForDrag = holdOpen;

        AccessibleName = _modeBadge is null
            ? Strings.Format("ZoomPercent", (int)Math.Round(_zoom * 100))
            : $"{Strings.Format("ZoomPercent", (int)Math.Round(_zoom * 100))} · {_modeBadge}";

        UpdateDimensions();
        Visible = true;
        BringToFront();
        Invalidate();

        _hideTimer.Stop();
        if (!holdOpen)
        {
            _hideTimer.Start();
        }
    }

    public void ReleaseHold()
    {
        _pinnedForDrag = false;
        if (Visible)
        {
            _hideTimer.Stop();
            _hideTimer.Start();
        }
    }

    public void DismissImmediate()
    {
        _pinnedForDrag = false;
        _hideTimer.Stop();
        Visible = false;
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

    private void UpdateDimensions()
    {
        var percentText = Strings.Format("ZoomPercent", (int)Math.Round(_zoom * 100));
        var percentW = TextRenderer.MeasureText(
            percentText,
            _percentFont,
            Size.Empty,
            TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
        var minPercentW = S(48);
        var padX = S(14);
        var iconSize = S(15);
        var iconGap = S(8);

        var rowW = padX * 2 + iconSize + iconGap + Math.Max(minPercentW, percentW);
        if (_modeBadge is not null)
        {
            var badgeW = TextRenderer.MeasureText(
                _modeBadge,
                _badgeFont,
                Size.Empty,
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width + S(14);
            rowW += S(10) + badgeW;
        }

        var nextWidth = Math.Clamp(rowW, S(148), S(290));
        var nextHeight = S(50);
        var nextSize = new Size(nextWidth, nextHeight);
        if (Size != nextSize)
        {
            Size = nextSize;
            UpdateRoundedRegion();
        }
    }

    private void UpdateRoundedRegion()
    {
        if (Width <= 2 || Height <= 2)
        {
            return;
        }
        using var path = ThemePainter.RoundedRect(new Rectangle(0, 0, Width, Height), S(11));
        var next = new Region(path);
        var prev = _roundedRegion;
        Region = next;
        _roundedRegion = next;
        prev?.Dispose();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        ThemePainter.PrepareHighQuality(g);
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;

        if (Width <= 4 || Height <= 4)
        {
            return;
        }

        var radius = S(11);
        var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
        using (var path = ThemePainter.RoundedRect(bounds, radius))
        {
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
        var topRowTop = S(9);
        var topRowH = S(22);

        // Leading icon.
        var iconSize = S(15);
        var iconRect = new Rectangle(padX, topRowTop + (topRowH - iconSize) / 2, iconSize, iconSize);
        var accentInk = Theme.CurrentTheme == Common.Settings.AppTheme.Gray ? Theme.Text : Theme.Accent;
        Icons.Draw(g, _icon, iconRect, accentInk, 1.55f);

        // Bold percentage readout.
        var percentText = Strings.Format("ZoomPercent", (int)Math.Round(_zoom * 100));
        var percentX = iconRect.Right + S(8);
        var badgeRightReserve = 0;
        if (_modeBadge is not null)
        {
            var badgeTextW = TextRenderer.MeasureText(
                _modeBadge,
                _badgeFont,
                Size.Empty,
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
            var badgeW = badgeTextW + S(14);
            var badgeH = S(18);
            var badgeRect = new Rectangle(
                Width - padX - badgeW,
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
            badgeRightReserve = badgeW + S(8);
        }

        var percentRect = new Rectangle(
            percentX,
            topRowTop,
            Math.Max(1, Width - padX - badgeRightReserve - percentX),
            topRowH);
        TextRenderer.DrawText(
            g,
            percentText,
            _percentFont,
            percentRect,
            Theme.Text,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);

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

        // Subtle 100% center tick above/below the meter rail.
        var detentX = trackLeft + trackWidth * 0.5f;
        using (var detentPen = new Pen(Theme.BorderStrong, Math.Max(1f, 1f * _scale)))
        {
            g.DrawLine(detentPen, detentX, trackY - S(2), detentX, trackY + trackH + S(2));
        }

        // Circular indicator pip matching the current scale position.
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
            _percentFont.Dispose();
            _badgeFont.Dispose();
            _roundedRegion?.Dispose();
            _roundedRegion = null;
        }
        base.Dispose(disposing);
    }
}
