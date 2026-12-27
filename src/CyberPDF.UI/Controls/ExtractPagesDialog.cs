using System.Drawing.Drawing2D;
using System.Globalization;
using System.Runtime.InteropServices;
using CyberPDF.Common.I18n;
using CyberPDF.Common.Settings;
using CyberPDF.Core.Documents;
using CyberPDF.UI.Services;
using CyberPDF.UI.Theming;

namespace CyberPDF.UI.Controls;

/// <summary>Quick-select page range presets exposed in <see cref="ExtractPagesDialog"/>.</summary>
public enum ExtractRangePreset
{
    Current,
    Odd,
    Even,
    All,
    Invert,
}

/// <summary>
/// Frameless suite-style modal for extracting one or more 1-based pages or
/// ranges (for example <c>1-3, 5</c>) from the active PDF into a new file.
/// </summary>
public sealed class ExtractPagesDialog : Form
{
    private const int LogicalWidth = 460;
    private const int CardRadius = 14;
    private const int SidePad = 24;
    private const int FooterHeight = 60;

    private readonly int _pageCount;
    private readonly int _currentPageOneBased;
    private readonly string _title;
    private readonly string _subtitle;

    private readonly UndoableTextBox _rangeBox = new();
    private readonly BufferedPanel _rangeFrame = new();
    private readonly PresetChipButton[] _presetChips;
    private readonly Label _rangeLabel = new();
    private readonly Label _statusLabel = new();
    private readonly Label _openAfterLabel = new();
    private readonly SettingsDialog.SettingsToggleSwitch _openAfterToggle = new();
    private readonly BufferedPanel _footer = new();
    private readonly KeyHintButton _cancelButton = new();
    private readonly KeyHintButton _saveButton = new();

    private Font? _titleFont;
    private Font? _subtitleFont;
    private Font? _labelFont;
    private Font? _inputFont;
    private Font? _chipFont;
    private Font? _statusFont;
    private Font? _buttonFont;

    private float _scale = 1f;
    private bool _scaleInitialized;
    private bool _rangeValid;

    private Rectangle _badgeRect;
    private Rectangle _titleRect;
    private Rectangle _subtitleRect;

    public ExtractPagesDialog(int pageCount, int? initialPageZeroBased = null, bool openAfterSave = true)
    {
        _pageCount = Math.Max(1, pageCount);
        _currentPageOneBased = initialPageZeroBased is int p && p >= 0 && p < _pageCount ? p + 1 : 1;
        _title = Strings.Get("ExtractPagesTitle");
        _subtitle = Strings.Format("ExtractPagesSubtitle", _pageCount);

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

        _rangeLabel.Text = Strings.Get("ExtractPagesRangeLabel");
        _rangeLabel.BackColor = Theme.Bg;
        _rangeLabel.ForeColor = Theme.Text;
        _rangeLabel.AutoSize = false;
        _rangeLabel.TextAlign = ContentAlignment.MiddleLeft;
        Controls.Add(_rangeLabel);

        _rangeBox.BorderStyle = BorderStyle.None;
        _rangeBox.BackColor = Theme.Surface;
        _rangeBox.ForeColor = Theme.Text;
        _rangeBox.PlaceholderText = Strings.Get("MergePageRangePlaceholder");
        _rangeBox.AccessibleName = Strings.Get("ExtractPagesRangeLabel");
        if (initialPageZeroBased is int pageIdx && pageIdx >= 0 && pageIdx < _pageCount)
        {
            _rangeBox.Text = (pageIdx + 1).ToString(CultureInfo.InvariantCulture);
        }
        _rangeBox.TextChanged += (_, _) => ValidateRange();
        _rangeBox.GotFocus += (_, _) => _rangeFrame.Invalidate();
        _rangeBox.LostFocus += (_, _) => _rangeFrame.Invalidate();

        _rangeFrame.BackColor = Theme.Surface;
        _rangeFrame.Paint += (_, e) =>
        {
            var g = e.Graphics;
            ThemePainter.PrepareHighQuality(g);
            var rect = new Rectangle(0, 0, Math.Max(1, _rangeFrame.Width - 1), Math.Max(1, _rangeFrame.Height - 1));
            var borderColor = _rangeBox.Focused
                ? (_rangeValid || string.IsNullOrWhiteSpace(_rangeBox.Text) ? Theme.Accent : Theme.DangerHover)
                : (!_rangeValid && !string.IsNullOrWhiteSpace(_rangeBox.Text) ? Theme.DangerHover : Theme.BorderStrong);
            ThemePainter.FillRounded(g, rect, S(8), Theme.Surface);
            ThemePainter.DrawRounded(g, rect, S(8), borderColor, _rangeBox.Focused ? 1.5f : 1f);
        };
        _rangeFrame.Controls.Add(_rangeBox);
        Controls.Add(_rangeFrame);

        _presetChips =
        [
            CreatePresetChip(ExtractRangePreset.Current, Strings.Get("ExtractPresetCurrent"), enabled: true),
            CreatePresetChip(ExtractRangePreset.Odd, Strings.Get("ExtractPresetOdd"), enabled: true),
            CreatePresetChip(ExtractRangePreset.Even, Strings.Get("ExtractPresetEven"), enabled: _pageCount >= 2),
            CreatePresetChip(ExtractRangePreset.All, Strings.Get("ExtractPresetAll"), enabled: true),
            CreatePresetChip(ExtractRangePreset.Invert, Strings.Get("ExtractPresetInvert"), enabled: true),
        ];
        foreach (var chip in _presetChips)
        {
            Controls.Add(chip);
        }

        _statusLabel.BackColor = Theme.Bg;
        _statusLabel.ForeColor = Theme.TextMuted;
        _statusLabel.AutoSize = false;
        _statusLabel.TextAlign = ContentAlignment.TopLeft;
        Controls.Add(_statusLabel);

        _openAfterLabel.Text = Strings.Get("ExtractPagesOpenAfterSave");
        _openAfterLabel.BackColor = Theme.Bg;
        _openAfterLabel.ForeColor = Theme.Text;
        _openAfterLabel.AutoSize = false;
        _openAfterLabel.TextAlign = ContentAlignment.MiddleLeft;
        _openAfterLabel.Cursor = Cursors.Hand;
        _openAfterLabel.Click += (_, _) => _openAfterToggle.PerformClick();
        Controls.Add(_openAfterLabel);

        _openAfterToggle.Checked = openAfterSave;
        _openAfterToggle.BackColor = Theme.Bg;
        _openAfterToggle.AccessibleName = Strings.Get("ExtractPagesOpenAfterSave");
        Controls.Add(_openAfterToggle);

        _cancelButton.Text = Strings.Get("TabsCancel");
        _cancelButton.KeyLabel = "Esc";
        _cancelButton.AccessibleName = _cancelButton.Text;
        _cancelButton.Click += (_, _) =>
        {
            DialogResult = DialogResult.Cancel;
            Close();
        };

        _saveButton.Text = Strings.Get("ExtractPagesSaveButton");
        _saveButton.Icon = IconKind.PageExtract;
        _saveButton.KeyLabel = "↵";
        _saveButton.AccessibleName = _saveButton.Text;
        _saveButton.Click += (_, _) => TryAccept();

        _footer.Dock = DockStyle.Bottom;
        _footer.BackColor = Theme.AboutFooterBg;
        _footer.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.Border, 1f);
            e.Graphics.DrawLine(pen, 0, 0, _footer.Width, 0);
        };
        _footer.Controls.Add(_cancelButton);
        _footer.Controls.Add(_saveButton);
        Controls.Add(_footer);

        _scale = ResolveInitialScale();
        RebuildFonts();
        ValidateRange();
        RebuildLayout();
    }

    public string SelectedRange { get; private set; } = string.Empty;

    public bool OpenAfterSave => _openAfterToggle.Checked;

    public static string BuildPresetRange(ExtractRangePreset preset, int pageCount, int currentPageOneBased)
    {
        var count = Math.Max(1, pageCount);
        var current = Math.Clamp(currentPageOneBased, 1, count);
        return preset switch
        {
            ExtractRangePreset.Current => current.ToString(CultureInfo.InvariantCulture),
            ExtractRangePreset.All => count <= 1 ? "1" : string.Create(CultureInfo.InvariantCulture, $"1-{count}"),
            ExtractRangePreset.Odd => string.Join(
                ", ",
                Enumerable.Range(1, count).Where(p => p % 2 == 1).Select(p => p.ToString(CultureInfo.InvariantCulture))),
            ExtractRangePreset.Even => count < 2
                ? string.Empty
                : string.Join(
                    ", ",
                    Enumerable.Range(1, count).Where(p => p % 2 == 0).Select(p => p.ToString(CultureInfo.InvariantCulture))),
            _ => string.Empty,
        };
    }

    internal string RangeTextForTest
    {
        get => _rangeBox.Text;
        set => _rangeBox.Text = value;
    }

    internal bool IsSaveEnabledForTest => _saveButton.Enabled;

    internal string ValidationTextForTest => _statusLabel.Text;

    internal bool IsEvenPresetEnabledForTest => _presetChips.First(c => c.Preset == ExtractRangePreset.Even).Enabled;

    internal bool IsInvertPresetEnabledForTest => _presetChips.First(c => c.Preset == ExtractRangePreset.Invert).Enabled;

    internal void SelectPresetForTest(ExtractRangePreset preset) => ApplyPreset(preset);

    internal void InvertSelectionForTest() => ApplyPreset(ExtractRangePreset.Invert);

    internal bool IsPresetActiveForTest(ExtractRangePreset preset) => _presetChips.First(c => c.Preset == preset).IsActive;

    private PresetChipButton CreatePresetChip(ExtractRangePreset preset, string text, bool enabled)
    {
        var chip = new PresetChipButton(preset, text)
        {
            Enabled = enabled,
            AccessibleName = text,
            AccessibleRole = AccessibleRole.PushButton,
        };
        chip.Click += (_, _) => ApplyPreset(preset);
        return chip;
    }

    private void ApplyPreset(ExtractRangePreset preset)
    {
        var value = preset == ExtractRangePreset.Invert
            ? PdfPageRangeParser.InvertRange(_rangeBox.Text, _pageCount)
            : BuildPresetRange(preset, _pageCount, _currentPageOneBased);
        if (string.IsNullOrEmpty(value))
        {
            return;
        }
        _rangeBox.Text = value;
        _rangeBox.SelectionStart = _rangeBox.TextLength;
        _rangeBox.SelectionLength = 0;
    }

    private void SyncPresetActiveStates()
    {
        if (_presetChips is null)
        {
            return;
        }
        var currentNormalized = _rangeValid ? SelectedRange : string.Empty;
        var inverted = _rangeValid ? PdfPageRangeParser.InvertRange(_rangeBox.Text, _pageCount) : string.Empty;
        foreach (var chip in _presetChips)
        {
            if (chip.Preset == ExtractRangePreset.Invert)
            {
                chip.IsActive = false;
                chip.Enabled = _rangeValid && !string.IsNullOrEmpty(inverted);
                continue;
            }
            var presetRaw = BuildPresetRange(chip.Preset, _pageCount, _currentPageOneBased);
            var presetNormalized = string.IsNullOrEmpty(presetRaw)
                ? string.Empty
                : PdfPageRangeParser.Parse(presetRaw, _pageCount).NormalizedRange ?? string.Empty;
            chip.IsActive = _rangeValid && !string.IsNullOrEmpty(presetNormalized)
                && string.Equals(currentNormalized, presetNormalized, StringComparison.Ordinal);
        }
    }

    private void ValidateRange()
    {
        var raw = _rangeBox.Text;
        if (string.IsNullOrWhiteSpace(raw))
        {
            _rangeValid = false;
            SelectedRange = string.Empty;
            _statusLabel.ForeColor = Theme.TextMuted;
            _statusLabel.Text = Strings.Format("ExtractPagesRangeHint", _pageCount);
            _saveButton.Enabled = false;
            SyncPresetActiveStates();
            _rangeFrame.Invalidate();
            return;
        }

        var parsed = PdfPageRangeParser.Parse(raw, _pageCount);
        if (!parsed.IsValid || string.IsNullOrWhiteSpace(parsed.NormalizedRange))
        {
            _rangeValid = false;
            SelectedRange = string.Empty;
            _statusLabel.ForeColor = Theme.DangerHover;
            _statusLabel.Text = Strings.Get("MergePageRangeInvalid");
            _saveButton.Enabled = false;
            SyncPresetActiveStates();
            _rangeFrame.Invalidate();
            return;
        }

        _rangeValid = true;
        SelectedRange = parsed.NormalizedRange;
        _statusLabel.ForeColor = Theme.TextMuted;
        _statusLabel.Text = Strings.Format(
            "ExtractPagesCountPreview",
            parsed.SelectedPageCount ?? 1,
            _pageCount,
            PdfPageRangeParser.FormatPreviewSummary(parsed.NormalizedRange));
        _saveButton.Enabled = true;
        SyncPresetActiveStates();
        _rangeFrame.Invalidate();
    }

    private void TryAccept()
    {
        ValidateRange();
        if (!_rangeValid || string.IsNullOrWhiteSpace(SelectedRange))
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
        _rangeBox.Focus();
        _rangeBox.SelectAll();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape)
        {
            DialogResult = DialogResult.Cancel;
            Close();
            return true;
        }
        if (keyData == Keys.Enter
            && ActiveControl is not KeyHintButton
            && ActiveControl is not SettingsDialog.SettingsToggleSwitch
            && ActiveControl is not PresetChipButton)
        {
            if (_saveButton.Enabled)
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
        Icons.Draw(g, IconKind.PageExtract, iconRect, iconInk, 1.5f);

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
        _labelFont?.Dispose();
        _inputFont?.Dispose();
        _chipFont?.Dispose();
        _statusFont?.Dispose();
        _buttonFont?.Dispose();

        _titleFont = new Font("Segoe UI", 12.5f * _scale, FontStyle.Bold, GraphicsUnit.Pixel);
        _subtitleFont = new Font("Segoe UI", 9.5f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
        _labelFont = new Font("Segoe UI", 9.5f * _scale, FontStyle.Bold, GraphicsUnit.Pixel);
        _inputFont = new Font("Segoe UI", 10.5f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
        _chipFont = new Font("Segoe UI", 8.8f * _scale, FontStyle.Bold, GraphicsUnit.Pixel);
        _statusFont = new Font("Segoe UI", 8.8f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
        _buttonFont = new Font("Segoe UI", 9.5f * _scale, FontStyle.Bold, GraphicsUnit.Pixel);

        _rangeLabel.Font = _labelFont;
        _rangeBox.Font = _inputFont;
        foreach (var chip in _presetChips)
        {
            chip.Font = _chipFont;
            chip.ScaleFactor = _scale;
        }
        _statusLabel.Font = _statusFont;
        _openAfterLabel.Font = _subtitleFont;
        _cancelButton.Font = _buttonFont;
        _saveButton.Font = _buttonFont;
        _openAfterToggle.ScaleFactor = _scale;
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
        _subtitleRect = new Rectangle(textX, S(43), textW, S(20));

        var y = S(82);
        _rangeLabel.Bounds = new Rectangle(padX, y, innerW, S(20));
        y += S(24);

        var frameH = S(36);
        _rangeFrame.Bounds = new Rectangle(padX, y, innerW, frameH);
        var boxH = Math.Max(S(18), _rangeBox.PreferredHeight);
        _rangeBox.Bounds = new Rectangle(S(10), (frameH - boxH) / 2, Math.Max(S(40), innerW - S(20)), boxH);
        y += frameH + S(10);

        var chipH = S(26);
        var chipGap = S(6);
        var chipRowGap = S(6);
        var chipX = padX;
        var chipY = y;
        foreach (var chip in _presetChips)
        {
            var chipW = Math.Min(innerW, chip.MeasureWidth(_scale));
            if (chipX > padX && chipX + chipW > padX + innerW)
            {
                chipX = padX;
                chipY += chipH + chipRowGap;
            }
            chip.Bounds = new Rectangle(chipX, chipY, chipW, chipH);
            chipX += chipW + chipGap;
        }
        y = chipY + chipH + S(10);

        var statusH = S(34);
        _statusLabel.Bounds = new Rectangle(padX, y, innerW, statusH);
        y += statusH + S(6);

        var toggleRowH = S(30);
        var toggleW = S(42);
        var toggleH = S(24);
        _openAfterLabel.Bounds = new Rectangle(padX, y, Math.Max(S(80), innerW - toggleW - S(12)), toggleRowH);
        _openAfterToggle.Bounds = new Rectangle(padX + innerW - toggleW, y + (toggleRowH - toggleH) / 2, toggleW, toggleH);
        y += toggleRowH + S(18);

        var footerH = S(FooterHeight);
        var totalH = y + footerH;
        ClientSize = new Size(w, totalH);
        _footer.Height = footerH;

        var btnH = S(34);
        var btnY = (footerH - btnH) / 2;
        var saveW = Math.Max(S(112), _saveButton.MeasureWidth(_scale));
        var cancelW = Math.Max(S(88), _cancelButton.MeasureWidth(_scale));
        _saveButton.Bounds = new Rectangle(w - padX - saveW, btnY, saveW, btnH);
        _cancelButton.Bounds = new Rectangle(_saveButton.Left - S(10) - cancelW, btnY, cancelW, btnH);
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
            _labelFont?.Dispose();
            _inputFont?.Dispose();
            _chipFont?.Dispose();
            _statusFont?.Dispose();
            _buttonFont?.Dispose();
        }
        base.Dispose(disposing);
    }

    private sealed class PresetChipButton : Control
    {
        private bool _isActive;
        private bool _hovered;
        private bool _pressed;

        public PresetChipButton(ExtractRangePreset preset, string text)
        {
            Preset = preset;
            Text = text;
            TabStop = true;
            Cursor = Cursors.Hand;
            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw
                | ControlStyles.UserPaint
                | ControlStyles.Selectable,
                true);
        }

        public ExtractRangePreset Preset { get; }

        public float ScaleFactor { get; set; } = 1f;

        public bool IsActive
        {
            get => _isActive;
            set
            {
                if (_isActive == value) return;
                _isActive = value;
                Invalidate();
            }
        }

        public int MeasureWidth(float scale)
        {
            var textW = TextRenderer.MeasureText(
                Text,
                Font,
                Size.Empty,
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
            return Math.Max((int)Math.Round(54 * scale), textW + (int)Math.Round(22 * scale));
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _hovered = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hovered = false;
            _pressed = false;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && Enabled)
            {
                _pressed = true;
                Focus();
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _pressed = false;
            Invalidate();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (Enabled && e.KeyCode is Keys.Space or Keys.Enter)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                OnClick(EventArgs.Empty);
            }
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            ThemePainter.PrepareHighQuality(g);
            using var bg = new SolidBrush(Theme.Bg);
            g.FillRectangle(bg, ClientRectangle);

            var rect = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
            var radius = Math.Max(4, (int)Math.Round(7 * ScaleFactor));

            Color fill;
            Color border;
            Color ink;
            if (!Enabled)
            {
                fill = Theme.Surface;
                border = Theme.Border;
                ink = Theme.TextMuted;
            }
            else if (_isActive)
            {
                fill = Theme.Selection;
                border = Theme.Accent;
                ink = Theme.Accent;
            }
            else if (_pressed)
            {
                fill = Theme.Pressed;
                border = Theme.BorderStrong;
                ink = Theme.Text;
            }
            else if (_hovered)
            {
                fill = Theme.Hover;
                border = Theme.BorderStrong;
                ink = Theme.Text;
            }
            else
            {
                fill = Theme.SurfaceAlt;
                border = Theme.Border;
                ink = Theme.TextMuted;
            }

            ThemePainter.FillRounded(g, rect, radius, fill);
            ThemePainter.DrawRounded(g, rect, radius, Focused ? Theme.Accent : border, Focused ? 1.5f : 1f);
            TextRenderer.DrawText(
                g,
                Text,
                Font,
                ClientRectangle,
                ink,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        }
    }
}
