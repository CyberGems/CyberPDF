using System.Drawing.Drawing2D;
using CyberPDF.Common.I18n;
using CyberPDF.Core.Documents;
using CyberPDF.Core.Rendering;
using CyberPDF.UI.Services;
using CyberPDF.UI.Theming;

namespace CyberPDF.UI.Controls;

/// <summary>
/// Frameless suite-style modal for selecting and ordering two or more PDFs to
/// merge into a single document via PDFium.
/// </summary>
public sealed class MergeDocumentsDialog : Form
{
    private const int DesignWidth = 580;
    private const int DesignHeight = 492;
    private const int CardRadius = 14;
    private const int HeaderHeight = 64;
    private const int FooterHeight = 58;
    private const int BodyPaddingX = 20;
    private const int BodyPaddingY = 14;
    private const int ListRowHeight = 54;
    private const int ListCardRadius = 10;

    private readonly PdfEngine _engine;
    private readonly List<string> _openTabPaths;
    private readonly List<MergeItem> _items = new();
    private readonly ThemedToolTip _toolTip = new();

    private readonly BufferedPanel _header = new();
    private readonly Label _titleLabel = new();
    private readonly Label _subtitleLabel = new();
    private readonly CloseIconButton _closeButton = new();

    private readonly BufferedPanel _body = new();
    private readonly ToolButton _addFilesButton = new();
    private readonly ToolButton _addTabsButton = new();
    private readonly Label _summaryLabel = new();
    private readonly BufferedPanel _listCard = new();
    private readonly ThinScrollBar _listScroll = new();
    private readonly Label _noteLabel = new();
    private readonly Label _openAfterLabel = new();
    private readonly SettingsDialog.SettingsToggleSwitch _openAfterToggle = new();

    private readonly BufferedPanel _footer = new();
    private readonly KeyHintButton _mergeButton = new();
    private readonly KeyHintButton _cancelButton = new();

    private Font? _titleFont;
    private Font? _subtitleFont;
    private Font? _controlFont;
    private Font? _rowTitleFont;
    private Font? _rowPathFont;
    private Font? _badgeFont;
    private Font? _noteFont;
    private Font? _buttonFont;

    private float _scale = 1f;
    private bool _scaleInitialized;
    private bool _rebuildingLayout;
    private bool _cloaked;
    private bool _dragOver;
    private int _scrollOffset;
    private int _hoveredRow = -1;
    private RowAction _hoveredAction = RowAction.None;

    private enum RowAction { None, Up, Down, Remove }

    private sealed class MergeItem
    {
        private bool _probed;
        public required string FilePath { get; init; }
        public int? PageCount { get; set; }
        public bool RequiresPassword { get; set; }
        public bool LoadFailed { get; set; }
        public bool Probed
        {
            get => Volatile.Read(ref _probed);
            set => Volatile.Write(ref _probed, value);
        }
    }

    public MergeDocumentsDialog(
        PdfEngine engine,
        IReadOnlyList<string> openTabPaths,
        IReadOnlyList<string>? initialPaths = null)
    {
        _engine = engine;
        _openTabPaths = openTabPaths
            .Where(p => !string.IsNullOrWhiteSpace(p) && File.Exists(p))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        MaximizeBox = false;
        AutoScaleMode = AutoScaleMode.None;
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        DoubleBuffered = true;
        AllowDrop = true;
        SetStyle(
            ControlStyles.AllPaintingInWmPaint
            | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.UserPaint
            | ControlStyles.ResizeRedraw,
            true);
        KeyPreview = true;
        AccessibleRole = AccessibleRole.Dialog;
        AccessibleName = Strings.Get("MergeDocumentsTitle");

        _scale = ResolveInitialScale();

        SuspendLayout();
        BuildHeader();
        BuildBody();
        BuildFooter();
        Controls.Add(_body);
        Controls.Add(_header);
        Controls.Add(_footer);

        RebuildFonts();
        RebuildLayout();
        ResumeLayout(false);

        DragEnter += OnFilesDragEnter;
        DragLeave += (_, _) => { _dragOver = false; _listCard.Invalidate(); };
        DragDrop += OnFilesDragDrop;

        if (initialPaths is { Count: > 0 })
        {
            AddFiles(initialPaths);
        }
        UpdateState();
    }

    public IReadOnlyList<string> SelectedPaths => _items.Select(i => i.FilePath).ToArray();

    public bool OpenMergedDocument => _openAfterToggle.Checked;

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
        var scaleChanged = Math.Abs(resolved - _scale) > 0.01f;
        _scale = resolved;
        // WinForms may scale child GraphicsUnit.Pixel fonts during handle/monitor
        // placement even when _scale already matches the target monitor. Reset
        // fonts and layout only when scale changed or a font actually drifted.
        if (scaleChanged || HasFontDrifted())
        {
            RebuildFonts();
            RebuildLayout();
        }
        UpdateSummary();
        _listCard.Invalidate();
        if (scaleChanged && Owner is { IsDisposed: false })
        {
            var ownerCenter = new Point(Owner.Left + Owner.Width / 2, Owner.Top + Owner.Height / 2);
            Location = new Point(ownerCenter.X - Width / 2, ownerCenter.Y - Height / 2);
        }
        TrayMenuChrome.ApplyWindowRounding(this, S(CardRadius));
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        var newScale = e.DeviceDpiNew > 0 ? e.DeviceDpiNew / 96f : ResolveCurrentScale();
        var scaleChanged = Math.Abs(newScale - _scale) > 0.01f;
        _scale = newScale;
        if (!scaleChanged && !HasFontDrifted())
        {
            return;
        }
        RebuildFonts();
        RebuildLayout();
        Invalidate(true);
    }

    private bool HasFontDrifted()
    {
        var expectedControl = 11.5f * _scale;
        var expectedButton = 12f * _scale;
        return Math.Abs((_addTabsButton.Font?.Size ?? 0f) - expectedControl) > 0.1f
            || Math.Abs((_mergeButton.Font?.Size ?? 0f) - expectedButton) > 0.1f;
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
        if (_mergeButton.Enabled)
        {
            _mergeButton.Focus();
        }
        else
        {
            _addFilesButton.Focus();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (ClientSize.Width > 1 && ClientSize.Height > 1)
        {
            ThemePainter.PrepareHighQuality(e.Graphics);
            ThemePainter.DrawRounded(
                e.Graphics,
                new Rectangle(0, 0, ClientSize.Width - 1, ClientSize.Height - 1),
                S(CardRadius),
                Theme.BorderStrong,
                1f);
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
        if (keyData == Keys.Enter && ActiveControl is not ToolButton && ActiveControl is not SettingsDialog.SettingsToggleSwitch && _mergeButton.Enabled)
        {
            DialogResult = DialogResult.OK;
            Close();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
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
            _toolTip.Dispose();
            DisposeFonts();
        }
        base.Dispose(disposing);
    }

    internal void AddFilesForTest(IReadOnlyList<string> paths) => AddFiles(paths);

    internal void MoveItemForTest(int index, int delta) => MoveItem(index, delta);

    internal void RemoveItemForTest(int index) => RemoveItem(index);

    private void AddFiles(IEnumerable<string> paths)
    {
        var added = new List<MergeItem>();
        foreach (var raw in paths)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                continue;
            }
            string full;
            try
            {
                full = Path.GetFullPath(raw);
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                continue;
            }
            if (!full.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) || !File.Exists(full))
            {
                continue;
            }
            if (_items.Any(i => string.Equals(i.FilePath, full, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            var item = new MergeItem { FilePath = full };
            _items.Add(item);
            added.Add(item);
        }

        if (added.Count == 0)
        {
            return;
        }

        UpdateState();
        foreach (var item in added)
        {
            var captured = item;
            _engine.ProbePageCount(captured.FilePath, null, (count, error) =>
            {
                if (IsDisposed)
                {
                    return;
                }
                captured.PageCount = count;
                captured.RequiresPassword = error is PdfOpenError.PasswordRequired or PdfOpenError.WrongPassword;
                captured.LoadFailed = count is null && !captured.RequiresPassword;
                captured.Probed = true;

                if (IsHandleCreated && !IsDisposed)
                {
                    try
                    {
                        BeginInvoke(() =>
                        {
                            if (!IsDisposed)
                            {
                                UpdateSummary();
                                _listCard.Invalidate();
                            }
                        });
                    }
                    catch (Exception ex) when (ex is ObjectDisposedException or InvalidOperationException)
                    {
                    }
                }
            });
        }
    }

    private void MoveItem(int index, int delta)
    {
        var target = index + delta;
        if (index < 0 || index >= _items.Count || target < 0 || target >= _items.Count || index == target)
        {
            return;
        }
        var moving = _items[index];
        _items.RemoveAt(index);
        _items.Insert(target, moving);
        UpdateState();
    }

    private void RemoveItem(int index)
    {
        if (index < 0 || index >= _items.Count)
        {
            return;
        }
        _items.RemoveAt(index);
        _hoveredRow = -1;
        _hoveredAction = RowAction.None;
        UpdateState();
    }

    private void UpdateState()
    {
        var hasUnaddedOpenTabs = _openTabPaths.Any(
            p => !_items.Any(i => string.Equals(i.FilePath, p, StringComparison.OrdinalIgnoreCase)));
        _addTabsButton.Enabled = hasUnaddedOpenTabs;
        _mergeButton.Enabled = _items.Count >= 2;
        UpdateSummary();
        SyncScroll();
        _listCard.Invalidate();
    }

    private void UpdateSummary()
    {
        if (_items.Count == 0)
        {
            _summaryLabel.Text = string.Empty;
            return;
        }
        var allProbed = _items.All(i => i.Probed && i.PageCount.HasValue);
        if (allProbed)
        {
            var pages = _items.Sum(i => i.PageCount ?? 0);
            _summaryLabel.Text = Strings.Format("MergeSummary", _items.Count, pages);
        }
        else
        {
            _summaryLabel.Text = Strings.Format("MergeSummaryFilesOnly", _items.Count);
        }
    }

    private void SyncScroll()
    {
        var contentHeight = _items.Count * S(ListRowHeight) + S(8);
        var viewportHeight = Math.Max(1, _listCard.ClientSize.Height);
        var maxScroll = Math.Max(0, contentHeight - viewportHeight);
        _scrollOffset = Math.Clamp(_scrollOffset, 0, maxScroll);
        _listScroll.Visible = maxScroll > 0;
        _listScroll.Maximum = contentHeight;
        _listScroll.LargeChange = viewportHeight;
        _listScroll.Value = _scrollOffset;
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
        var oldTitle = _titleFont;
        var oldSubtitle = _subtitleFont;
        var oldControl = _controlFont;
        var oldRowTitle = _rowTitleFont;
        var oldRowPath = _rowPathFont;
        var oldBadge = _badgeFont;
        var oldNote = _noteFont;
        var oldButton = _buttonFont;

        _titleFont = new Font("Segoe UI", 14.5f * _scale, FontStyle.Bold, GraphicsUnit.Pixel);
        _subtitleFont = new Font("Segoe UI", 11f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
        _controlFont = new Font("Segoe UI Semibold", 11.5f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
        _rowTitleFont = new Font("Segoe UI Semibold", 12f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
        _rowPathFont = new Font("Segoe UI", 10.5f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
        _badgeFont = new Font("Segoe UI Semibold", 10f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
        _noteFont = new Font("Segoe UI", 10.5f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
        _buttonFont = new Font("Segoe UI Semibold", 12f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);

        _titleLabel.Font = _titleFont;
        _subtitleLabel.Font = _subtitleFont;
        _closeButton.ScaleFactor = _scale;
        _addFilesButton.Font = _controlFont;
        _addTabsButton.Font = _controlFont;
        _summaryLabel.Font = _noteFont;
        _noteLabel.Font = _noteFont;
        _openAfterLabel.Font = _rowTitleFont;
        _openAfterToggle.ScaleFactor = _scale;
        _mergeButton.Font = _buttonFont;
        _cancelButton.Font = _buttonFont;

        oldTitle?.Dispose();
        oldSubtitle?.Dispose();
        oldControl?.Dispose();
        oldRowTitle?.Dispose();
        oldRowPath?.Dispose();
        oldBadge?.Dispose();
        oldNote?.Dispose();
        oldButton?.Dispose();
    }

    private void DisposeFonts()
    {
        _titleFont?.Dispose();
        _subtitleFont?.Dispose();
        _controlFont?.Dispose();
        _rowTitleFont?.Dispose();
        _rowPathFont?.Dispose();
        _badgeFont?.Dispose();
        _noteFont?.Dispose();
        _buttonFont?.Dispose();
        _titleFont = null;
        _subtitleFont = null;
        _controlFont = null;
        _rowTitleFont = null;
        _rowPathFont = null;
        _badgeFont = null;
        _noteFont = null;
        _buttonFont = null;
    }

    private void RebuildLayout()
    {
        if (_rebuildingLayout)
        {
            return;
        }
        _rebuildingLayout = true;
        try
        {
            Padding = new Padding(1);
        var w = S(DesignWidth);
        var h = S(DesignHeight);
        var sizeChanged = ClientSize.Width != w || ClientSize.Height != h;
        ClientSize = new Size(w, h);

        _header.Height = S(HeaderHeight);
        LayoutHeader();

        _footer.Height = S(FooterHeight);
        LayoutFooter();

        var innerX = S(BodyPaddingX);
        var innerW = Math.Max(120, _body.ClientSize.Width - S(BodyPaddingX) * 2);
        var stripY = S(BodyPaddingY);
        var btnH = S(32);

        var addFilesW = Math.Max(S(112), _addFilesButton.MeasurePreferredSize(_scale).Width + S(10));
        _addFilesButton.Bounds = new Rectangle(innerX, stripY, addFilesW, btnH);

        var addTabsW = Math.Max(S(130), _addTabsButton.MeasurePreferredSize(_scale).Width + S(10));
        _addTabsButton.Bounds = new Rectangle(_addFilesButton.Right + S(8), stripY, addTabsW, btnH);

        var summaryLeft = _addTabsButton.Right + S(10);
        _summaryLabel.Bounds = new Rectangle(summaryLeft, stripY, Math.Max(40, innerX + innerW - summaryLeft), btnH);

        var listTop = stripY + btnH + S(12);
        var toggleRowH = S(30);
        var noteH = S(20);
        var bottomReserved = S(BodyPaddingY) + toggleRowH + S(6) + noteH + S(10);
        var listH = Math.Max(S(160), _body.ClientSize.Height - listTop - bottomReserved);
        _listCard.Bounds = new Rectangle(innerX, listTop, innerW, listH);

        _listScroll.Bounds = new Rectangle(
            Math.Max(0, _listCard.Width - S(11)),
            S(6),
            S(9),
            Math.Max(20, _listCard.Height - S(12)));

        var noteY = _listCard.Bottom + S(10);
        _noteLabel.Bounds = new Rectangle(innerX, noteY, innerW, noteH);

        var toggleY = noteY + noteH + S(6);
        var toggleW = S(42);
        var toggleH = S(24);
        _openAfterLabel.Bounds = new Rectangle(innerX, toggleY, Math.Max(80, innerW - toggleW - S(12)), toggleRowH);
        _openAfterToggle.Bounds = new Rectangle(innerX + innerW - toggleW, toggleY + (toggleRowH - toggleH) / 2, toggleW, toggleH);

        SyncScroll();
        if (IsHandleCreated && sizeChanged)
        {
            TrayMenuChrome.ApplyWindowRounding(this, S(CardRadius));
        }
        }
        finally
        {
            _rebuildingLayout = false;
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

        var textX = S(BodyPaddingX) + S(32) + S(12);
        var textW = Math.Max(60, closeLeft - textX - S(10));
        _titleLabel.Bounds = new Rectangle(textX, S(11), textW, S(23));
        _subtitleLabel.Bounds = new Rectangle(textX, S(35), textW, S(18));
    }

    private void LayoutFooter()
    {
        var btnH = S(34);
        var top = (_footer.ClientSize.Height - btnH) / 2;
        var mergeW = Math.Max(S(144), _mergeButton.MeasureWidth(_scale));
        var cancelW = Math.Max(S(102), _cancelButton.MeasureWidth(_scale));
        _mergeButton.Bounds = new Rectangle(
            Math.Max(S(12), _footer.ClientSize.Width - S(BodyPaddingX) - mergeW),
            top,
            mergeW,
            btnH);
        _cancelButton.Bounds = new Rectangle(
            Math.Max(S(12), _mergeButton.Left - S(8) - cancelW),
            top,
            cancelW,
            btnH);
    }

    private void BuildHeader()
    {
        _header.Dock = DockStyle.Top;
        _header.Height = S(HeaderHeight);
        _header.BackColor = Theme.AboutCardTop;
        _header.Resize += (_, _) => LayoutHeader();
        _header.MouseDown += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                ReleaseCapture();
                SendMessage(Handle, 0x00A1, 2, IntPtr.Zero);
            }
        };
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
                using var specPen = new Pen(Theme.AboutTopSpecularity, 1f);
                g.DrawLine(specPen, S(CardRadius), 0, w - S(CardRadius), 0);
            }

            var badgeSize = S(32);
            var badgeRect = new Rectangle(S(BodyPaddingX), (h - badgeSize) / 2, badgeSize, badgeSize);
            ThemePainter.FillRounded(g, badgeRect, S(8), Theme.ModalAccentBadgeFill);
            ThemePainter.DrawRounded(g, badgeRect, S(8), Theme.ModalAccentBadgeBorder, 1f);
            var iconSize = S(17);
            var iconRect = new Rectangle(
                badgeRect.X + (badgeSize - iconSize) / 2,
                badgeRect.Y + (badgeSize - iconSize) / 2,
                iconSize,
                iconSize);
            Icons.Draw(g, IconKind.Merge, iconRect, Theme.CurrentTheme == Common.Settings.AppTheme.Gray ? Theme.Text : Theme.Accent, 1.5f);

            using var divider = new Pen(Theme.Border, 1f);
            g.DrawLine(divider, 0, h - 1, w, h - 1);
        };

        _titleLabel.Text = Strings.Get("MergeDocumentsTitle");
        _titleLabel.ForeColor = Theme.Text;
        _titleLabel.BackColor = Color.Transparent;
        _titleLabel.AutoEllipsis = true;
        _titleLabel.TextAlign = ContentAlignment.MiddleLeft;

        _subtitleLabel.Text = Strings.Get("MergeDocumentsSubtitle");
        _subtitleLabel.ForeColor = Theme.TextMuted;
        _subtitleLabel.BackColor = Color.Transparent;
        _subtitleLabel.AutoEllipsis = true;
        _subtitleLabel.TextAlign = ContentAlignment.MiddleLeft;

        _closeButton.AccessibleName = Strings.Get("SettingsClose");
        _closeButton.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };

        _header.Controls.Add(_titleLabel);
        _header.Controls.Add(_subtitleLabel);
        _header.Controls.Add(_closeButton);
    }

    private void BuildBody()
    {
        _body.Dock = DockStyle.Fill;
        _body.BackColor = Theme.Bg;
        _body.Resize += (_, _) => RebuildLayout();

        _addFilesButton.Icon = IconKind.Plus;
        _addFilesButton.Text = Strings.Get("MergeAddFiles");
        _addFilesButton.ShowBorder = true;
        _addFilesButton.BackColor = Theme.Surface;
        _addFilesButton.AccessibleName = Strings.Get("MergeAddFiles");
        _addFilesButton.Click += (_, _) => BrowseAndAddFiles();

        _addTabsButton.Icon = IconKind.Open;
        _addTabsButton.Text = Strings.Get("MergeAddOpenTabs");
        _addTabsButton.ShowBorder = true;
        _addTabsButton.BackColor = Theme.Surface;
        _addTabsButton.AccessibleName = Strings.Get("MergeAddOpenTabs");
        _addTabsButton.Click += (_, _) => AddFiles(_openTabPaths);

        _summaryLabel.ForeColor = Theme.TextMuted;
        _summaryLabel.BackColor = Color.Transparent;
        _summaryLabel.TextAlign = ContentAlignment.MiddleRight;
        _summaryLabel.AutoEllipsis = true;

        _listCard.BackColor = Theme.Surface;
        _listCard.AllowDrop = true;
        _listCard.DragEnter += OnFilesDragEnter;
        _listCard.DragLeave += (_, _) => { _dragOver = false; _listCard.Invalidate(); };
        _listCard.DragDrop += OnFilesDragDrop;
        _listCard.Paint += PaintListCard;
        _listCard.MouseWheel += (_, e) =>
        {
            if (!_listScroll.Visible)
            {
                return;
            }
            var delta = e.Delta > 0 ? -S(ListRowHeight) : S(ListRowHeight);
            _scrollOffset += delta;
            SyncScroll();
            _listCard.Invalidate();
        };
        _listCard.MouseMove += OnListMouseMove;
        _listCard.MouseLeave += (_, _) =>
        {
            _toolTip.Dismiss();
            if (_hoveredRow != -1 || _hoveredAction != RowAction.None)
            {
                _hoveredRow = -1;
                _hoveredAction = RowAction.None;
                _listCard.Cursor = Cursors.Default;
                _listCard.Invalidate();
            }
        };
        _listCard.MouseClick += OnListMouseClick;

        _listScroll.BackColor = Theme.Surface;
        _listScroll.TrackColor = Theme.Surface;
        _listScroll.Visible = false;
        _listScroll.ValueChanged += (_, _) =>
        {
            _scrollOffset = _listScroll.Value;
            _listCard.Invalidate();
        };
        _listCard.Controls.Add(_listScroll);

        _noteLabel.Text = Strings.Get("MergeLimitationNote");
        _noteLabel.ForeColor = Theme.TextMuted;
        _noteLabel.BackColor = Color.Transparent;
        _noteLabel.TextAlign = ContentAlignment.MiddleLeft;
        _noteLabel.AutoEllipsis = true;

        _openAfterLabel.Text = Strings.Get("MergeOpenAfterSave");
        _openAfterLabel.ForeColor = Theme.Text;
        _openAfterLabel.BackColor = Color.Transparent;
        _openAfterLabel.TextAlign = ContentAlignment.MiddleLeft;
        _openAfterLabel.Cursor = Cursors.Hand;
        _openAfterLabel.Click += (_, _) => _openAfterToggle.PerformClick();

        _openAfterToggle.Checked = true;
        _openAfterToggle.BackColor = Theme.Bg;
        _openAfterToggle.AccessibleName = Strings.Get("MergeOpenAfterSave");

        _body.Controls.Add(_addFilesButton);
        _body.Controls.Add(_addTabsButton);
        _body.Controls.Add(_summaryLabel);
        _body.Controls.Add(_listCard);
        _body.Controls.Add(_noteLabel);
        _body.Controls.Add(_openAfterLabel);
        _body.Controls.Add(_openAfterToggle);
    }

    private void BuildFooter()
    {
        _footer.Dock = DockStyle.Bottom;
        _footer.Height = S(FooterHeight);
        _footer.BackColor = Theme.AboutFooterBg;
        _footer.Resize += (_, _) => LayoutFooter();
        _footer.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.Border, 1f);
            e.Graphics.DrawLine(pen, 0, 0, _footer.Width, 0);
        };

        _cancelButton.Text = Strings.Get("TabsCancel");
        _cancelButton.KeyLabel = "Esc";
        _cancelButton.AccessibleName = Strings.Get("TabsCancel");
        _cancelButton.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };

        _mergeButton.Text = Strings.Get("MergeSaveButton");
        _mergeButton.KeyLabel = "↵";
        _mergeButton.Icon = IconKind.Merge;
        _mergeButton.AccessibleName = Strings.Get("MergeSaveButton");
        _mergeButton.Enabled = false;
        _mergeButton.Click += (_, _) =>
        {
            if (_items.Count >= 2)
            {
                DialogResult = DialogResult.OK;
                Close();
            }
        };

        _footer.Controls.Add(_cancelButton);
        _footer.Controls.Add(_mergeButton);
    }

    private void BrowseAndAddFiles()
    {
        using var dialog = new OpenFileDialog
        {
            Title = Strings.Get("OpenFile"),
            Filter = $"{Strings.Get("PdfFilter")}|{Strings.Get("AllFilesFilter")}",
            Multiselect = true,
            CheckFileExists = true,
        };
        if (dialog.ShowDialog(this) == DialogResult.OK && dialog.FileNames.Length > 0)
        {
            AddFiles(dialog.FileNames);
        }
    }

    private void OnFilesDragEnter(object? sender, DragEventArgs e)
    {
        if (e.Data?.GetDataPresent(DataFormats.FileDrop) == true)
        {
            var files = (string[]?)e.Data.GetData(DataFormats.FileDrop);
            var hasPdf = files?.Any(f => f.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) == true;
            e.Effect = hasPdf ? DragDropEffects.Copy : DragDropEffects.None;
            _dragOver = hasPdf;
            _listCard.Invalidate();
        }
    }

    private void OnFilesDragDrop(object? sender, DragEventArgs e)
    {
        _dragOver = false;
        if (e.Data?.GetDataPresent(DataFormats.FileDrop) == true &&
            e.Data.GetData(DataFormats.FileDrop) is string[] files)
        {
            AddFiles(files);
        }
        _listCard.Invalidate();
    }

    private void PaintListCard(object? sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        ThemePainter.PrepareHighQuality(g);
        var w = _listCard.ClientSize.Width;
        var h = _listCard.ClientSize.Height;
        if (w <= 2 || h <= 2)
        {
            return;
        }

        var cardRect = new Rectangle(0, 0, w - 1, h - 1);
        ThemePainter.FillRounded(g, cardRect, S(ListCardRadius), Theme.Surface);

        if (_items.Count == 0)
        {
            var hintRect = Rectangle.Inflate(cardRect, -S(24), -S(20));
            var iconSize = S(28);
            var iconRect = new Rectangle((w - iconSize) / 2, h / 2 - iconSize - S(4), iconSize, iconSize);
            Icons.Draw(g, IconKind.Merge, iconRect, Theme.TextMuted, 1.4f);
            TextRenderer.DrawText(
                g,
                Strings.Get("MergeEmptyHint"),
                _noteFont ?? Font,
                new Rectangle(hintRect.X, h / 2 + S(6), hintRect.Width, S(42)),
                Theme.TextMuted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        }
        else
        {
            var rightPad = _listScroll.Visible ? _listScroll.Width + S(6) : S(8);
            var rowH = S(ListRowHeight);
            var startY = S(4) - _scrollOffset;

            g.SetClip(Rectangle.Inflate(cardRect, -1, -1));
            for (var i = 0; i < _items.Count; i++)
            {
                var rowY = startY + i * rowH;
                if (rowY + rowH < 0 || rowY > h)
                {
                    continue;
                }

                var rowRect = new Rectangle(S(6), rowY + S(2), Math.Max(40, w - rightPad - S(6)), rowH - S(4));
                if (i == _hoveredRow)
                {
                    ThemePainter.FillRounded(g, rowRect, S(8), Theme.Hover);
                }

                var item = _items[i];
                var (upRect, downRect, removeRect) = GetRowActionRects(i, rowRect);

                // Order number pill.
                var numSize = S(24);
                var numRect = new Rectangle(rowRect.X + S(10), rowRect.Y + (rowRect.Height - numSize) / 2, numSize, numSize);
                ThemePainter.FillRounded(g, numRect, S(6), Theme.SurfaceAlt);
                ThemePainter.DrawRounded(g, numRect, S(6), Theme.Border, 1f);
                TextRenderer.DrawText(
                    g,
                    (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
                    _badgeFont ?? Font,
                    numRect,
                    Theme.Text,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);

                // Page count badge or lock icon before row actions.
                var badgeRight = upRect.Left - S(10);
                var badgeLeft = badgeRight;
                if (item.RequiresPassword)
                {
                    var lockSize = S(14);
                    var lockRect = new Rectangle(badgeRight - lockSize, rowRect.Y + (rowRect.Height - lockSize) / 2, lockSize, lockSize);
                    Icons.Draw(g, IconKind.Lock, lockRect, Theme.TextMuted, 1.4f);
                    badgeLeft = lockRect.Left - S(8);
                }
                else if (item.PageCount is int pages)
                {
                    var pageText = Strings.Format("MergePagesShort", pages);
                    var textW = TextRenderer.MeasureText(g, pageText, _badgeFont ?? Font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
                    var pillW = Math.Max(S(38), textW + S(12));
                    var pillH = S(20);
                    var pillRect = new Rectangle(badgeRight - pillW, rowRect.Y + (rowRect.Height - pillH) / 2, pillW, pillH);
                    ThemePainter.FillRounded(g, pillRect, S(5), Theme.SurfaceAlt);
                    ThemePainter.DrawRounded(g, pillRect, S(5), Theme.Border, 1f);
                    TextRenderer.DrawText(
                        g,
                        pageText,
                        _badgeFont ?? Font,
                        pillRect,
                        Theme.TextMuted,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                    badgeLeft = pillRect.Left - S(8);
                }

                // Filename and folder path.
                var textX = numRect.Right + S(12);
                var textW2 = Math.Max(40, badgeLeft - textX);
                var fileName = Path.GetFileName(item.FilePath);
                var folder = Path.GetDirectoryName(item.FilePath) ?? string.Empty;
                TextRenderer.DrawText(
                    g,
                    fileName,
                    _rowTitleFont ?? Font,
                    new Rectangle(textX, rowRect.Y + S(6), textW2, S(20)),
                    Theme.Text,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(
                    g,
                    folder,
                    _rowPathFont ?? Font,
                    new Rectangle(textX, rowRect.Y + S(26), textW2, S(17)),
                    Theme.TextMuted,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

                // Row action buttons: Up, Down, Remove.
                DrawActionButton(g, upRect, IconKind.ChevronUp, i > 0, i == _hoveredRow && _hoveredAction == RowAction.Up, danger: false);
                DrawActionButton(g, downRect, IconKind.ChevronDown, i < _items.Count - 1, i == _hoveredRow && _hoveredAction == RowAction.Down, danger: false);
                DrawActionButton(g, removeRect, IconKind.Close, true, i == _hoveredRow && _hoveredAction == RowAction.Remove, danger: true);

                if (i < _items.Count - 1)
                {
                    using var sep = new Pen(Theme.Border, 1f);
                    g.DrawLine(sep, rowRect.X + S(10), rowY + rowH - 1, rowRect.Right - S(6), rowY + rowH - 1);
                }
            }
            g.ResetClip();
        }

        ThemePainter.DrawRounded(g, cardRect, S(ListCardRadius), _dragOver ? Theme.Accent : Theme.Border, _dragOver ? 1.5f : 1f);
    }

    private void DrawActionButton(Graphics g, Rectangle rect, IconKind icon, bool enabled, bool hovered, bool danger)
    {
        if (enabled && hovered)
        {
            ThemePainter.FillRounded(g, rect, S(6), danger ? Theme.DangerHover : Theme.Pressed);
        }
        var ink = !enabled
            ? Theme.Blend(Theme.Surface, Theme.TextMuted, 0.38)
            : hovered && danger
                ? Theme.DangerText
                : hovered
                    ? Theme.Accent
                    : Theme.TextMuted;
        var iconSize = S(13);
        var iconRect = new Rectangle(
            rect.X + (rect.Width - iconSize) / 2,
            rect.Y + (rect.Height - iconSize) / 2,
            iconSize,
            iconSize);
        Icons.Draw(g, icon, iconRect, ink, 1.45f);
    }

    private (Rectangle Up, Rectangle Down, Rectangle Remove) GetRowActionRects(int rowIndex, Rectangle rowRect)
    {
        _ = rowIndex;
        var size = S(24);
        var gap = S(3);
        var y = rowRect.Y + (rowRect.Height - size) / 2;
        var remove = new Rectangle(rowRect.Right - S(8) - size, y, size, size);
        var down = new Rectangle(remove.Left - gap - size, y, size, size);
        var up = new Rectangle(down.Left - gap - size, y, size, size);
        return (up, down, remove);
    }

    private (int Row, RowAction Action) HitTestList(Point pt)
    {
        if (_items.Count == 0)
        {
            return (-1, RowAction.None);
        }
        var w = _listCard.ClientSize.Width;
        var rightPad = _listScroll.Visible ? _listScroll.Width + S(6) : S(8);
        var rowH = S(ListRowHeight);
        var startY = S(4) - _scrollOffset;
        var rowIndex = (pt.Y - startY) / rowH;
        if (pt.Y < startY || rowIndex < 0 || rowIndex >= _items.Count)
        {
            return (-1, RowAction.None);
        }

        var rowY = startY + rowIndex * rowH;
        var rowRect = new Rectangle(S(6), rowY + S(2), Math.Max(40, w - rightPad - S(6)), rowH - S(4));
        if (!rowRect.Contains(pt))
        {
            return (-1, RowAction.None);
        }
        var (up, down, remove) = GetRowActionRects(rowIndex, rowRect);
        if (up.Contains(pt) && rowIndex > 0) return (rowIndex, RowAction.Up);
        if (down.Contains(pt) && rowIndex < _items.Count - 1) return (rowIndex, RowAction.Down);
        if (remove.Contains(pt)) return (rowIndex, RowAction.Remove);
        return (rowIndex, RowAction.None);
    }

    private void OnListMouseMove(object? sender, MouseEventArgs e)
    {
        var (row, action) = HitTestList(e.Location);
        if (row != _hoveredRow || action != _hoveredAction)
        {
            _hoveredRow = row;
            _hoveredAction = action;
            _listCard.Cursor = action != RowAction.None ? Cursors.Hand : Cursors.Default;
            UpdateRowActionToolTip(row, action);
            _listCard.Invalidate();
        }
    }

    private void UpdateRowActionToolTip(int row, RowAction action)
    {
        if (row < 0 || row >= _items.Count || action == RowAction.None)
        {
            _toolTip.Dismiss();
            return;
        }
        var w = _listCard.ClientSize.Width;
        var rightPad = _listScroll.Visible ? _listScroll.Width + S(6) : S(8);
        var rowH = S(ListRowHeight);
        var rowY = S(4) - _scrollOffset + row * rowH;
        var rowRect = new Rectangle(S(6), rowY + S(2), Math.Max(40, w - rightPad - S(6)), rowH - S(4));
        var (up, down, remove) = GetRowActionRects(row, rowRect);
        var (rect, key) = action switch
        {
            RowAction.Up => (up, "MergeMoveUp"),
            RowAction.Down => (down, "MergeMoveDown"),
            RowAction.Remove => (remove, "MergeRemoveFile"),
            _ => (Rectangle.Empty, string.Empty),
        };
        if (key.Length == 0)
        {
            _toolTip.Dismiss();
            return;
        }
        _toolTip.ScheduleRegion(_listCard, rect, Strings.Get(key));
    }

    private void OnListMouseClick(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left)
        {
            return;
        }
        var (row, action) = HitTestList(e.Location);
        if (row < 0)
        {
            return;
        }
        _toolTip.Dismiss();
        switch (action)
        {
            case RowAction.Up:
                MoveItem(row, -1);
                break;
            case RowAction.Down:
                MoveItem(row, 1);
                break;
            case RowAction.Remove:
                RemoveItem(row);
                break;
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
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
