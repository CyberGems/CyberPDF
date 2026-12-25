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
            ControlStyles.AllPaintingInWmPaint
            | ControlStyles.UserPaint
            | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.SupportsTransparentBackColor,
            true);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        ThemePainter.PrepareHighQuality(e.Graphics);
        var rect = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
        var radius = Math.Max(2, rect.Height / 2);
        var fill = _accent ? Theme.VersionBadgeAccentFill : Theme.SurfaceAlt;
        var border = _accent ? Theme.VersionBadgeAccentBorder : Theme.BorderStrong;
        var foreground = _accent ? Theme.VersionBadgeAccentText : Theme.TextMuted;
        ThemePainter.FillRounded(e.Graphics, rect, radius, fill);
        ThemePainter.DrawRounded(e.Graphics, rect, radius, border, 1f);
        TextRenderer.DrawText(
            e.Graphics,
            Text,
            Font,
            ClientRectangle,
            foreground,
            TextFormatFlags.HorizontalCenter
            | TextFormatFlags.VerticalCenter
            | TextFormatFlags.SingleLine
            | TextFormatFlags.NoPadding);
    }
}
