using CyberPDF.Common.Settings;
using CyberPDF.Common.I18n;
using CyberPDF.UI.Theming;

namespace CyberPDF.UI.Controls;

/// <summary>
/// Tab switcher popup, the suite's web pattern: a themed panel below the tab
/// strip with a search box, one row per open tab (title, path and a hover
/// close button), a live count, and Close all guarded by an inline
/// confirmation. Opens from the count button on the strip.
/// </summary>
public sealed class TabSwitcherPopup : Form
{
    private IReadOnlyList<DocumentTabItem> _tabs = Array.Empty<DocumentTabItem>();
    private int _activeIndex = -1;

    private readonly Label _titleLabel = new();
    private readonly Label _countLabel = new();
    private readonly UndoableTextBox _searchBox = new();
    private readonly Panel _listPanel = new();
    private readonly Button _closeAllButton = new();
    private readonly Button _closeDuplicatesButton = new();
    private readonly Label _confirmLabel = new();
    private readonly Button _cancelButton = new();
    private readonly Button _confirmButton = new();
    private readonly List<SwitcherRow> _rows = new();

    private bool _confirming;
    private int _focusedRow;
    private Point _clampAnchor;
    private bool _clampEnabled;
    private float _chromeScale = 1f;

    public TabSwitcherPopup()
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        MinimizeBox = false;
        MaximizeBox = false;
        // The framework's per-monitor DPI handling makes a top-level borderless
        // form flap between the system and monitor DPI contexts, rescaling it
        // visibly on every move. Scaling is done manually instead: the popup
        // is authored at 96 DPI and rescaled once for the anchor monitor
        // before it is shown, so nothing ever rescales it again.
        AutoScaleMode = AutoScaleMode.None;
        Font = new Font("Segoe UI", 9f, FontStyle.Regular, GraphicsUnit.Point);
        KeyPreview = true;
        DoubleBuffered = true;
        Padding = new Padding(1);

        LayoutChrome(1f);

        _searchBox.TextChanged += (_, _) => RebuildRows();

        _closeDuplicatesButton.FlatStyle = FlatStyle.Flat;
        _closeDuplicatesButton.FlatAppearance.BorderSize = 0;
        _closeDuplicatesButton.UseVisualStyleBackColor = false;
        _closeDuplicatesButton.Cursor = Cursors.Hand;
        _closeDuplicatesButton.Click += (_, _) =>
        {
            CloseDuplicatesRequested?.Invoke(this, EventArgs.Empty);
            Close();
        };

        _closeAllButton.FlatStyle = FlatStyle.Flat;
        _closeAllButton.FlatAppearance.BorderSize = 0;
        _closeAllButton.UseVisualStyleBackColor = false;
        _closeAllButton.Cursor = Cursors.Hand;
        _closeAllButton.Click += (_, _) => SetConfirming(true);

        _confirmLabel.AutoSize = false;
        _confirmLabel.TextAlign = ContentAlignment.MiddleLeft;
        _confirmLabel.BackColor = Color.Transparent;
        _confirmLabel.Visible = false;

        _cancelButton.FlatStyle = FlatStyle.Flat;
        _cancelButton.FlatAppearance.BorderSize = 1;
        _cancelButton.FlatAppearance.BorderColor = Theme.Border;
        _cancelButton.UseVisualStyleBackColor = false;
        _cancelButton.Cursor = Cursors.Hand;
        _cancelButton.Visible = false;
        _cancelButton.Click += (_, _) => SetConfirming(false);

        _confirmButton.FlatStyle = FlatStyle.Flat;
        _confirmButton.FlatAppearance.BorderSize = 1;
        _confirmButton.FlatAppearance.BorderColor = Theme.Accent;
        _confirmButton.UseVisualStyleBackColor = false;
        _confirmButton.Cursor = Cursors.Hand;
        _confirmButton.Visible = false;
        _confirmButton.Click += (_, _) =>
        {
            SetConfirming(false);
            CloseAllRequested?.Invoke(this, EventArgs.Empty);
            Close();
        };

        Controls.AddRange([_searchBox, _listPanel, _titleLabel, _countLabel, _closeAllButton, _confirmLabel, _cancelButton, _confirmButton]);
        // Keep the label behind every action so it can never intercept clicks
        // or hide the hover cursor from Cancel and Close.
        _confirmLabel.SendToBack();

        Paint += (_, e) =>
        {
            using var border = new Pen(Theme.BorderStrong);
            e.Graphics.DrawRectangle(border, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
        };
        Deactivate += (_, _) => Close();
        // A borderless popup only resizes when the framework rescales it, so
        // every resize re-runs the anchor-monitor clamp.
        Resize += (_, _) => ClampNow();
    }

    /// <summary>
    /// Scales the whole popup for one monitor. Must be called before Show with
    /// the anchor monitor's DPI: the constructor-time
    /// <see cref="Control.DeviceDpi"/> is the system DPI, not the DPI of the
    /// monitor the popup opens on, and with per-monitor auto scaling the form
    /// rescales itself visibly while it is already on screen.
    /// </summary>
    public void SetChromeScale(float scale)
    {
        _chromeScale = scale <= 0 ? 1f : scale;
        LayoutChrome(_chromeScale);
        RebuildRows();
    }

    /// <summary>Places every chrome control for one scale factor.</summary>
    private void LayoutChrome(float scale)
    {
        ClientSize = new Size((int)Math.Round(440 * scale), (int)Math.Round(330 * scale));

        _titleLabel.AutoSize = false;
        _titleLabel.TextAlign = ContentAlignment.MiddleLeft;
        _titleLabel.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold, GraphicsUnit.Point);
        _titleLabel.Bounds = new Rectangle((int)Math.Round(10 * scale), (int)Math.Round(9 * scale), (int)Math.Round(280 * scale), (int)Math.Round(18 * scale));

        _countLabel.AutoSize = false;
        _countLabel.TextAlign = ContentAlignment.MiddleRight;
        _countLabel.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold, GraphicsUnit.Point);
        _countLabel.Bounds = new Rectangle(ClientSize.Width - (int)Math.Round(60 * scale), (int)Math.Round(9 * scale), (int)Math.Round(50 * scale), (int)Math.Round(18 * scale));

        _searchBox.Bounds = new Rectangle(
            (int)Math.Round(10 * scale),
            (int)Math.Round(32 * scale),
            ClientSize.Width - (int)Math.Round(20 * scale),
            (int)Math.Round(30 * scale));

        _listPanel.Bounds = new Rectangle(
            (int)Math.Round(6 * scale),
            (int)Math.Round(68 * scale),
            ClientSize.Width - (int)Math.Round(12 * scale),
            ClientSize.Height - (int)Math.Round(68 * scale) - (int)Math.Round(46 * scale));
        _listPanel.AutoScroll = true;
        _listPanel.BorderStyle = BorderStyle.None;

        var footerWidth = ClientSize.Width - (int)Math.Round(20 * scale);
        var buttonWidth = (footerWidth - (int)Math.Round(8 * scale)) / 2;
        _closeDuplicatesButton.Bounds = new Rectangle(
            (int)Math.Round(10 * scale),
            ClientSize.Height - (int)Math.Round(40 * scale),
            buttonWidth,
            (int)Math.Round(30 * scale));

        _closeAllButton.Bounds = new Rectangle(
            (int)Math.Round(10 * scale) + buttonWidth + (int)Math.Round(8 * scale),
            ClientSize.Height - (int)Math.Round(40 * scale),
            buttonWidth,
            (int)Math.Round(30 * scale));
        var confirmLeft = (int)Math.Round(10 * scale);
        var cancelLeft = ClientSize.Width - (int)Math.Round(190 * scale);
        _confirmLabel.Bounds = new Rectangle(
            confirmLeft,
            ClientSize.Height - (int)Math.Round(40 * scale),
            Math.Max((int)Math.Round(60 * scale), cancelLeft - confirmLeft - (int)Math.Round(8 * scale)),
            (int)Math.Round(30 * scale));

        _cancelButton.Bounds = new Rectangle(
            cancelLeft,
            ClientSize.Height - (int)Math.Round(40 * scale),
            (int)Math.Round(85 * scale),
            (int)Math.Round(30 * scale));

        _confirmButton.Bounds = new Rectangle(
            ClientSize.Width - (int)Math.Round(100 * scale),
            ClientSize.Height - (int)Math.Round(40 * scale),
            (int)Math.Round(90 * scale),
            (int)Math.Round(30 * scale));
    }

    /// <summary>
    /// Keeps the popup inside the monitor of its anchor point. WinForms
    /// realizes the form with a transient size and rescales it once the DPI
    /// settles, so a one-shot clamp computed right after Show uses a stale
    /// size and lets near-edge popups spill onto the next monitor.
    /// </summary>
    public void ClampTo(Point anchor)
    {
        _clampAnchor = anchor;
        _clampEnabled = true;
        ClampNow();
    }

    private void ClampNow()
    {
        if (!_clampEnabled || !Visible || IsDisposed)
        {
            return;
        }
        var area = Screen.FromPoint(_clampAnchor).WorkingArea;
        var x = Math.Clamp(_clampAnchor.X, area.Left, Math.Max(area.Left, area.Right - Width - 8));
        var y = Math.Clamp(_clampAnchor.Y, area.Top, Math.Max(area.Top, area.Bottom - Height - 8));
        var target = new Point(x, y);
        if (Location != target)
        {
            Location = target;
        }
    }

    public event EventHandler<int>? TabSelected;

    public event EventHandler<int>? TabCloseRequested;

    public event EventHandler? CloseAllRequested;

    public event EventHandler? CloseDuplicatesRequested;

    /// <summary>Replaces the tab list, keeping the current search filter.</summary>
    public void UpdateTabs(IReadOnlyList<DocumentTabItem> tabs, int activeIndex)
    {
        _tabs = tabs;
        _activeIndex = tabs.Count == 0 ? -1 : Math.Clamp(activeIndex, 0, tabs.Count - 1);
        _focusedRow = Math.Clamp(_focusedRow, 0, Math.Max(0, tabs.Count - 1));
        _confirmLabel.Text = tabs.Count == 1
            ? Strings.Get("TabsCloseConfirmOne")
            : Strings.Format("TabsCloseConfirmMany", tabs.Count);
        _closeAllButton.Text = Strings.Get("TabsCloseAll");
        var hasDuplicates = _tabs
            .GroupBy(tab => tab.FullPath, StringComparer.OrdinalIgnoreCase)
            .Any(group => group.Count() > 1);
        _closeDuplicatesButton.Text = Strings.Get("TabsCloseDuplicates");
        _closeDuplicatesButton.Enabled = hasDuplicates;
        _closeDuplicatesButton.ForeColor = Theme.TextMuted;
        _closeDuplicatesButton.BackColor = Theme.SurfaceAlt;
        _closeDuplicatesButton.FlatAppearance.MouseOverBackColor = Theme.Hover;
        _closeDuplicatesButton.FlatAppearance.MouseDownBackColor = Theme.Pressed;
        _cancelButton.Text = Strings.Get("TabsCancel");
        _confirmButton.Text = Strings.Get("TabsClose");
        _titleLabel.Text = Strings.Get("TabsSwitcherTitle");
        _countLabel.Text = tabs.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _countLabel.ForeColor = Theme.Accent;
        _searchBox.CueText = Strings.Get("TabsSwitcherSearch");
        _searchBox.ForeColor = Theme.Text;
        _confirmLabel.ForeColor = Theme.Text;
        _confirmLabel.BackColor = Color.Transparent;
        _closeAllButton.ForeColor = Theme.TextMuted;
        _closeAllButton.BackColor = Theme.SurfaceAlt;
        _closeAllButton.FlatAppearance.MouseOverBackColor = Theme.Hover;
        _closeAllButton.FlatAppearance.MouseDownBackColor = Theme.Pressed;
        _cancelButton.ForeColor = Theme.Text;
        _cancelButton.BackColor = Theme.SurfaceAlt;
        _cancelButton.FlatAppearance.BorderColor = Theme.BorderStrong;
        _cancelButton.FlatAppearance.MouseOverBackColor = Theme.Hover;
        _cancelButton.FlatAppearance.MouseDownBackColor = Theme.Pressed;
        _confirmButton.ForeColor = Theme.Accent;
        _confirmButton.BackColor = Theme.SurfaceAlt;
        _confirmButton.FlatAppearance.BorderColor = Theme.Accent;
        _confirmButton.FlatAppearance.MouseOverBackColor = Theme.Blend(Theme.SurfaceAlt, Theme.Accent, 0.16f);
        _confirmButton.FlatAppearance.MouseDownBackColor = Theme.Blend(Theme.SurfaceAlt, Theme.Accent, 0.28f);
        _listPanel.BackColor = Theme.Surface;
        BackColor = Theme.TraySurface;
        _titleLabel.ForeColor = Theme.Text;
        _searchBox.BackColor = Theme.Canvas;
        RebuildRows();
        Invalidate();
    }

    /// <summary>Puts keyboard focus on the search box, like the web switcher.</summary>
    public void FocusSearch() => _searchBox.Focus();

    private void SetConfirming(bool confirming)
    {
        _confirming = confirming && _tabs.Count > 0;
        _closeAllButton.Visible = !_confirming;
        _confirmLabel.Visible = _confirming;
        _cancelButton.Visible = _confirming;
        _confirmButton.Visible = _confirming;
        _closeDuplicatesButton.Visible = !_confirming;
        if (_confirming)
        {
            _cancelButton.Focus();
        }
        else
        {
            _searchBox.Focus();
        }
        Invalidate();
    }

    private void RebuildRows()
    {
        foreach (Control row in _listPanel.Controls)
        {
            row.Dispose();
        }
        _listPanel.Controls.Clear();
        _rows.Clear();

        var query = _searchBox.Text.Trim();
        var scale = _chromeScale;
        var rowHeight = (int)Math.Round(44 * scale);
        var width = _listPanel.ClientSize.Width - SystemInformation.VerticalScrollBarWidth;
        var y = 0;
        var visible = 0;

        for (var index = 0; index < _tabs.Count; index++)
        {
            var tab = _tabs[index];
            if (query.Length > 0
                && !(tab.Title.Contains(query, StringComparison.OrdinalIgnoreCase)
                     || tab.FullPath.Contains(query, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            var row = new SwitcherRow(tab, index, index == _activeIndex, scale)
            {
                Bounds = new Rectangle(0, y, Math.Max(1, width), rowHeight),
                Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right,
            };
            row.ActivateRequested += i =>
            {
                TabSelected?.Invoke(this, i);
                Close();
            };
            row.CloseRequested += i => TabCloseRequested?.Invoke(this, i);
            row.FocusRequested += () => _focusedRow = visible;
            _rows.Add(row);
            _listPanel.Controls.Add(row);
            y += rowHeight;
            visible++;
        }

        if (visible == 0)
        {
            var empty = new Label
            {
                Text = Strings.Get("TabsSwitcherEmpty"),
                ForeColor = Theme.TextMuted,
                BackColor = Color.Transparent,
                Bounds = new Rectangle(
                    (int)Math.Round(10 * scale),
                    (int)Math.Round(12 * scale),
                    Math.Max(1, width - (int)Math.Round(20 * scale)),
                    rowHeight),
            };
            _listPanel.Controls.Add(empty);
        }
    }

    internal void SetHoveredRowForTest(int rowIndex, bool overClose = false)
    {
        for (var i = 0; i < _rows.Count; i++)
        {
            _rows[i].SetHoverForTest(i == rowIndex, i == rowIndex && overClose);
        }
    }

    internal void SetSearchTextForTest(string text) => _searchBox.Text = text;

    internal void TriggerCloseAllForTest() => _closeAllButton.PerformClick();

    internal IReadOnlyList<Control> RowsForTest => _rows;

    internal UndoableTextBox SearchBoxForTest => _searchBox;

    internal Button CloseAllButtonForTest => _closeAllButton;

    internal Button CloseDuplicatesButtonForTest => _closeDuplicatesButton;

    internal Label ConfirmLabelForTest => _confirmLabel;

    internal Button CancelButtonForTest => _cancelButton;

    internal Button ConfirmButtonForTest => _confirmButton;

    internal bool IsConfirmingForTest => _confirming;

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape)
        {
            if (_confirming)
            {
                SetConfirming(false);
            }
            else
            {
                Close();
            }
            e.Handled = true;
            return;
        }
        if (e.KeyCode is Keys.Down or Keys.Up && _rows.Count > 0)
        {
            _focusedRow = Math.Clamp(_focusedRow + (e.KeyCode == Keys.Down ? 1 : -1), 0, _rows.Count - 1);
            _rows[_focusedRow].Focus();
            _listPanel.ScrollControlIntoView(_rows[_focusedRow]);
            e.Handled = true;
            return;
        }
        base.OnKeyDown(e);
    }

    /// <summary>One row: icon, title, muted path, and a close button revealed on hover.</summary>
    private sealed class SwitcherRow : Control
    {
        private readonly DocumentTabItem _tab;
        private readonly bool _active;
        private readonly float _scale;
        private bool _hovered;
        private bool _hoverClose;
        private Rectangle _closeRect;

        public SwitcherRow(DocumentTabItem tab, int index, bool active, float scale)
        {
            _tab = tab;
            Index = index;
            _active = active;
            _scale = scale <= 0 ? 1f : scale;
            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw
                | ControlStyles.UserPaint
                | ControlStyles.SupportsTransparentBackColor,
                true);
            BackColor = Color.Transparent;
            TabStop = true;
            Cursor = Cursors.Hand;
            MouseEnter += (_, _) => { _hovered = true; Invalidate(); };
            MouseLeave += (_, _) => { _hovered = false; _hoverClose = false; Invalidate(); };
            MouseMove += (_, e) =>
            {
                var overClose = !_closeRect.IsEmpty && _closeRect.Contains(e.Location);
                if (overClose != _hoverClose)
                {
                    _hoverClose = overClose;
                    Cursor = overClose ? Cursors.Hand : Cursors.Hand;
                    Invalidate();
                }
            };
        }

        public int Index { get; }

        internal void SetHoverForTest(bool hovered, bool overClose = false)
        {
            _hovered = hovered;
            _hoverClose = overClose;
            Invalidate();
        }

        public event Action<int>? ActivateRequested;

        public event Action<int>? CloseRequested;

        public event Action? FocusRequested;

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            FocusRequested?.Invoke();
            Invalidate();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            // Keyboard rows activate with Enter or Space and close with
            // Delete, mirroring the web switcher's focused buttons.
            if (e.KeyCode is Keys.Enter or Keys.Space)
            {
                ActivateRequested?.Invoke(Index);
                e.Handled = true;
                return;
            }
            if (e.KeyCode == Keys.Delete)
            {
                CloseRequested?.Invoke(Index);
                e.Handled = true;
                return;
            }
            base.OnKeyDown(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            if (e.Button == MouseButtons.Left)
            {
                if (!_closeRect.IsEmpty && _closeRect.Contains(e.Location))
                {
                    CloseRequested?.Invoke(Index);
                    return;
                }
                ActivateRequested?.Invoke(Index);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            ThemePainter.PrepareHighQuality(g);
            var scale = _scale;
            var inset = Math.Max(1, (int)Math.Round(2 * scale));
            var rowRect = new Rectangle(inset, inset, Math.Max(1, Width - inset * 2), Math.Max(1, Height - inset * 2));
            var rowRadius = Math.Max(3, (int)Math.Round(6 * scale));
            if (_hovered)
            {
                var hoverBase = _active
                    ? Theme.Blend(Theme.Surface, Theme.Accent, Theme.CurrentTheme == AppTheme.Gray ? 0.18f : 0.16f)
                    : Theme.Surface;
                ThemePainter.FillListRowHover(g, rowRect, rowRadius, hoverBase);
            }
            else if (_active)
            {
                ThemePainter.FillRounded(g, rowRect, rowRadius, Theme.Selection);
            }

            var iconSize = (int)Math.Round(14 * scale);
            var iconRect = new Rectangle(
                (int)Math.Round(9 * scale),
                (Height - iconSize) / 2,
                iconSize,
                iconSize);
            Icons.Draw(g, IconKind.Document, iconRect, _active ? Theme.Accent : Theme.TextMuted, 1.4f);

            var textX = iconRect.Right + (int)Math.Round(7 * scale);
            var titleFont = new Font("Segoe UI", 8.75f, _active ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Point);
            using (titleFont)
            {
                TextRenderer.DrawText(
                    g,
                    _tab.Title,
                    titleFont,
                    new Rectangle(textX, 0, Width - textX - (int)Math.Round(40 * scale), Height / 2),
                    _active ? Theme.Text : Theme.Text,
                    TextFormatFlags.Left | TextFormatFlags.Bottom | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            }

            using var pathFont = new Font("Segoe UI", 7.75f, FontStyle.Regular, GraphicsUnit.Point);
            var subX = textX;
            if (_tab.IsUnsaved)
            {
                var dotSize = Math.Max(5, (int)Math.Round(6 * scale));
                var dotY = Height / 2 + (int)Math.Round(4 * scale);
                using var dotBrush = new SolidBrush(Theme.Accent);
                g.FillEllipse(dotBrush, subX, dotY, dotSize, dotSize);
                subX += dotSize + (int)Math.Round(5 * scale);
            }
            TextRenderer.DrawText(
                g,
                _tab.FullPath,
                pathFont,
                new Rectangle(subX, Height / 2, Math.Max(1, Width - subX - (int)Math.Round(40 * scale)), Height / 2),
                _tab.IsUnsaved ? Theme.Accent : Theme.TextMuted,
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

            _closeRect = new Rectangle(Width - (int)Math.Round(30 * scale), (Height - (int)Math.Round(24 * scale)) / 2, (int)Math.Round(24 * scale), (int)Math.Round(24 * scale));
            if (_hovered)
            {
                if (_hoverClose)
                {
                    ThemePainter.FillRounded(g, _closeRect, Math.Max(3, (int)Math.Round(5 * scale)), Theme.Pressed);
                }
                Icons.Draw(
                    g,
                    IconKind.Close,
                    Rectangle.Inflate(_closeRect, -(int)Math.Round(4 * scale), -(int)Math.Round(4 * scale)),
                    _hoverClose ? Theme.Text : Theme.TextMuted,
                    1.35f);
            }
        }
    }
}
