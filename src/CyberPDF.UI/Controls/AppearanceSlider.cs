using System.Drawing.Drawing2D;
using CyberPDF.Common.Settings;
using CyberPDF.UI.Theming;

namespace CyberPDF.UI.Controls;

/// <summary>
/// Suite-style horizontal accent intensity slider: rounded rail, accent fill,
/// circular thumb, 5-point steps and immediate click-to-jump on the track.
/// Raises live preview changes while dragging and commits on release; pointer
/// hold events let the settings dialog keep the modal veil transparent until
/// the drag ends.
/// </summary>
internal sealed class AppearanceIntensitySlider : Control
{
    private int _value = AccentTints.DefaultIntensity;
    private float _scale = 1f;
    private bool _hovered;
    private bool _dragging;

    public AppearanceIntensitySlider()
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
        Size = new Size(240, 30);
    }

    public const int Minimum = AccentTints.MinIntensity;

    public const int Maximum = AccentTints.MaxIntensity;

    public const int Step = AccentTints.IntensityStep;

    public int Value
    {
        get => _value;
        set
        {
            var next = AccentTints.NormalizeIntensity(value);
            if (_value == next)
            {
                return;
            }
            _value = next;
            Invalidate();
        }
    }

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

    internal bool IsDragging => _dragging;

    /// <summary>Raised while the value changes, including every drag step and click jump.</summary>
    public event EventHandler? ValueChanged;

    /// <summary>Raised when a drag, click, key step or wheel step commits its value.</summary>
    public event EventHandler? ValueCommitted;

    /// <summary>Raised on left-button press so the modal veil can clear for the whole hold.</summary>
    public event EventHandler? PeekHoldStarted;

    /// <summary>Raised on left-button release after the final value preview.</summary>
    public event EventHandler? PeekHoldReleased;

    /// <summary>Raised when the drag is lost before release, restoring the veil immediately.</summary>
    public event EventHandler? PeekHoldCanceled;

    internal void ApplyKeyForTest(Keys key) => HandleSliderKey(key);

    internal void JumpToForTest(int clientX)
    {
        Focus();
        UpdateFromPointer(clientX, commit: false);
        ValueCommitted?.Invoke(this, EventArgs.Empty);
    }

    internal void SimulatePointerDownForTest(int clientX)
    {
        _dragging = true;
        PeekHoldStarted?.Invoke(this, EventArgs.Empty);
        UpdateFromPointer(clientX, commit: false);
    }

    internal void SimulatePointerUpForTest(int clientX)
    {
        UpdateFromPointer(clientX, commit: false);
        _dragging = false;
        PeekHoldReleased?.Invoke(this, EventArgs.Empty);
        ValueCommitted?.Invoke(this, EventArgs.Empty);
    }

    internal void SimulatePointerCancelForTest()
    {
        if (!_dragging)
        {
            return;
        }
        _dragging = false;
        PeekHoldCanceled?.Invoke(this, EventArgs.Empty);
        ValueCommitted?.Invoke(this, EventArgs.Empty);
    }

    protected override AccessibleObject CreateAccessibilityInstance()
        => new SliderAccessibleObject(this);

    protected override bool IsInputKey(Keys keyData)
    {
        var key = keyData & Keys.KeyCode;
        if (key is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.PageUp or Keys.PageDown or Keys.Home or Keys.End)
        {
            return true;
        }
        return base.IsInputKey(keyData);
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
        PeekHoldStarted?.Invoke(this, EventArgs.Empty);
        UpdateFromPointer(e.X, commit: false);
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragging)
        {
            UpdateFromPointer(e.X, commit: false);
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!_dragging || e.Button != MouseButtons.Left)
        {
            return;
        }
        UpdateFromPointer(e.X, commit: false);
        _dragging = false;
        Capture = false;
        PeekHoldReleased?.Invoke(this, EventArgs.Empty);
        ValueCommitted?.Invoke(this, EventArgs.Empty);
        Invalidate();
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (_dragging && !Capture)
        {
            _dragging = false;
            PeekHoldCanceled?.Invoke(this, EventArgs.Empty);
            ValueCommitted?.Invoke(this, EventArgs.Empty);
            Invalidate();
        }
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        if (_dragging)
        {
            _dragging = false;
            if (Capture)
            {
                Capture = false;
            }
            PeekHoldCanceled?.Invoke(this, EventArgs.Empty);
            ValueCommitted?.Invoke(this, EventArgs.Empty);
            Invalidate();
        }
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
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

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (!Enabled || e.Delta == 0)
        {
            base.OnMouseWheel(e);
            return;
        }
        if (e is HandledMouseEventArgs handled)
        {
            handled.Handled = true;
        }
        var delta = e.Delta > 0 ? Step : -Step;
        UpdateValue(Value + delta, commit: true);
    }

    private bool HandleSliderKey(Keys key)
    {
        int? next = key switch
        {
            Keys.Left or Keys.Down => Value - Step,
            Keys.Right or Keys.Up => Value + Step,
            Keys.PageDown => Value - Step * 2,
            Keys.PageUp => Value + Step * 2,
            Keys.Home => Minimum,
            Keys.End => Maximum,
            _ => null,
        };
        if (next is null)
        {
            return false;
        }
        UpdateValue(next.Value, commit: true);
        return true;
    }

    private void UpdateFromPointer(int clientX, bool commit)
    {
        var (trackLeft, trackRight) = GetTrackMetrics();
        var span = Math.Max(1, trackRight - trackLeft);
        var t = Math.Clamp((clientX - trackLeft) / (double)span, 0.0, 1.0);
        var raw = Minimum + t * (Maximum - Minimum);
        UpdateValue((int)Math.Round(raw, MidpointRounding.AwayFromZero), commit: commit, alreadyAdjusted: true);
    }

    private void UpdateValue(int nextValue, bool commit, bool alreadyAdjusted = false)
    {
        var adjusted = alreadyAdjusted ? nextValue : AccentTints.NormalizeIntensity(nextValue);
        adjusted = AccentTints.NormalizeIntensity(adjusted);
        if (adjusted != _value)
        {
            _value = adjusted;
            Invalidate();
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }
        if (commit)
        {
            ValueCommitted?.Invoke(this, EventArgs.Empty);
        }
    }

    private int S(int px) => Math.Max(1, (int)Math.Round(px * _scale));

    private (float Left, float Right) GetTrackMetrics()
    {
        var thumbDiameter = S(15);
        var inset = thumbDiameter / 2f + S(2);
        var width = Math.Max(1f, Width - inset * 2f);
        return (inset, inset + width);
    }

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
        var (trackLeft, trackRight) = GetTrackMetrics();
        var trackWidth = Math.Max(1f, trackRight - trackLeft);
        var trackTop = centerY - trackH / 2f;

        var t = (Value - Minimum) / (double)Math.Max(1, Maximum - Minimum);
        var thumbX = trackLeft + trackWidth * (float)t;

        if (Focused && ShowFocusCues && Enabled)
        {
            var focusRect = new Rectangle(1, 2, Math.Max(1, Width - 3), Math.Max(1, Height - 5));
            ThemePainter.DrawRounded(g, focusRect, S(6), Color.FromArgb(140, Theme.Accent), 1f);
        }

        var railColor = Enabled ? Theme.SwitchOffBg : Theme.Blend(Theme.Surface, Theme.Border, 0.70);
        var railRect = new RectangleF(trackLeft, trackTop, trackWidth, trackH);
        using (var railPath = CreateRoundedRectF(railRect, trackRadius))
        using (var railBrush = new SolidBrush(railColor))
        {
            g.FillPath(railBrush, railPath);
        }

        var fillW = Math.Max(0f, thumbX - trackLeft);
        if (fillW > 0.5f)
        {
            var fillColor = Enabled ? Theme.Accent : Theme.BorderStrong;
            var fillRect = new RectangleF(trackLeft, trackTop, Math.Min(trackWidth, fillW), trackH);
            using var fillPath = CreateRoundedRectF(fillRect, Math.Min(trackRadius, fillRect.Width / 2f));
            using var fillBrush = new SolidBrush(fillColor);
            g.FillPath(fillBrush, fillPath);
        }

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
        if (rect.Width <= 0.5f || rect.Height <= 0.5f)
        {
            path.AddRectangle(rect);
            return path;
        }
        var d = Math.Min(Math.Min(rect.Width, rect.Height), Math.Max(0.5f, radius * 2f));
        path.AddArc(rect.Left, rect.Top, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Top, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.Left, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    private sealed class SliderAccessibleObject : Control.ControlAccessibleObject
    {
        private readonly AppearanceIntensitySlider _slider;

        public SliderAccessibleObject(AppearanceIntensitySlider slider) : base(slider)
        {
            _slider = slider;
        }

        public override AccessibleRole Role => AccessibleRole.Slider;

        public override string? Value => $"{_slider.Value}%";
    }
}
