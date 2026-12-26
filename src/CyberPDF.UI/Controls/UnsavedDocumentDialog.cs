using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using CyberPDF.Common.I18n;
using CyberPDF.Common.Settings;
using CyberPDF.UI.Services;
using CyberPDF.UI.Theming;

namespace CyberPDF.UI.Controls;

/// <summary>User decision when closing a document or window with unsaved changes.</summary>
public enum UnsavedDocumentChoice
{
    Cancel,
    Save,
    Discard,
}

/// <summary>
/// Frameless suite-style confirmation modal shown when closing a merged or
/// reordered tab (or exiting the window) with unsaved changes.
/// </summary>
public sealed class UnsavedDocumentDialog : Form
{
    private const int LogicalWidth = 480;
    private const int CardRadius = 14;
    private const int SidePad = 24;
    private const int FooterHeight = 60;

    private readonly string _title;
    private readonly string _description;
    private readonly KeyHintButton _discardButton = new();
    private readonly KeyHintButton _cancelButton = new();
    private readonly KeyHintButton _saveButton = new();
    private readonly BufferedPanel _footer = new();

    private Font? _titleFont;
    private Font? _descFont;
    private Font? _buttonFont;

    private float _scale = 1f;
    private bool _scaleInitialized;
    private bool _cloaked;

    private Rectangle _badgeRect;
    private Rectangle _titleRect;
    private Rectangle _descRect;

    public UnsavedDocumentDialog(string? documentTitle, int unsavedCount = 1)
    {
        var multiple = unsavedCount > 1;
        _title = Strings.Get("UnsavedCloseTitle");
        _description = multiple
            ? Strings.Format("UnsavedCloseManyDesc", unsavedCount)
            : Strings.Format("UnsavedCloseSingleDesc", string.IsNullOrWhiteSpace(documentTitle) ? Strings.Get("MergedDocumentTitle") : documentTitle);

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
        AccessibleName = _title;
        Text = _title;
        MouseDown += DragMouseDown;

        _discardButton.Text = Strings.Get(multiple ? "UnsavedDiscardAllButton" : "UnsavedDiscardButton");
        _discardButton.IsDanger = true;
        _discardButton.AccessibleName = _discardButton.Text;
        _discardButton.Click += (_, _) => Choose(UnsavedDocumentChoice.Discard);

        _cancelButton.Text = Strings.Get("TabsCancel");
        _cancelButton.KeyLabel = "Esc";
        _cancelButton.AccessibleName = _cancelButton.Text;
        _cancelButton.Click += (_, _) => Choose(UnsavedDocumentChoice.Cancel);

        _saveButton.Text = Strings.Get("UnsavedSaveButton");
        _saveButton.Icon = IconKind.Save;
        _saveButton.KeyLabel = "↵";
        _saveButton.AccessibleName = _saveButton.Text;
        _saveButton.Click += (_, _) => Choose(UnsavedDocumentChoice.Save);

        _footer.Dock = DockStyle.Bottom;
        _footer.BackColor = Theme.AboutFooterBg;
        _footer.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.Border, 1f);
            e.Graphics.DrawLine(pen, 0, 0, _footer.Width, 0);
        };
        _footer.Controls.Add(_discardButton);
        _footer.Controls.Add(_cancelButton);
        _footer.Controls.Add(_saveButton);
        Controls.Add(_footer);

        _scale = ResolveInitialScale();
        RebuildFonts();
        RebuildLayout();
    }

    public UnsavedDocumentChoice Choice { get; private set; } = UnsavedDocumentChoice.Cancel;

    internal string DescriptionTextForTest => _description;

    internal string DiscardButtonTextForTest => _discardButton.Text;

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
        _saveButton.Focus();
    }

    private void Choose(UnsavedDocumentChoice choice)
    {
        Choice = choice;
        DialogResult = choice == UnsavedDocumentChoice.Cancel ? DialogResult.Cancel : DialogResult.OK;
        Close();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape)
        {
            Choose(UnsavedDocumentChoice.Cancel);
            return true;
        }
        if (keyData == Keys.Enter && ActiveControl is not KeyHintButton)
        {
            Choose(UnsavedDocumentChoice.Save);
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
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

        ThemePainter.FillRounded(g, _badgeRect, S(8), Theme.ModalAccentBadgeFill);
        ThemePainter.DrawRounded(g, _badgeRect, S(8), Theme.ModalAccentBadgeBorder, 1f);
        var iconSize = S(17);
        var iconRect = new Rectangle(
            _badgeRect.X + (_badgeRect.Width - iconSize) / 2,
            _badgeRect.Y + (_badgeRect.Height - iconSize) / 2,
            iconSize,
            iconSize);
        var iconInk = Theme.CurrentTheme == AppTheme.Gray ? Theme.Text : Theme.Accent;
        Icons.Draw(g, IconKind.Save, iconRect, iconInk, 1.5f);

        TextRenderer.DrawText(
            g,
            _title,
            _titleFont ?? Font,
            _titleRect,
            Theme.Text,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        TextRenderer.DrawText(
            g,
            _description,
            _descFont ?? Font,
            _descRect,
            Theme.TextMuted,
            TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);

        ThemePainter.DrawRounded(g, new Rectangle(0, 0, w - 1, h - 1), S(CardRadius), Theme.AboutCardBorder, 1f);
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
        _descFont = new Font("Segoe UI", 12.2f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
        _buttonFont = new Font("Segoe UI Semibold", 11.8f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);

        _discardButton.Font = _buttonFont;
        _cancelButton.Font = _buttonFont;
        _saveButton.Font = _buttonFont;
    }

    private void DisposeFonts()
    {
        _titleFont?.Dispose();
        _descFont?.Dispose();
        _buttonFont?.Dispose();
        _titleFont = null;
        _descFont = null;
        _buttonFont = null;
    }

    private void RebuildLayout()
    {
        var pad = S(SidePad);
        var btnH = S(34);
        var gap = S(8);
        var discardW = Math.Max(S(102), _discardButton.MeasureWidth(_scale));
        var cancelW = Math.Max(S(100), _cancelButton.MeasureWidth(_scale));
        var saveW = Math.Max(S(120), _saveButton.MeasureWidth(_scale));
        var minFooterW = pad * 2 + discardW + S(16) + cancelW + gap + saveW;
        var width = Math.Max(S(LogicalWidth), minFooterW);
        var innerW = width - pad * 2;

        var badgeSize = S(34);
        _badgeRect = new Rectangle(pad, S(24), badgeSize, badgeSize);
        var textX = _badgeRect.Right + S(14);
        var textW = Math.Max(80, width - pad - textX);
        _titleRect = new Rectangle(textX, S(24), textW, S(28));

        var descMeasured = MeasureTextAccurate(
            _description,
            _descFont!,
            TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix,
            textW);
        var descH = Math.Max(S(24), descMeasured.Height + S(4));
        _descRect = new Rectangle(textX, _titleRect.Bottom + S(6), textW, descH);

        var bodyBottom = Math.Max(_badgeRect.Bottom, _descRect.Bottom) + S(24);
        var footerH = S(FooterHeight);
        var totalHeight = bodyBottom + footerH;

        var sizeChanged = ClientSize.Width != width || ClientSize.Height != totalHeight;
        ClientSize = new Size(width, totalHeight);
        _footer.Height = footerH;
        var btnTop = (footerH - btnH) / 2;
        _discardButton.Bounds = new Rectangle(pad, btnTop, discardW, btnH);
        _saveButton.Bounds = new Rectangle(width - pad - saveW, btnTop, saveW, btnH);
        _cancelButton.Bounds = new Rectangle(_saveButton.Left - gap - cancelW, btnTop, cancelW, btnH);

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
