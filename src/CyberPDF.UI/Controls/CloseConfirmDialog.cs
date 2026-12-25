using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using CyberPDF.Common.I18n;
using CyberPDF.Common.Settings;
using CyberPDF.UI.Services;
using CyberPDF.UI.Theming;

namespace CyberPDF.UI.Controls;

/// <summary>
/// Suite-standard confirmation modal shown when closing the window with
/// <see cref="CloseBehaviors.Ask"/>: lets the user minimize to the system tray
/// (<c>Enter</c>), quit (<c>Space</c>), and optionally remember the choice.
/// </summary>
public sealed class CloseConfirmDialog : Form
{
    private const int LogicalWidth = 500;
    private const int CardRadius = 14;
    private const int SidePad = 24;
    private const int FooterHeight = 52;

    private readonly ThemedToolTip _toolTip = new();
    private readonly CloseIconButton _closeBtn;
    private readonly ActionCard _trayCard;
    private readonly ActionCard _quitCard;
    private readonly RememberCheckRow _rememberRow;

    private Font? _titleFont;
    private Font? _descFont;
    private Font? _cardTitleFont;
    private Font? _cardSubFont;
    private Font? _keyChipFont;
    private Font? _rememberFont;

    private float _scale = 1f;
    private bool _scaleInitialized;
    private bool _cloaked;

    private Rectangle _titleRect;
    private Rectangle _descRect;
    private Rectangle _footerRect;

    private Bitmap? _backdropCache;
    private AppTheme _backdropTheme;
    private string _backdropTint = AccentTints.Cyan;
    private Size _backdropSize;
    private float _backdropScale;

    public CloseConfirmDialog()
    {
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
        Text = Strings.Get("CloseDialogTitle");
        MouseDown += DragMouseDown;

        _closeBtn = new CloseIconButton
        {
            AccessibleName = Strings.Get("CloseWindow"),
        };
        _closeBtn.Click += (_, _) =>
        {
            DialogResult = DialogResult.Cancel;
            Close();
        };
        _toolTip.Attach(_closeBtn, () => Strings.Get("CloseWindow"), () => "Esc");
        Controls.Add(_closeBtn);

        _trayCard = new ActionCard(
            IconKind.TrayMinimize,
            isDanger: false,
            Strings.Get("CloseOptionTrayTitle"),
            Strings.Get("CloseOptionTrayDesc"),
            "↵");
        _trayCard.Click += (_, _) => SelectChoice(CloseBehaviors.Tray);
        Controls.Add(_trayCard);

        _quitCard = new ActionCard(
            IconKind.Power,
            isDanger: true,
            Strings.Get("CloseOptionQuitTitle"),
            Strings.Get("CloseOptionQuitDesc"),
            Strings.Get("CloseKeySpace"));
        _quitCard.Click += (_, _) => SelectChoice(CloseBehaviors.Quit);
        Controls.Add(_quitCard);

        _rememberRow = new RememberCheckRow(Strings.Get("RememberChoice"));
        Controls.Add(_rememberRow);

        _scale = ResolveInitialScale();
        RebuildFonts();
        RebuildLayout();
    }

    public string Choice { get; private set; } = CloseBehaviors.Quit;

    public bool RememberChoice => _rememberRow.Checked;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.Style |= 0x02000000; // WS_CLIPCHILDREN
            cp.ExStyle |= 0x02000000; // WS_EX_COMPOSITED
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
        InvalidateBackdrop();
        Invalidate(true);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        try
        {
            PerformLayout();
            Invalidate(true);
            Update();
            DwmWindow.Flush();
        }
        finally
        {
            RevealModal();
        }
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
        _titleFont = new Font("Segoe UI", 16f * _scale, FontStyle.Bold, GraphicsUnit.Pixel);
        _descFont = new Font("Segoe UI", 12.5f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
        _cardTitleFont = new Font("Segoe UI Semibold", 13.5f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
        _cardSubFont = new Font("Segoe UI", 11.5f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
        _keyChipFont = new Font("Segoe UI Semibold", 11f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
        _rememberFont = new Font("Segoe UI Semibold", 12f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);

        _trayCard.ApplyTypography(_cardTitleFont, _cardSubFont, _keyChipFont, _scale);
        _quitCard.ApplyTypography(_cardTitleFont, _cardSubFont, _keyChipFont, _scale);
        _rememberRow.ApplyTypography(_rememberFont, _scale);
        _closeBtn.ScaleFactor = _scale;
    }

    private void DisposeFonts()
    {
        _titleFont?.Dispose();
        _descFont?.Dispose();
        _cardTitleFont?.Dispose();
        _cardSubFont?.Dispose();
        _keyChipFont?.Dispose();
        _rememberFont?.Dispose();
        _titleFont = null;
        _descFont = null;
        _cardTitleFont = null;
        _cardSubFont = null;
        _keyChipFont = null;
        _rememberFont = null;
    }

    private void RebuildLayout()
    {
        var width = S(LogicalWidth);
        var pad = S(SidePad);
        var innerW = width - pad * 2;

        var closeSize = S(28);
        _closeBtn.Bounds = new Rectangle(width - S(14) - closeSize, S(16), closeSize, closeSize);

        var y = S(22);
        var titleH = S(26);
        _titleRect = new Rectangle(pad, y, Math.Max(80, _closeBtn.Left - pad - S(8)), titleH);
        y += titleH + S(8);

        var descText = Strings.Get("CloseDialogDesc");
        var descMeasured = MeasureTextAccurate(
            descText,
            _descFont!,
            TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl,
            innerW);
        var descH = Math.Max(S(24), descMeasured.Height + S(4));
        _descRect = new Rectangle(pad, y, innerW, descH);
        y += descH + S(20);

        var cardH = S(68);
        _trayCard.Bounds = new Rectangle(pad, y, innerW, cardH);
        y += cardH + S(10);

        _quitCard.Bounds = new Rectangle(pad, y, innerW, cardH);
        y += cardH + S(22);

        var footerH = S(FooterHeight);
        _footerRect = new Rectangle(0, y, width, footerH);
        _rememberRow.Bounds = new Rectangle(pad, y + (footerH - S(28)) / 2, innerW, S(28));

        var totalHeight = y + footerH;
        var sizeChanged = ClientSize.Width != width || ClientSize.Height != totalHeight;
        ClientSize = new Size(width, totalHeight);
        if (IsHandleCreated && sizeChanged)
        {
            TrayMenuChrome.ApplyWindowRounding(this, S(CardRadius));
        }
        InvalidateBackdrop();
    }

    private static Size MeasureTextAccurate(string text, Font font, TextFormatFlags flags, int maxWidth)
    {
        using var bmp = new Bitmap(1, 1, PixelFormat.Format32bppRgb);
        using var g = Graphics.FromImage(bmp);
        return TextRenderer.MeasureText(g, text, font, new Size(maxWidth, int.MaxValue), flags);
    }

    private void SelectChoice(string choice)
    {
        Choice = choice;
        DialogResult = DialogResult.OK;
        Close();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape)
        {
            DialogResult = DialogResult.Cancel;
            Close();
            return true;
        }
        if (keyData == Keys.Enter)
        {
            SelectChoice(CloseBehaviors.Tray);
            return true;
        }
        if (keyData == Keys.Space && !_rememberRow.Focused)
        {
            SelectChoice(CloseBehaviors.Quit);
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void InvalidateBackdrop()
    {
        _backdropCache?.Dispose();
        _backdropCache = null;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (ClientSize.Width <= 1 || ClientSize.Height <= 1)
        {
            base.OnPaintBackground(e);
            return;
        }
        EnsureBackdropCache();
        if (_backdropCache is not null)
        {
            e.Graphics.DrawImageUnscaled(_backdropCache, 0, 0);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (ClientSize.Width <= 1 || ClientSize.Height <= 1)
        {
            return;
        }
        var g = e.Graphics;
        ThemePainter.PrepareHighQuality(g);

        TextRenderer.DrawText(
            g,
            Strings.Get("CloseDialogTitle"),
            _titleFont!,
            _titleRect,
            Theme.Text,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        TextRenderer.DrawText(
            g,
            Strings.Get("CloseDialogDesc"),
            _descFont!,
            _descRect,
            Theme.TextMuted,
            TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix);
    }

    private void EnsureBackdropCache()
    {
        if (_backdropCache is not null
            && _backdropSize == ClientSize
            && _backdropTheme == Theme.CurrentTheme
            && string.Equals(_backdropTint, Theme.CurrentTint, StringComparison.Ordinal)
            && Math.Abs(_backdropScale - _scale) <= 0.001f)
        {
            return;
        }

        _backdropCache?.Dispose();
        var w = Math.Max(2, ClientSize.Width);
        var h = Math.Max(2, ClientSize.Height);
        var radius = S(CardRadius);
        var bmp = new Bitmap(w, h, PixelFormat.Format32bppRgb);

        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Theme.AboutCardBottom);
            ThemePainter.PrepareHighQuality(g);

            var cardBounds = new Rectangle(0, 0, w - 1, h - 1);
            using var cardPath = ThemePainter.RoundedRect(cardBounds, radius);

            using (var bgBrush = new LinearGradientBrush(cardBounds, Theme.AboutCardTop, Theme.AboutCardBottom, LinearGradientMode.Vertical))
            {
                g.FillPath(bgBrush, cardPath);
            }

            var clipState = g.Save();
            g.SetClip(cardPath, CombineMode.Intersect);

            if (Theme.AboutAmbientGlowPrimary.A > 0)
            {
                var leftGlow = new Rectangle(-w / 3, -h / 2, (int)(w * 1.15), (int)(h * 0.95));
                using var glowPath = new GraphicsPath();
                glowPath.AddEllipse(leftGlow);
                using var glowBrush = new PathGradientBrush(glowPath)
                {
                    CenterColor = Theme.AboutAmbientGlowPrimary,
                    SurroundColors = [Color.Transparent],
                };
                g.FillPath(glowBrush, glowPath);
            }

            var specLeft = Math.Max(radius, w / 10);
            var specRight = Math.Min(w - radius, w - w / 10);
            if (specRight > specLeft + 4)
            {
                using var specBrush = new LinearGradientBrush(
                    new Point(specLeft, 1),
                    new Point(specRight, 1),
                    Color.Transparent,
                    Color.Transparent);
                specBrush.InterpolationColors = new ColorBlend
                {
                    Colors = [Color.Transparent, Theme.AboutTopSpecularity, Theme.AboutTopSpecularity, Color.Transparent],
                    Positions = [0f, 0.2f, 0.8f, 1f],
                };
                using var specPen = new Pen(specBrush, 1f);
                g.DrawLine(specPen, specLeft, 1, specRight, 1);
            }

            if (!_footerRect.IsEmpty)
            {
                using var footerBrush = new SolidBrush(Theme.AboutFooterBg);
                g.FillRectangle(footerBrush, _footerRect);
                using var footerBorder = new Pen(Theme.Border, 1f);
                g.DrawLine(footerBorder, 0, _footerRect.Top, w, _footerRect.Top);
            }

            g.Restore(clipState);

            using var borderPen = new Pen(Theme.AboutCardBorder, 1.25f);
            g.DrawPath(borderPen, cardPath);
        }

        _backdropCache = bmp;
        _backdropSize = ClientSize;
        _backdropTheme = Theme.CurrentTheme;
        _backdropTint = Theme.CurrentTint;
        _backdropScale = _scale;
    }

    private void DragMouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left)
        {
            return;
        }
        ReleaseCapture();
        SendMessage(Handle, 0x00A1, 2, IntPtr.Zero);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        UncloakIfNeeded();
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            UncloakIfNeeded();
            InvalidateBackdrop();
            DisposeFonts();
            _toolTip.Dispose();
        }
        base.Dispose(disposing);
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
                ThemePainter.FillRounded(g, bounds, S(7), _pressed ? Theme.Pressed : Theme.Hover);
            }
            var size = S(13);
            Icons.Draw(g, IconKind.Close, new Rectangle((Width - size) / 2, (Height - size) / 2, size, size), active ? Theme.Text : Theme.TextMuted, 1.45f);
            if (Focused && ShowFocusCues)
            {
                ThemePainter.DrawRounded(g, Rectangle.Inflate(bounds, -1, -1), S(7), Theme.Accent, 1f);
            }
        }
    }

    private sealed class ActionCard : Control
    {
        private readonly IconKind _icon;
        private readonly bool _isDanger;
        private readonly string _title;
        private readonly string _subtitle;
        private readonly string _keyLabel;
        private Font? _titleFont;
        private Font? _subFont;
        private Font? _keyFont;
        private float _scale = 1f;
        private bool _hovered;
        private bool _pressed;

        public ActionCard(IconKind icon, bool isDanger, string title, string subtitle, string keyLabel)
        {
            _icon = icon;
            _isDanger = isDanger;
            _title = title;
            _subtitle = subtitle;
            _keyLabel = keyLabel;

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
            AccessibleName = $"{title}. {subtitle}";
        }

        public void ApplyTypography(Font titleFont, Font subFont, Font keyFont, float scale)
        {
            _titleFont = titleFont;
            _subFont = subFont;
            _keyFont = keyFont;
            _scale = scale;
            Invalidate();
        }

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

        protected override void OnGotFocus(EventArgs e)
        {
            Invalidate();
            base.OnGotFocus(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            Invalidate();
            base.OnLostFocus(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (_titleFont is null || _subFont is null || _keyFont is null)
            {
                return;
            }
            var g = e.Graphics;
            ThemePainter.PrepareHighQuality(g);
            int S(int px) => (int)Math.Round(px * _scale);

            var rect = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
            var active = _hovered || _pressed;
            var fill = _pressed
                ? Theme.Pressed
                : _hovered
                    ? (_isDanger ? Theme.ModalDangerCardHoverBg : Theme.AboutActionHoverBg)
                    : Theme.AboutActionBg;
            var border = active
                ? (_isDanger ? Theme.ModalDangerCardHoverBorder : Theme.AboutActionHoverBorder)
                : Theme.Border;

            ThemePainter.FillRounded(g, rect, S(10), fill);
            ThemePainter.DrawRounded(g, rect, S(10), border, 1f);

            var badgeSize = S(40);
            var badgeRect = new Rectangle(S(14), (Height - badgeSize) / 2, badgeSize, badgeSize);
            var badgeFill = _isDanger ? Theme.ModalDangerBadgeFill : Theme.ModalAccentBadgeFill;
            var badgeBorder = _isDanger ? Theme.ModalDangerBadgeBorder : Theme.ModalAccentBadgeBorder;
            var iconInk = _isDanger
                ? Theme.DangerHover
                : (Theme.CurrentTheme == AppTheme.Gray ? Theme.Text : Theme.Accent);
            ThemePainter.FillRounded(g, badgeRect, S(10), badgeFill);
            ThemePainter.DrawRounded(g, badgeRect, S(10), badgeBorder, 1f);

            var glyphRect = Rectangle.Inflate(badgeRect, -S(11), -S(11));
            Icons.Draw(g, _icon, glyphRect, iconInk, 1.55f);

            var keyMeasured = TextRenderer.MeasureText(
                g,
                _keyLabel,
                _keyFont,
                new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
            var chipW = Math.Max(S(26), keyMeasured.Width + S(14));
            var chipH = Math.Max(S(22), keyMeasured.Height + S(8));
            var chipRect = new Rectangle(Width - S(14) - chipW, (Height - chipH) / 2, chipW, chipH);
            ThemePainter.FillRounded(g, chipRect, S(5), Theme.ModalKeyChipBg);
            ThemePainter.DrawRounded(g, chipRect, S(5), Theme.ModalKeyChipBorder, 1f);
            TextRenderer.DrawText(
                g,
                _keyLabel,
                _keyFont,
                chipRect,
                Theme.TextMuted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);

            var textX = badgeRect.Right + S(14);
            var textW = Math.Max(40, chipRect.Left - textX - S(10));
            var midY = Height / 2;
            TextRenderer.DrawText(
                g,
                _title,
                _titleFont,
                new Rectangle(textX, midY - S(20), textW, S(20)),
                Theme.Text,
                TextFormatFlags.Left | TextFormatFlags.Bottom | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(
                g,
                _subtitle,
                _subFont,
                new Rectangle(textX, midY + S(2), textW, S(18)),
                Theme.TextMuted,
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            if (Focused && ShowFocusCues)
            {
                ThemePainter.DrawRounded(g, Rectangle.Inflate(rect, -1, -1), S(10), Theme.Accent, 1f);
            }
        }
    }

    private sealed class RememberCheckRow : Control
    {
        private readonly string _label;
        private Font? _font;
        private float _scale = 1f;
        private bool _checked;
        private bool _hovered;

        public RememberCheckRow(string label)
        {
            _label = label;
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
            Cursor = Cursors.Hand;
            AccessibleName = label;
            AccessibleRole = AccessibleRole.CheckButton;
        }

        public void ApplyTypography(Font font, float scale)
        {
            _font = font;
            _scale = scale;
            Invalidate();
        }

        public bool Checked
        {
            get => _checked;
            set
            {
                if (_checked == value)
                {
                    return;
                }
                _checked = value;
                Invalidate();
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hovered = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hovered = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                Checked = !Checked;
            }
            base.OnMouseClick(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space)
            {
                Checked = !Checked;
                e.Handled = true;
            }
            base.OnKeyDown(e);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            Invalidate();
            base.OnGotFocus(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            Invalidate();
            base.OnLostFocus(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (_font is null)
            {
                return;
            }
            var g = e.Graphics;
            ThemePainter.PrepareHighQuality(g);
            int S(int px) => (int)Math.Round(px * _scale);

            var boxSize = S(16);
            var boxRect = new Rectangle(S(2), (Height - boxSize) / 2, boxSize, boxSize);
            if (_checked)
            {
                ThemePainter.FillRounded(g, boxRect, S(4), Theme.Accent);
                Icons.Draw(g, IconKind.Check, Rectangle.Inflate(boxRect, -S(2), -S(2)), Theme.AccentText, 1.65f);
            }
            else
            {
                ThemePainter.FillRounded(g, boxRect, S(4), Theme.AboutActionBg);
                ThemePainter.DrawRounded(g, boxRect, S(4), _hovered || Focused ? Theme.Accent : Theme.BorderStrong, 1f);
            }

            var textRect = new Rectangle(boxRect.Right + S(10), 0, Math.Max(20, Width - boxRect.Right - S(10)), Height);
            TextRenderer.DrawText(
                g,
                _label,
                _font,
                textRect,
                _hovered ? Theme.Text : Theme.TextMuted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }
}
