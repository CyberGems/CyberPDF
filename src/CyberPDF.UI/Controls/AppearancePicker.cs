using CyberPDF.Common.Settings;
using CyberPDF.UI.Theming;

namespace CyberPDF.UI.Controls;

/// <summary>
/// Default accessibility action for the self-painted appearance controls, so
/// screen readers and UI Automation can invoke them like a click or Space.
/// </summary>
internal sealed class PickerAccessibleObject : Control.ControlAccessibleObject
{
    private readonly Control _owner;
    private readonly AccessibleRole _role;
    private readonly Action _invoke;

    public PickerAccessibleObject(Control owner, AccessibleRole role, Action invoke) : base(owner)
    {
        _owner = owner;
        _role = role;
        _invoke = invoke;
    }

    public override AccessibleRole Role => _role;

    public override string? DefaultAction => _owner.Enabled ? "Press" : null;

    public override void DoDefaultAction()
    {
        if (_owner.Enabled)
        {
            _invoke();
        }
    }
}

/// <summary>
/// Paints the shared rounded card behind the theme and accent pickers. The
/// dialog draws it on the scrolling body so the real labels and controls stay
/// direct children of that body and WinForms DPI scaling remains reliable.
/// </summary>
internal static class PickerCardPainter
{
    public static void Paint(Graphics g, Rectangle bounds, int dividerY, int? secondDividerY = null)
    {
        ThemePainter.PrepareHighQuality(g);
        var rect = new Rectangle(bounds.X, bounds.Y, Math.Max(1, bounds.Width - 1), Math.Max(1, bounds.Height - 1));
        ThemePainter.FillRounded(g, rect, 12, Theme.Surface);
        ThemePainter.DrawRounded(g, rect, 12, Theme.Border);
        using var pen = new Pen(Theme.Border);
        if (dividerY > rect.Top && dividerY < rect.Bottom)
        {
            g.DrawLine(pen, rect.X + 16, dividerY, rect.Right - 16, dividerY);
        }
        if (secondDividerY is int second && second > rect.Top && second < rect.Bottom)
        {
            g.DrawLine(pen, rect.X + 16, second, rect.Right - 16, second);
        }
    }
}

/// <summary>
/// A theme picker card: a rounded 16:9 miniature of the reader window painted
/// with that theme's own surfaces and the live accent tint, with the theme name
/// under it and an accent border plus soft glow when selected.
/// </summary>
internal sealed class ThemeCard : Control
{
    private bool _hovered;
    private bool _active;

    public ThemeCard(AppTheme theme)
    {
        CardTheme = theme;
        SetStyle(
            ControlStyles.AllPaintingInWmPaint
            | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.UserPaint
            | ControlStyles.ResizeRedraw
            | ControlStyles.Selectable,
            true);
        Cursor = Cursors.Hand;
        TabStop = true;
        AccessibleRole = AccessibleRole.RadioButton;
        MouseEnter += (_, _) => { _hovered = true; Invalidate(); };
        MouseLeave += (_, _) => { _hovered = false; Invalidate(); };
        GotFocus += (_, _) => Invalidate();
        LostFocus += (_, _) => Invalidate();
    }

    public AppTheme CardTheme { get; }

    public string CardText { get; set; } = string.Empty;

    public bool IsActive
    {
        get => _active;
        set
        {
            if (_active == value)
            {
                return;
            }
            _active = value;
            Invalidate();
        }
    }

    /// <summary>Height that fits the 16:9 window preview, the caption and its padding.</summary>
    public static int HeightFor(int width)
    {
        var previewWidth = Math.Max(1, width - 16);
        var previewHeight = (int)Math.Round(previewWidth * 9.0 / 16.0);
        return 8 + previewHeight + 4 + 20 + 6;
    }

    public void PerformClick()
    {
        if (Enabled)
        {
            OnClick(EventArgs.Empty);
        }
    }

    protected override AccessibleObject CreateAccessibilityInstance()
        => new PickerAccessibleObject(this, AccessibleRole.RadioButton, PerformClick);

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
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        var accent = Theme.AccentOf(CardTheme, Theme.CurrentTint, Theme.CurrentIntensity);

        var back = _active ? Theme.Pressed : (_hovered ? Theme.Hover : Theme.SurfaceAlt);
        ThemePainter.FillRounded(g, rect, 9, back);
        if (_active)
        {
            ThemePainter.DrawRounded(g, Rectangle.Inflate(rect, -2, -2), 8, Color.FromArgb(55, accent), 3f);
        }
        ThemePainter.DrawRounded(
            g,
            rect,
            9,
            _active ? accent : (_hovered ? Theme.BorderStrong : Theme.Border),
            _active ? 1.6f : 1f);

        var previewWidth = Math.Max(1, Width - 16);
        var previewHeight = Math.Min(
            (int)Math.Round(previewWidth * 9.0 / 16.0),
            Math.Max(1, Height - 8 - 4 - 20 - 6));
        var preview = new Rectangle(8, 8, previewWidth, previewHeight);
        var palette = Theme.PaletteOf(CardTheme);
        using (var clip = ThemePainter.RoundedRect(preview, 6))
        {
            var state = g.Save();
            g.SetClip(clip, System.Drawing.Drawing2D.CombineMode.Intersect);
            PaintWindow(g, preview, palette, accent);
            g.Restore(state);
        }
        ThemePainter.DrawRounded(g, preview, 6, Theme.FromHex(palette.PageBorder));

        var captionRect = new Rectangle(4, preview.Bottom + 4, Width - 8, Height - preview.Bottom - 8);
        using var captionFont = new Font(Font, _active ? FontStyle.Bold : FontStyle.Regular);
        TextRenderer.DrawText(
            g,
            CardText,
            captionFont,
            captionRect,
            _active ? Theme.Text : Theme.TextMuted,
            TextFormatFlags.HorizontalCenter
                | TextFormatFlags.VerticalCenter
                | TextFormatFlags.SingleLine
                | TextFormatFlags.EndEllipsis);

        if (Focused && ShowFocusCues)
        {
            ThemePainter.DrawRounded(g, Rectangle.Inflate(rect, -2, -2), 8, Theme.Accent, 2f);
        }
    }

    /// <summary>
    /// Three-pane miniature: sidebar with an accent pip, main pane with text
    /// lines and an accent chip, and a pane carrying an accent top bar. Every
    /// colour comes from the advertised theme, with the live tint as accent.
    /// </summary>
    private static void PaintWindow(
        Graphics g, Rectangle preview, Theme.Palette palette, Color accent)
    {
        var bg = Theme.FromHex(palette.Bg);
        var surface = Theme.FromHex(palette.Surface);
        var alt = Theme.FromHex(palette.SurfaceAlt);
        var text = Theme.FromHex(palette.Text);
        var muted = Theme.FromHex(palette.TextMuted);

        var sidebarWidth = (int)Math.Round(preview.Width * 0.24);
        var paneWidth = (int)Math.Round(preview.Width * 0.40);
        var mainWidth = Math.Max(1, preview.Width - sidebarWidth - paneWidth);

        using (var bgBrush = new SolidBrush(bg))
        {
            g.FillRectangle(bgBrush, preview);
        }

        var sidebar = new Rectangle(preview.X, preview.Y, sidebarWidth, preview.Height);
        using (var sidebarBrush = new SolidBrush(surface))
        {
            g.FillRectangle(sidebarBrush, sidebar);
        }

        var pad = Math.Max(2, preview.Width / 28);
        var lineH = Math.Max(2, preview.Height / 17);
        var pip = Math.Max(4, preview.Width / 26);
        using (var accentBrush = new SolidBrush(accent))
        {
            g.FillEllipse(accentBrush, sidebar.X + pad, sidebar.Y + pad, pip, pip);
        }
        DrawLine(g, muted, 0.80f, sidebar.X + pad, sidebar.Y + pad + pip + 4, Math.Max(4, sidebarWidth - pad * 2), lineH);
        DrawLine(g, muted, 0.50f, sidebar.X + pad, sidebar.Y + pad + pip + 4 + lineH + 3, Math.Max(4, sidebarWidth - pad * 2 - 6), lineH);

        var mainX = preview.X + sidebarWidth;
        var mainTop = preview.Y + (preview.Height - (lineH * 3 + 10)) / 2;
        DrawLine(g, text, 0.95f, mainX + pad, mainTop, Math.Max(6, mainWidth - pad * 2), lineH);
        DrawLine(g, muted, 0.72f, mainX + pad, mainTop + lineH + 4, Math.Max(5, mainWidth - pad * 2 - 7), lineH);
        DrawLine(g, muted, 0.48f, mainX + pad, mainTop + (lineH + 4) * 2, Math.Max(4, mainWidth - pad * 3), lineH);
        using (var chipBrush = new SolidBrush(accent))
        {
            g.FillRectangle(chipBrush, mainX + pad, mainTop + (lineH + 4) * 3, Math.Max(6, preview.Width / 13), Math.Max(2, lineH));
        }

        var pane = new Rectangle(preview.Right - paneWidth, preview.Y, paneWidth, preview.Height);
        using (var paneBrush = new SolidBrush(alt))
        {
            g.FillRectangle(paneBrush, pane);
        }
        var barH = Math.Max(2, preview.Height / 18);
        using (var barBrush = new SolidBrush(accent))
        {
            g.FillRectangle(barBrush, pane.X, pane.Y, pane.Width, barH);
        }
        DrawLine(g, text, 0.78f, pane.X + pad, pane.Y + barH + pad + 2, Math.Max(5, paneWidth - pad * 2), lineH);
        DrawLine(g, muted, 0.55f, pane.X + pad, pane.Y + barH + pad + 2 + lineH + 3, Math.Max(4, paneWidth - pad * 3), lineH);
    }

    private static void DrawLine(Graphics g, Color color, float alpha, int x, int y, int width, int height)
    {
        var c = Color.FromArgb((int)Math.Round(255 * alpha), color.R, color.G, color.B);
        using var brush = new SolidBrush(c);
        g.FillRectangle(brush, x, y, width, height);
    }
}

/// <summary>
/// Colour-only accent swatch. No visible label, name or caption sits next to
/// it: the localized tint name lives in the shared tooltip and the accessible
/// name. The selected swatch exposes a ring, and arrow keys move across the
/// sibling swatches.
/// </summary>
internal sealed class TintSwatch : Control
{
    private bool _hovered;
    private bool _active;

    public TintSwatch(string tintId)
    {
        TintId = tintId;
        SetStyle(
            ControlStyles.AllPaintingInWmPaint
            | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.UserPaint
            | ControlStyles.ResizeRedraw
            | ControlStyles.Selectable,
            true);
        TabStop = true;
        Cursor = Cursors.Hand;
        AccessibleRole = AccessibleRole.RadioButton;
    }

    public string TintId { get; }

    public bool IsActive
    {
        get => _active;
        set
        {
            if (_active == value)
            {
                return;
            }
            _active = value;
            Invalidate();
        }
    }

    public void PerformClick()
    {
        if (Enabled)
        {
            OnClick(EventArgs.Empty);
        }
    }

    protected override AccessibleObject CreateAccessibilityInstance()
        => new PickerAccessibleObject(this, AccessibleRole.RadioButton, PerformClick);

    protected override void OnMouseEnter(EventArgs e)
    {
        _hovered = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hovered = false;
        Invalidate();
        base.OnMouseLeave(e);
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

    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Left or Keys.Right or Keys.Up or Keys.Down
        || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Enter or Keys.Space)
        {
            e.Handled = true;
            PerformClick();
            return;
        }
        if (e.KeyCode is Keys.Left or Keys.Up or Keys.Right or Keys.Down)
        {
            e.Handled = true;
            MoveSelection(e.KeyCode is Keys.Left or Keys.Up ? -1 : 1);
            return;
        }
        base.OnKeyDown(e);
    }

    private void MoveSelection(int delta)
    {
        var siblings = Parent?.Controls
            .OfType<TintSwatch>()
            .OrderBy(swatch => swatch.Left)
            .ToList();
        if (siblings is null || siblings.Count == 0)
        {
            return;
        }
        var index = siblings.IndexOf(this);
        if (index < 0)
        {
            return;
        }
        var next = siblings[(index + delta + siblings.Count) % siblings.Count];
        next.Focus();
        next.PerformClick();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        ThemePainter.PrepareHighQuality(g);
        using (var back = new SolidBrush(Theme.Surface))
        {
            g.FillRectangle(back, ClientRectangle);
        }

        var centerX = Width / 2f;
        var centerY = Height / 2f;
        var dotRadius = Math.Max(4f, Math.Min(Width, Height) * 0.30f);
        var dotSize = (int)Math.Round(dotRadius * 2);
        var dot = new Rectangle(
            (int)Math.Round(centerX - dotRadius),
            (int)Math.Round(centerY - dotRadius),
            dotSize,
            dotSize);

        if (_active)
        {
            var ringSize = (int)Math.Round(dotRadius * 2 + 8);
            var ring = new Rectangle(
                (int)Math.Round(centerX - ringSize / 2f),
                (int)Math.Round(centerY - ringSize / 2f),
                ringSize,
                ringSize);
            using var ringPen = new Pen(Theme.Text, 1.8f);
            g.DrawEllipse(ringPen, ring);
        }
        else if (_hovered)
        {
            var ringSize = (int)Math.Round(dotRadius * 2 + 8);
            var ring = new Rectangle(
                (int)Math.Round(centerX - ringSize / 2f),
                (int)Math.Round(centerY - ringSize / 2f),
                ringSize,
                ringSize);
            using var hoverPen = new Pen(Theme.BorderStrong, 1.2f);
            g.DrawEllipse(hoverPen, ring);
        }

        using (var fill = new SolidBrush(Theme.AccentOf(Theme.CurrentTheme, TintId, Theme.CurrentIntensity)))
        {
            g.FillEllipse(fill, dot);
        }
        using (var rim = new Pen(Color.FromArgb(90, Theme.Text), 1f))
        {
            g.DrawEllipse(rim, dot);
        }

        if (Focused && ShowFocusCues)
        {
            var focusSize = (int)Math.Round(dotRadius * 2 + 12);
            var focus = new Rectangle(
                (int)Math.Round(centerX - focusSize / 2f),
                (int)Math.Round(centerY - focusSize / 2f),
                focusSize,
                focusSize);
            using var focusPen = new Pen(Theme.Accent, 2f);
            g.DrawEllipse(focusPen, focus);
        }
    }
}
