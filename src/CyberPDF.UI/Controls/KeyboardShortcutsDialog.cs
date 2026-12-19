using System.Runtime.InteropServices;
using CyberPDF.Common.I18n;
using CyberPDF.UI.Services;
using CyberPDF.UI.Theming;

namespace CyberPDF.UI.Controls;

/// <summary>
/// Suite-style keyboard shortcuts reference modal for CyberPDF. Groups are
/// built from <see cref="KeyboardShortcutsSheet"/>, filtered as the user types
/// and painted with the current theme palette. The search field is an
/// <see cref="UndoableTextBox"/>, so its right-click menu follows the suite
/// text-field standard.
/// </summary>
public sealed class KeyboardShortcutsDialog : Form
{
    private const int DesignWidth = 640;
    private const int DesignHeight = 600;
    private const int HeaderHeight = 58;
    private const int SearchBarHeight = 52;
    private const int FooterHeight = 56;
    private const int BodyPaddingX = 24;

    private readonly IReadOnlyList<ShortcutGroup> _allGroups;
    private readonly ThemedToolTip _toolTip = new();

    private readonly BufferedPanel _header = new();
    private readonly Label _titleLabel = new();
    private readonly Label _subtitleLabel = new();
    private readonly ToolButton _closeButton = new();

    private readonly BufferedPanel _searchBar = new();
    private readonly BufferedPanel _searchHost = new();
    private readonly UndoableTextBox _searchField = new();
    private readonly ToolButton _searchClearButton = new();

    private readonly ShortcutsListPanel _listPanel = new();

    private readonly BufferedPanel _footer = new();
    private readonly ShortcutActionButton _footerCloseButton = new();

    private IReadOnlyList<ShortcutGroup> _visibleGroups;
    private bool _cloaked;

    public KeyboardShortcutsDialog()
    {
        _allGroups = KeyboardShortcutsSheet.Build();
        _visibleGroups = _allGroups;

        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        MaximizeBox = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96f, 96f);
        Font = new Font("Segoe UI", 9f, FontStyle.Regular, GraphicsUnit.Point);
        DoubleBuffered = true;
        SetStyle(
            ControlStyles.AllPaintingInWmPaint
            | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.UserPaint,
            true);
        KeyPreview = true;
        AccessibleRole = AccessibleRole.Dialog;
        AccessibleName = Strings.Get("ShortcutsSheetTitle");

        ClientSize = new Size(DesignWidth, DesignHeight);

        SuspendLayout();
        BuildHeader();
        BuildSearchBar();
        BuildBody();
        BuildFooter();

        Controls.Add(_listPanel);
        Controls.Add(_searchBar);
        Controls.Add(_header);
        Controls.Add(_footer);

        RefreshContent();
        ResumeLayout(false);
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            // Fixed-size modal: clip children and composite once off-screen so
            // the grouped list never draws progressively when opened.
            cp.Style |= 0x02000000;
            cp.ExStyle |= 0x02000000;
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        DwmWindow.TrySetTransitionsForcedDisabled(Handle, disabled: true);
        _cloaked = DwmWindow.TrySetCloaked(Handle, true);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        try
        {
            PerformLayout();
            LayoutFooter();
            Invalidate(true);
            Update();
            DwmWindow.Flush();
        }
        finally
        {
            UncloakIfNeeded();
        }
        ActiveControl = _searchField;
        FocusSearch();
        BeginInvoke(new Action(() =>
        {
            if (!IsDisposed && Visible)
            {
                FocusSearch();
            }
        }));
    }

    private void UncloakIfNeeded()
    {
        if (_cloaked && IsHandleCreated && !IsDisposed)
        {
            DwmWindow.TrySetCloaked(Handle, false);
        }
        _cloaked = false;
    }

    private void BuildHeader()
    {
        _header.Dock = DockStyle.Top;
        _header.Height = HeaderHeight;
        _header.MouseDown += TitleBarMouseDown;
        _header.Paint += (_, e) =>
        {
            var scale = DeviceDpi <= 0 ? 1f : DeviceDpi / 96f;
            var iconSize = Math.Max(12, (int)Math.Round(18 * scale));
            var bounds = new Rectangle((int)Math.Round(18 * scale), (_header.Height - iconSize) / 2, iconSize, iconSize);
            Icons.Draw(e.Graphics, IconKind.Help, bounds, Theme.Accent, 1.45f);
            using var pen = new Pen(Theme.Border);
            e.Graphics.DrawLine(pen, 0, _header.Height - 1, _header.Width, _header.Height - 1);
        };

        _titleLabel.AutoSize = false;
        _titleLabel.BackColor = Theme.Surface;
        _titleLabel.TextAlign = ContentAlignment.MiddleLeft;
        _titleLabel.Font = new Font("Segoe UI", 11.5f, FontStyle.Bold, GraphicsUnit.Point);
        _titleLabel.Bounds = new Rectangle(46, 9, DesignWidth - 46 - 42 - 16, 22);
        _titleLabel.MouseDown += TitleBarMouseDown;

        _subtitleLabel.AutoSize = false;
        _subtitleLabel.BackColor = Theme.Surface;
        _subtitleLabel.TextAlign = ContentAlignment.MiddleLeft;
        _subtitleLabel.Font = new Font("Segoe UI", 8.25f, FontStyle.Regular, GraphicsUnit.Point);
        _subtitleLabel.Bounds = new Rectangle(46, 32, DesignWidth - 46 - 42 - 16, 18);
        _subtitleLabel.MouseDown += TitleBarMouseDown;

        _closeButton.Icon = IconKind.Close;
        _closeButton.Dock = DockStyle.Right;
        _closeButton.Width = 42;
        _closeButton.BackColor = Theme.Surface;
        _closeButton.IsWindowChrome = true;
        _closeButton.CornerRadius = 0;
        _closeButton.IsDanger = true;
        _closeButton.AccessibleName = Strings.Get("CloseWindow");
        _closeButton.TabIndex = 2;
        _closeButton.Click += (_, _) => Close();
        _toolTip.Attach(_closeButton, () => Strings.Get("CloseWindow"), () => "Esc");

        _header.Controls.Add(_titleLabel);
        _header.Controls.Add(_subtitleLabel);
        _header.Controls.Add(_closeButton);
    }

    private void BuildSearchBar()
    {
        _searchBar.Dock = DockStyle.Top;
        _searchBar.Height = SearchBarHeight;

        _searchHost.Name = "ShortcutsSearchHost";
        _searchHost.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
        _searchHost.Bounds = new Rectangle(BodyPaddingX, 8, DesignWidth - BodyPaddingX * 2, 36);
        _searchHost.Padding = new Padding(30, 6, 30, 5);
        _searchHost.Paint += (_, e) =>
        {
            var g = e.Graphics;
            ThemePainter.PrepareHighQuality(g);
            var focused = _searchField.Focused;
            var rect = new Rectangle(0, 0, _searchHost.Width - 1, _searchHost.Height - 1);
            ThemePainter.FillRounded(g, rect, 8, Theme.Canvas);
            ThemePainter.DrawRounded(g, rect, 8, focused ? Theme.Accent : Theme.Border, focused ? 1.5f : 1f);

            var scale = DeviceDpi <= 0 ? 1f : DeviceDpi / 96f;
            var iconSize = Math.Max(12, (int)Math.Round(15 * scale));
            var iconRect = new Rectangle(
                (int)Math.Round(10 * scale),
                (_searchHost.Height - iconSize) / 2,
                iconSize,
                iconSize);
            Icons.Draw(g, IconKind.Search, iconRect, focused ? Theme.Accent : Theme.TextMuted, 1.45f);
        };
        _searchHost.Click += (_, _) => FocusSearch();
        _searchHost.Resize += (_, _) => PositionSearchClearButton();

        _searchField.Name = "ShortcutsSearchField";
        _searchField.BorderStyle = BorderStyle.None;
        _searchField.BackColor = Theme.Canvas;
        _searchField.ForeColor = Theme.Text;
        _searchField.Font = new Font("Segoe UI", 9f, FontStyle.Regular, GraphicsUnit.Point);
        _searchField.Dock = DockStyle.Fill;
        _searchField.AccessibleRole = AccessibleRole.Text;
        _searchField.TabIndex = 0;
        _searchField.TextChanged += (_, _) => ApplyFilter();
        _searchField.GotFocus += (_, _) => _searchHost.Invalidate();
        _searchField.LostFocus += (_, _) => _searchHost.Invalidate();

        _searchClearButton.Name = "ShortcutsSearchClearButton";
        _searchClearButton.Icon = IconKind.Close;
        _searchClearButton.ShowBorder = false;
        _searchClearButton.CornerRadius = 4;
        _searchClearButton.BackColor = Theme.Canvas;
        _searchClearButton.TabStop = false;
        _searchClearButton.Visible = false;
        _searchClearButton.Click += (_, _) => ClearSearch(focusField: true);

        _searchHost.Controls.Add(_searchField);
        _searchHost.Controls.Add(_searchClearButton);
        _searchBar.Controls.Add(_searchHost);
    }

    private void PositionSearchClearButton()
    {
        var scale = DeviceDpi <= 0 ? 1f : DeviceDpi / 96f;
        var size = (int)Math.Round(22 * scale);
        _searchClearButton.Bounds = new Rectangle(
            _searchHost.ClientSize.Width - (int)Math.Round(26 * scale),
            (_searchHost.ClientSize.Height - size) / 2,
            size,
            size);
    }

    private void BuildBody()
    {
        _listPanel.Name = "ShortcutsListPanel";
        _listPanel.Dock = DockStyle.Fill;
    }

    private void BuildFooter()
    {
        _footer.Dock = DockStyle.Bottom;
        _footer.Height = FooterHeight;
        _footer.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.Border);
            e.Graphics.DrawLine(pen, 0, 0, _footer.Width, 0);
        };
        _footer.Resize += (_, _) => LayoutFooter();

        _footerCloseButton.Text = Strings.Get("SettingsClose");
        _footerCloseButton.KeyLabel = "Esc";
        _footerCloseButton.AccessibleName = Strings.Get("SettingsClose");
        _footerCloseButton.TabIndex = 1;
        _footerCloseButton.Click += (_, _) => Close();
        _toolTip.Attach(_footerCloseButton, () => Strings.Get("SettingsClose"), () => "Esc");
        _footer.Controls.Add(_footerCloseButton);
    }

    private void LayoutFooter()
    {
        var scale = DeviceDpi <= 0 ? 1f : DeviceDpi / 96f;
        var height = (int)Math.Round(34 * scale);
        _footerCloseButton.Height = height;
        _footerCloseButton.Width = _footerCloseButton.MeasureWidth(scale);
        _footerCloseButton.Location = new Point(
            _footer.ClientSize.Width - (int)Math.Round(BodyPaddingX * scale) - _footerCloseButton.Width,
            (_footer.ClientSize.Height - height) / 2);
    }

    // --- Content and search ------------------------------------------------

    internal UndoableTextBox SearchField => _searchField;

    internal IReadOnlyList<ShortcutGroup> VisibleGroups => _visibleGroups;

    internal bool HandleDialogKeyDown(Keys keyCode)
    {
        if (keyCode == Keys.Escape)
        {
            if (_searchField.TextLength > 0)
            {
                ClearSearch(focusField: true);
            }
            else
            {
                Close();
            }
            return true;
        }
        return false;
    }

    internal void RefreshContentForTest() => RefreshContent();

    internal void ApplyFilterForTest(string query)
    {
        _searchField.Text = query;
        Application.DoEvents();
    }

    private void FocusSearch()
    {
        if (IsDisposed || !Visible || !_searchField.CanFocus)
        {
            return;
        }
        _searchField.Focus();
    }

    private void ClearSearch(bool focusField)
    {
        if (_searchField.TextLength > 0)
        {
            _searchField.Text = string.Empty;
        }
        if (focusField)
        {
            FocusSearch();
        }
    }

    private void ApplyFilter()
    {
        _visibleGroups = KeyboardShortcutsSheet.Filter(_allGroups, _searchField.Text);
        _listPanel.SetGroups(_visibleGroups);
        _searchClearButton.Visible = _searchField.TextLength > 0;
        _searchHost.Invalidate();
        _searchBar.Invalidate();
    }

    private void RefreshContent()
    {
        var title = Strings.Get("ShortcutsSheetTitle");
        Text = title;
        AccessibleName = title;
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        _header.BackColor = Theme.Surface;
        _searchBar.BackColor = Theme.Bg;
        _searchHost.BackColor = Theme.Canvas;
        _searchField.BackColor = Theme.Canvas;
        _searchField.ForeColor = Theme.Text;
        _searchClearButton.BackColor = Theme.Canvas;
        _listPanel.BackColor = Theme.Bg;
        _footer.BackColor = Theme.Surface;

        _titleLabel.Text = title;
        _titleLabel.ForeColor = Theme.Text;
        _subtitleLabel.Text = Strings.Get("ShortcutsSheetSubtitle");
        _subtitleLabel.ForeColor = Theme.TextMuted;
        _closeButton.BackColor = Theme.Surface;

        _searchField.CueText = Strings.Get("ShortcutsSheetSearch");
        _searchField.AccessibleName = Strings.Get("ShortcutsSheetSearch");
        _searchClearButton.AccessibleName = Strings.Get("SettingsSearchClear");
        _listPanel.EmptyText = Strings.Get("ShortcutsSheetNoResults");

        _footerCloseButton.Text = Strings.Get("SettingsClose");
        _footerCloseButton.AccessibleName = Strings.Get("SettingsClose");
        _footerCloseButton.BackColor = Theme.Surface;
        _footerCloseButton.ForeColor = Theme.Text;

        PositionSearchClearButton();
        LayoutFooter();
        _header.Invalidate();
        _searchHost.Invalidate();
        _listPanel.RefreshTheme();
        _footer.Invalidate();
        _footerCloseButton.Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            UncloakIfNeeded();
            _toolTip.Dispose();
        }
        base.Dispose(disposing);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (HandleDialogKeyDown(e.KeyCode))
        {
            e.Handled = true;
            e.SuppressKeyPress = true;
        }
        base.OnKeyDown(e);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.F))
        {
            FocusSearch();
            _searchField.SelectAll();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var border = new Pen(Theme.BorderStrong);
        e.Graphics.DrawRectangle(border, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
    }

    private void TitleBarMouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left)
        {
            return;
        }
        ReleaseCapture();
        SendMessage(Handle, 0x00A1, 2, IntPtr.Zero);
    }

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessage(IntPtr hWnd, int message, IntPtr wParam, IntPtr lParam);

    /// <summary>Custom-painted grouped shortcut list with a themed empty state.</summary>
    private sealed class ShortcutsListPanel : Panel
    {
        private const int ChipPaddingX = 8;
        private const int ChipGap = 6;
        private const int RowGap = 4;
        private const int GroupGap = 10;
        private const int LabelGap = 14;
        private const int WsClipChildren = 0x02000000;

        private readonly Font _labelFont = new("Segoe UI", 9.25f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _groupFont = new("Segoe UI", 8.25f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _chipFont = new("Consolas", 8.25f, FontStyle.Regular, GraphicsUnit.Point);

        private IReadOnlyList<ShortcutGroup> _groups = Array.Empty<ShortcutGroup>();
        private string _emptyText = string.Empty;
        private bool _updatingScrollSize;

        public ShortcutsListPanel()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw
                | ControlStyles.UserPaint,
                true);
            UpdateStyles();
            AutoScroll = true;
            BackColor = Theme.Bg;
            AccessibleRole = AccessibleRole.List;
            AccessibleName = Strings.Get("ShortcutsSheetTitle");
            TabStop = false;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.Style |= WsClipChildren;
                return cp;
            }
        }

        public string EmptyText
        {
            get => _emptyText;
            set
            {
                _emptyText = value ?? string.Empty;
                Invalidate();
            }
        }

        public void SetGroups(IReadOnlyList<ShortcutGroup> groups)
        {
            _groups = groups;
            _updatingScrollSize = true;
            try
            {
                AutoScrollPosition = Point.Empty;
            }
            finally
            {
                _updatingScrollSize = false;
            }
            UpdateScrollSize();
            Invalidate();
        }

        public void RefreshTheme()
        {
            BackColor = Theme.Bg;
            UpdateScrollSize();
            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (!_updatingScrollSize)
            {
                UpdateScrollSize();
            }
        }

        private void UpdateScrollSize()
        {
            if (IsDisposed)
            {
                return;
            }
            _updatingScrollSize = true;
            try
            {
                if (_groups.Count == 0)
                {
                    AutoScrollMinSize = Size.Empty;
                    AutoScrollPosition = Point.Empty;
                    return;
                }
                var scale = DeviceDpi <= 0 ? 1f : DeviceDpi / 96f;
                var rows = BuildRows(scale, ContentWidth(scale));
                AutoScrollMinSize = new Size(0, rows.TotalHeight);
            }
            finally
            {
                _updatingScrollSize = false;
            }
        }

        private int ContentWidth(float scale)
        {
            var pad = (int)Math.Round(BodyPaddingX * scale);
            return Math.Max(1, ClientSize.Width - pad * 2);
        }

        private sealed record RowLayout(
            bool IsHeader,
            string Label,
            ShortcutEntry? Entry,
            int LabelWidth,
            int[] ChipWidths,
            int SlashWidth,
            int ChipsTotal,
            int Height,
            int TopGap);

        private sealed record LayoutRows(IReadOnlyList<RowLayout> Rows, int TotalHeight);

        private LayoutRows BuildRows(float scale, int contentWidth)
        {
            int S(int px) => (int)Math.Round(px * scale);
            var rows = new List<RowLayout>();
            var chipHeight = S(22);
            var groupHeight = S(28);
            var slashWidth = TextRenderer.MeasureText("/", _chipFont, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
            var y = S(14);

            foreach (var group in _groups)
            {
                var topGap = rows.Count == 0 ? 0 : S(GroupGap);
                y += topGap + groupHeight;
                rows.Add(new RowLayout(true, group.Label, null, contentWidth, [], 0, 0, groupHeight, topGap));

                foreach (var entry in group.Entries)
                {
                    var chipWidths = new int[entry.Chords.Count];
                    var chipsTotal = 0;
                    for (var i = 0; i < entry.Chords.Count; i++)
                    {
                        var textWidth = TextRenderer.MeasureText(
                            entry.Chords[i],
                            _chipFont,
                            Size.Empty,
                            TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
                        var chipWidth = Math.Max(S(26), textWidth + S(ChipPaddingX) * 2);
                        chipWidths[i] = chipWidth;
                        chipsTotal += chipWidth;
                        if (i > 0)
                        {
                            chipsTotal += slashWidth + S(ChipGap) * 2;
                        }
                    }

                    var reserved = Math.Min(chipsTotal + S(LabelGap), (int)(contentWidth * 0.62f));
                    var labelWidth = Math.Max(S(120), contentWidth - reserved);
                    var labelHeight = TextRenderer.MeasureText(
                        entry.Label,
                        _labelFont,
                        new Size(labelWidth, int.MaxValue),
                        TextFormatFlags.WordBreak | TextFormatFlags.NoPadding).Height;
                    var height = Math.Max(chipHeight, labelHeight) + S(8);
                    rows.Add(new RowLayout(false, entry.Label, entry, labelWidth, chipWidths, slashWidth, chipsTotal, height, S(RowGap)));
                    y += height;
                }
            }

            return new LayoutRows(rows, y + S(18));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Theme.Bg);
            ThemePainter.PrepareHighQuality(g);
            var scale = DeviceDpi <= 0 ? 1f : DeviceDpi / 96f;
            int S(int px) => (int)Math.Round(px * scale);

            if (_groups.Count == 0)
            {
                var emptyRect = new Rectangle(
                    S(BodyPaddingX) + S(20),
                    S(20),
                    Math.Max(1, ClientSize.Width - S(BodyPaddingX) * 2 - S(40)),
                    Math.Max(1, ClientSize.Height - S(40)));
                TextRenderer.DrawText(
                    g,
                    _emptyText,
                    _labelFont,
                    emptyRect,
                    Theme.TextMuted,
                    TextFormatFlags.HorizontalCenter
                    | TextFormatFlags.VerticalCenter
                    | TextFormatFlags.WordBreak
                    | TextFormatFlags.NoPadding);
                return;
            }

            var contentWidth = ContentWidth(scale);
            var padX = S(BodyPaddingX);
            var chipHeight = S(22);
            var layout = BuildRows(scale, contentWidth);
            g.TranslateTransform(0, AutoScrollPosition.Y);

            var y = S(14);
            var chipTextFlags = TextFormatFlags.HorizontalCenter
                | TextFormatFlags.VerticalCenter
                | TextFormatFlags.NoPadding
                | TextFormatFlags.SingleLine;
            foreach (var row in layout.Rows)
            {
                y += row.TopGap;
                if (row.IsHeader)
                {
                    TextRenderer.DrawText(
                        g,
                        row.Label,
                        _groupFont,
                        new Rectangle(padX, y, contentWidth, row.Height),
                        Theme.Accent,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
                }
                else
                {
                    TextRenderer.DrawText(
                        g,
                        row.Label,
                        _labelFont,
                        new Rectangle(padX, y, row.LabelWidth, row.Height),
                        Theme.Text,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);

                    var x = padX + contentWidth - row.ChipsTotal;
                    var chipY = y + (row.Height - chipHeight) / 2;
                    for (var i = 0; i < row.ChipWidths.Length; i++)
                    {
                        var chipWidth = row.ChipWidths[i];
                        var chipRect = new Rectangle(x, chipY, chipWidth, chipHeight);
                        ThemePainter.FillRounded(g, chipRect, S(5), Theme.SurfaceAlt);
                        ThemePainter.DrawRounded(g, chipRect, S(5), Theme.Border, 1f);
                        TextRenderer.DrawText(
                            g,
                            row.Entry!.Chords[i],
                            _chipFont,
                            chipRect,
                            Theme.Text,
                            chipTextFlags);
                        x += chipWidth;
                        if (i < row.ChipWidths.Length - 1)
                        {
                            x += S(ChipGap);
                            TextRenderer.DrawText(
                                g,
                                "/",
                                _chipFont,
                                new Rectangle(x, chipY, row.SlashWidth, chipHeight),
                                Theme.TextMuted,
                                chipTextFlags);
                            x += row.SlashWidth + S(ChipGap);
                        }
                    }
                }
                y += row.Height;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _labelFont.Dispose();
                _groupFont.Dispose();
                _chipFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    /// <summary>
    /// Footer action painted with a trailing key badge (Esc) inside the button,
    /// following the suite dialog action bar standard.
    /// </summary>
    private sealed class ShortcutActionButton : Control
    {
        private const TextFormatFlags Flags =
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;

        private readonly Font _keyFont = new("Segoe UI", 8f, FontStyle.Regular, GraphicsUnit.Point);
        private bool _hovered;
        private bool _pressed;

        public ShortcutActionButton()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw
                | ControlStyles.UserPaint
                | ControlStyles.SupportsTransparentBackColor
                | ControlStyles.Selectable,
                true);
            BackColor = Theme.Surface;
            TabStop = true;
            AccessibleRole = AccessibleRole.PushButton;
            Cursor = Cursors.Hand;
        }

        public string KeyLabel { get; set; } = string.Empty;

        public int MeasureWidth(float scale)
        {
            var s = scale <= 0 ? 1f : scale;
            int S(int px) => (int)Math.Round(px * s);
            var textWidth = TextRenderer.MeasureText(Text, Font, Size.Empty, Flags).Width;
            var keyWidth = Math.Max(S(28), TextRenderer.MeasureText(KeyLabel, _keyFont, Size.Empty, Flags).Width + S(12));
            return Math.Max(S(92), S(12) * 2 + textWidth + S(8) + keyWidth);
        }

        public void PerformClick()
        {
            if (Enabled) OnClick(EventArgs.Empty);
        }

        protected override AccessibleObject CreateAccessibilityInstance() => new ActionButtonAccessibleObject(this);

        protected override void OnMouseEnter(EventArgs e)
        {
            _hovered = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hovered = false;
            _pressed = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                _pressed = true;
                Invalidate();
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && _pressed)
            {
                _pressed = false;
                Invalidate();
            }
            base.OnMouseUp(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode is Keys.Space or Keys.Enter)
            {
                PerformClick();
                e.Handled = true;
            }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            ThemePainter.PrepareHighQuality(g);
            var scale = DeviceDpi <= 0 ? 1f : DeviceDpi / 96f;
            int S(int px) => (int)Math.Round(px * scale);
            var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
            var fill = _pressed ? Theme.Pressed : _hovered ? Theme.Hover : Theme.SurfaceAlt;
            ThemePainter.FillRounded(g, bounds, S(7), fill);
            ThemePainter.DrawRounded(g, bounds, S(7), _hovered || Focused ? Theme.BorderStrong : Theme.Border, 1f);
            if (Focused && ShowFocusCues)
            {
                ThemePainter.DrawRounded(g, bounds, S(7), Theme.Accent, 1.5f);
            }

            var textWidth = TextRenderer.MeasureText(g, Text, Font, Size.Empty, Flags).Width;
            var keyWidth = Math.Max(S(28), TextRenderer.MeasureText(g, KeyLabel, _keyFont, Size.Empty, Flags).Width + S(12));
            var chipHeight = S(20);
            var chipRect = new Rectangle(Width - S(10) - keyWidth, (Height - chipHeight) / 2, keyWidth, chipHeight);
            var labelRect = new Rectangle(S(12), 0, Math.Max(0, chipRect.Left - S(8) - S(12)), Height);
            var textX = labelRect.X + Math.Max(0, (labelRect.Width - textWidth) / 2);
            TextRenderer.DrawText(
                g,
                Text,
                Font,
                new Rectangle(textX, 0, labelRect.Width, Height),
                Theme.Text,
                Flags);

            ThemePainter.FillRounded(g, chipRect, S(4), Theme.Surface);
            ThemePainter.DrawRounded(g, chipRect, S(4), Theme.BorderStrong, 1f);
            TextRenderer.DrawText(
                g,
                KeyLabel,
                _keyFont,
                chipRect,
                Theme.TextMuted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _keyFont.Dispose();
            base.Dispose(disposing);
        }

        private sealed class ActionButtonAccessibleObject : ControlAccessibleObject
        {
            private readonly ShortcutActionButton _owner;

            public ActionButtonAccessibleObject(ShortcutActionButton owner) : base(owner) => _owner = owner;

            public override string? DefaultAction => _owner.Enabled ? "Press" : null;

            public override void DoDefaultAction() => _owner.PerformClick();
        }
    }
}
