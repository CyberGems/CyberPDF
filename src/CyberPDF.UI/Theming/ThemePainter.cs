using CyberPDF.Common.Settings;
using System.Drawing.Drawing2D;

namespace CyberPDF.UI.Theming;

/// <summary>
/// Drawing helpers shared by the custom-painted controls. Keeping them in one
/// place is what makes every surface respond to a theme change identically.
/// </summary>
public static class ThemePainter
{
    /// <summary>Rounded rectangle path, used by buttons, fields and cards.</summary>
    public static GraphicsPath RoundedRect(Rectangle bounds, int radius)
    {
        var path = new GraphicsPath();
        if (radius <= 0)
        {
            path.AddRectangle(bounds);
            return path;
        }

        var diameter = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
        var arc = new Rectangle(bounds.X, bounds.Y, diameter, diameter);

        path.AddArc(arc, 180, 90);
        arc.X = bounds.Right - diameter;
        path.AddArc(arc, 270, 90);
        arc.Y = bounds.Bottom - diameter;
        path.AddArc(arc, 0, 90);
        arc.X = bounds.Left;
        path.AddArc(arc, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static void FillRounded(Graphics g, Rectangle bounds, int radius, Color color)
    {
        using var path = RoundedRect(bounds, radius);
        using var brush = new SolidBrush(color);
        g.FillPath(brush, path);
    }

    public static void DrawRounded(Graphics g, Rectangle bounds, int radius, Color color, float thickness = 1f)
    {
        using var path = RoundedRect(bounds, radius);
        using var pen = new Pen(color, thickness);
        g.DrawPath(pen, path);
    }

    /// <summary>
    /// Draws a rounded outline with evenly spaced dashes and round caps. Used
    /// for the quiet add-tab tile where a solid fill would read too heavy.
    /// </summary>
    public static void DrawRoundedDashed(
        Graphics g,
        Rectangle bounds,
        int radius,
        Color color,
        float thickness = 1f,
        float dash = 3f,
        float gap = 3f)
    {
        using var path = RoundedRect(bounds, radius);
        var width = Math.Max(0.1f, thickness);
        using var pen = new Pen(color, width)
        {
            DashStyle = DashStyle.Custom,
            DashPattern = [Math.Max(0.5f, dash / width), Math.Max(0.5f, gap / width)],
            DashCap = DashCap.Round,
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
        };
        g.DrawPath(pen, path);
    }

    /// <summary>
    /// Soft row highlight shared by the recent list and the tab switcher: a
    /// horizontal accent-tinted wash that fades into the list surface, a hairline
    /// outline, and a short leading accent rail instead of a flat solid block.
    /// </summary>
    public static void FillListRowHover(Graphics g, Rectangle bounds, int radius, Color baseColor)
    {
        if (bounds.Width < 2 || bounds.Height < 2)
        {
            return;
        }
        var accentWeight = Theme.CurrentTheme switch
        {
            AppTheme.Gray => 0.04f,
            AppTheme.Light => 0.09f,
            _ => 0.14f,
        };
        var leading = Theme.Blend(Theme.Hover, Theme.Accent, accentWeight);
        var trailing = Theme.Blend(baseColor, Theme.Hover, 0.35f);
        using var path = RoundedRect(bounds, radius);
        using (var wash = new LinearGradientBrush(bounds, leading, trailing, LinearGradientMode.Horizontal))
        {
            g.FillPath(wash, path);
        }
        var outline = Theme.Blend(
            Theme.Border,
            Theme.Accent,
            Theme.CurrentTheme == AppTheme.Gray ? 0.16f : 0.24f);
        using (var pen = new Pen(outline, 1f))
        {
            g.DrawPath(pen, path);
        }
        var railWidth = Math.Max(2, radius / 2);
        var railHeight = Math.Max(8, (int)Math.Round(bounds.Height * 0.55f));
        var rail = new Rectangle(
            bounds.X + Math.Max(2, radius / 3),
            bounds.Y + (bounds.Height - railHeight) / 2,
            railWidth,
            railHeight);
        var railColor = Color.FromArgb(Theme.CurrentTheme == AppTheme.Gray ? 125 : 175, Theme.Accent);
        FillRounded(g, rail, Math.Max(1, railWidth / 2), railColor);
    }

    /// <summary>Fills a rectangle with only the top corners rounded, for tabs that sit on the strip line.</summary>
    public static void FillRoundedTop(Graphics g, Rectangle bounds, int radius, Color color)
    {
        using var path = RoundedTopRect(bounds, radius);
        using var brush = new SolidBrush(color);
        g.FillPath(brush, path);
    }

    public static void DrawRoundedTop(Graphics g, Rectangle bounds, int radius, Color color, float thickness = 1f)
    {
        using var path = RoundedTopRect(bounds, radius);
        using var pen = new Pen(color, thickness);
        g.DrawPath(pen, path);
    }

    private static System.Drawing.Drawing2D.GraphicsPath RoundedTopRect(Rectangle bounds, int radius)
    {
        var path = new System.Drawing.Drawing2D.GraphicsPath();
        radius = Math.Max(0, Math.Min(radius, Math.Min(bounds.Width, bounds.Height)));
        if (radius <= 0)
        {
            path.AddRectangle(bounds);
            return path;
        }

        var diameter = radius * 2;
        path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270, 90);
        path.AddLine(bounds.Right, bounds.Bottom, bounds.Left, bounds.Bottom);
        path.CloseFigure();
        return path;
    }

    /// <summary>Enables high quality smoothing for text and shapes on a control.</summary>
    public static void PrepareHighQuality(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
    }

    /// <summary>Vertically and horizontally centered text with ellipsis.</summary>
    public static void DrawCenteredText(Graphics g, string text, Font font, Color color, Rectangle bounds)
    {
        using var brush = new SolidBrush(color);
        var format = new StringFormat
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center,
            Trimming = StringTrimming.EllipsisCharacter,
            FormatFlags = StringFormatFlags.NoWrap,
        };
        g.DrawString(text, font, brush, bounds, format);
        format.Dispose();
    }

    /// <summary>
    /// Measures the width a string needs with a given font. Used by the toolbar
    /// to size labeled buttons, so localization never clips a caption.
    /// </summary>
    public static int MeasureTextWidth(Graphics g, string text, Font font)
        => (int)Math.Ceiling(g.MeasureString(text, font, int.MaxValue, StringFormat.GenericTypographic).Width);
}
