using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using CyberPDF.Common.I18n;
using CyberPDF.Common.Settings;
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
    private const int DesignWidth = 660;
    private const int DesignHeight = 620;
    private const int CardRadius = 14;
    private const int HeaderHeight = 74;
    private const int SearchBarHeight = 56;
    private const int FooterHeight = 58;
    private const int BodyPaddingX = 24;

    private readonly IReadOnlyList<ShortcutGroup> _allGroups;
    private readonly ThemedToolTip _toolTip = new();

    private readonly BufferedPanel _header = new();
    private readonly CloseIconButton _closeButton = new();

    private readonly BufferedPanel _searchBar = new();
    private readonly BufferedPanel _searchHost = new();
    private readonly UndoableTextBox _searchField = new();
    private readonly CloseIconButton _searchClearButton = new();

    private readonly ShortcutsListPanel _listPanel = new();

    private readonly BufferedPanel _footer = new();
    private readonly KeyHintButton _footerCloseButton = new();

    private Font? _titleFont;
    private Font? _subtitleFont;
    private Font? _searchFont;
    private Font? _footerFont;

    private IReadOnlyList<ShortcutGroup> _visibleGroups;
    private float _scale = 1f;
    private bool _scaleInitialized;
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
        AutoScaleMode = AutoScaleMode.None;
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        DoubleBuffered = true;
        SetStyle(
            ControlStyles.AllPaintingInWmPaint
            | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.UserPaint
            | ControlStyles.ResizeRedraw,
            true);
        KeyPreview = true;
        AccessibleRole = AccessibleRole.Dialog;
        AccessibleName = Strings.Get("ShortcutsSheetTitle");

        _scale = ResolveInitialScale();

        SuspendLayout();
        BuildHeader();
        BuildSearchBar();
        BuildBody();
        BuildFooter();

        Controls.Add(_listPanel);
        Controls.Add(_searchBar);
        Controls.Add(_header);
        Controls.Add(_footer);

        RebuildFonts();
        RebuildLayout();
        _listPanel.SetGroups(_visibleGroups);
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
        if (!_scaleInitialized)
        {
            _scaleInitialized = true;
            var resolved = ResolveCurrentScale();
            if (Math.Abs(resolved - _scale) > 0.01f)
            {
                _scale = resolved;
                RebuildFonts();
                RebuildLayout();
            }
        }
        DwmWindow.TrySetTransitionsForcedDisabled(Handle, disabled: true);
        TrayMenuChrome.ApplyWindowRounding(this, S(CardRadius));
        _cloaked = DwmWindow.TrySetCloaked(Handle, true);
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        var resolved = ResolveCurrentScale();
        if (Math.Abs(resolved - _scale) > 0.01f)
        {
            _scale = resolved;
            RebuildFonts();
            RebuildLayout();
            if (Owner is { IsDisposed: false })
            {
                var ownerCenter = new Point(Owner.Left + Owner.Width / 2, Owner.Top + Owner.Height / 2);
                Location = new Point(ownerCenter.X - Width / 2, ownerCenter.Y - Height / 2);
            }
        }
        TrayMenuChrome.ApplyWindowRounding(this, S(CardRadius));
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        var newScale = e.DeviceDpiNew > 0 ? e.DeviceDpiNew / 96f : ResolveCurrentScale();
        if (Math.Abs(newScale - _scale) <= 0.01f)
        {
            return;
        }
        _scale = newScale;
        RebuildFonts();
        RebuildLayout();
        Invalidate(true);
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
            RevealModal();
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

    private void RevealModal()
    {
        if (IsHandleCreated && !IsDisposed)
        {
            ModalBackdrop.RevealWithDialog(this);
        }
        _cloaked = false;
    }

    private void UncloakIfNeeded()
    {
        if (_cloaked && IsHandleCreated && !IsDisposed)
        {
            DwmWindow.TrySetCloaked(Handle, false);
        }
        _cloaked = false;
    }

    private float ResolveInitialScale()
    {
        var fallback = DeviceDpi > 0 ? DeviceDpi / 96f : 1f;
        try
        {
            return TrayMenuChrome.ResolveMonitorScale(Cursor.Position, fallback);
        }
        catch
        {
            return fallback;
        }
    }

    private float ResolveCurrentScale()
    {
        var fallback = DeviceDpi > 0 ? DeviceDpi / 96f : _scale;
        var point = Owner is { IsDisposed: false }
            ? new Point(Owner.Left + Owner.Width / 2, Owner.Top + Owner.Height / 2)
            : Cursor.Position;
        return TrayMenuChrome.ResolveMonitorScale(point, fallback);
    }

    private int S(int px) => (int)Math.Round(px * _scale);

    private void RebuildFonts()
    {
        DisposeFonts();
        _titleFont = new Font("Segoe UI", 15.5f * _scale, FontStyle.Bold, GraphicsUnit.Pixel);
        _subtitleFont = new Font("Segoe UI", 11.5f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
        _searchFont = new Font("Segoe UI", 12.5f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
        _footerFont = new Font("Segoe UI Semibold", 12f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);

        _searchField.Font = _searchFont;
        _footerCloseButton.Font = _footerFont;
        _closeButton.ScaleFactor = _scale;
        _searchClearButton.ScaleFactor = _scale;
        _listPanel.ApplyScale(_scale);
    }

    private void DisposeFonts()
    {
        _titleFont?.Dispose();
        _subtitleFont?.Dispose();
        _searchFont?.Dispose();
        _footerFont?.Dispose();
        _titleFont = null;
        _subtitleFont = null;
        _searchFont = null;
        _footerFont = null;
    }

    private void RebuildLayout()
    {
        var width = S(DesignWidth);
        var height = S(DesignHeight);
        try
        {
            var point = Owner is { IsDisposed: false }
                ? new Point(Owner.Left + Owner.Width / 2, Owner.Top + Owner.Height / 2)
                : Cursor.Position;
            var area = Screen.FromPoint(point).WorkingArea;
            height = Math.Min(height, Math.Max(S(420), area.Height - S(48)));
        }
        catch
        {
            // Keep design height if screen metrics are unavailable.
        }

        Padding = new Padding(1);
        var sizeChanged = ClientSize.Width != width || ClientSize.Height != height;
        ClientSize = new Size(width, height);

        var closeSize = S(28);
        var innerW = Math.Max(120, width - 2);
        var tileSize = S(32);
        var textX = S(BodyPaddingX) - 1 + tileSize + S(12);
        var closeLeft = Math.Max(0, innerW - S(16) - closeSize);
        var textW = Math.Max(80, closeLeft - textX - S(10));
        var subHeight = _subtitleFont is null
            ? S(24)
            : TextRenderer.MeasureText(
                Strings.Get("ShortcutsSheetSubtitle"),
                _subtitleFont,
                new Size(textW, int.MaxValue),
                TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl).Height;
        _header.Height = Math.Max(S(HeaderHeight), S(34) + subHeight + S(12));
        _closeButton.Bounds = new Rectangle(closeLeft, S(16), closeSize, closeSize);

        _searchBar.Height = S(SearchBarHeight);
        PositionSearchHost();

        _footer.Height = S(FooterHeight);
        LayoutFooter();

        if (IsHandleCreated && sizeChanged)
        {
            TrayMenuChrome.ApplyWindowRounding(this, S(CardRadius));
        }
    }

    private void PositionSearchHost()
    {
        var pad = S(BodyPaddingX);
        var hostWidth = Math.Max(120, _searchBar.ClientSize.Width - pad * 2);
        var hostHeight = S(36);
        _searchHost.Bounds = new Rectangle(pad, (_searchBar.ClientSize.Height - hostHeight) / 2, hostWidth, hostHeight);
        var innerPadY = Math.Max(4, (hostHeight - (int)Math.Ceiling(_searchFont?.GetHeight() ?? 16f)) / 2);
        _searchHost.Padding = new Padding(S(34), innerPadY, S(34), Math.Max(2, innerPadY - 1));
        PositionSearchClearButton();
    }

    private void BuildHeader()
    {
        _header.Dock = DockStyle.Top;
        _header.MouseDown += TitleBarMouseDown;
        _header.Resize += (_, _) =>
        {
            var closeSize = S(28);
            _closeButton.Bounds = new Rectangle(Math.Max(0, _header.Width - S(16) - closeSize), S(16), closeSize, closeSize);
        };
        _header.Paint += (_, e) =>
        {
            var g = e.Graphics;
            ThemePainter.PrepareHighQuality(g);
            var w = _header.Width;
            var h = _header.Height;

            var bounds = new Rectangle(0, 0, w, h);
            using (var bg = new LinearGradientBrush(bounds, Theme.AboutCardTop, Theme.Bg, LinearGradientMode.Vertical))
            {
                g.FillRectangle(bg, bounds);
            }

            if (Theme.AboutAmbientGlowPrimary.A > 0)
            {
                var glowRect = new Rectangle(-w / 4, -h, w, h * 3);
                using var path = new GraphicsPath();
                path.AddEllipse(glowRect);
                using var brush = new PathGradientBrush(path)
                {
                    CenterColor = Theme.AboutAmbientGlowPrimary,
                    SurroundColors = [Color.Transparent],
                };
                g.FillPath(brush, path);
            }

            if (w > S(CardRadius) * 2 + 4)
            {
                using var specBrush = new LinearGradientBrush(
                    new Point(S(CardRadius), 0),
                    new Point(w - S(CardRadius), 0),
                    Color.Transparent,
                    Color.Transparent);
                specBrush.InterpolationColors = new ColorBlend
                {
                    Colors = [Color.Transparent, Theme.AboutTopSpecularity, Theme.AboutTopSpecularity, Color.Transparent],
                    Positions = [0f, 0.2f, 0.8f, 1f],
                };
                using var specPen = new Pen(specBrush, 1f);
                g.DrawLine(specPen, S(CardRadius), 0, w - S(CardRadius), 0);
            }

            var tileSize = S(32);
            var tileRect = new Rectangle(S(BodyPaddingX) - 1, (h - tileSize) / 2, tileSize, tileSize);
            ThemePainter.FillRounded(g, tileRect, S(8), Theme.AboutSuiteTileBg);
            ThemePainter.DrawRounded(g, tileRect, S(8), Theme.Border, 1f);
            var iconSize = S(17);
            var iconRect = new Rectangle(
                tileRect.X + (tileSize - iconSize) / 2,
                tileRect.Y + (tileSize - iconSize) / 2,
                iconSize,
                iconSize);
            var iconInk = Theme.CurrentTheme == AppTheme.Gray ? Theme.Text : Theme.Accent;
            Icons.Draw(g, IconKind.Keyboard, iconRect, iconInk, 1.45f);

            var textX = tileRect.Right + S(12);
            var textW = Math.Max(40, _closeButton.Left - textX - S(10));
            if (_titleFont is not null)
            {
                TextRenderer.DrawText(
                    g,
                    Strings.Get("ShortcutsSheetTitle"),
                    _titleFont,
                    new Rectangle(textX, S(10), textW, S(22)),
                    Theme.Text,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
            if (_subtitleFont is not null)
            {
                TextRenderer.DrawText(
                    g,
                    Strings.Get("ShortcutsSheetSubtitle"),
                    _subtitleFont,
                    new Rectangle(textX, S(34), textW, Math.Max(S(28), h - S(42))),
                    Theme.TextMuted,
                    TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix);
            }

            using var pen = new Pen(Theme.Border);
            g.DrawLine(pen, 0, h - 1, w, h - 1);
        };

        _closeButton.GlyphSize = 13;
        _closeButton.AccessibleName = Strings.Get("CloseWindow");
        _closeButton.TabIndex = 2;
        _closeButton.Click += (_, _) => Close();
        _toolTip.Attach(_closeButton, () => Strings.Get("CloseWindow"), () => "Esc");
        _header.Controls.Add(_closeButton);
    }

    private void BuildSearchBar()
    {
        _searchBar.Dock = DockStyle.Top;
        _searchBar.Resize += (_, _) => PositionSearchHost();
        _searchBar.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.Border);
            e.Graphics.DrawLine(pen, S(BodyPaddingX), _searchBar.Height - 1, _searchBar.Width - S(BodyPaddingX), _searchBar.Height - 1);
        };

        _searchHost.Name = "ShortcutsSearchHost";
        _searchHost.Anchor = AnchorStyles.Top | AnchorStyles.Left;
        _searchHost.Paint += (_, e) =>
        {
            var g = e.Graphics;
            ThemePainter.PrepareHighQuality(g);
            var focused = _searchField.Focused;
            var rect = new Rectangle(0, 0, Math.Max(1, _searchHost.Width - 1), Math.Max(1, _searchHost.Height - 1));
            ThemePainter.FillRounded(g, rect, S(8), Theme.Canvas);
            ThemePainter.DrawRounded(g, rect, S(8), focused ? Theme.Accent : Theme.Border, focused ? 1.5f : 1f);

            var iconSize = S(15);
            var iconRect = new Rectangle(S(11), (_searchHost.Height - iconSize) / 2, iconSize, iconSize);
            Icons.Draw(g, IconKind.Search, iconRect, focused ? Theme.Accent : Theme.TextMuted, 1.45f);
        };
        _searchHost.Click += (_, _) => FocusSearch();
        _searchHost.Resize += (_, _) => PositionSearchClearButton();

        _searchField.Name = "ShortcutsSearchField";
        _searchField.BorderStyle = BorderStyle.None;
        _searchField.BackColor = Theme.Canvas;
        _searchField.ForeColor = Theme.Text;
        _searchField.Dock = DockStyle.Fill;
        _searchField.AccessibleRole = AccessibleRole.Text;
        _searchField.TabIndex = 0;
        _searchField.TextChanged += (_, _) => ApplyFilter();
        _searchField.GotFocus += (_, _) => _searchHost.Invalidate();
        _searchField.LostFocus += (_, _) => _searchHost.Invalidate();

        _searchClearButton.Name = "ShortcutsSearchClearButton";
        _searchClearButton.GlyphSize = 11;
        _searchClearButton.TabStop = false;
        _searchClearButton.Visible = false;
        _searchClearButton.Click += (_, _) => ClearSearch(focusField: true);

        _searchHost.Controls.Add(_searchField);
        _searchHost.Controls.Add(_searchClearButton);
        _searchBar.Controls.Add(_searchHost);
    }

    private void PositionSearchClearButton()
    {
        var size = S(22);
        _searchClearButton.Bounds = new Rectangle(
            Math.Max(0, _searchHost.ClientSize.Width - S(28)),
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
        var height = S(34);
        _footerCloseButton.Height = height;
        _footerCloseButton.Width = _footerCloseButton.MeasureWidth(_scale);
        _footerCloseButton.Location = new Point(
            Math.Max(0, _footer.ClientSize.Width - S(BodyPaddingX) - _footerCloseButton.Width),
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
        _header.BackColor = Theme.Bg;
        _searchBar.BackColor = Theme.Bg;
        _searchHost.BackColor = Theme.Bg;
        _searchField.BackColor = Theme.Canvas;
        _searchField.ForeColor = Theme.Text;
        _listPanel.BackColor = Theme.Bg;
        _footer.BackColor = Theme.AboutFooterBg;

        _closeButton.AccessibleName = Strings.Get("CloseWindow");
        _searchField.CueText = Strings.Get("ShortcutsSheetSearch");
        _searchField.AccessibleName = Strings.Get("ShortcutsSheetSearch");
        _searchClearButton.AccessibleName = Strings.Get("SettingsSearchClear");
        _listPanel.EmptyText = Strings.Get("ShortcutsSheetNoResults");

        _footerCloseButton.Text = Strings.Get("SettingsClose");
        _footerCloseButton.AccessibleName = Strings.Get("SettingsClose");
        _footerCloseButton.BackColor = Theme.AboutFooterBg;
        _footerCloseButton.ForeColor = Theme.Text;

        PositionSearchHost();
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
            DisposeFonts();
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
        ThemePainter.PrepareHighQuality(e.Graphics);
        var bounds = new Rectangle(0, 0, Math.Max(1, ClientSize.Width - 1), Math.Max(1, ClientSize.Height - 1));
        ThemePainter.DrawRounded(e.Graphics, bounds, S(CardRadius), Theme.AboutCardBorder, 1.25f);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        UncloakIfNeeded();
        base.OnFormClosing(e);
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

    private sealed class CloseIconButton : Control
    {
        private bool _hovered;
        private bool _pressed;

        public CloseIconButton()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw
                | ControlStyles.UserPaint
                | ControlStyles.SupportsTransparentBackColor
                | ControlStyles.Selectable,
                true);
            BackColor = Color.Transparent;
            TabStop = true;
            AccessibleRole = AccessibleRole.PushButton;
            Cursor = Cursors.Hand;
        }

        public float ScaleFactor { get; set; } = 1f;

        public int GlyphSize { get; set; } = 12;

        private int S(int px) => (int)Math.Round(px * (ScaleFactor > 0f ? ScaleFactor : 1f));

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

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            ThemePainter.PrepareHighQuality(g);
            var bounds = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
            var active = _hovered || _pressed;
            if (active)
            {
                ThemePainter.FillRounded(g, bounds, S(6), _pressed ? Theme.Pressed : Theme.Hover);
            }
            var size = S(GlyphSize);
            Icons.Draw(g, IconKind.Close, new Rectangle((Width - size) / 2, (Height - size) / 2, size, size), active ? Theme.Text : Theme.TextMuted, 1.45f);
            if (Focused && ShowFocusCues)
            {
                ThemePainter.DrawRounded(g, Rectangle.Inflate(bounds, -1, -1), S(6), Theme.Accent, 1f);
            }
        }
    }

    /// <summary>Custom-painted grouped shortcut list with a themed empty state.</summary>
    private sealed class ShortcutsListPanel : Panel
    {
        private const int ChipPaddingX = 8;
        private const int ChipGap = 6;
        private const int RowGap = 4;
        private const int GroupGap = 14;
        private const int LabelGap = 14;
        private const int WsClipChildren = 0x02000000;

        private readonly ThinScrollBar _scrollBar = new();
        private Font? _labelFont;
        private Font? _groupFont;
        private Font? _chipFont;
        private float _scale = 1f;

        private IReadOnlyList<ShortcutGroup> _groups = Array.Empty<ShortcutGroup>();
        private string _emptyText = string.Empty;
        private int _totalHeight;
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
            BackColor = Theme.Bg;
            AccessibleRole = AccessibleRole.List;
            AccessibleName = Strings.Get("ShortcutsSheetTitle");
            TabStop = false;

            _scrollBar.Orientation = ScrollBarOrientation.Vertical;
            _scrollBar.BackColor = Theme.Bg;
            _scrollBar.ValueChanged += (_, _) => Invalidate();
            Controls.Add(_scrollBar);

            ApplyScale(1f);
        }

        public void ApplyScale(float scale)
        {
            _scale = scale > 0f ? scale : 1f;
            DisposeFonts();
            _labelFont = new Font("Segoe UI", 12.5f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
            _groupFont = new Font("Segoe UI", 10f * _scale, FontStyle.Bold, GraphicsUnit.Pixel);
            _chipFont = new Font("Consolas", 11.5f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
            LayoutScrollBar();
            UpdateScrollSize();
            Invalidate();
        }

        private void LayoutScrollBar()
        {
            var barW = Math.Max(10, (int)Math.Round(12 * _scale));
            _scrollBar.Bounds = new Rectangle(
                Math.Max(0, ClientSize.Width - barW - (int)Math.Round(2 * _scale)),
                (int)Math.Round(4 * _scale),
                barW,
                Math.Max(1, ClientSize.Height - (int)Math.Round(8 * _scale)));
        }

        private void DisposeFonts()
        {
            _labelFont?.Dispose();
            _groupFont?.Dispose();
            _chipFont?.Dispose();
            _labelFont = null;
            _groupFont = null;
            _chipFont = null;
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
                _scrollBar.Value = 0;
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
            _scrollBar.BackColor = Theme.Bg;
            _scrollBar.Invalidate();
            UpdateScrollSize();
            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutScrollBar();
            if (!_updatingScrollSize)
            {
                UpdateScrollSize();
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (_scrollBar.Visible)
            {
                var step = (int)Math.Round(48 * _scale);
                _scrollBar.ScrollBy(e.Delta > 0 ? -step : step);
            }
        }

        private void UpdateScrollSize()
        {
            if (IsDisposed || _labelFont is null || _groupFont is null || _chipFont is null)
            {
                return;
            }
            _updatingScrollSize = true;
            try
            {
                if (_groups.Count == 0)
                {
                    _totalHeight = 0;
                    _scrollBar.Maximum = 0;
                    _scrollBar.LargeChange = Math.Max(1, ClientSize.Height);
                    _scrollBar.Value = 0;
                    _scrollBar.Visible = false;
                    return;
                }
                var rows = BuildRows(_scale, ContentWidth(_scale));
                _totalHeight = rows.TotalHeight;
                var viewH = Math.Max(1, ClientSize.Height);
                var needsScroll = _totalHeight > viewH;
                _scrollBar.Visible = needsScroll;
                _scrollBar.LargeChange = viewH;
                _scrollBar.Maximum = needsScroll ? _totalHeight : 0;
                if (!needsScroll)
                {
                    _scrollBar.Value = 0;
                }
            }
            finally
            {
                _updatingScrollSize = false;
            }
        }

        private int ContentWidth(float scale)
        {
            var pad = (int)Math.Round(BodyPaddingX * scale);
            var scrollReserve = _scrollBar.Visible ? (int)Math.Round(10 * scale) : 0;
            return Math.Max(1, ClientSize.Width - pad * 2 - scrollReserve);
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
            var chipHeight = S(24);
            var groupHeight = S(24);
            var slashWidth = TextRenderer.MeasureText("/", _chipFont!, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
            var y = S(12);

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
                            _chipFont!,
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
                        _labelFont!,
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
            if (_labelFont is null || _groupFont is null || _chipFont is null)
            {
                return;
            }
            var g = e.Graphics;
            g.Clear(Theme.Bg);
            ThemePainter.PrepareHighQuality(g);
            var scale = _scale;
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
            var chipHeight = S(24);
            var layout = BuildRows(scale, contentWidth);
            g.TranslateTransform(0, -_scrollBar.Value);

            var y = S(12);
            var chipTextFlags = TextFormatFlags.HorizontalCenter
                | TextFormatFlags.VerticalCenter
                | TextFormatFlags.NoPadding
                | TextFormatFlags.SingleLine;
            foreach (var row in layout.Rows)
            {
                y += row.TopGap;
                if (row.IsHeader)
                {
                    var caption = row.Label.ToUpperInvariant();
                    var captionSize = TextRenderer.MeasureText(g, caption, _groupFont, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
                    TextRenderer.DrawText(
                        g,
                        caption,
                        _groupFont,
                        new Rectangle(padX, y, captionSize.Width + S(4), row.Height),
                        Theme.Accent,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);

                    var lineStart = padX + captionSize.Width + S(12);
                    var lineEnd = padX + contentWidth;
                    if (lineEnd - lineStart > S(16))
                    {
                        var midY = y + row.Height / 2;
                        using var lineBrush = new LinearGradientBrush(
                            new Point(lineStart, midY),
                            new Point(lineEnd, midY),
                            Theme.ModalSectionDivider,
                            Color.Transparent);
                        using var linePen = new Pen(lineBrush, 1f);
                        g.DrawLine(linePen, lineStart, midY, lineEnd, midY);
                    }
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
                        ThemePainter.FillRounded(g, chipRect, S(5), Theme.ModalKeyChipBg);
                        ThemePainter.DrawRounded(g, chipRect, S(5), Theme.ModalKeyChipBorder, 1f);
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
                DisposeFonts();
            }
            base.Dispose(disposing);
        }
    }
}
