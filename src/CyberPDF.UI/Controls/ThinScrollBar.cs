using CyberPDF.UI.Theming;

namespace CyberPDF.UI.Controls;

public enum ScrollBarOrientation
{
    Vertical,
    Horizontal,
}

/// <summary>
/// Thin custom scrollbar matching the theme. The native WinForms scrollbar is
/// drawn by Windows and cannot follow the palette, and it also steals space
/// the reader needs.
/// </summary>
public sealed class ThinScrollBar : Control
{
    private ScrollBarOrientation _orientation = ScrollBarOrientation.Vertical;
    private int _maximum = 100;
    private int _largeChange = 10;
    private int _value;
    private bool _dragging;
    private int _dragOffset;
    private bool _hoverTrack;

    public ThinScrollBar()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint
            | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw
            | ControlStyles.UserPaint,
            true);
        Width = 12;
        Cursor = Cursors.Default;
        TabStop = false;
    }

    public event EventHandler? ValueChanged;

    /// <summary>
    /// Optional explicit track fill color. When null, the scrollbar blends with
    /// its own <see cref="Control.BackColor"/> (falling back to <see cref="Theme.Canvas"/>).
    /// </summary>
    public Color? TrackColor { get; set; }

    public ScrollBarOrientation Orientation
    {
        get => _orientation;
        set
        {
            if (_orientation == value)
            {
                return;
            }
            _orientation = value;
            Invalidate();
        }
    }

    public int Maximum
    {
        get => _maximum;
        set
        {
            var clamped = Math.Max(0, value);
            if (_maximum == clamped)
            {
                return;
            }
            _maximum = clamped;
            CoerceValue();
            Invalidate();
        }
    }

    public int LargeChange
    {
        get => _largeChange;
        set
        {
            _largeChange = Math.Max(1, value);
            CoerceValue();
            Invalidate();
        }
    }

    public int Value
    {
        get => _value;
        set
        {
            var clamped = Math.Clamp(value, 0, MaxValue);
            if (_value == clamped)
            {
                return;
            }
            _value = clamped;
            Invalidate();
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private int MaxValue => Math.Max(0, _maximum - _largeChange);

    private Rectangle ThumbBounds()
    {
        var track = ClientRectangle;
        if (track.Width <= 0 || track.Height <= 0 || _maximum <= 0)
        {
            return Rectangle.Empty;
        }

        if (_orientation == ScrollBarOrientation.Horizontal)
        {
            var ratio = (double)_largeChange / (_maximum + _largeChange);
            var thumbWidth = Math.Max(30, (int)(track.Width * Math.Min(1, ratio)));
            var scrollable = Math.Max(1, track.Width - thumbWidth);
            var offset = MaxValue <= 0 ? 0 : (int)Math.Round((double)_value / MaxValue * scrollable);
            return new Rectangle(offset, 3, thumbWidth, Math.Max(1, track.Height - 6));
        }

        {
            var ratio = (double)_largeChange / (_maximum + _largeChange);
            var thumbHeight = Math.Max(30, (int)(track.Height * Math.Min(1, ratio)));
            var scrollable = Math.Max(1, track.Height - thumbHeight);
            var offset = MaxValue <= 0 ? 0 : (int)Math.Round((double)_value / MaxValue * scrollable);
            return new Rectangle(2, offset, Math.Max(1, track.Width - 4), thumbHeight);
        }
    }

    private void CoerceValue()
    {
        var coerced = Math.Clamp(_value, 0, MaxValue);
        if (coerced != _value)
        {
            _value = coerced;
        }
    }

    public void ScrollTo(int value) => Value = value;

    /// <summary>Scrolls by a number of pixels, used by the mouse wheel.</summary>
    public void ScrollBy(int delta) => Value = _value + delta;

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left)
        {
            return;
        }

        var thumb = ThumbBounds();
        if (thumb.Contains(e.Location))
        {
            _dragging = true;
            _dragOffset = _orientation == ScrollBarOrientation.Horizontal ? e.X - thumb.X : e.Y - thumb.Y;
            Capture = true;
            return;
        }

        var pos = _orientation == ScrollBarOrientation.Horizontal ? e.X : e.Y;
        var thumbStart = _orientation == ScrollBarOrientation.Horizontal ? thumb.X : thumb.Y;
        ScrollBy(pos < thumbStart ? -_largeChange : _largeChange);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var thumb = ThumbBounds();

        if (_dragging)
        {
            var track = ClientRectangle;
            if (_orientation == ScrollBarOrientation.Horizontal)
            {
                var scrollable = Math.Max(1, track.Width - thumb.Width);
                var ratio = Math.Clamp((double)(e.X - _dragOffset) / scrollable, 0, 1);
                Value = (int)Math.Round(ratio * MaxValue);
            }
            else
            {
                var scrollable = Math.Max(1, track.Height - thumb.Height);
                var ratio = Math.Clamp((double)(e.Y - _dragOffset) / scrollable, 0, 1);
                Value = (int)Math.Round(ratio * MaxValue);
            }
            return;
        }

        var over = thumb.Contains(e.Location);
        if (over != _hoverTrack)
        {
            _hoverTrack = over;
            Cursor = over ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (_dragging)
        {
            _dragging = false;
            Capture = false;
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (!_dragging)
        {
            _hoverTrack = false;
            Cursor = Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        ThemePainter.PrepareHighQuality(g);
        var trackColor = TrackColor
            ?? (BackColor != Color.Empty && BackColor != Color.Transparent ? BackColor : Theme.Canvas);
        g.Clear(trackColor);

        var thumb = ThumbBounds();
        if (thumb.IsEmpty)
        {
            return;
        }

        var minor = _orientation == ScrollBarOrientation.Horizontal ? thumb.Height : thumb.Width;
        var radius = Math.Min(minor / 2, 5);
        ThemePainter.FillRounded(g, thumb, radius, _dragging || _hoverTrack ? Theme.ScrollThumbHover : Theme.ScrollThumb);
    }
}
