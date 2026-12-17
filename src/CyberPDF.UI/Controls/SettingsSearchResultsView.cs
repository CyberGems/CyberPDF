using CyberPDF.Common.I18n;
using CyberPDF.Common.Settings;
using CyberPDF.UI.Theming;

namespace CyberPDF.UI.Controls;

/// <summary>
/// Results list for the Settings search. The settings dialog uses absolute
/// coordinates per tab, so filtering its real controls in place would overlap
/// the hidden sections; this native results view groups matches by section and
/// hands the chosen entry back to the dialog, which switches to that section
/// and focuses the real control. Everything is painted from theme tokens.
/// </summary>
internal sealed class SettingsSearchResultsView : Control
{
    private sealed record Row(
        SettingsSearchEntry Entry,
        bool IsHeader,
        int Top,
        int Height,
        int ResultIndex);

    private readonly ThinScrollBar _scroll = new()
    {
        Dock = DockStyle.Right,
        Width = 10,
        Visible = false,
    };
    private readonly Font _sectionFont = new("Segoe UI", 8.25f, FontStyle.Bold, GraphicsUnit.Point);
    private readonly Font _titleFont = new("Segoe UI", 9.5f, FontStyle.Bold, GraphicsUnit.Point);
    private readonly Font _descriptionFont = new("Segoe UI", 8.25f, FontStyle.Regular, GraphicsUnit.Point);
    private readonly List<Row> _rows = [];

    private IReadOnlyList<SettingsSearchEntry> _entries = Array.Empty<SettingsSearchEntry>();
    private int _contentHeight;
    private int _layoutWidth = -1;
    private int _selectedIndex = -1;
    private int _hoverIndex = -1;

    public SettingsSearchResultsView()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint
            | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw
            | ControlStyles.UserPaint,
            true);
        BackColor = Theme.Bg;
        TabStop = false;
        AccessibleRole = AccessibleRole.List;
        _scroll.ValueChanged += (_, _) => Invalidate();
        Controls.Add(_scroll);
    }

    public event EventHandler<SettingsSearchEntry>? EntryActivated;

    public SettingsSearchEntry? SelectedEntry =>
        _selectedIndex >= 0 && _selectedIndex < _entries.Count ? _entries[_selectedIndex] : null;

    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            var clamped = _entries.Count == 0 ? -1 : Math.Clamp(value, 0, _entries.Count - 1);
            if (_selectedIndex == clamped)
            {
                return;
            }
            _selectedIndex = clamped;
            ScrollSelectedIntoView();
            Invalidate();
        }
    }

    public void SetEntries(IReadOnlyList<SettingsSearchEntry> entries)
    {
        _entries = entries ?? Array.Empty<SettingsSearchEntry>();
        _selectedIndex = _entries.Count > 0 ? 0 : -1;
        _hoverIndex = -1;
        RebuildLayout();
        Invalidate();
    }

    public void MoveSelection(int delta)
    {
        if (_entries.Count == 0)
        {
            return;
        }

        var next = _selectedIndex < 0
            ? (delta >= 0 ? 0 : _entries.Count - 1)
            : ((_selectedIndex + delta) % _entries.Count + _entries.Count) % _entries.Count;
        SelectedIndex = next;
    }

    public void RefreshLocalization()
    {
        AccessibleName = Strings.Get("SettingsSearchResultsLabel");
        Invalidate();
    }

    private int Scale(int px) => Math.Max(1, (int)Math.Round(px * DeviceDpi / 96.0));

    private int ViewportHeight => Math.Max(0, ClientSize.Height);

    private int ContentWidth => Math.Max(1, ClientSize.Width - (_scroll.Visible ? _scroll.Width : 0));

    private void RebuildLayout()
    {
        var width = ClientSize.Width;
        _rows.Clear();
        _contentHeight = 0;
        if (_entries.Count == 0)
        {
            _scroll.Visible = false;
            _scroll.Maximum = 0;
            _scroll.LargeChange = 1;
            _layoutWidth = width;
            return;
        }

        // Measure once without the bar, then show it only when the list
        // actually overflows; the rows use the full width either way because
        // their text is redrawn to the available rectangle on every paint.
        _scroll.Visible = false;
        BuildRows(out var height);
        if (height > ViewportHeight)
        {
            _scroll.Visible = true;
        }

        _scroll.Maximum = height;
        _scroll.LargeChange = Math.Max(1, ViewportHeight);
        if (!_scroll.Visible && _scroll.Value != 0)
        {
            _scroll.Value = 0;
        }
        _layoutWidth = width;
        ScrollSelectedIntoView();
    }

    private void BuildRows(out int height)
    {
        var top = Scale(4);
        var lastSection = -1;
        var resultIndex = 0;
        foreach (var entry in _entries)
        {
            if (entry.Section != lastSection)
            {
                lastSection = entry.Section;
                var headerHeight = Scale(30);
                _rows.Add(new Row(entry, true, top, headerHeight, -1));
                top += headerHeight;
            }

            var rowHeight = Scale(62);
            _rows.Add(new Row(entry, false, top, rowHeight, resultIndex));
            top += rowHeight;
            resultIndex++;
        }

        height = top + Scale(4);
        _contentHeight = height;
    }

    private void ScrollSelectedIntoView()
    {
        if (_selectedIndex < 0 || _rows.Count == 0)
        {
            return;
        }

        foreach (var row in _rows)
        {
            if (row.IsHeader || row.ResultIndex != _selectedIndex)
            {
                continue;
            }

            var viewport = ViewportHeight;
            var value = _scroll.Value;
            var padding = Scale(6);
            if (row.Top - padding < value)
            {
                _scroll.Value = Math.Max(0, row.Top - padding);
            }
            else if (row.Top + row.Height + padding > value + viewport)
            {
                _scroll.Value = row.Top + row.Height + padding - viewport;
            }
            return;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        RebuildLayout();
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
            _scroll.Maximum = _contentHeight;
            _scroll.LargeChange = Math.Max(1, ViewportHeight);
            if (_contentHeight <= ViewportHeight)
            {
                _scroll.Visible = false;
                if (_scroll.Value != 0)
                {
                    _scroll.Value = 0;
                }
            }
            else
            {
                _scroll.Visible = true;
            }
            ScrollSelectedIntoView();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        ThemePainter.PrepareHighQuality(g);
        using (var background = new SolidBrush(Theme.Bg))
        {
            g.FillRectangle(background, ClientRectangle);
        }

        if (_entries.Count == 0)
        {
            return;
        }

        var width = ContentWidth;
        var offset = _scroll.Value;
        var clip = new Rectangle(0, 0, width, ClientSize.Height);
        var previousClip = g.Clip;
        g.SetClip(clip);

        foreach (var row in _rows)
        {
            var top = row.Top - offset;
            if (top + row.Height < 0 || top > ClientSize.Height)
            {
                continue;
            }

            if (row.IsHeader)
            {
                DrawSectionHeader(g, row, top, width);
            }
            else
            {
                DrawResult(g, row, top, width);
            }
        }

        g.Clip = previousClip;
    }

    private void DrawSectionHeader(Graphics g, Row row, int top, int width)
    {
        var rect = new Rectangle(
            Scale(8),
            top + Scale(4),
            Math.Max(1, width - Scale(16)),
            row.Height - Scale(4));
        TextRenderer.DrawText(
            g,
            Strings.Get(row.Entry.SectionKey),
            _sectionFont,
            rect,
            Theme.Accent,
            TextFormatFlags.Left
            | TextFormatFlags.VerticalCenter
            | TextFormatFlags.SingleLine
            | TextFormatFlags.EndEllipsis
            | TextFormatFlags.NoPadding);
    }

    private void DrawResult(Graphics g, Row row, int top, int width)
    {
        var rect = new Rectangle(
            Scale(4),
            top + Scale(2),
            Math.Max(1, width - Scale(8)),
            row.Height - Scale(4));
        var selected = row.ResultIndex == _selectedIndex;
        var hovered = row.ResultIndex == _hoverIndex;

        if (selected)
        {
            ThemePainter.FillRounded(g, rect, 8, Theme.Selection);
            ThemePainter.DrawRounded(g, rect, 8, Theme.Accent, 1.4f);
        }
        else if (hovered)
        {
            ThemePainter.FillRounded(g, rect, 8, Theme.Hover);
        }

        var textX = rect.X + Scale(12);
        var textWidth = Math.Max(1, rect.Width - Scale(24));
        var titleRect = new Rectangle(textX, rect.Y + Scale(7), textWidth, Scale(20));
        TextRenderer.DrawText(
            g,
            Strings.Get(row.Entry.TitleKey),
            _titleFont,
            titleRect,
            Theme.Text,
            TextFormatFlags.Left
            | TextFormatFlags.VerticalCenter
            | TextFormatFlags.SingleLine
            | TextFormatFlags.EndEllipsis
            | TextFormatFlags.NoPadding);

        var descriptionRect = new Rectangle(
            textX,
            rect.Y + Scale(27),
            textWidth,
            Math.Max(1, rect.Height - Scale(31)));
        TextRenderer.DrawText(
            g,
            Strings.Get(row.Entry.DescriptionKey),
            _descriptionFont,
            descriptionRect,
            Theme.TextMuted,
            TextFormatFlags.Left
            | TextFormatFlags.Top
            | TextFormatFlags.WordBreak
            | TextFormatFlags.EndEllipsis
            | TextFormatFlags.NoPadding);
    }

    private int HitTest(Point location)
    {
        var y = location.Y + _scroll.Value;
        foreach (var row in _rows)
        {
            if (row.IsHeader || y < row.Top || y >= row.Top + row.Height)
            {
                continue;
            }
            return row.ResultIndex;
        }
        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var hit = HitTest(e.Location);
        if (hit == _hoverIndex)
        {
            return;
        }
        _hoverIndex = hit;
        Cursor = hit >= 0 ? Cursors.Hand : Cursors.Default;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hoverIndex == -1)
        {
            return;
        }
        _hoverIndex = -1;
        Cursor = Cursors.Default;
        Invalidate();
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button != MouseButtons.Left)
        {
            return;
        }

        var hit = HitTest(e.Location);
        if (hit < 0)
        {
            return;
        }

        SelectedIndex = hit;
        var entry = SelectedEntry;
        if (entry is not null)
        {
            EntryActivated?.Invoke(this, entry);
        }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (_scroll.Visible)
        {
            _scroll.ScrollBy(-Math.Sign(e.Delta) * Scale(56));
            return;
        }
        base.OnMouseWheel(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _sectionFont.Dispose();
            _titleFont.Dispose();
            _descriptionFont.Dispose();
        }
        base.Dispose(disposing);
    }
}
