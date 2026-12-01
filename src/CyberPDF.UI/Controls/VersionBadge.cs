using CyberPDF.UI.Theming;

namespace CyberPDF.UI.Controls;

/// <summary>
/// Rounded version chip shared by the About dialog and the update notice.
/// The neutral variant shows the installed build; the accent variant shows the
/// version that is available.
/// </summary>
internal sealed class VersionBadge : Panel
{
    private readonly bool _accent;

    public VersionBadge(bool accent)
    {
        _accent = accent;
        BackColor = Color.Transparent;
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer,
            true);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var rect = ClientRectangle;
        var radius = rect.Height / 2;
        var fill = _accent ? Color.FromArgb(40, Theme.Accent) : Theme.SurfaceAlt;
        var border = _accent ? Theme.Accent : Theme.BorderStrong;
        var foreground = _accent ? Theme.Accent : Theme.TextMuted;
        ThemePainter.FillRounded(e.Graphics, rect, radius, fill);
        ThemePainter.DrawRounded(e.Graphics, rect, radius, border);
        TextRenderer.DrawText(
            e.Graphics,
            Text,
            Font,
            rect,
            foreground,
            TextFormatFlags.HorizontalCenter |
            TextFormatFlags.VerticalCenter |
            TextFormatFlags.SingleLine |
            TextFormatFlags.NoPadding);
    }
}
