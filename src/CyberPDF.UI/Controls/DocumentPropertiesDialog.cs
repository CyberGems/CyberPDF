using System.Drawing.Drawing2D;
using System.Globalization;
using System.Runtime.InteropServices;
using CyberPDF.Common.I18n;
using CyberPDF.Common.Settings;
using CyberPDF.Core.Documents;
using CyberPDF.UI.Services;
using CyberPDF.UI.Theming;

namespace CyberPDF.UI.Controls;

/// <summary>
/// Frameless suite-style modal displaying PDF metadata, file size, page count,
/// and physical dimensions grouped into rounded cards with monitor-DPI pixel
/// scaling and synchronized modal backdrop reveal.
/// </summary>
public sealed class DocumentPropertiesDialog : Form
{
    private const int DesignWidth = 520;
    private const int CardRadius = 14;
    private const int HeaderHeight = 62;
    private const int FooterHeight = 56;
    private const int BodyPaddingX = 20;
    private const int BodyPaddingY = 16;
    private const int CardGap = 12;
    private const int CardRadiusPx = 12;
    private const int RowHeight = 30;
    private const int LabelColumnWidth = 140;

    private readonly BufferedPanel _header = new();
    private readonly Label _titleLabel = new();
    private readonly Label _subtitleLabel = new();
    private readonly CloseIconButton _closeButton = new();
    private readonly BufferedPanel _body = new();
    private readonly BufferedPanel _footer = new();
    private readonly KeyHintButton _okButton = new();

    private readonly List<(Label Key, Label Value, int CardIndex, int RowIndex)> _rows = [];
    private readonly string _fileName;

    private Font? _titleFont;
    private Font? _subtitleFont;
    private Font? _rowKeyFont;
    private Font? _rowValueFont;
    private Font? _buttonFont;

    private Rectangle _card1Logical;
    private Rectangle _card2Logical;
    private float _scale = 1f;
    private bool _scaleInitialized;
    private bool _cloaked;

    public DocumentPropertiesDialog(PdfDocument document, PdfMetadata metadata, string? filePath)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(metadata);

        _fileName = string.IsNullOrEmpty(filePath) ? Strings.Get("PropNone") : Path.GetFileName(filePath);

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
        AccessibleName = Strings.Get("DocumentProperties");

        _scale = ResolveInitialScale();

        SuspendLayout();
        BuildHeader();
        BuildBody(document, metadata, filePath);
        BuildFooter();

        Controls.Add(_body);
        Controls.Add(_header);
        Controls.Add(_footer);

        RebuildFonts();
        RebuildLayout();
        ResumeLayout(false);
    }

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
        _rowKeyFont = new Font("Segoe UI Semibold", 11.5f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
        _rowValueFont = new Font("Segoe UI", 11.5f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
        _buttonFont = new Font("Segoe UI Semibold", 12f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);

        _titleLabel.Font = _titleFont;
        _subtitleLabel.Font = _subtitleFont;
        _closeButton.ScaleFactor = _scale;
        _okButton.Font = _buttonFont;
        foreach (var (key, value, _, _) in _rows)
        {
            key.Font = _rowKeyFont;
            value.Font = _rowValueFont;
        }
    }

    private void DisposeFonts()
    {
        _titleFont?.Dispose();
        _subtitleFont?.Dispose();
        _rowKeyFont?.Dispose();
        _rowValueFont?.Dispose();
        _buttonFont?.Dispose();
        _titleFont = null;
        _subtitleFont = null;
        _rowKeyFont = null;
        _rowValueFont = null;
        _buttonFont = null;
    }

    private void RebuildLayout()
    {
        const int cardW = DesignWidth - BodyPaddingX * 2 - 2;
        _card1Logical = new Rectangle(BodyPaddingX, BodyPaddingY, cardW, 4 * RowHeight + 8);
        _card2Logical = new Rectangle(BodyPaddingX, _card1Logical.Bottom + CardGap, cardW, 5 * RowHeight + 8);
        var bodyLogicalH = _card2Logical.Bottom + BodyPaddingY;
        var designH = HeaderHeight + bodyLogicalH + FooterHeight + 2;

        Padding = new Padding(1);
        var width = S(DesignWidth);
        var height = S(designH);
        var sizeChanged = ClientSize.Width != width || ClientSize.Height != height;
        ClientSize = new Size(width, height);

        _header.Height = S(HeaderHeight);
        LayoutHeader();

        _footer.Height = S(FooterHeight);
        LayoutFooter();

        LayoutRows();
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
        var btnW = Math.Max(S(102), _okButton.MeasureWidth(_scale));
        var btnH = S(34);
        _okButton.Bounds = new Rectangle(
            Math.Max(S(12), _footer.ClientSize.Width - S(BodyPaddingX) - btnW),
            (_footer.ClientSize.Height - btnH) / 2,
            btnW,
            btnH);
    }

    private void LayoutRows()
    {
        foreach (var (key, value, cardIndex, rowIndex) in _rows)
        {
            var card = cardIndex == 0 ? _card1Logical : _card2Logical;
            var y = card.Y + 4 + rowIndex * RowHeight;
            var keyX = card.X + 14;
            var valX = keyX + LabelColumnWidth + 10;
            var valW = Math.Max(80, card.Right - 14 - valX);
            key.Bounds = S(new Rectangle(keyX, y + 1, LabelColumnWidth, RowHeight - 2));
            value.Bounds = S(new Rectangle(valX, y + 1, valW, RowHeight - 2));
        }
    }

    private void BuildHeader()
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
            Icons.Draw(g, IconKind.Info, iconRect, Theme.CurrentTheme == AppTheme.Gray ? Theme.Text : Theme.Accent, 1.45f);

            using var pen = new Pen(Theme.Border);
            g.DrawLine(pen, 0, h - 1, w, h - 1);
        };

        _titleLabel.AutoSize = false;
        _titleLabel.AutoEllipsis = true;
        _titleLabel.UseMnemonic = false;
        _titleLabel.BackColor = Color.Transparent;
        _titleLabel.ForeColor = Theme.Text;
        _titleLabel.TextAlign = ContentAlignment.MiddleLeft;
        _titleLabel.Text = Strings.Get("DocumentProperties");
        _titleLabel.MouseDown += TitleBarMouseDown;

        _subtitleLabel.AutoSize = false;
        _subtitleLabel.AutoEllipsis = true;
        _subtitleLabel.UseMnemonic = false;
        _subtitleLabel.BackColor = Color.Transparent;
        _subtitleLabel.ForeColor = Theme.TextMuted;
        _subtitleLabel.TextAlign = ContentAlignment.MiddleLeft;
        _subtitleLabel.Text = _fileName;
        _subtitleLabel.MouseDown += TitleBarMouseDown;

        _closeButton.GlyphSize = 12;
        _closeButton.AccessibleName = Strings.Get("CloseWindow");
        _closeButton.Click += (_, _) => Close();

        _header.Controls.Add(_titleLabel);
        _header.Controls.Add(_subtitleLabel);
        _header.Controls.Add(_closeButton);
    }

    private void BuildBody(PdfDocument document, PdfMetadata metadata, string? filePath)
    {
        _body.Dock = DockStyle.Fill;
        _body.BackColor = Theme.Bg;
        _body.Paint += (_, e) =>
        {
            var g = e.Graphics;
            ThemePainter.PrepareHighQuality(g);
            PaintCard(g, _card1Logical, 4);
            PaintCard(g, _card2Logical, 5);
        };

        var none = Strings.Get("PropNone");
        var fileSizeText = none;
        if (!string.IsNullOrEmpty(filePath) && File.Exists(filePath))
        {
            fileSizeText = FormatBytes(new FileInfo(filePath).Length);
        }

        var pageSizeText = none;
        if (document.PageCount > 0)
        {
            var size = document.GetPageSize(0);
            var mmW = size.Width * 25.4 / 72.0;
            var mmH = size.Height * 25.4 / 72.0;
            var inW = size.Width / 72.0;
            var inH = size.Height / 72.0;
            pageSizeText = string.Create(
                CultureInfo.CurrentCulture,
                $"{mmW:F0} × {mmH:F0} mm ({inW:F1} × {inH:F1} in)");
        }

        var card1 = new (string Label, string Value)[]
        {
            (Strings.Get("PropFile"), string.IsNullOrEmpty(filePath) ? none : filePath),
            (Strings.Get("PropSize"), fileSizeText),
            (Strings.Get("PropPages"), document.PageCount.ToString(CultureInfo.CurrentCulture)),
            (Strings.Get("PropPageDimensions"), pageSizeText),
        };
        var card2 = new (string Label, string Value)[]
        {
            (Strings.Get("PropTitle"), string.IsNullOrWhiteSpace(metadata.Title) ? none : metadata.Title),
            (Strings.Get("PropAuthor"), string.IsNullOrWhiteSpace(metadata.Author) ? none : metadata.Author),
            (Strings.Get("PropSubject"), string.IsNullOrWhiteSpace(metadata.Subject) ? none : metadata.Subject),
            (Strings.Get("PropCreator"), string.IsNullOrWhiteSpace(metadata.Creator) ? none : metadata.Creator),
            (Strings.Get("PropProducer"), string.IsNullOrWhiteSpace(metadata.Producer) ? none : metadata.Producer),
        };

        AddCardRows(card1, 0);
        AddCardRows(card2, 1);
    }

    private void AddCardRows((string Label, string Value)[] items, int cardIndex)
    {
        for (var i = 0; i < items.Length; i++)
        {
            var key = new Label
            {
                Text = items[i].Label,
                ForeColor = Theme.TextMuted,
                BackColor = Theme.Surface,
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true,
                UseMnemonic = false,
            };
            var value = new Label
            {
                Text = items[i].Value,
                ForeColor = Theme.Text,
                BackColor = Theme.Surface,
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true,
                UseMnemonic = false,
            };
            _rows.Add((key, value, cardIndex, i));
            _body.Controls.Add(key);
            _body.Controls.Add(value);
        }
    }

    private void PaintCard(Graphics g, Rectangle logical, int rowCount)
    {
        var rect = S(logical);
        rect = new Rectangle(rect.X, rect.Y, Math.Max(1, rect.Width - 1), Math.Max(1, rect.Height - 1));
        var radius = S(CardRadiusPx);
        ThemePainter.FillRounded(g, rect, radius, Theme.Surface);
        ThemePainter.DrawRounded(g, rect, radius, Theme.Border, 1f);

        using var pen = new Pen(Theme.Border, 1f);
        for (var i = 1; i < rowCount; i++)
        {
            var y = S(logical.Y + 4 + i * RowHeight);
            g.DrawLine(pen, rect.Left + S(14), y, rect.Right - S(14), y);
        }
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

        _okButton.Text = Strings.Get("Accept");
        _okButton.KeyLabel = "↵";
        _okButton.AccessibleName = Strings.Get("Accept");
        _okButton.Click += (_, _) => Close();
        _footer.Controls.Add(_okButton);
    }

    private static string FormatBytes(long bytes)
    {
        if (bytes < 1024)
        {
            return $"{bytes} B";
        }
        if (bytes < 1024 * 1024)
        {
            return $"{bytes / 1024.0:F1} KB";
        }
        return $"{bytes / (1024.0 * 1024.0):F2} MB";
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
        if (e.KeyCode is Keys.Escape or Keys.Enter)
        {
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
