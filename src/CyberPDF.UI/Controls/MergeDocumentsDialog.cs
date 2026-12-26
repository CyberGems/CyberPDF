using System.Diagnostics;
using System.Drawing.Drawing2D;
using CyberPDF.Common.I18n;
using CyberPDF.Common.Layout;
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
    private const int DesignWidth = 640;
    private const int DesignHeight = 516;
    private const int CardRadius = 14;
    private const int HeaderHeight = 64;
    private const int FooterHeight = 58;
    private const int BodyPaddingX = 20;
    private const int BodyPaddingY = 14;
    private const int ListRowHeight = 58;
    private const int ListCardRadius = 10;
    private const int RangePillWidth = 84;
    private const int RangePillHeight = 24;
    private const int GripOffsetWidth = 14;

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
    private readonly BufferedPanel _rangeEditorHost = new();
    private readonly UndoableTextBox _rangeEditor = new();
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
    private readonly SmoothScrollPhysics _listSmooth = new(timeConstantMs: 45.0);
    private readonly System.Windows.Forms.Timer _listScrollTimer = new() { Interval = 15 };
    private long _lastListScrollTick;
    private bool _updatingListScroll;
    private int _hoveredRow = -1;
    private RowAction _hoveredAction = RowAction.None;
    private int _editingRangeRow = -1;
    private bool _updatingRangeEditor;
    private int _dragCandidateRow = -1;
    private int _draggingRow = -1;
    private int _dropInsertIndex = -1;
    private Point _dragStartPoint;
    private bool _hoverEmptyAction;

    private enum RowAction { None, Grip, PageRange, Up, Down, Remove }

    private sealed class MergeItem
    {
        private bool _probed;
        public required string FilePath { get; init; }
        public int? PageCount { get; set; }
        public string PageRange { get; set; } = string.Empty;
        public bool RequiresPassword { get; set; }
        public bool LoadFailed { get; set; }
        public bool Probed
        {
            get => Volatile.Read(ref _probed);
            set => Volatile.Write(ref _probed, value);
        }

        public PdfPageRangeParseResult ParseRange()
            => PdfPageRangeParser.Parse(PageRange, PageCount);
    }

    public MergeDocumentsDialog(
        PdfEngine engine,
        IReadOnlyList<string> openTabPaths,
        IReadOnlyList<string>? initialPaths = null,
        bool openMergedAfterSave = true)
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
        _openAfterToggle.Checked = openMergedAfterSave;
        Controls.Add(_body);
        Controls.Add(_header);
        Controls.Add(_footer);

        RebuildFonts();
        RebuildLayout();
        _listScrollTimer.Tick += OnListScrollTick;
        ResumeLayout(false);

        DragEnter += OnFilesDragEnter;
        DragLeave += (_, _) => { _dragOver = false; _listCard.Invalidate(); };
        DragDrop += OnFilesDragDrop;

        if (initialPaths is { Count: > 0 })
        {
            AddFiles(initialPaths);
        }
        else if (initialPaths is null && _openTabPaths.Count > 0)
        {
            AddFiles(_openTabPaths);
        }
        UpdateState();
    }

    public IReadOnlyList<string> SelectedPaths => _items.Select(i => i.FilePath).ToArray();

    public IReadOnlyList<PdfMergeSource> SelectedSources =>
        _items.Select(i => new PdfMergeSource(i.FilePath, null, i.ParseRange().NormalizedRange)).ToArray();

    public bool OpenMergedDocument => _openAfterToggle.Checked;

    internal UndoableTextBox ActiveRangeEditorForTest => _rangeEditor;

    internal Rectangle EmptyActionRectForTest => _items.Count == 0 ? GetEmptyActionRect() : Rectangle.Empty;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            // Keep WS_CLIPCHILDREN while avoiding WS_EX_COMPOSITED so list scrolling
            // stays responsive without full-tree off-screen recompositing.
            cp.Style |= 0x02000000;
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
        if (_draggingRow >= 0 && keyData == Keys.Escape)
        {
            CancelRowDrag();
            return true;
        }
        if (_editingRangeRow >= 0)
        {
            if (keyData == Keys.Escape || keyData == Keys.Enter)
            {
                EndEditPageRange();
                return true;
            }
            if (keyData == Keys.Tab || keyData == (Keys.Tab | Keys.Shift))
            {
                var nextRow = _editingRangeRow + ((keyData & Keys.Shift) == Keys.Shift ? -1 : 1);
                EndEditPageRange();
                if (nextRow >= 0 && nextRow < _items.Count)
                {
                    EnsureRowVisible(nextRow);
                    BeginEditPageRange(nextRow);
                }
                return true;
            }
        }
        if (keyData == Keys.Escape)
        {
            DialogResult = DialogResult.Cancel;
            Close();
            return true;
        }
        if (keyData == Keys.Enter && ActiveControl is not ToolButton && ActiveControl is not SettingsDialog.SettingsToggleSwitch && ActiveControl is not TextBox && _mergeButton.Enabled)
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
            _listScrollTimer.Stop();
            _listScrollTimer.Dispose();
            _toolTip.Dispose();
            DisposeFonts();
        }
        base.Dispose(disposing);
    }

    internal void AddFilesForTest(IReadOnlyList<string> paths) => AddFiles(paths);

    internal void MoveItemForTest(int index, int delta) => MoveItem(index, delta);

    internal void ReorderItemForTest(int fromIndex, int toIndex) => ReorderItem(fromIndex, toIndex);

    internal void RemoveItemForTest(int index) => RemoveItem(index);

    internal void SetPageRangeForTest(int index, string? range)
    {
        if (index < 0 || index >= _items.Count)
        {
            return;
        }
        _items[index].PageRange = range ?? string.Empty;
        if (_editingRangeRow == index)
        {
            _updatingRangeEditor = true;
            try
            {
                _rangeEditor.ResetHistory(_items[index].PageRange);
            }
            finally
            {
                _updatingRangeEditor = false;
            }
            _rangeEditorHost.Invalidate();
        }
        UpdateState();
    }

    private void AddFiles(IEnumerable<string> paths)
    {
        EndEditPageRange();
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
                                UpdateState();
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
        ReorderItem(index, index + delta);
    }

    private void ReorderItem(int fromIndex, int toIndex)
    {
        if (fromIndex < 0 || fromIndex >= _items.Count || toIndex < 0 || toIndex >= _items.Count || fromIndex == toIndex)
        {
            return;
        }
        EndEditPageRange();
        var moving = _items[fromIndex];
        _items.RemoveAt(fromIndex);
        _items.Insert(toIndex, moving);
        _hoveredRow = -1;
        _hoveredAction = RowAction.None;
        UpdateState();
    }

    private void RemoveItem(int index)
    {
        if (index < 0 || index >= _items.Count)
        {
            return;
        }
        EndEditPageRange();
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
        _mergeButton.Enabled = _items.Count >= 2 && _items.All(i => i.ParseRange().IsValid);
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
        var parsed = _items.Select(i => i.ParseRange()).ToList();
        var allCountable = parsed.All(r => r.IsValid && r.SelectedPageCount.HasValue);
        if (allCountable)
        {
            var pages = parsed.Sum(r => r.SelectedPageCount ?? 0);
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
        var clamped = Math.Clamp(_scrollOffset, 0, maxScroll);
        if (clamped != _scrollOffset)
        {
            _scrollOffset = clamped;
            _listSmooth.Sync(clamped);
            _listScrollTimer.Stop();
        }
        _updatingListScroll = true;
        try
        {
            _listScroll.Visible = maxScroll > 0;
            _listScroll.Maximum = contentHeight;
            _listScroll.LargeChange = viewportHeight;
            _listScroll.Value = _scrollOffset;
        }
        finally
        {
            _updatingListScroll = false;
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
        _rangeEditor.Font = _rowPathFont;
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
        _listCard.MouseWheel += ListCardMouseWheel;
        _listCard.MouseDown += OnListMouseDown;
        _listCard.MouseMove += OnListMouseMove;
        _listCard.MouseUp += OnListMouseUp;
        _listCard.MouseCaptureChanged += (_, _) =>
        {
            if (!_listCard.Capture && _draggingRow >= 0)
            {
                FinishRowDrag(commit: false);
            }
        };
        _listCard.MouseLeave += (_, _) =>
        {
            _toolTip.Dismiss();
            if (_hoverEmptyAction)
            {
                _hoverEmptyAction = false;
                _listCard.Cursor = Cursors.Default;
                _listCard.Invalidate();
            }
            if (_draggingRow >= 0)
            {
                return;
            }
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
            if (_updatingListScroll)
            {
                return;
            }
            EndEditPageRange();
            SetListScrollOffset(_listScroll.Value, syncSmooth: true);
        };
        _listCard.Controls.Add(_listScroll);

        _rangeEditorHost.Visible = false;
        _rangeEditorHost.BackColor = Theme.SurfaceAlt;
        _rangeEditorHost.Padding = new Padding(1);
        _rangeEditorHost.Paint += (_, e) =>
        {
            ThemePainter.PrepareHighQuality(e.Graphics);
            var valid = _editingRangeRow < 0 || _editingRangeRow >= _items.Count || _items[_editingRangeRow].ParseRange().IsValid;
            var rect = new Rectangle(0, 0, Math.Max(1, _rangeEditorHost.Width - 1), Math.Max(1, _rangeEditorHost.Height - 1));
            ThemePainter.FillRounded(e.Graphics, rect, S(6), valid ? Theme.SurfaceAlt : Theme.DangerHover);
            ThemePainter.DrawRounded(e.Graphics, rect, S(6), valid ? Theme.Accent : Theme.DangerText, 1.25f);
        };
        _rangeEditor.BorderStyle = BorderStyle.None;
        _rangeEditor.BackColor = Theme.SurfaceAlt;
        _rangeEditor.ForeColor = Theme.Text;
        _rangeEditor.CueText = Strings.Get("MergePageRangePlaceholder");
        _rangeEditor.AccessibleName = Strings.Get("MergePageRangeHint");
        _rangeEditor.TextChanged += (_, _) =>
        {
            if (_updatingRangeEditor || _editingRangeRow < 0 || _editingRangeRow >= _items.Count)
            {
                return;
            }
            _items[_editingRangeRow].PageRange = _rangeEditor.Text;
            var valid = _items[_editingRangeRow].ParseRange().IsValid;
            _rangeEditor.BackColor = valid ? Theme.SurfaceAlt : Theme.DangerHover;
            UpdateState();
            _rangeEditorHost.Invalidate();
        };
        _rangeEditor.Leave += (_, _) => EndEditPageRange();
        _rangeEditorHost.Controls.Add(_rangeEditor);
        _listCard.Controls.Add(_rangeEditorHost);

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

    private int MaxListScrollOffset()
    {
        var contentHeight = _items.Count * S(ListRowHeight) + S(8);
        var viewportHeight = Math.Max(1, _listCard.ClientSize.Height);
        return Math.Max(0, contentHeight - viewportHeight);
    }

    private void SetListScrollOffset(int offset, bool syncSmooth)
    {
        var clamped = Math.Clamp(offset, 0, MaxListScrollOffset());
        if (syncSmooth)
        {
            _listSmooth.Sync(clamped);
            _listScrollTimer.Stop();
        }
        if (clamped == _scrollOffset)
        {
            return;
        }
        _scrollOffset = clamped;
        _updatingListScroll = true;
        try
        {
            _listScroll.Value = clamped;
        }
        finally
        {
            _updatingListScroll = false;
        }
        _listCard.Invalidate();
    }

    private void OnListScrollTick(object? sender, EventArgs e)
    {
        if (IsDisposed || !_listSmooth.IsActive || !_listScroll.Visible)
        {
            _listScrollTimer.Stop();
            return;
        }
        var now = Stopwatch.GetTimestamp();
        var elapsedMs = (now - _lastListScrollTick) * 1000.0 / Stopwatch.Frequency;
        _lastListScrollTick = now;

        var next = _listSmooth.Step(elapsedMs, 0, MaxListScrollOffset());
        SetListScrollOffset(next, syncSmooth: false);
        if (!_listSmooth.IsActive)
        {
            _listScrollTimer.Stop();
        }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (e is HandledMouseEventArgs { Handled: true } || !_listScroll.Visible)
        {
            return;
        }
        if (_listCard.IsHandleCreated && _listCard.ClientRectangle.Contains(_listCard.PointToClient(Cursor.Position)))
        {
            ListCardMouseWheel(this, e);
        }
    }

    private void ListCardMouseWheel(object? sender, MouseEventArgs e)
    {
        if (e is HandledMouseEventArgs { Handled: true } || !_listScroll.Visible || e.Delta == 0)
        {
            return;
        }
        if (e is HandledMouseEventArgs handled)
        {
            handled.Handled = true;
        }
        EndEditPageRange();
        var impulse = SmoothScrollPhysics.WheelDeltaToPixels(e.Delta, S(ListRowHeight) * 1.15);
        var next = _listSmooth.AddImpulse(impulse, _scrollOffset, 0, MaxListScrollOffset(), immediate: Math.Abs(e.Delta) < 40);
        SetListScrollOffset(next, syncSmooth: false);
        if (_listSmooth.IsActive && IsHandleCreated && !IsDisposed && !_listScrollTimer.Enabled)
        {
            _lastListScrollTick = Stopwatch.GetTimestamp();
            _listScrollTimer.Start();
        }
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
            var blockTop = Math.Max(S(20), (h - S(118)) / 2);
            var iconRect = new Rectangle((w - iconSize) / 2, blockTop, iconSize, iconSize);
            Icons.Draw(g, IconKind.Merge, iconRect, Theme.TextMuted, 1.4f);
            TextRenderer.DrawText(
                g,
                Strings.Get("MergeEmptyHint"),
                _noteFont ?? Font,
                new Rectangle(hintRect.X, iconRect.Bottom + S(10), hintRect.Width, S(36)),
                Theme.TextMuted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);

            var actionRect = GetEmptyActionRect();
            ThemePainter.FillRounded(g, actionRect, S(7), _hoverEmptyAction ? Theme.Hover : Theme.SurfaceAlt);
            ThemePainter.DrawRounded(g, actionRect, S(7), _hoverEmptyAction ? Theme.Accent : Theme.BorderStrong, 1f);
            var plusSize = S(14);
            var actionText = Strings.Get("MergeAddFiles");
            var actionFont = _controlFont ?? Font;
            var textW = TextRenderer.MeasureText(g, actionText, actionFont, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
            var totalW = plusSize + S(6) + textW;
            var startX = actionRect.X + Math.Max(S(10), (actionRect.Width - totalW) / 2);
            var plusRect = new Rectangle(startX, actionRect.Y + (actionRect.Height - plusSize) / 2, plusSize, plusSize);
            Icons.Draw(g, IconKind.Plus, plusRect, _hoverEmptyAction ? Theme.Accent : Theme.Text, 1.5f);
            TextRenderer.DrawText(
                g,
                actionText,
                actionFont,
                new Rectangle(plusRect.Right + S(6), actionRect.Y, Math.Max(10, actionRect.Right - plusRect.Right - S(10)), actionRect.Height),
                Theme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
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
                var isDragged = i == _draggingRow;
                if (isDragged)
                {
                    ThemePainter.FillRounded(g, rowRect, S(8), Theme.Blend(Theme.Surface, Theme.SurfaceAlt, 0.55));
                }
                else if (i == _hoveredRow && _draggingRow < 0)
                {
                    ThemePainter.FillRounded(g, rowRect, S(8), Theme.Hover);
                }

                var item = _items[i];
                var rangeResult = item.ParseRange();
                var (upRect, downRect, removeRect) = GetRowActionRects(i, rowRect);

                // Subtle 6-dot vertical grip handle on the left (only when reordering applies).
                if (_items.Count >= 2)
                {
                    var gripRect = GetGripRect(rowRect);
                    var gripColor = isDragged || (i == _hoveredRow && _hoveredAction == RowAction.Grip)
                        ? Theme.Text
                        : Theme.Blend(Theme.Surface, Theme.TextMuted, 0.55);
                    var dotSize = Math.Max(2, S(2));
                    var colGap = S(4);
                    var rowGap = S(4);
                    var dotsLeft = gripRect.X + (gripRect.Width - (dotSize * 2 + colGap)) / 2;
                    var dotsTop = gripRect.Y + (gripRect.Height - (dotSize * 3 + rowGap * 2)) / 2;
                    using var dotBrush = new SolidBrush(gripColor);
                    for (var dr = 0; dr < 3; dr++)
                    {
                        for (var dc = 0; dc < 2; dc++)
                        {
                            g.FillEllipse(
                                dotBrush,
                                dotsLeft + dc * (dotSize + colGap),
                                dotsTop + dr * (dotSize + rowGap),
                                dotSize,
                                dotSize);
                        }
                    }
                }

                // Order number pill.
                var numSize = S(24);
                var numRect = new Rectangle(rowRect.X + S(10) + S(GripOffsetWidth), rowRect.Y + (rowRect.Height - numSize) / 2, numSize, numSize);
                ThemePainter.FillRounded(g, numRect, S(6), Theme.SurfaceAlt);
                ThemePainter.DrawRounded(g, numRect, S(6), Theme.Border, 1f);
                TextRenderer.DrawText(
                    g,
                    (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
                    _badgeFont ?? Font,
                    numRect,
                    isDragged ? Theme.TextMuted : Theme.Text,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);

                // Page count badge (or lock icon) before row actions.
                var badgeRight = upRect.Left - S(8);
                var rangeRight = badgeRight;
                if (item.RequiresPassword)
                {
                    var lockSize = S(14);
                    var lockRect = new Rectangle(badgeRight - lockSize, rowRect.Y + (rowRect.Height - lockSize) / 2, lockSize, lockSize);
                    Icons.Draw(g, IconKind.Lock, lockRect, Theme.TextMuted, 1.4f);
                    rangeRight = lockRect.Left - S(8);
                }
                else if (item.PageCount is int totalPages)
                {
                    var displayCount = rangeResult.IsValid && rangeResult.SelectedPageCount is int selectedCount
                        ? selectedCount
                        : totalPages;
                    var pageText = Strings.Format("MergePagesShort", displayCount);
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
                        rangeResult.IsValid && !rangeResult.IsAllPages ? Theme.Accent : Theme.TextMuted,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                    rangeRight = pillRect.Left - S(8);
                }

                // Inline clickable page-range pill.
                var rangeRect = GetRangePillRect(rowRect, rangeRight);
                if (i != _editingRangeRow)
                {
                    var isRangeHovered = i == _hoveredRow && _hoveredAction == RowAction.PageRange && _draggingRow < 0;
                    var pillFill = !rangeResult.IsValid
                        ? Theme.DangerHover
                        : isRangeHovered
                            ? Theme.Pressed
                            : Theme.SurfaceAlt;
                    var pillBorder = !rangeResult.IsValid
                        ? Theme.DangerText
                        : isRangeHovered
                            ? Theme.Accent
                            : !rangeResult.IsAllPages
                                ? Theme.BorderStrong
                                : Theme.Border;
                    ThemePainter.FillRounded(g, rangeRect, S(6), pillFill);
                    ThemePainter.DrawRounded(g, rangeRect, S(6), pillBorder, 1f);
                    var rangeText = string.IsNullOrWhiteSpace(item.PageRange)
                        ? Strings.Get("MergePageRangeAll")
                        : item.PageRange.Trim();
                    var rangeInk = !rangeResult.IsValid
                        ? Theme.DangerText
                        : string.IsNullOrWhiteSpace(item.PageRange)
                            ? Theme.TextMuted
                            : Theme.Text;
                    TextRenderer.DrawText(
                        g,
                        rangeText,
                        _rowPathFont ?? Font,
                        Rectangle.Inflate(rangeRect, -S(6), 0),
                        rangeInk,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                }

                // Filename and folder path.
                var textX = numRect.Right + S(12);
                var textW2 = Math.Max(40, rangeRect.Left - S(10) - textX);
                var fileName = Path.GetFileName(item.FilePath);
                var folder = Path.GetDirectoryName(item.FilePath) ?? string.Empty;
                TextRenderer.DrawText(
                    g,
                    fileName,
                    _rowTitleFont ?? Font,
                    new Rectangle(textX, rowRect.Y + S(8), textW2, S(20)),
                    isDragged ? Theme.TextMuted : Theme.Text,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(
                    g,
                    folder,
                    _rowPathFont ?? Font,
                    new Rectangle(textX, rowRect.Y + S(29), textW2, S(17)),
                    Theme.TextMuted,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

                // Row action buttons: Up, Down, Remove.
                DrawActionButton(g, upRect, IconKind.ChevronUp, i > 0, i == _hoveredRow && _hoveredAction == RowAction.Up && _draggingRow < 0, danger: false);
                DrawActionButton(g, downRect, IconKind.ChevronDown, i < _items.Count - 1, i == _hoveredRow && _hoveredAction == RowAction.Down && _draggingRow < 0, danger: false);
                DrawActionButton(g, removeRect, IconKind.Close, true, i == _hoveredRow && _hoveredAction == RowAction.Remove && _draggingRow < 0, danger: true);

                if (i < _items.Count - 1)
                {
                    using var sep = new Pen(Theme.Border, 1f);
                    g.DrawLine(sep, rowRect.X + S(10), rowY + rowH - 1, rowRect.Right - S(6), rowY + rowH - 1);
                }
            }

            if (_draggingRow >= 0 && _dropInsertIndex >= 0 &&
                _dropInsertIndex != _draggingRow && _dropInsertIndex != _draggingRow + 1)
            {
                var lineY = startY + _dropInsertIndex * rowH;
                var lineLeft = S(10);
                var lineRight = Math.Max(lineLeft + 20, w - rightPad - S(8));
                using var barPen = new Pen(Theme.Accent, Math.Max(2f, 2f * _scale));
                g.DrawLine(barPen, lineLeft + S(3), lineY, lineRight - S(3), lineY);
                var dotR = Math.Max(3, S(3));
                using var dotBrush = new SolidBrush(Theme.Accent);
                g.FillEllipse(dotBrush, lineLeft, lineY - dotR, dotR * 2, dotR * 2);
                g.FillEllipse(dotBrush, lineRight - dotR * 2, lineY - dotR, dotR * 2, dotR * 2);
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

    private Rectangle GetEmptyActionRect()
    {
        var w = Math.Max(120, _listCard.ClientSize.Width);
        var h = Math.Max(120, _listCard.ClientSize.Height);
        var blockTop = Math.Max(S(20), (h - S(118)) / 2);
        var text = Strings.Get("MergeAddFiles");
        var textW = TextRenderer.MeasureText(text, _controlFont ?? Font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
        var btnW = Math.Max(S(136), S(14) + S(6) + textW + S(28));
        var btnH = S(32);
        return new Rectangle((w - btnW) / 2, blockTop + S(28) + S(10) + S(36) + S(10), btnW, btnH);
    }

    private Rectangle GetGripRect(Rectangle rowRect)
        => new(rowRect.X + S(4), rowRect.Y + S(8), S(16), Math.Max(16, rowRect.Height - S(16)));

    private Rectangle GetRangePillRect(Rectangle rowRect, int rightEdge)
    {
        var pillW = S(RangePillWidth);
        var pillH = S(RangePillHeight);
        return new Rectangle(rightEdge - pillW, rowRect.Y + (rowRect.Height - pillH) / 2, pillW, pillH);
    }

    private Rectangle GetRowRect(int rowIndex)
    {
        var w = _listCard.ClientSize.Width;
        var rightPad = _listScroll.Visible ? _listScroll.Width + S(6) : S(8);
        var rowH = S(ListRowHeight);
        var rowY = S(4) - _scrollOffset + rowIndex * rowH;
        return new Rectangle(S(6), rowY + S(2), Math.Max(40, w - rightPad - S(6)), rowH - S(4));
    }

    private Rectangle GetRowRangePillRect(int rowIndex)
    {
        var rowRect = GetRowRect(rowIndex);
        var item = _items[rowIndex];
        var (upRect, _, _) = GetRowActionRects(rowIndex, rowRect);
        var badgeRight = upRect.Left - S(8);
        var rangeRight = badgeRight;
        if (item.RequiresPassword)
        {
            rangeRight = badgeRight - S(14) - S(8);
        }
        else if (item.PageCount is int totalPages)
        {
            var rangeResult = item.ParseRange();
            var displayCount = rangeResult.IsValid && rangeResult.SelectedPageCount is int selectedCount
                ? selectedCount
                : totalPages;
            var pageText = Strings.Format("MergePagesShort", displayCount);
            var textW = TextRenderer.MeasureText(pageText, _badgeFont ?? Font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
            var pillW = Math.Max(S(38), textW + S(12));
            rangeRight = badgeRight - pillW - S(8);
        }
        return GetRangePillRect(rowRect, rangeRight);
    }

    private void EnsureRowVisible(int rowIndex)
    {
        var rowH = S(ListRowHeight);
        var rowTop = S(4) + rowIndex * rowH;
        var rowBottom = rowTop + rowH;
        if (rowTop < _scrollOffset)
        {
            _scrollOffset = rowTop;
            _listSmooth.Sync(_scrollOffset);
            _listScrollTimer.Stop();
        }
        else if (rowBottom > _scrollOffset + _listCard.ClientSize.Height)
        {
            _scrollOffset = rowBottom - _listCard.ClientSize.Height;
            _listSmooth.Sync(_scrollOffset);
            _listScrollTimer.Stop();
        }
        SyncScroll();
        _listCard.Invalidate();
    }

    private void BeginEditPageRange(int rowIndex)
    {
        if (rowIndex < 0 || rowIndex >= _items.Count)
        {
            return;
        }
        _toolTip.Dismiss();
        _editingRangeRow = rowIndex;
        var pillRect = GetRowRangePillRect(rowIndex);
        _rangeEditorHost.Bounds = pillRect;
        var padX = S(6);
        var textH = Math.Max(S(16), _rangeEditor.PreferredHeight);
        _rangeEditor.Bounds = new Rectangle(
            padX,
            Math.Max(1, (pillRect.Height - textH) / 2),
            Math.Max(20, pillRect.Width - padX * 2),
            textH);
        var item = _items[rowIndex];
        var valid = item.ParseRange().IsValid;
        _rangeEditor.BackColor = valid ? Theme.SurfaceAlt : Theme.DangerHover;
        _updatingRangeEditor = true;
        try
        {
            _rangeEditor.ResetHistory(item.PageRange);
        }
        finally
        {
            _updatingRangeEditor = false;
        }
        _rangeEditorHost.Visible = true;
        _rangeEditorHost.BringToFront();
        _rangeEditorHost.Invalidate();
        _rangeEditor.Focus();
        _rangeEditor.SelectAll();
        _listCard.Invalidate();
    }

    private void EndEditPageRange()
    {
        if (_editingRangeRow < 0 && !_rangeEditorHost.Visible)
        {
            return;
        }
        _editingRangeRow = -1;
        _rangeEditorHost.Visible = false;
        UpdateState();
    }

    private (int Row, RowAction Action) HitTestList(Point pt)
    {
        if (_items.Count == 0)
        {
            return (-1, RowAction.None);
        }
        var rowH = S(ListRowHeight);
        var startY = S(4) - _scrollOffset;
        var rowIndex = (pt.Y - startY) / rowH;
        if (pt.Y < startY || rowIndex < 0 || rowIndex >= _items.Count)
        {
            return (-1, RowAction.None);
        }

        var rowRect = GetRowRect(rowIndex);
        if (!rowRect.Contains(pt))
        {
            return (-1, RowAction.None);
        }
        var (up, down, remove) = GetRowActionRects(rowIndex, rowRect);
        if (up.Contains(pt) && rowIndex > 0) return (rowIndex, RowAction.Up);
        if (down.Contains(pt) && rowIndex < _items.Count - 1) return (rowIndex, RowAction.Down);
        if (remove.Contains(pt)) return (rowIndex, RowAction.Remove);
        if (GetRowRangePillRect(rowIndex).Contains(pt)) return (rowIndex, RowAction.PageRange);
        if (GetGripRect(rowRect).Contains(pt)) return (rowIndex, RowAction.Grip);
        return (rowIndex, RowAction.None);
    }

    private void OnListMouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left)
        {
            return;
        }
        var (row, action) = HitTestList(e.Location);
        if (row >= 0 && action is RowAction.Grip or RowAction.None && _items.Count >= 2)
        {
            _dragCandidateRow = row;
            _dragStartPoint = e.Location;
        }
        else
        {
            _dragCandidateRow = -1;
        }
    }

    private void OnListMouseMove(object? sender, MouseEventArgs e)
    {
        if (_items.Count == 0)
        {
            var overEmptyAction = GetEmptyActionRect().Contains(e.Location);
            if (overEmptyAction != _hoverEmptyAction)
            {
                _hoverEmptyAction = overEmptyAction;
                _listCard.Cursor = overEmptyAction ? Cursors.Hand : Cursors.Default;
                _listCard.Invalidate();
            }
            return;
        }
        if (_hoverEmptyAction)
        {
            _hoverEmptyAction = false;
        }

        if (_dragCandidateRow >= 0 && (e.Button & MouseButtons.Left) != 0 && _draggingRow < 0)
        {
            if (Math.Abs(e.Y - _dragStartPoint.Y) >= S(5))
            {
                _draggingRow = _dragCandidateRow;
                _dropInsertIndex = _draggingRow;
                EndEditPageRange();
                _toolTip.Dismiss();
                _listCard.Capture = true;
                _listCard.Cursor = Cursors.SizeNS;
                _listCard.Invalidate();
            }
            return;
        }

        if (_draggingRow >= 0)
        {
            var rowH = S(ListRowHeight);
            var startY = S(4) - _scrollOffset;
            if (e.Y < S(20) && _scrollOffset > 0)
            {
                _scrollOffset = Math.Max(0, _scrollOffset - S(8));
                _listSmooth.Sync(_scrollOffset);
                _listScrollTimer.Stop();
                SyncScroll();
            }
            else if (e.Y > _listCard.ClientSize.Height - S(20) && _listScroll.Visible)
            {
                _scrollOffset += S(8);
                _listSmooth.Sync(_scrollOffset);
                _listScrollTimer.Stop();
                SyncScroll();
            }
            _dropInsertIndex = Math.Clamp((e.Y - startY + rowH / 2) / rowH, 0, _items.Count);
            _listCard.Invalidate();
            return;
        }

        var (row, action) = HitTestList(e.Location);
        if (row != _hoveredRow || action != _hoveredAction)
        {
            _hoveredRow = row;
            _hoveredAction = action;
            _listCard.Cursor = action switch
            {
                RowAction.PageRange => Cursors.IBeam,
                RowAction.Grip => _items.Count >= 2 ? Cursors.SizeAll : Cursors.Default,
                RowAction.Up or RowAction.Down or RowAction.Remove => Cursors.Hand,
                _ => Cursors.Default,
            };
            UpdateRowActionToolTip(row, action);
            _listCard.Invalidate();
        }
    }

    private void OnListMouseUp(object? sender, MouseEventArgs e)
    {
        _dragCandidateRow = -1;
        if (_draggingRow >= 0)
        {
            FinishRowDrag(commit: e.Button == MouseButtons.Left);
        }
    }

    private void FinishRowDrag(bool commit)
    {
        var from = _draggingRow;
        var insertAt = _dropInsertIndex;
        _dragCandidateRow = -1;
        _draggingRow = -1;
        _dropInsertIndex = -1;
        if (_listCard.Capture)
        {
            _listCard.Capture = false;
        }
        _listCard.Cursor = Cursors.Default;
        if (commit && from >= 0 && insertAt >= 0)
        {
            var target = insertAt > from ? insertAt - 1 : insertAt;
            ReorderItem(from, target);
        }
        else
        {
            _listCard.Invalidate();
        }
    }

    private void CancelRowDrag() => FinishRowDrag(commit: false);

    private void UpdateRowActionToolTip(int row, RowAction action)
    {
        if (row < 0 || row >= _items.Count || action == RowAction.None)
        {
            _toolTip.Dismiss();
            return;
        }
        var rowRect = GetRowRect(row);
        var (up, down, remove) = GetRowActionRects(row, rowRect);
        var (rect, key) = action switch
        {
            RowAction.Up => (up, "MergeMoveUp"),
            RowAction.Down => (down, "MergeMoveDown"),
            RowAction.Remove => (remove, "MergeRemoveFile"),
            RowAction.Grip => _items.Count >= 2
                ? (GetGripRect(rowRect), "MergeDragHandleHint")
                : (Rectangle.Empty, string.Empty),
            RowAction.PageRange => (
                GetRowRangePillRect(row),
                _items[row].ParseRange().IsValid ? "MergePageRangeHint" : "MergePageRangeInvalid"),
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
        if (_items.Count == 0)
        {
            if (GetEmptyActionRect().Contains(e.Location))
            {
                BrowseAndAddFiles();
            }
            return;
        }
        var (row, action) = HitTestList(e.Location);
        if (row < 0)
        {
            EndEditPageRange();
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
            case RowAction.PageRange:
                BeginEditPageRange(row);
                break;
            default:
                EndEditPageRange();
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
