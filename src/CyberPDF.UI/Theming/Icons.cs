using System.Drawing.Drawing2D;

namespace CyberPDF.UI.Theming;

/// <summary>
/// Vector icons drawn with GDI+, so the executable carries no image resources
/// and starts without decoding anything. Each icon is drawn inside a square of
/// the given size and inherits the color it is given.
/// </summary>
public static class Icons
{
    public static void Draw(Graphics g, IconKind kind, Rectangle bounds, Color color, float stroke = 1.45f)
    {
        if (kind == IconKind.None || bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }

        // Premium toolbar and chrome icons are authored on a Lucide-grade
        // 24x24 optical viewbox with rounded joins and balanced stroke weight.
        if (TryDrawLucide24(g, kind, bounds, color, stroke))
        {
            return;
        }

        using var pen = new Pen(color, stroke)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round,
        };
        using var brush = new SolidBrush(color);

        // Work in a normalized 16x16 space and scale, so every glyph has the
        // same optical weight regardless of the target DPI or size.
        var state = g.Save();
        g.TranslateTransform(bounds.X, bounds.Y);
        g.ScaleTransform(bounds.Width / 16f, bounds.Height / 16f);

        switch (kind)
        {
            case IconKind.Open:
            {
                using var folder = new GraphicsPath();
                folder.AddPolygon(new[]
                {
                    new PointF(2f, 3.5f),
                    new PointF(6.2f, 3.5f),
                    new PointF(7.6f, 5.2f),
                    new PointF(14f, 5.2f),
                    new PointF(14f, 12.5f),
                    new PointF(2f, 12.5f),
                });
                g.DrawPath(pen, folder);
                g.DrawLine(pen, 2f, 6.8f, 14f, 6.8f);
                break;
            }

            case IconKind.ZoomIn:
                g.DrawEllipse(pen, 2.2f, 2.2f, 8.6f, 8.6f);
                g.DrawLine(pen, 9.6f, 9.6f, 13.8f, 13.8f);
                g.DrawLine(pen, 4.5f, 6.5f, 8.5f, 6.5f);
                g.DrawLine(pen, 6.5f, 4.5f, 6.5f, 8.5f);
                break;

            case IconKind.ZoomOut:
                g.DrawEllipse(pen, 2.2f, 2.2f, 8.6f, 8.6f);
                g.DrawLine(pen, 9.6f, 9.6f, 13.8f, 13.8f);
                g.DrawLine(pen, 4.5f, 6.5f, 8.5f, 6.5f);
                break;

            case IconKind.FitWidth:
                // Two vertical walls with outward horizontal arrows: |<->|
                g.DrawLine(pen, 2f, 3f, 2f, 13f);
                g.DrawLine(pen, 14f, 3f, 14f, 13f);
                g.DrawLine(pen, 4.2f, 8f, 11.8f, 8f);
                g.DrawLines(pen, new[] { new PointF(6.2f, 5.8f), new PointF(4f, 8f), new PointF(6.2f, 10.2f) });
                g.DrawLines(pen, new[] { new PointF(9.8f, 5.8f), new PointF(12f, 8f), new PointF(9.8f, 10.2f) });
                break;

            case IconKind.FitPage:
                // Four corner brackets framing a centered page outline.
                g.DrawLines(pen, new[] { new PointF(2f, 5f), new PointF(2f, 2f), new PointF(5f, 2f) });
                g.DrawLines(pen, new[] { new PointF(11f, 2f), new PointF(14f, 2f), new PointF(14f, 5f) });
                g.DrawLines(pen, new[] { new PointF(2f, 11f), new PointF(2f, 14f), new PointF(5f, 14f) });
                g.DrawLines(pen, new[] { new PointF(11f, 14f), new PointF(14f, 14f), new PointF(14f, 11f) });
                g.DrawRectangle(pen, 5.2f, 4.2f, 5.6f, 7.6f);
                break;

            case IconKind.RotateLeft:
                g.DrawArc(pen, 3f, 3.5f, 10f, 10f, -155, -255);
                g.DrawLines(pen, new[] { new PointF(1.8f, 5.6f), new PointF(3.5f, 6.4f), new PointF(4.6f, 4.2f) });
                break;

            case IconKind.RotateRight:
                g.DrawArc(pen, 3f, 3.5f, 10f, 10f, -25, 255);
                g.DrawLines(pen, new[] { new PointF(14.2f, 5.6f), new PointF(12.5f, 6.4f), new PointF(11.4f, 4.2f) });
                break;

            case IconKind.ThemeDefault:
            {
                // Crisp crescent moon with no crossing strokes.
                using var moon = new GraphicsPath();
                moon.AddArc(2.8f, 2.8f, 10.4f, 10.4f, 35f, 260f);
                moon.AddBezier(10.20f, 3.29f, 6.8f, 5.2f, 7.6f, 9.8f, 12.26f, 10.98f);
                moon.CloseFigure();
                g.DrawPath(pen, moon);
                break;
            }

            case IconKind.ThemeGray:
                g.DrawEllipse(pen, 2.5f, 2.5f, 11f, 11f);
                g.FillPie(brush, 2.5f, 2.5f, 11f, 11f, 90, 180);
                break;

            case IconKind.ThemeLight:
                g.DrawEllipse(pen, 5.2f, 5.2f, 5.6f, 5.6f);
                for (var i = 0; i < 8; i++)
                {
                    var angle = Math.PI * i / 4;
                    var x1 = 8f + (float)Math.Cos(angle) * 5.1f;
                    var y1 = 8f + (float)Math.Sin(angle) * 5.1f;
                    var x2 = 8f + (float)Math.Cos(angle) * 6.8f;
                    var y2 = 8f + (float)Math.Sin(angle) * 6.8f;
                    g.DrawLine(pen, x1, y1, x2, y2);
                }
                break;

            case IconKind.SidePanel:
                g.DrawRectangle(pen, 2f, 3f, 12f, 10f);
                g.DrawLine(pen, 6.2f, 3f, 6.2f, 13f);
                g.DrawLine(pen, 3.6f, 6f, 4.8f, 6f);
                g.DrawLine(pen, 3.6f, 8.5f, 4.8f, 8.5f);
                break;

            case IconKind.Close:
                g.DrawLine(pen, 4.2f, 4.2f, 11.8f, 11.8f);
                g.DrawLine(pen, 11.8f, 4.2f, 4.2f, 11.8f);
                break;

            case IconKind.PreviousPage:
                g.DrawLines(pen, new[] { new PointF(10f, 3.5f), new PointF(5f, 8f), new PointF(10f, 12.5f) });
                break;

            case IconKind.NextPage:
                g.DrawLines(pen, new[] { new PointF(6f, 3.5f), new PointF(11f, 8f), new PointF(6f, 12.5f) });
                break;

            case IconKind.ChevronUp:
                g.DrawLines(pen, new[] { new PointF(3.5f, 10f), new PointF(8f, 5.5f), new PointF(12.5f, 10f) });
                break;

            case IconKind.ChevronDown:
                g.DrawLines(pen, new[] { new PointF(3.5f, 6f), new PointF(8f, 10.5f), new PointF(12.5f, 6f) });
                break;

            case IconKind.Search:
                g.DrawEllipse(pen, 2.2f, 2.2f, 8.4f, 8.4f);
                g.DrawLine(pen, 9.5f, 9.5f, 13.8f, 13.8f);
                break;

            case IconKind.Minimize:
                g.DrawLine(pen, 3.5f, 8f, 12.5f, 8f);
                break;

            case IconKind.Maximize:
                g.DrawRectangle(pen, 3.5f, 3.5f, 9f, 9f);
                break;

            case IconKind.Restore:
                g.DrawRectangle(pen, 3.5f, 5.5f, 7f, 7f);
                g.DrawLines(pen, new[]
                {
                    new PointF(5.5f, 3.5f),
                    new PointF(12.5f, 3.5f),
                    new PointF(12.5f, 10.5f),
                    new PointF(10.5f, 10.5f),
                });
                break;

            case IconKind.Copy:
                // Front sheet plus occluded rear sheet, avoiding intersecting strokes.
                g.DrawRectangle(pen, 2.5f, 5.5f, 7.8f, 8.2f);
                g.DrawLines(pen, new[]
                {
                    new PointF(5.5f, 5.5f),
                    new PointF(5.5f, 2.5f),
                    new PointF(13.2f, 2.5f),
                    new PointF(13.2f, 10.5f),
                    new PointF(10.3f, 10.5f),
                });
                break;

            case IconKind.Undo:
                g.DrawArc(pen, 4f, 5f, 9f, 7.5f, -155, 225);
                g.DrawLines(pen, new[] { new PointF(2.5f, 4f), new PointF(3.8f, 6.8f), new PointF(6.5f, 5.4f) });
                break;

            case IconKind.Redo:
                g.DrawArc(pen, 3f, 5f, 9f, 7.5f, -25, -225);
                g.DrawLines(pen, new[] { new PointF(13.5f, 4f), new PointF(12.2f, 6.8f), new PointF(9.5f, 5.4f) });
                break;

            case IconKind.Cut:
                g.DrawEllipse(pen, 2.2f, 9.5f, 3.6f, 3.6f);
                g.DrawEllipse(pen, 10.2f, 9.5f, 3.6f, 3.6f);
                g.DrawLine(pen, 5.2f, 10.2f, 12f, 2.5f);
                g.DrawLine(pen, 10.8f, 10.2f, 4f, 2.5f);
                break;

            case IconKind.Paste:
                g.DrawRectangle(pen, 3f, 3.5f, 10f, 10.5f);
                g.DrawRectangle(pen, 5.5f, 2f, 5f, 2.5f);
                g.DrawLine(pen, 5.5f, 7.5f, 10.5f, 7.5f);
                g.DrawLine(pen, 5.5f, 10.5f, 9.5f, 10.5f);
                break;

            case IconKind.SelectAll:
                g.DrawLines(pen, new[] { new PointF(2.5f, 5f), new PointF(2.5f, 2.5f), new PointF(5f, 2.5f) });
                g.DrawLines(pen, new[] { new PointF(11f, 2.5f), new PointF(13.5f, 2.5f), new PointF(13.5f, 5f) });
                g.DrawLines(pen, new[] { new PointF(2.5f, 11f), new PointF(2.5f, 13.5f), new PointF(5f, 13.5f) });
                g.DrawLines(pen, new[] { new PointF(11f, 13.5f), new PointF(13.5f, 13.5f), new PointF(13.5f, 11f) });
                g.DrawLine(pen, 5.5f, 6.2f, 10.5f, 6.2f);
                g.DrawLine(pen, 5.5f, 9.8f, 10.5f, 9.8f);
                break;

            case IconKind.Delete:
                g.DrawLine(pen, 2.5f, 4.2f, 13.5f, 4.2f);
                g.DrawLine(pen, 6f, 2.4f, 10f, 2.4f);
                g.DrawLines(pen, new[]
                {
                    new PointF(4f, 4.2f),
                    new PointF(4.6f, 13.5f),
                    new PointF(11.4f, 13.5f),
                    new PointF(12f, 4.2f),
                });
                g.DrawLine(pen, 6.8f, 6.8f, 6.8f, 11f);
                g.DrawLine(pen, 9.2f, 6.8f, 9.2f, 11f);
                break;

            case IconKind.Print:
                g.DrawRectangle(pen, 4.2f, 2.2f, 7.6f, 3.6f);
                g.DrawRectangle(pen, 2.2f, 5.8f, 11.6f, 5.4f);
                g.DrawRectangle(pen, 4.2f, 9.5f, 7.6f, 4.3f);
                break;

            case IconKind.Settings:
                g.DrawEllipse(pen, 6f, 6f, 4f, 4f);
                g.DrawEllipse(pen, 3.6f, 3.6f, 8.8f, 8.8f);
                using (var toothPen = new Pen(color, stroke * 1.45f) { StartCap = LineCap.Flat, EndCap = LineCap.Flat })
                {
                    for (var i = 0; i < 6; i++)
                    {
                        var angle = Math.PI * i / 3;
                        var x1 = 8f + (float)Math.Cos(angle) * 4.2f;
                        var y1 = 8f + (float)Math.Sin(angle) * 4.2f;
                        var x2 = 8f + (float)Math.Cos(angle) * 6.8f;
                        var y2 = 8f + (float)Math.Sin(angle) * 6.8f;
                        g.DrawLine(toothPen, x1, y1, x2, y2);
                    }
                }
                break;

            case IconKind.Dots:
                g.FillEllipse(brush, 2.6f, 6.9f, 2.2f, 2.2f);
                g.FillEllipse(brush, 6.9f, 6.9f, 2.2f, 2.2f);
                g.FillEllipse(brush, 11.2f, 6.9f, 2.2f, 2.2f);
                break;

            case IconKind.ChevronLeft:
                g.DrawLines(pen, new[] { new PointF(10f, 3.5f), new PointF(5.5f, 8f), new PointF(10f, 12.5f) });
                break;

            case IconKind.ChevronRight:
                g.DrawLines(pen, new[] { new PointF(6f, 3.5f), new PointF(10.5f, 8f), new PointF(6f, 12.5f) });
                break;

            case IconKind.ArrowRight:
                g.DrawLine(pen, 3f, 8f, 13f, 8f);
                g.DrawLines(pen, new[] { new PointF(9f, 4f), new PointF(13f, 8f), new PointF(9f, 12f) });
                break;

            case IconKind.Sliders:
                g.DrawLine(pen, 2.5f, 4.5f, 13.5f, 4.5f);
                g.FillEllipse(brush, 8.4f, 3.2f, 2.7f, 2.6f);
                g.DrawLine(pen, 2.5f, 8f, 13.5f, 8f);
                g.FillEllipse(brush, 4.9f, 6.7f, 2.7f, 2.6f);
                g.DrawLine(pen, 2.5f, 11.5f, 13.5f, 11.5f);
                g.FillEllipse(brush, 9.7f, 10.2f, 2.7f, 2.6f);
                break;

            case IconKind.Palette:
                g.DrawEllipse(pen, 2.4f, 2.4f, 11.2f, 11.2f);
                g.FillEllipse(brush, 5.1f, 5.3f, 1.8f, 1.8f);
                g.FillEllipse(brush, 9.1f, 5.3f, 1.8f, 1.8f);
                g.FillEllipse(brush, 7.1f, 9.2f, 1.8f, 1.8f);
                break;

            case IconKind.Gauge:
                g.DrawArc(pen, 2.6f, 3.2f, 10.8f, 10.8f, 180, 180);
                g.DrawLine(pen, 8f, 9.2f, 11.4f, 6.2f);
                g.FillEllipse(brush, 7.2f, 8.4f, 1.7f, 1.7f);
                break;

            case IconKind.Shield:
                g.DrawLine(pen, 8f, 2.3f, 13.1f, 4.2f);
                g.DrawLine(pen, 8f, 2.3f, 2.9f, 4.2f);
                g.DrawLine(pen, 2.9f, 4.2f, 2.9f, 8.2f);
                g.DrawLine(pen, 13.1f, 4.2f, 13.1f, 8.2f);
                g.DrawArc(pen, 2.9f, 4.6f, 10.2f, 8.4f, 0, 180);
                break;

            case IconKind.Hand:
                g.DrawLines(pen, new[]
                {
                    new PointF(4.2f, 8.8f),
                    new PointF(4.2f, 4.8f),
                    new PointF(6f, 4.8f),
                    new PointF(6f, 2.8f),
                    new PointF(8f, 2.8f),
                    new PointF(8f, 7.5f),
                });
                g.DrawLines(pen, new[]
                {
                    new PointF(8f, 3.4f),
                    new PointF(10f, 3.4f),
                    new PointF(10f, 7.8f),
                });
                g.DrawLines(pen, new[]
                {
                    new PointF(10f, 4.5f),
                    new PointF(11.8f, 4.5f),
                    new PointF(11.8f, 11f),
                    new PointF(9.5f, 13.5f),
                    new PointF(5.5f, 13.5f),
                    new PointF(3.2f, 10.2f),
                    new PointF(4.2f, 8.8f),
                });
                break;

            case IconKind.TextCursor:
                // Framed 'T' badge beside a serifed I-beam so the text tool reads
                // clearly next to the hand pan button.
                g.DrawRectangle(pen, 2f, 3.6f, 6.4f, 8.8f);
                g.DrawLine(pen, 3.6f, 5.8f, 6.8f, 5.8f);
                g.DrawLine(pen, 5.2f, 5.8f, 5.2f, 10.4f);
                g.DrawLine(pen, 10.2f, 2.4f, 13.4f, 2.4f);
                g.DrawLine(pen, 11.8f, 2.4f, 11.8f, 13.6f);
                g.DrawLine(pen, 10.2f, 13.6f, 13.4f, 13.6f);
                break;

            case IconKind.Reload:
                g.DrawArc(pen, 3f, 3f, 10f, 10f, -45, 290);
                g.DrawLines(pen, new[] { new PointF(10.5f, 2.6f), new PointF(12.8f, 4.6f), new PointF(10f, 6f) });
                break;

            case IconKind.Info:
                g.DrawEllipse(pen, 2.2f, 2.2f, 11.6f, 11.6f);
                g.DrawLine(pen, 8f, 7.2f, 8f, 11.2f);
                g.FillEllipse(brush, 7.1f, 4.3f, 1.8f, 1.8f);
                break;

            case IconKind.Lock:
                g.DrawRectangle(pen, 3.2f, 7.2f, 9.6f, 6.6f);
                g.DrawArc(pen, 5f, 2.4f, 6f, 7f, 180, 180);
                g.DrawLine(pen, 5f, 5.9f, 5f, 7.2f);
                g.DrawLine(pen, 11f, 5.9f, 11f, 7.2f);
                g.FillEllipse(brush, 7.1f, 9.5f, 1.8f, 1.8f);
                break;

            case IconKind.SinglePage:
                g.DrawRectangle(pen, 4f, 2.2f, 8f, 11.6f);
                g.DrawLine(pen, 6f, 5.5f, 10f, 5.5f);
                g.DrawLine(pen, 6f, 8f, 10f, 8f);
                g.DrawLine(pen, 6f, 10.5f, 8.8f, 10.5f);
                break;

            case IconKind.ContinuousPage:
                g.DrawRectangle(pen, 4.2f, 1.8f, 7.6f, 5.2f);
                g.DrawRectangle(pen, 4.2f, 9f, 7.6f, 5.2f);
                break;

            case IconKind.TwoPages:
                g.DrawRectangle(pen, 1.8f, 3f, 5.6f, 10f);
                g.DrawRectangle(pen, 8.6f, 3f, 5.6f, 10f);
                break;

            case IconKind.InvertColors:
                g.DrawEllipse(pen, 2.5f, 2.5f, 11f, 11f);
                g.FillPie(brush, 2.5f, 2.5f, 11f, 11f, -90, 180);
                break;

            case IconKind.Plus:
                g.DrawLine(pen, 3.5f, 8f, 12.5f, 8f);
                g.DrawLine(pen, 8f, 3.5f, 8f, 12.5f);
                break;

            case IconKind.Document:
                g.DrawLines(pen, new[]
                {
                    new PointF(3.5f, 2f),
                    new PointF(9.8f, 2f),
                    new PointF(12.5f, 4.7f),
                    new PointF(12.5f, 14f),
                    new PointF(3.5f, 14f),
                    new PointF(3.5f, 2f),
                });
                g.DrawLines(pen, new[] { new PointF(9.6f, 2f), new PointF(9.6f, 4.9f), new PointF(12.5f, 4.9f) });
                break;

            case IconKind.Check:
                g.DrawLines(pen, new[] { new PointF(3f, 8.4f), new PointF(6.5f, 11.8f), new PointF(13f, 4.5f) });
                break;

            case IconKind.Highlight:
                g.DrawLines(pen, new[]
                {
                    new PointF(9.8f, 2.4f),
                    new PointF(13.6f, 6.2f),
                    new PointF(7.2f, 12.6f),
                    new PointF(3.4f, 8.8f),
                    new PointF(9.8f, 2.4f),
                });
                g.DrawLines(pen, new[] { new PointF(3.4f, 8.8f), new PointF(2.2f, 13.6f), new PointF(7.2f, 12.6f) });
                g.DrawLine(pen, 8.5f, 13.8f, 14f, 13.8f);
                break;

            case IconKind.Bookmark:
                g.DrawPolygon(pen, new[]
                {
                    new PointF(4f, 2.2f),
                    new PointF(12f, 2.2f),
                    new PointF(12f, 13.8f),
                    new PointF(8f, 10.5f),
                    new PointF(4f, 13.8f),
                });
                break;

            case IconKind.BookmarkFilled:
                g.FillPolygon(brush, new[]
                {
                    new PointF(4f, 2.2f),
                    new PointF(12f, 2.2f),
                    new PointF(12f, 13.8f),
                    new PointF(8f, 10.5f),
                    new PointF(4f, 13.8f),
                });
                break;

            case IconKind.Gem:
                g.DrawPolygon(pen, new[]
                {
                    new PointF(4.4f, 2.6f),
                    new PointF(11.6f, 2.6f),
                    new PointF(14f, 6.2f),
                    new PointF(8f, 13.6f),
                    new PointF(2f, 6.2f),
                });
                g.DrawLine(pen, 2f, 6.2f, 14f, 6.2f);
                g.DrawLine(pen, 5.8f, 2.6f, 8f, 13.6f);
                g.DrawLine(pen, 10.2f, 2.6f, 8f, 13.6f);
                break;

            case IconKind.BookOpen:
                g.DrawLines(pen, new[] { new PointF(8f, 4f), new PointF(2.4f, 3f), new PointF(2.4f, 12.2f), new PointF(8f, 13.2f) });
                g.DrawLines(pen, new[] { new PointF(8f, 4f), new PointF(13.6f, 3f), new PointF(13.6f, 12.2f), new PointF(8f, 13.2f) });
                g.DrawLine(pen, 8f, 4f, 8f, 13.2f);
                break;

            case IconKind.GitHub:
                g.DrawArc(pen, 2.4f, 2.4f, 11.2f, 11.2f, 122, 296);
                g.DrawLines(pen, new[]
                {
                    new PointF(6f, 13.2f),
                    new PointF(6f, 10.8f),
                    new PointF(4.8f, 9.6f),
                    new PointF(5.2f, 6.2f),
                    new PointF(6.8f, 7.2f),
                    new PointF(9.2f, 7.2f),
                    new PointF(10.8f, 6.2f),
                    new PointF(11.2f, 9.6f),
                    new PointF(10f, 10.8f),
                    new PointF(10f, 13.2f),
                });
                break;

            case IconKind.Bug:
                g.DrawEllipse(pen, 4.6f, 5.2f, 6.8f, 8.2f);
                g.DrawArc(pen, 5.6f, 2.5f, 4.8f, 4f, 180, 180);
                g.DrawLine(pen, 8f, 5.4f, 8f, 13.2f);
                g.DrawLine(pen, 2.2f, 7.2f, 4.6f, 8f);
                g.DrawLine(pen, 13.8f, 7.2f, 11.4f, 8f);
                g.DrawLine(pen, 2.2f, 11f, 4.8f, 10.2f);
                g.DrawLine(pen, 13.8f, 11f, 11.2f, 10.2f);
                break;

            case IconKind.Tag:
                g.DrawPolygon(pen, new[]
                {
                    new PointF(2.5f, 2.5f),
                    new PointF(8.2f, 2.5f),
                    new PointF(13.6f, 7.9f),
                    new PointF(7.9f, 13.6f),
                    new PointF(2.5f, 8.2f),
                });
                g.FillEllipse(brush, 4.6f, 4.6f, 2f, 2f);
                break;

            case IconKind.Heart:
            {
                const float s = 16f / 24f;
                using var heart = new GraphicsPath();
                heart.AddBezier(12f * s, 5.0f * s, 13.5f * s, 3.5f * s, 14.74f * s, 3.0f * s, 16.5f * s, 3.0f * s);
                heart.AddBezier(16.5f * s, 3.0f * s, 19.54f * s, 3.0f * s, 22.0f * s, 5.46f * s, 22.0f * s, 8.5f * s);
                heart.AddBezier(22.0f * s, 8.5f * s, 22.0f * s, 10.79f * s, 20.49f * s, 12.54f * s, 19.0f * s, 14.0f * s);
                heart.AddLine(19.0f * s, 14.0f * s, 12.0f * s, 21.0f * s);
                heart.AddLine(12.0f * s, 21.0f * s, 5.0f * s, 14.0f * s);
                heart.AddBezier(5.0f * s, 14.0f * s, 3.51f * s, 12.54f * s, 2.0f * s, 10.79f * s, 2.0f * s, 8.5f * s);
                heart.AddBezier(2.0f * s, 8.5f * s, 2.0f * s, 5.46f * s, 4.46f * s, 3.0f * s, 7.5f * s, 3.0f * s);
                heart.AddBezier(7.5f * s, 3.0f * s, 9.26f * s, 3.0f * s, 10.5f * s, 3.5f * s, 12.0f * s, 5.0f * s);
                heart.CloseFigure();
                g.FillPath(brush, heart);
                break;
            }

            case IconKind.PageExtract:
                g.DrawRectangle(pen, 2.5f, 2f, 8.5f, 12f);
                g.DrawLine(pen, 7f, 8f, 14f, 8f);
                g.DrawLines(pen, [new PointF(11.4f, 5.6f), new PointF(14f, 8f), new PointF(11.4f, 10.4f)]);
                break;

            case IconKind.Star:
            case IconKind.StarFilled:
            {
                PointF[] points = [
                    new(8, 1.5f), new(9.9f, 5.4f), new(14.2f, 6), new(11.1f, 9), new(11.8f, 13.3f),
                    new(8, 11.3f), new(4.2f, 13.3f), new(4.9f, 9), new(1.8f, 6), new(6.1f, 5.4f)
                ];
                if (kind == IconKind.StarFilled) g.FillPolygon(brush, points);
                else g.DrawPolygon(pen, points);
                break;
            }

            case IconKind.Help:
                g.DrawEllipse(pen, 2.2f, 2.2f, 11.6f, 11.6f);
                g.DrawArc(pen, 5.6f, 4.5f, 4.8f, 4f, 180, 235);
                g.DrawLine(pen, 8f, 8.6f, 8f, 9.6f);
                g.FillEllipse(brush, 7.1f, 11.2f, 1.8f, 1.8f);
                break;

            case IconKind.Keyboard:
                g.DrawRectangle(pen, 1.8f, 4f, 12.4f, 8f);
                g.FillEllipse(brush, 3.5f, 5.9f, 1.4f, 1.4f);
                g.FillEllipse(brush, 6.0f, 5.9f, 1.4f, 1.4f);
                g.FillEllipse(brush, 8.6f, 5.9f, 1.4f, 1.4f);
                g.FillEllipse(brush, 11.1f, 5.9f, 1.4f, 1.4f);
                g.FillEllipse(brush, 2.7f, 8.9f, 1.4f, 1.4f);
                g.DrawLine(pen, 5.2f, 9.6f, 10.8f, 9.6f);
                g.FillEllipse(brush, 11.9f, 8.9f, 1.4f, 1.4f);
                break;

            case IconKind.Recent:
                g.DrawEllipse(pen, 2.4f, 2.4f, 11.2f, 11.2f);
                g.DrawLine(pen, 8f, 4.8f, 8f, 8.2f);
                g.DrawLine(pen, 8f, 8.2f, 10.6f, 9.8f);
                break;

            case IconKind.ShowHide:
                g.DrawRectangle(pen, 2.4f, 3f, 11.2f, 9.8f);
                g.DrawLine(pen, 2.4f, 5.8f, 13.6f, 5.8f);
                break;

            case IconKind.Exit:
                g.DrawLines(pen, new[] { new PointF(7f, 2.6f), new PointF(2.8f, 2.6f), new PointF(2.8f, 13.4f), new PointF(7f, 13.4f) });
                g.DrawLine(pen, 6f, 8f, 13.2f, 8f);
                g.DrawLines(pen, new[] { new PointF(10.5f, 5.2f), new PointF(13.4f, 8f), new PointF(10.5f, 10.8f) });
                break;

            case IconKind.Pin:
                g.DrawLine(pen, 5f, 2.6f, 11f, 2.6f);
                g.DrawLines(pen, new[] { new PointF(5.8f, 2.6f), new PointF(4.4f, 8.6f), new PointF(11.6f, 8.6f), new PointF(10.2f, 2.6f) });
                g.DrawLine(pen, 8f, 8.6f, 8f, 13.8f);
                break;

            case IconKind.TrayMinimize:
                g.DrawLines(pen, new[] { new PointF(2.8f, 10.5f), new PointF(2.8f, 13.2f), new PointF(13.2f, 13.2f), new PointF(13.2f, 10.5f) });
                g.DrawLine(pen, 8f, 2.6f, 8f, 9.8f);
                g.DrawLines(pen, new[] { new PointF(5.2f, 7.2f), new PointF(8f, 10.2f), new PointF(10.8f, 7.2f) });
                break;

            case IconKind.Power:
                g.DrawArc(pen, 3f, 3.2f, 10f, 10f, -55, 290);
                g.DrawLine(pen, 8f, 2.2f, 8f, 7.6f);
                break;

            case IconKind.Save:
                // Chamfered 3.5" diskette silhouette matching Open and Print weights.
                g.DrawPolygon(pen, new[]
                {
                    new PointF(2.4f, 2.4f),
                    new PointF(11.4f, 2.4f),
                    new PointF(13.6f, 4.6f),
                    new PointF(13.6f, 13.6f),
                    new PointF(2.4f, 13.6f),
                });
                g.DrawRectangle(pen, 5f, 2.4f, 5.2f, 3.8f);
                g.DrawRectangle(pen, 4.6f, 9f, 6.8f, 4.6f);
                break;
        }

        g.Restore(state);
    }

    private static bool TryDrawLucide24(Graphics g, IconKind kind, Rectangle bounds, Color color, float stroke)
    {
        switch (kind)
        {
            case IconKind.Open:
            case IconKind.SidePanel:
            case IconKind.ZoomIn:
            case IconKind.ZoomOut:
            case IconKind.FitWidth:
            case IconKind.FitPage:
            case IconKind.SinglePage:
            case IconKind.ContinuousPage:
            case IconKind.TwoPages:
            case IconKind.InvertColors:
            case IconKind.RotateLeft:
            case IconKind.RotateRight:
            case IconKind.Hand:
            case IconKind.TextCursor:
            case IconKind.Copy:
            case IconKind.Highlight:
            case IconKind.Bookmark:
            case IconKind.BookmarkFilled:
            case IconKind.Search:
            case IconKind.Save:
            case IconKind.Merge:
            case IconKind.Print:
            case IconKind.Settings:
            case IconKind.ThumbsUp:
            case IconKind.ThemeDefault:
            case IconKind.ThemeGray:
            case IconKind.ThemeLight:
            case IconKind.Close:
            case IconKind.PreviousPage:
            case IconKind.NextPage:
            case IconKind.ChevronUp:
            case IconKind.ChevronDown:
            case IconKind.ChevronLeft:
            case IconKind.ChevronRight:
            case IconKind.ChevronsRight:
            case IconKind.ArrowRight:
            case IconKind.Dots:
            case IconKind.Plus:
            case IconKind.Check:
            case IconKind.Undo:
            case IconKind.Redo:
            case IconKind.Cut:
            case IconKind.Paste:
            case IconKind.SelectAll:
            case IconKind.Delete:
            case IconKind.Sliders:
            case IconKind.Palette:
            case IconKind.Gauge:
            case IconKind.Shield:
            case IconKind.Reload:
            case IconKind.Info:
            case IconKind.Lock:
            case IconKind.Document:
            case IconKind.Gem:
            case IconKind.BookOpen:
            case IconKind.GitHub:
            case IconKind.Bug:
            case IconKind.Tag:
            case IconKind.Heart:
            case IconKind.Star:
            case IconKind.StarFilled:
            case IconKind.Help:
            case IconKind.Keyboard:
            case IconKind.Recent:
            case IconKind.ShowHide:
            case IconKind.Exit:
            case IconKind.Pin:
            case IconKind.TrayMinimize:
            case IconKind.Power:
            case IconKind.PageExtract:
                break;
            default:
                return false;
        }

        var stroke24 = Math.Max(1.35f, stroke * 1.28f);
        using var pen = new Pen(color, stroke24)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round,
        };
        using var thinPen = new Pen(color, Math.Max(1.1f, stroke24 * 0.85f))
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round,
        };
        using var brush = new SolidBrush(color);

        var state = g.Save();
        g.TranslateTransform(bounds.X, bounds.Y);
        g.ScaleTransform(bounds.Width / 24f, bounds.Height / 24f);

        switch (kind)
        {
            case IconKind.Open:
            {
                // Lucide folder-open: rounded back tab with open tilted flap.
                using var path = new GraphicsPath();
                path.AddArc(2.5f, 4.5f, 4f, 4f, 180f, 90f);
                path.AddLine(4.5f, 4.5f, 8.6f, 4.5f);
                path.AddBezier(9.5f, 4.5f, 10f, 4.8f, 10.6f, 5.5f, 11.4f, 6.6f);
                path.AddLine(11.4f, 6.6f, 18.2f, 6.6f);
                path.AddArc(16.2f, 6.6f, 3.8f, 3.8f, 270f, 90f);
                path.AddLine(20f, 8.5f, 20f, 10.6f);
                g.DrawPath(pen, path);

                using var flap = new GraphicsPath();
                flap.AddLine(2.5f, 18.0f, 2.5f, 6.5f);
                g.DrawPath(pen, flap);

                using var front = new GraphicsPath();
                front.AddBezier(2.6f, 18.4f, 2.8f, 19.3f, 3.6f, 19.6f, 4.6f, 19.6f);
                front.AddLine(4.6f, 19.6f, 17.8f, 19.6f);
                front.AddBezier(18.8f, 19.6f, 19.6f, 19.0f, 19.9f, 18.1f, 21.5f, 12.6f);
                front.AddBezier(21.8f, 11.5f, 21.1f, 10.6f, 20.0f, 10.6f, 19.0f, 10.6f);
                front.AddLine(19.0f, 10.6f, 6.8f, 10.6f);
                front.AddBezier(5.7f, 10.6f, 4.9f, 11.2f, 4.6f, 12.1f, 2.6f, 18.4f);
                front.CloseFigure();
                g.DrawPath(pen, front);
                break;
            }

            case IconKind.SidePanel:
            {
                DrawRoundedRect(g, pen, 3f, 3.5f, 18f, 17f, 2.8f);
                g.DrawLine(pen, 9.2f, 3.5f, 9.2f, 20.5f);
                g.DrawLine(thinPen, 5.4f, 8.2f, 7.0f, 8.2f);
                g.DrawLine(thinPen, 5.4f, 11.8f, 7.0f, 11.8f);
                g.DrawLine(thinPen, 5.4f, 15.4f, 7.0f, 15.4f);
                break;
            }

            case IconKind.ZoomIn:
                g.DrawEllipse(pen, 3f, 3f, 14f, 14f);
                g.DrawLine(pen, 15.1f, 15.1f, 21f, 21f);
                g.DrawLine(pen, 7f, 10f, 13f, 10f);
                g.DrawLine(pen, 10f, 7f, 10f, 13f);
                break;

            case IconKind.ZoomOut:
                g.DrawEllipse(pen, 3f, 3f, 14f, 14f);
                g.DrawLine(pen, 15.1f, 15.1f, 21f, 21f);
                g.DrawLine(pen, 7f, 10f, 13f, 10f);
                break;

            case IconKind.FitWidth:
                g.DrawLine(pen, 3f, 5f, 3f, 19f);
                g.DrawLine(pen, 21f, 5f, 21f, 19f);
                g.DrawLine(pen, 6.8f, 12f, 17.2f, 12f);
                g.DrawLines(pen, [new PointF(9.6f, 9.2f), new PointF(6.8f, 12f), new PointF(9.6f, 14.8f)]);
                g.DrawLines(pen, [new PointF(14.4f, 9.2f), new PointF(17.2f, 12f), new PointF(14.4f, 14.8f)]);
                break;

            case IconKind.FitPage:
            {
                // Rounded corner brackets framing a centered mini page.
                DrawCornerBracket(g, pen, 3f, 7.6f, 3f, 3f, 7.6f, 3f);
                DrawCornerBracket(g, pen, 16.4f, 3f, 21f, 3f, 21f, 7.6f);
                DrawCornerBracket(g, pen, 3f, 16.4f, 3f, 21f, 7.6f, 21f);
                DrawCornerBracket(g, pen, 16.4f, 21f, 21f, 21f, 21f, 16.4f);
                DrawRoundedRect(g, pen, 8.2f, 6.4f, 7.6f, 11.2f, 1.6f);
                break;
            }

            case IconKind.SinglePage:
                DrawRoundedRect(g, pen, 5f, 2.5f, 14f, 19f, 2.4f);
                g.DrawLine(thinPen, 8.6f, 8.0f, 15.4f, 8.0f);
                g.DrawLine(thinPen, 8.6f, 12.0f, 15.4f, 12.0f);
                g.DrawLine(thinPen, 8.6f, 16.0f, 12.8f, 16.0f);
                break;

            case IconKind.ContinuousPage:
                DrawRoundedRect(g, pen, 5.5f, 2.4f, 13f, 8.2f, 2.0f);
                g.DrawLine(thinPen, 9.0f, 6.5f, 15.0f, 6.5f);
                DrawRoundedRect(g, pen, 5.5f, 13.4f, 13f, 8.2f, 2.0f);
                g.DrawLine(thinPen, 9.0f, 17.5f, 15.0f, 17.5f);
                break;

            case IconKind.TwoPages:
                DrawRoundedRect(g, pen, 2.4f, 4.0f, 8.2f, 16.0f, 2.0f);
                g.DrawLine(thinPen, 4.8f, 9.0f, 8.2f, 9.0f);
                g.DrawLine(thinPen, 4.8f, 13.0f, 8.2f, 13.0f);
                DrawRoundedRect(g, pen, 13.4f, 4.0f, 8.2f, 16.0f, 2.0f);
                g.DrawLine(thinPen, 15.8f, 9.0f, 19.2f, 9.0f);
                g.DrawLine(thinPen, 15.8f, 13.0f, 19.2f, 13.0f);
                break;

            case IconKind.InvertColors:
            {
                g.DrawEllipse(pen, 3f, 3f, 18f, 18f);
                using var half = new GraphicsPath();
                half.AddArc(3.9f, 3.9f, 16.2f, 16.2f, -90f, 180f);
                half.CloseFigure();
                g.FillPath(brush, half);
                break;
            }

            case IconKind.RotateLeft:
                // Lucide rotate-ccw: clean counter-clockwise arc with open 90-degree head.
                g.DrawArc(pen, 4f, 4f, 16f, 16f, 180f, -328f);
                g.DrawLines(pen, [new PointF(5.22f, 3.2f), new PointF(5.22f, 7.76f), new PointF(9.8f, 7.76f)]);
                break;

            case IconKind.RotateRight:
                // Lucide rotate-cw: exact horizontal mirror of RotateLeft.
                g.DrawArc(pen, 4f, 4f, 16f, 16f, 0f, 328f);
                g.DrawLines(pen, [new PointF(18.78f, 3.2f), new PointF(18.78f, 7.76f), new PointF(14.2f, 7.76f)]);
                break;

            case IconKind.Hand:
            {
                // Exact Lucide Hand silhouette: 4 clean non-overlapping strokes.
                using var ring = new GraphicsPath();
                ring.AddLine(18f, 11f, 18f, 6f);
                ring.AddArc(14f, 4f, 4f, 4f, 0f, -180f);
                g.DrawPath(pen, ring);

                using var middle = new GraphicsPath();
                middle.AddLine(14f, 10f, 14f, 4f);
                middle.AddArc(10f, 2f, 4f, 4f, 0f, -180f);
                middle.AddLine(10f, 4f, 10f, 6f);
                g.DrawPath(pen, middle);

                using var index = new GraphicsPath();
                index.AddLine(10f, 10.5f, 10f, 6f);
                index.AddArc(6f, 4f, 4f, 4f, 0f, -180f);
                index.AddLine(6f, 6f, 6f, 14f);
                g.DrawPath(pen, index);

                using var palm = new GraphicsPath();
                palm.AddArc(18f, 6f, 4f, 4f, 180f, 180f);
                palm.AddLine(22f, 8f, 22f, 14f);
                palm.AddArc(6f, 6f, 16f, 16f, 0f, 90f);
                palm.AddLine(14f, 22f, 12f, 22f);
                palm.AddBezier(12f, 22f, 9.2f, 22f, 7.5f, 21.14f, 6.01f, 19.66f);
                palm.AddLine(6.01f, 19.66f, 2.41f, 16.06f);
                palm.AddArc(1.825f, 12.65f, 4f, 4f, 135f, 180f);
                palm.AddLine(5.24f, 13.24f, 7.0f, 15.0f);
                g.DrawPath(pen, palm);
                break;
            }

            case IconKind.TextCursor:
            {
                // Sleek Lucide text-cursor I-beam with graceful curved serifs.
                using var left = new GraphicsPath();
                left.AddBezier(8.2f, 4.0f, 10.4f, 4.0f, 12.0f, 5.2f, 12.0f, 7.2f);
                left.AddLine(12.0f, 7.2f, 12.0f, 16.8f);
                left.AddBezier(12.0f, 18.8f, 10.4f, 20.0f, 8.2f, 20.0f, 8.2f, 20.0f);
                g.DrawPath(pen, left);

                using var right = new GraphicsPath();
                right.AddBezier(15.8f, 4.0f, 13.6f, 4.0f, 12.0f, 5.2f, 12.0f, 7.2f);
                g.DrawPath(pen, right);

                using var rightBottom = new GraphicsPath();
                rightBottom.AddBezier(12.0f, 16.8f, 12.0f, 18.8f, 13.6f, 20.0f, 15.8f, 20.0f);
                g.DrawPath(pen, rightBottom);

                g.DrawLine(pen, 9.2f, 12.0f, 14.8f, 12.0f);
                break;
            }

            case IconKind.Copy:
            {
                DrawRoundedRect(g, pen, 8.5f, 8.5f, 12.5f, 12.5f, 2.4f);
                using var rear = new GraphicsPath();
                rear.AddLine(6.2f, 15.5f, 5.4f, 15.5f);
                rear.AddArc(3f, 10.7f, 4.8f, 4.8f, 90f, 90f);
                rear.AddLine(3f, 13.1f, 3f, 5.4f);
                rear.AddArc(3f, 3f, 4.8f, 4.8f, 180f, 90f);
                rear.AddLine(5.4f, 3f, 13.1f, 3f);
                rear.AddArc(10.7f, 3f, 4.8f, 4.8f, 270f, 90f);
                rear.AddLine(15.5f, 5.4f, 15.5f, 6.2f);
                g.DrawPath(pen, rear);
                break;
            }

            case IconKind.Highlight:
            {
                // Sleek angled highlighter body + beveled chisel tip.
                using var body = new GraphicsPath();
                body.AddBezier(14.5f, 3.3f, 15.6f, 2.3f, 17.0f, 2.3f, 18.0f, 3.3f);
                body.AddLine(18.0f, 3.3f, 20.7f, 6.0f);
                body.AddBezier(20.7f, 6.0f, 21.7f, 7.0f, 21.7f, 8.4f, 20.7f, 9.5f);
                body.AddLine(20.7f, 9.5f, 12.2f, 18.0f);
                body.AddLine(12.2f, 18.0f, 6.0f, 11.8f);
                body.CloseFigure();
                g.DrawPath(pen, body);

                using var tip = new GraphicsPath();
                tip.AddLine(6.8f, 12.6f, 4.2f, 15.2f);
                tip.AddLine(4.2f, 15.2f, 3.0f, 20.8f);
                tip.AddLine(3.0f, 20.8f, 8.8f, 19.6f);
                tip.AddLine(8.8f, 19.6f, 11.4f, 17.0f);
                g.DrawPath(pen, tip);

                g.DrawLine(thinPen, 12.2f, 6.2f, 17.8f, 11.8f);
                break;
            }

            case IconKind.Bookmark:
            case IconKind.BookmarkFilled:
            {
                using var bm = new GraphicsPath();
                bm.AddArc(5.2f, 3.0f, 4.4f, 4.4f, 180f, 90f);
                bm.AddLine(7.4f, 3.0f, 16.6f, 3.0f);
                bm.AddArc(14.4f, 3.0f, 4.4f, 4.4f, 270f, 90f);
                bm.AddLine(18.8f, 5.2f, 18.8f, 20.4f);
                bm.AddBezier(18.8f, 21.0f, 18.2f, 21.2f, 17.7f, 20.9f, 17.3f, 20.6f);
                bm.AddLine(17.3f, 20.6f, 12.0f, 16.5f);
                bm.AddLine(12.0f, 16.5f, 6.7f, 20.6f);
                bm.AddBezier(6.3f, 20.9f, 5.8f, 21.2f, 5.2f, 21.0f, 5.2f, 20.4f);
                bm.CloseFigure();
                if (kind == IconKind.BookmarkFilled)
                {
                    g.FillPath(brush, bm);
                }
                else
                {
                    g.DrawPath(pen, bm);
                }
                break;
            }

            case IconKind.Search:
                g.DrawEllipse(pen, 3f, 3f, 14.5f, 14.5f);
                g.DrawLine(pen, 15.6f, 15.6f, 21f, 21f);
                break;

            case IconKind.Merge:
                g.DrawLines(pen, [new PointF(8f, 6f), new PointF(12f, 2.5f), new PointF(16f, 6f)]);
                g.DrawLine(pen, 12f, 2.5f, 12f, 12.5f);
                g.DrawLine(pen, 12f, 12.5f, 6f, 19.5f);
                g.DrawLine(pen, 12f, 12.5f, 18f, 19.5f);
                break;

            case IconKind.Save:
            {
                using var frame = new GraphicsPath();
                frame.AddArc(3f, 3f, 4.4f, 4.4f, 180f, 90f);
                frame.AddLine(5.2f, 3f, 15.8f, 3f);
                frame.AddBezier(16.4f, 3f, 16.9f, 3.2f, 17.3f, 3.5f, 20.5f, 6.7f);
                frame.AddBezier(20.8f, 7.1f, 21f, 7.6f, 21f, 8.2f, 21f, 18.8f);
                frame.AddArc(16.6f, 16.6f, 4.4f, 4.4f, 0f, 90f);
                frame.AddLine(18.8f, 21f, 5.2f, 21f);
                frame.AddArc(3f, 16.6f, 4.4f, 4.4f, 90f, 90f);
                frame.CloseFigure();
                g.DrawPath(pen, frame);

                // Recessed top shutter (open on top edge).
                using var shutter = new GraphicsPath();
                shutter.AddLine(7.4f, 3.2f, 7.4f, 7.0f);
                shutter.AddArc(7.4f, 5.8f, 2.4f, 2.4f, 180f, -90f);
                shutter.AddLine(8.6f, 8.2f, 14.2f, 8.2f);
                shutter.AddArc(13.0f, 5.8f, 2.4f, 2.4f, 90f, -90f);
                shutter.AddLine(15.4f, 7.0f, 15.4f, 3.2f);
                g.DrawPath(thinPen, shutter);

                // Recessed bottom label (open on bottom edge).
                using var label = new GraphicsPath();
                label.AddLine(6.8f, 20.8f, 6.8f, 14.6f);
                label.AddArc(6.8f, 13.4f, 2.4f, 2.4f, 180f, 90f);
                label.AddLine(8.0f, 13.4f, 16.0f, 13.4f);
                label.AddArc(14.8f, 13.4f, 2.4f, 2.4f, 270f, 90f);
                label.AddLine(17.2f, 14.6f, 17.2f, 20.8f);
                g.DrawPath(thinPen, label);
                break;
            }

            case IconKind.Print:
            {
                // Clean Lucide printer with zero overlapping borders.
                using var feed = new GraphicsPath();
                feed.AddLine(6.6f, 8.8f, 6.6f, 4.4f);
                feed.AddArc(6.6f, 2.8f, 3.2f, 3.2f, 180f, 90f);
                feed.AddLine(8.2f, 2.8f, 15.8f, 2.8f);
                feed.AddArc(14.2f, 2.8f, 3.2f, 3.2f, 270f, 90f);
                feed.AddLine(17.4f, 4.4f, 17.4f, 8.8f);
                g.DrawPath(pen, feed);

                using var body = new GraphicsPath();
                body.AddLine(6.4f, 17.8f, 5.2f, 17.8f);
                body.AddArc(2.8f, 13.0f, 4.8f, 4.8f, 90f, 90f);
                body.AddLine(2.8f, 15.4f, 2.8f, 11.2f);
                body.AddArc(2.8f, 8.8f, 4.8f, 4.8f, 180f, 90f);
                body.AddLine(5.2f, 8.8f, 18.8f, 8.8f);
                body.AddArc(16.4f, 8.8f, 4.8f, 4.8f, 270f, 90f);
                body.AddLine(21.2f, 11.2f, 21.2f, 15.4f);
                body.AddArc(16.4f, 13.0f, 4.8f, 4.8f, 0f, 90f);
                body.AddLine(18.8f, 17.8f, 17.6f, 17.8f);
                g.DrawPath(pen, body);

                DrawRoundedRect(g, pen, 6.6f, 14.0f, 10.8f, 7.2f, 1.6f);
                g.FillEllipse(brush, 16.6f, 11.0f, 1.9f, 1.9f);
                break;
            }

            case IconKind.ThumbsUp:
            {
                using var thumb = new GraphicsPath();
                thumb.AddLine(7f, 10f, 2f, 10f);
                thumb.AddLine(2f, 10f, 2f, 22f);
                thumb.AddLine(2f, 22f, 17.5f, 22f);
                thumb.AddLine(17.5f, 22f, 19.83f, 14f);
                thumb.AddLine(19.83f, 14f, 14f, 14f);
                thumb.AddLine(14f, 14f, 15f, 5.88f);
                thumb.AddLine(15f, 5.88f, 12f, 2f);
                thumb.AddLine(12f, 2f, 10.76f, 8.89f);
                thumb.AddLine(10.76f, 8.89f, 7f, 10f);
                thumb.CloseFigure();
                g.DrawPath(pen, thumb);
                g.DrawLine(pen, 7f, 10f, 7f, 22f);
                break;
            }

            case IconKind.Settings:
            {
                // Crisp symmetric 6-tooth Lucide-inspired gear (no cardinal spline wobble).
                g.DrawEllipse(pen, 8.8f, 8.8f, 6.4f, 6.4f);
                using var gear = new GraphicsPath();
                const int teeth = 6;
                const float cx = 12f;
                const float cy = 12f;
                const float rOuter = 9.7f;
                const float rInner = 7.2f;
                const float tipHalfDeg = 13f;
                const float valleyHalfDeg = 18f;
                for (var i = 0; i < teeth; i++)
                {
                    var centerDeg = -90f + i * (360f / teeth);
                    var startValleyDeg = centerDeg - valleyHalfDeg;
                    var startTipDeg = centerDeg - tipHalfDeg;
                    var endTipDeg = centerDeg + tipHalfDeg;
                    var endValleyDeg = centerDeg + valleyHalfDeg;

                    var a0 = startValleyDeg * (MathF.PI / 180f);
                    var a1 = startTipDeg * (MathF.PI / 180f);
                    var a2 = endTipDeg * (MathF.PI / 180f);
                    var a3 = endValleyDeg * (MathF.PI / 180f);

                    var p0 = new PointF(cx + MathF.Cos(a0) * rInner, cy + MathF.Sin(a0) * rInner);
                    var p1 = new PointF(cx + MathF.Cos(a1) * rOuter, cy + MathF.Sin(a1) * rOuter);
                    var p2 = new PointF(cx + MathF.Cos(a2) * rOuter, cy + MathF.Sin(a2) * rOuter);
                    var p3 = new PointF(cx + MathF.Cos(a3) * rInner, cy + MathF.Sin(a3) * rInner);

                    gear.AddLine(p0, p1);
                    gear.AddLine(p1, p2);
                    gear.AddLine(p2, p3);
                    gear.AddArc(
                        cx - rInner,
                        cy - rInner,
                        rInner * 2f,
                        rInner * 2f,
                        endValleyDeg,
                        (360f / teeth) - valleyHalfDeg * 2f);
                }
                gear.CloseFigure();
                g.DrawPath(pen, gear);
                break;
            }

            case IconKind.ThemeDefault:
            {
                // Exact Lucide moon silhouette: 270 deg outer arc (r=9) + 180 deg inner cutout (r=9/sqrt(2)).
                using var moon = new GraphicsPath();
                moon.AddArc(3f, 3f, 18f, 18f, 0f, 270f);
                const float rInner = 6.363961f;
                moon.AddArc(16.5f - rInner, 7.5f - rInner, rInner * 2f, rInner * 2f, 225f, -180f);
                moon.CloseFigure();
                g.DrawPath(pen, moon);
                break;
            }

            case IconKind.ThemeGray:
            {
                g.DrawEllipse(pen, 3f, 3f, 18f, 18f);
                using var half = new GraphicsPath();
                half.AddArc(3.9f, 3.9f, 16.2f, 16.2f, 90f, 180f);
                half.CloseFigure();
                g.FillPath(brush, half);
                break;
            }

            case IconKind.ThemeLight:
            {
                g.DrawEllipse(pen, 7.6f, 7.6f, 8.8f, 8.8f);
                for (var i = 0; i < 8; i++)
                {
                    var angle = Math.PI * i / 4.0;
                    var x1 = 12f + (float)Math.Cos(angle) * 7.6f;
                    var y1 = 12f + (float)Math.Sin(angle) * 7.6f;
                    var x2 = 12f + (float)Math.Cos(angle) * 9.8f;
                    var y2 = 12f + (float)Math.Sin(angle) * 9.8f;
                    g.DrawLine(pen, x1, y1, x2, y2);
                }
                break;
            }

            case IconKind.Close:
                g.DrawLine(pen, 6f, 6f, 18f, 18f);
                g.DrawLine(pen, 18f, 6f, 6f, 18f);
                break;

            case IconKind.PreviousPage:
            case IconKind.ChevronLeft:
                g.DrawLines(pen, [new PointF(15f, 6f), new PointF(9f, 12f), new PointF(15f, 18f)]);
                break;

            case IconKind.NextPage:
            case IconKind.ChevronRight:
                g.DrawLines(pen, [new PointF(9f, 6f), new PointF(15f, 12f), new PointF(9f, 18f)]);
                break;

            case IconKind.ChevronsRight:
                g.DrawLines(pen, [new PointF(6f, 17f), new PointF(11f, 12f), new PointF(6f, 7f)]);
                g.DrawLines(pen, [new PointF(13f, 17f), new PointF(18f, 12f), new PointF(13f, 7f)]);
                break;

            case IconKind.ChevronUp:
                g.DrawLines(pen, [new PointF(6f, 15f), new PointF(12f, 9f), new PointF(18f, 15f)]);
                break;

            case IconKind.ChevronDown:
                g.DrawLines(pen, [new PointF(6f, 9f), new PointF(12f, 15f), new PointF(18f, 9f)]);
                break;

            case IconKind.ArrowRight:
                g.DrawLine(pen, 5f, 12f, 19f, 12f);
                g.DrawLines(pen, [new PointF(13f, 6f), new PointF(19f, 12f), new PointF(13f, 18f)]);
                break;

            case IconKind.Dots:
                g.FillEllipse(brush, 3.8f, 10.4f, 3.2f, 3.2f);
                g.FillEllipse(brush, 10.4f, 10.4f, 3.2f, 3.2f);
                g.FillEllipse(brush, 17.0f, 10.4f, 3.2f, 3.2f);
                break;

            case IconKind.Plus:
                g.DrawLine(pen, 5f, 12f, 19f, 12f);
                g.DrawLine(pen, 12f, 5f, 12f, 19f);
                break;

            case IconKind.Check:
                g.DrawLines(pen, [new PointF(4.8f, 12.6f), new PointF(9.6f, 17.4f), new PointF(19.2f, 7.2f)]);
                break;

            case IconKind.Undo:
            {
                // Lucide undo-2: curved return arrow pointing left.
                g.DrawLines(pen, [new PointF(9f, 14f), new PointF(4f, 9f), new PointF(9f, 4f)]);
                using var path = new GraphicsPath();
                path.AddLine(4f, 9f, 14.5f, 9f);
                path.AddArc(9.0f, 9f, 11.0f, 11.0f, 270f, 180f);
                path.AddLine(14.5f, 20f, 11f, 20f);
                g.DrawPath(pen, path);
                break;
            }

            case IconKind.Redo:
            {
                // Lucide redo-2: exact horizontal mirror of Undo.
                g.DrawLines(pen, [new PointF(15f, 14f), new PointF(20f, 9f), new PointF(15f, 4f)]);
                using var path = new GraphicsPath();
                path.AddLine(20f, 9f, 9.5f, 9f);
                path.AddArc(4.0f, 9f, 11.0f, 11.0f, 270f, -180f);
                path.AddLine(9.5f, 20f, 13f, 20f);
                g.DrawPath(pen, path);
                break;
            }

            case IconKind.Cut:
                // Lucide scissors.
                g.DrawEllipse(pen, 3f, 3.2f, 5.6f, 5.6f);
                g.DrawEllipse(pen, 3f, 15.2f, 5.6f, 5.6f);
                g.DrawLine(pen, 7.8f, 7.8f, 20f, 20f);
                g.DrawLine(pen, 7.8f, 16.2f, 12.2f, 11.8f);
                g.DrawLine(pen, 14.8f, 9.2f, 20f, 4f);
                break;

            case IconKind.Paste:
            {
                // Lucide clipboard-list.
                DrawRoundedRect(g, pen, 8.2f, 2.4f, 7.6f, 3.8f, 1.3f);
                using var board = new GraphicsPath();
                board.AddLine(8.2f, 4.3f, 6.2f, 4.3f);
                board.AddArc(4f, 4.3f, 4.4f, 4.4f, 270f, -90f);
                board.AddLine(4f, 6.5f, 4f, 19.4f);
                board.AddArc(4f, 17.2f, 4.4f, 4.4f, 180f, -90f);
                board.AddLine(6.2f, 21.6f, 17.8f, 21.6f);
                board.AddArc(15.6f, 17.2f, 4.4f, 4.4f, 90f, -90f);
                board.AddLine(20f, 19.4f, 20f, 6.5f);
                board.AddArc(15.6f, 4.3f, 4.4f, 4.4f, 0f, -90f);
                board.AddLine(17.8f, 4.3f, 15.8f, 4.3f);
                g.DrawPath(pen, board);
                g.DrawLine(thinPen, 8.4f, 11.4f, 15.6f, 11.4f);
                g.DrawLine(thinPen, 8.4f, 15.6f, 13.4f, 15.6f);
                break;
            }

            case IconKind.SelectAll:
                DrawCornerBracket(g, pen, 3f, 7.8f, 3f, 3f, 7.8f, 3f);
                DrawCornerBracket(g, pen, 16.2f, 3f, 21f, 3f, 21f, 7.8f);
                DrawCornerBracket(g, pen, 3f, 16.2f, 3f, 21f, 7.8f, 21f);
                DrawCornerBracket(g, pen, 16.2f, 21f, 21f, 21f, 21f, 16.2f);
                g.DrawLine(thinPen, 7.8f, 9.2f, 16.2f, 9.2f);
                g.DrawLine(thinPen, 7.8f, 14.8f, 14.0f, 14.8f);
                break;

            case IconKind.Delete:
            {
                // Lucide trash-2.
                g.DrawLine(pen, 3.6f, 6.4f, 20.4f, 6.4f);
                using var lid = new GraphicsPath();
                lid.AddLine(8.6f, 6.4f, 8.6f, 4.6f);
                lid.AddArc(8.6f, 3.0f, 3.2f, 3.2f, 180f, 90f);
                lid.AddLine(10.2f, 3.0f, 13.8f, 3.0f);
                lid.AddArc(12.2f, 3.0f, 3.2f, 3.2f, 270f, 90f);
                lid.AddLine(15.4f, 4.6f, 15.4f, 6.4f);
                g.DrawPath(pen, lid);
                using var bin = new GraphicsPath();
                bin.AddLine(5.6f, 6.4f, 6.6f, 19.2f);
                bin.AddArc(6.6f, 17.0f, 4.0f, 4.0f, 180f, -90f);
                bin.AddLine(8.6f, 21.0f, 15.4f, 21.0f);
                bin.AddArc(13.4f, 17.0f, 4.0f, 4.0f, 90f, -90f);
                bin.AddLine(17.4f, 19.2f, 18.4f, 6.4f);
                g.DrawPath(pen, bin);
                g.DrawLine(thinPen, 10.2f, 10.8f, 10.2f, 16.8f);
                g.DrawLine(thinPen, 13.8f, 10.8f, 13.8f, 16.8f);
                break;
            }

            case IconKind.Sliders:
                g.DrawLine(pen, 4f, 6.5f, 20f, 6.5f);
                g.FillEllipse(brush, 12.6f, 4.4f, 4.2f, 4.2f);
                g.DrawLine(pen, 4f, 12f, 20f, 12f);
                g.FillEllipse(brush, 7.2f, 9.9f, 4.2f, 4.2f);
                g.DrawLine(pen, 4f, 17.5f, 20f, 17.5f);
                g.FillEllipse(brush, 14.4f, 15.4f, 4.2f, 4.2f);
                break;

            case IconKind.Palette:
                g.DrawEllipse(pen, 3f, 3f, 18f, 18f);
                g.FillEllipse(brush, 7.4f, 7.4f, 2.7f, 2.7f);
                g.FillEllipse(brush, 13.9f, 7.4f, 2.7f, 2.7f);
                g.FillEllipse(brush, 10.6f, 13.9f, 2.7f, 2.7f);
                break;

            case IconKind.Gauge:
                g.DrawArc(pen, 3.2f, 4.4f, 17.6f, 17.6f, 180f, 180f);
                g.DrawLine(pen, 12f, 14.6f, 17.2f, 9.6f);
                g.FillEllipse(brush, 10.5f, 13.1f, 3.0f, 3.0f);
                break;

            case IconKind.Shield:
            {
                using var shield = new GraphicsPath();
                shield.AddBezier(12f, 2.4f, 15.2f, 4.2f, 17.8f, 4.8f, 19.6f, 5.2f);
                shield.AddLine(19.6f, 5.2f, 19.6f, 11.4f);
                shield.AddBezier(19.6f, 16.4f, 16.4f, 19.6f, 12f, 21.6f, 12f, 21.6f);
                shield.AddBezier(12f, 21.6f, 7.6f, 19.6f, 4.4f, 16.4f, 4.4f, 11.4f);
                shield.AddLine(4.4f, 11.4f, 4.4f, 5.2f);
                shield.AddBezier(6.2f, 4.8f, 8.8f, 4.2f, 12f, 2.4f, 12f, 2.4f);
                shield.CloseFigure();
                g.DrawPath(pen, shield);
                break;
            }

            case IconKind.Reload:
                // Clean Lucide rotate-cw refresh glyph with matched tangent head.
                g.DrawArc(pen, 4f, 4f, 16f, 16f, -15f, 298f);
                g.DrawLines(pen, [new PointF(20.6f, 3.6f), new PointF(19.7f, 8.2f), new PointF(15.2f, 7.6f)]);
                break;

            case IconKind.Info:
                g.DrawEllipse(pen, 3f, 3f, 18f, 18f);
                g.DrawLine(pen, 12f, 11.2f, 12f, 16.8f);
                g.FillEllipse(brush, 10.75f, 6.8f, 2.5f, 2.5f);
                break;

            case IconKind.Lock:
                DrawRoundedRect(g, pen, 4.2f, 10.8f, 15.6f, 10.4f, 2.4f);
                g.DrawArc(pen, 7.4f, 3.0f, 9.2f, 9.2f, 180f, 180f);
                g.DrawLine(pen, 7.4f, 7.6f, 7.4f, 10.8f);
                g.DrawLine(pen, 16.6f, 7.6f, 16.6f, 10.8f);
                g.FillEllipse(brush, 10.7f, 14.7f, 2.6f, 2.6f);
                break;

            case IconKind.Document:
            {
                using var doc = new GraphicsPath();
                doc.AddArc(4.6f, 2.4f, 4.4f, 4.4f, 180f, 90f);
                doc.AddLine(6.8f, 2.4f, 14.2f, 2.4f);
                doc.AddLine(14.2f, 2.4f, 19.4f, 7.6f);
                doc.AddLine(19.4f, 7.6f, 19.4f, 19.4f);
                doc.AddArc(15.0f, 17.2f, 4.4f, 4.4f, 0f, 90f);
                doc.AddLine(17.2f, 21.6f, 6.8f, 21.6f);
                doc.AddArc(4.6f, 17.2f, 4.4f, 4.4f, 90f, 90f);
                doc.CloseFigure();
                g.DrawPath(pen, doc);
                g.DrawLines(thinPen, [new PointF(14.0f, 2.6f), new PointF(14.0f, 7.8f), new PointF(19.2f, 7.8f)]);
                break;
            }

            case IconKind.Gem:
            {
                using var gem = new GraphicsPath();
                gem.AddLines([
                    new PointF(6.2f, 3.6f),
                    new PointF(17.8f, 3.6f),
                    new PointF(21.4f, 9.2f),
                    new PointF(12f, 20.4f),
                    new PointF(2.6f, 9.2f),
                ]);
                gem.CloseFigure();
                g.DrawPath(pen, gem);
                g.DrawLine(thinPen, 2.8f, 9.2f, 21.2f, 9.2f);
                g.DrawLine(thinPen, 8.6f, 3.8f, 12f, 20.2f);
                g.DrawLine(thinPen, 15.4f, 3.8f, 12f, 20.2f);
                break;
            }

            case IconKind.BookOpen:
            {
                using var leftPage = new GraphicsPath();
                leftPage.AddLine(12f, 6.2f, 12f, 20.2f);
                leftPage.AddBezier(10.0f, 19.0f, 6.8f, 18.6f, 4.2f, 18.6f, 3.2f, 18.8f);
                leftPage.AddLine(3.2f, 18.8f, 3.2f, 4.8f);
                leftPage.AddBezier(4.2f, 4.4f, 8.0f, 4.2f, 10.6f, 4.9f, 12f, 6.2f);
                g.DrawPath(pen, leftPage);

                using var rightPage = new GraphicsPath();
                rightPage.AddLine(12f, 6.2f, 12f, 20.2f);
                rightPage.AddBezier(14.0f, 19.0f, 17.2f, 18.6f, 19.8f, 18.6f, 20.8f, 18.8f);
                rightPage.AddLine(20.8f, 18.8f, 20.8f, 4.8f);
                rightPage.AddBezier(19.8f, 4.4f, 16.0f, 4.2f, 13.4f, 4.9f, 12f, 6.2f);
                g.DrawPath(pen, rightPage);
                break;
            }

            case IconKind.GitHub:
                g.DrawArc(pen, 3f, 3f, 18f, 18f, 122f, 296f);
                g.DrawLines(pen, [
                    new PointF(9.0f, 20.0f),
                    new PointF(9.0f, 16.2f),
                    new PointF(7.2f, 14.4f),
                    new PointF(7.8f, 9.2f),
                    new PointF(10.2f, 10.8f),
                    new PointF(13.8f, 10.8f),
                    new PointF(16.2f, 9.2f),
                    new PointF(16.8f, 14.4f),
                    new PointF(15.0f, 16.2f),
                    new PointF(15.0f, 20.0f),
                ]);
                break;

            case IconKind.Bug:
                g.DrawEllipse(pen, 6.8f, 7.6f, 10.4f, 12.6f);
                g.DrawArc(pen, 8.4f, 3.4f, 7.2f, 6.0f, 180f, 180f);
                g.DrawLine(thinPen, 12f, 7.8f, 12f, 20.0f);
                g.DrawLine(pen, 3.2f, 10.8f, 6.8f, 12.0f);
                g.DrawLine(pen, 20.8f, 10.8f, 17.2f, 12.0f);
                g.DrawLine(pen, 3.2f, 16.6f, 7.2f, 15.2f);
                g.DrawLine(pen, 20.8f, 16.6f, 16.8f, 15.2f);
                break;

            case IconKind.Tag:
            {
                using var tag = new GraphicsPath();
                tag.AddArc(3.4f, 3.4f, 4.0f, 4.0f, 180f, 90f);
                tag.AddLine(5.4f, 3.4f, 12.4f, 3.4f);
                tag.AddLine(12.4f, 3.4f, 20.6f, 11.6f);
                tag.AddBezier(21.4f, 12.4f, 21.4f, 13.6f, 20.6f, 14.4f, 20.6f, 14.4f);
                tag.AddLine(20.6f, 14.4f, 14.4f, 20.6f);
                tag.AddBezier(13.6f, 21.4f, 12.4f, 21.4f, 11.6f, 20.6f, 11.6f, 20.6f);
                tag.AddLine(11.6f, 20.6f, 3.4f, 12.4f);
                tag.CloseFigure();
                g.DrawPath(pen, tag);
                g.FillEllipse(brush, 7.0f, 7.0f, 2.8f, 2.8f);
                break;
            }

            case IconKind.Heart:
            {
                using var heart = new GraphicsPath();
                heart.AddBezier(12f, 5.0f, 13.5f, 3.5f, 14.74f, 3.0f, 16.5f, 3.0f);
                heart.AddBezier(16.5f, 3.0f, 19.54f, 3.0f, 22.0f, 5.46f, 22.0f, 8.5f);
                heart.AddBezier(22.0f, 8.5f, 22.0f, 10.79f, 20.49f, 12.54f, 19.0f, 14.0f);
                heart.AddLine(19.0f, 14.0f, 12.0f, 21.0f);
                heart.AddLine(12.0f, 21.0f, 5.0f, 14.0f);
                heart.AddBezier(5.0f, 14.0f, 3.51f, 12.54f, 2.0f, 10.79f, 2.0f, 8.5f);
                heart.AddBezier(2.0f, 8.5f, 2.0f, 5.46f, 4.46f, 3.0f, 7.5f, 3.0f);
                heart.AddBezier(7.5f, 3.0f, 9.26f, 3.0f, 10.5f, 3.5f, 12.0f, 5.0f);
                heart.CloseFigure();
                g.FillPath(brush, heart);
                break;
            }

            case IconKind.Star:
            case IconKind.StarFilled:
            {
                PointF[] points =
                [
                    new(12f, 2.4f), new(14.9f, 8.2f), new(21.3f, 9.1f), new(16.7f, 13.6f), new(17.8f, 20.0f),
                    new(12f, 17.0f), new(6.2f, 20.0f), new(7.3f, 13.6f), new(2.7f, 9.1f), new(9.1f, 8.2f),
                ];
                if (kind == IconKind.StarFilled)
                {
                    g.FillPolygon(brush, points);
                }
                else
                {
                    g.DrawPolygon(pen, points);
                }
                break;
            }

            case IconKind.Help:
                g.DrawEllipse(pen, 3f, 3f, 18f, 18f);
                g.DrawArc(pen, 8.8f, 6.6f, 6.4f, 5.4f, 180f, 235f);
                g.DrawLine(pen, 12f, 12.2f, 12f, 14.0f);
                g.FillEllipse(brush, 10.75f, 16.2f, 2.5f, 2.5f);
                break;

            case IconKind.Keyboard:
                DrawRoundedRect(g, pen, 2.4f, 5.6f, 19.2f, 12.8f, 2.4f);
                g.FillEllipse(brush, 5.6f, 8.8f, 2.0f, 2.0f);
                g.FillEllipse(brush, 9.4f, 8.8f, 2.0f, 2.0f);
                g.FillEllipse(brush, 13.2f, 8.8f, 2.0f, 2.0f);
                g.FillEllipse(brush, 16.8f, 8.8f, 2.0f, 2.0f);
                g.FillEllipse(brush, 5.6f, 13.2f, 2.0f, 2.0f);
                g.DrawLine(thinPen, 9.2f, 14.2f, 14.8f, 14.2f);
                g.FillEllipse(brush, 16.8f, 13.2f, 2.0f, 2.0f);
                break;

            case IconKind.Recent:
                g.DrawEllipse(pen, 3f, 3f, 18f, 18f);
                g.DrawLine(pen, 12f, 6.8f, 12f, 12f);
                g.DrawLine(pen, 12f, 12f, 15.8f, 14.4f);
                break;

            case IconKind.ShowHide:
                DrawRoundedRect(g, pen, 3f, 4.4f, 18f, 15.2f, 2.4f);
                g.DrawLine(pen, 3.2f, 9.2f, 20.8f, 9.2f);
                break;

            case IconKind.Exit:
            {
                using var door = new GraphicsPath();
                door.AddLine(10.0f, 3.6f, 6.0f, 3.6f);
                door.AddArc(3.6f, 3.6f, 4.4f, 4.4f, 270f, -90f);
                door.AddLine(3.6f, 5.8f, 3.6f, 18.2f);
                door.AddArc(3.6f, 16.0f, 4.4f, 4.4f, 180f, -90f);
                door.AddLine(6.0f, 20.4f, 10.0f, 20.4f);
                g.DrawPath(pen, door);
                g.DrawLine(pen, 9.4f, 12f, 20.2f, 12f);
                g.DrawLines(pen, [new PointF(15.6f, 7.6f), new PointF(20.2f, 12f), new PointF(15.6f, 16.4f)]);
                break;
            }

            case IconKind.Pin:
                g.DrawLine(pen, 7.2f, 3.8f, 16.8f, 3.8f);
                g.DrawLines(pen, [
                    new PointF(8.6f, 3.8f),
                    new PointF(6.6f, 13.0f),
                    new PointF(17.4f, 13.0f),
                    new PointF(15.4f, 3.8f),
                ]);
                g.DrawLine(pen, 12f, 13.0f, 12f, 20.8f);
                break;

            case IconKind.TrayMinimize:
            {
                using var tray = new GraphicsPath();
                tray.AddLine(3.8f, 15.2f, 3.8f, 18.0f);
                tray.AddArc(3.8f, 15.8f, 4.4f, 4.4f, 180f, -90f);
                tray.AddLine(6.0f, 20.2f, 18.0f, 20.2f);
                tray.AddArc(15.8f, 15.8f, 4.4f, 4.4f, 90f, -90f);
                tray.AddLine(20.2f, 18.0f, 20.2f, 15.2f);
                g.DrawPath(pen, tray);
                g.DrawLine(pen, 12f, 3.6f, 12f, 15.2f);
                g.DrawLines(pen, [new PointF(7.6f, 10.8f), new PointF(12f, 15.2f), new PointF(16.4f, 10.8f)]);
                break;
            }

            case IconKind.Power:
                g.DrawArc(pen, 4.2f, 4.8f, 15.6f, 15.6f, -52f, 284f);
                g.DrawLine(pen, 12f, 2.8f, 12f, 11.4f);
                break;

            case IconKind.PageExtract:
            {
                // Lucide file-output silhouette: page on the left with outgoing arrow.
                using var doc = new GraphicsPath();
                doc.AddArc(3.4f, 3.0f, 3.4f, 3.4f, 180f, 90f);
                doc.AddLine(5.1f, 3.0f, 11.6f, 3.0f);
                doc.AddLine(11.6f, 3.0f, 15.6f, 7.0f);
                doc.AddLine(15.6f, 7.0f, 15.6f, 9.4f);
                g.DrawPath(pen, doc);
                g.DrawLines(thinPen, [new PointF(11.4f, 3.2f), new PointF(11.4f, 7.2f), new PointF(15.4f, 7.2f)]);

                using var lower = new GraphicsPath();
                lower.AddLine(15.6f, 16.6f, 15.6f, 19.2f);
                lower.AddArc(12.2f, 17.6f, 3.4f, 3.4f, 0f, 90f);
                lower.AddLine(13.9f, 21.0f, 5.1f, 21.0f);
                lower.AddArc(3.4f, 17.6f, 3.4f, 3.4f, 90f, 90f);
                lower.AddLine(3.4f, 19.3f, 3.4f, 4.7f);
                g.DrawPath(pen, lower);

                g.DrawLine(pen, 10.6f, 13.0f, 20.6f, 13.0f);
                g.DrawLines(pen, [new PointF(17.4f, 9.8f), new PointF(20.6f, 13.0f), new PointF(17.4f, 16.2f)]);
                break;
            }
        }

        g.Restore(state);
        return true;
    }

    private static void DrawRoundedRect(Graphics g, Pen pen, float x, float y, float w, float h, float r)
    {
        var d = Math.Min(Math.Min(w, h), r * 2f);
        if (d <= 0.1f)
        {
            g.DrawRectangle(pen, x, y, w, h);
            return;
        }
        using var path = new GraphicsPath();
        path.AddArc(x, y, d, d, 180f, 90f);
        path.AddArc(x + w - d, y, d, d, 270f, 90f);
        path.AddArc(x + w - d, y + h - d, d, d, 0f, 90f);
        path.AddArc(x, y + h - d, d, d, 90f, 90f);
        path.CloseFigure();
        g.DrawPath(pen, path);
    }

    private static void DrawCornerBracket(Graphics g, Pen pen, float x1, float y1, float cx, float cy, float x2, float y2)
    {
        using var path = new GraphicsPath();
        path.AddLine(x1, y1, cx, cy);
        path.AddLine(cx, cy, x2, y2);
        g.DrawPath(pen, path);
    }
}

/// <summary>Icons available to custom-painted controls.</summary>
public enum IconKind
{
    None,
    Open,
    ZoomIn,
    ZoomOut,
    FitWidth,
    FitPage,
    RotateLeft,
    RotateRight,
    ThemeDefault,
    ThemeGray,
    ThemeLight,
    Close,
    PreviousPage,
    NextPage,
    ChevronUp,
    ChevronDown,
    ChevronLeft,
    ChevronRight,
    ChevronsRight,
    ArrowRight,
    Search,
    SidePanel,
    Copy,
    Minimize,
    Maximize,
    Restore,
    Undo,
    Redo,
    Cut,
    Paste,
    SelectAll,
    Delete,
    Print,
    Settings,
    ThumbsUp,
    Dots,
    Sliders,
    Palette,
    Gauge,
    Shield,
    Hand,
    TextCursor,
    Reload,
    Info,
    Lock,
    SinglePage,
    ContinuousPage,
    TwoPages,
    InvertColors,
    Plus,
    Document,
    Check,
    Highlight,
    Bookmark,
    BookmarkFilled,
    Gem,
    BookOpen,
    GitHub,
    Bug,
    Tag,
    Heart,
    Star,
    StarFilled,
    Help,
    Keyboard,
    Recent,
    ShowHide,
    Exit,
    Pin,
    TrayMinimize,
    Power,
    Save,
    Merge,
    PageExtract,
}
