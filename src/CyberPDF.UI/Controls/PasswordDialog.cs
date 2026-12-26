using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using CyberPDF.Common.I18n;
using CyberPDF.Common.Settings;
using CyberPDF.UI.Services;
using CyberPDF.UI.Theming;

namespace CyberPDF.UI.Controls;

/// <summary>
/// Frameless suite-style prompt for password-protected PDFs with ambient-glow
/// header, rounded input card, monitor-DPI pixel scaling, synchronized modal
/// backdrop reveal, and KeyHintButton footer actions.
/// </summary>
public sealed class PasswordDialog : Form
{
    private const int DesignWidth = 430;
    private const int CardRadius = 14;
    private const int HeaderHeight = 62;
    private const int FooterHeight = 56;
    private const int BodyPaddingX = 20;
    private const int BodyPaddingY = 16;
    private const int CardRadiusPx = 12;

    private readonly bool _wrongPassword;
    private readonly BufferedPanel _header = new();
    private readonly Label _titleLabel = new();
    private readonly Label _subtitleLabel = new();
    private readonly CloseIconButton _closeButton = new();

    private readonly BufferedPanel _body = new();
    private readonly Label _promptLabel = new();
    private readonly BufferedPanel _inputHost = new();
    private readonly UndoableTextBox _passwordBox = new();
    private readonly Label _errorLabel = new();

    private readonly BufferedPanel _footer = new();
    private readonly KeyHintButton _acceptButton = new();
    private readonly KeyHintButton _cancelButton = new();

    private Font? _titleFont;
    private Font? _subtitleFont;
    private Font? _promptFont;
    private Font? _inputFont;
    private Font? _errorFont;
    private Font? _buttonFont;

    private Rectangle _cardLogical;
    private float _scale = 1f;
    private bool _scaleInitialized;
    private bool _cloaked;

    public PasswordDialog(string fileName, bool wrongPassword)
    {
        _wrongPassword = wrongPassword;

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
        AccessibleName = Strings.Get("PasswordRequired");

        _scale = ResolveInitialScale();

        SuspendLayout();
        BuildHeader(fileName);
        BuildBody();
        BuildFooter();

        Controls.Add(_body);
        Controls.Add(_header);
        Controls.Add(_footer);

        RebuildFonts();
        RebuildLayout();
        ResumeLayout(false);
    }

    public string Password => _passwordBox.Text;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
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
            Invalidate(true);
            Update();
            DwmWindow.Flush();
        }
        finally
        {
            RevealModal();
        }
        _passwordBox.Focus();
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

    private Rectangle S(Rectangle r)
        => new(S(r.X), S(r.Y), Math.Max(1, S(r.Width)), Math.Max(1, S(r.Height)));

    private void RebuildFonts()
    {
        DisposeFonts();
        _titleFont = new Font("Segoe UI", 14f * _scale, FontStyle.Bold, GraphicsUnit.Pixel);
        _subtitleFont = new Font("Segoe UI", 11f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
        _promptFont = new Font("Segoe UI", 11.5f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
        _inputFont = new Font("Segoe UI", 12.5f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
        _errorFont = new Font("Segoe UI Semibold", 11f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
        _buttonFont = new Font("Segoe UI Semibold", 12f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);

        _titleLabel.Font = _titleFont;
        _subtitleLabel.Font = _subtitleFont;
        _closeButton.ScaleFactor = _scale;
        _promptLabel.Font = _promptFont;
        _passwordBox.Font = _inputFont;
        _errorLabel.Font = _errorFont;
        _acceptButton.Font = _buttonFont;
        _cancelButton.Font = _buttonFont;
    }

    private void DisposeFonts()
    {
        _titleFont?.Dispose();
        _subtitleFont?.Dispose();
        _promptFont?.Dispose();
        _inputFont?.Dispose();
        _errorFont?.Dispose();
        _buttonFont?.Dispose();
        _titleFont = null;
        _subtitleFont = null;
        _promptFont = null;
        _inputFont = null;
        _errorFont = null;
        _buttonFont = null;
    }

    private void RebuildLayout()
    {
        const int cardW = DesignWidth - BodyPaddingX * 2 - 2;
        var cardH = _wrongPassword ? 118 : 92;
        _cardLogical = new Rectangle(BodyPaddingX, BodyPaddingY, cardW, cardH);
        var bodyH = _cardLogical.Bottom + BodyPaddingY;
        var designH = HeaderHeight + bodyH + FooterHeight + 2;

        Padding = new Padding(1);
        var width = S(DesignWidth);
        var height = S(designH);
        var sizeChanged = ClientSize.Width != width || ClientSize.Height != height;
        ClientSize = new Size(width, height);

        _header.Height = S(HeaderHeight);
        LayoutHeader();

        _footer.Height = S(FooterHeight);
        LayoutFooter();

        var innerX = _cardLogical.X + 16;
        var innerW = _cardLogical.Width - 32;
        _promptLabel.Bounds = S(new Rectangle(innerX, _cardLogical.Y + 14, innerW, 20));
        var inputRect = S(new Rectangle(innerX, _cardLogical.Y + 40, innerW, 36));
        _inputHost.Bounds = inputRect;
        var innerPadY = Math.Max(4, (inputRect.Height - (int)Math.Ceiling(_inputFont?.GetHeight() ?? 16f)) / 2);
        _inputHost.Padding = new Padding(S(11), innerPadY, S(11), Math.Max(2, innerPadY - 1));
        _errorLabel.Bounds = S(new Rectangle(innerX, _cardLogical.Y + 84, innerW, 20));
        _errorLabel.Visible = _wrongPassword;
        _body.Invalidate();

        if (IsHandleCreated && sizeChanged)
        {
            TrayMenuChrome.ApplyWindowRounding(this, S(CardRadius));
        }
    }

    private void LayoutHeader()
    {
        var w = _header.ClientSize.Width;
        var h = _header.ClientSize.Height;
        if (w <= 0 || h <= 0)
        {
            return;
        }
        var closeSize = S(28);
        var closeLeft = Math.Max(0, w - S(16) - closeSize);
        _closeButton.Bounds = new Rectangle(closeLeft, (h - closeSize) / 2, closeSize, closeSize);

        var textX = S(BodyPaddingX) + S(30) + S(12);
        var textW = Math.Max(60, closeLeft - textX - S(10));
        _titleLabel.Bounds = new Rectangle(textX, S(10), textW, S(22));
        _subtitleLabel.Bounds = new Rectangle(textX, S(33), textW, S(18));
    }

    private void LayoutFooter()
    {
        var btnH = S(34);
        var top = (_footer.ClientSize.Height - btnH) / 2;
        var acceptW = Math.Max(S(102), _acceptButton.MeasureWidth(_scale));
        var cancelW = Math.Max(S(102), _cancelButton.MeasureWidth(_scale));
        _acceptButton.Bounds = new Rectangle(
            Math.Max(S(12), _footer.ClientSize.Width - S(BodyPaddingX) - acceptW),
            top,
            acceptW,
            btnH);
        _cancelButton.Bounds = new Rectangle(
            Math.Max(S(12), _acceptButton.Left - S(8) - cancelW),
            top,
            cancelW,
            btnH);
    }

    private void BuildHeader(string fileName)
    {
        _header.Dock = DockStyle.Top;
        _header.Height = S(HeaderHeight);
        _header.MouseDown += TitleBarMouseDown;
        _header.Resize += (_, _) => LayoutHeader();
        _header.Paint += (_, e) =>
        {
            var g = e.Graphics;
            ThemePainter.PrepareHighQuality(g);
            var w = _header.Width;
            var h = _header.Height;
            var bounds = new Rectangle(0, 0, w, h);

            using (var bg = new LinearGradientBrush(bounds, Theme.AboutCardTop, Theme.AboutFooterBg, LinearGradientMode.Vertical))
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

            var badgeSize = S(30);
            var badgeRect = new Rectangle(S(BodyPaddingX), (h - badgeSize) / 2, badgeSize, badgeSize);
            ThemePainter.FillRounded(g, badgeRect, S(8), Theme.ModalAccentBadgeFill);
            ThemePainter.DrawRounded(g, badgeRect, S(8), Theme.ModalAccentBadgeBorder, 1f);
            var iconSize = S(16);
            var iconRect = new Rectangle(
                badgeRect.X + (badgeSize - iconSize) / 2,
                badgeRect.Y + (badgeSize - iconSize) / 2,
                iconSize,
                iconSize);
            Icons.Draw(g, IconKind.Lock, iconRect, Theme.CurrentTheme == AppTheme.Gray ? Theme.Text : Theme.Accent, 1.45f);

            using var pen = new Pen(Theme.Border);
            g.DrawLine(pen, 0, h - 1, w, h - 1);
        };

        _titleLabel.AutoSize = false;
        _titleLabel.AutoEllipsis = true;
        _titleLabel.UseMnemonic = false;
        _titleLabel.BackColor = Color.Transparent;
        _titleLabel.ForeColor = Theme.Text;
        _titleLabel.TextAlign = ContentAlignment.MiddleLeft;
        _titleLabel.Text = Strings.Get("PasswordRequired");
        _titleLabel.MouseDown += TitleBarMouseDown;

        _subtitleLabel.AutoSize = false;
        _subtitleLabel.AutoEllipsis = true;
        _subtitleLabel.UseMnemonic = false;
        _subtitleLabel.BackColor = Color.Transparent;
        _subtitleLabel.ForeColor = Theme.TextMuted;
        _subtitleLabel.TextAlign = ContentAlignment.MiddleLeft;
        _subtitleLabel.Text = fileName;
        _subtitleLabel.MouseDown += TitleBarMouseDown;

        _closeButton.GlyphSize = 12;
        _closeButton.AccessibleName = Strings.Get("Cancel");
        _closeButton.Click += (_, _) =>
        {
            DialogResult = DialogResult.Cancel;
            Close();
        };

        _header.Controls.Add(_titleLabel);
        _header.Controls.Add(_subtitleLabel);
        _header.Controls.Add(_closeButton);
    }

    private void BuildBody()
    {
        _body.Dock = DockStyle.Fill;
        _body.BackColor = Theme.Bg;
        _body.Paint += (_, e) =>
        {
            var g = e.Graphics;
            ThemePainter.PrepareHighQuality(g);
            var rect = S(_cardLogical);
            rect = new Rectangle(rect.X, rect.Y, Math.Max(1, rect.Width - 1), Math.Max(1, rect.Height - 1));
            ThemePainter.FillRounded(g, rect, S(CardRadiusPx), Theme.Surface);
            ThemePainter.DrawRounded(g, rect, S(CardRadiusPx), Theme.Border, 1f);
        };

        _promptLabel.Text = Strings.Get("PasswordPrompt");
        _promptLabel.ForeColor = Theme.TextMuted;
        _promptLabel.BackColor = Theme.Surface;
        _promptLabel.TextAlign = ContentAlignment.MiddleLeft;
        _promptLabel.UseMnemonic = false;

        _inputHost.BackColor = Theme.Surface;
        _inputHost.Paint += (_, e) =>
        {
            var g = e.Graphics;
            ThemePainter.PrepareHighQuality(g);
            var rect = new Rectangle(0, 0, Math.Max(1, _inputHost.Width - 1), Math.Max(1, _inputHost.Height - 1));
            var focused = _passwordBox.Focused;
            ThemePainter.FillRounded(g, rect, S(8), Theme.Canvas);
            ThemePainter.DrawRounded(g, rect, S(8), focused ? Theme.Accent : Theme.Border, focused ? 1.5f : 1f);
        };
        _inputHost.Click += (_, _) => _passwordBox.Focus();

        _passwordBox.BorderStyle = BorderStyle.None;
        _passwordBox.Dock = DockStyle.Fill;
        _passwordBox.BackColor = Theme.Canvas;
        _passwordBox.ForeColor = Theme.Text;
        _passwordBox.UseSystemPasswordChar = true;
        _passwordBox.PlaceholderText = Strings.Get("Password");
        _passwordBox.GotFocus += (_, _) => _inputHost.Invalidate();
        _passwordBox.LostFocus += (_, _) => _inputHost.Invalidate();
        _passwordBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                AcceptAndClose();
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
        };
        _inputHost.Controls.Add(_passwordBox);

        _errorLabel.Text = Strings.Get("WrongPassword");
        _errorLabel.ForeColor = Theme.DangerHover;
        _errorLabel.BackColor = Theme.Surface;
        _errorLabel.TextAlign = ContentAlignment.MiddleLeft;
        _errorLabel.UseMnemonic = false;

        _body.Controls.Add(_promptLabel);
        _body.Controls.Add(_inputHost);
        _body.Controls.Add(_errorLabel);
    }

    private void BuildFooter()
    {
        _footer.Dock = DockStyle.Bottom;
        _footer.Height = S(FooterHeight);
        _footer.BackColor = Theme.AboutFooterBg;
        _footer.Resize += (_, _) => LayoutFooter();
        _footer.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.Border);
            e.Graphics.DrawLine(pen, 0, 0, _footer.Width, 0);
        };

        _acceptButton.Text = Strings.Get("Accept");
        _acceptButton.KeyLabel = "↵";
        _acceptButton.AccessibleName = Strings.Get("Accept");
        _acceptButton.Click += (_, _) => AcceptAndClose();

        _cancelButton.Text = Strings.Get("Cancel");
        _cancelButton.KeyLabel = "Esc";
        _cancelButton.AccessibleName = Strings.Get("Cancel");
        _cancelButton.Click += (_, _) =>
        {
            DialogResult = DialogResult.Cancel;
            Close();
        };

        _footer.Controls.Add(_cancelButton);
        _footer.Controls.Add(_acceptButton);
    }

    private void AcceptAndClose()
    {
        DialogResult = DialogResult.OK;
        Close();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!e.Cancel && IsHandleCreated && !IsDisposed)
        {
            DwmWindow.TrySetCloaked(Handle, true);
            DwmWindow.Flush();
        }
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            DisposeFonts();
            UncloakIfNeeded();
        }
        base.Dispose(disposing);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape)
        {
            DialogResult = DialogResult.Cancel;
            Close();
            e.Handled = true;
        }
        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        ThemePainter.PrepareHighQuality(g);
        var rect = new Rectangle(0, 0, Math.Max(1, ClientSize.Width - 1), Math.Max(1, ClientSize.Height - 1));
        ThemePainter.DrawRounded(g, rect, S(CardRadius), Theme.AboutCardBorder, 1f);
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

        protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hovered = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _pressed = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { if (e.Button == MouseButtons.Left && _pressed) { _pressed = false; Invalidate(); } base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            ThemePainter.PrepareHighQuality(g);
            var bounds = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
            var active = _hovered || _pressed;
            if (active)
            {
                ThemePainter.FillRounded(g, bounds, S(6), _pressed ? Theme.Pressed : Theme.Hover);
                ThemePainter.DrawRounded(g, bounds, S(6), Theme.Border, 1f);
            }
            var size = S(GlyphSize);
            Icons.Draw(g, IconKind.Close, new Rectangle((Width - size) / 2, (Height - size) / 2, size, size), active ? Theme.Text : Theme.TextMuted, 1.45f);
            if (Focused && ShowFocusCues)
            {
                ThemePainter.DrawRounded(g, Rectangle.Inflate(bounds, -1, -1), S(6), Theme.Accent, 1f);
            }
        }
    }
}
