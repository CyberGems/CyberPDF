using CyberPDF.Common.I18n;
using CyberPDF.Common.Settings;
using CyberPDF.UI.Theming;

namespace CyberPDF.UI.Controls;

/// <summary>
/// Results list for the Settings search. Filters matching entries across all
/// sections, groups them by section header, and hands the chosen entry back to
/// the dialog, which switches to that section and focuses the real control.
/// Everything is painted from theme tokens using pixel-scaled fonts.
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
        BackColor = Theme.Bg,
        Visible = false,
    };

    private Font _sectionFont = new("Segoe UI", 11f, FontStyle.Bold, GraphicsUnit.Pixel);
    private Font _titleFont = new("Segoe UI", 13f, FontStyle.Bold, GraphicsUnit.Pixel);
    private Font _descriptionFont = new("Segoe UI", 11.5f, FontStyle.Regular, GraphicsUnit.Pixel);
    private readonly List<Row> _rows = [];

    private IReadOnlyList<SettingsSearchEntry> _entries = Array.Empty<SettingsSearchEntry>();
    private float _scale = 1f;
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

    internal void ApplyScale(float scale)
    {
        var next = scale > 0f ? scale : 1f;
        _scale = next;

        var oldSection = _sectionFont;
        var oldTitle = _titleFont;
        var oldDesc = _descriptionFont;

        _sectionFont = new Font("Segoe UI", 10.5f * _scale, FontStyle.Bold, GraphicsUnit.Pixel);
        _titleFont = new Font("Segoe UI", 13f * _scale, FontStyle.Bold, GraphicsUnit.Pixel);
        _descriptionFont = new Font("Segoe UI", 11.5f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);

        oldSection.Dispose();
        oldTitle.Dispose();
        oldDesc.Dispose();

        _scroll.Width = Math.Max(8, Scale(10));
        RebuildLayout();
        Invalidate();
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

    private int Scale(int px) => Math.Max(1, (int)Math.Round(px * _scale));

    private int ViewportHeight => Math.Max(0, ClientSize.Height);

    private int ContentWidth => Math.Max(1, ClientSize.Width - (_scroll.Visible ? _scroll.Width + Scale(6) : 0));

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
        var top = Scale(2);
        var lastSection = -1;
        var resultIndex = 0;
        foreach (var entry in _entries)
        {
            if (entry.Section != lastSection)
            {
                if (lastSection >= 0)
                {
                    top += Scale(8);
                }
                lastSection = entry.Section;
                var headerHeight = Scale(28);
                _rows.Add(new Row(entry, true, top, headerHeight, -1));
                top += headerHeight;
            }

            var rowHeight = Scale(66);
            _rows.Add(new Row(entry, false, top, rowHeight, resultIndex));
            top += rowHeight;
            resultIndex++;
        }

        height = top + Scale(6);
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

    protected override void OnBackColorChanged(EventArgs e)
    {
        base.OnBackColorChanged(e);
        _scroll.BackColor = BackColor;
        _scroll.Invalidate();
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
        var label = Strings.Get(row.Entry.SectionKey).ToUpperInvariant();
        const TextFormatFlags measureFlags =
            TextFormatFlags.NoPadding
            | TextFormatFlags.SingleLine
            | TextFormatFlags.NoPrefix;
        const TextFormatFlags drawFlags =
            TextFormatFlags.Left
            | TextFormatFlags.VerticalCenter
            | TextFormatFlags.SingleLine
            | TextFormatFlags.NoPadding
            | TextFormatFlags.NoPrefix;
        var textSize = TextRenderer.MeasureText(
            g,
            label,
            _sectionFont,
            new Size(int.MaxValue, int.MaxValue),
            measureFlags);
        var rect = new Rectangle(
            Scale(2),
            top + Scale(2),
            Math.Min(Math.Max(1, width - Scale(4)), textSize.Width + Scale(8)),
            row.Height - Scale(4));
        TextRenderer.DrawText(
            g,
            label,
            _sectionFont,
            rect,
            Theme.CurrentTheme == AppTheme.Gray ? Theme.Text : Theme.Accent,
            drawFlags);

        var lineStart = rect.Right + Scale(8);
        var lineEnd = width - Scale(2);
        if (lineEnd - lineStart > Scale(16))
        {
            var midY = rect.Y + rect.Height / 2;
            using var pen = new Pen(Theme.ModalSectionDivider, 1f);
            g.DrawLine(pen, lineStart, midY, lineEnd, midY);
        }
    }

    private void DrawResult(Graphics g, Row row, int top, int width)
    {
        var rect = new Rectangle(
            1,
            top + Scale(3),
            Math.Max(1, width - 3),
            row.Height - Scale(6));
        var selected = row.ResultIndex == _selectedIndex;
        var hovered = row.ResultIndex == _hoverIndex;
        var radius = Scale(10);

        if (selected)
        {
            ThemePainter.FillRounded(g, rect, radius, Theme.Selection);
            ThemePainter.DrawRounded(g, rect, radius, Theme.Accent, 1.4f);
        }
        else if (hovered)
        {
            ThemePainter.FillRounded(g, rect, radius, Theme.Hover);
            ThemePainter.DrawRounded(g, rect, radius, Theme.BorderStrong, 1f);
        }
        else
        {
            ThemePainter.FillRounded(g, rect, radius, Theme.Surface);
            ThemePainter.DrawRounded(g, rect, radius, Theme.Border, 1f);
        }

        var chevronReserve = (selected || hovered) ? Scale(24) : 0;
        var textX = rect.X + Scale(14);
        var textWidth = Math.Max(1, rect.Width - Scale(28) - chevronReserve);
        var titleRect = new Rectangle(textX, rect.Y + Scale(9), textWidth, Scale(20));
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
            | TextFormatFlags.NoPadding
            | TextFormatFlags.NoPrefix);

        var descriptionRect = new Rectangle(
            textX,
            rect.Y + Scale(30),
            textWidth,
            Math.Max(1, rect.Height - Scale(36)));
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
            | TextFormatFlags.NoPadding
            | TextFormatFlags.NoPrefix);

        if (selected || hovered)
        {
            var iconSize = Scale(14);
            var iconRect = new Rectangle(
                rect.Right - Scale(12) - iconSize,
                rect.Y + (rect.Height - iconSize) / 2,
                iconSize,
                iconSize);
            Icons.Draw(
                g,
                IconKind.ChevronRight,
                iconRect,
                selected ? (Theme.CurrentTheme == AppTheme.Gray ? Theme.Text : Theme.Accent) : Theme.TextMuted,
                1.5f);
        }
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
