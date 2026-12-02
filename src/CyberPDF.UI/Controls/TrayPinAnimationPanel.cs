using System.Diagnostics;
using System.Drawing.Drawing2D;
using CyberPDF.UI.Theming;

namespace CyberPDF.UI.Controls;

/// <summary>
/// Custom-painted 5.2-second animated diagram showing how to drag CyberPDF from
/// Windows' overflow flyout onto the visible taskbar, with a static fallback
/// when OS UI animations are turned off.
/// </summary>
internal sealed class TrayPinAnimationPanel : Panel
{
    private const double CycleSeconds = 5.2;
    private readonly System.Windows.Forms.Timer _timer;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly Image? _appIcon;
    private readonly bool _ownsIcon;

    public TrayPinAnimationPanel(Image? sharedIcon = null)
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint
            | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw
            | ControlStyles.UserPaint,
            true);

        if (sharedIcon != null)
        {
            _appIcon = sharedIcon;
        }
        else
        {
            _appIcon = LoadEmbeddedAppIcon();
            _ownsIcon = _appIcon != null;
        }

        _timer = new System.Windows.Forms.Timer { Interval = 33 };
        _timer.Tick += (_, _) => Invalidate();
        if (SystemInformation.UIEffectsEnabled)
        {
            _timer.Start();
        }
    }

    internal static Image? LoadEmbeddedAppIcon()
    {
        try
        {
            using var stream = typeof(TrayPinAnimationPanel).Assembly
                .GetManifestResourceStream("CyberPDF.UI.Assets.CyberPDF.png");
            return stream != null ? Image.FromStream(stream) : null;
        }
        catch
        {
            return null;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _timer.Stop();
            _timer.Dispose();
            if (_ownsIcon)
            {
                _appIcon?.Dispose();
            }
        }
        base.Dispose(disposing);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        ThemePainter.PrepareHighQuality(g);

        var scale = Math.Max(1f, Math.Min(Width / 336f, Height / 114f));
        float S(float v) => v * scale;
        int Si(float v) => (int)Math.Round(v * scale);

        var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
        ThemePainter.FillRounded(g, bounds, Si(10), Theme.Canvas);
        ThemePainter.DrawRounded(g, bounds, Si(10), Theme.Border);

        var animated = SystemInformation.UIEffectsEnabled;
        var p = animated ? (_clock.Elapsed.TotalSeconds % CycleSeconds) / CycleSeconds : 0.72;

        // Taskbar at bottom of stage
        var taskbarY = Height - Si(34);
        var taskbarRect = new Rectangle(1, taskbarY, Width - 2, Si(33));
        using (var tbBrush = new SolidBrush(Theme.Surface))
        {
            g.FillRectangle(tbBrush, taskbarRect);
        }
        using (var tbLine = new Pen(Theme.Border))
        {
            g.DrawLine(tbLine, 1, taskbarY, Width - 2, taskbarY);
        }

        // Chevron button (x = 72)
        var chevronActive = animated && p >= 0.08 && p <= 0.18;
        var chevRect = new Rectangle(Si(72), taskbarY + Si(6), Si(22), Si(22));
        var chevBg = chevronActive ? Color.FromArgb(42, Theme.Accent) : Theme.SurfaceAlt;
        var chevBorder = chevronActive ? Theme.Accent : Theme.Border;
        ThemePainter.FillRounded(g, chevRect, Si(6), chevBg);
        ThemePainter.DrawRounded(g, chevRect, Si(6), chevBorder);
        using (var chevPen = new Pen(chevronActive ? Theme.Text : Theme.TextMuted, 1.5f * scale)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round,
        })
        {
            var cx = chevRect.X + chevRect.Width / 2f;
            var cy = chevRect.Y + chevRect.Height / 2f;
            g.DrawLines(chevPen, [
                new PointF(cx - S(3.5f), cy + S(1.5f)),
                new PointF(cx, cy - S(2f)),
                new PointF(cx + S(3.5f), cy + S(1.5f)),
            ]);
        }

        // Target pinned slot on taskbar (x = 144)
        var slotActive = !animated || (p >= 0.36 && p <= 0.92);
        var slotRect = new Rectangle(Si(144), taskbarY + Si(4), Si(26), Si(26));
        if (slotActive)
        {
            ThemePainter.FillRounded(g, slotRect, Si(7), Color.FromArgb(p >= 0.62 ? 28 : 42, Theme.Accent));
            ThemePainter.DrawRounded(g, slotRect, Si(7), Theme.Accent, 1.4f);
        }
        else
        {
            using var dashPath = ThemePainter.RoundedRect(slotRect, Si(7));
            using var dashPen = new Pen(Color.FromArgb(115, Theme.Accent), 1.3f)
            {
                DashStyle = DashStyle.Dash,
            };
            g.DrawPath(dashPen, dashPath);
        }

        // Right taskbar indicators + clock block
        using (var pillBrush = new SolidBrush(Theme.BorderStrong))
        {
            var rX = Width - Si(78);
            g.FillRectangle(pillBrush, rX, taskbarY + Si(14), Si(12), Si(5));
            g.FillRectangle(pillBrush, rX + Si(16), taskbarY + Si(14), Si(8), Si(5));
        }
        ThemePainter.FillRounded(g, new Rectangle(Width - Si(46), taskbarY + Si(11), Si(34), Si(12)), Si(4), Theme.Border);

        // Overflow flyout panel
        var flyoutAlpha = !animated ? 0.75 : WindowPulse(p, 0.10, 0.16, 0.62, 0.70);
        if (flyoutAlpha > 0.01)
        {
            var alpha = (int)Math.Round(255 * flyoutAlpha);
            var liftY = (int)Math.Round(S(6) * (1.0 - Math.Min(1.0, Math.Max(0.0, (p - 0.10) / 0.06))));
            var flyoutRect = new Rectangle(Si(24), Si(10) + (animated ? liftY : 0), Si(108), Si(60));
            ThemePainter.FillRounded(g, flyoutRect, Si(9), Color.FromArgb(alpha, Theme.Surface));
            ThemePainter.DrawRounded(g, flyoutRect, Si(9), Color.FromArgb(alpha, Theme.BorderStrong));

            for (var row = 0; row < 2; row++)
            {
                for (var col = 0; col < 3; col++)
                {
                    if (row == 1 && col == 2) continue;
                    var dotRect = new Rectangle(
                        flyoutRect.X + Si(11) + col * Si(32),
                        flyoutRect.Y + Si(10) + row * Si(24),
                        Si(16),
                        Si(16));
                    if (row == 0 && col == 1)
                    {
                        using var ghostPen = new Pen(Color.FromArgb((int)(alpha * 0.45), Theme.Accent), 1f)
                        {
                            DashStyle = DashStyle.Dash,
                        };
                        using var gp = ThemePainter.RoundedRect(dotRect, Si(4));
                        g.DrawPath(ghostPen, gp);
                    }
                    else
                    {
                        ThemePainter.FillRounded(g, dotRect, Si(4), Color.FromArgb(alpha, Theme.SurfaceAlt));
                        ThemePainter.DrawRounded(g, dotRect, Si(4), Color.FromArgb(alpha, Theme.Border));
                    }
                }
            }
        }

        // Moving CyberPDF icon
        var iconAlpha = !animated ? 1.0 : WindowPulse(p, 0.13, 0.18, 0.90, 0.96);
        if (iconAlpha > 0.01)
        {
            var startX = S(67);
            var startY = S(20);
            var endX = S(147);
            var endY = taskbarY + S(7);
            double moveT = 1.0;
            if (animated)
            {
                if (p <= 0.29) moveT = 0.0;
                else if (p >= 0.57) moveT = 1.0;
                else moveT = EaseOutCubic((p - 0.29) / (0.57 - 0.29));
            }
            var iconX = (int)Math.Round(startX + (endX - startX) * moveT);
            var iconY = (int)Math.Round(startY + (endY - startY) * moveT);
            var alpha = (int)Math.Round(255 * iconAlpha);
            var tileRect = new Rectangle(iconX, iconY, Si(20), Si(20));
            ThemePainter.FillRounded(g, tileRect, Si(5), Color.FromArgb(alpha, Theme.Surface));
            ThemePainter.DrawRounded(g, tileRect, Si(5), Color.FromArgb((int)(alpha * 0.7), Theme.Accent));
            if (_appIcon != null)
            {
                g.DrawImage(_appIcon, new Rectangle(iconX + Si(2.5f), iconY + Si(2.5f), Si(15), Si(15)));
            }
        }

        // Checkmark badge once pinned
        var checkAlpha = !animated ? 1.0 : WindowPulse(p, 0.58, 0.64, 0.89, 0.95);
        if (checkAlpha > 0.01)
        {
            var alpha = (int)Math.Round(255 * checkAlpha);
            var badgeRect = new Rectangle(slotRect.Right - Si(9), slotRect.Top - Si(3), Si(13), Si(13));
            using var badgeBrush = new SolidBrush(Color.FromArgb(alpha, Theme.Accent));
            using var badgePen = new Pen(Color.FromArgb(alpha, Theme.Bg), 1.5f);
            g.FillEllipse(badgeBrush, badgeRect);
            g.DrawEllipse(badgePen, badgeRect);
            using var ckPen = new Pen(Color.FromArgb(alpha, Theme.AccentText), 1.7f * scale)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round,
            };
            g.DrawLines(ckPen, [
                new PointF(badgeRect.X + S(3.2f), badgeRect.Y + S(6.6f)),
                new PointF(badgeRect.X + S(5.5f), badgeRect.Y + S(9.0f)),
                new PointF(badgeRect.X + S(9.8f), badgeRect.Y + S(4.0f)),
            ]);
        }

        // Pointer cursor
        if (animated && p >= 0.02 && p <= 0.92)
        {
            var curAlpha = WindowPulse(p, 0.02, 0.06, 0.82, 0.92);
            if (curAlpha > 0.01)
            {
                var (cx, cy) = CursorPoint(p, scale, taskbarY);
                var pts = new[]
                {
                    new PointF(cx, cy),
                    new PointF(cx, cy + S(14)),
                    new PointF(cx + S(3.8f), cy + S(10.5f)),
                    new PointF(cx + S(6.4f), cy + S(15.5f)),
                    new PointF(cx + S(8.3f), cy + S(14.5f)),
                    new PointF(cx + S(5.7f), cy + S(9.5f)),
                    new PointF(cx + S(10.5f), cy + S(9.5f)),
                };
                var alpha = (int)Math.Round(255 * curAlpha);
                using var fill = new SolidBrush(Color.FromArgb(alpha, Color.White));
                using var outline = new Pen(Color.FromArgb(alpha, 15, 23, 42), 1.2f);
                g.FillPolygon(fill, pts);
                g.DrawPolygon(outline, pts);
            }
        }
    }

    private static (float x, float y) CursorPoint(double p, float s, int taskbarY)
    {
        float Lerp(float a, float b, double t) => (float)(a + (b - a) * Math.Clamp(t, 0, 1));
        if (p < 0.08) return (Lerp(120 * s, 82 * s, p / 0.08), Lerp(56 * s, taskbarY + 18 * s, p / 0.08));
        if (p < 0.19) return (Lerp(82 * s, 77 * s, (p - 0.08) / 0.11), Lerp(taskbarY + 18 * s, 30 * s, (p - 0.08) / 0.11));
        if (p < 0.30) return (77 * s, 30 * s);
        if (p < 0.57)
        {
            var t = EaseOutCubic((p - 0.30) / (0.57 - 0.30));
            return (Lerp(77 * s, 156 * s, t), Lerp(30 * s, taskbarY + 17 * s, t));
        }
        return (158 * s, taskbarY + 15 * s);
    }

    private static double EaseOutCubic(double t)
    {
        var inv = 1.0 - Math.Clamp(t, 0, 1);
        return 1.0 - inv * inv * inv;
    }

    private static double WindowPulse(double p, double fadeInStart, double fadeInEnd, double fadeOutStart, double fadeOutEnd)
    {
        if (p <= fadeInStart || p >= fadeOutEnd) return 0.0;
        if (p < fadeInEnd) return (p - fadeInStart) / (fadeInEnd - fadeInStart);
        if (p > fadeOutStart) return 1.0 - (p - fadeOutStart) / (fadeOutEnd - fadeOutStart);
        return 1.0;
    }
}
