using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using CyberPDF.Common.I18n;
using CyberPDF.Common.Settings;
using CyberPDF.UI.Services;
using CyberPDF.UI.Theming;

namespace CyberPDF.UI.Controls;

/// <summary>
/// Frameless suite-style modal for exporting local annotations as Markdown.
/// Each annotation type has its own toggle so a reader can share highlights
/// only, bookmarks only, or the full set without modifying the PDF.
/// </summary>
public sealed class ExportAnnotationsDialog : Form
{
    private const int LogicalWidth = 460;
    private const int CardRadius = 14;
    private const int SidePad = 24;
    private const int FooterHeight = 60;

    private readonly string _title;
    private readonly string _subtitle;
    private readonly string _formatHint;
    private readonly int _highlightCount;
    private readonly int _bookmarkCount;

    private readonly Label _highlightsLabel = new();
    private readonly Label _bookmarksLabel = new();
    private readonly Label _statusLabel = new();
    private readonly SettingsDialog.SettingsToggleSwitch _highlightsToggle = new();
    private readonly SettingsDialog.SettingsToggleSwitch _bookmarksToggle = new();
    private readonly BufferedPanel _footer = new();
    private readonly KeyHintButton _cancelButton = new();
    private readonly KeyHintButton _exportButton = new();

    private Font? _titleFont;
    private Font? _subtitleFont;
    private Font? _rowFont;
    private Font? _statusFont;
    private Font? _buttonFont;

    private float _scale = 1f;
    private bool _scaleInitialized;

    private Rectangle _badgeRect;
    private Rectangle _titleRect;
    private Rectangle _subtitleRect;

    public ExportAnnotationsDialog(string documentName, int highlightCount, int bookmarkCount)
    {
        _highlightCount = Math.Max(0, highlightCount);
        _bookmarkCount = Math.Max(0, bookmarkCount);
        var safeName = string.IsNullOrWhiteSpace(documentName) ? Strings.Get("AppTitle") : documentName.Trim();
        _title = Strings.Get("ExportAnnotationsTitle");
        _subtitle = Strings.Format("ExportAnnotationsSubtitle", safeName);
        _formatHint = Strings.Get("ExportAnnotationsFormatHint");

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

        ConfigureToggleRow(
            _highlightsToggle,
            _highlightsLabel,
            Strings.Format("ExportAnnotationsIncludeHighlights", _highlightCount),
            "ExportAnnotationsIncludeHighlights",
            _highlightCount > 0);
        ConfigureToggleRow(
            _bookmarksToggle,
            _bookmarksLabel,
            Strings.Format("ExportAnnotationsIncludeBookmarks", _bookmarkCount),
            "ExportAnnotationsIncludeBookmarks",
            _bookmarkCount > 0);

        _statusLabel.BackColor = Theme.Bg;
        _statusLabel.ForeColor = Theme.TextMuted;
        _statusLabel.AutoSize = false;
        _statusLabel.TextAlign = ContentAlignment.TopLeft;
        Controls.Add(_statusLabel);
        RefreshState();

        _cancelButton.Text = Strings.Get("TabsCancel");
        _cancelButton.KeyLabel = "Esc";
        _cancelButton.AccessibleName = _cancelButton.Text;
        _cancelButton.Click += (_, _) =>
        {
            DialogResult = DialogResult.Cancel;
            Close();
        };
        Controls.Add(_cancelButton);

        _exportButton.Text = Strings.Get("ExportAnnotationsExportButton");
        _exportButton.Icon = IconKind.Save;
        _exportButton.KeyLabel = "↵";
        _exportButton.AccessibleName = _exportButton.Text;
        _exportButton.Click += (_, _) => TryAccept();
        Controls.Add(_exportButton);

        _footer.Dock = DockStyle.Bottom;
        _footer.BackColor = Theme.AboutFooterBg;
        _footer.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.Border, 1f);
            e.Graphics.DrawLine(pen, 0, 0, _footer.Width, 0);
        };
        _footer.Controls.Add(_cancelButton);
        _footer.Controls.Add(_exportButton);
        Controls.Add(_footer);

        _scale = ResolveInitialScale();
        RebuildFonts();
        RebuildLayout();
    }

    public bool IncludeHighlights => _highlightsToggle.Checked;

    public bool IncludeBookmarks => _bookmarksToggle.Checked;

    internal bool IsExportEnabledForTest => _exportButton.Enabled;

    internal bool IsHighlightsToggleEnabledForTest => _highlightsToggle.Enabled;

    internal bool IsBookmarksToggleEnabledForTest => _bookmarksToggle.Enabled;

    internal string StatusTextForTest => _statusLabel.Text;

    internal void ToggleHighlightsForTest() => _highlightsToggle.PerformClick();

    internal void ToggleBookmarksForTest() => _bookmarksToggle.PerformClick();

    private void ConfigureToggleRow(
        SettingsDialog.SettingsToggleSwitch toggle,
        Label label,
        string text,
        string accessibleKey,
        bool available)
    {
        label.Text = text;
        label.BackColor = Theme.Bg;
        label.ForeColor = available ? Theme.Text : Theme.TextMuted;
        label.AutoSize = false;
        label.TextAlign = ContentAlignment.MiddleLeft;
        label.Cursor = available ? Cursors.Hand : Cursors.Default;
        label.Click += (_, _) =>
        {
            if (available)
            {
                toggle.PerformClick();
            }
        };
        Controls.Add(label);

        toggle.Checked = available;
        toggle.Enabled = available;
        toggle.BackColor = Theme.Bg;
        toggle.AccessibleName = Strings.Get(accessibleKey);
        toggle.Click += (_, _) =>
        {
            if (!toggle.Enabled)
            {
                return;
            }
            toggle.Checked = !toggle.Checked;
            RefreshState();
        };
        Controls.Add(toggle);
    }

    private void RefreshState()
    {
        var enabled = (IncludeHighlights && _highlightCount > 0)
            || (IncludeBookmarks && _bookmarkCount > 0);
        _statusLabel.Text = enabled
            ? _formatHint
            : Strings.Get("ExportAnnotationsSelectOne");
        _statusLabel.ForeColor = enabled ? Theme.TextMuted : Theme.DangerHover;
        _exportButton.Enabled = enabled;
        _exportButton.Invalidate();
    }

    private void TryAccept()
    {
        RefreshState();
        if (!_exportButton.Enabled)
        {
            return;
        }
        DialogResult = DialogResult.OK;
        Close();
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
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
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
        }
        if (_highlightsToggle.Enabled)
        {
            _highlightsToggle.Focus();
        }
        else if (_bookmarksToggle.Enabled)
        {
            _bookmarksToggle.Focus();
        }
        else
        {
            _cancelButton.Focus();
        }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape)
        {
            DialogResult = DialogResult.Cancel;
            Close();
            return true;
        }
        if (keyData == Keys.Enter && ActiveControl is not KeyHintButton)
        {
            if (_exportButton.Enabled)
            {
                TryAccept();
                return true;
            }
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
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);

        TextRenderer.DrawText(
            g,
            _subtitle,
            _subtitleFont ?? Font,
            _subtitleRect,
            Theme.TextMuted,
            TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);

        var borderRect = new Rectangle(0, 0, Math.Max(1, w - 1), Math.Max(1, h - 1));
        ThemePainter.DrawRounded(g, borderRect, S(CardRadius), Theme.AboutCardBorder, 1.25f);
    }

    private void RebuildFonts()
    {
        _titleFont?.Dispose();
        _subtitleFont?.Dispose();
        _rowFont?.Dispose();
        _statusFont?.Dispose();
        _buttonFont?.Dispose();

        _titleFont = new Font("Segoe UI", 12.5f * _scale, FontStyle.Bold, GraphicsUnit.Pixel);
        _subtitleFont = new Font("Segoe UI", 9.5f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
        _rowFont = new Font("Segoe UI Semibold", 10f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
        _statusFont = new Font("Segoe UI", 8.8f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
        _buttonFont = new Font("Segoe UI", 9.5f * _scale, FontStyle.Bold, GraphicsUnit.Pixel);

        _highlightsLabel.Font = _rowFont;
        _bookmarksLabel.Font = _rowFont;
        _statusLabel.Font = _statusFont;
        _cancelButton.Font = _buttonFont;
        _exportButton.Font = _buttonFont;
        _highlightsToggle.ScaleFactor = _scale;
        _bookmarksToggle.ScaleFactor = _scale;
    }

    private void RebuildLayout()
    {
        var w = S(LogicalWidth);
        var padX = S(SidePad);
        var innerW = w - padX * 2;

        var badgeSize = S(36);
        _badgeRect = new Rectangle(padX, S(22), badgeSize, badgeSize);
        var textX = _badgeRect.Right + S(12);
        var textW = Math.Max(S(120), w - padX - textX);
        _titleRect = new Rectangle(textX, S(20), textW, S(22));
        _subtitleRect = new Rectangle(textX, S(43), textW, S(36));

        var y = S(92);
        var toggleRowH = S(36);
        var toggleW = S(42);
        var toggleH = S(24);
        _highlightsLabel.Bounds = new Rectangle(padX, y, Math.Max(S(80), innerW - toggleW - S(12)), toggleRowH);
        _highlightsToggle.Bounds = new Rectangle(padX + innerW - toggleW, y + (toggleRowH - toggleH) / 2, toggleW, toggleH);
        y += toggleRowH + S(4);

        _bookmarksLabel.Bounds = new Rectangle(padX, y, Math.Max(S(80), innerW - toggleW - S(12)), toggleRowH);
        _bookmarksToggle.Bounds = new Rectangle(padX + innerW - toggleW, y + (toggleRowH - toggleH) / 2, toggleW, toggleH);
        y += toggleRowH + S(12);

        var statusH = S(40);
        _statusLabel.Bounds = new Rectangle(padX, y, innerW, statusH);
        y += statusH + S(16);

        var footerH = S(FooterHeight);
        var totalH = y + footerH;
        ClientSize = new Size(w, totalH);
        _footer.Height = footerH;

        var btnH = S(34);
        var btnY = (footerH - btnH) / 2;
        var exportW = Math.Max(S(112), _exportButton.MeasureWidth(_scale));
        var cancelW = Math.Max(S(88), _cancelButton.MeasureWidth(_scale));
        _exportButton.Bounds = new Rectangle(w - padX - exportW, btnY, exportW, btnH);
        _cancelButton.Bounds = new Rectangle(_exportButton.Left - S(10) - cancelW, btnY, cancelW, btnH);
    }

    private float ResolveInitialScale()
    {
        var screen = Owner is { IsDisposed: false }
            ? Screen.FromControl(Owner)
            : Screen.FromPoint(Cursor.Position);
        return TrayMenuChrome.ResolveMonitorScale(
            new Point(screen.Bounds.Left + screen.Bounds.Width / 2, screen.Bounds.Top + screen.Bounds.Height / 2),
            1f);
    }

    private float ResolveCurrentScale()
    {
        var center = new Point(Left + Width / 2, Top + Height / 2);
        return TrayMenuChrome.ResolveMonitorScale(center, DeviceDpi > 0 ? DeviceDpi / 96f : _scale);
    }

    private int S(int px) => Math.Max(1, (int)Math.Round(px * _scale));

    private void DragMouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left)
        {
            return;
        }
        ReleaseCapture();
        SendMessage(Handle, WmNcLButtonDown, new IntPtr(HtCaption), IntPtr.Zero);
    }

    private const int WmNcLButtonDown = 0xA1;
    private const int HtCaption = 0x2;

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _titleFont?.Dispose();
            _subtitleFont?.Dispose();
            _rowFont?.Dispose();
            _statusFont?.Dispose();
            _buttonFont?.Dispose();
        }
        base.Dispose(disposing);
    }
}
