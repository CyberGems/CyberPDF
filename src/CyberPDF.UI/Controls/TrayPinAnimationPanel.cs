using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using CyberPDF.UI.Theming;

namespace CyberPDF.UI.Controls;

/// <summary>
/// Custom-painted 5.2-second animated diagram showing how to drag CyberPDF from
/// Windows' overflow flyout onto the right-anchored taskbar tray cluster, with a
/// static fallback when OS UI animations are turned off.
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
        var animated = SystemInformation.UIEffectsEnabled;
        var progress = animated ? (_clock.Elapsed.TotalSeconds % CycleSeconds) / CycleSeconds : 0.72;
        PaintFrame(e.Graphics, ClientSize, progress, animated);
    }

    /// <summary>
    /// Paints one frame of the animation (or static fallback when <paramref name="animated"/> is false).
    /// </summary>
    internal void PaintFrame(Graphics g, Size size, double p, bool animated)
    {
        if (size.Width < 16 || size.Height < 16) return;

        ThemePainter.PrepareHighQuality(g);
        p = animated ? Math.Clamp(p, 0.0, 1.0) : 0.72;

        var scale = Math.Max(1f, Math.Min(size.Width / 348f, size.Height / 114f));
        float S(float v) => v * scale;
        int Si(float v) => (int)Math.Round(v * scale);

        var bounds = new Rectangle(0, 0, size.Width - 1, size.Height - 1);
        var stageRadius = Si(10);

        using var stagePath = ThemePainter.RoundedRect(bounds, stageRadius);
        var savedState = g.Save();
        g.SetClip(stagePath);

        // Stage base and soft upper-right accent glow
        using (var bgBrush = new SolidBrush(Theme.Bg))
        {
            g.FillRectangle(bgBrush, bounds);
        }

        DrawStageGlow(g, size, scale);

        // Bottom taskbar strip (height = 32 logical px)
        var taskbarH = Si(32);
        var taskbarY = size.Height - taskbarH;
        var taskbarRect = new Rectangle(0, taskbarY, size.Width, taskbarH);
        using (var tbBrush = new SolidBrush(Theme.Surface))
        {
            g.FillRectangle(tbBrush, taskbarRect);
        }
        using (var tbLine = new Pen(Theme.Border, 1f))
        {
            g.DrawLine(tbLine, 0, taskbarY, size.Width, taskbarY);
        }

        // Two subtle app pills on the left side of the taskbar
        var leftPillY = taskbarY + S(7);
        var leftPillSize = S(17);
        using (var leftPillFill = new SolidBrush(Color.FromArgb(Theme.IsDark ? 36 : 26, Theme.TextMuted)))
        using (var leftPillStroke = new Pen(Color.FromArgb(140, Theme.Border), 1f))
        {
            for (var i = 0; i < 2; i++)
            {
                var px = S(10) + i * (leftPillSize + S(5));
                var r = Rectangle.Round(new RectangleF(px, leftPillY, leftPillSize, leftPillSize));
                using var pillPath = ThemePainter.RoundedRect(r, Si(4));
                g.FillPath(leftPillFill, pillPath);
                g.DrawPath(leftPillStroke, pillPath);
            }
        }

        // Right-anchored system tray cluster (right-to-left: clock, wifi+volume, expanding slot, chevron)
        var rowTop = taskbarY + S(5);
        var rowH = S(22);

        var clockW = S(32);
        var clockX = size.Width - S(8) - clockW;
        var clockRect = new RectangleF(clockX, rowTop, clockW, rowH);
        using (var clockFont = new Font("Segoe UI", 9.5f * scale, FontStyle.Regular, GraphicsUnit.Pixel))
        using (var clockBrush = new SolidBrush(Color.FromArgb(225, Theme.TextMuted)))
        using (var clockFmt = new StringFormat
        {
            Alignment = StringAlignment.Far,
            LineAlignment = StringAlignment.Center,
            FormatFlags = StringFormatFlags.NoWrap,
        })
        {
            g.DrawString("10:24", clockFont, clockBrush, clockRect, clockFmt);
        }

        var sysW = S(28);
        var sysIconsLeft = clockX - S(6) - sysW;
        DrawSystemIcons(g, sysIconsLeft, rowTop + rowH / 2f, scale);

        var slotExpand = !animated
            ? 1.0
            : p <= 0.40 ? 0.0
            : p < 0.49 ? EaseOutCubic((p - 0.40) / 0.09)
            : p <= 0.89 ? 1.0
            : p < 0.96 ? 1.0 - EaseInCubic((p - 0.89) / 0.07)
            : 0.0;

        var slotRight = sysIconsLeft - S(6);
        var slotW = S(24f * (float)slotExpand);
        var slotMargin = S(2f * (float)slotExpand);
        var targetSlotX = slotRight - S(23);
        var chevW = S(22);
        var chevX = slotRight - slotW - slotMargin - chevW;
        var collapsedChevX = slotRight - chevW;

        // Dashed target outline inside the expanding taskbar slot
        var slotTargetAlpha = !animated ? 0.7 : WindowPulse(p, 0.42, 0.48, 0.57, 0.62);
        if (slotTargetAlpha > 0.01 && slotW > S(8))
        {
            var targetRect = Rectangle.Round(new RectangleF(targetSlotX, rowTop, S(22), S(22)));
            var sAlpha = (int)Math.Round(255 * slotTargetAlpha);
            ThemePainter.FillRounded(
                g,
                targetRect,
                Si(5),
                Color.FromArgb((int)Math.Round(28 * slotTargetAlpha), Theme.Accent));
            using var dashPath = ThemePainter.RoundedRect(targetRect, Si(5));
            using var dashPen = new Pen(Color.FromArgb((int)Math.Round(sAlpha * 0.72), Theme.Accent), 1.3f * scale)
            {
                DashStyle = DashStyle.Dash,
            };
            g.DrawPath(dashPen, dashPath);
        }

        // Chevron highlight, click scale, and ripple ring
        var chevBgAlpha = !animated ? 0.0 : WindowPulse(p, 0.08, 0.11, 0.66, 0.72);
        var chevPressScale = 1.0f;
        if (animated && p >= 0.08 && p <= 0.14)
        {
            chevPressScale = p < 0.11
                ? Lerp(1f, 0.92f, (p - 0.08) / 0.03)
                : Lerp(0.92f, 1f, (p - 0.11) / 0.03);
        }

        DrawChevronButton(g, chevX, rowTop, chevW, rowH, chevBgAlpha, chevPressScale, scale);

        if (animated && p >= 0.10 && p <= 0.19)
        {
            var rippleT = (p - 0.10) / 0.09;
            var rippleAlpha = p <= 0.12
                ? Lerp(0f, 0.9f, (p - 0.10) / 0.02)
                : Lerp(0.9f, 0f, (p - 0.12) / 0.07);
            if (rippleAlpha > 0.01f)
            {
                var rippleScale = Lerp(0.7f, 1.45f, rippleT);
                DrawChevronRipple(g, chevX, rowTop, chevW, rowH, rippleScale, rippleAlpha, scale);
            }
        }

        // Overflow flyout anchored directly above the chevron position
        var flyoutX = size.Width - S(48) - S(92);
        var flyoutY = size.Height - S(38) - S(60);
        var sourceX = flyoutX + S(35);
        var sourceY = flyoutY + S(6);

        var flyoutAlpha = !animated ? 1.0 : WindowPulse(p, 0.13, 0.19, 0.62, 0.69);
        if (flyoutAlpha > 0.01)
        {
            var (flyDy, flyScale) = FlyoutTransform(p, animated);
            var sourceGhostAlpha = !animated ? 1.0 : WindowPulse(p, 0.33, 0.37, 0.62, 0.67);
            DrawFlyout(g, flyoutX, flyoutY, S(92), S(60), flyoutAlpha, flyDy, flyScale, sourceGhostAlpha, scale);
        }

        // Static reduced-motion guide arrow connecting flyout source cell to taskbar slot
        if (!animated)
        {
            DrawStaticGuideArrow(g, sourceX + S(11), sourceY + S(24), targetSlotX + S(11), rowTop - S(3), scale);
        }

        // Drop confirmation ring centered over the expanded slot
        if (animated && p >= 0.59 && p <= 0.73)
        {
            var dropAlpha = p <= 0.62
                ? Lerp(0f, 0.95f, (p - 0.59) / 0.03)
                : Lerp(0.95f, 0f, (p - 0.62) / 0.11);
            var dropScale = p <= 0.62
                ? Lerp(0.8f, 1.0f, (p - 0.59) / 0.03)
                : Lerp(1.0f, 1.38f, (p - 0.62) / 0.11);
            if (dropAlpha > 0.01f)
            {
                DrawDropRing(g, targetSlotX - S(2), rowTop - S(2), S(26), S(26), dropScale, dropAlpha, scale);
            }
        }

        // Dragged CyberPDF icon (moving from flyout cell (0,1) down into expanded slot)
        DrawDraggedIcon(g, sourceX, sourceY, targetSlotX, rowTop, p, animated, scale);

        // Pointer cursor
        if (animated && p >= 0.0 && p <= 0.75)
        {
            var chevCenter = new PointF(collapsedChevX + chevW * 0.52f, rowTop + rowH * 0.55f);
            var iconCenter = new PointF(sourceX + S(11), sourceY + S(11));
            var slotCenter = new PointF(targetSlotX + S(11), rowTop + S(11));
            var (curPos, curAlpha, curScale) = CursorState(p, chevCenter, iconCenter, slotCenter, scale);
            if (curAlpha > 0.01f)
            {
                DrawCursor(g, curPos.X, curPos.Y, curScale, curAlpha, scale);
            }
        }

        g.Restore(savedState);
        ThemePainter.DrawRounded(g, bounds, stageRadius, Theme.Border, 1f);
    }

    private static void DrawStageGlow(Graphics g, Size size, float scale)
    {
        var glowBounds = new RectangleF(
            size.Width * 0.42f,
            -size.Height * 0.35f,
            size.Width * 0.76f,
            size.Height * 1.25f);
        using var glowPath = new GraphicsPath();
        glowPath.AddEllipse(glowBounds);
        using var pgb = new PathGradientBrush(glowPath)
        {
            CenterPoint = new PointF(size.Width * 0.78f, size.Height * 0.18f),
            CenterColor = Color.FromArgb(Theme.IsDark ? 30 : 22, Theme.Accent),
            SurroundColors = [Color.Transparent],
            FocusScales = new PointF(0.1f * scale / scale, 0.1f),
        };
        g.FillPath(pgb, glowPath);
    }

    private static void DrawSystemIcons(Graphics g, float x, float centerY, float scale)
    {
        float S(float v) => v * scale;
        var color = Color.FromArgb(215, Theme.TextMuted);

        // Wifi indicator (left, ~11x11)
        var wifiX = x + S(5.5f);
        var wifiDotY = centerY + S(3.3f);
        using (var wifiPen = new Pen(color, 1.3f * scale) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            g.DrawArc(wifiPen, wifiX - S(5f), wifiDotY - S(6.5f), S(10f), S(10f), 225, 90);
            g.DrawArc(wifiPen, wifiX - S(2.8f), wifiDotY - S(4.0f), S(5.6f), S(5.6f), 225, 90);
        }
        using (var dotBrush = new SolidBrush(color))
        {
            g.FillEllipse(dotBrush, wifiX - S(1.0f), wifiDotY - S(1.0f), S(2.0f), S(2.0f));
        }

        // Volume speaker + waves (right, ~11x11)
        var vx = x + S(17f);
        var vy = centerY;
        var speakerPts = new[]
        {
            new PointF(vx, vy - S(1.8f)),
            new PointF(vx + S(2.2f), vy - S(1.8f)),
            new PointF(vx + S(4.8f), vy - S(4.0f)),
            new PointF(vx + S(4.8f), vy + S(4.0f)),
            new PointF(vx + S(2.2f), vy + S(1.8f)),
            new PointF(vx, vy + S(1.8f)),
        };
        using (var spBrush = new SolidBrush(color))
        {
            g.FillPolygon(spBrush, speakerPts);
        }
        using (var wavePen = new Pen(color, 1.25f * scale) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            g.DrawArc(wavePen, vx + S(3.8f), vy - S(2.3f), S(3.8f), S(4.6f), -50, 100);
            g.DrawArc(wavePen, vx + S(4.4f), vy - S(3.8f), S(6.0f), S(7.6f), -52, 104);
        }
    }

    private static void DrawChevronButton(
        Graphics g,
        float x,
        float y,
        float w,
        float h,
        double bgAlpha,
        float pressScale,
        float scale)
    {
        var state = g.Save();
        var cx = x + w / 2f;
        var cy = y + h / 2f;
        g.TranslateTransform(cx, cy);
        g.ScaleTransform(pressScale, pressScale);
        g.TranslateTransform(-cx, -cy);

        var rect = Rectangle.Round(new RectangleF(x, y, w, h));
        if (bgAlpha > 0.01)
        {
            var fillAlpha = (int)Math.Round((Theme.IsDark ? 48 : 34) * bgAlpha);
            ThemePainter.FillRounded(g, rect, (int)Math.Round(5 * scale), Color.FromArgb(fillAlpha, Theme.Accent));
            ThemePainter.DrawRounded(
                g,
                rect,
                (int)Math.Round(5 * scale),
                Color.FromArgb((int)Math.Round(120 * bgAlpha), Theme.Border),
                1f);
        }

        var chevColor = bgAlpha > 0.2 ? Theme.Text : Color.FromArgb(210, Theme.TextMuted);
        using var chevPen = new Pen(chevColor, 1.75f * scale)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round,
        };
        g.DrawLines(chevPen, [
            new PointF(cx - 3.3f * scale, cy + 1.5f * scale),
            new PointF(cx, cy - 1.8f * scale),
            new PointF(cx + 3.3f * scale, cy + 1.5f * scale),
        ]);

        g.Restore(state);
    }

    private static void DrawChevronRipple(
        Graphics g,
        float x,
        float y,
        float w,
        float h,
        float rippleScale,
        float alpha,
        float scale)
    {
        var state = g.Save();
        var cx = x + w / 2f;
        var cy = y + h / 2f;
        g.TranslateTransform(cx, cy);
        g.ScaleTransform(rippleScale, rippleScale);
        g.TranslateTransform(-cx, -cy);

        var rect = Rectangle.Round(new RectangleF(x + scale, y + scale, w - 2f * scale, h - 2f * scale));
        ThemePainter.DrawRounded(
            g,
            rect,
            (int)Math.Round(5 * scale),
            Color.FromArgb((int)Math.Round(255 * alpha), Theme.Accent),
            1.5f * scale);

        g.Restore(state);
    }

    private static (float dy, float scale) FlyoutTransform(double p, bool animated)
    {
        if (!animated) return (0f, 1f);
        if (p < 0.19)
        {
            var t = EaseOutCubic((p - 0.13) / 0.06);
            return (Lerp(8f, 0f, t), Lerp(0.9f, 1f, t));
        }
        if (p <= 0.62) return (0f, 1f);
        var outT = (p - 0.62) / 0.07;
        return (Lerp(0f, 6f, outT), Lerp(1f, 0.94f, outT));
    }

    private static void DrawFlyout(
        Graphics g,
        float x,
        float y,
        float w,
        float h,
        double alpha,
        float dy,
        float flyScale,
        double sourceGhostAlpha,
        float scale)
    {
        float S(float v) => v * scale;
        var state = g.Save();
        var pivotX = x + w * 0.5f;
        var pivotY = y + h;
        g.TranslateTransform(pivotX, pivotY + S(dy));
        g.ScaleTransform(flyScale, flyScale);
        g.TranslateTransform(-pivotX, -pivotY);

        var a = Math.Clamp(alpha, 0.0, 1.0);
        var flyRect = Rectangle.Round(new RectangleF(x, y, w, h));

        // Soft drop shadow
        var shadowRect = new Rectangle(flyRect.X, flyRect.Y + (int)Math.Round(S(3)), flyRect.Width, flyRect.Height);
        ThemePainter.FillRounded(
            g,
            shadowRect,
            (int)Math.Round(S(9)),
            Color.FromArgb((int)Math.Round((Theme.IsDark ? 72 : 34) * a), Color.Black));

        ThemePainter.FillRounded(g, flyRect, (int)Math.Round(S(8)), Color.FromArgb((int)Math.Round(250 * a), Theme.TraySurface));
        ThemePainter.DrawRounded(g, flyRect, (int)Math.Round(S(8)), Color.FromArgb((int)Math.Round(240 * a), Theme.BorderStrong), 1f);

        var cellSize = S(22);
        var pad = S(6);
        var colGap = S(7);
        var rowGap = S(4);

        for (var row = 0; row < 2; row++)
        {
            for (var col = 0; col < 3; col++)
            {
                var cx = x + pad + col * (cellSize + colGap);
                var cy = y + pad + row * (cellSize + rowGap);
                var cellRect = Rectangle.Round(new RectangleF(cx, cy, cellSize, cellSize));

                if (row == 0 && col == 1)
                {
                    var ga = a * Math.Clamp(sourceGhostAlpha, 0.0, 1.0);
                    if (ga > 0.01)
                    {
                        ThemePainter.FillRounded(
                            g,
                            cellRect,
                            (int)Math.Round(S(5)),
                            Color.FromArgb((int)Math.Round(18 * ga), Theme.TextMuted));
                        using var ghostPath = ThemePainter.RoundedRect(cellRect, (int)Math.Round(S(5)));
                        using var ghostPen = new Pen(Color.FromArgb((int)Math.Round(120 * ga), Theme.TextMuted), 1f)
                        {
                            DashStyle = DashStyle.Dash,
                        };
                        g.DrawPath(ghostPen, ghostPath);
                    }
                    continue;
                }

                ThemePainter.FillRounded(
                    g,
                    cellRect,
                    (int)Math.Round(S(5)),
                    Color.FromArgb((int)Math.Round(34 * a), Theme.TextMuted));
                ThemePainter.DrawRounded(
                    g,
                    cellRect,
                    (int)Math.Round(S(5)),
                    Color.FromArgb((int)Math.Round(135 * a), Theme.Border),
                    1f);

                DrawDummyGlyph(g, cx, cy, cellSize, row, col, a, scale);
            }
        }

        g.Restore(state);
    }

    private static void DrawDummyGlyph(
        Graphics g,
        float x,
        float y,
        float size,
        int row,
        int col,
        double alpha,
        float scale)
    {
        var glyphAlpha = (int)Math.Round(175 * alpha);
        var color = Color.FromArgb(glyphAlpha, Theme.TextMuted);
        var cx = x + size / 2f;
        var cy = y + size / 2f;

        if (row == 0 && col == 0)
        {
            // Small shield outline matching CyberPaste flyout cell (0,0)
            var pts = new[]
            {
                new PointF(cx, cy - 4.2f * scale),
                new PointF(cx + 3.6f * scale, cy - 2.6f * scale),
                new PointF(cx + 3.3f * scale, cy + 0.8f * scale),
                new PointF(cx, cy + 4.3f * scale),
                new PointF(cx - 3.3f * scale, cy + 0.8f * scale),
                new PointF(cx - 3.6f * scale, cy - 2.6f * scale),
            };
            using var pen = new Pen(color, 1.3f * scale) { LineJoin = LineJoin.Round };
            g.DrawPolygon(pen, pts);
            return;
        }

        using var brush = new SolidBrush(color);
        if (row == 0 && col == 2)
        {
            g.FillEllipse(brush, cx - 3.5f * scale, cy - 3.5f * scale, 7f * scale, 7f * scale);
        }
        else if (row == 1 && col == 0)
        {
            var r = Rectangle.Round(new RectangleF(cx - 3.5f * scale, cy - 3.5f * scale, 7f * scale, 7f * scale));
            ThemePainter.FillRounded(g, r, (int)Math.Round(2f * scale), color);
        }
        else if (row == 1 && col == 1)
        {
            var r = Rectangle.Round(new RectangleF(cx - 2.4f * scale, cy - 4.5f * scale, 4.8f * scale, 9f * scale));
            ThemePainter.FillRounded(g, r, (int)Math.Round(1.5f * scale), color);
        }
        else
        {
            // Diamond
            var pts = new[]
            {
                new PointF(cx, cy - 4.4f * scale),
                new PointF(cx + 4.4f * scale, cy),
                new PointF(cx, cy + 4.4f * scale),
                new PointF(cx - 4.4f * scale, cy),
            };
            g.FillPolygon(brush, pts);
        }
    }

    private static void DrawStaticGuideArrow(
        Graphics g,
        float startX,
        float startY,
        float endX,
        float endY,
        float scale)
    {
        var ctrlX = Math.Min(startX, endX) - 10f * scale;
        var ctrl1Y = startY + (endY - startY) * 0.42f;
        var ctrl2Y = startY + (endY - startY) * 0.78f;

        using var pen = new Pen(Theme.Accent, 1.7f * scale)
        {
            DashStyle = DashStyle.Dash,
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
        };
        g.DrawBezier(pen, startX, startY, ctrlX, ctrl1Y, ctrlX, ctrl2Y, endX, endY);

        using var headPen = new Pen(Theme.Accent, 1.7f * scale)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round,
        };
        g.DrawLines(headPen, [
            new PointF(endX - 4.5f * scale, endY - 2.0f * scale),
            new PointF(endX, endY),
            new PointF(endX - 0.5f * scale, endY - 5.2f * scale),
        ]);
    }

    private static void DrawDropRing(
        Graphics g,
        float x,
        float y,
        float w,
        float h,
        float ringScale,
        float alpha,
        float scale)
    {
        var state = g.Save();
        var cx = x + w / 2f;
        var cy = y + h / 2f;
        g.TranslateTransform(cx, cy);
        g.ScaleTransform(ringScale, ringScale);
        g.TranslateTransform(-cx, -cy);

        var rect = Rectangle.Round(new RectangleF(x, y, w, h));
        ThemePainter.DrawRounded(
            g,
            rect,
            (int)Math.Round(7 * scale),
            Color.FromArgb((int)Math.Round(255 * alpha), Theme.Accent),
            2f * scale);

        g.Restore(state);
    }

    private void DrawDraggedIcon(
        Graphics g,
        float startX,
        float startY,
        float endX,
        float endY,
        double p,
        bool animated,
        float scale)
    {
        float S(float v) => v * scale;

        double iconAlpha;
        float posX, posY, tileScale, glowAlpha, chromeAlpha;

        if (!animated)
        {
            iconAlpha = 1.0;
            posX = endX;
            posY = endY;
            tileScale = 1.0f;
            glowAlpha = 0f;
            chromeAlpha = 0f;
        }
        else
        {
            if (p <= 0.14 || p >= 0.92) return;

            iconAlpha = p < 0.19
                ? (p - 0.14) / 0.05
                : p <= 0.85 ? 1.0 : 1.0 - (p - 0.85) / 0.07;

            if (p < 0.19)
            {
                var t = (p - 0.14) / 0.05;
                posX = startX;
                posY = startY + S(Lerp(6f, 0f, t));
                tileScale = Lerp(0.88f, 1.0f, t);
                glowAlpha = 0f;
                chromeAlpha = 1f;
            }
            else if (p <= 0.33)
            {
                posX = startX;
                posY = startY;
                tileScale = 1.0f;
                glowAlpha = 0f;
                chromeAlpha = 1f;
            }
            else if (p <= 0.37)
            {
                var t = (p - 0.33) / 0.04;
                posX = startX;
                posY = startY + S(Lerp(0f, -2f, t));
                tileScale = Lerp(1.0f, 1.14f, t);
                glowAlpha = Lerp(0f, 1f, t);
                chromeAlpha = 1f;
            }
            else if (p <= 0.58)
            {
                var t = EaseInOutCubic((p - 0.37) / 0.21);
                posX = Lerp(startX, endX, t);
                posY = Lerp(startY - S(2f), endY - S(2f), t);
                tileScale = Lerp(1.14f, 1.12f, t);
                glowAlpha = 1f;
                chromeAlpha = 1f;
            }
            else if (p <= 0.62)
            {
                var t = (p - 0.58) / 0.04;
                posX = endX;
                posY = endY + S(Lerp(-2f, 0f, t));
                tileScale = Lerp(1.12f, 0.95f, t);
                glowAlpha = Lerp(1f, 0f, t);
                chromeAlpha = Lerp(1f, 0.35f, t);
            }
            else if (p <= 0.66)
            {
                var t = (p - 0.62) / 0.04;
                posX = endX;
                posY = endY;
                tileScale = Lerp(0.95f, 1.0f, t);
                glowAlpha = 0f;
                chromeAlpha = Lerp(0.35f, 0f, t);
            }
            else if (p <= 0.85)
            {
                posX = endX;
                posY = endY;
                tileScale = 1.0f;
                glowAlpha = 0f;
                chromeAlpha = 0f;
            }
            else
            {
                var t = (p - 0.85) / 0.07;
                posX = endX;
                posY = endY;
                tileScale = Lerp(1.0f, 0.85f, t);
                glowAlpha = 0f;
                chromeAlpha = 0f;
            }
        }

        if (iconAlpha <= 0.01) return;

        var tileSize = S(22);
        var state = g.Save();
        var cx = posX + tileSize / 2f;
        var cy = posY + tileSize / 2f;
        g.TranslateTransform(cx, cy);
        g.ScaleTransform(tileScale, tileScale);
        g.TranslateTransform(-cx, -cy);

        if (glowAlpha > 0.02f)
        {
            var haloRect = Rectangle.Round(new RectangleF(posX - S(2), posY + S(2), tileSize + S(4), tileSize + S(4)));
            ThemePainter.FillRounded(
                g,
                haloRect,
                (int)Math.Round(S(7)),
                Color.FromArgb((int)Math.Round(85 * glowAlpha * iconAlpha), Theme.Accent));
        }

        if (chromeAlpha > 0.02f)
        {
            var tileRect = Rectangle.Round(new RectangleF(posX, posY, tileSize, tileSize));
            var cAlpha = iconAlpha * chromeAlpha;
            ThemePainter.FillRounded(
                g,
                tileRect,
                (int)Math.Round(S(5)),
                Color.FromArgb((int)Math.Round(42 * cAlpha), Theme.Accent));
            ThemePainter.DrawRounded(
                g,
                tileRect,
                (int)Math.Round(S(5)),
                Color.FromArgb((int)Math.Round(125 * cAlpha), Theme.Accent),
                1f);
        }

        if (_appIcon != null)
        {
            var iconSize = S(17);
            var imgRect = Rectangle.Round(new RectangleF(cx - iconSize / 2f, cy - iconSize / 2f, iconSize, iconSize));
            if (iconAlpha >= 0.99)
            {
                g.DrawImage(_appIcon, imgRect);
            }
            else
            {
                using var attrs = new ImageAttributes();
                var matrix = new ColorMatrix { Matrix33 = (float)iconAlpha };
                attrs.SetColorMatrix(matrix, ColorMatrixFlag.Default, ColorAdjustType.Bitmap);
                g.DrawImage(_appIcon, imgRect, 0, 0, _appIcon.Width, _appIcon.Height, GraphicsUnit.Pixel, attrs);
            }
        }

        g.Restore(state);
    }

    private static (PointF pos, float alpha, float scale) CursorState(
        double p,
        PointF chevCenter,
        PointF iconCenter,
        PointF slotCenter,
        float scale)
    {
        float S(float v) => v * scale;

        if (p < 0.04)
        {
            var t = p / 0.04;
            return (
                new PointF(Lerp(chevCenter.X - S(36), chevCenter.X - S(26), t), Lerp(chevCenter.Y - S(16), chevCenter.Y - S(14), t)),
                Lerp(0f, 1f, t),
                1f);
        }
        if (p < 0.10)
        {
            var t = EaseOutCubic((p - 0.04) / 0.06);
            return (
                new PointF(Lerp(chevCenter.X - S(26), chevCenter.X, t), Lerp(chevCenter.Y - S(14), chevCenter.Y, t)),
                1f,
                1f);
        }
        if (p < 0.15)
        {
            var clickScale = p < 0.12
                ? Lerp(1f, 0.84f, (p - 0.10) / 0.02)
                : Lerp(0.84f, 1f, (p - 0.12) / 0.03);
            return (chevCenter, 1f, clickScale);
        }
        if (p < 0.32)
        {
            var t = EaseInOutCubic((p - 0.15) / 0.17);
            return (new PointF(Lerp(chevCenter.X, iconCenter.X, t), Lerp(chevCenter.Y, iconCenter.Y, t)), 1f, 1f);
        }
        if (p < 0.36)
        {
            var t = (p - 0.32) / 0.04;
            return (new PointF(iconCenter.X, iconCenter.Y - S((float)t)), 1f, Lerp(1f, 0.85f, t));
        }
        if (p < 0.58)
        {
            var t = EaseInOutCubic((p - 0.36) / 0.22);
            return (
                new PointF(Lerp(iconCenter.X, slotCenter.X, t), Lerp(iconCenter.Y - S(1), slotCenter.Y - S(1), t)),
                1f,
                0.85f);
        }
        if (p < 0.62)
        {
            var t = (p - 0.58) / 0.04;
            return (new PointF(slotCenter.X, slotCenter.Y - S(1f - (float)t)), 1f, Lerp(0.85f, 1f, t));
        }
        if (p < 0.68)
        {
            var t = (p - 0.62) / 0.06;
            return (new PointF(slotCenter.X + S(9f * (float)t), slotCenter.Y + S(5f * (float)t)), 1f, 1f);
        }
        var fadeT = Math.Clamp((p - 0.68) / 0.07, 0.0, 1.0);
        return (
            new PointF(slotCenter.X + S(9f + 6f * (float)fadeT), slotCenter.Y + S(5f + 5f * (float)fadeT)),
            Lerp(1f, 0f, fadeT),
            1f);
    }

    private static void DrawCursor(Graphics g, float tipX, float tipY, float curScale, float alpha, float scale)
    {
        var state = g.Save();
        g.TranslateTransform(tipX, tipY);
        g.ScaleTransform(curScale, curScale);

        float S(float v) => v * scale;
        var pts = new[]
        {
            new PointF(0, 0),
            new PointF(0, S(14.2f)),
            new PointF(S(3.6f), S(10.7f)),
            new PointF(S(6.2f), S(16.1f)),
            new PointF(S(8.6f), S(15.0f)),
            new PointF(S(6.0f), S(9.7f)),
            new PointF(S(11.2f), S(9.3f)),
        };

        var a = (int)Math.Round(255 * Math.Clamp(alpha, 0f, 1f));

        // Soft cursor shadow
        var shadowPts = pts.Select(pt => new PointF(pt.X + S(1), pt.Y + S(1.6f))).ToArray();
        using (var shadowBrush = new SolidBrush(Color.FromArgb((int)Math.Round(a * 0.35), Color.Black)))
        {
            g.FillPolygon(shadowBrush, shadowPts);
        }

        using var fill = new SolidBrush(Color.FromArgb(a, Color.White));
        using var outline = new Pen(Color.FromArgb(a, 17, 24, 39), 1.3f * scale) { LineJoin = LineJoin.Round };
        g.FillPolygon(fill, pts);
        g.DrawPolygon(outline, pts);

        g.Restore(state);
    }

    private static float Lerp(float a, float b, double t) => (float)(a + (b - a) * Math.Clamp(t, 0.0, 1.0));

    private static double EaseOutCubic(double t)
    {
        var inv = 1.0 - Math.Clamp(t, 0.0, 1.0);
        return 1.0 - inv * inv * inv;
    }

    private static double EaseInCubic(double t)
    {
        var clamped = Math.Clamp(t, 0.0, 1.0);
        return clamped * clamped * clamped;
    }

    private static double EaseInOutCubic(double t)
    {
        var x = Math.Clamp(t, 0.0, 1.0);
        return x < 0.5 ? 4.0 * x * x * x : 1.0 - Math.Pow(-2.0 * x + 2.0, 3.0) / 2.0;
    }

    private static double WindowPulse(double p, double fadeInStart, double fadeInEnd, double fadeOutStart, double fadeOutEnd)
    {
        if (p <= fadeInStart || p >= fadeOutEnd) return 0.0;
        if (p < fadeInEnd) return (p - fadeInStart) / (fadeInEnd - fadeInStart);
        if (p > fadeOutStart) return 1.0 - (p - fadeOutStart) / (fadeOutEnd - fadeOutStart);
        return 1.0;
    }
}
