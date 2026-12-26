using CyberPDF.UI.Theming;

namespace CyberPDF.UI.Controls;

/// <summary>
/// Dialog action button with a trailing key badge inside the button, following
/// the suite dialog action bar standard: the primary action shows the
/// <c>Enter</c> return glyph and the cancel action shows <c>Esc</c> as text.
/// The badge is a visual hint only; the button keeps its localized accessible
/// name and the key handler lives in the owning dialog, never in a tooltip.
/// </summary>
public sealed class KeyHintButton : Control
{
    private const TextFormatFlags Flags =
        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;

    private readonly Font _keyFont = new("Segoe UI", 8f, FontStyle.Regular, GraphicsUnit.Point);
    private bool _hovered;
    private bool _pressed;

    public KeyHintButton()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint
            | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw
            | ControlStyles.UserPaint
            | ControlStyles.SupportsTransparentBackColor
            | ControlStyles.Selectable,
            true);
        TabStop = true;
        AccessibleRole = AccessibleRole.PushButton;
        Cursor = Cursors.Hand;
    }

    /// <summary>Optional leading icon, painted before the caption when set.</summary>
    public IconKind Icon { get; set; } = IconKind.None;

    /// <summary>Key token painted in the trailing chip: <c>"↵"</c> or <c>"Esc"</c>.</summary>
    public string KeyLabel { get; set; } = string.Empty;

    /// <summary>Styles the button as a destructive action using theme danger tokens.</summary>
    public bool IsDanger { get; set; }

    /// <summary>Whether the chip is painted. Empty <see cref="KeyLabel"/> hides it.</summary>
    public bool ShowKeyHint => !string.IsNullOrEmpty(KeyLabel);

    /// <summary>Preferred width for the current label, key token and font.</summary>
    public int MeasureWidth(float scale)
    {
        var s = scale <= 0 ? 1f : scale;
        int S(int px) => (int)Math.Round(px * s);
        int textWidth;
        using (var probe = new Bitmap(1, 1))
        using (var g = Graphics.FromImage(probe))
        {
            textWidth = TextRenderer.MeasureText(g, Text, Font, new Size(int.MaxValue, int.MaxValue), Flags).Width;
        }
        var keyWidth = ShowKeyHint ? KeyWidth(s) : 0;
        var gap = ShowKeyHint ? S(8) : 0;
        var iconWidth = Icon == IconKind.None ? 0 : (int)Math.Round(15 * s) + S(6);
        var chromePad = ShowKeyHint ? S(12) + S(10) + S(8) : S(12) * 2 + S(8);
        return Math.Max(S(100), chromePad + textWidth + iconWidth + gap + keyWidth);
    }

    public void PerformClick()
    {
        if (Enabled) OnClick(EventArgs.Empty);
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new ActionAccessibleObject(this);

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

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Space or Keys.Enter)
        {
            PerformClick();
            e.Handled = true;
        }
        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        ThemePainter.PrepareHighQuality(g);
        var scale = DeviceDpi <= 0 ? 1f : DeviceDpi / 96f;
        int S(int px) => (int)Math.Round(px * scale);
        var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
        var active = _hovered || _pressed;
        var fill = IsDanger && active
            ? Theme.DangerHover
            : _pressed ? Theme.Pressed : _hovered ? Theme.Hover : Theme.SurfaceAlt;
        var border = IsDanger && (_hovered || Focused)
            ? Theme.DangerText
            : _hovered || Focused ? Theme.BorderStrong : Theme.Border;
        var ink = IsDanger && active ? Theme.DangerText : Theme.Text;
        ThemePainter.FillRounded(g, bounds, S(7), fill);
        ThemePainter.DrawRounded(g, bounds, S(7), border, 1f);
        if (Focused && ShowFocusCues)
        {
            ThemePainter.DrawRounded(g, bounds, S(7), IsDanger ? Theme.DangerText : Theme.Accent, 1.5f);
        }

        var textWidth = TextRenderer.MeasureText(g, Text, Font, new Size(int.MaxValue, int.MaxValue), Flags).Width;
        var keyWidth = KeyWidth(scale);
        var iconSize = Icon == IconKind.None ? 0 : (int)Math.Round(15 * scale);
        var iconGap = iconSize > 0 ? S(6) : 0;
        var labelAreaRight = ShowKeyHint ? Width - S(10) - keyWidth - S(8) : Width - S(12);
        var labelAreaWidth = Math.Max(1, labelAreaRight - S(12));
        var textStart = S(12) + iconSize + iconGap;
        var availableTextWidth = Math.Max(1, labelAreaRight - textStart);
        var textX = textStart + Math.Max(0, (availableTextWidth - textWidth) / 2);
        if (iconSize > 0)
        {
            var iconRect = new Rectangle(S(12), (Height - iconSize) / 2, iconSize, iconSize);
            Icons.Draw(g, Icon, iconRect, ink, 1.45f);
        }
        TextRenderer.DrawText(
            g,
            Text,
            Font,
            new Rectangle(textX, 0, Math.Max(1, labelAreaRight - textX), Height),
            ink,
            Flags);

        if (!ShowKeyHint)
        {
            return;
        }

        var chipHeight = S(20);
        var chipRect = new Rectangle(Width - S(10) - keyWidth, (Height - chipHeight) / 2, keyWidth, chipHeight);
        ThemePainter.FillRounded(g, chipRect, S(4), Theme.Surface);
        ThemePainter.DrawRounded(g, chipRect, S(4), Theme.BorderStrong, 1f);
        TextRenderer.DrawText(
            g,
            KeyLabel,
            _keyFont,
            chipRect,
            Theme.TextMuted,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
    }

    private int KeyWidth(float scale)
    {
        int S(int px) => (int)Math.Round(px * scale);
        return Math.Max(S(28), TextRenderer.MeasureText(KeyLabel, _keyFont, Size.Empty, Flags).Width + S(12));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _keyFont.Dispose();
        base.Dispose(disposing);
    }

    private sealed class ActionAccessibleObject : ControlAccessibleObject
    {
        private readonly KeyHintButton _owner;

        public ActionAccessibleObject(KeyHintButton owner) : base(owner) => _owner = owner;

        public override string? DefaultAction => _owner.Enabled ? "Press" : null;

        public override void DoDefaultAction() => _owner.PerformClick();
    }
}
