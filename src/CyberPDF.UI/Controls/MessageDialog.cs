using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using CyberPDF.Common.I18n;
using CyberPDF.UI.Services;
using CyberPDF.UI.Theming;

namespace CyberPDF.UI.Controls;

/// <summary>
/// Themed single-action message dialog. Replaces native <c>MessageBox</c> so
/// error and information surfaces follow the active theme and never flash
/// Windows chrome inside the reader.
/// </summary>
internal static class ThemedMessageBox
{
    public static DialogResult Show(
        IWin32Window? owner,
        string message,
        string title,
        MessageBoxButtons buttons = MessageBoxButtons.OK,
        MessageBoxIcon icon = MessageBoxIcon.None)
    {
        var dialog = new MessageDialog(title, message, icon);
        var ownerForm = owner as Form;
        if (ownerForm is not null && ownerForm.IsHandleCreated && !ownerForm.IsDisposed)
        {
            return ModalBackdrop.ShowDialog(ownerForm, dialog);
        }
        using (dialog)
        {
            return owner is null ? dialog.ShowDialog() : dialog.ShowDialog(owner);
        }
    }

    public static DialogResult Show(
        string message,
        string title,
        MessageBoxButtons buttons = MessageBoxButtons.OK,
        MessageBoxIcon icon = MessageBoxIcon.None)
        => Show(null, message, title, buttons, icon);
}

internal sealed class MessageDialog : Form
{
    private const int LogicalWidth = 480;
    private const int CardRadius = 14;
    private const int SidePad = 24;
    private const int FooterHeight = 56;

    private readonly string _title;
    private readonly string _message;
    private readonly bool _isError;
    private readonly KeyHintButton _okButton = new();
    private readonly BufferedPanel _footer = new();

    private Font? _titleFont;
    private Font? _messageFont;
    private Font? _buttonFont;

    private float _scale = 1f;
    private bool _scaleInitialized;
    private bool _cloaked;

    private Rectangle _titleRect;
    private Rectangle _messageRect;

    public MessageDialog(string title, string message, MessageBoxIcon icon)
    {
        _title = title;
        _message = message;
        _isError = icon is MessageBoxIcon.Warning or MessageBoxIcon.Error;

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
        AccessibleName = title;
        Text = title;
        MouseDown += DragMouseDown;

        _okButton.Text = Strings.Get("TabsClose");
        _okButton.KeyLabel = "↵";
        _okButton.AccessibleName = _okButton.Text;
        _okButton.Click += (_, _) => CloseWithOk();

        _footer.Dock = DockStyle.Bottom;
        _footer.BackColor = Theme.AboutFooterBg;
        _footer.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.Border, 1f);
            e.Graphics.DrawLine(pen, 0, 0, _footer.Width, 0);
        };
        _footer.Controls.Add(_okButton);
        Controls.Add(_footer);

        _scale = ResolveInitialScale();
        RebuildFonts();
        RebuildLayout();
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.Style |= 0x02000000; // WS_CLIPCHILDREN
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
            Update();
        }
        finally
        {
            if (IsHandleCreated && !IsDisposed)
            {
                ModalBackdrop.RevealWithDialog(this);
            }
            _cloaked = false;
        }
        _okButton.Focus();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData is Keys.Escape or Keys.Enter)
        {
            CloseWithOk();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void CloseWithOk()
    {
        DialogResult = DialogResult.OK;
        Close();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        ThemePainter.PrepareHighQuality(g);
        var w = ClientSize.Width;
        var h = ClientSize.Height;
        if (w <= 1 || h <= 1)
        {
            return;
        }

        if (Theme.AboutAmbientGlowPrimary.A > 0)
        {
            var glowRect = new Rectangle(-w / 4, -h / 2, w, h);
            using var path = new GraphicsPath();
            path.AddEllipse(glowRect);
            using var brush = new PathGradientBrush(path)
            {
                CenterColor = Theme.AboutAmbientGlowPrimary,
                SurroundColors = [Color.Transparent],
            };
            g.FillPath(brush, path);
        }

        TextRenderer.DrawText(
            g,
            _title,
            _titleFont ?? Font,
            _titleRect,
            Theme.Text,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        TextRenderer.DrawText(
            g,
            _message,
            _messageFont ?? Font,
            _messageRect,
            Theme.TextMuted,
            TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);

        if (_isError)
        {
            ThemePainter.DrawRounded(g, new Rectangle(0, 0, w - 1, h - 1), S(CardRadius), Theme.DangerHover, 1f);
        }
        else
        {
            ThemePainter.DrawRounded(g, new Rectangle(0, 0, w - 1, h - 1), S(CardRadius), Theme.AboutCardBorder, 1f);
        }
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
        _messageFont = new Font("Segoe UI", 12.2f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
        _buttonFont = new Font("Segoe UI Semibold", 11.8f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
        _okButton.Font = _buttonFont;
    }

    private void DisposeFonts()
    {
        _titleFont?.Dispose();
        _messageFont?.Dispose();
        _buttonFont?.Dispose();
        _titleFont = null;
        _messageFont = null;
        _buttonFont = null;
    }

    private void RebuildLayout()
    {
        var pad = S(SidePad);
        var btnH = S(34);
        var btnW = Math.Max(S(110), _okButton.MeasureWidth(_scale));
        var width = Math.Max(S(LogicalWidth), btnW + pad * 2);
        var innerW = width - pad * 2;

        _titleRect = new Rectangle(pad, S(22), innerW, S(28));
        var measured = MeasureTextAccurate(
            _message,
            _messageFont!,
            TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix,
            innerW);
        var messageH = Math.Max(S(24), measured.Height + S(4));
        _messageRect = new Rectangle(pad, _titleRect.Bottom + S(6), innerW, messageH);

        var bodyBottom = _messageRect.Bottom + S(22);
        var footerH = S(FooterHeight);
        var totalHeight = bodyBottom + footerH;
        var sizeChanged = ClientSize.Width != width || ClientSize.Height != totalHeight;
        ClientSize = new Size(width, totalHeight);
        _footer.Height = footerH;
        var btnTop = (footerH - btnH) / 2;
        _okButton.Bounds = new Rectangle(width - pad - btnW, btnTop, btnW, btnH);

        if (IsHandleCreated && sizeChanged)
        {
            TrayMenuChrome.ApplyWindowRounding(this, S(CardRadius));
        }
    }

    private static Size MeasureTextAccurate(string text, Font font, TextFormatFlags flags, int maxWidth)
    {
        using var bmp = new Bitmap(1, 1, PixelFormat.Format32bppRgb);
        using var g = Graphics.FromImage(bmp);
        return TextRenderer.MeasureText(g, text, font, new Size(maxWidth, int.MaxValue), flags);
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

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (_cloaked && IsHandleCreated && !IsDisposed)
            {
                DwmWindow.TrySetCloaked(Handle, false);
            }
            _cloaked = false;
            DisposeFonts();
        }
        base.Dispose(disposing);
    }

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessage(IntPtr hWnd, int message, IntPtr wParam, IntPtr lParam);
}
