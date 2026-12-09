using CyberPDF.UI.Theming;

namespace CyberPDF.UI.Controls;

/// <summary>
/// Read-only highlight list for the update notice. It paints its own bullets and
/// wraps the text, so the panel can scroll with the app's thin scrollbar instead
/// of the native one a <see cref="TextBox"/> draws, which ignores the palette and
/// adds arrow buttons no other surface of the app has.
/// </summary>
internal sealed class NotesView : Control
{
    private readonly ThinScrollBar _scroll = new() { Dock = DockStyle.Right, Width = 10 };
    private readonly List<Line> _lines = [];
    private string[] _notes = [];
    private int _contentHeight;
    private int _layoutWidth = -1;

    private readonly record struct Line(string Text, int X, int Width, int Top, int Height, bool Bullet);

    public NotesView()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint
            | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw
            | ControlStyles.UserPaint
            | ControlStyles.Selectable,
            true);
        BackColor = Theme.SurfaceAlt;
        TabStop = true;
        AccessibleRole = AccessibleRole.List;
        _scroll.ValueChanged += (_, _) => Invalidate();
        Controls.Add(_scroll);
    }

    /// <summary>Replaces the list with every highlight of the release.</summary>
    public void SetNotes(IEnumerable<string> notes)
    {
        _notes = notes.Where(note => !string.IsNullOrWhiteSpace(note)).ToArray();
        _layoutWidth = -1;
        RebuildLayout();
        Invalidate();
    }

    private int Scale(int px) => (int)Math.Round(px * DeviceDpi / 96.0);

    /// <summary>Scrolls the list by a number of pixels, used by the capture probe.</summary>
    public void ScrollBy(int offset) => _scroll.ScrollBy(offset);

    private int ViewportHeight => Math.Max(0, ClientSize.Height);

    private int TextWidth => Math.Max(1, ClientSize.Width - (_scroll.Visible ? _scroll.Width : 0) - Scale(2));

    private void RebuildLayout()
    {
        // Measure twice at most: the bar costs 10 px, so a list that only just
        // fits without it has to be measured again once the bar appears. When
        // nothing overflows the bar stays hidden, because its track is painted
        // in the window color and would read as a stray dark strip inside the
        // lighter notes panel.
        _scroll.Visible = false;
        Measure(TextWidth);
        if (_contentHeight > ViewportHeight)
        {
            _scroll.Visible = true;
            Measure(TextWidth);
        }

        _layoutWidth = ClientSize.Width;
        SyncScroll();
    }

    private void Measure(int availableWidth)
    {
        _lines.Clear();
        _contentHeight = 0;
        if (_notes.Length == 0)
        {
            return;
        }

        var bulletWidth = Scale(12);
        var wrapWidth = Math.Max(1, availableWidth - bulletWidth);
        var top = Scale(2);
        foreach (var note in _notes)
        {
            var size = TextRenderer.MeasureText(
                note,
                Font,
                new Size(wrapWidth, int.MaxValue),
                TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
            var height = Math.Max(size.Height, Font.Height) + Scale(4);
            _lines.Add(new Line(note, 0, wrapWidth, top, height, true));
            top += height;
        }

        _contentHeight = top + Scale(2);
    }

    private void SyncScroll()
    {
        var viewport = ViewportHeight;
        var scrollable = _contentHeight > viewport;
        _scroll.Maximum = scrollable ? _contentHeight : 0;
        _scroll.LargeChange = Math.Max(1, viewport);
        if (!scrollable && _scroll.Value != 0)
        {
            _scroll.Value = 0;
        }
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (ClientSize.Width != _layoutWidth)
        {
            RebuildLayout();
        }
        else
        {
            SyncScroll();
        }
        Invalidate();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (_scroll.Maximum <= 0)
        {
            return;
        }

        _scroll.ScrollBy(-e.Delta / 2);
    }

    protected override bool IsInputKey(Keys keyData) => keyData switch
    {
        Keys.Up or Keys.Down or Keys.PageUp or Keys.PageDown or Keys.Home or Keys.End => true,
        _ => base.IsInputKey(keyData),
    };

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_scroll.Maximum <= 0)
        {
            return;
        }

        var page = Math.Max(1, ViewportHeight - Font.Height);
        switch (e.KeyCode)
        {
            case Keys.Up:
                _scroll.ScrollBy(-Font.Height);
                break;
            case Keys.Down:
                _scroll.ScrollBy(Font.Height);
                break;
            case Keys.PageUp:
                _scroll.ScrollBy(-page);
                break;
            case Keys.PageDown:
                _scroll.ScrollBy(page);
                break;
            case Keys.Home:
                _scroll.ScrollTo(0);
                break;
            case Keys.End:
                _scroll.ScrollTo(_scroll.Maximum);
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        ThemePainter.PrepareHighQuality(g);
        g.Clear(Theme.SurfaceAlt);

        if (_lines.Count == 0)
        {
            return;
        }

        var offset = _scroll.Value;
        var bulletWidth = Scale(12);
        var bulletTop = Scale(2);
        using var bulletBrush = new SolidBrush(Theme.Accent);
        var clip = ClientRectangle;
        clip.Width = Math.Max(0, clip.Width - _scroll.Width);

        foreach (var line in _lines)
        {
            var y = line.Top - offset;
            if (y + line.Height < 0 || y > clip.Height)
            {
                continue;
            }

            if (line.Bullet)
            {
                var bulletSize = Math.Max(3, Scale(3));
                g.FillEllipse(bulletBrush, new Rectangle(Scale(3), y + bulletTop + Font.Height / 2 - bulletSize / 2, bulletSize, bulletSize));
            }

            TextRenderer.DrawText(
                g,
                line.Text,
                Font,
                new Rectangle(bulletWidth, y, line.Width, line.Height),
                Theme.TextMuted,
                TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
        }
    }
}
