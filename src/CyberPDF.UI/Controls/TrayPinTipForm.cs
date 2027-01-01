using CyberPDF.Common.I18n;
using CyberPDF.UI.Services;
using CyberPDF.UI.Theming;

namespace CyberPDF.UI.Controls;

/// <summary>
/// Frameless bottom-right popup explaining how to keep CyberPDF visible on the
/// Windows taskbar, themed across Default, Gray, and Light palettes.
/// </summary>
internal sealed class TrayPinTipForm : Form
{
    private readonly bool _automatic;
    private readonly Action<bool> _onMarkSeen;
    private readonly Action<string> _openExternal;
    private readonly Image? _appIcon;
    private readonly TrayPinAnimationPanel _animPanel;
    private readonly ToolButton _closeButton;
    private readonly TipActionButton _gotItButton;
    private readonly TipActionButton _openSettingsButton;
    private readonly PinCheckRow _dontShowRow;
    private readonly int _pad;
    private readonly float _scale;

    public TrayPinTipForm(bool automatic, Action<bool> onMarkSeen, Action<string> openExternal)
    {
        _automatic = automatic;
        _onMarkSeen = onMarkSeen;
        _openExternal = openExternal;

        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        MinimizeBox = false;
        MaximizeBox = false;
        TopMost = true;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96f, 96f);
        Font = new Font("Segoe UI", 9f, FontStyle.Regular, GraphicsUnit.Point);
        DoubleBuffered = true;
        KeyPreview = true;

        _scale = DeviceDpi <= 0 ? 1f : DeviceDpi / 96f;
        int S(int px) => (int)Math.Round(px * _scale);
        _pad = S(16);

        var width = S(380);
        var contentW = width - _pad * 2;
        _appIcon = TrayPinAnimationPanel.LoadEmbeddedAppIcon();

        _closeButton = new ToolButton
        {
            Icon = IconKind.Close,
            Bounds = new Rectangle(width - _pad - S(26), S(14), S(26), S(26)),
            IsWindowChrome = true,
            IsDanger = true,
            CornerRadius = 7,
            AccessibleName = Strings.Get("TrayPinClose"),
        };
        _closeButton.Click += (_, _) => Dismiss();
        Controls.Add(_closeButton);

        var y = S(60) + S(54) + S(6);
        _animPanel = new TrayPinAnimationPanel(_appIcon)
        {
            Bounds = new Rectangle(_pad, y, contentW, S(114)),
        };
        Controls.Add(_animPanel);
        y += S(114) + S(10);

        _dontShowRow = new PinCheckRow(_scale)
        {
            Bounds = new Rectangle(_pad, y, contentW, S(24)),
            Checked = _automatic,
            Visible = _automatic,
        };
        Controls.Add(_dontShowRow);
        if (_automatic)
        {
            y += S(24) + S(8);
        }

        _gotItButton = new TipActionButton(_scale)
        {
            Primary = true,
            Icon = IconKind.ThumbsUp,
        };
        _gotItButton.Click += (_, _) => Dismiss();
        Controls.Add(_gotItButton);

        _openSettingsButton = new TipActionButton(_scale)
        {
            Primary = false,
            Icon = IconKind.Settings,
        };
        _openSettingsButton.Click += (_, _) =>
        {
            PersistSeenIfChecked();
            WindowsNotificationArea.OpenIconSettings(_openExternal);
            Close();
        };
        Controls.Add(_openSettingsButton);

        var btnH = S(32);
        var settingsW = Math.Max(S(172), TextRenderer.MeasureText(Strings.Get("TrayPinOpenSettings"), Font).Width + S(42));
        var gotItW = Math.Max(S(78), TextRenderer.MeasureText(Strings.Get("TrayPinGotIt"), Font).Width + S(40));
        _gotItButton.Bounds = new Rectangle(width - _pad - gotItW, y, gotItW, btnH);
        _openSettingsButton.Bounds = new Rectangle(_gotItButton.Left - S(8) - settingsW, y, settingsW, btnH);

        var totalH = y + btnH + S(15);
        ClientSize = new Size(width, totalH);
        ApplyTheme();
        RefreshLanguage();
        PositionBottomRight();

        Theme.Changed += OnThemeChanged;
    }

    protected override bool ShowWithoutActivation => true;

    public void Present(Rectangle? trayIconRect = null)
    {
        PositionBottomRight(trayIconRect);
        if (!Visible)
        {
            Show();
        }
        else
        {
            Refresh();
        }
    }

    public void RefreshLanguage()
    {
        Text = Strings.Get("TrayPinTitle");
        _closeButton.AccessibleName = Strings.Get("TrayPinClose");
        _dontShowRow.LabelText = Strings.Get("TrayPinDontShow");
        _gotItButton.LabelText = Strings.Get("TrayPinGotIt");
        _openSettingsButton.LabelText = Strings.Get("TrayPinOpenSettings");
        Invalidate();
    }

    private void PositionBottomRight(Rectangle? trayIconRect = null)
    {
        Screen? screen = null;
        if (trayIconRect is { Width: > 0, Height: > 0 } anchor)
        {
            screen = Screen.FromPoint(new Point(anchor.Left + anchor.Width / 2, anchor.Top + anchor.Height / 2));
        }
        else
        {
            try
            {
                screen = Screen.FromPoint(Cursor.Position);
            }
            catch
            {
                screen = null;
            }
        }
        var work = screen?.WorkingArea ?? Screen.PrimaryScreen?.WorkingArea ?? Screen.GetWorkingArea(Point.Empty);
        var mx = (int)Math.Round(12 * _scale);
        var my = (int)Math.Round(10 * _scale);
        Location = new Point(
            Math.Max(work.Left + mx, work.Right - mx - Width),
            Math.Max(work.Top + my, work.Bottom - my - Height));
    }

    private void OnThemeChanged()
    {
        if (IsDisposed) return;
        if (InvokeRequired)
        {
            BeginInvoke(ApplyTheme);
            return;
        }
        ApplyTheme();
    }

    private void ApplyTheme()
    {
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        _animPanel.BackColor = Theme.Surface;
        _dontShowRow.BackColor = Theme.Surface;
        _closeButton.Invalidate();
        _gotItButton.Invalidate();
        _openSettingsButton.Invalidate();
        _dontShowRow.Invalidate();
        _animPanel.Invalidate();
        Invalidate();
    }

    private void PersistSeenIfChecked()
    {
        if (_automatic && _dontShowRow.Checked)
        {
            _onMarkSeen(true);
        }
    }

    private void Dismiss()
    {
        PersistSeenIfChecked();
        Close();
    }

    private const int WM_NCHITTEST = 0x0084;
    private const int HTTRANSPARENT = -1;

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_NCHITTEST)
        {
            // Only the rounded card is interactive; clicks outside its shape pass through.
            long packed = m.LParam.ToInt64();
            var screenPoint = new Point(
                unchecked((short)(packed & 0xFFFF)),
                unchecked((short)((packed >> 16) & 0xFFFF)));
            if (!IsOnCard(PointToClient(screenPoint)))
            {
                m.Result = (IntPtr)HTTRANSPARENT;
                return;
            }
        }
        base.WndProc(ref m);
    }

    private bool IsOnCard(Point p)
    {
        int w = ClientSize.Width;
        int h = ClientSize.Height;
        if (p.X < 0 || p.Y < 0 || p.X >= w || p.Y >= h) return false;
        int r = (int)Math.Round(14 * _scale);
        bool left = p.X < r;
        bool right = p.X > w - 1 - r;
        bool top = p.Y < r;
        bool bottom = p.Y > h - 1 - r;
        if (!(left || right) || !(top || bottom)) return true;
        int cx = left ? r : w - 1 - r;
        int cy = top ? r : h - 1 - r;
        int dx = p.X - cx;
        int dy = p.Y - cy;
        return dx * dx + dy * dy <= r * r;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape)
        {
            Dismiss();
            e.Handled = true;
            return;
        }
        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        ThemePainter.PrepareHighQuality(g);
        int S(int px) => (int)Math.Round(px * _scale);

        var cardRect = new Rectangle(0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
        ThemePainter.FillRounded(g, cardRect, S(14), Theme.Surface);
        ThemePainter.DrawRounded(g, cardRect, S(14), Theme.BorderStrong);

        // Adaptive vector icon rendered directly without an outer badge container.
        // The TrayPinAnimationPanel below keeps the real fixed cyan tray PNG.
        var badgeRect = new Rectangle(_pad, S(15), S(34), S(34));
        BrandIconPainter.Draw(g, badgeRect);

        // Title
        var titleRect = new Rectangle(badgeRect.Right + S(10), S(12), _closeButton.Left - badgeRect.Right - S(16), S(42));
        using (var titleFont = new Font("Segoe UI", 10.5f, FontStyle.Bold, GraphicsUnit.Point))
        {
            TextRenderer.DrawText(
                g,
                Strings.Get("TrayPinTitle"),
                titleFont,
                titleRect,
                Theme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
        }

        // Description body with styled inline [^] chevron key chip
        var bodyTop = S(60);
        var bodyRect = new Rectangle(_pad, bodyTop, ClientSize.Width - _pad * 2, S(54));
        DrawBodyWithChevronChip(g, bodyRect, S);
    }

    private void DrawBodyWithChevronChip(Graphics g, Rectangle bounds, Func<int, int> s)
    {
        var before = Strings.Get("TrayPinBodyBefore");
        var after = Strings.Get("TrayPinBodyAfter");
        var glueAfterToChip = after.Length > 0 && !char.IsWhiteSpace(after[0]);

        const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
        var spaceW = Math.Max(3, TextRenderer.MeasureText(g, " ", Font, Size.Empty, flags).Width);
        var lineH = Math.Max(s(17), Font.Height + s(2));
        var chipW = s(18);
        var chipH = s(15);

        var items = new List<(bool IsChip, string Text, int Width, bool GluePrev)>();
        var beforeWords = before.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        foreach (var word in beforeWords)
        {
            var w = TextRenderer.MeasureText(g, word, Font, Size.Empty, flags).Width;
            items.Add((false, word, w, false));
        }

        items.Add((true, string.Empty, chipW, before.Length > 0 && !char.IsWhiteSpace(before[^1])));

        var afterWords = after.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < afterWords.Length; i++)
        {
            var word = afterWords[i];
            var w = TextRenderer.MeasureText(g, word, Font, Size.Empty, flags).Width;
            items.Add((false, word, w, i == 0 && glueAfterToChip));
        }

        var lines = new List<List<(bool IsChip, string Text, int Width, int OffsetX)>>();
        var currentLine = new List<(bool IsChip, string Text, int Width, int OffsetX)>();
        var cursorX = 0;

        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            var gap = currentLine.Count == 0 ? 0 : (item.GluePrev ? s(2) : spaceW);
            var gluedWidth = 0;
            if (item.IsChip && i + 1 < items.Count && items[i + 1].GluePrev)
            {
                gluedWidth = s(2) + items[i + 1].Width;
            }

            if (currentLine.Count > 0 && cursorX + gap + item.Width + gluedWidth > bounds.Width)
            {
                lines.Add(currentLine);
                currentLine = [];
                cursorX = 0;
                gap = 0;
            }

            cursorX += gap;
            currentLine.Add((item.IsChip, item.Text, item.Width, cursorX));
            cursorX += item.Width;
        }

        if (currentLine.Count > 0)
        {
            lines.Add(currentLine);
        }

        for (var lineIdx = 0; lineIdx < lines.Count; lineIdx++)
        {
            var y = bounds.Top + lineIdx * lineH;
            if (y + lineH > bounds.Bottom + s(4))
            {
                break;
            }

            foreach (var item in lines[lineIdx])
            {
                var x = bounds.Left + item.OffsetX;
                if (item.IsChip)
                {
                    var chipRect = new Rectangle(x, y + Math.Max(0, (lineH - chipH) / 2), chipW, chipH);
                    ThemePainter.FillRounded(g, chipRect, s(4), Theme.SurfaceAlt);
                    ThemePainter.DrawRounded(g, chipRect, s(4), Theme.BorderStrong, 1f);
                    var iconSize = s(10);
                    var iconRect = new Rectangle(
                        chipRect.X + (chipRect.Width - iconSize) / 2,
                        chipRect.Y + (chipRect.Height - iconSize) / 2,
                        iconSize,
                        iconSize);
                    Icons.Draw(g, IconKind.ChevronUp, iconRect, Theme.Text, 1.5f);
                }
                else
                {
                    TextRenderer.DrawText(
                        g,
                        item.Text,
                        Font,
                        new Point(x, y + Math.Max(0, (lineH - Font.Height) / 2)),
                        Theme.TextMuted,
                        flags);
                }
            }
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Theme.Changed -= OnThemeChanged;
        }
        base.Dispose(disposing);
        if (disposing)
        {
            _appIcon?.Dispose();
        }
    }

    private static Color WithReadableWhiteText(Color color)
    {
        static double Linearize(byte channel)
        {
            var v = channel / 255.0;
            return v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        }

        for (var step = 100; step >= 0; step--)
        {
            var r = (byte)Math.Round(color.R * step / 100.0);
            var g = (byte)Math.Round(color.G * step / 100.0);
            var b = (byte)Math.Round(color.B * step / 100.0);
            var luminance = 0.2126 * Linearize(r) + 0.7152 * Linearize(g) + 0.0722 * Linearize(b);
            if (1.05 / (luminance + 0.05) >= 4.5)
            {
                return Color.FromArgb(r, g, b);
            }
        }

        return Color.Black;
    }

    private sealed class TipActionButton : Control
    {
        private readonly float _scale;
        private bool _hovered;
        private bool _pressed;

        public TipActionButton(float scale)
        {
            _scale = scale;
            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw
                | ControlStyles.UserPaint
                | ControlStyles.SupportsTransparentBackColor,
                true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
            TabStop = true;
        }

        public string LabelText { get; set; } = string.Empty;
        public bool Primary { get; set; } = true;
        public IconKind Icon { get; set; } = IconKind.None;

        protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hovered = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _pressed = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _pressed = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode is Keys.Enter or Keys.Space)
            {
                OnClick(EventArgs.Empty);
                e.Handled = true;
                return;
            }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            ThemePainter.PrepareHighQuality(g);
            int S(int px) => (int)Math.Round(px * _scale);
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            Color ink;
            if (Primary)
            {
                var alpha = _pressed ? 210 : _hovered ? 235 : 255;
                ThemePainter.FillRounded(g, r, S(8), Color.FromArgb(alpha, WithReadableWhiteText(Theme.Accent)));
                ink = Color.White;
            }
            else
            {
                ThemePainter.FillRounded(g, r, S(8), _pressed ? Theme.Pressed : _hovered ? Theme.Hover : Theme.SurfaceAlt);
                ThemePainter.DrawRounded(g, r, S(8), _hovered || Focused ? Theme.Accent : Theme.BorderStrong);
                ink = Theme.Text;
            }
            using var font = new Font("Segoe UI", 9f, Primary ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Point);
            var textSize = TextRenderer.MeasureText(
                g, LabelText, font, new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
            var iconSize = S(12);
            var gap = S(5);
            var hasIcon = Icon != IconKind.None;
            var total = (hasIcon ? iconSize + gap : 0) + textSize.Width;
            var startX = Math.Max(S(6), (Width - total) / 2);
            if (hasIcon)
            {
                var iconRect = new Rectangle(startX, (Height - iconSize) / 2, iconSize, iconSize);
                Icons.Draw(g, Icon, iconRect, ink, 1.7f);
                startX += iconSize + gap;
            }
            var textRect = new Rectangle(startX, 0, Math.Max(1, Width - startX - S(4)), Height);
            TextRenderer.DrawText(
                g, LabelText, font, textRect, ink,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
        }
    }

    private sealed class PinCheckRow : Control
    {
        private readonly float _scale;
        private bool _checked;
        private bool _hovered;

        public PinCheckRow(float scale)
        {
            _scale = scale;
            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw
                | ControlStyles.UserPaint,
                true);
            Cursor = Cursors.Hand;
            TabStop = true;
        }

        public string LabelText { get; set; } = string.Empty;
        public bool Checked { get => _checked; set { _checked = value; Invalidate(); } }

        protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hovered = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseClick(MouseEventArgs e) { if (e.Button == MouseButtons.Left) Checked = !Checked; base.OnMouseClick(e); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space)
            {
                Checked = !Checked;
                e.Handled = true;
            }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            ThemePainter.PrepareHighQuality(g);
            int S(int px) => (int)Math.Round(px * _scale);
            var boxSize = S(15);
            var box = new Rectangle(1, (Height - boxSize) / 2, boxSize, boxSize);
            if (_checked)
            {
                ThemePainter.FillRounded(g, box, S(4), WithReadableWhiteText(Theme.Accent));
                Icons.Draw(g, IconKind.Check, Rectangle.Inflate(box, -S(2), -S(2)), Color.White, 1.6f);
            }
            else
            {
                ThemePainter.FillRounded(g, box, S(4), Theme.SurfaceAlt);
                ThemePainter.DrawRounded(g, box, S(4), _hovered || Focused ? Theme.Accent : Theme.BorderStrong);
            }
            var textRect = new Rectangle(box.Right + S(8), 0, Math.Max(10, Width - box.Right - S(8)), Height);
            TextRenderer.DrawText(
                g,
                LabelText,
                Font,
                textRect,
                _hovered ? Theme.Text : Theme.TextMuted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }
}
