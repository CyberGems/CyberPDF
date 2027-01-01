using System.Drawing.Drawing2D;
using CyberPDF.Common.Settings;
using CyberPDF.UI.Theming;

namespace CyberPDF.UI.Controls;

/// <summary>
/// Floating vertical edge tab modeled on CyberViewer's sidebar handle: hugs the
/// left edge of the document viewer, keeps a fixed rounded-right silhouette in
/// both open and closed states, flips its chevron to indicate direction, and
/// uses the same soft hover fill as the draggable panel edge. Keyboard focus
/// keeps the more visible accent border and edge rail for accessibility.
/// </summary>
public sealed class SidePanelHandle : Control
{
    private const int LogicalWidth = 16;
    private const int LogicalHeight = 96;
    private const int CornerRadius = 9;

    private bool _isPanelOpen;
    private bool _hovered;
    private bool _pressed;
    private float _scale = 1f;

    public SidePanelHandle()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint
            | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw
            | ControlStyles.UserPaint
            | ControlStyles.Selectable,
            true);
        TabStop = true;
        Cursor = Cursors.Hand;
        AccessibleRole = AccessibleRole.PushButton;
        ApplyScale(1f);
    }

    public bool IsPanelOpen
    {
        get => _isPanelOpen;
        set
        {
            if (_isPanelOpen == value)
            {
                return;
            }
            _isPanelOpen = value;
            Invalidate();
        }
    }

    public void ApplyScale(float scale)
    {
        _scale = scale > 0f ? scale : 1f;
        var nextSize = new Size(S(LogicalWidth), S(LogicalHeight));
        if (Size != nextSize)
        {
            Size = nextSize;
        }
        UpdateRegion();
        Invalidate();
    }

    private int S(int px) => Math.Max(1, (int)Math.Round(px * _scale));

    private void UpdateRegion()
    {
        if (Width <= 2 || Height <= 2)
        {
            return;
        }
        using var path = BuildRightRoundedPath(new Rectangle(0, 0, Width, Height), Math.Min(S(CornerRadius), Width - 1));
        var old = Region;
        Region = new Region(path);
        old?.Dispose();
    }

    private static GraphicsPath BuildRightRoundedPath(Rectangle rect, int radius)
    {
        var d = Math.Max(2, Math.Min(Math.Min(rect.Width, rect.Height), radius * 2));
        var path = new GraphicsPath();
        path.AddLine(rect.Left, rect.Top, rect.Right - radius, rect.Top);
        path.AddArc(rect.Right - d, rect.Top, d, d, 270f, 90f);
        path.AddLine(rect.Right, rect.Top + radius, rect.Right, rect.Bottom - radius);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0f, 90f);
        path.AddLine(rect.Right - radius, rect.Bottom, rect.Left, rect.Bottom);
        path.CloseFigure();
        return path;
    }

    public void PerformClick()
    {
        if (Enabled)
        {
            OnClick(EventArgs.Empty);
        }
    }

    internal void SetHoveredForTest(bool hovered)
    {
        if (_hovered == hovered)
        {
            return;
        }
        _hovered = hovered;
        Invalidate();
    }

    protected override AccessibleObject CreateAccessibilityInstance()
        => new HandleAccessibleObject(this);

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        UpdateRegion();
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hovered = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hovered = false;
        _pressed = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            _pressed = true;
            Invalidate();
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && _pressed)
        {
            _pressed = false;
            Invalidate();
        }
        base.OnMouseUp(e);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        Invalidate();
        base.OnGotFocus(e);
    }

    protected override void OnLostFocus(EventArgs e)
    {
        Invalidate();
        base.OnLostFocus(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Enter or Keys.Space)
        {
            e.Handled = true;
            PerformClick();
            return;
        }
        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        ThemePainter.PrepareHighQuality(g);
        var w = Width;
        var h = Height;
        if (w <= 2 || h <= 2)
        {
            return;
        }

        var focused = Focused && ShowFocusCues;
        var accent = Theme.CurrentTheme == AppTheme.Gray ? Theme.Text : Theme.Accent;
        var restFill = Theme.Blend(Theme.Canvas, Theme.Surface, 0.78);
        var radius = Math.Min(S(CornerRadius), Math.Max(2, w - 2));

        var drawRect = new Rectangle(0, 0, w - 1, h - 1);
        using (var fillPath = BuildRightRoundedPath(new Rectangle(0, 0, w, h), radius))
        {
            if (_pressed)
            {
                using var pressedBrush = new SolidBrush(Theme.Pressed);
                g.FillPath(pressedBrush, fillPath);
            }
            else if (_hovered)
            {
                // Soft edge light echoing the splitter hover, with a gentle
                // horizontal gradient instead of a loud outline.
                using var hoverBrush = new LinearGradientBrush(
                    new Point(0, 0),
                    new Point(w, 0),
                    Theme.Blend(Theme.Surface, Theme.Hover, 0.65),
                    Theme.Hover);
                g.FillPath(hoverBrush, fillPath);
            }
            else
            {
                using var restBrush = new SolidBrush(focused ? Theme.Blend(Theme.Surface, Theme.Hover, 0.5) : restFill);
                g.FillPath(restBrush, fillPath);
            }
        }

        if (focused)
        {
            // Subtle vertical accent rail echoing CyberViewer's #sidebar-edge-rail.
            var railW = Math.Max(2, S(2));
            using var railBrush = new LinearGradientBrush(
                new Point(0, 0),
                new Point(0, h),
                Color.Transparent,
                Color.Transparent);
            railBrush.InterpolationColors = new ColorBlend
            {
                Colors = [Color.Transparent, Color.FromArgb(140, accent), accent, Color.FromArgb(140, accent), Color.Transparent],
                Positions = [0f, 0.2f, 0.5f, 0.8f, 1f],
            };
            g.FillRectangle(railBrush, 0, 0, railW, h);
        }

        var border = focused
            ? accent
            : _hovered
                ? Theme.Blend(Theme.BorderStrong, Theme.TextMuted, 0.45)
                : Theme.BorderStrong;
        using (var borderPath = BuildRightRoundedPath(drawRect, radius))
        using (var pen = new Pen(border, focused ? 1.25f : 1f))
        {
            g.DrawPath(pen, borderPath);
        }

        var iconSize = Math.Max(9, S(11));
        var iconRect = new Rectangle(
            Math.Max(1, (w - iconSize) / 2),
            (h - iconSize) / 2,
            iconSize,
            iconSize);
        var chevron = _isPanelOpen ? IconKind.ChevronLeft : IconKind.ChevronRight;
        var ink = focused ? accent : _hovered || _pressed ? Theme.Text : Theme.TextMuted;
        Icons.Draw(g, chevron, iconRect, ink, 1.55f);
    }

    private sealed class HandleAccessibleObject : ControlAccessibleObject
    {
        private readonly SidePanelHandle _owner;

        public HandleAccessibleObject(SidePanelHandle owner) : base(owner) => _owner = owner;

        public override AccessibleRole Role => AccessibleRole.PushButton;

        public override string? DefaultAction => _owner.Enabled ? "Press" : null;

        public override void DoDefaultAction() => _owner.PerformClick();
    }
}
