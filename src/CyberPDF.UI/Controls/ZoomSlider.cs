using System.Drawing.Drawing2D;
using System.Globalization;
using CyberPDF.UI.Theming;

namespace CyberPDF.UI.Controls;

/// <summary>
/// Compact suite-style horizontal zoom slider matching CyberManager's
/// <c>SuiteScaleSlider</c>: pill-rounded rail, accent fill, center 100% detent
/// tick, and a circular thumb with a surface cutout ring that switches to text
/// ink on hover, drag, or keyboard focus.
/// </summary>
public sealed class ZoomSlider : Control
{
    public const float MinZoom = 0.10f;
    public const float MaxZoom = 8.00f;
    public const float DefaultZoom = 1.00f;

    private const float CenterSnapRadius = 0.024f;
    private const float StepFactor = 1.10f;
    private const float LargeStepFactor = 1.25f;
    private const int DragCommitIntervalMs = 45;

    private readonly System.Windows.Forms.Timer _commitTimer;
    private float _zoom = DefaultZoom;
    private float _scale = 1f;
    private bool _hovered;
    private bool _dragging;
    private bool _commitPending;

    public ZoomSlider()
    {
        SetStyle(
            ControlStyles.UserPaint
            | ControlStyles.AllPaintingInWmPaint
            | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw
            | ControlStyles.StandardClick
            | ControlStyles.Selectable,
            true);
        TabStop = true;
        Cursor = Cursors.Hand;
        AccessibleRole = AccessibleRole.Slider;
        BackColor = Theme.Surface;

        _commitTimer = new System.Windows.Forms.Timer { Interval = DragCommitIntervalMs };
        _commitTimer.Tick += (_, _) =>
        {
            _commitTimer.Stop();
            if (_commitPending)
            {
                _commitPending = false;
                ZoomCommitted?.Invoke(this, _zoom);
            }
        };
    }

    public float Zoom => _zoom;

    public float ScaleFactor
    {
        get => _scale;
        set
        {
            var clamped = Math.Max(0.5f, value);
            if (Math.Abs(_scale - clamped) > 0.001f)
            {
                _scale = clamped;
                Invalidate();
            }
        }
    }

    public bool IsDragging => _dragging;

    /// <summary>Client-space bounding box of the circular thumb, used to anchor live drag tooltips.</summary>
    public Rectangle ThumbClientBounds
    {
        get
        {
            var thumbDiameter = S(15);
            var thumbRadius = thumbDiameter / 2f;
            var (trackLeft, trackWidth) = GetTrackMetrics();
            var thumbX = trackLeft + trackWidth * ZoomToNormalized(_zoom);
            var centerY = Height / 2f;
            return new Rectangle(
                (int)Math.Round(thumbX - thumbRadius),
                (int)Math.Round(centerY - thumbRadius),
                thumbDiameter,
                thumbDiameter);
        }
    }

    /// <summary>Raised immediately while dragging for live percentage feedback.</summary>
    public event EventHandler<float>? ZoomPreviewChanged;

    /// <summary>Raised throttled during drag and immediately on release, click, wheel, double-click, or key step.</summary>
    public event EventHandler<float>? ZoomCommitted;

    /// <summary>Raised when an interactive drag ends, is canceled, or completes via double-click reset.</summary>
    public event EventHandler? DragEnded;

    /// <summary>
    /// Updates the displayed zoom value without raising events. Ignored while the
    /// user is actively dragging the thumb.
    /// </summary>
    public void SetZoom(float zoom)
    {
        if (_dragging)
        {
            return;
        }
        var clamped = Math.Clamp(zoom, MinZoom, MaxZoom);
        if (Math.Abs(_zoom - clamped) < 0.0005f)
        {
            return;
        }
        _zoom = clamped;
        Invalidate();
    }

    /// <summary>Maps a zoom factor (<c>0.10..8.00</c>) onto a piecewise logarithmic track (<c>0..1</c>) centered at <c>1.00</c> = <c>0.5</c>.</summary>
    public static float ZoomToNormalized(float zoom)
    {
        var clamped = Math.Clamp(zoom, MinZoom, MaxZoom);
        if (clamped <= DefaultZoom)
        {
            return (float)(0.5 * Math.Log(clamped / MinZoom, DefaultZoom / MinZoom));
        }
        return (float)(0.5 + 0.5 * Math.Log(clamped, MaxZoom));
    }

    /// <summary>Inverse of <see cref="ZoomToNormalized"/>, optionally snapping magnetically near <c>100%</c>.</summary>
    public static float NormalizedToZoom(float normalized, bool snapToDefault = false)
    {
        var t = Math.Clamp(normalized, 0f, 1f);
        if (snapToDefault && Math.Abs(t - 0.5f) <= CenterSnapRadius)
        {
            return DefaultZoom;
        }

        double raw = t <= 0.5f
            ? MinZoom * Math.Pow(DefaultZoom / MinZoom, t * 2.0)
            : Math.Pow(MaxZoom, (t - 0.5) * 2.0);
        var rounded = MathF.Round((float)raw, 2);
        return Math.Clamp(rounded, MinZoom, MaxZoom);
    }

    /// <summary>
    /// Parses a user-entered zoom percentage such as <c>"135"</c>, <c>"135%"</c>,
    /// or <c>"135,5%"</c> into a clamped zoom factor (<c>0.10..8.00</c>).
    /// </summary>
    public static bool TryParseZoomPercent(string? raw, out float zoom)
    {
        zoom = DefaultZoom;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var cleaned = raw.Trim();
        if (cleaned.EndsWith('%'))
        {
            cleaned = cleaned[..^1].Trim();
        }
        if (cleaned.Length == 0)
        {
            return false;
        }

        var firstComma = cleaned.IndexOf(',');
        if (firstComma >= 0 && cleaned.IndexOf(',', firstComma + 1) < 0 && !cleaned.Contains('.'))
        {
            cleaned = cleaned.Replace(',', '.');
        }

        if (!float.TryParse(cleaned, NumberStyles.Float, CultureInfo.InvariantCulture, out var percent)
            || float.IsNaN(percent)
            || float.IsInfinity(percent)
            || percent <= 0f)
        {
            return false;
        }

        zoom = Math.Clamp(MathF.Round(percent / 100f, 2), MinZoom, MaxZoom);
        return true;
    }

    internal void ApplyKeyForTest(Keys key) => HandleSliderKey(key);

    internal void ResetToDefaultForTest() => CommitZoom(DefaultZoom);

    internal void SimulateDragForTest(float zoom)
    {
        _dragging = true;
        _zoom = Math.Clamp(zoom, MinZoom, MaxZoom);
        Invalidate();
        ZoomPreviewChanged?.Invoke(this, _zoom);
    }

    internal void EndDragForTest()
    {
        if (!_dragging)
        {
            return;
        }
        _dragging = false;
        _commitTimer.Stop();
        _commitPending = false;
        Invalidate();
        DragEnded?.Invoke(this, EventArgs.Empty);
    }

    protected override bool IsInputKey(Keys keyData)
    {
        var key = keyData & Keys.KeyCode;
        if (key is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.PageUp or Keys.PageDown or Keys.Home or Keys.End)
        {
            return true;
        }
        return base.IsInputKey(keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!Enabled)
        {
            return;
        }
        if (HandleSliderKey(e.KeyCode))
        {
            e.Handled = true;
            e.SuppressKeyPress = true;
        }
    }

    private bool HandleSliderKey(Keys key)
    {
        float? next = key switch
        {
            Keys.Left or Keys.Down => _zoom / StepFactor,
            Keys.Right or Keys.Up => _zoom * StepFactor,
            Keys.PageDown => _zoom / LargeStepFactor,
            Keys.PageUp => _zoom * LargeStepFactor,
            Keys.Home => MinZoom,
            Keys.End => MaxZoom,
            _ => null,
        };
        if (next is null)
        {
            return false;
        }
        CommitZoom(next.Value);
        return true;
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        _hovered = true;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hovered = false;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (!Enabled || e.Button != MouseButtons.Left)
        {
            return;
        }
        Focus();
        _dragging = true;
        Capture = true;
        UpdateFromPointer(e.X, commitImmediately: false, forcePreview: true);
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragging)
        {
            UpdateFromPointer(e.X, commitImmediately: false);
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!_dragging || e.Button != MouseButtons.Left)
        {
            return;
        }
        _dragging = false;
        Capture = false;
        _commitTimer.Stop();
        _commitPending = false;
        UpdateFromPointer(e.X, commitImmediately: true);
        DragEnded?.Invoke(this, EventArgs.Empty);
        Invalidate();
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (_dragging && !Capture)
        {
            _dragging = false;
            _commitTimer.Stop();
            if (_commitPending)
            {
                _commitPending = false;
                ZoomCommitted?.Invoke(this, _zoom);
            }
            DragEnded?.Invoke(this, EventArgs.Empty);
            Invalidate();
        }
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if (Enabled && e.Button == MouseButtons.Left)
        {
            _dragging = false;
            _commitTimer.Stop();
            _commitPending = false;
            CommitZoom(DefaultZoom);
            DragEnded?.Invoke(this, EventArgs.Empty);
        }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (!Enabled || e.Delta == 0)
        {
            return;
        }
        var factor = e.Delta > 0 ? StepFactor : 1f / StepFactor;
        CommitZoom(_zoom * factor);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        Cursor = Enabled ? Cursors.Hand : Cursors.Default;
        if (!Enabled && _dragging)
        {
            _dragging = false;
            Capture = false;
            _commitTimer.Stop();
            _commitPending = false;
            DragEnded?.Invoke(this, EventArgs.Empty);
        }
        Invalidate();
    }

    private void UpdateFromPointer(int x, bool commitImmediately, bool forcePreview = false)
    {
        var (trackLeft, trackWidth) = GetTrackMetrics();
        if (trackWidth <= 0f)
        {
            return;
        }
        var normalized = Math.Clamp((x - trackLeft) / trackWidth, 0f, 1f);
        var next = NormalizedToZoom(normalized, snapToDefault: true);
        var changed = Math.Abs(next - _zoom) >= 0.0005f;
        _zoom = next;

        if (changed || forcePreview)
        {
            ZoomPreviewChanged?.Invoke(this, _zoom);
            Invalidate();
        }

        if (commitImmediately)
        {
            ZoomCommitted?.Invoke(this, _zoom);
        }
        else if (changed)
        {
            _commitPending = true;
            if (!_commitTimer.Enabled)
            {
                _commitTimer.Start();
            }
        }
    }

    private void CommitZoom(float target)
    {
        var clamped = Math.Clamp(MathF.Round(target, 2), MinZoom, MaxZoom);
        _zoom = clamped;
        Invalidate();
        ZoomPreviewChanged?.Invoke(this, _zoom);
        ZoomCommitted?.Invoke(this, _zoom);
    }

    private (float Left, float Width) GetTrackMetrics()
    {
        var thumbRadius = S(15) / 2f;
        var inset = thumbRadius + S(2);
        var width = Math.Max(1f, Width - inset * 2f);
        return (inset, width);
    }

    private int S(int px) => Math.Max(1, (int)Math.Round(px * _scale));

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        ThemePainter.PrepareHighQuality(g);
        g.Clear(BackColor);

        if (Width <= 4 || Height <= 4)
        {
            return;
        }

        var trackH = Math.Max(4, S(5));
        var trackRadius = trackH / 2f;
        var thumbDiameter = S(15);
        var thumbRadius = thumbDiameter / 2f;
        var centerY = Height / 2f;

        var (trackLeft, trackWidth) = GetTrackMetrics();
        var trackTop = centerY - trackH / 2f;

        var t = ZoomToNormalized(_zoom);
        var thumbX = trackLeft + trackWidth * t;

        // Subtle focus outline when navigated via keyboard.
        if (Focused && ShowFocusCues && Enabled)
        {
            var focusRect = new Rectangle(1, 2, Math.Max(1, Width - 3), Math.Max(1, Height - 5));
            ThemePainter.DrawRounded(g, focusRect, S(6), Color.FromArgb(140, Theme.Accent), 1f);
        }

        // Unfilled rail.
        var railColor = Enabled ? Theme.SwitchOffBg : Theme.Blend(Theme.Surface, Theme.Border, 0.70);
        var railRect = new RectangleF(trackLeft, trackTop, trackWidth, trackH);
        using (var railPath = CreateRoundedRectF(railRect, trackRadius))
        using (var railBrush = new SolidBrush(railColor))
        {
            g.FillPath(railBrush, railPath);
        }

        // Filled accent rail left of the thumb.
        var fillW = Math.Max(0f, thumbX - trackLeft);
        if (fillW > 0.5f)
        {
            var fillColor = Enabled ? Theme.Accent : Theme.BorderStrong;
            var fillRect = new RectangleF(trackLeft, trackTop, Math.Min(trackWidth, fillW), trackH);
            using var fillPath = CreateRoundedRectF(fillRect, Math.Min(trackRadius, fillRect.Width / 2f));
            using var fillBrush = new SolidBrush(fillColor);
            g.FillPath(fillBrush, fillPath);
        }

        // Subtle 100% center detent notch above and below the rail.
        var detentX = trackLeft + trackWidth * 0.5f;
        var detentHalfGap = trackH / 2f + Math.Max(1f, 1f * _scale);
        var detentLen = Math.Max(2f, 2.5f * _scale);
        using (var detentPen = new Pen(Theme.BorderStrong, Math.Max(1f, 1f * _scale)))
        {
            detentPen.StartCap = LineCap.Round;
            detentPen.EndCap = LineCap.Round;
            g.DrawLine(detentPen, detentX, centerY - detentHalfGap, detentX, centerY - detentHalfGap - detentLen);
            g.DrawLine(detentPen, detentX, centerY + detentHalfGap, detentX, centerY + detentHalfGap + detentLen);
        }

        // Circular thumb with surface cutout ring (switches to text ink on hover/drag/focus).
        var thumbFill = Enabled ? Theme.Accent : Theme.BorderStrong;
        var ringActive = Enabled && (_hovered || _dragging || Focused);
        var thumbRing = ringActive ? Theme.Text : Theme.Surface;
        var thumbRect = new RectangleF(thumbX - thumbRadius, centerY - thumbRadius, thumbDiameter, thumbDiameter);
        var ringWidth = Math.Max(1.5f, 2f * _scale);

        using (var thumbBrush = new SolidBrush(thumbFill))
        {
            g.FillEllipse(thumbBrush, thumbRect);
        }
        using (var ringPen = new Pen(thumbRing, ringWidth))
        {
            g.DrawEllipse(ringPen, thumbRect);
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
            _commitTimer.Stop();
            _commitTimer.Dispose();
        }
        base.Dispose(disposing);
    }
}
