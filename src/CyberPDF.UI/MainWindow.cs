using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using CyberPDF.Common.I18n;
using CyberPDF.Common.Settings;
using CyberPDF.Common.Shell;
using CyberPDF.Core.Documents;
using CyberPDF.Core.Rendering;
using CyberPDF.Core.Search;
using CyberPDF.UI.Controls;
using CyberPDF.UI.Services;
using CyberPDF.UI.Theming;

namespace CyberPDF.UI;

/// <summary>
/// Main reader window: a toolbar, the page surface and a status bar. Frameless
/// with a custom title strip, matching the suite's chrome.
/// </summary>
public sealed partial class MainWindow : Form
{
    private const string SettingsShortcut = "Ctrl+,";
    private const int TitleBarHeight = 34;
    private const int ToolbarHeight = 44;
    private const int StatusBarHeight = 30;

    private readonly PdfEngine _engine;
    private readonly AppSettings _settings;
    private readonly SettingsStore _store;
    private readonly AnnotationStore _annotationStore = new();
    private readonly AnnotationSet _annotations;
    private AnnotationLoadResult? _pendingAnnotationLoadWarning;
    private bool _annotationSaveFailurePending;
    private bool _annotationSaveFailureReported;
    private DocumentAnnotations _currentAnnotations = new();

    private readonly BufferedPanel _titleBar = new();
    private readonly BufferedPanel _brandButton = new();
    private bool _brandHovered;
    private readonly TabStrip _tabStrip = new();
    private readonly BufferedPanel _toolbar = new();
    private readonly BufferedFlowLayoutPanel _toolbarFlow = new();
    private readonly BufferedPanel _toolbarOverflowHost = new();
    private readonly ToolButton _toolbarOverflowButton = new();
    private readonly List<ToolbarEntry> _toolbarEntries = new();
    private int[] _overflowEntryIndices = [];
    private ThemedContextMenu? _activeToolbarOverflowMenu;
    private long _toolbarOverflowDismissedOnButtonTick;
    private ThemedContextMenu? _activeMoreMenu;
    private long _moreMenuDismissedOnButtonTick;

    private sealed record ToolbarEntry(Control Control, bool IsSeparator, Func<ContextMenuItem>? MenuItemFactory);
    private readonly BufferedPanel _statusBar = new();
    private readonly BufferedPanel _contentHost = new();
    private readonly PageViewer _viewer;
    private readonly ThinScrollBar _scrollBar = new();
    private readonly ThinScrollBar _hScrollBar = new() { Orientation = ScrollBarOrientation.Horizontal };
    private readonly ToolButton _prevPageButton = new();
    private readonly ToolButton _nextPageButton = new();
    private readonly Label _pageLabel = new();
    private readonly UndoableTextBox _pageJumpField = new();
    private readonly InlineFieldHost _pageJumpHost;
    private readonly Label _zoomLabel = new();
    private readonly UndoableTextBox _zoomEditField = new();
    private readonly InlineFieldHost _zoomEditHost;
    private readonly BufferedPanel _zoomCluster = new();
    private readonly ToolButton _statusFitButton = new();
    private readonly ZoomSlider _zoomSlider = new();
    private readonly ZoomBanner _zoomBanner;
    private readonly SingleLineTitleLabel _titleLabel = new();
    private readonly ToolButton _openButton = new();
    private readonly ToolButton _zoomOutButton = new();
    private readonly ToolButton _zoomInButton = new();
    private readonly ToolButton _fitWidthButton = new();
    private readonly ToolButton _fitPageButton = new();
    private readonly ToolButton _viewModeButton = new();
    private readonly ToolButton _darkPageButton = new();
    private readonly ToolButton _rotateLeftButton = new();
    private readonly ToolButton _rotateRightButton = new();
    private readonly ToolButton _handToolButton = new();
    private readonly ToolButton _selectToolButton = new();
    private readonly ToolButton _moreButton = new();
    private readonly ToolButton _themeButton = new();
    private readonly BufferedPanel _titleBarSeparator = new();
    private readonly ToolButton _copyButton = new();
    private readonly ToolButton _highlightButton = new();
    private readonly ToolButton _bookmarkButton = new();
    private readonly ToolButton _searchButton = new();
    private readonly ToolButton _mergeButton = new();
    private readonly ToolButton _saveAsButton = new();
    private readonly ToolButton _printButton = new();
    private readonly ToolButton _settingsButton = new();
    private readonly BufferedPanel _searchBar = new();
    private readonly BufferedPanel _searchBoxHost = new();
    private readonly UndoableTextBox _searchField = new();
    private readonly ToolButton _matchCaseButton = new();
    private readonly ToolButton _wholeWordButton = new();
    private readonly Label _searchResults = new();
    private readonly ToolButton _searchPreviousButton = new();
    private readonly ToolButton _searchNextButton = new();
    private readonly ToolButton _searchCloseButton = new();
    private int _searchDividerX;
    private Rectangle _searchResultsPillRect;
    private readonly ToolButton _minimizeButton = new();
    private readonly ToolButton _maximizeButton = new();
    private readonly ToolButton _closeButton = new();
    private readonly ToolButton _sidePanelButton = new();
    private readonly SidePanelHandle _sidePanelHandle = new();
    private readonly SidePanel _sidePanel;
    private readonly WelcomeView _welcomeView;
    private ResizeBorderFilter? _resizeFilter;
    private ThemedToolTip? _toolTip;
    private TrayController? _trayController;

    private readonly List<DocumentSession> _sessions = new();

    /// <summary>Files whose engine open is in flight, normalized, so repeated requests do not create duplicate tabs.</summary>
    private readonly HashSet<string> _pendingOpens = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Closed document paths, most recent first, for Ctrl+Shift+T reopen.</summary>
    private readonly List<string> _closedPaths = new();

    /// <summary>
    /// Tab position where the next opened document lands, for files dropped on
    /// a specific strip slot. -1 means append as usual.
    /// </summary>
    private int _pendingInsertIndex = -1;

    /// <summary>
    /// Opens the dropped documents at the drop position, in order. Files that
    /// are already open move to the position like a dragged tab would.
    /// </summary>
    private void InsertDocumentsAt(IReadOnlyList<string> paths, int index)
    {
        var position = Math.Clamp(index, 0, _sessions.Count);
        foreach (var path in paths)
        {
            var normalized = NormalizePath(path);
            var existing = _sessions.FindIndex(s => string.Equals(s.FilePath, normalized, StringComparison.OrdinalIgnoreCase));
            if (existing >= 0)
            {
                var target = Math.Clamp(position, 0, _sessions.Count - 1);
                if (existing != target)
                {
                    var moved = _sessions[existing];
                    _sessions.RemoveAt(existing);
                    _sessions.Insert(target, moved);
                    if (_activeSessionIndex == existing)
                    {
                        _activeSessionIndex = target;
                    }
                    else if (existing < _activeSessionIndex && target >= _activeSessionIndex)
                    {
                        _activeSessionIndex--;
                    }
                    else if (existing > _activeSessionIndex && target <= _activeSessionIndex)
                    {
                        _activeSessionIndex++;
                    }
                }
                position = target + 1;
                ActivateSession(target);
                PersistSession();
                SyncTabStrip();
                continue;
            }

            _pendingInsertIndex = position;
            OpenDocument(path);
            // OnDocumentOpened advances the position as each insert lands.
            position++;
        }
    }
    private int _activeSessionIndex = -1;
    private bool _showingStartTab;
    private PdfDocument? _document;
    private bool _diagRequested;
    private bool _stressRequested;
    private bool _suppressPersistenceOnClose;
    private string? _documentPath;
    private float _zoom = 1f;
    private int _rotation;
    private bool _updatingScrollBar;
    private bool _fitPageActive;
    private bool _forceExit;
    private bool _closePromptOpen;
    private bool _reorderingPages;
    private bool _pendingReloadHud;
    private bool _suppressSidePanelModePersist;
    private long _titleLastClickTick;
    private Point _titleLastClickPoint;
    private string? _linkHoverPreview;

    public MainWindow(PdfEngine engine, AppSettings settings, SettingsStore store)
    {
        _engine = engine;
        _settings = settings;
        _store = store;
        var annotationLoad = _annotationStore.LoadWithStatus();
        _annotations = annotationLoad.Set;
        if (annotationLoad.RecoveredFromBackup
            || annotationLoad.CorruptBackupPath is not null
            || annotationLoad.MainFileUnreadable)
        {
            _pendingAnnotationLoadWarning = annotationLoad;
        }
        if (annotationLoad.RecoveredFromBackup)
        {
            // Promote the recovered copy back to annotations.json when the
            // filesystem allows it; the recovery file stays until then.
            _annotationStore.Save(_annotations);
        }
        _viewer = new PageViewer(engine);
        _sidePanel = new SidePanel(engine);
        _pageJumpHost = new InlineFieldHost(_pageJumpField);
        _zoomEditHost = new InlineFieldHost(_zoomEditField);
        _zoomBanner = new ZoomBanner(this);

        var windowIcon = LoadEmbeddedWindowIcon();
        if (windowIcon is not null)
        {
            Icon = windowIcon;
        }
        _welcomeView = new WelcomeView();
        _welcomeView.SetRecentFiles(_settings.RecentFiles);

        SuspendLayout();

        SyncTaskbarTitle();

        // The layout is authored at 96 DPI and WinForms scales every bound and
        // the base font from there. Without this, a 144 DPI monitor (150%)
        // renders hardcoded heights too small and clips captions.
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96f, 96f);

        FormBorderStyle = FormBorderStyle.None;
        StartPosition = TryGetValidStoredBounds(out _) ? FormStartPosition.Manual : FormStartPosition.CenterScreen;
        MinimumSize = new Size(560, 420);
        Padding = new Padding(1);

        _boundsSaveTimer.Tick += (_, _) =>
        {
            _boundsSaveTimer.Stop();
            PersistWindowBounds();
        };
        _explorerMergeTimer.Tick += (_, _) =>
        {
            _explorerMergeTimer.Stop();
            FlushExplorerMergeQueue();
        };

        Size = new Size(1100, 820);
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        DoubleBuffered = true;
        SetStyle(
            ControlStyles.AllPaintingInWmPaint
            | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw
            | ControlStyles.UserPaint,
            true);
        KeyPreview = true;
        Font = new Font("Segoe UI", 9f, FontStyle.Regular, GraphicsUnit.Point);
        AllowDrop = true;

        BuildTitleBar();
        BuildToolbar();
        BuildSearchBar();
        BuildStatusBar();
        BuildLayout();
        BuildToolTips();

        ResumeLayout(false);

        WireEvents();
        ApplyTheme();
        UpdateCommandStates();
        UpdateStatus();
    }

    // --- Construction -------------------------------------------------------

    private void BuildTitleBar()
    {
        _titleBar.Dock = DockStyle.Top;
        _titleBar.Height = TitleBarHeight;
        _titleBar.BackColor = Theme.Bg;
        _titleBar.Resize += (_, _) => PositionTitleLabel();

        _brandButton.Dock = DockStyle.Left;
        _brandButton.Width = 116;
        _brandButton.BackColor = Theme.Bg;
        _brandButton.Cursor = Cursors.Hand;
        _brandButton.AccessibleName = Strings.Get("AboutTitle");
        _brandButton.MouseEnter += (_, _) => { _brandHovered = true; _brandButton.Invalidate(); };
        _brandButton.MouseLeave += (_, _) => { _brandHovered = false; _brandButton.Invalidate(); };
        _brandButton.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                ShowAboutDialog();
            }
        };
        _brandButton.Paint += (_, e) =>
        {
            var scale = DeviceDpi / 96f;
            var iconSize = Math.Max(16, (int)Math.Round(18 * scale));
            var padX = Math.Max(6, (int)Math.Round(10 * scale));
            var gap = Math.Max(4, (int)Math.Round(6 * scale));
            ThemePainter.PrepareHighQuality(e.Graphics);

            var surface = _brandHovered ? Theme.Hover : Theme.Bg;
            if (_brandHovered)
            {
                var pill = Rectangle.Inflate(_brandButton.ClientRectangle, -(int)Math.Round(4 * scale), -(int)Math.Round(4 * scale));
                ThemePainter.FillRounded(e.Graphics, pill, 6, Theme.Hover);
            }

            var x = padX;
            var iy = (_brandButton.Height - iconSize) / 2;
            BrandIconPainter.Draw(e.Graphics, new Rectangle(x, iy, iconSize, iconSize));
            x += iconSize + gap;

            BrandIconPainter.DrawWordmark(e.Graphics, x, 0, _brandButton.Height, 13.5f * scale, GraphicsUnit.Pixel, surface);
        };

        _titleLabel.AutoSize = false;
        _titleLabel.Dock = DockStyle.None;
        _titleLabel.Anchor = AnchorStyles.None;
        _titleLabel.TextAlign = ContentAlignment.MiddleCenter;
        _titleLabel.Padding = Padding.Empty;
        _titleLabel.ForeColor = Theme.Text;
        _searchBar.BackColor = Theme.Surface;
        _sidePanel.BackColor = Theme.Surface;
        _searchField.BackColor = Theme.Canvas;
        _searchField.ForeColor = Theme.Text;
        _searchResults.ForeColor = Theme.TextMuted;
        _titleLabel.BackColor = Theme.Bg;
        _titleLabel.AutoEllipsis = true;
        _titleLabel.MouseDown += TitleBarMouseDown;
        _titleLabel.MouseDoubleClick += (_, _) => ToggleMaximize();

        _titleBar.MouseDown += TitleBarMouseDown;
        _titleBar.MouseDoubleClick += (_, _) => ToggleMaximize();

        ConfigureWindowButton(_themeButton, IconKind.ThemeDefault, Strings.Get("ChangeTheme"), CycleTheme);
        ConfigureWindowButton(_settingsButton, IconKind.Settings, Strings.Get("Settings"), ShowSettingsDialog);
        ConfigureWindowButton(_moreButton, IconKind.Dots, Strings.Get("MoreOptions"), ShowMoreMenu);
        ConfigureWindowButton(_minimizeButton, IconKind.Minimize, Strings.Get("Minimize"),
            () => WindowState = FormWindowState.Minimized);
        ConfigureWindowButton(_maximizeButton, IconKind.Maximize, Strings.Get("Maximize"), ToggleMaximize);
        ConfigureWindowButton(_closeButton, IconKind.Close, Strings.Get("CloseWindow"), Close);
        _closeButton.IsDanger = true;

        _titleBarSeparator.Dock = DockStyle.Right;
        _titleBarSeparator.Width = 13;
        _titleBarSeparator.Height = TitleBarHeight;
        _titleBarSeparator.BackColor = Theme.Bg;
        _titleBarSeparator.TabStop = false;
        _titleBarSeparator.Paint += (_, e) =>
        {
            var scale = DeviceDpi > 0 ? DeviceDpi / 96f : 1f;
            var lineHeight = Math.Max(12, (int)Math.Round(18 * scale));
            var x = _titleBarSeparator.Width / 2;
            var y = (_titleBarSeparator.Height - lineHeight) / 2;
            using var pen = new Pen(Theme.BorderStrong, 1f);
            e.Graphics.DrawLine(pen, x, y, x, y + lineHeight);
        };

        _titleBar.Controls.Add(_brandButton);
        // Right-docked controls lay out from last-added (rightmost) to first-added
        // (leftmost), yielding: [Theme] [Settings] [More] | [Min] [Max] [Close].
        _titleBar.Controls.Add(_themeButton);
        _titleBar.Controls.Add(_settingsButton);
        _titleBar.Controls.Add(_moreButton);
        _titleBar.Controls.Add(_titleBarSeparator);
        _titleBar.Controls.Add(_minimizeButton);
        _titleBar.Controls.Add(_maximizeButton);
        _titleBar.Controls.Add(_closeButton);
        _titleBar.Controls.Add(_titleLabel);
        PositionTitleLabel();
    }

    private static void ConfigureWindowButton(ToolButton button, IconKind icon, string accessibleName, Action onClick)
    {
        button.Icon = icon;
        button.Dock = DockStyle.Right;
        button.Width = 46;
        button.Height = TitleBarHeight;
        button.BackColor = Theme.Bg;
        button.IsWindowChrome = true;
        button.CornerRadius = 0;
        button.AccessibleName = accessibleName;
        button.Click += (_, _) => onClick();
    }

    private void BuildToolbar()
    {
        _toolbar.Dock = DockStyle.Top;
        _toolbar.Height = ToolbarHeight;
        _toolbar.BackColor = Theme.Surface;
        _toolbar.Padding = new Padding(0, 0, 0, 1);
        _toolbar.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.Border);
            e.Graphics.DrawLine(pen, 0, _toolbar.Height - 1, _toolbar.Width, _toolbar.Height - 1);
        };

        _toolbarFlow.Dock = DockStyle.Fill;
        _toolbarFlow.FlowDirection = FlowDirection.LeftToRight;
        _toolbarFlow.WrapContents = false;
        _toolbarFlow.Padding = new Padding(8, 6, 8, 5);
        _toolbarFlow.BackColor = Theme.Surface;

        _toolbarOverflowHost.Dock = DockStyle.Right;
        _toolbarOverflowHost.Width = 46;
        _toolbarOverflowHost.BackColor = Theme.Surface;
        _toolbarOverflowHost.Visible = false;
        _toolbarOverflowHost.Paint += (_, e) =>
        {
            var scale = DeviceDpi > 0 ? DeviceDpi / 96f : 1f;
            var x = Math.Max(1, (int)Math.Round(2 * scale));
            var padY = Math.Max(4, (int)Math.Round(9 * scale));
            using var pen = new Pen(Theme.Border, 1f);
            e.Graphics.DrawLine(pen, x, padY, x, Math.Max(padY + 1, _toolbarOverflowHost.Height - padY - 1));
        };

        _toolbarOverflowButton.Icon = IconKind.ChevronsRight;
        _toolbarOverflowButton.BackColor = Theme.Surface;
        _toolbarOverflowButton.CornerRadius = 6;
        _toolbarOverflowButton.Size = new Size(34, 32);
        _toolbarOverflowButton.AccessibleName = Strings.Get("ToolbarOverflow");
        _toolbarOverflowButton.Click += (_, _) => ShowToolbarOverflowMenu();
        _toolbarOverflowHost.Controls.Add(_toolbarOverflowButton);

        ConfigureButton(_openButton, IconKind.Open, Strings.Get("Open"), OpenFile);
        ConfigureButton(_zoomOutButton, IconKind.ZoomOut, null, () => ChangeZoom(1 / 1.25f));
        ConfigureButton(_zoomInButton, IconKind.ZoomIn, null, () => ChangeZoom(1.25f));
        ConfigureButton(_fitWidthButton, IconKind.FitWidth, null, FitWidth);
        ConfigureButton(_fitPageButton, IconKind.FitPage, null, FitPage);
        ConfigureButton(_viewModeButton, IconKind.ContinuousPage, null, ShowViewModeMenu);
        ConfigureButton(_darkPageButton, IconKind.InvertColors, null, ToggleDarkPageMode);
        ConfigureButton(_rotateLeftButton, IconKind.RotateLeft, null, () => Rotate(-90));
        ConfigureButton(_rotateRightButton, IconKind.RotateRight, null, () => Rotate(90));
        ConfigureButton(_handToolButton, IconKind.Hand, null, () => SetActiveTool(ViewerTool.Pan));
        _handToolButton.AccessibleName = Strings.Get("HandTool");
        ConfigureButton(_selectToolButton, IconKind.TextCursor, null, () => SetActiveTool(ViewerTool.Select));
        _selectToolButton.AccessibleName = Strings.Get("SelectTool");
        ConfigureButton(_copyButton, IconKind.Copy, Strings.Get("Copy"), CopySelection);
        _copyButton.Name = "CopyButton";
        _copyButton.Enabled = false;
        ConfigureButton(_highlightButton, IconKind.Highlight, null, OnHighlightButtonClick);
        _highlightButton.AccessibleName = Strings.Get("Highlight");
        _highlightButton.IndicatorColor = Theme.HighlightColor(_settings.HighlightColor);
        _highlightButton.MouseUp += (_, e) =>
        {
            if (e.Button == MouseButtons.Right && _document is not null && !_showingStartTab)
            {
                ShowHighlightColorMenu();
            }
        };
        _highlightButton.Enabled = false;
        ConfigureButton(_bookmarkButton, IconKind.Bookmark, null, ToggleCurrentPageBookmark);
        _bookmarkButton.AccessibleName = Strings.Get("ToggleBookmark");
        ConfigureButton(_searchButton, IconKind.Search, null, OpenSearch);
        ConfigureButton(_mergeButton, IconKind.Merge, null, () => ShowMergeDialog());
        _mergeButton.AccessibleName = Strings.Get("MergeDocuments");
        ConfigureButton(_saveAsButton, IconKind.Save, null, SaveAsDocument);
        _saveAsButton.AccessibleName = Strings.Get("SaveAs");
        ConfigureButton(_printButton, IconKind.Print, null, PrintDocument);
        ConfigureButton(_sidePanelButton, IconKind.SidePanel, null, ToggleSidePanel);

        void AddToolbarButton(Control control, Func<ContextMenuItem> factory)
        {
            _toolbarFlow.Controls.Add(control);
            _toolbarEntries.Add(new ToolbarEntry(control, IsSeparator: false, factory));
        }

        void AddToolbarSeparator()
        {
            var sep = Separator();
            _toolbarFlow.Controls.Add(sep);
            _toolbarEntries.Add(new ToolbarEntry(sep, IsSeparator: true, null));
        }

        AddToolbarButton(_openButton, () => new ContextMenuItem(Strings.Get("Open"), OpenFile, IconKind.Open, true) { InputGestureText = "Ctrl+O" });
        AddToolbarButton(_sidePanelButton, () => new ContextMenuItem(Strings.Get("ToggleSidePanel"), ToggleSidePanel, _sidePanel.Visible ? IconKind.Check : IconKind.SidePanel, _sidePanelButton.Enabled) { InputGestureText = "F4" });
        AddToolbarSeparator();
        AddToolbarButton(_fitWidthButton, () => new ContextMenuItem(Strings.Get("FitWidth"), FitWidth, _fitWidthButton.IsActive ? IconKind.Check : IconKind.FitWidth, _fitWidthButton.Enabled) { InputGestureText = "Alt+W" });
        AddToolbarButton(_fitPageButton, () => new ContextMenuItem(Strings.Get("FitPage"), FitPage, _fitPageButton.IsActive ? IconKind.Check : IconKind.FitPage, _fitPageButton.Enabled) { InputGestureText = "Alt+P" });
        AddToolbarButton(_viewModeButton, () => new ContextMenuItem(Strings.Get("ViewMode"), null, _viewModeButton.Icon, _viewModeButton.Enabled, children: BuildViewModeMenuItems()));
        AddToolbarButton(_darkPageButton, () => new ContextMenuItem(Strings.Get("DarkPageMode"), ToggleDarkPageMode, _darkPageButton.IsActive ? IconKind.Check : IconKind.InvertColors, _darkPageButton.Enabled) { InputGestureText = "Alt+N" });
        AddToolbarSeparator();
        AddToolbarButton(_rotateLeftButton, () => new ContextMenuItem(Strings.Get("RotateLeft"), () => Rotate(-90), IconKind.RotateLeft, _rotateLeftButton.Enabled) { InputGestureText = "Alt+R" });
        AddToolbarButton(_rotateRightButton, () => new ContextMenuItem(Strings.Get("RotateRight"), () => Rotate(90), IconKind.RotateRight, _rotateRightButton.Enabled) { InputGestureText = "Ctrl+R" });
        AddToolbarSeparator();
        AddToolbarButton(_handToolButton, () => new ContextMenuItem(Strings.Get("HandTool"), () => SetActiveTool(ViewerTool.Pan), _handToolButton.IsActive ? IconKind.Check : IconKind.Hand, _handToolButton.Enabled) { InputGestureText = "Alt+H" });
        AddToolbarButton(_selectToolButton, () => new ContextMenuItem(Strings.Get("SelectTool"), () => SetActiveTool(ViewerTool.Select), _selectToolButton.IsActive ? IconKind.Check : IconKind.TextCursor, _selectToolButton.Enabled) { InputGestureText = "Alt+S" });
        AddToolbarSeparator();
        AddToolbarButton(_copyButton, () => new ContextMenuItem(Strings.Get("Copy"), CopySelection, IconKind.Copy, _copyButton.Enabled) { InputGestureText = "Ctrl+C" });
        AddToolbarButton(_highlightButton, () => new ContextMenuItem(Strings.Get("Highlight"), null, IconKind.Highlight, _highlightButton.Enabled, Theme.HighlightColor(_settings.HighlightColor), children: BuildHighlightColorMenuItems()));
        AddToolbarButton(_bookmarkButton, () => new ContextMenuItem(
            IsCurrentPageBookmarked() ? Strings.Get("RemoveBookmark") : Strings.Get("AddBookmark"),
            ToggleCurrentPageBookmark,
            IsCurrentPageBookmarked() ? IconKind.BookmarkFilled : IconKind.Bookmark,
            _bookmarkButton.Enabled)
        { InputGestureText = "Ctrl+B" });
        AddToolbarSeparator();
        AddToolbarButton(_searchButton, () => new ContextMenuItem(Strings.Get("Search"), OpenSearch, _searchButton.IsActive ? IconKind.Check : IconKind.Search, _searchButton.Enabled) { InputGestureText = "Ctrl+F" });
        AddToolbarButton(_mergeButton, () => new ContextMenuItem(Strings.Get("MergeDocuments"), () => ShowMergeDialog(), IconKind.Merge, _mergeButton.Enabled));
        AddToolbarButton(_saveAsButton, () => new ContextMenuItem(Strings.Get("SaveAs"), SaveAsDocument, IconKind.Save, _saveAsButton.Enabled) { InputGestureText = "Ctrl+S" });
        AddToolbarButton(_printButton, () => new ContextMenuItem(Strings.Get("Print"), PrintDocument, IconKind.Print, _printButton.Enabled) { InputGestureText = "Ctrl+P" });

        // Add Fill before Right so WinForms lays _toolbarFlow out against _toolbarOverflowHost.
        _toolbar.Controls.Add(_toolbarFlow);
        _toolbar.Controls.Add(_toolbarOverflowHost);
        _toolbar.SizeChanged += (_, _) => UpdateToolbarOverflowLayout();
    }

    private void UpdateToolbarOverflowLayout()
    {
        if (IsDisposed || _toolbar.ClientSize.Width <= 0 || _toolbarEntries.Count == 0)
        {
            return;
        }

        var scale = DeviceDpi > 0 ? DeviceDpi / 96f : 1f;
        int S(int px) => Math.Max(1, (int)Math.Round(px * scale));

        var hostWidth = S(46);
        if (_toolbarOverflowHost.Width != hostWidth)
        {
            _toolbarOverflowHost.Width = hostWidth;
        }
        var btnSize = new Size(S(34), S(32));
        var btnBounds = new Rectangle(S(6), _toolbarFlow.Padding.Top, btnSize.Width, btnSize.Height);
        if (_toolbarOverflowButton.Bounds != btnBounds)
        {
            _toolbarOverflowButton.Bounds = btnBounds;
        }

        var items = new ToolbarLayoutItem[_toolbarEntries.Count];
        for (var i = 0; i < _toolbarEntries.Count; i++)
        {
            var entry = _toolbarEntries[i];
            items[i] = new ToolbarLayoutItem(entry.Control.Width + entry.Control.Margin.Horizontal, entry.IsSeparator);
        }

        // Measure against _toolbar.ClientSize.Width (not _toolbarFlow.ClientSize.Width)
        // so toggling _toolbarOverflowHost.Visible cannot oscillate.
        var availableWidth = Math.Max(0, _toolbar.ClientSize.Width - _toolbarFlow.Padding.Horizontal);
        var plan = ToolbarOverflowLayout.Compute(items, availableWidth, hostWidth);

        _toolbarFlow.SuspendLayout();
        try
        {
            for (var i = 0; i < _toolbarEntries.Count; i++)
            {
                var ctrl = _toolbarEntries[i].Control;
                if (ctrl.Visible != plan.VisibleFlags[i])
                {
                    ctrl.Visible = plan.VisibleFlags[i];
                }
            }
        }
        finally
        {
            _toolbarFlow.ResumeLayout(true);
        }

        _overflowEntryIndices = plan.OverflowIndices;
        if (_toolbarOverflowHost.Visible != plan.HasOverflow)
        {
            _toolbarOverflowHost.Visible = plan.HasOverflow;
        }
        if (!plan.HasOverflow && _activeToolbarOverflowMenu is { IsDisposed: false, Visible: true } openMenu)
        {
            openMenu.Close();
        }
    }

    internal IReadOnlyList<ContextMenuItem> BuildToolbarOverflowItems()
    {
        if (_overflowEntryIndices.Length == 0)
        {
            return [];
        }

        var items = new List<ContextMenuItem>(_overflowEntryIndices.Length);
        foreach (var index in _overflowEntryIndices)
        {
            if (index < 0 || index >= _toolbarEntries.Count)
            {
                continue;
            }
            var entry = _toolbarEntries[index];
            items.Add(entry.IsSeparator ? ContextMenuItem.Separator() : entry.MenuItemFactory!());
        }
        return items;
    }

    internal static bool ShouldRecordMenuButtonDismiss(ToolStripDropDownCloseReason reason, bool cursorOverButton)
        => reason == ToolStripDropDownCloseReason.AppClicked && cursorOverButton;

    internal static bool ShouldSuppressMenuReopen(long nowTick, long dismissedTick, long windowMs = 400)
        => dismissedTick != 0 && nowTick - dismissedTick >= 0 && nowTick - dismissedTick <= windowMs;

    private static bool IsCursorOverControl(Control control)
        => !control.IsDisposed
           && control.IsHandleCreated
           && control.RectangleToScreen(control.ClientRectangle).Contains(Cursor.Position);

    private void ShowToolbarOverflowMenu()
    {
        var items = BuildToolbarOverflowItems();
        if (items.Count == 0)
        {
            return;
        }

        if (_activeToolbarOverflowMenu is { IsDisposed: false, Visible: true } existing)
        {
            _toolbarOverflowDismissedOnButtonTick = 0;
            existing.Close();
            return;
        }

        if (ShouldSuppressMenuReopen(Environment.TickCount64, _toolbarOverflowDismissedOnButtonTick))
        {
            _toolbarOverflowDismissedOnButtonTick = 0;
            return;
        }

        var menu = ThemedContextMenu.Create(items.ToArray());
        _activeToolbarOverflowMenu = menu;
        _toolbarOverflowButton.IsActive = true;
        menu.Closed += (_, e) =>
        {
            if (ReferenceEquals(_activeToolbarOverflowMenu, menu))
            {
                if (ShouldRecordMenuButtonDismiss(e.CloseReason, IsCursorOverControl(_toolbarOverflowButton)))
                {
                    _toolbarOverflowDismissedOnButtonTick = Environment.TickCount64;
                }
                _activeToolbarOverflowMenu = null;
                if (!_toolbarOverflowButton.IsDisposed)
                {
                    _toolbarOverflowButton.IsActive = false;
                }
            }
        };
        var anchor = _toolbarOverflowButton.PointToScreen(new Point(_toolbarOverflowButton.Width - menu.PreferredSize.Width, _toolbarOverflowButton.Height + 2));
        menu.ShowClamped(anchor);
    }

    internal ThemedContextMenu? ActiveToolbarOverflowMenuForTest => _activeToolbarOverflowMenu;

    internal void ShowToolbarOverflowForTest() => ShowToolbarOverflowMenu();

    private static Panel Separator() => new Panel
    {
        Width = 1,
        Height = 22,
        Margin = new Padding(6, 3, 6, 3),
        BackColor = Theme.Border,
    };

    private static void ConfigureButton(ToolButton button, IconKind icon, string? text, Action onClick)
    {
        button.Icon = icon;
        if (text is not null)
        {
            button.Text = text;
        }
        button.BackColor = Theme.Surface;
        button.Margin = new Padding(1, 0, 1, 0);
        button.Size = text is null ? new Size(34, 32) : button.MeasurePreferredSize();
        // Icon-only buttons take their accessible name from
        // RefreshLocalization, in every shipped locale; falling back to the
        // enum name here would leak English to screen readers.
        if (text is not null)
        {
            button.AccessibleName = text;
        }
        button.Click += (_, _) => onClick();
    }

    private void BuildSearchBar()
    {
        _searchBar.Dock = DockStyle.None;
        _searchBar.Anchor = AnchorStyles.Top | AnchorStyles.Left;
        _searchBar.Size = new Size(376, 44);
        _searchBar.BackColor = Theme.Surface;
        _searchBar.Visible = false;
        _searchBar.SizeChanged += (_, _) => UpdateSearchPillRegion();
        _searchBar.Paint += (_, e) =>
        {
            var g = e.Graphics;
            ThemePainter.PrepareHighQuality(g);
            var scale = DeviceDpi > 0 ? DeviceDpi / 96f : 1f;
            var radius = Math.Max(6, (int)Math.Round(10 * scale));
            var rect = new Rectangle(0, 0, Math.Max(1, _searchBar.Width - 1), Math.Max(1, _searchBar.Height - 1));
            ThemePainter.FillRounded(g, rect, radius, Theme.Surface);

            if (rect.Width > radius * 2 + 4)
            {
                using var specPen = new Pen(Theme.AboutTopSpecularity, 1f);
                g.DrawLine(specPen, rect.Left + radius, 1, rect.Right - radius, 1);
            }

            if (_searchResults.Visible && !_searchResultsPillRect.IsEmpty)
            {
                var noResults = !string.IsNullOrEmpty(_viewer.SearchTerm) && _viewer.MatchCount == 0;
                var pillFill = noResults
                    ? Theme.Blend(Theme.Surface, Theme.DangerHover, 0.16)
                    : Theme.SurfaceAlt;
                var pillBorder = noResults
                    ? Theme.Blend(Theme.Border, Theme.DangerHover, 0.45)
                    : Theme.Border;
                var pillRadius = Math.Max(4, (int)Math.Round(6 * scale));
                ThemePainter.FillRounded(g, _searchResultsPillRect, pillRadius, pillFill);
                ThemePainter.DrawRounded(g, _searchResultsPillRect, pillRadius, pillBorder, 1f);
            }

            if (_searchDividerX > 0 && _searchDividerX < _searchBar.Width - 4)
            {
                var padY = (int)Math.Round(9 * scale);
                using var sep = new Pen(Theme.Border, 1f);
                g.DrawLine(sep, _searchDividerX, padY, _searchDividerX, Math.Max(padY + 1, _searchBar.Height - padY));
            }

            ThemePainter.DrawRounded(g, rect, radius, Theme.BorderStrong, 1f);
        };

        // Rounded themed container with leading search icon around a borderless
        // UndoableTextBox so the search box matches Settings/Shortcuts modals.
        _searchBoxHost.Size = new Size(210, 28);
        _searchBoxHost.BackColor = Theme.Surface;
        _searchBoxHost.Cursor = Cursors.IBeam;
        _searchBoxHost.Click += (_, _) => _searchField.Focus();
        _searchBoxHost.Paint += (_, e) =>
        {
            var g = e.Graphics;
            ThemePainter.PrepareHighQuality(g);
            var scale = DeviceDpi > 0 ? DeviceDpi / 96f : 1f;
            var rect = new Rectangle(0, 0, Math.Max(1, _searchBoxHost.Width - 1), Math.Max(1, _searchBoxHost.Height - 1));
            var radius = Math.Max(4, (int)Math.Round(7 * scale));
            ThemePainter.FillRounded(g, rect, radius, Theme.Canvas);
            ThemePainter.DrawRounded(g, rect, radius, _searchField.Focused ? Theme.Accent : Theme.Border, _searchField.Focused ? 1.4f : 1f);

            var iconSize = Math.Max(11, (int)Math.Round(13 * scale));
            var iconRect = new Rectangle(
                Math.Max(6, (int)Math.Round(9 * scale)),
                (_searchBoxHost.Height - iconSize) / 2,
                iconSize,
                iconSize);
            var iconInk = _searchField.Focused
                ? (Theme.CurrentTheme == AppTheme.Gray ? Theme.Text : Theme.Accent)
                : Theme.TextMuted;
            Icons.Draw(g, IconKind.Search, iconRect, iconInk, 1.45f);
        };

        _searchField.Name = "SearchField";
        _searchField.BorderStyle = BorderStyle.None;
        _searchField.BackColor = Theme.Canvas;
        _searchField.ForeColor = Theme.Text;
        _searchField.Dock = DockStyle.Fill;
        _searchField.CueText = Strings.Get("SearchPlaceholder");
        _searchField.TextChanged += (_, _) => RunSearch();
        _searchField.KeyDown += OnSearchFieldKeyDown;
        _searchField.GotFocus += (_, _) => _searchBoxHost.Invalidate();
        _searchField.LostFocus += (_, _) => _searchBoxHost.Invalidate();
        _searchBoxHost.Controls.Add(_searchField);

        ConfigureButton(_matchCaseButton, IconKind.None, "Aa", () =>
        {
            _matchCaseButton.IsActive = !_matchCaseButton.IsActive;
            RunSearch();
        });
        _matchCaseButton.AccessibleName = Strings.Get("MatchCase");

        ConfigureButton(_wholeWordButton, IconKind.None, "ab", () =>
        {
            _wholeWordButton.IsActive = !_wholeWordButton.IsActive;
            RunSearch();
        });
        _wholeWordButton.AccessibleName = Strings.Get("WholeWord");

        _searchResults.Name = "SearchResults";
        _searchResults.AutoSize = false;
        _searchResults.UseMnemonic = false;
        _searchResults.Visible = false;
        _searchResults.TextAlign = ContentAlignment.MiddleCenter;
        _searchResults.ForeColor = Theme.TextMuted;
        _searchResults.BackColor = Theme.SurfaceAlt;

        ConfigureButton(_searchPreviousButton, IconKind.ChevronUp, null, () => _viewer.GoToPreviousMatch());
        ConfigureButton(_searchNextButton, IconKind.ChevronDown, null, () => _viewer.GoToNextMatch());
        ConfigureButton(_searchCloseButton, IconKind.Close, null, CloseSearch);
        _searchCloseButton.AccessibleName = Strings.Get("SearchClear");

        _searchBar.Controls.Add(_searchBoxHost);
        _searchBar.Controls.Add(_matchCaseButton);
        _searchBar.Controls.Add(_wholeWordButton);
        _searchBar.Controls.Add(_searchResults);
        _searchBar.Controls.Add(_searchPreviousButton);
        _searchBar.Controls.Add(_searchNextButton);
        _searchBar.Controls.Add(_searchCloseButton);

        LayoutSearchPill();
    }

    private void BuildStatusBar()
    {
        _statusBar.Dock = DockStyle.Bottom;
        _statusBar.Height = StatusBarHeight;
        _statusBar.BackColor = Theme.Surface;
        _statusBar.Padding = new Padding(0, 1, 0, 0);
        _statusBar.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.Border);
            e.Graphics.DrawLine(pen, 0, 0, _statusBar.Width, 0);
        };

        _prevPageButton.Icon = IconKind.PreviousPage;
        _prevPageButton.Dock = DockStyle.Left;
        _prevPageButton.Width = 28;
        _prevPageButton.CornerRadius = 4;
        _prevPageButton.BackColor = Theme.Surface;
        _prevPageButton.AccessibleName = Strings.Get("PreviousPage");
        _prevPageButton.Click += (_, _) => GoToPage(_viewer.FirstVisiblePage - 1);

        _nextPageButton.Icon = IconKind.NextPage;
        _nextPageButton.Dock = DockStyle.Left;
        _nextPageButton.Width = 28;
        _nextPageButton.CornerRadius = 4;
        _nextPageButton.BackColor = Theme.Surface;
        _nextPageButton.AccessibleName = Strings.Get("NextPage");
        _nextPageButton.Click += (_, _) => GoToPage(_viewer.FirstVisiblePage + 1);

        _pageLabel.Name = "PageLabel";
        _pageLabel.AutoSize = false;
        _pageLabel.Dock = DockStyle.Left;
        _pageLabel.Width = 135;
        _pageLabel.TextAlign = ContentAlignment.MiddleCenter;
        _pageLabel.Padding = new Padding(4, 0, 4, 0);
        _pageLabel.ForeColor = Theme.TextMuted;
        _pageLabel.BackColor = Theme.Surface;
        _pageLabel.Click += (_, _) => BeginPageJump();

        _pageJumpField.Name = "PageJumpField";
        _pageJumpField.TextAlign = HorizontalAlignment.Center;
        _pageJumpField.KeyDown += OnPageJumpKeyDown;
        _pageJumpField.LostFocus += (_, _) =>
        {
            if (!TextFieldContextMenu.IsOpenFor(_pageJumpField))
            {
                EndPageJump(commit: false);
            }
        };
        _pageJumpHost.Validator = text =>
            string.IsNullOrWhiteSpace(text)
            || (_document is not null
                && int.TryParse(text.Trim(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var pageNum)
                && pageNum >= 1
                && pageNum <= _document.PageCount);

        _zoomCluster.Dock = DockStyle.Right;
        _zoomCluster.BackColor = Theme.Surface;

        _statusFitButton.Dock = DockStyle.None;
        _statusFitButton.Icon = IconKind.FitWidth;
        _statusFitButton.CornerRadius = 4;
        _statusFitButton.BackColor = Theme.Surface;
        _statusFitButton.AccessibleName = Strings.Get("FitWidth");
        _statusFitButton.Enabled = false;
        _statusFitButton.Click += (_, _) => ToggleFooterFitMode();

        _zoomOutButton.Dock = DockStyle.None;
        _zoomOutButton.CornerRadius = 4;
        _zoomOutButton.BackColor = Theme.Surface;
        _zoomOutButton.AccessibleName = Strings.Get("ZoomOut");

        _zoomInButton.Dock = DockStyle.None;
        _zoomInButton.CornerRadius = 4;
        _zoomInButton.BackColor = Theme.Surface;
        _zoomInButton.AccessibleName = Strings.Get("ZoomIn");

        _zoomSlider.BackColor = Theme.Surface;
        _zoomSlider.AccessibleName = Strings.Get("ZoomSlider");
        _zoomSlider.Enabled = false;
        _zoomSlider.ZoomPreviewChanged += (_, z) =>
        {
            if (_document is not null && !_showingStartTab)
            {
                var label = Strings.Format("ZoomPercent", (int)Math.Round(z * 100));
                _zoomLabel.Text = label;
                if (_zoomSlider.IsDragging)
                {
                    if (_toolTip is not null)
                    {
                        _toolTip.ShowImmediateRegion(_zoomSlider, _zoomSlider.ThumbClientBounds, label, null, preferAbove: true);
                    }
                    ShowZoomBanner(z, holdOpen: true);
                }
            }
        };
        _zoomSlider.ZoomCommitted += (_, z) =>
        {
            if (_document is not null && !_showingStartTab)
            {
                _fitPageActive = false;
                ApplyZoom(z, showBanner: !_zoomSlider.IsDragging);
            }
        };
        _zoomSlider.DragEnded += (_, _) =>
        {
            _toolTip?.Dismiss();
            _zoomBanner.ReleaseHold();
        };

        _zoomEditField.Name = "ZoomEditField";
        _zoomEditField.TextAlign = HorizontalAlignment.Center;
        _zoomEditField.AccessibleName = Strings.Get("ZoomCustom");
        _zoomEditField.KeyDown += OnZoomEditKeyDown;
        _zoomEditField.LostFocus += (_, _) =>
        {
            if (!TextFieldContextMenu.IsOpenFor(_zoomEditField))
            {
                EndZoomEdit(commit: false);
            }
        };
        _zoomEditHost.Validator = text =>
            string.IsNullOrWhiteSpace(text) || ZoomSlider.TryParseZoomPercent(text, out _);

        _zoomLabel.Name = "ZoomLabel";
        _zoomLabel.AutoSize = false;
        _zoomLabel.Dock = DockStyle.None;
        _zoomLabel.TextAlign = ContentAlignment.MiddleRight;
        _zoomLabel.Padding = new Padding(0, 0, 10, 0);
        _zoomLabel.ForeColor = Theme.TextMuted;
        _zoomLabel.BackColor = Theme.Surface;
        _zoomLabel.MouseClick += (_, e) =>
        {
            if (_document is null || _showingStartTab)
            {
                return;
            }
            if (e.Button == MouseButtons.Left)
            {
                ShowZoomMenu();
            }
            else if (e.Button == MouseButtons.Right)
            {
                BeginZoomEdit();
            }
        };
        _zoomLabel.DoubleClick += (_, _) =>
        {
            if (_document is not null && !_showingStartTab)
            {
                BeginZoomEdit();
            }
        };

        _zoomCluster.Controls.Add(_statusFitButton);
        _zoomCluster.Controls.Add(_zoomOutButton);
        _zoomCluster.Controls.Add(_zoomSlider);
        _zoomCluster.Controls.Add(_zoomInButton);
        _zoomCluster.Controls.Add(_zoomLabel);
        _zoomCluster.Controls.Add(_zoomEditHost);
        LayoutZoomCluster(DeviceDpi > 0 ? DeviceDpi / 96f : 1f);

        // Dock.Left places the last-added control at the far left edge.
        _statusBar.Controls.Add(_zoomCluster);
        _statusBar.Controls.Add(_nextPageButton);
        _statusBar.Controls.Add(_pageLabel);
        _statusBar.Controls.Add(_prevPageButton);
        _statusBar.Controls.Add(_pageJumpHost);
    }

    private void LayoutZoomCluster(float scale)
    {
        int S(int px) => Math.Max(1, (int)Math.Round(px * scale));

        var barH = Math.Max(S(24), _statusBar.Height - 1);
        var btnSize = S(24);
        var btnY = Math.Max(0, (barH - btnSize) / 2);
        var sliderW = S(108);
        var sliderH = Math.Max(S(20), barH - 2);
        var sliderY = Math.Max(0, (barH - sliderH) / 2);
        var labelW = S(54);
        var gap = S(4);
        var x = S(4);

        _statusFitButton.Bounds = new Rectangle(x, btnY, btnSize, btnSize);
        x += btnSize + gap;
        _zoomOutButton.Bounds = new Rectangle(x, btnY, btnSize, btnSize);
        x += btnSize + gap;
        _zoomSlider.ScaleFactor = scale;
        _zoomSlider.Bounds = new Rectangle(x, sliderY, sliderW, sliderH);
        x += sliderW + gap;
        _zoomInButton.Bounds = new Rectangle(x, btnY, btnSize, btnSize);
        x += btnSize + S(2);
        _zoomLabel.Padding = new Padding(0, 0, S(10), 0);
        _zoomLabel.Bounds = new Rectangle(x, 0, labelW, barH);
        x += labelW;

        _zoomCluster.Width = x;
        _zoomEditHost.ScaleFactor = scale;
        if (_zoomEditHost.Visible)
        {
            PositionZoomEditField(scale);
        }
    }

    private void PositionZoomEditField(float scale)
    {
        var height = Math.Max(20, _statusBar.Height - 6);
        var padRight = (int)Math.Round(6 * scale);
        var width = Math.Max(48, _zoomLabel.Width - (int)Math.Round(2 * scale));
        _zoomEditHost.Bounds = new Rectangle(
            Math.Max(0, _zoomCluster.Width - padRight - width),
            (_statusBar.Height - height) / 2,
            width,
            height);
        _zoomEditHost.LayoutInput();
    }

    /// <summary>
    /// Enables the hidden diagnostics dump, emitted once the window is shown and
    /// the first document (if any) has had time to render.
    /// </summary>
    /// <param name="stress">
    /// Scroll and zoom through the document before dumping, which is where a leak
    /// in the render pipeline becomes visible.
    /// </param>
    public void RequestDiagnostics(bool stress = false)
    {
        _diagRequested = true;
        _stressRequested = stress;
    }

    /// <summary>
    /// Schedules the dump. Runs after <see cref="Shown"/> so the window has real
    /// dimensions, waits for an in-flight document open to finish, and then
    /// leaves enough time for the render queue to settle: bands arrive over
    /// several frames, so an immediate reading would report almost no memory and
    /// hide real growth.
    /// </summary>
    private void ScheduleDiagnosticsDump()
    {
        if (!_diagRequested)
        {
            return;
        }

        var settleMs = _stressRequested ? 800 : 3000;
        var maximumWaitMs = 20_000;
        var started = Environment.TickCount64;
        var settleDeadline = started + settleMs;
        var maximumDeadline = started + maximumWaitMs;
        var sawPendingOpen = false;
        var timer = new System.Windows.Forms.Timer { Interval = 100 };
        timer.Tick += (_, _) =>
        {
            var now = Environment.TickCount64;
            if (_pendingOpens.Count > 0)
            {
                sawPendingOpen = true;
                if (now < maximumDeadline)
                {
                    return;
                }
            }
            else if (sawPendingOpen)
            {
                // Restart the settle window after the document lands so the
                // report includes the first rendered bands.
                sawPendingOpen = false;
                settleDeadline = now + settleMs;
            }

            if (now < settleDeadline)
            {
                return;
            }

            timer.Stop();
            timer.Dispose();
            WriteDiagnosticsDump();
            Close();
        };
        timer.Start();
    }

    private void WriteDiagnosticsDump()
    {
        try
        {
            if (_stressRequested)
            {
                RunStressPass();
            }

            var report = DiagnosticsProbe.Build(this, CaptureInfo());

            // A WinExe has no console attached, so Console.WriteLine would go
            // nowhere. stderr is still capturable by a caller, and the optional
            // --diag-out file is the reliable channel.
            Console.Error.WriteLine(report);
            Console.Error.Flush();

            var outFile = DiagnosticsProbe.OutputFile(Environment.GetCommandLineArgs());
            if (outFile is not null)
            {
                File.WriteAllText(outFile, report);
            }
            System.Diagnostics.Debug.WriteLine(report);
        }
        catch (Exception ex)
        {
            // The dump runs unattended; a failure has to be visible instead of
            // leaving the process alive with no output.
            Core.Diagnostics.AppLog.Error("Diagnostics dump failed", ex);
            Console.Error.WriteLine("DIAG-ERROR: " + ex);
        }
    }

    /// <summary>The document surface, exposed for diagnostics and screenshots.</summary>
    internal PageViewer DocumentViewer => _viewer;

    /// <summary>True once a document is open, for diagnostics and screenshots.</summary>
    internal bool HasDocument => _document is not null;

    /// <summary>Current status bar text, for diagnostics.</summary>
    internal string StatusText => _pageLabel.Text;

    internal PdfDocumentInfo CaptureInfo()
    {
        var slots = _viewer.LayoutSlots;
        var first = slots.Count > 0 ? slots[0] : default;
        var size = _document?.GetPageSize(0) ?? default;
        var dpr = _viewer.DeviceDpi / 96f;
        var buttons = _toolbar.Controls.OfType<FlowLayoutPanel>()
            .SelectMany(f => f.Controls.OfType<ToolButton>())
            .Select(b => (b.Text, b.Width, b.Height, b.Enabled))
            .ToList();

        return new PdfDocumentInfo(
            _document?.PageCount ?? 0,
            size.Width,
            size.Height,
            _viewer.Zoom,
            first.Width,
            first.Height,
            first.Top,
            _viewer.ContentWidth,
            _viewer.ContentHeight,
            _viewer.DeviceDpi,
            _viewer.ClientSize.Width,
            _viewer.ClientSize.Height,
            _scrollBar.Maximum,
            _scrollBar.Value,
            _scrollBar.LargeChange,
            first.Width,
            first.Height,
            Math.Max(1, (int)Math.Ceiling((double)first.Height / 1280.0)),
            1280,
            Math.Min(1280, first.Height),
            _scrollBar.Bounds,
            _titleBar.Bounds,
            _toolbar.Bounds,
            _searchBar.Bounds,
            _statusBar.Bounds,
            _viewer.Bounds,
            _searchBar.Parent?.Name ?? "(none)",
            _pageLabel.Text,
            _titleLabel.Text,
            _viewer.TileCount,
            _viewer.TileBytes / 1048576.0,
            _viewer.CacheCount,
            _viewer.CacheBytes / 1048576.0,
            (int)(_engine.Cache.BudgetBytes / 1048576),
            Process.GetCurrentProcess().PrivateMemorySize64 / 1048576.0,
            Process.GetCurrentProcess().WorkingSet64 / 1048576.0,
            buttons);
    }

    /// <summary>
    /// Hidden verification entry point (<c>--selftest</c>): selects the text of
    /// the first page programmatically, reports what the selection produced and
    /// copies it, so selection can be checked without driving the mouse.
    /// </summary>
    public async Task RunSelectionSelfTestAsync()
    {
        if (_document is null)
        {
            Console.Error.WriteLine("SELFTEST: no document open");
            return;
        }

        RunShellSelfTest();
        _viewer.SelectAllOnCurrentPage();

        // Extraction runs on the PDFium thread; wait for the selection to arrive.
        for (var i = 0; i < 40 && !_viewer.HasSelection; i++)
        {
            await Task.Delay(100);
        }

        var text = _viewer.GetSelectedText();
        Console.Error.WriteLine($"SELFTEST: hasSelection={_viewer.HasSelection} chars={text.Length}");
        Console.Error.WriteLine($"SELFTEST: head={text.Replace(Environment.NewLine, " | ")[..Math.Min(120, text.Length)]}");

        if (text.Length > 0)
        {
            CopySelection();

            // The clipboard is written by this same process, so reading it back
            // proves the command actually completed.
            var readBack = Clipboard.ContainsText() ? Clipboard.GetText() : string.Empty;
            Console.Error.WriteLine($"SELFTEST: clipboardChars={readBack.Length} matches={readBack == text}");
        }

        await RunSearchSelfTestAsync();
    }

    /// <summary>
    /// Reports the shell geometry and drives the wheel and the drag, so the four
    /// defects reported after v0.1.0 stay fixed and a regression shows up as a
    /// number instead of a screenshot that has to be squinted at.
    /// </summary>
    private void RunShellSelfTest()
    {
        // 1. The viewer must not span the whole window: with the old dock order
        //    its client area equalled the form and the chrome overlapped it.
        Console.Error.WriteLine(
            $"SHELL: form={ClientSize.Width}x{ClientSize.Height} " +
            $"viewer={_viewer.ClientSize.Width}x{_viewer.ClientSize.Height} " +
            $"viewerAt={_viewer.Location} title={_titleBar.Bounds} toolbar={_toolbar.Bounds} " +
            $"status={_statusBar.Bounds} scroll={_scrollBar.Bounds}");

        var viewerInsideForm = _viewer.Bottom <= _statusBar.Top
                               && _viewer.Width < ClientSize.Width
                               && _viewer.Left >= 0;
        Console.Error.WriteLine($"SHELL: viewerInsideChrome={viewerInsideForm}");

        // 2. The search bar must be parented and land between toolbar and page.
        Console.Error.WriteLine(
            $"SHELL: searchParent={_searchBar.Parent?.GetType().Name ?? "(none)"} " +
            $"searchVisible={_searchBar.Visible}");

        // 3. The wheel: a notch from the window must move the scroll position,
        //    including when the focus sits on a toolbar button, which is where
        //    it lands after clicking one and where the old build stopped
        //    scrolling because the wheel followed the focus.
        _viewer.ScrollTo(0);
        var before = _viewer.ScrollY;
        OnMouseWheel(new MouseEventArgs(MouseButtons.None, 0, 0, 0, -120));
        Console.Error.WriteLine($"SHELL: wheel {before} -> {_viewer.ScrollY} delta={_viewer.ScrollY - before}");
        OnMouseWheel(new MouseEventArgs(MouseButtons.None, 0, 0, 0, 120));

        _zoomInButton.Focus();
        _viewer.ScrollTo(0);
        before = _viewer.ScrollY;
        PostMessage(_zoomInButton.Handle, 0x020A, (IntPtr)(-120 << 16), IntPtr.Zero);
        Application.DoEvents();
        Console.Error.WriteLine($"SHELL: wheelFromFocusedButton {before} -> {_viewer.ScrollY} " +
                                $"delta={_viewer.ScrollY - before} focus={ActiveControl?.GetType().Name}");
        _viewer.ScrollTo(0);
        _viewer.Focus();

        // 4. The drag: an actual cursor drag on the title strip. Synthetic
        //    messages do not start the native move loop, so this presses and
        //    moves the real pointer; a handler that never fires leaves the
        //    window where it was.
        var originalLocation = Location;
        var originalCursor = Cursor.Position;
        var grab = _titleLabel.PointToScreen(new Point(_titleLabel.Width / 2, _titleLabel.Height / 2));
        SetCursorPos(grab.X, grab.Y);
        Application.DoEvents();

        // The window enters a modal move loop on the UI thread when the title is
        // clicked, so a helper thread has to drive the pointer: code on the UI
        // thread would be stuck inside that loop and never move the cursor.
        var driver = new Thread(() =>
        {
            Thread.Sleep(150);
            mouse_event(MouseEventLeftDown, 0, 0, 0, UIntPtr.Zero);
            for (var step = 1; step <= 8; step++)
            {
                SetCursorPos(grab.X - 15 * step, grab.Y + 8 * step);
                Thread.Sleep(40);
            }
            mouse_event(MouseEventLeftUp, 0, 0, 0, UIntPtr.Zero);
        })
        {
            IsBackground = true,
        };
        driver.Start();

        var deadline = DateTime.UtcNow.AddSeconds(3);
        while (DateTime.UtcNow < deadline && _moveLoopExits == 0)
        {
            Application.DoEvents();
            Thread.Sleep(20);
        }
        driver.Join(500);
        Application.DoEvents();

        var moved = Location != originalLocation;
        Console.Error.WriteLine(
            $"SHELL: drag moved={moved} from={originalLocation} to={Location} " +
            $"moveLoop entered={_moveLoopEntries} exited={_moveLoopExits}");

        Location = originalLocation;
        Cursor.Position = originalCursor;
        Application.DoEvents();

        // 5. The side panel: opening it must read the outline and render at
        //    least one miniature, on a document that has both.
        if (Environment.GetCommandLineArgs().Any(a => a.Equals("--panel", StringComparison.OrdinalIgnoreCase)))
        {
            ToggleSidePanel();
            for (var i = 0; i < 60 && _sidePanel.BookmarkCount == 0 && _sidePanel.ThumbnailCount == 0; i++)
            {
                Application.DoEvents();
                Thread.Sleep(100);
            }
            Console.Error.WriteLine(
                $"SHELL: panel visible={_sidePanel.Visible} bookmarks={_sidePanel.BookmarkCount} " +
                $"thumbs={_sidePanel.ThumbnailCount} mode={_sidePanel.Mode} " +
                $"panelBounds={_sidePanel.Bounds} viewerWidth={_viewer.ClientSize.Width}");
        }

        // 6. Toggling the panel mid-document must keep the page under the reader.
        if (Environment.GetCommandLineArgs().Any(a => a.Equals("--panel-scroll", StringComparison.OrdinalIgnoreCase)))
        {
            _viewer.ScrollToPage(_viewer.LayoutSlots.Count > 3 ? 3 : 0);
            Application.DoEvents();
            var pageBefore = _viewer.FirstVisiblePage;
            var scrollBefore = _viewer.ScrollY;
            var wasOpen = _sidePanel.Visible;
            SetSidePanelVisible(!wasOpen, persist: false);
            Application.DoEvents();
            Console.Error.WriteLine(
                $"SHELL: togglePanel page {pageBefore}->{_viewer.FirstVisiblePage} " +
                $"scroll {scrollBefore}->{_viewer.ScrollY} frame={_viewer.ClientSize.Width}x{_viewer.ClientSize.Height}");
            SetSidePanelVisible(wasOpen, persist: false);
        }

        // 7. Per-document panel state: a document that chose closed must not
        //    follow the global preference left open by another file.
        if (Environment.GetCommandLineArgs().Any(a => a.Equals("--panel-per-doc", StringComparison.OrdinalIgnoreCase)))
        {
            Console.Error.WriteLine(
                $"SHELL: perDoc file='{Path.GetFileName(_documentPath)}' " +
                $"panelVisible={_sidePanel.Visible} mode={_sidePanel.Mode} " +
                $"stored={_settings.ViewStates.GetValueOrDefault(NormalizePath(_documentPath!))?.SidePanelOpen?.ToString() ?? "(none)"}");
        }

        // 8. Fit page: the whole page must fit, so the resulting slot is never
        //    taller than the viewport.
        if (Environment.GetCommandLineArgs().Any(a => a.Equals("--fit-page", StringComparison.OrdinalIgnoreCase)))
        {
            var zoomBefore = _viewer.Zoom;
            FitPage();
            Application.DoEvents();
            var slot = _viewer.LayoutSlots.Count > 0 ? _viewer.LayoutSlots[0] : default;
            Console.Error.WriteLine(
                $"SHELL: fitPage zoom {zoomBefore:P0}->{_viewer.Zoom:P0} slot={slot.Width}x{slot.Height} " +
                $"viewport={_viewer.ClientSize.Width}x{_viewer.ClientSize.Height} " +
                $"fits={slot.Height <= _viewer.ClientSize.Height && slot.Width <= _viewer.ClientSize.Width}");
        }

        // 9. Panel persistence: the state is written and read back from the same
        //    file the next launch uses.
        if (Environment.GetCommandLineArgs().Any(a => a.Equals("--panel-persist", StringComparison.OrdinalIgnoreCase)))
        {
            ShowSidePanel(1);
            _sidePanel.Width = 240;
            _settings.SidePanelWidth = 240;
            _settings.SidePanelTab = 1;
            _settings.SidePanelOpen = true;
            _store.Save(_settings);

            var reloaded = new SettingsStore(_store.FilePath).Load();
            Console.Error.WriteLine(
                $"SHELL: persist open={reloaded.SidePanelOpen} tab={reloaded.SidePanelTab} " +
                $"width={reloaded.SidePanelWidth} applied={_sidePanel.Width} mode={_sidePanel.Mode}");
        }

        // 7. Tooltips are attached to every icon-only control, and the tip for
        //    the first toolbar button paints with the current palette.
        Console.Error.WriteLine($"SHELL: tooltips={_toolTip is not null} attachments={_toolTip?.Count ?? 0}");
        if (Environment.GetCommandLineArgs().Any(a => a.Equals("--tooltip-shot", StringComparison.OrdinalIgnoreCase)))
        {
            _toolTip!.ShowNow(_zoomInButton);
            Application.DoEvents();
            Thread.Sleep(250);
            _toolTip.CaptureTo(Path.Combine(Path.GetTempPath(), "cyberpdf-tooltip-shot.png"));
        }
    }

    /// <summary>
    /// Searches a known word and reports the match count and navigation, so the
    /// search pipeline can be verified without driving the UI.
    /// </summary>
    private async Task RunSearchSelfTestAsync()
    {
        // The term comes from --selftest-term when provided, so the same hook can
        // verify any document instead of only the one with "Website" in it.
        var termArg = Environment.GetCommandLineArgs()
            .FirstOrDefault(a => a.StartsWith("--selftest-term=", StringComparison.OrdinalIgnoreCase));
        var term = termArg is null ? "Website" : termArg.Substring("--selftest-term=".Length);

        OpenSearch();
        _searchField.Text = term;
        RunSearch();

        // Pages are extracted one by one on the PDFium thread. Wait until the
        // count stops changing, not until it is non-zero, or the report only
        // covers the first page that happened to finish.
        var lastCount = -1;
        for (var i = 0; i < 100; i++)
        {
            await Task.Delay(100);
            if (_viewer.MatchCount == lastCount)
            {
                break;
            }
            lastCount = _viewer.MatchCount;
        }

        Console.Error.WriteLine($"SELFTEST: term='{term}' matches={_viewer.MatchCount} active={_viewer.ActiveMatchNumber}");
        Console.Error.WriteLine($"SELFTEST: results='{_searchResults.Text}'");

        if (_viewer.MatchCount > 1)
        {
            _viewer.GoToNextMatch();
            await Task.Delay(200);
            Console.Error.WriteLine($"SELFTEST: after next active={_viewer.ActiveMatchNumber} scroll={_viewer.ScrollY}");
        }

        Console.Error.WriteLine($"SELFTEST: searchBarVisible={_searchBar.Visible}");

        // Walk every match and report the scroll offset, which proves
        // cross-page navigation actually moves the view.
        var before = _viewer.ScrollY;
        for (var i = 0; i < Math.Min(4, _viewer.MatchCount); i++)
        {
            _viewer.GoToNextMatch();
            Console.Error.WriteLine($"SELFTEST: nav active={_viewer.ActiveMatchNumber}/{_viewer.MatchCount} scroll={_viewer.ScrollY}");
        }
        Console.Error.WriteLine($"SELFTEST: scroll moved from {before} to {_viewer.ScrollY}");
    }

    /// <summary>
    /// Drives the viewer through the operations that change render generations:
    /// deep scrolls and repeated zoom changes. Used by <c>--stress --diag</c> to
    /// prove that memory returns to a steady state instead of climbing.
    /// </summary>
    private void RunStressPass()
    {
        if (_document is null)
        {
            return;
        }

        for (var round = 0; round < 3; round++)
        {
            for (var i = 1; i <= 8; i++)
            {
                var target = (int)(_viewer.ContentHeight * i / 9.0);
                _viewer.ScrollTo(target);
                Application.DoEvents();
                Thread.Sleep(120);
            }

            ApplyZoom(_viewer.Zoom * 1.25f, showBanner: false);
            Application.DoEvents();
            Thread.Sleep(200);
            ApplyZoom(_viewer.Zoom / 1.25f, showBanner: false);
            Application.DoEvents();
            Thread.Sleep(200);
        }

        _viewer.ScrollTo(0);
        Application.DoEvents();
        Thread.Sleep(600);
    }

    private void BuildLayout()
    {
        _contentHost.Dock = DockStyle.Fill;
        _contentHost.BackColor = Theme.Canvas;
        _contentHost.Padding = new Padding(0);

        _scrollBar.Dock = DockStyle.Right;
        _scrollBar.Width = 12;
        _scrollBar.Visible = false;

        _hScrollBar.Dock = DockStyle.Bottom;
        _hScrollBar.Height = 10;
        _hScrollBar.Visible = false;

        // Stable AutomationId for the desktop end-to-end test.
        _viewer.Name = "PageViewer";
        _viewer.Dock = DockStyle.Fill;
        _viewer.Visible = false;
        _viewer.Resize += (_, _) =>
        {
            PositionSearchPill();
            PositionSidePanelHandle();
        };
        _sidePanelHandle.Visible = false;
        _sidePanelHandle.AccessibleName = Strings.Get("ToggleSidePanel");
        _sidePanelHandle.Click += (_, _) => ToggleSidePanel();
        _viewer.Controls.Add(_searchBar);
        _viewer.Controls.Add(_sidePanelHandle);
        _viewer.SizeChanged += (_, _) => PositionZoomBanner();
        _hScrollBar.VisibleChanged += (_, _) => PositionZoomBanner();
        LocationChanged += (_, _) => PositionZoomBanner();
        VisibleChanged += (_, _) =>
        {
            if (!Visible)
            {
                _zoomBanner.DismissImmediate();
            }
        };
        _welcomeView.Dock = DockStyle.Fill;
        _welcomeView.Visible = true;

        // WinForms lays docked children out from the last one added, so Fill
        // goes in first and the edges after it.
        _sidePanel.Dock = DockStyle.Left;
        _sidePanel.Width = 190;
        _sidePanel.Visible = false;

        _contentHost.Controls.Add(_viewer);
        _contentHost.Controls.Add(_welcomeView);
        _contentHost.Controls.Add(_hScrollBar);
        _contentHost.Controls.Add(_scrollBar);
        _contentHost.Controls.Add(_sidePanel);

        _tabStrip.Dock = DockStyle.Top;
        _tabStrip.Height = 32;

        Controls.Add(_contentHost);
        Controls.Add(_statusBar);
        Controls.Add(_toolbar);
        Controls.Add(_tabStrip);
        Controls.Add(_titleBar);
    }

    /// <summary>
    /// Attaches the shared themed tooltips. Only icon-only controls and hidden
    /// shortcuts get one; the shortcut, when there is one, rides on the same
    /// line as a chip.
    /// </summary>
    private void BuildToolTips()
    {
        _toolTip = new ThemedToolTip();

        // A clipped tab title only exists while it is hovered, so the text
        // function reads the strip's hover state and stays empty otherwise.
        // An empty title means "nothing truncated under the cursor"; the tip
        // stays hidden for it, so the nullable property collapses to "".
        _tabStrip.AttachToolTip(_toolTip);
        _toolTip.Attach(_titleLabel, () => _titleLabel.IsTruncated ? _titleLabel.Text : string.Empty, null);
        _toolTip.Attach(_sidePanel, () => _sidePanel.HoveredTruncatedTabTitle ?? string.Empty);
        _toolTip.Attach(_openButton, () => Strings.Get("Open"), () => "Ctrl+O");
        _toolTip.Attach(_zoomOutButton, () => Strings.Get("ZoomOut"), () => "Ctrl+-");
        _toolTip.Attach(_zoomInButton, () => Strings.Get("ZoomIn"), () => "Ctrl++");
        _toolTip.Attach(_fitWidthButton, () => Strings.Get("FitWidth"), () => "Alt+W");
        _toolTip.Attach(_fitPageButton, () => Strings.Get("FitPage"), () => "Alt+P");
        _toolTip.Attach(_viewModeButton, () => Strings.Get("ViewMode"), null);
        _toolTip.Attach(_darkPageButton, () => Strings.Get("DarkPageMode"), () => "Alt+N");
        _toolTip.Attach(_rotateLeftButton, () => Strings.Get("RotateLeft"), () => "Alt+R");
        _toolTip.Attach(_rotateRightButton, () => Strings.Get("RotateRight"), () => "Ctrl+R");
        _toolTip.Attach(_handToolButton, () => Strings.Get("HandTool"), () => "Alt+H");
        _toolTip.Attach(_selectToolButton, () => Strings.Get("SelectTool"), () => "Alt+S");
        _toolTip.Attach(_copyButton, () => Strings.Get("Copy"), () => "Ctrl+C");
        _toolTip.Attach(_highlightButton, () => $"{Strings.Get("Highlight")} ({GetHighlightColorName(_settings.HighlightColor)})", () => "Alt+L");
        _toolTip.Attach(_moreButton, () => Strings.Get("MoreOptions"), () => "Alt+M");
        _toolTip.Attach(_toolbarOverflowButton, () => Strings.Get("ToolbarOverflow"), null);
        _toolTip.Attach(_bookmarkButton, () => IsCurrentPageBookmarked() ? Strings.Get("RemoveBookmark") : Strings.Get("AddBookmark"), () => "Ctrl+B");
        _toolTip.Attach(_prevPageButton, () => Strings.Get("PreviousPage"), null);
        _toolTip.Attach(_nextPageButton, () => Strings.Get("NextPage"), null);
        _toolTip.Attach(_pageLabel, () => Strings.Get("GoToPage"), () => "Ctrl+G");
        _toolTip.Attach(
            _statusFitButton,
            () => (!_userZoomed && !_fitPageActive) ? Strings.Get("FitPage") : Strings.Get("FitWidth"),
            () => (!_userZoomed && !_fitPageActive) ? "Alt+P" : "Alt+W");
        _toolTip.Attach(_zoomSlider, () => Strings.Get("ZoomSlider"), null);
        _toolTip.Attach(_zoomLabel, BuildZoomLabelTooltip, null);
        _toolTip.Attach(_searchButton, () => Strings.Get("Search"), () => "Ctrl+F");
        _toolTip.Attach(_mergeButton, () => Strings.Get("MergeDocuments"), null);
        _toolTip.Attach(_saveAsButton, () => Strings.Get("SaveAs"), () => "Ctrl+S");
        _toolTip.Attach(_printButton, () => Strings.Get("Print"), () => "Ctrl+P");
        _toolTip.Attach(_settingsButton, () => Strings.Get("Settings"), () => SettingsShortcut);
        _toolTip.Attach(_sidePanelButton, () => Strings.Get("ToggleSidePanel"), () => "F4");
        // The floating handle only explains itself while the panel is closed;
        // once open the chevron already shows that it folds the panel back.
        _toolTip.Attach(
            _sidePanelHandle,
            () => _sidePanel.Visible ? string.Empty : Strings.Get("ShowSidePanelTooltip"),
            () => _sidePanel.Visible ? null : "F4");
        _toolTip.Attach(_brandButton, () => Strings.Get("AboutTitle"), null);
        _toolTip.Attach(_themeButton, () => Strings.Get("ChangeTheme"), () => "Alt+T");
        _toolTip.Attach(_minimizeButton, () => Strings.Get("Minimize"),
            () => WindowState == FormWindowState.Maximized ? null : "Win+↓");
        _toolTip.Attach(_maximizeButton,
            () => WindowState == FormWindowState.Maximized ? Strings.Get("Restore") : Strings.Get("Maximize"),
            () => WindowState == FormWindowState.Maximized ? "Win+↓" : "Win+↑");
        _toolTip.Attach(_closeButton,
            () => CloseBehaviors.Normalize(_settings.CloseBehavior) == CloseBehaviors.Tray
                ? Strings.Get("CloseToTray")
                : Strings.Get("CloseWindow"),
            () => "Alt+F4");
        _toolTip.Attach(_searchPreviousButton, () => Strings.Get("SearchPrevious"), () => "Shift+F3");
        _toolTip.Attach(_searchNextButton, () => Strings.Get("SearchNext"), () => "F3");
        _toolTip.Attach(_searchCloseButton, () => Strings.Get("SearchClear"), () => "Esc");
        _toolTip.Attach(_matchCaseButton, () => Strings.Get("MatchCase"), null);
        _toolTip.Attach(_wholeWordButton, () => Strings.Get("WholeWord"), null);
    }

    private void WireEvents()
    {
        _scrollBar.ValueChanged += (_, _) =>
        {
            if (_updatingScrollBar)
            {
                return;
            }
            _viewer.ScrollTo(_scrollBar.Value);
        };
        _hScrollBar.ValueChanged += (_, _) =>
        {
            if (_updatingScrollBar)
            {
                return;
            }
            _viewer.ScrollHorizontalTo(_hScrollBar.Value);
        };
        _viewer.ZoomRequested += (_, factor) => ChangeZoom(factor);
        _viewer.LinkHovered += (_, preview) =>
        {
            _linkHoverPreview = preview;
            UpdateStatus();
        };
        _viewer.LinkPageRequested += (_, _) => SaveViewState();

        _tabStrip.TabSelected += (_, index) =>
        {
            if (_showingStartTab && index == _sessions.Count)
            {
                return;
            }
            ActivateSession(index);
        };
        _tabStrip.TabCloseRequested += (_, index) =>
        {
            if (_showingStartTab && index == _sessions.Count)
            {
                CloseStartTab();
                return;
            }
            CloseTab(index);
        };
        _tabStrip.NewTabRequested += (_, _) => OpenStartTab();
        _tabStrip.TabReorderRequested += (_, move) =>
        {
            var (origin, target) = move;
            if (origin < 0 || origin >= _sessions.Count || target < 0 || target >= _sessions.Count || origin == target)
            {
                return;
            }
            var moved = _sessions[origin];
            _sessions.RemoveAt(origin);
            _sessions.Insert(target, moved);
            if (_activeSessionIndex == origin)
            {
                _activeSessionIndex = target;
            }
            else if (origin < _activeSessionIndex && target >= _activeSessionIndex)
            {
                _activeSessionIndex--;
            }
            else if (origin > _activeSessionIndex && target <= _activeSessionIndex)
            {
                _activeSessionIndex++;
            }
            PersistSession();
            SyncTabStrip();
        };
        _tabStrip.CloseOthersRequested += (_, index) => CloseAllTabsExcept(index);
        _tabStrip.CloseRightRequested += (_, index) => CloseTabsToTheRight(index);
        _tabStrip.CloseAllRequested += (_, _) => CloseAllTabs();
        _tabStrip.ReopenClosedRequested += (_, _) => ReopenClosedTab();
        _tabStrip.OpenDocumentRequested += (_, _) => OpenFile();
        _tabStrip.SwitcherRequested += (_, _) => ShowTabSwitcher();
        _tabStrip.FilesDroppedAt += (_, drop) => InsertDocumentsAt(drop.Paths, drop.Index);

        _welcomeView.OpenRequested += (_, _) => OpenFile();
        _welcomeView.FileRequested += (_, path) => OpenDocument(path);
        _welcomeView.RemoveRecentRequested += (_, path) =>
        {
            var normalized = NormalizePath(path);
            _settings.RecentFiles.RemoveAll(p => string.Equals(NormalizePath(p), normalized, StringComparison.OrdinalIgnoreCase));
            _store.Save(_settings);
            _welcomeView.SetRecentFiles(_settings.RecentFiles);
        };
        _welcomeView.ClearRecentRequested += (_, _) =>
        {
            _settings.RecentFiles.Clear();
            _store.Save(_settings);
            _welcomeView.SetRecentFiles(_settings.RecentFiles);
        };
        _welcomeView.DragEnter += ViewerDragEnter;
        _welcomeView.DragDrop += ViewerDragDrop;
        DragLeave += (_, _) => _tabStrip.HideFileDropPreview();

        _viewer.ViewStateChanged += (_, _) =>
        {
            SyncScrollBar();
            UpdateStatus();
        };

        _viewer.SelectionChanged += (_, _) => UpdateSelectionState();
        _viewer.ViewStateChanged += (_, _) =>
        {
            UpdateBookmarkButtonState();
            if (_sidePanel.Visible)
            {
                _sidePanel.SetCurrentPage(_viewer.FirstVisiblePage);
                _sidePanel.EnsureAround(_viewer.FirstVisiblePage);
            }
        };
        _sidePanel.PageRequested += (_, page) => _viewer.ScrollToPage(page);
        _sidePanel.PageReorderRequested += (_, move) => ReorderActiveDocumentPages(move.FromPage, move.ToPage);
        _sidePanel.PageRotateRequested += (_, args) => RotateActiveDocumentPage(args.PageIndex, args.DeltaQuarterTurns);
        _sidePanel.PageDeleteRequested += (_, page) => DeleteActiveDocumentPage(page);
        _sidePanel.PageExtractRequested += (_, page) => ExtractActiveDocumentPages(page);
        _sidePanel.ThumbnailContextMenuProvider = BuildThumbnailContextMenuItems;
        _sidePanel.PersonalBookmarkDeleteRequested += (_, page) => RemovePersonalBookmark(page);
        _sidePanel.PersonalBookmarkRenameRequested += (_, args) => RenamePersonalBookmark(args.PageIndex, args.NewLabel);
        _sidePanel.ModeChanged += (_, _) =>
        {
            if (_suppressSidePanelModePersist)
            {
                return;
            }
            _settings.SidePanelTab = _sidePanel.Mode;
            if (_documentPath is not null)
            {
                var key = NormalizePath(_documentPath);
                if (_settings.ViewStates.TryGetValue(key, out var state))
                {
                    state.SidePanelTab = _sidePanel.Mode;
                }
            }
            _store.Save(_settings);
        };
        _sidePanel.ResizeRequested += (_, width) => ResizeSidePanel(width);
        _sidePanel.ResizeCompleted += (_, _) => _store.Save(_settings);
        _viewer.SearchChanged += (_, _) => UpdateSearchState();
        _viewer.MouseUp += ViewerMouseUpForContextMenu;

        _viewer.MouseWheel += (_, _) => SyncScrollBar();
        _viewer.DragEnter += ViewerDragEnter;
        _viewer.DragDrop += ViewerDragDrop;
        DragEnter += ViewerDragEnter;
        DragDrop += ViewerDragDrop;

        KeyDown += OnWindowKeyDown;
    }

    private void SyncScrollBar()
    {
        _updatingScrollBar = true;
        try
        {
            var showViewerBars = _document is not null && !_showingStartTab;
            _scrollBar.Visible = showViewerBars;
            _scrollBar.Maximum = Math.Max(0, _viewer.ContentHeight);
            _scrollBar.LargeChange = Math.Max(1, _viewer.ViewportHeight);
            _scrollBar.Value = _viewer.ScrollY;

            var needHorizontal = showViewerBars && _viewer.ContentWidth > _viewer.ClientSize.Width;
            _hScrollBar.Visible = needHorizontal;
            _hScrollBar.Maximum = Math.Max(0, _viewer.ContentWidth);
            _hScrollBar.LargeChange = Math.Max(1, _viewer.ClientSize.Width);
            _hScrollBar.Value = _viewer.ScrollX;
        }
        finally
        {
            _updatingScrollBar = false;
        }
        if (_searchBar.Visible)
        {
            PositionSearchPill();
        }
    }

    // --- Commands -----------------------------------------------------------

    private void OpenFile()
    {
        using var dialog = new OpenFileDialog
        {
            Title = Strings.Get("OpenFile"),
            Filter = $"{Strings.Get("PdfFilter")}|{Strings.Get("AllFilesFilter")}",
            CheckFileExists = true,
        };
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            OpenDocument(dialog.FileName);
        }
    }

    public void OpenDocument(string path, string? password = null, bool forceReload = false)
    {
        var normalized = NormalizePath(path);
        if (!forceReload)
        {
            var existing = _sessions.FindIndex(s => string.Equals(s.FilePath, normalized, StringComparison.OrdinalIgnoreCase));
            if (existing >= 0)
            {
                ActivateSession(existing);
                return;
            }

            // An open of the same file may still be in flight (double click,
            // restore plus command line): the dedup check above only sees
            // sessions that already exist. Dropping the repeat request is safe
            // because the landing open activates the new tab itself, and a
            // later request finds the session and activates it.
            if (!_pendingOpens.Add(normalized))
            {
                return;
            }
        }

        UpdateStatus(Strings.Get("Loading"));
        _engine.OpenDocument(path, password, result =>
        {
            if (IsDisposed)
            {
                return;
            }
            BeginInvoke(() => OnDocumentOpened(path, result, forceReload));
        });
    }

    /// <summary>
    /// Opens an exported, extracted or merged PDF in a new tab without
    /// replacing the active source document. If the destination file is
    /// already open in another tab, activates that tab and reloads it in
    /// place so the updated file is shown without creating a duplicate.
    /// </summary>
    internal void OpenExportedDocument(string path)
    {
        var normalized = NormalizePath(path);
        var existing = _sessions.FindIndex(s => string.Equals(s.FilePath, normalized, StringComparison.OrdinalIgnoreCase));
        if (existing >= 0)
        {
            ActivateSession(existing);
            OpenDocument(path, forceReload: true);
            return;
        }

        OpenDocument(path, forceReload: false);
    }

    private void OnDocumentOpened(string path, PdfOpenResult result, bool replaceActive)
    {
        var showReloadHud = _pendingReloadHud;
        _pendingReloadHud = false;
        var normalizedPath = NormalizePath(path);
        _pendingOpens.Remove(normalizedPath);

        if (!result.Success)
        {
            if (result.Error is PdfOpenError.PasswordRequired or PdfOpenError.WrongPassword)
            {
                using var dialog = new PasswordDialog(
                    Path.GetFileName(path),
                    wrongPassword: result.Error == PdfOpenError.WrongPassword);
                if (ModalBackdrop.ShowDialog(this, dialog) == DialogResult.OK)
                {
                    OpenDocument(path, dialog.Password, replaceActive);
                    return;
                }
                _pendingInsertIndex = -1;
                UpdateStatus();
                return;
            }
            _pendingInsertIndex = -1;
            ShowOpenError(result.Error, result.PdfiumError);
            return;
        }

        if (result.Document is null)
        {
            return;
        }

        path = NormalizePath(path);
        var isPendingUnsavedMerge = _pendingUnsavedMergeMeta.Remove(path, out var mergeMeta);
        PdfDocument? previousToClose = null;

        if (replaceActive && _activeSessionIndex >= 0 && _activeSessionIndex < _sessions.Count)
        {
            SaveCurrentSessionToMemory();
            previousToClose = _sessions[_activeSessionIndex].Document;
            _sessions[_activeSessionIndex] = new DocumentSession
            {
                Document = result.Document,
                FilePath = path,
                LayoutMode = _viewer.LayoutMode,
                DarkPageMode = _viewer.DarkPageMode,
                IsUnsavedMerge = isPendingUnsavedMerge,
                DisplayTitle = isPendingUnsavedMerge ? Strings.Get("MergedDocumentTitle") : null,
            };
        }
        else
        {
            SaveCurrentSessionToMemory();
            var insertAt = _pendingInsertIndex >= 0
                ? Math.Clamp(_pendingInsertIndex, 0, _sessions.Count)
                : -1;
            var session = new DocumentSession
            {
                Document = result.Document,
                FilePath = path,
                LayoutMode = _viewer.LayoutMode,
                DarkPageMode = _viewer.DarkPageMode,
                IsUnsavedMerge = isPendingUnsavedMerge,
                DisplayTitle = isPendingUnsavedMerge ? Strings.Get("MergedDocumentTitle") : null,
                TempFilePath = isPendingUnsavedMerge ? path : null,
                SuggestedSaveDirectory = isPendingUnsavedMerge ? mergeMeta.SuggestedDir : null,
            };
            if (insertAt >= 0)
            {
                _sessions.Insert(insertAt, session);
                _activeSessionIndex = insertAt;
                _pendingInsertIndex = insertAt + 1;
            }
            else
            {
                _sessions.Add(session);
                _activeSessionIndex = _sessions.Count - 1;
            }
        }

        _document = result.Document;
        _documentPath = path;
        _linkHoverPreview = null;
        _showingStartTab = false;

        _viewer.SetDocument(_document, dropCache: false);
        _welcomeView.Visible = false;
        _viewer.Visible = true;
        _sidePanel.SetDocument(null);
        _sidePanel.Width = _settings.SidePanelWidth;

        FitWidthOnOpen();

        if (previousToClose is not null)
        {
            _engine.CloseDocument(previousToClose);
        }

        SyncTaskbarTitle();
        InvalidateTitleBar();
        if (!isPendingUnsavedMerge)
        {
            RememberRecent(path);
            _welcomeView.SetRecentFiles(_settings.RecentFiles);
            ApplyStoredViewState(path);
            LoadDocumentAnnotations(path);
        }
        else
        {
            _rotation = 0;
            _viewer.SetRotation(0);
            _viewer.ScrollTo(0);
            ClearDocumentAnnotations();
        }

        var stored = !isPendingUnsavedMerge
                     && _settings.RememberPagePosition
                     && _settings.ViewStates.TryGetValue(path, out var state)
            ? state
            : null;
        var panelOpen = stored?.SidePanelOpen ?? _settings.SidePanelOpen;
        if (isPendingUnsavedMerge)
        {
            var previousTab = _settings.SidePanelTab;
            _suppressSidePanelModePersist = true;
            try
            {
                _settings.SidePanelTab = 0;
                SetSidePanelVisible(true, persist: false);
                _sidePanel.SetTab(0);
                _sidePanel.EnsureAround(0);
            }
            finally
            {
                _settings.SidePanelTab = previousTab;
                _suppressSidePanelModePersist = false;
            }
        }
        else if (panelOpen)
        {
            if (stored?.SidePanelTab is int tab)
            {
                _settings.SidePanelTab = tab;
            }
            SetSidePanelVisible(true, persist: false);
        }
        else
        {
            _sidePanel.Visible = false;
        }

        SaveCurrentSessionToMemory();
        SyncTabStrip();
        SyncScrollBar();
        UpdateCommandStates();
        if (isPendingUnsavedMerge)
        {
            UpdateStatus(Strings.Format("MergedReadyToSaveStatus", mergeMeta.SourceCount, mergeMeta.TotalPages));
            ShowHudStatus(Strings.Format("MergeCompletedHud", mergeMeta.SourceCount), IconKind.Merge);
        }
        else
        {
            UpdateStatus();
            if (showReloadHud)
            {
                ShowHudStatus(Strings.Get("DocumentReloadedHud"), IconKind.Reload);
            }
        }
        _viewer.Focus();
        PersistSession();
        FlushPendingTempDeletes();
    }

    private void SaveCurrentSessionToMemory()
    {
        if (_activeSessionIndex < 0 || _activeSessionIndex >= _sessions.Count || _document is null)
        {
            return;
        }
        var s = _sessions[_activeSessionIndex];
        s.Zoom = _viewer.Zoom;
        s.Rotation = _viewer.Rotation;
        s.ScrollX = _viewer.ScrollX;
        s.ScrollY = _viewer.ScrollY;
        s.UserZoomed = _userZoomed;
        s.FitPageActive = _fitPageActive;
        s.SidePanelOpen = _sidePanel.Visible;
        s.SidePanelTab = _sidePanel.Mode;
        s.LayoutMode = _viewer.LayoutMode;
        s.DarkPageMode = _viewer.DarkPageMode;
    }

    /// <summary>
    /// Writes the open tabs and the active document into settings so the next
    /// launch can restore them. With RestoreSession off the stored list is
    /// cleared, so re-enabling the option never resurrects a stale tab set.
    /// Per-document view state still comes from ViewStates on open.
    /// </summary>
    private void PersistSession()
    {
        if (_suppressPersistenceOnClose)
        {
            return;
        }
        if (!_settings.RestoreSession)
        {
            _settings.SessionDocuments.Clear();
            _settings.SessionActiveDocument = null;
        }
        else
        {
            _settings.SessionDocuments = _sessions.Where(s => !s.IsUnsaved).Select(s => s.FilePath).ToList();
            _settings.SessionActiveDocument = !_showingStartTab
                && _activeSessionIndex >= 0
                && _activeSessionIndex < _sessions.Count
                && !_sessions[_activeSessionIndex].IsUnsaved
                    ? _sessions[_activeSessionIndex].FilePath
                    : null;
        }
        _store.Save(_settings);
    }

    /// <summary>
    /// Reopens the documents that were open when the app last exited. Files
    /// that no longer exist are skipped silently; the saved active document is
    /// opened last so it ends up in front. Runs before any command-line file
    /// so a double-clicked document wins activation.
    /// </summary>
    public void RestoreSavedSession()
    {
        if (_suppressPersistenceOnClose || !_settings.RestoreSession)
        {
            return;
        }
        var active = _settings.SessionActiveDocument;
        foreach (var path in _settings.SessionDocuments)
        {
            if (string.Equals(path, active, StringComparison.OrdinalIgnoreCase) || !File.Exists(path))
            {
                continue;
            }
            OpenDocument(path);
        }
        if (active is not null && File.Exists(active))
        {
            OpenDocument(active);
        }
    }

    private void ActivateSession(int index)
    {
        if (index < 0 || index >= _sessions.Count || (index == _activeSessionIndex && !_showingStartTab))
        {
            return;
        }

        if (!_showingStartTab)
        {
            SaveCurrentSessionToMemory();
            SaveViewState();
        }

        _showingStartTab = false;
        _activeSessionIndex = index;
        var target = _sessions[index];
        _document = target.Document;
        _documentPath = target.FilePath;
        _zoom = target.Zoom;
        _rotation = target.Rotation;
        _userZoomed = target.UserZoomed;
        _fitPageActive = target.FitPageActive;
        _linkHoverPreview = null;

        _viewer.RestoreSessionDocument(
            target.Document,
            target.Zoom,
            target.Rotation,
            target.ScrollX,
            target.ScrollY,
            target.LayoutMode,
            target.DarkPageMode);
        _sidePanel.SetRotation(_rotation);
        _welcomeView.Visible = false;
        _viewer.Visible = true;

        _sidePanel.SetDocument(null);
        if (target.SidePanelOpen)
        {
            _settings.SidePanelTab = target.SidePanelTab;
            SetSidePanelVisible(true, persist: false);
        }
        else
        {
            _sidePanel.Visible = false;
        }

        SyncTaskbarTitle();
        if (target.PendingAnnotations is { } pendingAnnotations)
        {
            _currentAnnotations = pendingAnnotations;
            _viewer.SetHighlights(_currentAnnotations.Highlights);
            _sidePanel.SetPersonalBookmarks(_currentAnnotations.Bookmarks);
            UpdateBookmarkButtonState();
        }
        else if (target.IsUnsaved)
        {
            ClearDocumentAnnotations();
        }
        else
        {
            LoadDocumentAnnotations(target.FilePath);
        }
        SyncTabStrip();
        SyncScrollBar();
        UpdateCommandStates();
        UpdateStatus();
        _viewer.Focus();
        PersistSession();
    }

    private void OpenStartTab()
    {
        if (_showingStartTab)
        {
            return;
        }
        if (_document is not null)
        {
            SaveCurrentSessionToMemory();
            SaveViewState();
        }
        _showingStartTab = true;
        _linkHoverPreview = null;
        if (_searchBar.Visible)
        {
            CloseSearch();
        }
        _zoomBanner.DismissImmediate();
        _viewer.Visible = false;
        _sidePanel.Visible = false;
        _scrollBar.Visible = false;
        _hScrollBar.Visible = false;
        _welcomeView.SetRecentFiles(_settings.RecentFiles);
        _welcomeView.Visible = true;
        SyncTaskbarTitle();
        SyncTabStrip();
        UpdateCommandStates();
        UpdateStatus();
        PersistSession();
    }

    private void CloseStartTab()
    {
        if (!_showingStartTab)
        {
            return;
        }
        _showingStartTab = false;
        if (_sessions.Count > 0)
        {
            var target = Math.Clamp(_activeSessionIndex, 0, _sessions.Count - 1);
            _activeSessionIndex = -1;
            ActivateSession(target);
        }
        else
        {
            SyncTabStrip();
            UpdateCommandStates();
            UpdateStatus();
        }
    }

    private bool CloseTab(int index, bool skipUnsavedPrompt = false)
    {
        if (index < 0 || index >= _sessions.Count)
        {
            return false;
        }

        var closing = _sessions[index];
        if (!skipUnsavedPrompt && !ConfirmAndResolveUnsavedBeforeClose([closing]))
        {
            return false;
        }

        if (index == _activeSessionIndex && !_showingStartTab)
        {
            SaveCurrentSessionToMemory();
            SaveViewState();
        }

        _sessions.RemoveAt(index);
        if (!closing.IsUnsaved)
        {
            _closedPaths.Insert(0, closing.FilePath);
            while (_closedPaths.Count > 10)
            {
                _closedPaths.RemoveAt(_closedPaths.Count - 1);
            }
        }
        _engine.CloseDocument(closing.Document);
        DrainSessionHistoryTempFiles(closing, scheduleDelete: true);
        if (closing.TempFilePath is { } tempToDelete)
        {
            ScheduleTempFileDelete(tempToDelete);
        }

        if (_sessions.Count == 0)
        {
            _activeSessionIndex = -1;
            _showingStartTab = false;
            _document = null;
            _documentPath = null;
            _linkHoverPreview = null;
            _viewer.SetDocument(null);
            _viewer.Visible = false;
            ClearDocumentAnnotations();
            _welcomeView.Visible = true;
            _sidePanel.SetDocument(null);
            _sidePanel.Visible = false;
            SyncTaskbarTitle();
            SyncTabStrip();
            SyncScrollBar();
            UpdateCommandStates();
            UpdateStatus();
            PersistSession();
            return true;
        }

        if (_showingStartTab)
        {
            if (_activeSessionIndex >= _sessions.Count)
            {
                _activeSessionIndex = _sessions.Count - 1;
            }
            SyncTabStrip();
            PersistSession();
            return true;
        }

        var nextIndex = Math.Clamp(index, 0, _sessions.Count - 1);
        _activeSessionIndex = -1;
        ActivateSession(nextIndex);
        return true;
    }

    private void SyncTabStrip()
    {
        var items = _sessions
            .Select(s => new DocumentTabItem(
                s.FilePath,
                s.DisplayTitle ?? Path.GetFileName(s.FilePath),
                s.IsUnsaved ? (s.DisplayTitle ?? Strings.Get("MergedDocumentTitle")) : s.FilePath,
                IsUnsaved: s.IsUnsaved))
            .ToList();
        var activeIdx = _activeSessionIndex;
        if (_showingStartTab)
        {
            items.Add(new DocumentTabItem("__start", Strings.Get("NewTabTitle"), Strings.Get("NewTabTitle")));
            activeIdx = items.Count - 1;
        }
        _tabStrip.SetTabs(items, activeIdx);
        _tabStrip.CanReopenClosed = _closedPaths.Count > 0;
        if (_tabSwitcher is { IsDisposed: false } switcher && switcher.Visible)
        {
            var switcherItems = _sessions
                .Select(s => new DocumentTabItem(
                    s.FilePath,
                    s.DisplayTitle ?? Path.GetFileName(s.FilePath),
                    s.IsUnsaved ? Strings.Get("TabUnsavedTag") : s.FilePath,
                    IsUnsaved: s.IsUnsaved))
                .ToList();
            switcher.UpdateTabs(switcherItems, _activeSessionIndex);
        }
    }

    private TabSwitcherPopup? _tabSwitcher;

    /// <summary>Opens the tab switcher popup under the strip's count button.</summary>
    private void ShowTabSwitcher()
    {
        if (_tabSwitcher is { IsDisposed: false } existing)
        {
            existing.Close();
            _tabSwitcher = null;
            return;
        }

        var items = _sessions
            .Select(s => new DocumentTabItem(
                s.FilePath,
                s.DisplayTitle ?? Path.GetFileName(s.FilePath),
                s.IsUnsaved ? Strings.Get("TabUnsavedTag") : s.FilePath,
                IsUnsaved: s.IsUnsaved))
            .ToList();
        var activeIdx = _activeSessionIndex;

        var popup = new TabSwitcherPopup();
        popup.TabSelected += (_, index) =>
        {
            if (index >= 0 && index < _sessions.Count)
            {
                ActivateSession(index);
            }
        };
        popup.TabCloseRequested += (_, index) => CloseTab(index);
        popup.CloseAllRequested += (_, _) => CloseAllTabs();
        popup.CloseDuplicatesRequested += (_, _) => CloseDuplicateTabs();
        popup.UpdateTabs(items, activeIdx);

        var anchor = _tabStrip.SwitcherAnchor;
        popup.StartPosition = FormStartPosition.Manual;
        // Scale for the anchor monitor's own DPI before showing: the popup is
        // authored at 96 DPI and never rescaled afterwards, so it paints at
        // its final size from the first frame instead of jumping while the
        // framework's per-monitor DPI handling settles.
        popup.SetChromeScale(ScaleForPoint(anchor));
        popup.Location = anchor;
        popup.Show(this);
        popup.ClampTo(anchor);
        popup.FocusSearch();
        _tabSwitcher = popup;
    }

    /// <summary>Closes every open tab, ending on the start tab.</summary>
    private void CloseAllTabs()
    {
        if (!ConfirmAndResolveUnsavedBeforeClose(_sessions))
        {
            return;
        }
        for (var index = _sessions.Count - 1; index >= 0; index--)
        {
            CloseTab(index, skipUnsavedPrompt: true);
        }
    }

    /// <summary>Closes every tab except the one at the index.</summary>
    private void CloseAllTabsExcept(int keepIndex)
    {
        var targets = _sessions.Where((_, i) => i != keepIndex).ToList();
        if (!ConfirmAndResolveUnsavedBeforeClose(targets))
        {
            return;
        }
        for (var index = _sessions.Count - 1; index >= 0; index--)
        {
            if (index != keepIndex)
            {
                CloseTab(index, skipUnsavedPrompt: true);
            }
        }
        if (keepIndex >= 0 && keepIndex < _sessions.Count && _activeSessionIndex != keepIndex)
        {
            ActivateSession(keepIndex);
        }
    }

    /// <summary>Closes every tab to the right of the index.</summary>
    private void CloseTabsToTheRight(int index)
    {
        var targets = _sessions.Where((_, i) => i > index).ToList();
        if (!ConfirmAndResolveUnsavedBeforeClose(targets))
        {
            return;
        }
        for (var toClose = _sessions.Count - 1; toClose > index && toClose >= 0; toClose--)
        {
            CloseTab(toClose, skipUnsavedPrompt: true);
        }
    }

    /// <summary>
    /// Closes every tab whose document path is open more than once, keeping
    /// the first occurrence of each path.
    /// </summary>
    private void CloseDuplicateTabs()
    {
        var duplicateIndexes = _sessions
            .Select((session, index) => (session.FilePath, index))
            .GroupBy(pair => pair.FilePath, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() > 1)
            .SelectMany(group => group.Skip(1))
            .Select(pair => pair.index)
            .OrderByDescending(index => index)
            .ToList();
        foreach (var index in duplicateIndexes)
        {
            CloseTab(index);
        }
    }

    /// <summary>Reopens the most recently closed document, if any.</summary>
    private void ReopenClosedTab()
    {
        if (_closedPaths.Count == 0)
        {
            return;
        }
        var path = _closedPaths[0];
        _closedPaths.RemoveAt(0);
        if (File.Exists(path))
        {
            OpenDocument(path);
        }
        SyncTabStrip();
    }

    /// <summary>
    /// Zoom that fits a page's width inside the viewport, clamped to a 100%
    /// maximum on the first view. ClientSize is in device pixels while page
    /// sizes are in points, so the viewport is converted to 96 DPI units
    /// first: mixing the two over-zooms by the DPI factor on every monitor
    /// that is not at 100%.
    /// </summary>
    private float FitWidthZoomFor(int pageIndex)
    {
        if (_document is null)
        {
            return 1f;
        }
        var size = _document.GetPageSize(pageIndex);
        var pageWidth = _rotation is 90 or 270 ? size.Height : size.Width;
        var twoPages = _viewer.LayoutMode == PageLayoutMode.TwoPage && _document.PageCount > 1;
        var scale = _viewer.DeviceDpi / 96f;
        if (scale <= 0)
        {
            scale = 1f;
        }
        // A proportional gutter reads better than a fixed one: at 150% zoom the
        // page should not run into the window edges.
        var viewportPixels = _viewer.ClientSize.Width;
        if (viewportPixels <= 0 || pageWidth <= 0)
        {
            return 1f;
        }
        var gutter = Math.Max(32, (int)(viewportPixels * 0.06));
        var spreadGap = twoPages ? (int)Math.Round(12 * scale) : 0;
        var available = viewportPixels - gutter * 2 - spreadGap;
        if (available <= 0)
        {
            return 1f;
        }
        return available / ((twoPages ? pageWidth * 2 : pageWidth) * scale);
    }

    private void FitWidthOnOpen()
    {
        if (_document is null)
        {
            return;
        }
        _zoom = Math.Clamp(Math.Min(FitWidthZoomFor(0), 1f), 0.1f, 8f);
        _userZoomed = false;
        _viewer.SetZoom(_zoom, keepCenter: false);
        _viewer.ScrollTo(0);
    }

    /// <summary>
    /// Recomputes fit-width without losing the reader's page or its relative
    /// position inside it. Used when the panel changes the client width on an
    /// already open document.
    /// </summary>
    private void RefitWidth()
    {
        if (_document is null)
        {
            return;
        }
        var (page, fraction) = CaptureViewportAnchor();
        RefitWidth(page, fraction);
    }

    private void RefitWidth(int anchorPage, double anchorFraction)
    {
        if (_document is null)
        {
            return;
        }
        var page = Math.Clamp(anchorPage, 0, Math.Max(0, _document.PageCount - 1));
        var nextZoom = Math.Clamp(Math.Min(FitWidthZoomFor(page), 1f), 0.1f, 8f);
        _zoom = nextZoom;
        _viewer.SetZoomPreservingAnchor(nextZoom, page, anchorFraction);
    }

    private (int Page, double Fraction) CaptureViewportAnchor()
    {
        var slots = _viewer.LayoutSlots;
        if (slots.Count == 0)
        {
            return (0, 0);
        }
        var page = Math.Clamp(_viewer.FirstVisiblePage, 0, slots.Count - 1);
        var slot = slots[page];
        var fraction = slot.Height > 0
            ? Math.Clamp((_viewer.ScrollY - slot.Top) / (double)slot.Height, 0.0, 1.0)
            : 0.0;
        return (page, fraction);
    }

    /// <summary>
    /// Canonical form of a document path, used as the settings key and for
    /// recent files. Without it, an unnormalized path and a normalized one are
    /// two separate entries for the same document.
    /// </summary>
    private static string NormalizePath(string incoming)
    {
        try
        {
            return Path.GetFullPath(incoming);
        }
        catch (ArgumentException)
        {
            return incoming;
        }
    }

    private void ApplyStoredViewState(string path)
    {
        var key = NormalizePath(path);
        if (!_settings.RememberPagePosition || !_settings.ViewStates.TryGetValue(key, out var state))
        {
            // No stored position: keep the fit-width view computed on open and
            // only make sure the rotation starts neutral.
            _rotation = 0;
            _viewer.SetRotation(0);
            _viewer.ScrollTo(0);
            return;
        }

        // The stored zoom is a logical factor, but it was chosen against a
        // viewport measured at the DPI of that session. Restoring it verbatim on
        // a different DPI can open the page wider than the window, which reads as
        // a broken document. Fit width is therefore the ceiling: a stored zoom
        // that no longer fits is replaced by the fitting one.
        var fitZoom = FitWidthZoomFor(0);
        var ceiling = Math.Clamp(Math.Min(fitZoom, 1f), 0.1f, 8f);
        _zoom = state.Zoom <= 0 || state.Zoom > ceiling ? ceiling : state.Zoom;
        _rotation = state.Rotation;
        _viewer.SetZoom(_zoom, keepCenter: false);
        _viewer.SetRotation(_rotation);
        _sidePanel.SetRotation(_rotation);
        _viewer.ScrollTo(0);
        _viewer.ScrollToPage(state.Page);
        SyncScrollBar();
    }

    private void ShowOpenError(PdfOpenError error, int code)
    {
        var key = error switch
        {
            PdfOpenError.NotFound => "ErrorNotFound",
            PdfOpenError.AccessDenied => "ErrorAccess",
            PdfOpenError.InvalidFormat => "ErrorCorrupt",
            PdfOpenError.PasswordRequired => "ErrorPassword",
            PdfOpenError.WrongPassword => "WrongPassword",
            PdfOpenError.Unsupported => "ErrorUnsupported",
            _ => null,
        };

        var message = key is null ? Strings.Format("ErrorUnknown", code) : Strings.Get(key);
        ThemedMessageBox.Show(this, message, Strings.Get("ErrorTitle"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
        UpdateStatus();
    }

    /// <summary>Shows the floating search pill and focuses the field.</summary>
    private void OpenSearch()
    {
        if (_document is null || _showingStartTab)
        {
            return;
        }

        UpdateSearchState();
        LayoutSearchPill();
        _searchBar.Visible = true;
        _searchBar.BringToFront();
        _searchButton.IsActive = true;
        _searchField.Focus();
        _searchField.SelectAll();
    }

    private void LayoutSearchPill()
    {
        var scale = DeviceDpi > 0 ? DeviceDpi / 96f : 1f;
        int S(int px) => Math.Max(1, (int)Math.Round(px * scale));

        var barH = S(44);
        var ctrlH = S(28);
        var ctrlY = (barH - ctrlH) / 2;

        var showResults = !string.IsNullOrEmpty(_searchResults.Text);
        _searchResults.Visible = showResults;
        var resultsPillW = 0;
        if (showResults)
        {
            const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
            var sampleText = Strings.Format("SearchResults", 999, 999);
            var noResultsText = Strings.Get("SearchNoResults");
            var sampleW = TextRenderer.MeasureText(sampleText, _searchResults.Font, new Size(int.MaxValue, int.MaxValue), flags).Width;
            var noResultsW = TextRenderer.MeasureText(noResultsText, _searchResults.Font, new Size(int.MaxValue, int.MaxValue), flags).Width;
            var actualW = TextRenderer.MeasureText(_searchResults.Text, _searchResults.Font, new Size(int.MaxValue, int.MaxValue), flags).Width;
            resultsPillW = Math.Max(S(64), Math.Max(actualW, Math.Max(sampleW, noResultsW)) + S(16));
        }

        var matchW = Math.Max(S(28), _matchCaseButton.MeasurePreferredSize(scale).Width);
        var wholeW = Math.Max(S(28), _wholeWordButton.MeasurePreferredSize(scale).Width);
        var navBtnW = S(28);

        var fixedChromeW =
            S(8) + S(6) + matchW + S(2) + wholeW
            + (showResults ? S(6) + resultsPillW : 0)
            + S(7) + S(8)
            + navBtnW + S(2) + navBtnW + S(2) + navBtnW + S(8);

        var inputW = S(210);
        if (_viewer.ClientSize.Width > 0)
        {
            var maxPillW = Math.Max(S(220), _viewer.ClientSize.Width - S(24));
            if (fixedChromeW + inputW > maxPillW)
            {
                inputW = Math.Max(S(110), maxPillW - fixedChromeW);
            }
        }

        var x = S(8);
        _searchBoxHost.Bounds = new Rectangle(x, ctrlY, inputW, ctrlH);
        var textH = (int)Math.Ceiling(_searchField.Font.GetHeight());
        var innerPadY = Math.Max(2, (ctrlH - textH) / 2);
        _searchBoxHost.Padding = new Padding(S(28), innerPadY, S(8), Math.Max(2, innerPadY - 1));
        x += inputW + S(6);

        _matchCaseButton.Bounds = new Rectangle(x, ctrlY, matchW, ctrlH);
        x += matchW + S(2);

        _wholeWordButton.Bounds = new Rectangle(x, ctrlY, wholeW, ctrlH);
        x += wholeW;

        if (showResults)
        {
            var pillH = S(22);
            var pillY = (barH - pillH) / 2;
            x += S(6);
            _searchResultsPillRect = new Rectangle(x, pillY, resultsPillW, pillH);
            _searchResults.Bounds = new Rectangle(x + S(4), pillY, Math.Max(1, resultsPillW - S(8)), pillH);
            x += resultsPillW;
        }
        else
        {
            _searchResultsPillRect = Rectangle.Empty;
            _searchResults.Bounds = Rectangle.Empty;
        }

        x += S(7);
        _searchDividerX = x;
        x += S(8);

        _searchPreviousButton.Bounds = new Rectangle(x, ctrlY, navBtnW, ctrlH);
        x += navBtnW + S(2);
        _searchNextButton.Bounds = new Rectangle(x, ctrlY, navBtnW, ctrlH);
        x += navBtnW + S(2);
        _searchCloseButton.Bounds = new Rectangle(x, ctrlY, navBtnW, ctrlH);
        x += navBtnW + S(8);

        var nextSize = new Size(x, barH);
        if (_searchBar.Size != nextSize)
        {
            _searchBar.Size = nextSize;
            UpdateSearchPillRegion();
        }
        PositionSearchPill();
        _searchBar.Invalidate();
    }

    private void PositionSidePanelHandle()
    {
        if (_viewer.ClientSize.Height <= 0)
        {
            return;
        }
        var top = Math.Max(0, (_viewer.ClientSize.Height - _sidePanelHandle.Height) / 2);
        var nextLocation = new Point(0, top);
        if (_sidePanelHandle.Location != nextLocation)
        {
            _sidePanelHandle.Location = nextLocation;
        }
        if (_sidePanelHandle.Visible)
        {
            _sidePanelHandle.BringToFront();
        }
        if (_searchBar.Visible)
        {
            _searchBar.BringToFront();
        }
        PositionZoomBanner();
    }

    private void PositionSearchPill()
    {
        if (_viewer.ClientSize.Width <= 0)
        {
            return;
        }
        var scale = DeviceDpi > 0 ? DeviceDpi / 96f : 1f;
        var margin = (int)Math.Round(12 * scale);
        var left = Math.Max(margin, (_viewer.ClientSize.Width - _searchBar.Width) / 2);
        var nextLocation = new Point(left, margin);
        if (_searchBar.Location != nextLocation)
        {
            _searchBar.Location = nextLocation;
        }
        if (_searchBar.Visible)
        {
            _searchBar.BringToFront();
        }
        PositionZoomBanner();
    }

    private int ComputeZoomBannerBottomMargin()
    {
        var scale = DeviceDpi > 0 ? DeviceDpi / 96f : 1f;
        return (int)Math.Round(14 * scale);
    }

    private void PositionZoomBanner()
    {
        if (_zoomBanner.IsDisposed || _viewer.ClientSize.Width <= 0 || _viewer.ClientSize.Height <= 0)
        {
            return;
        }
        _zoomBanner.PositionOver(_viewer, ComputeZoomBannerBottomMargin());
    }

    private (string? Badge, IconKind Icon) ResolveZoomBannerMode(float zoom)
    {
        if (_fitPageActive)
        {
            return (Strings.Get("FitPage"), IconKind.FitPage);
        }
        if (!_userZoomed)
        {
            return (Strings.Get("FitWidth"), IconKind.FitWidth);
        }
        if (Math.Abs(zoom - 1f) < 0.005f)
        {
            return (Strings.Get("ZoomReset"), IconKind.ZoomIn);
        }
        return (null, IconKind.ZoomIn);
    }

    private void ShowZoomBanner(float zoom, bool holdOpen = false)
    {
        if (_document is null || _showingStartTab || _zoomBanner.IsDisposed)
        {
            return;
        }
        var (badge, icon) = ResolveZoomBannerMode(zoom);
        _zoomBanner.ScaleFactor = DeviceDpi > 0 ? DeviceDpi / 96f : 1f;
        _zoomBanner.PositionOver(_viewer, ComputeZoomBannerBottomMargin());
        _zoomBanner.ShowZoom(zoom, badge, icon, holdOpen);
    }

    private void ShowHudStatus(string text, IconKind icon, bool holdOpen = false, bool mutedIcon = false, Color? iconColor = null)
    {
        if (_document is null || _showingStartTab || _zoomBanner.IsDisposed)
        {
            return;
        }
        _zoomBanner.ScaleFactor = DeviceDpi > 0 ? DeviceDpi / 96f : 1f;
        _zoomBanner.PositionOver(_viewer, ComputeZoomBannerBottomMargin());
        _zoomBanner.ShowStatus(text, icon, holdOpen, mutedIcon, iconColor);
    }

    internal void ShowZoomBannerForTest(float zoom, string? modeBadge = null, IconKind icon = IconKind.ZoomIn)
    {
        _zoomBanner.ScaleFactor = DeviceDpi > 0 ? DeviceDpi / 96f : 1f;
        _zoomBanner.PositionOver(_viewer, ComputeZoomBannerBottomMargin());
        _zoomBanner.ShowZoom(zoom, modeBadge, icon, holdOpen: true);
    }

    internal void ShowHudStatusForTest(string text, IconKind icon, bool mutedIcon = false, Color? iconColor = null)
    {
        _zoomBanner.ScaleFactor = DeviceDpi > 0 ? DeviceDpi / 96f : 1f;
        _zoomBanner.PositionOver(_viewer, ComputeZoomBannerBottomMargin());
        _zoomBanner.ShowStatus(text, icon, holdOpen: true, mutedIcon: mutedIcon, iconColor: iconColor);
    }

    internal void CompositeZoomBannerForTest(Bitmap target)
    {
        if (!_zoomBanner.IsActuallyVisible || !_viewer.IsHandleCreated || _viewer.IsDisposed)
        {
            return;
        }
        var local = PointToClient(_zoomBanner.Location);
        var w = _zoomBanner.Width;
        var h = _zoomBanner.Height;
        if (w <= 0 || h <= 0)
        {
            return;
        }
        using var patch = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var pg = Graphics.FromImage(patch))
        {
            pg.DrawImage(target, new Rectangle(0, 0, w, h), new Rectangle(local.X, local.Y, w, h), GraphicsUnit.Pixel);
            _zoomBanner.PaintInto(pg);
        }
        using var tg = Graphics.FromImage(target);
        tg.DrawImageUnscaled(patch, local.X, local.Y);
    }

    private void UpdateSearchPillRegion()
    {
        if (_searchBar.Width <= 2 || _searchBar.Height <= 2)
        {
            return;
        }
        var scale = DeviceDpi > 0 ? DeviceDpi / 96f : 1f;
        var radius = Math.Max(6, (int)Math.Round(10 * scale));
        using var path = ThemePainter.RoundedRect(new Rectangle(0, 0, _searchBar.Width, _searchBar.Height), radius);
        var old = _searchBar.Region;
        _searchBar.Region = new Region(path);
        old?.Dispose();
    }

    /// <summary>Shows or hides the thumbnails and bookmarks panel.</summary>
    private void ToggleSidePanel()
    {
        if (_document is null)
        {
            return;
        }

        SetSidePanelVisible(!_sidePanel.Visible, persist: true);
    }

    /// <summary>
    /// Opens or closes the panel and remembers the choice. The same path is used
    /// when a document opens, so a panel left open comes back without the user
    /// asking twice.
    /// </summary>
    private void SetSidePanelVisible(bool visible, bool persist)
    {
        if (_document is null)
        {
            return;
        }

        var anchor = CaptureViewportAnchor();
        _toolTip?.Dismiss();

        // Populate the panel before it becomes visible and defer the docked
        // layout so the sidebar and viewer resize once, with the viewer
        // refitted from the pre-toggle anchor in the same frame.
        _contentHost.SuspendLayout();
        try
        {
            if (visible)
            {
                _sidePanel.SetDocument(_document);
                _sidePanel.SetPersonalBookmarks(_currentAnnotations.Bookmarks);
                _sidePanel.SetTab(_settings.SidePanelTab);
            }

            _sidePanel.Visible = visible;
            _sidePanelButton.IsActive = visible;
            _sidePanelHandle.IsPanelOpen = visible;
            _sidePanelHandle.AccessibleName = Strings.Get(visible ? "ToggleSidePanel" : "ShowSidePanelTooltip");
        }
        finally
        {
            _contentHost.ResumeLayout(true);
        }
        PositionSidePanelHandle();
        if (visible)
        {
            // Reveal the current page once the panel has its real client size;
            // this still runs before the frame paints.
            _sidePanel.SetCurrentPage(anchor.Page);
            _sidePanel.EnsureAround(anchor.Page);
            _sidePanel.LoadBookmarks();
        }

        // The panel narrows the viewer. A zoom change rebuilds the layout once
        // around the same page and relative position; an unchanged zoom keeps
        // the existing layout and rendered bands intact.
        if (!_userZoomed)
        {
            RefitWidth(anchor.Page, anchor.Fraction);
        }
        else
        {
            _viewer.Invalidate();
        }

        if (persist)
        {
            // Remembered globally for the next document that has no entry of its
            // own, and per document so this file keeps its own choice.
            _settings.SidePanelOpen = visible;
            if (_documentPath is not null)
            {
                var key = NormalizePath(_documentPath);
                if (!_settings.ViewStates.TryGetValue(key, out var state))
                {
                    state = new DocumentViewState();
                    _settings.ViewStates[key] = state;
                }
                state.SidePanelOpen = visible;
                state.SidePanelTab = _sidePanel.Mode;
            }
            _store.Save(_settings);
        }
        _viewer.Focus();
    }

    /// <summary>
    /// Applies a width dragged on the panel edge, clamped so the document keeps a
    /// usable sliver of the window.
    /// </summary>
    private void ResizeSidePanel(int width)
    {
        var scale = DeviceDpi > 0 ? DeviceDpi / 96f : 1f;
        var maximum = AppSettings.MaxSidePanelWidth;
        var minimum = Math.Min((int)Math.Round(AppSettings.MinSidePanelWidth * scale), maximum);
        var windowLimit = Math.Max(minimum, ClientSize.Width - (int)Math.Round(320 * scale));
        var clamped = Math.Clamp(width, minimum, Math.Min(maximum, windowLimit));
        if (clamped == _sidePanel.Width)
        {
            return;
        }

        var anchor = CaptureViewportAnchor();
        _contentHost.SuspendLayout();
        try
        {
            _sidePanel.Width = clamped;
        }
        finally
        {
            _contentHost.ResumeLayout(true);
        }
        if (!_userZoomed)
        {
            RefitWidth(anchor.Page, anchor.Fraction);
        }
        else
        {
            _viewer.Invalidate();
        }

        _settings.SidePanelWidth = clamped;
    }

    private void CloseSearch()
    {
        _searchBar.Visible = false;
        _searchButton.IsActive = false;
        _viewer.ClearSearch();
        _searchResults.Text = string.Empty;
        _searchResults.Visible = false;
        LayoutSearchPill();
        _viewer.Focus();
    }

    /// <summary>
    /// Runs the current query. The viewer reports progress as pages are
    /// extracted, so the counter updates while typing instead of freezing.
    /// </summary>
    private void RunSearch()
    {
        _viewer.Search(_searchField.Text, new SearchOptions
        {
            MatchCase = _matchCaseButton.IsActive,
            WholeWord = _wholeWordButton.IsActive,
        });
    }

    private void OnSearchFieldKeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.KeyCode)
        {
            case Keys.Enter:
                if (e.Shift)
                {
                    _viewer.GoToPreviousMatch();
                }
                else
                {
                    _viewer.GoToNextMatch();
                }
                e.Handled = true;
                e.SuppressKeyPress = true;
                break;
            case Keys.Escape:
                CloseSearch();
                e.Handled = true;
                e.SuppressKeyPress = true;
                break;
        }
    }

    /// <summary>
    /// Enables the copy command and refreshes the status hint that tells the user
    /// what the current selection is worth.
    /// </summary>
    /// <summary>
    /// Reflects the current search in the bar: match count, position, and whether
    /// the navigation buttons can do anything.
    /// </summary>
    private void UpdateSearchState()
    {
        var term = _viewer.SearchTerm;
        if (string.IsNullOrEmpty(term))
        {
            _searchResults.Text = string.Empty;
            _searchResults.Visible = false;
            _searchResults.ForeColor = Theme.TextMuted;
            _searchResults.BackColor = Theme.SurfaceAlt;
            _searchPreviousButton.Enabled = false;
            _searchNextButton.Enabled = false;
            LayoutSearchPill();
            return;
        }

        var total = _viewer.MatchCount;
        var noResults = total == 0;
        _searchResults.Text = noResults
            ? Strings.Get("SearchNoResults")
            : Strings.Format("SearchResults", _viewer.ActiveMatchNumber, total);
        _searchResults.Visible = true;
        _searchResults.ForeColor = noResults
            ? (Theme.IsDark ? Theme.Blend(Theme.DangerHover, Theme.Text, 0.42) : Theme.DangerHover)
            : Theme.TextMuted;
        _searchResults.BackColor = noResults
            ? Theme.Blend(Theme.Surface, Theme.DangerHover, 0.16)
            : Theme.SurfaceAlt;
        _searchPreviousButton.Enabled = !noResults;
        _searchNextButton.Enabled = !noResults;
        LayoutSearchPill();
    }

    private void UpdateSelectionState()
    {
        var hasDocument = _document is not null && !_showingStartTab;
        var canActOnSelection = hasDocument && _viewer.HasSelection;
        _copyButton.Enabled = canActOnSelection;
        _highlightButton.Enabled = hasDocument;
        UpdateStatus();
    }

    private void LoadDocumentAnnotations(string path)
    {
        _currentAnnotations = AnnotationStore.GetForDocument(_annotations, path);
        _viewer.SetHighlights(_currentAnnotations.Highlights);
        _sidePanel.SetPersonalBookmarks(_currentAnnotations.Bookmarks);
        UpdateBookmarkButtonState();
    }

    private void ClearDocumentAnnotations()
    {
        _currentAnnotations = new DocumentAnnotations();
        _viewer.SetHighlights(null);
        _sidePanel.SetPersonalBookmarks(null);
        UpdateBookmarkButtonState();
    }

    private void PersistCurrentAnnotations()
    {
        if (_documentPath is null)
        {
            return;
        }
        AnnotationStore.SetForDocument(_annotations, _documentPath, _currentAnnotations);
        if (!_suppressPersistenceOnClose)
        {
            SaveAnnotationsWithFeedback();
        }
    }

    private void SaveAnnotationsWithFeedback(bool forceFailureFeedback = false)
    {
        var result = _annotationStore.Save(_annotations);
        ReportAnnotationSaveResult(result, forceFailureFeedback);
    }

    private void ReportAnnotationSaveResult(AnnotationSaveResult result, bool forceFailureFeedback = false)
    {
        if (result.Succeeded)
        {
            _annotationSaveFailurePending = false;
            _annotationSaveFailureReported = false;
            return;
        }

        _annotationSaveFailurePending = true;
        Core.Diagnostics.AppLog.Warn(
            $"Annotation save failed: {result.Error?.Message ?? "unknown error"}; recovery={(result.RecoveryPath ?? "none")}");
        if (_annotationSaveFailureReported && !forceFailureFeedback)
        {
            return;
        }
        _annotationSaveFailureReported = true;
        var message = result.RecoveryPath is null
            ? Strings.Get("AnnotationSaveFailedNoRecovery")
            : Strings.Format("AnnotationSaveFailedRecovery", result.RecoveryPath);
        ThemedMessageBox.Show(
            this,
            message,
            Strings.Get("AnnotationSaveErrorTitle"),
            MessageBoxButtons.OK,
            MessageBoxIcon.Warning);
    }

    private void ShowPendingAnnotationLoadWarning()
    {
        var load = _pendingAnnotationLoadWarning;
        if (load is null)
        {
            return;
        }
        _pendingAnnotationLoadWarning = null;

        var lines = new List<string>();
        if (load.RecoveredFromBackup)
        {
            lines.Add(Strings.Get("AnnotationRecoveryLoaded"));
        }
        if (load.CorruptBackupPath is not null)
        {
            lines.Add(Strings.Format("AnnotationCorruptFileKept", load.CorruptBackupPath));
        }
        else if (load.MainFileUnreadable && !load.RecoveredFromBackup)
        {
            lines.Add(Strings.Get("AnnotationLoadFailed"));
        }
        if (lines.Count == 0)
        {
            return;
        }

        ThemedMessageBox.Show(
            this,
            string.Join(Environment.NewLine + Environment.NewLine, lines),
            Strings.Get("AnnotationNoticeTitle"),
            MessageBoxButtons.OK,
            MessageBoxIcon.Warning);
    }

    private bool IsCurrentPageBookmarked()
    {
        if (_document is null || _showingStartTab)
        {
            return false;
        }
        var page = _viewer.FirstVisiblePage;
        return _currentAnnotations.Bookmarks.Any(b => b.PageIndex == page);
    }

    private void UpdateBookmarkButtonState()
    {
        var active = IsCurrentPageBookmarked();
        _bookmarkButton.IsActive = active;
        _bookmarkButton.Icon = active ? IconKind.BookmarkFilled : IconKind.Bookmark;
    }

    private void AddHighlight(string color)
    {
        if (_document is null || _showingStartTab)
        {
            return;
        }

        var ranges = _viewer.GetSelectionRanges();
        if (ranges.Count == 0)
        {
            return;
        }

        var normalized = HighlightColors.Normalize(color);
        var fullSnippet = _viewer.GetSelectedText().Trim();
        foreach (var range in ranges)
        {
            var snippet = ranges.Count == 1
                ? fullSnippet
                : Strings.Format("BookmarkPageLabel", range.PageIndex + 1);
            if (snippet.Length > 120)
            {
                snippet = snippet.Substring(0, 120);
            }

            _currentAnnotations.Highlights.Add(new TextHighlight
            {
                Id = Guid.NewGuid().ToString("N"),
                PageIndex = range.PageIndex,
                Start = range.Start,
                Length = range.Length,
                Color = normalized,
                Snippet = snippet,
            });
        }

        PersistCurrentAnnotations();
        _viewer.SetHighlights(_currentAnnotations.Highlights);
        _viewer.ClearSelection();
        ShowHudStatus(Strings.Get("HighlightAddedHud"), IconKind.Highlight, iconColor: Theme.HighlightColor(normalized));
    }

    private void RemoveHighlight(TextHighlight highlight)
    {
        if (_currentAnnotations.Highlights.RemoveAll(h => string.Equals(h.Id, highlight.Id, StringComparison.Ordinal) ||
                (h.PageIndex == highlight.PageIndex && h.Start == highlight.Start && h.Length == highlight.Length)) > 0)
        {
            PersistCurrentAnnotations();
            _viewer.SetHighlights(_currentAnnotations.Highlights);
            ShowHudStatus(Strings.Get("HighlightRemovedHud"), IconKind.Highlight, mutedIcon: true);
        }
    }

    private void ToggleCurrentPageBookmark()
    {
        if (_document is null || _showingStartTab)
        {
            return;
        }

        var page = _viewer.FirstVisiblePage;
        var added = _currentAnnotations.Bookmarks.RemoveAll(b => b.PageIndex == page) == 0;
        if (added)
        {
            _currentAnnotations.Bookmarks.Add(new PersonalBookmark
            {
                PageIndex = page,
                Label = Strings.Format("BookmarkPageLabel", page + 1),
                CreatedUtcTicks = DateTime.UtcNow.Ticks,
            });
            _currentAnnotations.Bookmarks.Sort((a, b) => a.PageIndex.CompareTo(b.PageIndex));
        }

        PersistCurrentAnnotations();
        _sidePanel.SetPersonalBookmarks(_currentAnnotations.Bookmarks);
        UpdateBookmarkButtonState();
        ShowHudStatus(
            added ? Strings.Get("BookmarkAddedHud") : Strings.Get("BookmarkRemovedHud"),
            added ? IconKind.BookmarkFilled : IconKind.Bookmark,
            mutedIcon: !added);
    }

    private void RemovePersonalBookmark(int pageIndex)
    {
        if (_currentAnnotations.Bookmarks.RemoveAll(b => b.PageIndex == pageIndex) > 0)
        {
            PersistCurrentAnnotations();
            _sidePanel.SetPersonalBookmarks(_currentAnnotations.Bookmarks);
            UpdateBookmarkButtonState();
        }
    }

    private void RenamePersonalBookmark(int pageIndex, string newLabel)
    {
        var updated = false;
        foreach (var bookmark in _currentAnnotations.Bookmarks)
        {
            if (bookmark.PageIndex == pageIndex)
            {
                bookmark.Label = newLabel;
                updated = true;
                break;
            }
        }
        if (updated)
        {
            PersistCurrentAnnotations();
            _sidePanel.SetPersonalBookmarks(_currentAnnotations.Bookmarks);
        }
    }

    private void OnHighlightButtonClick()
    {
        if (_document is null || _showingStartTab)
        {
            return;
        }
        if (_viewer.HasSelection)
        {
            AddHighlight(_settings.HighlightColor);
        }
        else
        {
            ShowHighlightColorMenu();
        }
    }

    private List<ContextMenuItem> BuildHighlightColorMenuItems()
    {
        var current = HighlightColors.Normalize(_settings.HighlightColor);
        var items = new List<ContextMenuItem>(HighlightColors.All.Length);
        foreach (var color in HighlightColors.All)
        {
            var chosen = color;
            items.Add(new ContextMenuItem(
                GetHighlightColorName(chosen),
                () => SelectHighlightColor(chosen),
                chosen == current ? IconKind.Check : IconKind.None,
                true,
                Theme.HighlightColor(chosen)));
        }
        return items;
    }

    private void ShowHighlightColorMenu()
    {
        if (_document is null || _showingStartTab)
        {
            return;
        }

        var menu = ThemedContextMenu.Create(BuildHighlightColorMenuItems().ToArray());
        var anchor = _highlightButton.PointToScreen(new Point(0, _highlightButton.Height));
        menu.ShowClamped(anchor);
    }

    private void SelectHighlightColor(string color)
    {
        var normalized = HighlightColors.Normalize(color);
        _settings.HighlightColor = normalized;
        UpdateHighlightIndicator();
        if (!_suppressPersistenceOnClose)
        {
            _store.Save(_settings);
        }
        if (_viewer.HasSelection)
        {
            AddHighlight(normalized);
        }
    }

    private void UpdateHighlightIndicator()
        => _highlightButton.IndicatorColor = Theme.HighlightColor(_settings.HighlightColor);

    private static string GetHighlightColorName(string color)
        => HighlightColors.Normalize(color) switch
        {
            HighlightColors.Green => Strings.Get("HighlightGreen"),
            HighlightColors.Blue => Strings.Get("HighlightBlue"),
            HighlightColors.Pink => Strings.Get("HighlightPink"),
            _ => Strings.Get("HighlightYellow"),
        };

    /// <summary>Copies the selected text to the clipboard.</summary>
    private void CopySelection()
    {
        var text = _viewer.GetSelectedText();
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        try
        {
            Clipboard.SetText(text);
            // English and the Romance languages need a singular form here;
            // German and Portuguese use the same wording for both. The catalog
            // carries the singular, so the count picks the key and no language
            // branch is involved.
            var copiedMessage = Strings.Format(text.Length == 1 ? "CopiedCharactersOne" : "CopiedCharacters", text.Length);
            UpdateStatus(copiedMessage);
            ShowHudStatus(copiedMessage.TrimEnd('.'), IconKind.Copy);
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            // The clipboard is a shared OS resource and another process can hold
            // it. Losing one copy is not worth an error dialog.
            Core.Diagnostics.AppLog.Warn("Clipboard was busy; the copy was skipped.");
        }
    }

    /// <summary>
    /// Shows the page context menu. A reader expects Copy and Select all here,
    /// plus highlight actions when text is selected or hovered over a highlight.
    /// </summary>
    private ThemedContextMenu? _activePageMenu;

    internal ThemedContextMenu? ActivePageMenuForTest => _activePageMenu;

    internal void ShowPageContextMenuForTest()
    {
        if (_document is null)
        {
            return;
        }
        var center = _viewer.PointToScreen(new Point(_viewer.ClientSize.Width / 2, _viewer.ClientSize.Height / 3));
        ShowPageContextMenu(center, new Point(_viewer.ClientSize.Width / 2, _viewer.ClientSize.Height / 3));
    }

    internal IReadOnlyList<ContextMenuItem> BuildPageContextMenuItems(Point viewerLocation)
    {
        if (_document is null || _showingStartTab)
        {
            return [];
        }

        var targetPageIndex = _viewer.PageIndexAt(viewerLocation) ?? _viewer.FirstVisiblePage;
        var items = new List<ContextMenuItem>
        {
            new(Strings.Get("Copy"), CopySelection, IconKind.Copy, _viewer.HasSelection) { InputGestureText = "Ctrl+C" },
            new(Strings.Get("SelectAll"), () => _viewer.SelectAllOnCurrentPage(), IconKind.SelectAll, true) { InputGestureText = "Ctrl+A" },
        };

        if (_viewer.HasSelection)
        {
            items.Add(ContextMenuItem.Separator());
            items.Add(new ContextMenuItem($"{Strings.Get("Highlight")} ({Strings.Get("HighlightYellow")})", () => AddHighlight(HighlightColors.Yellow), IconKind.Highlight, true, Theme.HighlightColor(HighlightColors.Yellow)));
            items.Add(new ContextMenuItem($"{Strings.Get("Highlight")} ({Strings.Get("HighlightGreen")})", () => AddHighlight(HighlightColors.Green), IconKind.Highlight, true, Theme.HighlightColor(HighlightColors.Green)));
            items.Add(new ContextMenuItem($"{Strings.Get("Highlight")} ({Strings.Get("HighlightBlue")})", () => AddHighlight(HighlightColors.Blue), IconKind.Highlight, true, Theme.HighlightColor(HighlightColors.Blue)));
            items.Add(new ContextMenuItem($"{Strings.Get("Highlight")} ({Strings.Get("HighlightPink")})", () => AddHighlight(HighlightColors.Pink), IconKind.Highlight, true, Theme.HighlightColor(HighlightColors.Pink)));
        }
        else if (_viewer.HitTestHighlight(viewerLocation) is { } existing)
        {
            items.Add(ContextMenuItem.Separator());
            items.Add(ContextMenuItem.DangerItem(Strings.Get("RemoveHighlight"), () => RemoveHighlight(existing), IconKind.Delete));
        }

        items.Add(ContextMenuItem.Separator());
        var bookmarked = IsCurrentPageBookmarked();
        items.Add(new ContextMenuItem(
            bookmarked ? Strings.Get("RemoveBookmark") : Strings.Get("AddBookmark"),
            ToggleCurrentPageBookmark,
            bookmarked ? IconKind.BookmarkFilled : IconKind.Bookmark,
            true));
        items.Add(ContextMenuItem.Separator());
        items.Add(new ContextMenuItem(Strings.Get("ExtractPages"), () => ExtractActiveDocumentPages(targetPageIndex), IconKind.PageExtract, true) { InputGestureText = "Ctrl+E" });
        items.Add(new ContextMenuItem(Strings.Get("SavePageAs"), () => SavePageAsDocument(targetPageIndex), IconKind.Save, true));
        items.Add(new ContextMenuItem(Strings.Get("SaveAs"), SaveAsDocument, IconKind.Save, true) { InputGestureText = "Ctrl+S" });
        items.Add(new ContextMenuItem(
            Strings.Get("ExportAnnotations"),
            ShowExportAnnotationsDialog,
            IconKind.Save,
            _currentAnnotations.Highlights.Count > 0 || _currentAnnotations.Bookmarks.Count > 0));
        items.Add(new ContextMenuItem(Strings.Get("Print"), PrintDocument, IconKind.Print, true) { InputGestureText = "Ctrl+P" });
        items.Add(ContextMenuItem.Separator());
        items.Add(new ContextMenuItem(Strings.Get("TrayHelp"), null, IconKind.Help, children: [
            CreateKeyboardShortcutsMenuItem(),
            ContextMenuItem.Separator(),
            new ContextMenuItem(Strings.Get("TrayAbout"), () => ShowAboutDialog(), IconKind.Info)
        ]));
        return items;
    }

    private void ShowPageContextMenu(Point screenLocation, Point viewerLocation)
    {
        var items = BuildPageContextMenuItems(viewerLocation);
        if (items.Count == 0)
        {
            return;
        }

        var menu = ThemedContextMenu.Create(items.ToArray());
        _activePageMenu = menu;
        menu.Closed += (_, _) =>
        {
            if (ReferenceEquals(_activePageMenu, menu))
            {
                _activePageMenu = null;
            }
        };
        menu.ShowClamped(screenLocation);
    }

    private void ViewerMouseUpForContextMenu(object? sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Right && _document is not null)
        {
            ShowPageContextMenu(Cursor.Position, e.Location);
        }
    }

    private void ChangeZoom(float factor)
    {
        _userZoomed = true;
        _fitPageActive = false;
        ApplyZoom(_viewer.Zoom * factor);
    }

    private void ApplyZoom(float zoom, bool userInitiated = true, bool showBanner = true)
    {
        if (userInitiated)
        {
            _userZoomed = true;
        }
        _zoom = Math.Clamp(zoom, 0.1f, 8f);
        _viewer.SetZoom(_zoom);
        SyncScrollBar();
        UpdateZoomIndicators();
        UpdateStatus();
        if (showBanner)
        {
            ShowZoomBanner(_zoom);
        }
        SaveViewState();
    }

    private void FitWidth()
    {
        if (_document is null)
        {
            return;
        }
        _fitPageActive = false;
        _userZoomed = false;
        ApplyZoom(FitWidthZoomFor(_viewer.FirstVisiblePage), userInitiated: false);
    }

    /// <summary>
    /// Zoom that fits the whole page inside the viewport, both dimensions. Used
    /// for pages taller than the screen, where fit-width alone still leaves the
    /// reader scrolling to see a single page.
    /// </summary>
    private float FitPageZoomFor(int pageIndex)
    {
        if (_document is null)
        {
            return 1f;
        }
        var size = _document.GetPageSize(pageIndex);
        var pageWidth = _rotation is 90 or 270 ? size.Height : size.Width;
        var pageHeight = _rotation is 90 or 270 ? size.Width : size.Height;
        var scale = _viewer.DeviceDpi / 96f;
        if (scale <= 0)
        {
            scale = 1f;
        }

        var viewportWidth = _viewer.ClientSize.Width;
        var viewportHeight = _viewer.ClientSize.Height;
        if (viewportWidth <= 0 || viewportHeight <= 0 || pageWidth <= 0 || pageHeight <= 0)
        {
            return 1f;
        }

        var gutter = Math.Max(24, (int)(Math.Min(viewportWidth, viewportHeight) * 0.04));
        var availableWidth = viewportWidth - gutter * 2;
        var availableHeight = viewportHeight - gutter * 2;
        if (availableWidth <= 0 || availableHeight <= 0)
        {
            return 1f;
        }

        // The tighter of the two constraints is what makes the whole page fit.
        var byWidth = availableWidth / (pageWidth * scale);
        var byHeight = availableHeight / (pageHeight * scale);
        return Math.Min(byWidth, byHeight);
    }

    private void FitPage() => FitPageCore(showBanner: true);

    private void FitPageCore(bool showBanner)
    {
        if (_document is null)
        {
            return;
        }
        var page = _viewer.FirstVisiblePage;
        var zoom = Math.Clamp(FitPageZoomFor(page), 0.1f, 8f);

        // A rotation swaps the page's visual axes, so the computed zoom is for
        // the rotated page: GetPageSize already reports the rotated size, and
        // ApplyZoom rebuilds the layout, which is enough.
        _fitPageActive = true;
        ApplyZoom(zoom, showBanner: showBanner);
        _viewer.ScrollToPage(page);
    }

    private void ToggleFooterFitMode()
    {
        if (_document is null || _showingStartTab)
        {
            return;
        }
        if (!_userZoomed && !_fitPageActive)
        {
            FitPage();
        }
        else
        {
            FitWidth();
        }
    }

    private string BuildZoomLabelTooltip()
    {
        var baseText = Strings.Get("ZoomLevel");
        if (_document is null || _showingStartTab)
        {
            return baseText;
        }
        if (_fitPageActive)
        {
            return $"{baseText} · {Strings.Get("FitPage")}";
        }
        if (!_userZoomed)
        {
            return $"{baseText} · {Strings.Get("FitWidth")}";
        }
        return baseText;
    }

    private void UpdateZoomIndicators()
    {
        var hasDoc = _document is not null && !_showingStartTab;
        var fitWidthActive = hasDoc && !_userZoomed && !_fitPageActive;
        var fitPageActive = hasDoc && _fitPageActive;
        var anyFitActive = fitWidthActive || fitPageActive;

        _fitWidthButton.IsActive = fitWidthActive;
        _fitPageButton.IsActive = fitPageActive;
        _statusFitButton.Enabled = hasDoc;
        _statusFitButton.Icon = fitPageActive ? IconKind.FitPage : IconKind.FitWidth;
        _statusFitButton.IsActive = anyFitActive;
        _statusFitButton.AccessibleName = fitPageActive ? Strings.Get("FitPage") : Strings.Get("FitWidth");
        _zoomLabel.ForeColor = anyFitActive ? Theme.Accent : Theme.TextMuted;
    }

    private void Rotate(int degrees)
    {
        if (_document is null)
        {
            return;
        }
        _rotation = ((_rotation + degrees) % 360 + 360) % 360;
        _viewer.SetRotation(_rotation);
        _sidePanel.SetRotation(_rotation);
        if (_fitPageActive)
        {
            FitPageCore(showBanner: false);
        }
        else if (!_userZoomed)
        {
            FitWidthOnOpen();
        }
        SyncScrollBar();
        UpdateStatus();
        ShowHudStatus($"{_rotation}°", degrees < 0 ? IconKind.RotateLeft : IconKind.RotateRight);
        SaveViewState();
    }

    private void SetActiveTool(ViewerTool tool)
    {
        _viewer.ActiveTool = tool;
        var hasDoc = _document is not null && !_showingStartTab;
        _handToolButton.IsActive = hasDoc && tool == ViewerTool.Pan;
        _selectToolButton.IsActive = hasDoc && tool == ViewerTool.Select;
        if (hasDoc)
        {
            ShowHudStatus(
                tool == ViewerTool.Pan ? Strings.Get("HandToolHud") : Strings.Get("SelectTool"),
                tool == ViewerTool.Pan ? IconKind.Hand : IconKind.TextCursor);
        }
    }

    private void GoToPage(int pageIndex)
    {
        if (_document is null)
        {
            return;
        }
        var clamped = Math.Clamp(pageIndex, 0, _document.PageCount - 1);
        _viewer.ScrollToPage(clamped);
        SyncScrollBar();
        UpdateStatus();
        SaveViewState();
    }

    private void BeginPageJump()
    {
        if (_document is null)
        {
            return;
        }

        var scale = DeviceDpi / 96f;
        var width = Math.Max(56, (int)Math.Round(68 * scale));
        var height = Math.Max(20, _statusBar.Height - 6);
        _pageJumpHost.ScaleFactor = scale;
        _pageJumpHost.Bounds = new Rectangle(
            _pageLabel.Left + (int)Math.Round(6 * scale),
            (_statusBar.Height - height) / 2,
            width,
            height);
        _pageJumpHost.LayoutInput();
        _pageJumpField.ResetHistory((_viewer.FirstVisiblePage + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
        _pageJumpHost.Revalidate();
        _pageJumpHost.Visible = true;
        _pageJumpHost.BringToFront();
        _pageJumpField.Focus();
        _pageJumpField.SelectAll();
    }

    private void EndPageJump(bool commit)
    {
        if (!_pageJumpHost.Visible)
        {
            return;
        }
        var text = _pageJumpField.Text.Trim();
        _pageJumpHost.Visible = false;
        if (commit && int.TryParse(text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var pageNumber))
        {
            GoToPage(pageNumber - 1);
        }
        _viewer.Focus();
    }

    private void OnPageJumpKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Enter)
        {
            EndPageJump(commit: true);
            e.Handled = true;
            e.SuppressKeyPress = true;
        }
        else if (e.KeyCode == Keys.Escape)
        {
            EndPageJump(commit: false);
            e.Handled = true;
            e.SuppressKeyPress = true;
        }
    }

    internal void BeginZoomEditForTest() => BeginZoomEdit();

    internal void EndZoomEditForTest(bool commit) => EndZoomEdit(commit);

    private void BeginZoomEdit()
    {
        if (_document is null || _showingStartTab)
        {
            return;
        }

        var scale = DeviceDpi > 0 ? DeviceDpi / 96f : 1f;
        _zoomEditHost.ScaleFactor = scale;
        PositionZoomEditField(scale);
        _zoomEditField.ResetHistory(((int)Math.Round(_viewer.Zoom * 100)).ToString(System.Globalization.CultureInfo.InvariantCulture));
        _zoomEditHost.Revalidate();
        _zoomEditHost.Visible = true;
        _zoomEditHost.BringToFront();
        _zoomEditField.Focus();
        _zoomEditField.SelectAll();
    }

    private void EndZoomEdit(bool commit)
    {
        if (!_zoomEditHost.Visible)
        {
            return;
        }
        var text = _zoomEditField.Text;
        _zoomEditHost.Visible = false;
        if (commit && ZoomSlider.TryParseZoomPercent(text, out var targetZoom))
        {
            _fitPageActive = false;
            ApplyZoom(targetZoom);
        }
        _viewer.Focus();
    }

    private void OnZoomEditKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Enter)
        {
            EndZoomEdit(commit: true);
            e.Handled = true;
            e.SuppressKeyPress = true;
        }
        else if (e.KeyCode == Keys.Escape)
        {
            EndZoomEdit(commit: false);
            e.Handled = true;
            e.SuppressKeyPress = true;
        }
    }

    private void ShowZoomMenu()
    {
        if (_document is null)
        {
            return;
        }

        var presets = new[] { 0.5f, 0.75f, 1.0f, 1.25f, 1.5f, 2.0f, 3.0f };
        var items = new List<ContextMenuItem>();
        foreach (var preset in presets)
        {
            var zoomValue = preset;
            var label = Strings.Format("ZoomPercent", (int)Math.Round(zoomValue * 100));
            var isCurrent = Math.Abs(_viewer.Zoom - zoomValue) < 0.01f;
            items.Add(new ContextMenuItem(label, () =>
            {
                _fitPageActive = false;
                ApplyZoom(zoomValue);
            }, isCurrent ? IconKind.Check : IconKind.None));
        }

        items.Add(ContextMenuItem.Separator());
        items.Add(new ContextMenuItem(Strings.Get("FitWidth"), FitWidth, IconKind.FitWidth));
        items.Add(new ContextMenuItem(Strings.Get("FitPage"), FitPage, IconKind.FitPage));
        items.Add(new ContextMenuItem(Strings.Get("ZoomReset"), () =>
        {
            _fitPageActive = false;
            ApplyZoom(1f);
        }, IconKind.None));
        items.Add(ContextMenuItem.Separator());
        items.Add(new ContextMenuItem(Strings.Get("ZoomCustom"), BeginZoomEdit, IconKind.Sliders));

        var menu = ThemedContextMenu.Create(items.ToArray());
        var anchor = _zoomLabel.PointToScreen(new Point(0, 0));
        menu.ShowClamped(new Point(anchor.X, anchor.Y - menu.PreferredSize.Height));
    }

    private async void PrintDocument()
    {
        if (_document is null)
        {
            return;
        }
        await PdfPrintService.PrintAsync(this, _engine, _document, _documentPath, _viewer.Rotation);
    }

    private readonly List<string> _pendingExplorerMergePaths = new();
    private readonly Dictionary<string, (string SuggestedDir, int SourceCount, int TotalPages)> _pendingUnsavedMergeMeta = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _pendingDeleteTempFiles = new();
    private readonly System.Windows.Forms.Timer _explorerMergeTimer = new() { Interval = 350 };

    public void QueueExplorerMergeFiles(IReadOnlyList<string> paths)
    {
        if (paths is null || paths.Count == 0)
        {
            return;
        }
        foreach (var raw in paths)
        {
            if (string.IsNullOrWhiteSpace(raw) || !File.Exists(raw))
            {
                continue;
            }
            var full = NormalizePath(raw);
            if (!full.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            if (!_pendingExplorerMergePaths.Any(p => string.Equals(p, full, StringComparison.OrdinalIgnoreCase)))
            {
                _pendingExplorerMergePaths.Add(full);
            }
        }
        if (_pendingExplorerMergePaths.Count == 0)
        {
            return;
        }
        _explorerMergeTimer.Stop();
        _explorerMergeTimer.Start();
    }

    private void FlushExplorerMergeQueue()
    {
        if (_pendingExplorerMergePaths.Count == 0 || IsDisposed)
        {
            return;
        }
        var batch = _pendingExplorerMergePaths.ToArray();
        _pendingExplorerMergePaths.Clear();
        if (batch.Length == 1)
        {
            ShowMergeDialog(initialPaths: batch);
        }
        else
        {
            _ = MergeExplorerFilesIntoTabAsync(batch);
        }
    }

    internal MergeDocumentsDialog CreateMergeDialogForProbe(IReadOnlyList<string> samplePaths)
        => new(_engine, GetOpenRegularTabPaths(), samplePaths, _settings.MergeOpenAfterSave);

    private List<string> GetOpenRegularTabPaths()
        => _sessions
            .Where(s => !s.IsUnsaved && File.Exists(s.FilePath))
            .Select(s => s.FilePath)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    private async void ShowMergeDialog(IReadOnlyList<string>? initialPaths = null)
    {
        RestoreWindowForInteraction(settleImmediately: true);
        using var dialog = new MergeDocumentsDialog(_engine, GetOpenRegularTabPaths(), initialPaths, _settings.MergeOpenAfterSave);
        if (ModalBackdrop.ShowDialog(this, dialog) != DialogResult.OK)
        {
            return;
        }
        if (_settings.MergeOpenAfterSave != dialog.OpenMergedDocument)
        {
            _settings.MergeOpenAfterSave = dialog.OpenMergedDocument;
            _store.Save(_settings);
        }

        var selected = dialog.SelectedSources;
        if (selected.Count < 2)
        {
            return;
        }

        using var saveDialog = new SaveFileDialog
        {
            Title = Strings.Get("MergeSaveTitle"),
            Filter = Strings.Get("PdfFilter"),
            DefaultExt = "pdf",
            AddExtension = true,
            OverwritePrompt = true,
            InitialDirectory = Path.GetDirectoryName(selected[0].FilePath),
            FileName = Strings.Get("MergedFileName"),
        };
        if (saveDialog.ShowDialog(this) != DialogResult.OK || string.IsNullOrWhiteSpace(saveDialog.FileName))
        {
            return;
        }

        UpdateStatus(Strings.Get("MergeWorking"));
        var result = await MergeWithPasswordLoopAsync(selected, saveDialog.FileName);
        if (IsDisposed)
        {
            return;
        }
        if (result is null)
        {
            UpdateStatus();
            return;
        }
        if (!result.Success)
        {
            ThemedMessageBox.Show(this, Strings.Get("MergeError"), Strings.Get("MergeDocumentsTitle"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            UpdateStatus();
            return;
        }

        var savedPath = result.OutputPath ?? saveDialog.FileName;
        UpdateStatus(Strings.Format("MergeCompletedStatus", selected.Count, result.TotalPages, Path.GetFileName(savedPath)));
        ShowHudStatus(Strings.Format("MergeCompletedHud", selected.Count), IconKind.Merge);
        if (dialog.OpenMergedDocument)
        {
            OpenExportedDocument(savedPath);
        }
    }

    private async Task MergeExplorerFilesIntoTabAsync(string[] sourcePaths)
    {
        RestoreWindowForInteraction(settleImmediately: false);
        var tempDir = Path.Combine(Path.GetTempPath(), "CyberPDF");
        Directory.CreateDirectory(tempDir);
        var tempPath = NormalizePath(Path.Combine(tempDir, $"merged-{Guid.NewGuid():N}.pdf"));

        UpdateStatus(Strings.Get("MergeWorking"));
        var result = await MergeWithPasswordLoopAsync(sourcePaths.Select(p => new PdfMergeSource(p)).ToArray(), tempPath);
        if (IsDisposed)
        {
            TryDeleteFile(tempPath);
            return;
        }
        if (result is null)
        {
            TryDeleteFile(tempPath);
            UpdateStatus();
            return;
        }
        if (!result.Success)
        {
            TryDeleteFile(tempPath);
            ThemedMessageBox.Show(this, Strings.Get("MergeError"), Strings.Get("MergeDocumentsTitle"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            UpdateStatus();
            return;
        }

        var suggestedDir = Path.GetDirectoryName(sourcePaths[0])
            ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        _pendingUnsavedMergeMeta[tempPath] = (suggestedDir, sourcePaths.Length, result.TotalPages);
        OpenDocument(tempPath);
    }

    private async Task<PdfMergeResult?> MergeWithPasswordLoopAsync(IReadOnlyList<PdfMergeSource> initialSources, string outputPath)
    {
        var passwords = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        while (true)
        {
            var sources = initialSources
                .Select(s => s with { Password = passwords.GetValueOrDefault(s.FilePath) ?? s.Password })
                .ToArray();
            var tcs = new TaskCompletionSource<PdfMergeResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            if (!_engine.MergeDocuments(sources, outputPath, res => tcs.TrySetResult(res), ex => tcs.TrySetResult(PdfMergeResult.Fail(null, PdfOpenError.Unknown, ex.Message))))
            {
                return PdfMergeResult.Fail(null, PdfOpenError.Unknown);
            }

            var result = await tcs.Task;
            if (IsDisposed)
            {
                return null;
            }
            if (!result.Success
                && result.OpenError is PdfOpenError.PasswordRequired or PdfOpenError.WrongPassword
                && !string.IsNullOrWhiteSpace(result.FailedFilePath))
            {
                using var pwdDialog = new PasswordDialog(
                    Path.GetFileName(result.FailedFilePath),
                    wrongPassword: result.OpenError == PdfOpenError.WrongPassword);
                if (ModalBackdrop.ShowDialog(this, pwdDialog) != DialogResult.OK)
                {
                    return null;
                }
                passwords[result.FailedFilePath] = pwdDialog.Password;
                continue;
            }
            return result;
        }
    }

    private void ScheduleTempFileDelete(string path)
    {
        if (!string.IsNullOrWhiteSpace(path) && !_pendingDeleteTempFiles.Contains(path, StringComparer.OrdinalIgnoreCase))
        {
            _pendingDeleteTempFiles.Add(path);
        }
        BeginInvoke(new Action(FlushPendingTempDeletes));
    }

    private void FlushPendingTempDeletes()
    {
        for (var i = _pendingDeleteTempFiles.Count - 1; i >= 0; i--)
        {
            if (TryDeleteFile(_pendingDeleteTempFiles[i]))
            {
                _pendingDeleteTempFiles.RemoveAt(i);
            }
        }
    }

    private static bool TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private const int MaxPageEditHistory = 25;

    private static DocumentAnnotations CloneAnnotations(DocumentAnnotations source)
        => new()
        {
            Highlights = source.Highlights
                .Select(h => new TextHighlight
                {
                    Id = h.Id,
                    PageIndex = h.PageIndex,
                    Start = h.Start,
                    Length = h.Length,
                    Color = h.Color,
                    Snippet = h.Snippet,
                })
                .ToList(),
            Bookmarks = source.Bookmarks
                .Select(b => new PersonalBookmark
                {
                    PageIndex = b.PageIndex,
                    Label = b.Label,
                    CreatedUtcTicks = b.CreatedUtcTicks,
                })
                .ToList(),
        };

    private static bool IsTempFileReferenced(DocumentSession session, string path)
    {
        if (session.TempFilePath is not null && string.Equals(session.TempFilePath, path, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        return session.UndoStack.Any(s => s.IsTempFile && string.Equals(s.FilePath, path, StringComparison.OrdinalIgnoreCase))
            || session.RedoStack.Any(s => s.IsTempFile && string.Equals(s.FilePath, path, StringComparison.OrdinalIgnoreCase));
    }

    private void DeleteUnreferencedHistoryTemp(DocumentSession session, PageEditSnapshot snapshot, bool addPendingOnly = false)
    {
        if (!snapshot.IsTempFile || IsTempFileReferenced(session, snapshot.FilePath))
        {
            return;
        }
        if (addPendingOnly)
        {
            _pendingDeleteTempFiles.Add(snapshot.FilePath);
        }
        else
        {
            ScheduleTempFileDelete(snapshot.FilePath);
        }
    }

    private void ClearSessionRedoStack(DocumentSession session)
    {
        var dropped = session.RedoStack.ToList();
        session.RedoStack.Clear();
        foreach (var entry in dropped)
        {
            DeleteUnreferencedHistoryTemp(session, entry);
        }
    }

    private void DrainSessionHistoryTempFiles(DocumentSession session, bool scheduleDelete)
    {
        var dropped = session.UndoStack.Concat(session.RedoStack).ToList();
        session.UndoStack.Clear();
        session.RedoStack.Clear();
        foreach (var entry in dropped)
        {
            DeleteUnreferencedHistoryTemp(session, entry, addPendingOnly: !scheduleDelete);
        }
    }

    private void PushUndoSnapshot(DocumentSession session, PageEditSnapshot snapshot)
    {
        session.UndoStack.Add(snapshot);
        if (session.UndoStack.Count > MaxPageEditHistory)
        {
            var oldest = session.UndoStack[0];
            session.UndoStack.RemoveAt(0);
            DeleteUnreferencedHistoryTemp(session, oldest);
        }
    }

    private PageEditSnapshot CapturePageEditSnapshot(DocumentSession session, int targetPage)
        => new(
            FilePath: session.FilePath,
            IsTempFile: session.TempFilePath is not null && string.Equals(session.TempFilePath, session.FilePath, StringComparison.OrdinalIgnoreCase),
            HasUnsavedChanges: session.HasUnsavedChanges,
            OriginalSavePath: session.OriginalSavePath,
            DisplayTitle: session.DisplayTitle,
            Annotations: CloneAnnotations(_currentAnnotations),
            TargetPage: targetPage);

    private void ReorderActiveDocumentPages(int fromIndex, int toIndex)
    {
        if (_document is null || _showingStartTab || _reorderingPages)
        {
            return;
        }
        if (_activeSessionIndex < 0 || _activeSessionIndex >= _sessions.Count)
        {
            return;
        }
        if (fromIndex == toIndex || (uint)fromIndex >= (uint)_document.PageCount || (uint)toIndex >= (uint)_document.PageCount)
        {
            return;
        }

        var session = _sessions[_activeSessionIndex];
        var oldDoc = session.Document;
        var tempPath = CreatePageEditTempPath("reordered");
        RunSessionPageEdit(
            session,
            oldDoc,
            tempPath,
            errorKey: "PageReorderError",
            queue: (onDone, onErr) => _engine.ReorderPages(oldDoc, fromIndex, toIndex, tempPath, onDone, onErr),
            applyAnnotations: () =>
            {
                foreach (var bookmark in _currentAnnotations.Bookmarks)
                {
                    bookmark.PageIndex = PdfPageOrder.MapPageIndex(bookmark.PageIndex, fromIndex, toIndex);
                }
                _currentAnnotations.Bookmarks.Sort((a, b) => a.PageIndex.CompareTo(b.PageIndex));
                foreach (var highlight in _currentAnnotations.Highlights)
                {
                    highlight.PageIndex = PdfPageOrder.MapPageIndex(highlight.PageIndex, fromIndex, toIndex);
                }
            },
            targetPage: _ => toIndex,
            statusMessage: Strings.Format("PageReorderedStatus", fromIndex + 1, toIndex + 1),
            hudText: Strings.Format("PageReorderedHud", fromIndex + 1, toIndex + 1),
            hudIcon: IconKind.Document);
    }

    private void RotateActiveDocumentPage(int pageIndex, int deltaQuarterTurns)
    {
        if (_document is null || _showingStartTab || _reorderingPages)
        {
            return;
        }
        if (_activeSessionIndex < 0 || _activeSessionIndex >= _sessions.Count)
        {
            return;
        }
        if ((uint)pageIndex >= (uint)_document.PageCount)
        {
            return;
        }

        var session = _sessions[_activeSessionIndex];
        var oldDoc = session.Document;
        var tempPath = CreatePageEditTempPath("rotated");
        RunSessionPageEdit(
            session,
            oldDoc,
            tempPath,
            errorKey: "PageEditError",
            queue: (onDone, onErr) => _engine.RotatePage(oldDoc, pageIndex, deltaQuarterTurns, tempPath, onDone, onErr),
            applyAnnotations: null,
            targetPage: _ => pageIndex,
            statusMessage: Strings.Format("PageRotatedStatus", pageIndex + 1),
            hudText: Strings.Format("PageRotatedHud", pageIndex + 1),
            hudIcon: deltaQuarterTurns < 0 ? IconKind.RotateLeft : IconKind.RotateRight);
    }

    private void DeleteActiveDocumentPage(int pageIndex)
    {
        if (_document is null || _showingStartTab || _reorderingPages || _document.PageCount <= 1)
        {
            return;
        }
        if (_activeSessionIndex < 0 || _activeSessionIndex >= _sessions.Count)
        {
            return;
        }
        if ((uint)pageIndex >= (uint)_document.PageCount)
        {
            return;
        }

        var session = _sessions[_activeSessionIndex];
        var oldDoc = session.Document;
        var tempPath = CreatePageEditTempPath("deleted");
        RunSessionPageEdit(
            session,
            oldDoc,
            tempPath,
            errorKey: "PageEditError",
            queue: (onDone, onErr) => _engine.DeletePage(oldDoc, pageIndex, tempPath, onDone, onErr),
            applyAnnotations: () =>
            {
                _currentAnnotations.Bookmarks.RemoveAll(b => b.PageIndex == pageIndex);
                foreach (var bookmark in _currentAnnotations.Bookmarks)
                {
                    bookmark.PageIndex = PdfPageOrder.MapPageIndexAfterDelete(bookmark.PageIndex, pageIndex);
                }
                _currentAnnotations.Highlights.RemoveAll(h => h.PageIndex == pageIndex);
                foreach (var highlight in _currentAnnotations.Highlights)
                {
                    highlight.PageIndex = PdfPageOrder.MapPageIndexAfterDelete(highlight.PageIndex, pageIndex);
                }
            },
            targetPage: newCount => Math.Clamp(pageIndex, 0, Math.Max(0, newCount - 1)),
            statusMessage: Strings.Format("PageDeletedStatus", pageIndex + 1),
            hudText: Strings.Format("PageDeletedHud", pageIndex + 1),
            hudIcon: IconKind.Delete);
    }

    private static string CreatePageEditTempPath(string prefix)
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "CyberPDF");
        Directory.CreateDirectory(tempDir);
        return NormalizePath(Path.Combine(tempDir, $"{prefix}-{Guid.NewGuid():N}.pdf"));
    }

    private void RunSessionPageEdit(
        DocumentSession session,
        PdfDocument oldDoc,
        string tempPath,
        string errorKey,
        Func<Action<PdfReorderResult>, Action<Exception>, bool> queue,
        Action? applyAnnotations,
        Func<int, int> targetPage,
        string statusMessage,
        string hudText,
        IconKind hudIcon)
    {
        _reorderingPages = true;
        var queued = queue(
            result =>
            {
                if (IsDisposed)
                {
                    result.Document?.Dispose();
                    TryDeleteFile(tempPath);
                    return;
                }
                BeginInvoke(() =>
                {
                    _reorderingPages = false;
                    if (IsDisposed)
                    {
                        result.Document?.Dispose();
                        TryDeleteFile(tempPath);
                        return;
                    }
                    if (!result.Success || result.Document is null || string.IsNullOrWhiteSpace(result.OutputPath))
                    {
                        TryDeleteFile(tempPath);
                        ThemedMessageBox.Show(this, Strings.Get(errorKey), Strings.Get("AppTitle"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        UpdateStatus();
                        return;
                    }
                    if (!ReferenceEquals(_document, oldDoc) || !_sessions.Contains(session))
                    {
                        _engine.CloseDocument(result.Document);
                        TryDeleteFile(result.OutputPath);
                        return;
                    }

                    var previousSnapshot = CapturePageEditSnapshot(
                        session,
                        Math.Clamp(_viewer.FirstVisiblePage, 0, Math.Max(0, oldDoc.PageCount - 1)));
                    applyAnnotations?.Invoke();

                    var nextOriginalSavePath = (!session.IsUnsavedMerge && session.OriginalSavePath is null)
                        ? session.FilePath
                        : session.OriginalSavePath;
                    var nextDisplayTitle = (!session.IsUnsavedMerge && session.OriginalSavePath is null)
                        ? Path.GetFileName(session.FilePath)
                        : session.DisplayTitle;

                    PushUndoSnapshot(session, previousSnapshot);
                    ClearSessionRedoStack(session);

                    session.OriginalSavePath = nextOriginalSavePath;
                    session.DisplayTitle = nextDisplayTitle;
                    session.HasUnsavedChanges = true;
                    session.TempFilePath = result.OutputPath;
                    ApplySwappedDocument(
                        session,
                        oldDoc,
                        result.Document,
                        result.OutputPath,
                        targetPage(result.Document.PageCount),
                        statusMessage,
                        hudText,
                        hudIcon);
                });
            },
            _ =>
            {
                if (IsDisposed)
                {
                    TryDeleteFile(tempPath);
                    return;
                }
                BeginInvoke(() =>
                {
                    _reorderingPages = false;
                    TryDeleteFile(tempPath);
                    if (!IsDisposed)
                    {
                        ThemedMessageBox.Show(this, Strings.Get(errorKey), Strings.Get("AppTitle"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        UpdateStatus();
                    }
                });
            });

        if (!queued)
        {
            _reorderingPages = false;
            TryDeleteFile(tempPath);
        }
    }

    private bool CanUndoPageEdit
        => _document is not null && !_showingStartTab && !_reorderingPages
           && _activeSessionIndex >= 0 && _activeSessionIndex < _sessions.Count
           && _sessions[_activeSessionIndex].UndoStack.Count > 0;

    private bool CanRedoPageEdit
        => _document is not null && !_showingStartTab && !_reorderingPages
           && _activeSessionIndex >= 0 && _activeSessionIndex < _sessions.Count
           && _sessions[_activeSessionIndex].RedoStack.Count > 0;

    internal IReadOnlyList<ContextMenuItem> BuildThumbnailContextMenuItems(int pageIndex)
    {
        var canDelete = (_document?.PageCount ?? 0) > 1;
        return
        [
            new ContextMenuItem(
                Strings.Get("PageRotateLeft"),
                () => RotateActiveDocumentPage(pageIndex, -1),
                IconKind.RotateLeft),
            new ContextMenuItem(
                Strings.Get("PageRotateRight"),
                () => RotateActiveDocumentPage(pageIndex, 1),
                IconKind.RotateRight),
            ContextMenuItem.Separator(),
            new ContextMenuItem(
                Strings.Get("ExtractPages"),
                () => ExtractActiveDocumentPages(pageIndex),
                IconKind.PageExtract) { InputGestureText = "Ctrl+E" },
            new ContextMenuItem(
                Strings.Get("SavePageAs"),
                () => SavePageAsDocument(pageIndex),
                IconKind.Save),
            new ContextMenuItem(
                Strings.Get("SaveAs"),
                SaveAsDocument,
                IconKind.Save) { InputGestureText = "Ctrl+S" },
            ContextMenuItem.Separator(),
            new ContextMenuItem(
                Strings.Get("Undo"),
                UndoPageEdit,
                IconKind.Undo,
                enabled: CanUndoPageEdit) { InputGestureText = "Ctrl+Z" },
            new ContextMenuItem(
                Strings.Get("Redo"),
                RedoPageEdit,
                IconKind.Redo,
                enabled: CanRedoPageEdit) { InputGestureText = "Ctrl+Shift+Z" },
            ContextMenuItem.Separator(),
            ContextMenuItem.DangerItem(
                Strings.Get("PageDelete"),
                () => DeleteActiveDocumentPage(pageIndex),
                IconKind.Delete,
                enabled: canDelete),
        ];
    }

    private void ExtractActiveDocumentPages(int? initialPageZeroBased = null)
    {
        if (_document is null || _showingStartTab || _reorderingPages)
        {
            return;
        }
        if (_activeSessionIndex < 0 || _activeSessionIndex >= _sessions.Count)
        {
            return;
        }

        var session = _sessions[_activeSessionIndex];
        var sourceDoc = session.Document;
        var initialPage = initialPageZeroBased ?? _viewer.FirstVisiblePage;

        using var extractDialog = new ExtractPagesDialog(sourceDoc.PageCount, initialPage, openAfterSave: _settings.ExtractOpenAfterSave);
        if (ModalBackdrop.ShowDialog(this, extractDialog) != DialogResult.OK || string.IsNullOrWhiteSpace(extractDialog.SelectedRange))
        {
            return;
        }

        var range = extractDialog.SelectedRange;
        var openAfter = extractDialog.OpenAfterSave;
        if (_settings.ExtractOpenAfterSave != openAfter)
        {
            _settings.ExtractOpenAfterSave = openAfter;
            _store.Save(_settings);
        }
        var baseSource = session.OriginalSavePath ?? session.FilePath;
        var baseName = Path.GetFileNameWithoutExtension(string.IsNullOrWhiteSpace(baseSource) ? Strings.Get("MergedDocumentTitle") : baseSource);
        var sanitizedRange = range.Replace(',', '_').Replace(" ", string.Empty);
        var suggestedDir = Path.GetDirectoryName(baseSource);
        if (string.IsNullOrWhiteSpace(suggestedDir) || !Directory.Exists(suggestedDir))
        {
            suggestedDir = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        }

        using var saveDialog = new SaveFileDialog
        {
            Title = Strings.Get("ExtractPagesSaveTitle"),
            Filter = Strings.Get("PdfFilter"),
            DefaultExt = "pdf",
            AddExtension = true,
            OverwritePrompt = true,
            InitialDirectory = suggestedDir,
            FileName = $"{baseName}-p{sanitizedRange}.pdf",
        };
        if (saveDialog.ShowDialog(this) != DialogResult.OK || string.IsNullOrWhiteSpace(saveDialog.FileName))
        {
            return;
        }

        var outputPath = saveDialog.FileName;
        if (!string.IsNullOrWhiteSpace(session.FilePath)
            && string.Equals(Path.GetFullPath(session.FilePath), Path.GetFullPath(outputPath), StringComparison.OrdinalIgnoreCase))
        {
            ThemedMessageBox.Show(this, Strings.Get("ExtractPagesError"), Strings.Get("ExtractPagesTitle"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        UpdateStatus(Strings.Get("ExtractPagesWorking"));
        var queued = _engine.ExtractPages(
            sourceDoc,
            range,
            outputPath,
            result =>
            {
                if (IsDisposed)
                {
                    return;
                }
                BeginInvoke(() =>
                {
                    if (IsDisposed)
                    {
                        return;
                    }
                    if (!result.Success || string.IsNullOrWhiteSpace(result.OutputPath))
                    {
                        ThemedMessageBox.Show(this, Strings.Get("ExtractPagesError"), Strings.Get("ExtractPagesTitle"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        UpdateStatus();
                        return;
                    }

                    var status = Strings.Format("ExtractPagesCompletedStatus", result.TotalPages, Path.GetFileName(result.OutputPath));
                    if (openAfter)
                    {
                        OpenExportedDocument(result.OutputPath);
                    }
                    UpdateStatus(status);
                    ShowHudStatus(
                        Strings.Format(result.TotalPages == 1 ? "ExtractPagesOneHud" : "ExtractPagesHud", result.TotalPages),
                        IconKind.PageExtract);
                });
            },
            _ =>
            {
                if (IsDisposed)
                {
                    return;
                }
                BeginInvoke(() =>
                {
                    if (!IsDisposed)
                    {
                        ThemedMessageBox.Show(this, Strings.Get("ExtractPagesError"), Strings.Get("ExtractPagesTitle"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        UpdateStatus();
                    }
                });
            });

        if (!queued)
        {
            UpdateStatus();
        }
    }

    internal ThemedContextMenu? ActiveThumbnailMenuForTest => _sidePanel.LastThumbnailMenuForTest;

    internal void ShowThumbnailContextMenuForTest(int pageIndex)
    {
        ShowSidePanel(0);
        _sidePanel.ShowThumbnailContextMenuForTest(pageIndex);
    }

    internal void SetSidePanelHandleHoverForTest(bool hovered) => _sidePanelHandle.SetHoveredForTest(hovered);

    internal void CaptureToolTipForTest(string path)
    {
        if (_toolTip is null)
        {
            return;
        }
        _toolTip.ShowNow(_zoomInButton);
        Application.DoEvents();
        _toolTip.CaptureTo(path);
        _toolTip.Dismiss();
    }

    internal Controls.ThemedToolTip? ToolTipForProbe => _toolTip;

    internal void EnsureSidePanelCollapsedForProbe()
    {
        if (_sidePanel.Visible)
        {
            SetSidePanelVisible(false, persist: false);
        }
    }

    internal void ShowSidePanelHandleTooltipForProbe()
    {
        _toolTip?.ShowNow(_sidePanelHandle);
        Application.DoEvents();
    }

    internal SettingsDialog CreateSettingsDialogForProbe()
    {
        return new SettingsDialog(
            _settings,
            theme =>
            {
                _settings.Theme = theme;
                Theme.Apply(theme, _settings.AccentTint, _settings.ColorIntensity);
                ApplyTheme();
            },
            tint =>
            {
                _settings.AccentTint = AccentTints.Normalize(tint);
                Theme.Apply(_settings.Theme, _settings.AccentTint, _settings.ColorIntensity);
                ApplyTheme();
            },
            _ => { },
            () => { },
            null,
            intensity =>
            {
                Theme.Apply(_settings.Theme, _settings.AccentTint, intensity);
                ApplyTheme();
            },
            intensity =>
            {
                _settings.ColorIntensity = AccentTints.NormalizeIntensity(intensity);
                Theme.Apply(_settings.Theme, _settings.AccentTint, _settings.ColorIntensity);
                ApplyTheme();
            });
    }

    private void UndoPageEdit() => RestorePageEditFromStack(isRedo: false);

    private void RedoPageEdit() => RestorePageEditFromStack(isRedo: true);

    private void RestorePageEditFromStack(bool isRedo)
    {
        if (_document is null || _showingStartTab || _reorderingPages)
        {
            return;
        }
        if (_activeSessionIndex < 0 || _activeSessionIndex >= _sessions.Count)
        {
            return;
        }

        var session = _sessions[_activeSessionIndex];
        var sourceStack = isRedo ? session.RedoStack : session.UndoStack;
        var destStack = isRedo ? session.UndoStack : session.RedoStack;
        if (sourceStack.Count == 0)
        {
            return;
        }

        var oldDoc = session.Document;
        var target = sourceStack[^1];
        if (!File.Exists(target.FilePath))
        {
            sourceStack.RemoveAt(sourceStack.Count - 1);
            UpdateStatus(Strings.Get("PageEditError"));
            return;
        }

        _reorderingPages = true;
        _engine.OpenDocument(target.FilePath, null, openResult =>
        {
            if (IsDisposed)
            {
                openResult.Document?.Dispose();
                return;
            }
            BeginInvoke(() =>
            {
                _reorderingPages = false;
                if (IsDisposed)
                {
                    openResult.Document?.Dispose();
                    return;
                }
                if (!openResult.Success || openResult.Document is null)
                {
                    ThemedMessageBox.Show(this, Strings.Get("PageEditError"), Strings.Get("AppTitle"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    UpdateStatus();
                    return;
                }
                if (!ReferenceEquals(_document, oldDoc) || !_sessions.Contains(session) || sourceStack.Count == 0)
                {
                    _engine.CloseDocument(openResult.Document);
                    return;
                }

                sourceStack.RemoveAt(sourceStack.Count - 1);
                var currentSnapshot = CapturePageEditSnapshot(
                    session,
                    Math.Clamp(_viewer.FirstVisiblePage, 0, Math.Max(0, oldDoc.PageCount - 1)));
                destStack.Add(currentSnapshot);

                session.HasUnsavedChanges = target.HasUnsavedChanges;
                session.OriginalSavePath = target.OriginalSavePath;
                session.DisplayTitle = target.DisplayTitle;
                session.TempFilePath = target.IsTempFile ? target.FilePath : null;
                _currentAnnotations = CloneAnnotations(target.Annotations);

                var clampedPage = Math.Clamp(target.TargetPage, 0, Math.Max(0, openResult.Document.PageCount - 1));
                ApplySwappedDocument(
                    session,
                    oldDoc,
                    openResult.Document,
                    target.FilePath,
                    clampedPage,
                    Strings.Get(isRedo ? "PageEditRedoneStatus" : "PageEditUndoneStatus"),
                    Strings.Get(isRedo ? "PageRedoneHud" : "PageUndoneHud"),
                    isRedo ? IconKind.Redo : IconKind.Undo);
            });
        });
    }

    private void ApplySwappedDocument(
        DocumentSession session,
        PdfDocument oldDoc,
        PdfDocument newDoc,
        string newPath,
        int targetPage,
        string statusMessage,
        string hudText,
        IconKind hudIcon)
    {
        var savedZoom = _viewer.Zoom;
        var savedRotation = _viewer.Rotation;
        var savedLayout = _viewer.LayoutMode;
        var savedDark = _viewer.DarkPageMode;
        var savedPanelScroll = _sidePanel.ScrollValue;

        session.Document = newDoc;
        session.FilePath = newPath;
        session.PendingAnnotations = _currentAnnotations;

        _document = newDoc;
        _documentPath = newPath;
        _viewer.SetDocument(_document, dropCache: true);
        _viewer.SetLayoutMode(savedLayout);
        _viewer.SetDarkPageMode(savedDark);
        _viewer.SetRotation(savedRotation);
        _viewer.SetZoom(savedZoom);
        _viewer.SetHighlights(_currentAnnotations.Highlights);
        _viewer.ScrollToPage(targetPage);

        _sidePanel.SetDocument(_document);
        _sidePanel.SetPersonalBookmarks(_currentAnnotations.Bookmarks);
        _sidePanel.SetRotation(savedRotation);
        _sidePanel.SetDarkPageMode(savedDark);
        _sidePanel.ScrollValue = savedPanelScroll;
        _sidePanel.SetCurrentPage(targetPage);
        _sidePanel.EnsureAround(targetPage);

        _engine.CloseDocument(oldDoc);
        SaveCurrentSessionToMemory();
        SyncTaskbarTitle();
        SyncTabStrip();
        SyncScrollBar();
        UpdateCommandStates();
        UpdateStatus(statusMessage);
        ShowHudStatus(hudText, hudIcon);
    }

    private void SavePageAsDocument(int pageIndex)
    {
        if (_document is null || _showingStartTab || _reorderingPages)
        {
            return;
        }
        if (_activeSessionIndex < 0 || _activeSessionIndex >= _sessions.Count)
        {
            return;
        }
        var session = _sessions[_activeSessionIndex];
        if ((uint)pageIndex >= (uint)session.Document.PageCount)
        {
            return;
        }

        var baseSource = session.OriginalSavePath ?? session.FilePath;
        var baseName = Path.GetFileNameWithoutExtension(string.IsNullOrWhiteSpace(baseSource) ? Strings.Get("MergedDocumentTitle") : baseSource);
        var suggestedDir = Path.GetDirectoryName(baseSource);
        if (string.IsNullOrWhiteSpace(suggestedDir) || !Directory.Exists(suggestedDir))
        {
            suggestedDir = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        }

        using var saveDialog = new SaveFileDialog
        {
            Title = Strings.Get("SavePageAsTitle"),
            Filter = Strings.Get("PdfFilter"),
            DefaultExt = "pdf",
            AddExtension = true,
            OverwritePrompt = true,
            InitialDirectory = suggestedDir,
            FileName = $"{baseName}-p{pageIndex + 1}.pdf",
        };
        if (saveDialog.ShowDialog(this) != DialogResult.OK || string.IsNullOrWhiteSpace(saveDialog.FileName))
        {
            return;
        }

        var outputPath = saveDialog.FileName;
        if (!string.IsNullOrWhiteSpace(session.FilePath)
            && string.Equals(Path.GetFullPath(session.FilePath), Path.GetFullPath(outputPath), StringComparison.OrdinalIgnoreCase))
        {
            ThemedMessageBox.Show(this, Strings.Get("SaveAsError"), Strings.Get("SavePageAsTitle"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        SavePageAsToPathCore(session, pageIndex, outputPath);
    }

    internal void SavePageAsToPathForTest(int pageIndex, string outputPath)
    {
        if (_document is null || _activeSessionIndex < 0 || _activeSessionIndex >= _sessions.Count)
        {
            return;
        }
        SavePageAsToPathCore(_sessions[_activeSessionIndex], pageIndex, outputPath);
    }

    private void SavePageAsToPathCore(DocumentSession session, int pageIndex, string outputPath)
    {
        if ((uint)pageIndex >= (uint)session.Document.PageCount)
        {
            return;
        }
        var range = (pageIndex + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        UpdateStatus(Strings.Get("ExtractPagesWorking"));
        var queued = _engine.ExtractPages(
            session.Document,
            range,
            outputPath,
            result =>
            {
                if (IsDisposed)
                {
                    return;
                }
                BeginInvoke(() =>
                {
                    if (IsDisposed)
                    {
                        return;
                    }
                    if (!result.Success || string.IsNullOrWhiteSpace(result.OutputPath))
                    {
                        ThemedMessageBox.Show(this, Strings.Get("SaveAsError"), Strings.Get("SavePageAsTitle"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        UpdateStatus();
                        return;
                    }

                    var status = Strings.Format("SavedAsStatus", Path.GetFileName(result.OutputPath));
                    if (_settings.OpenSavedPageAfterSave)
                    {
                        OpenExportedDocument(result.OutputPath);
                    }
                    UpdateStatus(status);
                    ShowHudStatus(status.TrimEnd('.'), IconKind.Save);
                });
            },
            _ =>
            {
                if (IsDisposed)
                {
                    return;
                }
                BeginInvoke(() =>
                {
                    if (!IsDisposed)
                    {
                        ThemedMessageBox.Show(this, Strings.Get("SaveAsError"), Strings.Get("SavePageAsTitle"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        UpdateStatus();
                    }
                });
            });

        if (!queued)
        {
            UpdateStatus();
        }
    }

    private sealed record ExportAnnotationsContext(
        string DocumentName,
        string SourcePath,
        int HighlightCount,
        int BookmarkCount);

    private ExportAnnotationsContext? ResolveExportAnnotationsContext()
    {
        if (_document is null || _showingStartTab)
        {
            return null;
        }
        var annotations = _currentAnnotations;
        var highlightCount = annotations.Highlights.Count;
        var bookmarkCount = annotations.Bookmarks.Count;
        if (highlightCount == 0 && bookmarkCount == 0)
        {
            return null;
        }

        var activeSession = _activeSessionIndex >= 0 && _activeSessionIndex < _sessions.Count
            ? _sessions[_activeSessionIndex]
            : null;
        var sourcePath = activeSession?.OriginalSavePath ?? activeSession?.FilePath ?? _documentPath;
        var documentName = string.IsNullOrWhiteSpace(sourcePath)
            ? Strings.Get("AppTitle")
            : Path.GetFileName(sourcePath);
        if (string.IsNullOrWhiteSpace(documentName))
        {
            documentName = Strings.Get("AppTitle");
        }
        return new ExportAnnotationsContext(documentName, sourcePath ?? string.Empty, highlightCount, bookmarkCount);
    }

    internal (string DocumentName, int HighlightCount, int BookmarkCount)? ExportAnnotationsForProbe
    {
        get
        {
            var context = ResolveExportAnnotationsContext();
            return context is null
                ? null
                : (context.DocumentName, context.HighlightCount, context.BookmarkCount);
        }
    }

    private void ShowExportAnnotationsDialog()
    {
        if (ResolveExportAnnotationsContext() is not { } context)
        {
            return;
        }
        var highlightCount = context.HighlightCount;
        var bookmarkCount = context.BookmarkCount;
        var sourcePath = context.SourcePath;
        var documentName = context.DocumentName;

        RestoreWindowForInteraction(settleImmediately: true);
        using var dialog = new ExportAnnotationsDialog(documentName, highlightCount, bookmarkCount);
        if (ModalBackdrop.ShowDialog(this, dialog) != DialogResult.OK)
        {
            return;
        }
        var includeHighlights = dialog.IncludeHighlights;
        var includeBookmarks = dialog.IncludeBookmarks;
        if (!includeHighlights && !includeBookmarks)
        {
            return;
        }

        var suggestedDir = string.IsNullOrWhiteSpace(sourcePath)
            ? string.Empty
            : Path.GetDirectoryName(sourcePath) ?? string.Empty;
        if (string.IsNullOrWhiteSpace(suggestedDir) || !Directory.Exists(suggestedDir))
        {
            suggestedDir = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        }
        var baseName = string.IsNullOrWhiteSpace(sourcePath)
            ? Strings.Get("MergedDocumentTitle")
            : Path.GetFileNameWithoutExtension(sourcePath);
        if (string.IsNullOrWhiteSpace(baseName))
        {
            baseName = Strings.Get("MergedDocumentTitle");
        }

        using var saveDialog = new SaveFileDialog
        {
            Title = Strings.Get("ExportAnnotationsSaveTitle"),
            Filter = Strings.Get("ExportAnnotationsMarkdownFilter"),
            DefaultExt = "md",
            AddExtension = true,
            OverwritePrompt = true,
            InitialDirectory = suggestedDir,
            FileName = Strings.Format("ExportAnnotationsFileName", baseName),
        };
        if (saveDialog.ShowDialog(this) != DialogResult.OK || string.IsNullOrWhiteSpace(saveDialog.FileName))
        {
            return;
        }

        if (!TryWriteAnnotationsExport(saveDialog.FileName, includeHighlights, includeBookmarks))
        {
            ThemedMessageBox.Show(
                this,
                Strings.Get("ExportAnnotationsError"),
                Strings.Get("ExportAnnotationsTitle"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        var savedName = Path.GetFileName(saveDialog.FileName);
        UpdateStatus(Strings.Format("ExportAnnotationsCompletedStatus", savedName));
        ShowHudStatus(Strings.Get("ExportAnnotationsCompletedHud"), IconKind.Save);
    }

    internal bool TryWriteAnnotationsExport(string outputPath, bool includeHighlights, bool includeBookmarks)
    {
        var annotations = _currentAnnotations;
        var hasHighlights = includeHighlights && annotations.Highlights.Count > 0;
        var hasBookmarks = includeBookmarks && annotations.Bookmarks.Count > 0;
        if (string.IsNullOrWhiteSpace(outputPath) || (!hasHighlights && !hasBookmarks))
        {
            return false;
        }
        var activeSession = _activeSessionIndex >= 0 && _activeSessionIndex < _sessions.Count
            ? _sessions[_activeSessionIndex]
            : null;
        var sourcePath = activeSession?.OriginalSavePath ?? activeSession?.FilePath ?? _documentPath;
        var documentName = string.IsNullOrWhiteSpace(sourcePath)
            ? Strings.Get("AppTitle")
            : Path.GetFileName(sourcePath);
        if (string.IsNullOrWhiteSpace(documentName))
        {
            documentName = Strings.Get("AppTitle");
        }
        try
        {
            var markdown = AnnotationExporter.BuildMarkdown(documentName, annotations, includeHighlights, includeBookmarks);
            File.WriteAllText(outputPath, markdown, new System.Text.UTF8Encoding(false));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            Core.Diagnostics.AppLog.Warn($"Annotation export failed: {ex.Message}");
            return false;
        }
    }

    private void SaveAsDocument()
    {
        if (_document is null || _showingStartTab || string.IsNullOrWhiteSpace(_documentPath))
        {
            return;
        }
        var activeSession = _activeSessionIndex >= 0 && _activeSessionIndex < _sessions.Count
            ? _sessions[_activeSessionIndex]
            : null;
        if (activeSession is not null)
        {
            SaveSessionAs(activeSession, reopenIfActive: true);
        }
    }

    private bool SaveSessionAs(DocumentSession session, bool reopenIfActive)
    {
        if (string.IsNullOrWhiteSpace(session.FilePath) || !File.Exists(session.FilePath))
        {
            return false;
        }

        var isUnsavedMerge = session.IsUnsavedMerge;
        var isUnsaved = session.IsUnsaved;
        var suggestedPath = session.OriginalSavePath ?? session.FilePath;
        var isActive = _activeSessionIndex >= 0
            && _activeSessionIndex < _sessions.Count
            && ReferenceEquals(_sessions[_activeSessionIndex], session);

        using var dialog = new SaveFileDialog
        {
            Title = Strings.Get(isUnsavedMerge ? "MergeSaveTitle" : "SaveAsTitle"),
            Filter = Strings.Get("PdfFilter"),
            DefaultExt = "pdf",
            AddExtension = true,
            OverwritePrompt = true,
            InitialDirectory = isUnsavedMerge
                ? (session.SuggestedSaveDirectory ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments))
                : Path.GetDirectoryName(suggestedPath),
            FileName = isUnsavedMerge
                ? Strings.Get("MergedFileName")
                : Path.GetFileName(suggestedPath),
        };
        if (dialog.ShowDialog(this) != DialogResult.OK || string.IsNullOrWhiteSpace(dialog.FileName))
        {
            return false;
        }

        try
        {
            if (string.Equals(Path.GetFullPath(session.FilePath), Path.GetFullPath(dialog.FileName), StringComparison.OrdinalIgnoreCase))
            {
                var sameFileMessage = Strings.Get("SaveAsSameFile");
                UpdateStatus(sameFileMessage);
                if (reopenIfActive)
                {
                    ShowHudStatus(sameFileMessage.TrimEnd('.'), IconKind.Info, mutedIcon: true);
                }
                return false;
            }
            if (!DocumentSaver.SaveCopy(session.FilePath, dialog.FileName))
            {
                return false;
            }

            var annotationsToSave = session.PendingAnnotations ?? (isActive ? _currentAnnotations : null);
            if (annotationsToSave is not null && (annotationsToSave.Highlights.Count > 0 || annotationsToSave.Bookmarks.Count > 0))
            {
                var copy = new DocumentAnnotations
                {
                    Highlights = annotationsToSave.Highlights
                        .Select(h => new TextHighlight
                        {
                            Id = h.Id,
                            PageIndex = h.PageIndex,
                            Start = h.Start,
                            Length = h.Length,
                            Color = h.Color,
                            Snippet = h.Snippet,
                        })
                        .ToList(),
                    Bookmarks = annotationsToSave.Bookmarks
                        .Select(b => new PersonalBookmark
                        {
                            PageIndex = b.PageIndex,
                            Label = b.Label,
                            CreatedUtcTicks = b.CreatedUtcTicks,
                        })
                        .ToList(),
                };
                AnnotationStore.SetForDocument(_annotations, dialog.FileName, copy);
                if (!_suppressPersistenceOnClose)
                {
                    SaveAnnotationsWithFeedback();
                }
            }

            if (isUnsaved)
            {
                var oldTemp = session.TempFilePath;
                session.IsUnsavedMerge = false;
                session.HasUnsavedChanges = false;
                session.DisplayTitle = null;
                session.OriginalSavePath = null;
                session.PendingAnnotations = null;
                session.TempFilePath = null;
                DrainSessionHistoryTempFiles(session, scheduleDelete: true);
                if (oldTemp is not null)
                {
                    ScheduleTempFileDelete(oldTemp);
                }
                if (reopenIfActive && isActive)
                {
                    OpenDocument(dialog.FileName, forceReload: true);
                }
            }
            SyncTaskbarTitle();

            var fileName = Path.GetFileName(dialog.FileName);
            UpdateStatus(Strings.Format("SaveAsAnnotationsLocalStatus", fileName));
            if (reopenIfActive)
            {
                ShowHudStatus(Strings.Get("SaveAsAnnotationsLocalHud"), IconKind.Save);
            }
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Core.Diagnostics.AppLog.Warn($"Save As failed: {ex.Message}");
            ThemedMessageBox.Show(this, Strings.Get("SaveAsError"), Strings.Get("SaveAs"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
    }

    private bool ConfirmAndResolveUnsavedBeforeClose(IReadOnlyList<DocumentSession> sessionsToClose)
    {
        if (_suppressPersistenceOnClose)
        {
            return true;
        }
        var unsaved = sessionsToClose.Where(s => s.IsUnsaved).ToList();
        if (unsaved.Count == 0)
        {
            return true;
        }

        var firstTitle = unsaved[0].DisplayTitle ?? Path.GetFileName(unsaved[0].FilePath);
        using var dialog = new UnsavedDocumentDialog(firstTitle, unsaved.Count);
        ModalBackdrop.ShowDialog(this, dialog);
        return dialog.Choice switch
        {
            UnsavedDocumentChoice.Discard => true,
            UnsavedDocumentChoice.Save => unsaved.All(s => SaveSessionAs(s, reopenIfActive: false)),
            _ => false,
        };
    }

    private void ReloadDocument()
    {
        if (_documentPath is null || !File.Exists(_documentPath))
        {
            return;
        }
        SaveViewState();
        _pendingReloadHud = true;
        OpenDocument(_documentPath, forceReload: true);
    }

    private void CloseCurrentDocument()
    {
        CloseTab(_activeSessionIndex);
    }

    private IReadOnlyList<ContextMenuItem> BuildViewModeMenuItems()
    {
        var mode = _viewer.LayoutMode;
        return
        [
            new ContextMenuItem(Strings.Get("ViewContinuous"), () => SetViewMode(PageLayoutMode.Continuous), mode == PageLayoutMode.Continuous ? IconKind.Check : IconKind.ContinuousPage),
            new ContextMenuItem(Strings.Get("ViewSinglePage"), () => SetViewMode(PageLayoutMode.SinglePage), mode == PageLayoutMode.SinglePage ? IconKind.Check : IconKind.SinglePage),
            new ContextMenuItem(Strings.Get("ViewTwoPages"), () => SetViewMode(PageLayoutMode.TwoPage), mode == PageLayoutMode.TwoPage ? IconKind.Check : IconKind.TwoPages),
        ];
    }

    private void ShowViewModeMenu()
    {
        if (_document is null)
        {
            return;
        }
        var menu = ThemedContextMenu.Create(BuildViewModeMenuItems().ToArray());
        var anchor = _viewModeButton.PointToScreen(new Point(0, _viewModeButton.Height));
        menu.ShowClamped(anchor);
    }

    private void SetViewMode(PageLayoutMode mode)
    {
        _viewer.SetLayoutMode(mode);
        if (!_userZoomed && !_fitPageActive)
        {
            RefitWidth();
        }
        SyncScrollBar();
        UpdateCommandStates();
        UpdateStatus();
        var (label, icon) = mode switch
        {
            PageLayoutMode.SinglePage => (Strings.Get("ViewSinglePage"), IconKind.SinglePage),
            PageLayoutMode.TwoPage => (Strings.Get("ViewTwoPages"), IconKind.TwoPages),
            _ => (Strings.Get("ViewContinuous"), IconKind.ContinuousPage),
        };
        ShowHudStatus(label, icon);
    }

    private void ToggleDarkPageMode()
    {
        if (_document is null)
        {
            return;
        }
        _viewer.SetDarkPageMode(!_viewer.DarkPageMode);
        _sidePanel.SetDarkPageMode(_viewer.DarkPageMode);
        UpdateCommandStates();
        ShowHudStatus(
            _viewer.DarkPageMode ? Strings.Get("DarkPageModeOn") : Strings.Get("DarkPageModeOff"),
            IconKind.InvertColors,
            mutedIcon: !_viewer.DarkPageMode);
    }

    private void ShowDocumentProperties()
    {
        if (_document is null)
        {
            return;
        }
        var doc = _document;
        var path = _documentPath;
        _engine.GetMetadata(
            doc,
            metadata =>
            {
                if (IsDisposed)
                {
                    return;
                }
                BeginInvoke(() =>
                {
                    if (IsDisposed || doc != _document)
                    {
                        return;
                    }
                    using var dialog = new DocumentPropertiesDialog(doc, metadata, path);
                    ModalBackdrop.ShowDialog(this, dialog, closeOnBackdropClick: true);
                });
            },
            error => Core.Diagnostics.AppLog.Warn($"Metadata read failed: {error.Message}"));
    }

    internal Task<DocumentPropertiesDialog?> CreatePropertiesDialogForProbeAsync()
    {
        if (_document is null)
        {
            return Task.FromResult<DocumentPropertiesDialog?>(null);
        }
        var doc = _document;
        var path = _documentPath;
        var tcs = new TaskCompletionSource<DocumentPropertiesDialog?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _engine.GetMetadata(
            doc,
            metadata =>
            {
                if (IsDisposed || doc != _document)
                {
                    tcs.TrySetResult(null);
                    return;
                }
                BeginInvoke(() =>
                {
                    if (IsDisposed || doc != _document)
                    {
                        tcs.TrySetResult(null);
                        return;
                    }
                    tcs.TrySetResult(new DocumentPropertiesDialog(doc, metadata, path));
                });
            },
            _ => tcs.TrySetResult(null));
        return tcs.Task;
    }

    private void ShowSettingsDialog()
    {
        RestoreWindowForInteraction(settleImmediately: true);
        using var dialog = new SettingsDialog(
            _settings,
            theme =>
            {
                _settings.Theme = theme;
                Theme.Apply(theme, _settings.AccentTint, _settings.ColorIntensity);
                ApplyTheme();
                _store.Save(_settings);
            },
            tint =>
            {
                _settings.AccentTint = AccentTints.Normalize(tint);
                Theme.Apply(_settings.Theme, _settings.AccentTint, _settings.ColorIntensity);
                ApplyTheme();
                _store.Save(_settings);
            },
            lang => ApplyLanguage(lang),
            () => _store.Save(_settings),
            () => ShowAboutDialog(),
            intensity =>
            {
                Theme.Apply(_settings.Theme, _settings.AccentTint, intensity);
                ApplyTheme();
            },
            intensity =>
            {
                _settings.ColorIntensity = AccentTints.NormalizeIntensity(intensity);
                Theme.Apply(_settings.Theme, _settings.AccentTint, _settings.ColorIntensity);
                ApplyTheme();
                _store.Save(_settings);
            });
        ModalBackdrop.ShowDialog(this, dialog, closeOnBackdropClick: true);
        if (dialog.ReplayOnboardingRequested)
        {
            ShowOnboarding(isReplay: true);
        }
    }

    private void ShowAboutDialog(bool autoCheckUpdates = false)
    {
        RestoreWindowForInteraction(settleImmediately: true);
        using var dialog = new AboutDialog(autoCheckUpdates, _settings.ShowSuiteRecommendations);
        ModalBackdrop.ShowDialog(this, dialog, closeOnBackdropClick: true);
        if (dialog.OpenShortcutsRequested)
        {
            ShowKeyboardShortcutsDialog();
        }
        else if (dialog.OpenUpdateNoticeRequested && dialog.AvailableUpdateResult is { } update)
        {
            PresentAvailableUpdate(update, activate: true);
        }
    }

    private ContextMenuItem CreateKeyboardShortcutsMenuItem()
        => new(Strings.Get("ShortcutsSheetTitle"), ShowKeyboardShortcutsDialog, IconKind.Keyboard)
        {
            InputGestureText = "Ctrl+/"
        };

    private void ShowTrayPinTipFromMenu()
    {
        if (_trayController is null)
        {
            InitializeTrayController();
        }
        _trayController?.ShowTrayPinTip(automatic: false);
    }

    /// <summary>
    /// Builds the suite-standard Help submenu for the in-app More menu
    /// (SUITE-TRAY-HELP.md). Donate stays at the top level of More and is
    /// omitted here.
    /// </summary>
    internal IReadOnlyList<ContextMenuItem> BuildMoreHelpItems()
        =>
        [
            CreateKeyboardShortcutsMenuItem(),
            new ContextMenuItem(Strings.Get("TrayOnlineDocs"), () => OpenExternal(Strings.Get("DocsUrl")), IconKind.BookOpen),
            new ContextMenuItem(Strings.Get("TrayFaq"), () => OpenExternal(Strings.Get("FaqUrl")), IconKind.Help),
            new ContextMenuItem(Strings.Get("TrayChangelog"), () => OpenExternal(TrayController.ChangelogUrl), IconKind.Tag),
            new ContextMenuItem(Strings.Get("TrayReportIssue"), () => OpenExternal($"{TrayController.RepoUrl}/issues"), IconKind.Bug),
            new ContextMenuItem(Strings.Get("TrayCopyDiagnosticInfo"), () => DiagnosticInfo.CopyToClipboard(), IconKind.Copy),
            ContextMenuItem.Separator(),
            new ContextMenuItem(Strings.Get("GitHubStar"), () => _ = StarFromMenuAsync(), IconKind.Star),
            new ContextMenuItem(Strings.Get("TrayOfficialWebsite"), () => OpenExternal(TrayController.WebsiteUrl), IconKind.Gem),
            ContextMenuItem.Separator(),
            new ContextMenuItem(Strings.Get("TrayKeepVisibleInTray"), ShowTrayPinTipFromMenu, IconKind.Pin),
            ContextMenuItem.Separator(),
            new ContextMenuItem(Strings.Get("TrayCheckUpdates"), CheckForUpdatesFromTray, IconKind.Reload),
            new ContextMenuItem(Strings.Get("TrayAbout"), () => ShowAboutDialog(), IconKind.Info),
        ];

    private void ShowKeyboardShortcutsDialog()
    {
        RestoreWindowForInteraction(settleImmediately: true);
        using var dialog = new KeyboardShortcutsDialog();
        ModalBackdrop.ShowDialog(this, dialog);
    }

    private async Task StarFromMenuAsync()
    {
        var result = await GitHubStarService.StarAsync();
        if (result == GitHubStarResult.Failed && !IsDisposed)
        {
            ThemedMessageBox.Show(
                this,
                Strings.Get("GitHubStarFailed"),
                Strings.Get("AppTitle"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }
    }

    /// <summary>
    /// Builds the consolidated titlebar More menu items: Donate first,
    /// document actions with shortcut hints, the suite-standard Help submenu
    /// (SUITE-TRAY-HELP.md order), and Exit last.
    /// </summary>
    internal IReadOnlyList<ContextMenuItem> BuildMoreMenuItems()
    {
        var hasDoc = _document is not null;
        var hasAnnotations = hasDoc && (_currentAnnotations.Highlights.Count > 0 || _currentAnnotations.Bookmarks.Count > 0);
        return
        [
            new ContextMenuItem(Strings.Get("TrayDonate"), () => OpenExternal(TrayController.DonateUrl), IconKind.Heart, heartAccent: true),
            ContextMenuItem.Separator(),
            new ContextMenuItem(Strings.Get("MergeDocuments"), () => ShowMergeDialog(), IconKind.Merge, true),
            new ContextMenuItem(Strings.Get("ExtractPages"), () => ExtractActiveDocumentPages(_viewer.FirstVisiblePage), IconKind.PageExtract, hasDoc) { InputGestureText = "Ctrl+E" },
            new ContextMenuItem(Strings.Get("SaveAs"), SaveAsDocument, IconKind.Save, hasDoc) { InputGestureText = "Ctrl+S" },
            new ContextMenuItem(Strings.Get("ExportAnnotations"), ShowExportAnnotationsDialog, IconKind.Save, hasAnnotations),
            new ContextMenuItem(Strings.Get("Print"), PrintDocument, IconKind.Print, hasDoc) { InputGestureText = "Ctrl+P" },
            new ContextMenuItem(Strings.Get("DocumentProperties"), ShowDocumentProperties, IconKind.Info, hasDoc) { InputGestureText = "Ctrl+D" },
            new ContextMenuItem(Strings.Get("CloseDocument"), CloseCurrentDocument, IconKind.Close, hasDoc) { InputGestureText = "Ctrl+W" },
            ContextMenuItem.Separator(),
            new ContextMenuItem(Strings.Get("TrayHelp"), null, IconKind.Help, children: BuildMoreHelpItems()),
            ContextMenuItem.Separator(),
            ContextMenuItem.DangerItem(Strings.Get("ExitApp"), RequestExit, IconKind.Power),
        ];
    }

    /// <summary>
    /// The suite-standard titlebar More menu anchored under the titlebar button.
    /// </summary>
    private void ShowMoreMenu()
    {
        if (_activeMoreMenu is { IsDisposed: false, Visible: true } existing)
        {
            _moreMenuDismissedOnButtonTick = 0;
            existing.Close();
            return;
        }

        if (ShouldSuppressMenuReopen(Environment.TickCount64, _moreMenuDismissedOnButtonTick))
        {
            _moreMenuDismissedOnButtonTick = 0;
            return;
        }

        var menu = ThemedContextMenu.Create(BuildMoreMenuItems().ToArray());
        _activeMoreMenu = menu;
        _moreButton.IsActive = true;
        menu.Closed += (_, e) =>
        {
            if (ReferenceEquals(_activeMoreMenu, menu))
            {
                if (ShouldRecordMenuButtonDismiss(e.CloseReason, IsCursorOverControl(_moreButton)))
                {
                    _moreMenuDismissedOnButtonTick = Environment.TickCount64;
                }
                _activeMoreMenu = null;
                if (!_moreButton.IsDisposed)
                {
                    _moreButton.IsActive = false;
                }
            }
        };
        var anchor = _moreButton.PointToScreen(new Point(_moreButton.Width - menu.PreferredSize.Width, _moreButton.Height));
        menu.ShowClamped(anchor);
    }

    internal ThemedContextMenu? ActiveMoreMenuForTest => _activeMoreMenu;

    internal void ShowMoreMenuForTest() => ShowMoreMenu();

    private static void OpenExternal(string target)
    {
        try
        {
            System.Diagnostics.Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Core.Diagnostics.AppLog.Error("Opening an external link failed", ex);
        }
    }

    private void ApplyLanguage(Lang lang)
    {
        if (Strings.Current.Equals(lang))
        {
            return;
        }
        Strings.Current = lang;
        _settings.Language = lang.Code;
        _store.Save(_settings);
        if (!_suppressPersistenceOnClose)
        {
            try
            {
                PdfAssociationService.RegisterExplorerContextMenuVerbs();
            }
            catch (Exception ex) when (ex is SystemException or UnauthorizedAccessException)
            {
                Core.Diagnostics.AppLog.Warn($"Explorer merge verb update failed: {ex.Message}");
            }
        }
        RefreshLocalization();
    }

    private void RefreshLocalization()
    {
        _openButton.Text = Strings.Get("Open");
        _copyButton.Text = Strings.Get("Copy");
        _searchField.CueText = Strings.Get("SearchPlaceholder");
        _brandButton.AccessibleName = Strings.Get("AboutTitle");
        _themeButton.AccessibleName = Strings.Get("ChangeTheme");
        _minimizeButton.AccessibleName = Strings.Get("Minimize");
        _maximizeButton.AccessibleName = WindowState == FormWindowState.Maximized
            ? Strings.Get("Restore")
            : Strings.Get("Maximize");
        _closeButton.AccessibleName = Strings.Get("CloseWindow");
        _moreButton.AccessibleName = Strings.Get("MoreOptions");
        _toolbarOverflowButton.AccessibleName = Strings.Get("ToolbarOverflow");
        _prevPageButton.AccessibleName = Strings.Get("PreviousPage");
        _nextPageButton.AccessibleName = Strings.Get("NextPage");
        _searchCloseButton.AccessibleName = Strings.Get("SearchClear");
        _matchCaseButton.AccessibleName = Strings.Get("MatchCase");
        _wholeWordButton.AccessibleName = Strings.Get("WholeWord");
        _saveAsButton.AccessibleName = Strings.Get("SaveAs");
        _mergeButton.AccessibleName = Strings.Get("MergeDocuments");
        _printButton.AccessibleName = Strings.Get("Print");
        _settingsButton.AccessibleName = Strings.Get("Settings");
        _viewModeButton.AccessibleName = Strings.Get("ViewMode");
        _darkPageButton.AccessibleName = Strings.Get("DarkPageMode");
        _highlightButton.AccessibleName = Strings.Get("Highlight");
        _bookmarkButton.AccessibleName = Strings.Get("ToggleBookmark");
        _handToolButton.AccessibleName = Strings.Get("HandTool");
        _selectToolButton.AccessibleName = Strings.Get("SelectTool");
        // Icon-only controls: without these the screen reader falls back to
        // the English enum name ConfigureButton leaves behind.
        _zoomOutButton.AccessibleName = Strings.Get("ZoomOut");
        _zoomInButton.AccessibleName = Strings.Get("ZoomIn");
        _zoomSlider.AccessibleName = Strings.Get("ZoomSlider");
        _zoomEditField.AccessibleName = Strings.Get("ZoomCustom");
        _statusFitButton.AccessibleName = (_document is not null && !_showingStartTab && _fitPageActive)
            ? Strings.Get("FitPage")
            : Strings.Get("FitWidth");
        _fitWidthButton.AccessibleName = Strings.Get("FitWidth");
        _fitPageButton.AccessibleName = Strings.Get("FitPage");
        _rotateLeftButton.AccessibleName = Strings.Get("RotateLeft");
        _rotateRightButton.AccessibleName = Strings.Get("RotateRight");
        _searchButton.AccessibleName = Strings.Get("Search");
        _sidePanelButton.AccessibleName = Strings.Get("ToggleSidePanel");
        _sidePanelHandle.AccessibleName = Strings.Get(
            _sidePanelHandle.IsPanelOpen ? "ToggleSidePanel" : "ShowSidePanelTooltip");
        _searchPreviousButton.AccessibleName = Strings.Get("SearchPrevious");
        _searchNextButton.AccessibleName = Strings.Get("SearchNext");

        _welcomeView.RefreshLocalization();
        _sidePanel.Invalidate();
        // A hover preview is a translated sentence captured on hover. Dropping
        // it lets the next hover rebuild it in the new language instead of
        // leaving the old one on the status bar.
        _linkHoverPreview = null;
        _toolTip?.RefreshLocalization();
        UpdateSearchState();
        UpdateStatus();
        RescaleChrome();
        InvalidateTitleBar();
        if (_showingStartTab)
        {
            // The start tab caption and tooltip are cached in the tab strip.
            SyncTaskbarTitle();
            SyncTabStrip();
        }
        _updateNotice?.RefreshLanguage();
        RenderUpdateNotice();
        _trayController?.RefreshLabels();
    }

    private void CycleTheme()
    {
        var next = Theme.CurrentTheme switch
        {
            AppTheme.Default => AppTheme.Gray,
            AppTheme.Gray => AppTheme.Light,
            _ => AppTheme.Default,
        };
        _settings.Theme = next;
        Theme.Apply(next);
        ApplyTheme();
        _store.Save(_settings);
    }

    private void ApplyTheme()
    {
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        _titleBar.BackColor = Theme.Bg;
        _brandButton.BackColor = Theme.Bg;
        _titleLabel.BackColor = Theme.Bg;
        _titleLabel.ForeColor = Theme.Text;
        _moreButton.BackColor = Theme.Bg;
        _settingsButton.BackColor = Theme.Bg;
        _themeButton.BackColor = Theme.Bg;
        _titleBarSeparator.BackColor = Theme.Bg;
        _titleBarSeparator.Invalidate();
        _minimizeButton.BackColor = Theme.Bg;
        _maximizeButton.BackColor = Theme.Bg;
        _closeButton.BackColor = Theme.Bg;
        _toolbar.BackColor = Theme.Surface;
        _toolbarOverflowHost.BackColor = Theme.Surface;
        _toolbarOverflowHost.Invalidate();
        _toolbarOverflowButton.BackColor = Theme.Surface;
        _toolbarOverflowButton.Invalidate();
        _statusBar.BackColor = Theme.Surface;
        _contentHost.BackColor = Theme.Canvas;
        _pageLabel.BackColor = Theme.Surface;
        _pageLabel.ForeColor = Theme.TextMuted;
        _zoomCluster.BackColor = Theme.Surface;
        _statusFitButton.BackColor = Theme.Surface;
        _statusFitButton.Invalidate();
        _zoomOutButton.BackColor = Theme.Surface;
        _zoomInButton.BackColor = Theme.Surface;
        _zoomSlider.BackColor = Theme.Surface;
        _zoomSlider.Invalidate();
        _zoomOutButton.Invalidate();
        _zoomInButton.Invalidate();
        _zoomLabel.BackColor = Theme.Surface;
        UpdateZoomIndicators();
        _prevPageButton.BackColor = Theme.Surface;
        _nextPageButton.BackColor = Theme.Surface;
        _searchBar.BackColor = Theme.Surface;
        _searchField.BackColor = Theme.Canvas;
        _searchField.ForeColor = Theme.Text;
        var noSearchResults = !string.IsNullOrEmpty(_viewer.SearchTerm) && _viewer.MatchCount == 0;
        _searchResults.BackColor = noSearchResults
            ? Theme.Blend(Theme.Surface, Theme.DangerHover, 0.16)
            : Theme.SurfaceAlt;
        _searchResults.ForeColor = noSearchResults
            ? (Theme.IsDark ? Theme.Blend(Theme.DangerHover, Theme.Text, 0.42) : Theme.DangerHover)
            : Theme.TextMuted;
        _themeButton.Icon = Theme.CurrentTheme switch
        {
            AppTheme.Gray => IconKind.ThemeGray,
            AppTheme.Light => IconKind.ThemeLight,
            _ => IconKind.ThemeDefault,
        };
        _themeButton.AccessibleName = Strings.Get("ChangeTheme");
        UpdateHighlightIndicator();
        _sidePanel.BackColor = Theme.Surface;
        _sidePanel.Invalidate(true);
        _sidePanelHandle.Invalidate();
        _welcomeView.ApplyTheme();
        _searchBoxHost.BackColor = Theme.Surface;
        _searchBoxHost.Invalidate();
        _matchCaseButton.BackColor = Theme.Surface;
        _matchCaseButton.Invalidate();
        _wholeWordButton.BackColor = Theme.Surface;
        _wholeWordButton.Invalidate();
        _searchPreviousButton.BackColor = Theme.Surface;
        _searchPreviousButton.Invalidate();
        _searchNextButton.BackColor = Theme.Surface;
        _searchNextButton.Invalidate();
        _searchCloseButton.BackColor = Theme.Surface;
        _searchCloseButton.Invalidate();
        LayoutSearchPill();
        _prevPageButton.Invalidate();
        _nextPageButton.Invalidate();
        _pageJumpHost.RefreshTheme();
        _zoomEditHost.RefreshTheme();
        _zoomBanner.ApplyTheme();
        _handToolButton.Invalidate();
        _selectToolButton.Invalidate();
        _viewModeButton.Invalidate();
        _darkPageButton.Invalidate();
        _saveAsButton.Invalidate();
        _printButton.Invalidate();
        _tabStrip.BackColor = Theme.Bg;
        _tabStrip.Invalidate();
        _brandButton.Invalidate();
        _moreButton.Invalidate();
        _settingsButton.Invalidate();
        _themeButton.Invalidate();
        _minimizeButton.Invalidate();
        _maximizeButton.Invalidate();
        _closeButton.Invalidate();

        foreach (Control control in _toolbar.Controls)
        {
            if (control is FlowLayoutPanel flow)
            {
                flow.BackColor = Theme.Surface;
                foreach (Control child in flow.Controls)
                {
                    if (child is Panel separator)
                    {
                        separator.BackColor = Theme.Border;
                    }
                    else
                    {
                        child.BackColor = Theme.Surface;
                    }
                    child.Invalidate();
                }
            }
        }

        _viewer.Invalidate();
        _scrollBar.BackColor = Theme.Canvas;
        _hScrollBar.BackColor = Theme.Canvas;
        _scrollBar.Invalidate();
        _hScrollBar.Invalidate();
        _titleBar.Invalidate();
        _toolbar.Invalidate();
        _statusBar.Invalidate();
        _searchBar.Invalidate();
        Invalidate();
    }

    // --- Status -------------------------------------------------------------

    // The page label's width follows its content: a link preview needs the most
    // room, the welcome hint a little, and the page counter the least. One
    // helper keeps UpdateStatus and RescaleChrome from disagreeing about which
    // state wins after a language change or a hover ends mid-rescale.
    private const int PageLabelCounterWidth = 135;
    private const int PageLabelHintWidth = 210;
    private const int PageLabelPreviewWidth = 260;

    private int ComputePageLabelWidth()
    {
        var logical = _linkHoverPreview is not null
            ? PageLabelPreviewWidth
            : _document is null || _showingStartTab
                ? PageLabelHintWidth
                : PageLabelCounterWidth;
        return (int)Math.Round(logical * (DeviceDpi / 96f));
    }

    private void UpdateStatus(string? overrideText = null)
    {
        if (overrideText is not null)
        {
            _pageLabel.Text = overrideText;
            return;
        }

        if (_document is null || _showingStartTab)
        {
            _pageLabel.Text = _showingStartTab ? Strings.Get("NewTabTitle") : Strings.Get("NoDocument");
            _pageLabel.Cursor = Cursors.Default;
            _pageLabel.Width = ComputePageLabelWidth();
            _zoomLabel.Text = string.Empty;
            _zoomLabel.Cursor = Cursors.Hand;
            _zoomSlider.SetZoom(1f);
            _zoomSlider.Enabled = false;
            _prevPageButton.Enabled = false;
            _nextPageButton.Enabled = false;
            InvalidateTitleBar();
            return;
        }

        var page = Math.Min(_viewer.FirstVisiblePage + 1, _document.PageCount);
        _pageLabel.Text = _linkHoverPreview ?? Strings.Format("PageOf", page, _document.PageCount);
        _pageLabel.Cursor = Cursors.Hand;
        _zoomLabel.Text = Strings.Format("ZoomPercent", (int)Math.Round(_viewer.Zoom * 100));
        _zoomLabel.Cursor = Cursors.Hand;
        _zoomSlider.SetZoom(_viewer.Zoom);
        _zoomSlider.Enabled = true;
        _prevPageButton.Enabled = page > 1;
        _nextPageButton.Enabled = page < _document.PageCount;
        _pageLabel.Width = ComputePageLabelWidth();
        InvalidateTitleBar();
    }

    private void UpdateCommandStates()
    {
        var hasDocument = _document is not null && !_showingStartTab;
        _zoomInButton.Enabled = hasDocument;
        _zoomOutButton.Enabled = hasDocument;
        _zoomSlider.Enabled = hasDocument;
        _fitWidthButton.Enabled = hasDocument;
        _fitPageButton.Enabled = hasDocument;
        _viewModeButton.Enabled = hasDocument;
        _viewModeButton.Icon = _viewer.LayoutMode switch
        {
            PageLayoutMode.SinglePage => IconKind.SinglePage,
            PageLayoutMode.TwoPage => IconKind.TwoPages,
            _ => IconKind.ContinuousPage,
        };
        _darkPageButton.Enabled = hasDocument;
        _darkPageButton.IsActive = hasDocument && _viewer.DarkPageMode;
        _rotateLeftButton.Enabled = hasDocument;
        _rotateRightButton.Enabled = hasDocument;
        _handToolButton.Enabled = hasDocument;
        _handToolButton.IsActive = hasDocument && _viewer.ActiveTool == ViewerTool.Pan;
        _selectToolButton.Enabled = hasDocument;
        _selectToolButton.IsActive = hasDocument && _viewer.ActiveTool == ViewerTool.Select;
        _copyButton.Enabled = hasDocument && _viewer.HasSelection;
        _highlightButton.Enabled = hasDocument;
        _bookmarkButton.Enabled = hasDocument;
        UpdateBookmarkButtonState();
        _searchButton.Enabled = hasDocument;
        _saveAsButton.Enabled = hasDocument;
        _printButton.Enabled = hasDocument;
        _sidePanelButton.Enabled = hasDocument;
        if (!hasDocument)
        {
            _prevPageButton.Enabled = false;
            _nextPageButton.Enabled = false;
        }
        if (!hasDocument && _sidePanel.Visible)
        {
            _sidePanel.Visible = false;
        }
        _sidePanelButton.IsActive = hasDocument && _sidePanel.Visible;
        _sidePanelHandle.Visible = hasDocument;
        _sidePanelHandle.IsPanelOpen = hasDocument && _sidePanel.Visible;
        _sidePanelHandle.AccessibleName = Strings.Get(
            hasDocument && _sidePanel.Visible ? "ToggleSidePanel" : "ShowSidePanelTooltip");
        if (hasDocument)
        {
            PositionSidePanelHandle();
        }
        if (!hasDocument && _searchBar.Visible)
        {
            CloseSearch();
        }
        _searchButton.IsActive = hasDocument && _searchBar.Visible;
        UpdateZoomIndicators();
        UpdateTrayTooltip();
    }

    // --- Persistence --------------------------------------------------------

    private void RememberRecent(string path)
    {
        if (_activeSessionIndex >= 0 && _activeSessionIndex < _sessions.Count && _sessions[_activeSessionIndex].IsUnsaved)
        {
            return;
        }
        path = NormalizePath(path);
        _settings.RecentFiles.RemoveAll(p => string.Equals(NormalizePath(p), path, StringComparison.OrdinalIgnoreCase));
        _settings.RecentFiles.Insert(0, path);
        if (_settings.RecentFiles.Count > AppSettings.MaxRecentFiles)
        {
            _settings.RecentFiles.RemoveRange(AppSettings.MaxRecentFiles, _settings.RecentFiles.Count - AppSettings.MaxRecentFiles);
        }
        _store.Save(_settings);
    }

    private void SaveViewState()
    {
        if (_documentPath is null || !_settings.RememberPagePosition)
        {
            return;
        }
        if (_activeSessionIndex >= 0 && _activeSessionIndex < _sessions.Count && _sessions[_activeSessionIndex].IsUnsaved)
        {
            return;
        }
        _settings.ViewStates[NormalizePath(_documentPath)] = new DocumentViewState
        {
            Page = _viewer.FirstVisiblePage,
            Zoom = _viewer.Zoom,
            Rotation = _viewer.Rotation,
            SidePanelOpen = _sidePanel.Visible,
            SidePanelTab = _sidePanel.Mode,
        };
        _store.Save(_settings);
    }

    // --- Window chrome ------------------------------------------------------

    private const int WmNcLeftButtonDown = 0x00A1;
    private const int WmGetMinMaxInfo = 0x0024;
    private const int WmEnterSizeMove = 0x0231;
    private const int WmExitSizeMove = 0x0232;
    private const int HtCaption = 2;
    private int _moveLoopEntries;
    private int _moveLoopExits;

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessage(IntPtr hWnd, int message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr hWnd, int message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool SetCursorPos(int x, int y);

    [DllImport("user32.dll")]
    private static extern void mouse_event(uint flags, int dx, int dy, uint data, UIntPtr extraInfo);

    private const uint MouseEventLeftDown = 0x0002;
    private const uint MouseEventLeftUp = 0x0004;

    /// <summary>
    /// Hands the drag to Windows. Moving the form from a MouseMove handler does
    /// not work here: the label covering the title strip receives the mouse and
    /// the form never sees the movement. The native path also brings Snap and
    /// drag-to-the-top maximize for free.
    /// </summary>
    private void TitleBarMouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left)
        {
            return;
        }

        var now = Environment.TickCount64;
        var isDoubleClick = now - _titleLastClickTick <= SystemInformation.DoubleClickTime
            && Math.Abs(e.X - _titleLastClickPoint.X) <= SystemInformation.DoubleClickSize.Width
            && Math.Abs(e.Y - _titleLastClickPoint.Y) <= SystemInformation.DoubleClickSize.Height;
        _titleLastClickTick = now;
        _titleLastClickPoint = e.Location;
        if (isDoubleClick)
        {
            // Each press starts a native caption drag, so Windows never hands
            // back a non-client double click to toggle on. The second press of
            // the cycle maximizes/restores here instead of dragging again.
            _titleLastClickTick = 0;
            ToggleMaximize();
            return;
        }

        ReleaseCapture();
        SendMessage(Handle, WmNcLeftButtonDown, HtCaption, IntPtr.Zero);
    }

    /// <summary>
    /// The wheel follows the focus in WinForms, and after using a toolbar button
    /// the focus sits on that button, not on the page. A reader should scroll
    /// from anywhere in the window, so the window forwards whatever the viewer
    /// did not already handle.
    /// </summary>
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (e is HandledMouseEventArgs { Handled: true } || _document is null)
        {
            return;
        }
        _viewer.ScrollByWheel(e.Delta);
    }

    private void ToggleMaximize()
    {
        var targetMaximized = WindowState != FormWindowState.Maximized;
        var desiredPadding = targetMaximized ? Padding.Empty : new Padding(1);
        if (Padding != desiredPadding)
        {
            Padding = desiredPadding;
        }
        WindowState = targetMaximized
            ? FormWindowState.Maximized
            : FormWindowState.Normal;
    }

    /// <summary>
    /// Keeps the Windows taskbar title aligned with the suite convention:
    /// <c>CyberPDF</c> with no context, otherwise <c>CyberPDF · &lt;context&gt;</c>
    /// with a trailing <c>*</c> only when the active document has unsaved changes.
    /// </summary>
    private void SyncTaskbarTitle()
    {
        if (_showingStartTab)
        {
            Text = TaskbarTitleFormatter.Format(Strings.Get("NewTabTitle"));
            return;
        }
        if (_activeSessionIndex >= 0 && _activeSessionIndex < _sessions.Count)
        {
            var session = _sessions[_activeSessionIndex];
            Text = TaskbarTitleFormatter.Format(
                session.DisplayTitle ?? Path.GetFileName(session.FilePath),
                session.IsUnsaved);
            return;
        }
        Text = TaskbarTitleFormatter.Format(null);
    }

    /// <summary>
    /// Updates the window title strip. The document name replaces the app name
    /// once a file is open, so the strip always answers "what am I reading".
    /// </summary>
    private void InvalidateTitleBar()
    {
        if (_showingStartTab)
        {
            _titleLabel.ForeColor = Theme.Text;
            _titleLabel.Text = Strings.Get("NewTabTitle");
            PositionTitleLabel();
            return;
        }
        if (_documentPath is null)
        {
            _titleLabel.ForeColor = Theme.TextMuted;
            _titleLabel.Text = Strings.Get("AppSubtitle");
            PositionTitleLabel();
            return;
        }
        _titleLabel.ForeColor = Theme.Text;
        var activeDisplay = _activeSessionIndex >= 0 && _activeSessionIndex < _sessions.Count
            ? (_sessions[_activeSessionIndex].DisplayTitle ?? Path.GetFileName(_documentPath))
            : Path.GetFileName(_documentPath);
        _titleLabel.Text = activeDisplay;
        PositionTitleLabel();
    }

    private void PositionTitleLabel()
    {
        if (_titleBar.Width <= 0)
        {
            return;
        }

        var scale = DeviceDpi / 96f;
        var margin = (int)Math.Round(10 * scale);
        var minLeft = _brandButton.Right + margin;
        var maxRight = _themeButton.Left - margin;
        var available = Math.Max(40, maxRight - minLeft);
        var symmetricHalf = Math.Max(20, Math.Min(_titleBar.Width / 2 - minLeft, maxRight - _titleBar.Width / 2));

        if (symmetricHalf * 2 >= Math.Min(available, (int)Math.Round(260 * scale)))
        {
            var width = symmetricHalf * 2;
            _titleLabel.Bounds = new Rectangle((_titleBar.Width - width) / 2, 0, width, _titleBar.Height);
        }
        else
        {
            _titleLabel.Bounds = new Rectangle(minLeft, 0, available, _titleBar.Height);
        }
    }

    // --- Drag and drop, shortcuts, lifetime ---------------------------------

    private void ViewerDragEnter(object? sender, DragEventArgs e)
    {
        if (e.Data?.GetDataPresent(DataFormats.FileDrop) == true)
        {
            var files = (string[]?)e.Data.GetData(DataFormats.FileDrop);
            var hasPdf = files?.Any(f => f.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) == true;
            e.Effect = hasPdf ? DragDropEffects.Copy : DragDropEffects.None;
            // With no tabs the strip is hidden; reveal it as the landing zone
            // so the drop position is visible before the file is released.
            if (hasPdf && _sessions.Count == 0 && !_showingStartTab)
            {
                _tabStrip.ShowFileDropPreview();
            }
        }
    }

    private void ViewerDragDrop(object? sender, DragEventArgs e)
    {
        if (e.Data?.GetDataPresent(DataFormats.FileDrop) != true)
        {
            return;
        }
        var files = (string[]?)e.Data.GetData(DataFormats.FileDrop);
        var pdf = files?.FirstOrDefault(f => f.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase));
        if (pdf is not null)
        {
            OpenDocument(pdf);
        }
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (ActiveControl is TextBoxBase && TextFieldContextMenu.IsTextEditingKey(e.KeyCode, e.Control))
        {
            return;
        }

        switch (e.KeyCode)
        {
            case Keys.O when e.Control:
                OpenFile();
                e.Handled = true;
                break;
            case Keys.Oemplus or Keys.Add when e.Control:
                ChangeZoom(1.25f);
                e.Handled = true;
                break;
            case Keys.OemMinus or Keys.Subtract when e.Control:
                ChangeZoom(1 / 1.25f);
                e.Handled = true;
                break;
            case Keys.D0 when e.Control:
                ApplyZoom(1f);
                e.Handled = true;
                break;
            case Keys.R when e.Control:
                Rotate(90);
                e.Handled = true;
                break;
            case Keys.R when e.Alt:
                Rotate(-90);
                e.Handled = true;
                break;
            case Keys.W when e.Alt:
                FitWidth();
                e.Handled = true;
                break;
            case Keys.P when e.Alt:
                FitPage();
                e.Handled = true;
                break;
            case Keys.T when e.Alt:
                CycleTheme();
                e.Handled = true;
                break;
            case Keys.C when e.Control:
                CopySelection();
                e.Handled = true;
                break;
            case Keys.A when e.Control:
                _viewer.SelectAllOnCurrentPage();
                e.Handled = true;
                break;
            case Keys.F when e.Control:
                OpenSearch();
                e.Handled = true;
                break;
            case Keys.G when e.Control:
                BeginPageJump();
                e.Handled = true;
                break;
            case Keys.P when e.Control:
                PrintDocument();
                e.Handled = true;
                break;
            case Keys.S when e.Control:
                SaveAsDocument();
                e.Handled = true;
                break;
            case Keys.E when e.Control:
                ExtractActiveDocumentPages(_viewer.FirstVisiblePage);
                e.Handled = true;
                e.SuppressKeyPress = true;
                break;
            case Keys.D when e.Control:
                ShowDocumentProperties();
                e.Handled = true;
                break;
            case Keys.F5:
                ReloadDocument();
                e.Handled = true;
                break;
            case Keys.H when e.Alt:
                SetActiveTool(ViewerTool.Pan);
                e.Handled = true;
                break;
            case Keys.S when e.Alt:
                SetActiveTool(ViewerTool.Select);
                e.Handled = true;
                break;
            case Keys.N when e.Alt:
                ToggleDarkPageMode();
                e.Handled = true;
                break;
            case Keys.L when e.Alt:
                AddHighlight(_settings.HighlightColor);
                e.Handled = true;
                break;
            case Keys.M when e.Alt:
                ShowMoreMenu();
                e.Handled = true;
                break;
            case Keys.Oemcomma when e.Control:
                ShowSettingsDialog();
                e.Handled = true;
                break;
            case Keys.OemQuestion or Keys.Divide when e.Control:
                ShowKeyboardShortcutsDialog();
                e.Handled = true;
                break;
            case Keys.F1:
                ShowAboutDialog();
                e.Handled = true;
                break;
            case Keys.B when e.Control:
                ToggleCurrentPageBookmark();
                e.Handled = true;
                break;
            case Keys.F4:
                ToggleSidePanel();
                e.Handled = true;
                break;
            case Keys.F3 when e.Shift:
                _viewer.GoToPreviousMatch();
                e.Handled = true;
                break;
            case Keys.F3:
                _viewer.GoToNextMatch();
                e.Handled = true;
                break;
            case Keys.Z when e.Control && e.Shift:
                RedoPageEdit();
                e.Handled = true;
                break;
            case Keys.Z when e.Control:
                UndoPageEdit();
                e.Handled = true;
                break;
            case Keys.Y when e.Control:
                RedoPageEdit();
                e.Handled = true;
                break;
            case Keys.T when e.Control && e.Shift:
                ReopenClosedTab();
                e.Handled = true;
                break;
            case Keys.T when e.Control:
                OpenStartTab();
                e.Handled = true;
                break;
            case Keys.W when e.Control:
                if (_showingStartTab)
                {
                    CloseStartTab();
                }
                else if (_sessions.Count > 0)
                {
                    CloseTab(_activeSessionIndex);
                }
                else
                {
                    Close();
                }
                e.Handled = true;
                break;
            case Keys.Escape when WindowState == FormWindowState.Maximized:
                if (Padding != new Padding(1))
                {
                    Padding = new Padding(1);
                }
                WindowState = FormWindowState.Normal;
                e.Handled = true;
                break;
            case Keys.F11:
                ToggleMaximize();
                e.Handled = true;
                break;
        }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.Tab) || keyData == (Keys.Control | Keys.Shift | Keys.Tab))
        {
            CycleSessionTab(keyData.HasFlag(Keys.Shift) ? -1 : 1);
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void CycleSessionTab(int direction)
    {
        var total = _sessions.Count + (_showingStartTab ? 1 : 0);
        if (total <= 1)
        {
            return;
        }
        var current = _showingStartTab ? _sessions.Count : _activeSessionIndex;
        var next = (current + direction + total) % total;
        if (next < _sessions.Count)
        {
            ActivateSession(next);
        }
        else
        {
            OpenStartTab();
        }
    }

    private bool _userZoomed;
    private Rectangle _lastNormalBounds;
    private bool _windowLoaded;
    private bool _applyingStoredBounds;
    private readonly System.Windows.Forms.Timer _boundsSaveTimer = new() { Interval = 400 };

    protected override void OnMove(EventArgs e)
    {
        base.OnMove(e);
        TrackWindowBoundsChange();
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        RescaleChrome();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (WindowState == FormWindowState.Minimized || ClientSize.Width <= 0 || ClientSize.Height <= 0)
        {
            _zoomBanner.DismissImmediate();
            return;
        }
        if (_maximizeButton.Icon != IconKind.None)
        {
            _maximizeButton.Icon = WindowState == FormWindowState.Maximized ? IconKind.Restore : IconKind.Maximize;
        }
        var desiredPadding = WindowState == FormWindowState.Maximized ? Padding.Empty : new Padding(1);
        if (Padding != desiredPadding)
        {
            Padding = desiredPadding;
        }
        // Keep the page fitted to the window while the user has not chosen a zoom
        // level explicitly, which is what every reader does on resize.
        if (!_userZoomed && !_fitPageActive && _document is not null)
        {
            FitWidthOnOpen();
            SyncScrollBar();
            UpdateStatus();
        }
        TrackWindowBoundsChange();
        PositionZoomBanner();
        Invalidate();
    }

    private void TrackWindowBoundsChange()
    {
        if (!_windowLoaded || _applyingStoredBounds || _suppressPersistenceOnClose || !Visible)
        {
            return;
        }
        if (WindowState == FormWindowState.Normal && Bounds.Width >= 560 && Bounds.Height >= 420)
        {
            _lastNormalBounds = Bounds;
        }
        _boundsSaveTimer.Stop();
        _boundsSaveTimer.Start();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (WindowState != FormWindowState.Maximized && ClientSize.Width > 1 && ClientSize.Height > 1)
        {
            using var border = new Pen(Theme.Border);
            e.Graphics.DrawRectangle(border, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
        }
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);

        if (_trayController is null && (!_suppressPersistenceOnClose || TrayMenuProbeRequested))
        {
            InitializeTrayController();
        }

        if (_resizeFilter is null)
        {
            _resizeFilter = new ResizeBorderFilter(this);
            Application.AddMessageFilter(_resizeFilter);
        }

        if (TryGetValidStoredBounds(out var storedBounds))
        {
            _applyingStoredBounds = true;
            try
            {
                Bounds = storedBounds;
                // Moving across mixed-DPI monitors triggers WM_DPICHANGED auto-scaling;
                // re-assert the stored device-pixel bounds so size never inflates.
                if (Bounds != storedBounds)
                {
                    Bounds = storedBounds;
                }
                RescaleChrome();
                _lastNormalBounds = storedBounds;
                if (_settings.WindowMaximized)
                {
                    Padding = Padding.Empty;
                    _restoreStateBeforeMinimize = FormWindowState.Maximized;
                    WindowState = FormWindowState.Maximized;
                }
            }
            finally
            {
                _applyingStoredBounds = false;
            }
            _windowLoaded = true;
            return;
        }

        RescaleChrome();

        // WinForms has already applied DPI scaling here, so this is the one place
        // where setting a size in device pixels sticks. The design size is capped
        // to the monitor's working area: a 1100x820 layout at 150% would
        // otherwise open taller than a 1080p screen.
        var area = Screen.FromControl(this).WorkingArea;
        var targetWidth = (int)Math.Round(1100 * DeviceDpi / 96f);
        var targetHeight = (int)Math.Round(820 * DeviceDpi / 96f);
        var width = Math.Min(targetWidth, Math.Max(560, area.Width - 40));
        var height = Math.Min(targetHeight, Math.Max(420, area.Height - 40));

        Bounds = new Rectangle(
            area.X + (area.Width - width) / 2,
            area.Y + (area.Height - height) / 2,
            width,
            height);
        _lastNormalBounds = Bounds;
        _windowLoaded = true;
    }

    internal static bool TryResolveStoredBounds(
        int? x,
        int? y,
        int? width,
        int? height,
        IReadOnlyList<Rectangle> workingAreas,
        out Rectangle resolved)
    {
        resolved = Rectangle.Empty;
        if (x is not int left
            || y is not int top
            || width is not int w
            || height is not int h)
        {
            return false;
        }
        if (w < 560 || h < 420 || w > 7680 || h > 4320 || workingAreas.Count == 0)
        {
            return false;
        }

        var candidate = new Rectangle(left, top, w, h);
        Rectangle? bestArea = null;
        long bestOverlap = 0;
        foreach (var area in workingAreas)
        {
            var overlap = Rectangle.Intersect(candidate, area);
            var overlapArea = (long)overlap.Width * overlap.Height;
            if (overlapArea > bestOverlap)
            {
                bestOverlap = overlapArea;
                bestArea = area;
            }
        }
        if (bestArea is not { } targetArea)
        {
            return false;
        }

        var clampedW = Math.Clamp(w, 560, Math.Max(560, targetArea.Width));
        var clampedH = Math.Clamp(h, 420, Math.Max(420, targetArea.Height));
        var clampedX = Math.Clamp(left, targetArea.Left, Math.Max(targetArea.Left, targetArea.Right - clampedW));
        var clampedY = Math.Clamp(top, targetArea.Top, Math.Max(targetArea.Top, targetArea.Bottom - clampedH));
        resolved = new Rectangle(clampedX, clampedY, clampedW, clampedH);
        return true;
    }

    internal static (bool Maximized, Rectangle? Bounds) ComputeWindowPersistence(
        FormWindowState currentState,
        Rectangle currentBounds,
        Rectangle lastNormalBounds,
        Rectangle restoreBounds,
        FormWindowState trackedBeforeMinimize,
        bool placementRestoreToMaximized)
    {
        var maximized = currentState == FormWindowState.Maximized
            || (currentState == FormWindowState.Minimized
                && ResolveRestoreWindowState(trackedBeforeMinimize, placementRestoreToMaximized) == FormWindowState.Maximized);

        static bool IsValidBounds(Rectangle r) =>
            r.Width is >= 560 and <= 7680 && r.Height is >= 420 and <= 4320;

        Rectangle? bounds = currentState == FormWindowState.Normal && IsValidBounds(currentBounds)
            ? currentBounds
            : IsValidBounds(lastNormalBounds)
                ? lastNormalBounds
                : IsValidBounds(restoreBounds)
                    ? restoreBounds
                    : null;

        return (maximized, bounds);
    }

    private bool TryGetValidStoredBounds(out Rectangle bounds)
    {
        var areas = Screen.AllScreens.Select(s => s.WorkingArea).ToArray();
        return TryResolveStoredBounds(
            _settings.WindowX,
            _settings.WindowY,
            _settings.WindowWidth,
            _settings.WindowHeight,
            areas,
            out bounds);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        ScheduleDiagnosticsDump();
        ScheduleStartupUpdateCheck();
        if (_pendingAnnotationLoadWarning is not null)
        {
            BeginInvoke(() =>
            {
                if (!IsDisposed)
                {
                    ShowPendingAnnotationLoadWarning();
                }
            });
        }
    }

    /// <summary>
    /// Sizes the toolbar and the scrollbar for the monitor's effective DPI.
    /// Runs in OnLoad because sizes computed in the constructor are measured
    /// before WinForms applies scaling, which clips localized captions.
    /// </summary>
    private void RescaleChrome()
    {
        var scale = DeviceDpi / 96f;
        _scrollBar.Width = Math.Max(8, (int)Math.Round(10 * scale));
        _hScrollBar.Height = Math.Max(8, (int)Math.Round(10 * scale));
        _titleBar.Height = (int)Math.Round(TitleBarHeight * scale);
        _brandButton.Width = (int)Math.Round(116 * scale);
        PositionTitleLabel();
        _tabStrip.Height = (int)Math.Round(32 * scale);
        _toolbar.Height = (int)Math.Round(ToolbarHeight * scale);
        _statusBar.Height = (int)Math.Round(StatusBarHeight * scale);
        _prevPageButton.Width = (int)Math.Round(28 * scale);
        _nextPageButton.Width = (int)Math.Round(28 * scale);
        LayoutZoomCluster(scale);
        LayoutSearchPill();
        _pageJumpHost.ScaleFactor = scale;
        _zoomBanner.ScaleFactor = scale;
        PositionZoomBanner();
        _sidePanelHandle.ApplyScale(scale);
        PositionSidePanelHandle();
        _pageLabel.Width = ComputePageLabelWidth();

        var titleHeight = (int)Math.Round(TitleBarHeight * scale);
        foreach (var utilityButton in new[] { _themeButton, _settingsButton, _moreButton })
        {
            utilityButton.Size = new Size((int)Math.Round(38 * scale), titleHeight);
        }
        _titleBarSeparator.Size = new Size((int)Math.Round(13 * scale), titleHeight);
        foreach (var windowButton in new[] { _minimizeButton, _maximizeButton, _closeButton })
        {
            windowButton.Size = new Size((int)Math.Round(46 * scale), titleHeight);
        }
        _maximizeButton.Icon = WindowState == FormWindowState.Maximized ? IconKind.Restore : IconKind.Maximize;

        foreach (Control control in _toolbar.Controls)
        {
            if (control is not FlowLayoutPanel flow)
            {
                continue;
            }
            flow.Padding = new Padding((int)(8 * scale), (int)(6 * scale), (int)(8 * scale), (int)(5 * scale));
            foreach (Control child in flow.Controls)
            {
                if (child is ToolButton button)
                {
                    button.Size = string.IsNullOrEmpty(button.Text)
                        ? new Size((int)Math.Round(34 * scale), (int)Math.Round(32 * scale))
                        : button.MeasurePreferredSize(scale);
                }
                else if (child is Panel separator)
                {
                    separator.Size = new Size(1, (int)Math.Round(22 * scale));
                    separator.Margin = new Padding((int)(6 * scale), (int)(3 * scale), (int)(6 * scale), (int)(3 * scale));
                }
            }
        }
        UpdateToolbarOverflowLayout();
    }

    private const int WsClipChildren = 0x02000000;

    private bool _silentPresentation;
    private bool _presentationCloaked;
    private bool _endPresentationPosted;
    private FormWindowState _lastWindowState = FormWindowState.Normal;
    private FormWindowState _restoreStateBeforeMinimize = FormWindowState.Normal;

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowPos
    {
        public IntPtr Hwnd;
        public IntPtr HwndInsertAfter;
        public int X;
        public int Y;
        public int Cx;
        public int Cy;
        public uint Flags;
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.Style |= WsClipChildren;
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        _silentPresentation = false;
        _presentationCloaked = false;
        _endPresentationPosted = false;
    }

    /// <summary>
    /// Receives the inter-process handoff used by the single-instance rule: a
    /// second launch sends WM_COPYDATA with the document to open.
    /// </summary>
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == SingleInstance.WmCopyData && _singleInstance?.TryHandleCopyData(ref m) == true)
        {
            // A nonzero result tells the sending process the payload was really
            // received by a listener, not just delivered to any WinForms window.
            m.Result = (IntPtr)1;
            Activate();
            return;
        }
        if (m.Msg == WmGetMinMaxInfo)
        {
            // A borderless form maximizes over the whole monitor unless the
            // MAXINFO is rewritten to the monitor's working area, which is how
            // the taskbar stays visible when the window is maximized.
            base.WndProc(ref m);
            AdjustMaximizedBounds(m.LParam);
            return;
        }
        if (m.Msg == WmSysCommand)
        {
            var command = m.WParam.ToInt64() & 0xFFF0;
            if (command == ScRestore
                && (WindowState == FormWindowState.Minimized || _lastWindowState == FormWindowState.Minimized))
            {
                BeginSilentPresentation();
            }
            else if (command is ScMaximize or ScRestore
                && WindowState != FormWindowState.Minimized
                && _lastWindowState != FormWindowState.Minimized)
            {
                var desiredPadding = command == ScMaximize ? Padding.Empty : new Padding(1);
                if (Padding != desiredPadding)
                {
                    Padding = desiredPadding;
                }
            }
        }
        else if (m.Msg == WmShowWindow
            && m.WParam != IntPtr.Zero
            && (WindowState == FormWindowState.Minimized || _lastWindowState == FormWindowState.Minimized))
        {
            BeginSilentPresentation();
        }
        else if (m.Msg == WmWindowPosChanging && IsHandleCreated)
        {
            var pos = Marshal.PtrToStructure<WindowPos>(m.LParam);
            if ((pos.Flags & SwpShowWindow) != 0
                && (WindowState == FormWindowState.Minimized || _lastWindowState == FormWindowState.Minimized))
            {
                BeginSilentPresentation();
            }
        }
        else if (m.Msg == WmEraseBkgnd && IsHandleCreated)
        {
            // MainWindow paints via UserPaint/AllPaintingInWmPaint; suppressing
            // native background erases avoids flash frames on resize and restore.
            m.Result = (IntPtr)1;
            return;
        }
        else if (m.Msg == WmEnterSizeMove)
        {
            _moveLoopEntries++;
        }
        else if (m.Msg == WmExitSizeMove)
        {
            _moveLoopExits++;
        }
        else if (m.Msg == WmSize && (long)m.WParam == SizeMinimized)
        {
            if (_lastWindowState is FormWindowState.Maximized or FormWindowState.Normal)
            {
                _restoreStateBeforeMinimize = _lastWindowState;
            }
            _lastWindowState = FormWindowState.Minimized;
            if (_presentationCloaked && IsHandleCreated && !IsDisposed)
            {
                DwmWindow.TrySetCloaked(Handle, false);
                DwmWindow.TrySetTransitionsForcedDisabled(Handle, disabled: false);
            }
            _presentationCloaked = false;
            _silentPresentation = false;
            _endPresentationPosted = false;
        }
        else if (m.Msg == WmSize && _lastWindowState == FormWindowState.Minimized
            && (long)m.WParam is SizeRestored or SizeMaximized)
        {
            BeginSilentPresentation();
        }

        base.WndProc(ref m);

        if ((m.Msg == WmWindowPosChanged || m.Msg == WmSize)
            && _silentPresentation
            && WindowState != FormWindowState.Minimized)
        {
            ScheduleEndSilentPresentation();
        }
        if (m.Msg == WmSize && (long)m.WParam is SizeRestored or SizeMaximized)
        {
            _lastWindowState = WindowState;
            _restoreStateBeforeMinimize = (long)m.WParam == SizeMaximized
                ? FormWindowState.Maximized
                : FormWindowState.Normal;
        }
    }

    private const int WmSysCommand = 0x0112;
    private const long ScRestore = 0xF120;
    private const long ScMaximize = 0xF030;
    private const int WmEraseBkgnd = 0x0014;
    private const int WmShowWindow = 0x0018;
    private const int WmWindowPosChanging = 0x0046;
    private const int WmWindowPosChanged = 0x0047;
    private const int WmSize = 0x0005;
    private const uint SwpShowWindow = 0x0040;
    private const long SizeMinimized = 1;
    private const long SizeRestored = 0;
    private const long SizeMaximized = 2;

    /// <summary>
    /// Cloaks the HWND temporarily during a minimized-to-visible restore so
    /// layout and every child repaint finish off-screen before DWM reveals one
    /// finished frame, without toggling WS_EX_COMPOSITED on the resizable window.
    /// </summary>
    private void BeginSilentPresentation()
    {
        if (_silentPresentation || !IsHandleCreated || IsDisposed)
        {
            return;
        }
        _silentPresentation = true;
        DwmWindow.TrySetTransitionsForcedDisabled(Handle, disabled: true);
        _presentationCloaked = DwmWindow.TrySetCloaked(Handle, true);
    }

    private void ScheduleEndSilentPresentation()
    {
        if (!_silentPresentation || _endPresentationPosted || !IsHandleCreated || IsDisposed)
        {
            return;
        }
        _endPresentationPosted = true;
        BeginInvoke(new Action(EndSilentPresentation));
    }

    private void EndSilentPresentation()
    {
        if (!_silentPresentation)
        {
            return;
        }

        try
        {
            if (IsHandleCreated && !IsDisposed && WindowState != FormWindowState.Minimized)
            {
                PerformLayout();
                Invalidate(true);
                Update();
                DwmWindow.Flush();
            }
        }
        finally
        {
            if (IsHandleCreated && !IsDisposed)
            {
                if (_presentationCloaked)
                {
                    DwmWindow.TrySetCloaked(Handle, false);
                }
                DwmWindow.TrySetTransitionsForcedDisabled(Handle, disabled: false);
            }
            _presentationCloaked = false;
            _silentPresentation = false;
            _endPresentationPosted = false;
        }
    }

    private void AdjustMaximizedBounds(IntPtr lParam)
    {
        var info = Marshal.PtrToStructure<MinMaxInfo>(lParam);
        var monitor = MonitorFromWindow(Handle, MonitorDefaultToNearest);
        var monitorInfo = new MonitorInfo { CbSize = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(monitor, ref monitorInfo))
        {
            return;
        }
        var work = monitorInfo.RcWork;
        // ptMaxPosition is relative to the monitor's origin, not the virtual
        // screen: absolute work coordinates push the maximized window off
        // screen on any monitor whose work area starts away from 0,0, which
        // is every secondary monitor with a docked taskbar.
        info.PtMaxPosition = new Point(
            work.Left - monitorInfo.RcMonitor.Left,
            work.Top - monitorInfo.RcMonitor.Top);
        info.PtMaxSize = new Point(work.Right - work.Left, work.Bottom - work.Top);
        info.PtMaxTrackSize = info.PtMaxSize;
        Marshal.StructureToPtr(info, lParam, false);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MinMaxInfo
    {
        public Point PtReserved;
        public Point PtMaxSize;
        public Point PtMaxPosition;
        public Point PtMinTrackSize;
        public Point PtMaxTrackSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorRectangle
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int CbSize;
        public MonitorRectangle RcMonitor;
        public MonitorRectangle RcWork;
        public uint DwFlags;
    }

    private const int MonitorDefaultToNearest = 2;

    private const int MonitorFromPointDefaultToNearest = 2;

    private const int MonitorDpiEffective = 0;

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr handle, uint flags);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(PointStruct point, uint flags);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr monitor, int type, ref uint dpiX, ref uint dpiY);

    [StructLayout(LayoutKind.Sequential)]
    private struct PointStruct
    {
        public int X;
        public int Y;
    }

    /// <summary>Scale factor of the monitor that contains a screen point.</summary>
    private static float ScaleForPoint(Point point)
    {
        var monitor = MonitorFromPoint(new PointStruct { X = point.X, Y = point.Y }, MonitorFromPointDefaultToNearest);
        if (monitor == IntPtr.Zero)
        {
            return 1f;
        }
        uint dpiX = 0;
        uint dpiY = 0;
        return GetDpiForMonitor(monitor, MonitorDpiEffective, ref dpiX, ref dpiY) == 0 && dpiX > 0
            ? dpiX / 96f
            : 1f;
    }

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    private SingleInstance? _singleInstance;

    /// <summary>Runs a search without opening the bar, for screenshot verification.</summary>
    internal void SelfTestSearch(string term)
    {
        OpenSearch();
        _searchField.Text = term;
        RunSearch();
    }

    /// <summary>Matches found by the last self-test search.</summary>
    internal int SelfTestMatchCount => _viewer.MatchCount;

    /// <summary>Applies the reader rotation without the HUD, for screenshot verification.</summary>
    internal void SetRotationForTest(int degrees)
    {
        if (_document is null)
        {
            return;
        }
        _rotation = ((degrees % 360) + 360) % 360;
        _viewer.SetRotation(_rotation);
        _sidePanel.SetRotation(_rotation);
        SyncScrollBar();
        UpdateStatus();
    }

    /// <summary>Opens the start tab with an explicit recent entry for screenshot verification.</summary>
    internal void ShowStartTabWithRecentForProbe(string? recentPath)
    {
        if (!string.IsNullOrWhiteSpace(recentPath))
        {
            var normalized = NormalizePath(recentPath);
            _settings.RecentFiles.RemoveAll(p => string.Equals(NormalizePath(p), normalized, StringComparison.OrdinalIgnoreCase));
            _settings.RecentFiles.Insert(0, normalized);
        }
        OpenStartTab();
    }

    internal void SetRecentHoverForTest(int index) => _welcomeView.SetHoverIndexForTest(index);

    /// <summary>Shows the side panel on a tab, for screenshot verification.</summary>
    internal void ShowSidePanel(int tab)
    {
        if (_document is null)
        {
            return;
        }
        if (!_sidePanel.Visible)
        {
            ToggleSidePanel();
        }
        _sidePanel.SetTab(tab);
    }

    /// <summary>
    /// Rows the panel has ready: miniatures on the pages tab, outline entries on
    /// the bookmarks tab. A capture waits on whichever tab is open, so a search
    /// screenshot never records an empty list that was still loading.
    /// </summary>
    internal int SidePanelReadyCount => _sidePanel.Mode == 0
        ? _sidePanel.ThumbnailCount
        : _sidePanel.BookmarkCount;

    /// <summary>Attaches the single-instance helper so WndProc can route to it.</summary>
    public void AttachSingleInstance(SingleInstance singleInstance)
    {
        _singleInstance = singleInstance;
    }

    internal void SuppressPersistenceOnClose() => _suppressPersistenceOnClose = true;

    /// <summary>Opens the tray flyout without a real click, for QA probes.</summary>
    internal void ShowTrayMenuForTest() => _trayController?.ShowContextMenuForTest();

    internal bool TrayMenuProbeRequested { get; set; }

    internal bool TabMenuProbeRequested { get; set; }

    internal void ShowTabMenuForTest() => _tabStrip.ShowTabContextMenuForTest();

    internal bool SwitcherProbeRequested { get; set; }

    internal bool MaximizeProbeRequested { get; set; }

    /// <summary>Opens the tab switcher popup so the probe can measure it.</summary>
    internal void ShowTabSwitcherForTest()
    {
        _tabStrip.RealizeLayoutForTest();
        ShowTabSwitcher();
    }

    internal Controls.TabSwitcherPopup? ActiveTabSwitcherForTest => _tabSwitcher;

    internal Point SwitcherAnchorForTest => _tabStrip.SwitcherAnchor;

    internal Controls.ThemedContextMenu? ActiveStripMenuForTest => _tabStrip.LastMenuForTest;

    /// <summary>The open tray card, for the --tray-menu probe and visual QA.</summary>
    internal Controls.TrayMenuForm? ActiveTrayMenuForTest => _trayController?.ActiveTrayFormForTest;

    private const uint WpfRestoreToMaximized = 0x0002;

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowPlacement
    {
        public int Length;
        public int Flags;
        public int ShowCmd;
        public Point PtMinPosition;
        public Point PtMaxPosition;
        public MonitorRectangle RcNormalPosition;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowPlacement(IntPtr hWnd, ref WindowPlacement lpwndpl);

    private static bool TryIsRestoreToMaximized(IntPtr hwnd)
    {
        var placement = new WindowPlacement { Length = Marshal.SizeOf<WindowPlacement>() };
        return GetWindowPlacement(hwnd, ref placement) && (placement.Flags & WpfRestoreToMaximized) != 0;
    }

    internal static FormWindowState ResolveRestoreWindowState(
        FormWindowState trackedBeforeMinimize,
        bool placementRestoreToMaximized)
        => trackedBeforeMinimize == FormWindowState.Maximized || placementRestoreToMaximized
            ? FormWindowState.Maximized
            : FormWindowState.Normal;

    private void RestoreWindowForInteraction(bool settleImmediately = false)
    {
        var wasHidden = !Visible;
        var wasMinimized = WindowState == FormWindowState.Minimized;
        if (wasHidden || wasMinimized)
        {
            BeginSilentPresentation();
        }
        if (wasHidden)
        {
            Show();
        }
        if (wasMinimized)
        {
            var target = ResolveRestoreWindowState(
                _restoreStateBeforeMinimize,
                IsHandleCreated && TryIsRestoreToMaximized(Handle));
            if (WindowState != target)
            {
                WindowState = target;
            }
            var desiredPadding = target == FormWindowState.Maximized ? Padding.Empty : new Padding(1);
            if (Padding != desiredPadding)
            {
                Padding = desiredPadding;
            }
            if (_maximizeButton.Icon != IconKind.None)
            {
                _maximizeButton.Icon = target == FormWindowState.Maximized ? IconKind.Restore : IconKind.Maximize;
            }
        }
        if (settleImmediately)
        {
            if (_silentPresentation)
            {
                EndSilentPresentation();
            }
            else if (wasHidden || wasMinimized)
            {
                PerformLayout();
                Invalidate(true);
                Update();
                DwmWindow.Flush();
            }
        }
        else if (wasHidden || wasMinimized)
        {
            ScheduleEndSilentPresentation();
        }
        Activate();
    }

    private void InitializeTrayController()
    {
        _trayController = new TrayController(
            Handle,
            Icon,
            () => Visible && WindowState != FormWindowState.Minimized,
            () => _settings.RecentFiles,
            ToggleTrayWindowVisibility,
            () =>
            {
                ShowFromTray();
                OpenFile();
            },
            path =>
            {
                ShowFromTray();
                OpenDocument(path);
            },
            ShowSettingsDialog,
            autoCheckUpdates => ShowAboutDialog(autoCheckUpdates),
            CheckForUpdatesFromTray,
            RequestExit,
            onShortcuts: ShowKeyboardShortcutsDialog);
        UpdateTrayTooltip();
    }

    private void RequestExit()
    {
        if (!_suppressPersistenceOnClose && _sessions.Any(s => s.IsUnsaved))
        {
            ShowFromTray();
            if (!ConfirmAndResolveUnsavedBeforeClose(_sessions))
            {
                return;
            }
        }
        ForceExitApplication();
    }

    private void ForceExitApplication()
    {
        _forceExit = true;
        Close();
    }

    private void PromptCloseBehavior()
    {
        if (_closePromptOpen || IsDisposed)
        {
            return;
        }
        _closePromptOpen = true;
        try
        {
            using var dialog = new CloseConfirmDialog();
            if (ModalBackdrop.ShowDialog(this, dialog) != DialogResult.OK)
            {
                return;
            }

            if (dialog.RememberChoice)
            {
                _settings.CloseBehavior = CloseBehaviors.Normalize(dialog.Choice);
                _store.Save(_settings);
            }

            if (dialog.Choice == CloseBehaviors.Tray)
            {
                if (CanHideToTray())
                {
                    _zoomBanner.DismissImmediate();
                    PersistWindowBounds();
                    Hide();
                }
            }
            else
            {
                if (!ConfirmAndResolveUnsavedBeforeClose(_sessions))
                {
                    return;
                }
                ForceExitApplication();
            }
        }
        finally
        {
            _closePromptOpen = false;
        }
    }

    /// <summary>
    /// Hiding without a live tray icon would strand the user with no way back.
    /// The watchdog repairs the registration first; on failure the window stays
    /// visible and the localized balloon explains why.
    /// </summary>
    private bool CanHideToTray()
    {
        if (_trayController is null)
        {
            return false;
        }
        if (_trayController.EnsureIconAvailable())
        {
            return true;
        }
        RestoreWindowForInteraction(settleImmediately: false);
        _trayController.ShowTrayUnavailableBalloon();
        return false;
    }

    private void ToggleTrayWindowVisibility()
    {
        if (Visible && WindowState != FormWindowState.Minimized)
        {
            if (CanHideToTray())
            {
                PersistWindowBounds();
                Hide();
            }
        }
        else
        {
            ShowFromTray();
        }
    }

    private void ShowFromTray()
    {
        RestoreWindowForInteraction(settleImmediately: false);
    }

    /// <summary>
    /// Restores the running window for a second launch that passed no file. The
    /// tray-hidden window must come back, not just receive an Activate call.
    /// </summary>
    public void RestoreFromSecondLaunch() => ShowFromTray();

    private void UpdateTrayTooltip()
    {
        var segment = _showingStartTab || _documentPath is null
            ? null
            : Path.GetFileName(_documentPath);
        _trayController?.UpdateTooltip(segment);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_forceExit && !_suppressPersistenceOnClose && e.CloseReason == CloseReason.UserClosing)
        {
            var behavior = CloseBehaviors.Normalize(_settings.CloseBehavior);
            if (behavior == CloseBehaviors.Tray)
            {
                e.Cancel = true;
                if (CanHideToTray())
                {
                    _zoomBanner.DismissImmediate();
                    PersistWindowBounds();
                    Hide();
                }
                return;
            }
            if (behavior == CloseBehaviors.Ask)
            {
                e.Cancel = true;
                BeginInvoke(PromptCloseBehavior);
                return;
            }
            if (behavior == CloseBehaviors.Quit && _sessions.Any(s => s.IsUnsaved))
            {
                e.Cancel = true;
                BeginInvoke(() =>
                {
                    if (!IsDisposed && ConfirmAndResolveUnsavedBeforeClose(_sessions))
                    {
                        ForceExitApplication();
                    }
                });
                return;
            }
        }

        if (!_suppressPersistenceOnClose)
        {
            if (_annotationSaveFailurePending)
            {
                // One last attempt before the process drops the in-memory copy.
                SaveAnnotationsWithFeedback(forceFailureFeedback: true);
            }
            SaveViewState();
            PersistWindowBounds();
            PersistSession();
        }
        foreach (var session in _sessions)
        {
            _engine.CloseDocument(session.Document);
            DrainSessionHistoryTempFiles(session, scheduleDelete: false);
            if (session.TempFilePath is { } tempPath)
            {
                _pendingDeleteTempFiles.Add(tempPath);
            }
        }
        _sessions.Clear();
        _document = null;
        _boundsSaveTimer.Stop();
        _boundsSaveTimer.Dispose();
        _explorerMergeTimer.Stop();
        _explorerMergeTimer.Dispose();
        FlushPendingTempDeletes();
        _zoomBanner.DismissImmediate();
        _zoomBanner.Dispose();
        _toolTip?.Dispose();
        DisposeUpdateState();
        _trayController?.Dispose();
        _trayController = null;
        if (_resizeFilter is not null)
        {
            Application.RemoveMessageFilter(_resizeFilter);
            _resizeFilter = null;
        }
        if (_presentationCloaked && IsHandleCreated && !IsDisposed)
        {
            DwmWindow.TrySetCloaked(Handle, false);
            DwmWindow.TrySetTransitionsForcedDisabled(Handle, disabled: false);
            _presentationCloaked = false;
        }
        base.OnFormClosing(e);
    }

    /// <summary>Writes the window size, position and maximized state for the next session.</summary>
    public void PersistWindowBounds()
    {
        if (_suppressPersistenceOnClose || !_windowLoaded)
        {
            return;
        }
        _boundsSaveTimer.Stop();
        var (maximized, bounds) = ComputeWindowPersistence(
            WindowState,
            Bounds,
            _lastNormalBounds,
            RestoreBounds,
            _restoreStateBeforeMinimize,
            IsHandleCreated && TryIsRestoreToMaximized(Handle));
        _settings.WindowMaximized = maximized;
        if (bounds is { } rect)
        {
            _settings.WindowX = rect.X;
            _settings.WindowY = rect.Y;
            _settings.WindowWidth = rect.Width;
            _settings.WindowHeight = rect.Height;
        }
        _store.Save(_settings);
    }

    private static Icon? LoadEmbeddedWindowIcon()
    {
        var assembly = Assembly.GetExecutingAssembly();
        var names = assembly.GetManifestResourceNames();

        // GDI+ reads the stream for the whole lifetime of the icon, so the
        // manifest stream stays open alongside the returned Icon instance.
        var icoName = names.FirstOrDefault(n => n.EndsWith("CyberPDF.ico", StringComparison.OrdinalIgnoreCase));
        if (icoName is null)
        {
            return null;
        }
        var stream = assembly.GetManifestResourceStream(icoName);
        return stream is null ? null : new Icon(stream);
    }

    /// <summary>
    /// Enables 8-edge native Windows resize on a borderless form without
    /// breaking DrawToBitmap or child hit-testing.
    /// </summary>
    private sealed class ResizeBorderFilter : IMessageFilter
    {
        private const int WmMouseMove = 0x0200;
        private const int WmLButtonDown = 0x0201;

        private readonly MainWindow _form;

        public ResizeBorderFilter(MainWindow form) => _form = form;

        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg is not (WmMouseMove or WmLButtonDown))
            {
                return false;
            }
            if (_form.IsDisposed || !_form.Visible || _form.WindowState != FormWindowState.Normal)
            {
                return false;
            }
            if (Control.FromHandle(m.HWnd)?.FindForm() != _form)
            {
                return false;
            }

            var pt = _form.PointToClient(Cursor.Position);
            var hit = HitTestBorder(pt);
            if (hit == 0)
            {
                return false;
            }

            if (m.Msg == WmMouseMove)
            {
                Cursor.Current = hit switch
                {
                    10 or 11 => Cursors.SizeWE,
                    12 or 15 => Cursors.SizeNS,
                    13 or 17 => Cursors.SizeNWSE,
                    14 or 16 => Cursors.SizeNESW,
                    _ => Cursors.Default,
                };
                return false;
            }

            ReleaseCapture();
            SendMessage(_form.Handle, WmNcLeftButtonDown, (IntPtr)hit, IntPtr.Zero);
            return true;
        }

        private int HitTestBorder(Point pt)
        {
            var w = _form.ClientSize.Width;
            var h = _form.ClientSize.Height;
            var grip = Math.Max(4, (int)Math.Round(5 * _form.DeviceDpi / 96f));

            var left = pt.X >= 0 && pt.X < grip;
            var right = pt.X <= w && pt.X >= w - grip;
            var top = pt.Y >= 0 && pt.Y < grip;
            var bottom = pt.Y <= h && pt.Y >= h - grip;

            if (top && left) return 13;     // HTTOPLEFT
            if (top && right) return 14;    // HTTOPRIGHT
            if (bottom && left) return 16;  // HTBOTTOMLEFT
            if (bottom && right) return 17; // HTBOTTOMRIGHT
            if (left) return 10;            // HTLEFT
            if (right) return 11;           // HTRIGHT
            if (top) return 12;             // HTTOP
            if (bottom) return 15;          // HTBOTTOM
            return 0;
        }
    }

    private sealed record PageEditSnapshot(
        string FilePath,
        bool IsTempFile,
        bool HasUnsavedChanges,
        string? OriginalSavePath,
        string? DisplayTitle,
        DocumentAnnotations Annotations,
        int TargetPage);

    private sealed class SingleLineTitleLabel : Label
    {
        private const TextFormatFlags PaintFlags =
            TextFormatFlags.HorizontalCenter
            | TextFormatFlags.VerticalCenter
            | TextFormatFlags.SingleLine
            | TextFormatFlags.EndEllipsis
            | TextFormatFlags.NoPrefix
            | TextFormatFlags.NoPadding;

        public SingleLineTitleLabel()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw
                | ControlStyles.UserPaint,
                true);
        }

        public bool IsTruncated
        {
            get
            {
                if (string.IsNullOrEmpty(Text) || ClientSize.Width <= 0)
                {
                    return false;
                }
                var measured = TextRenderer.MeasureText(
                    Text,
                    Font,
                    new Size(int.MaxValue, int.MaxValue),
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                return measured.Width > ClientSize.Width;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            using var back = new SolidBrush(BackColor);
            e.Graphics.FillRectangle(back, ClientRectangle);
            if (!string.IsNullOrEmpty(Text))
            {
                TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, ForeColor, PaintFlags);
            }
        }
    }

    private sealed class DocumentSession
    {
        public required PdfDocument Document { get; set; }

        public required string FilePath { get; set; }

        public float Zoom { get; set; } = 1f;

        public int Rotation { get; set; }

        public int ScrollX { get; set; }

        public int ScrollY { get; set; }

        public bool UserZoomed { get; set; }

        public bool FitPageActive { get; set; }

        public bool SidePanelOpen { get; set; }

        public int SidePanelTab { get; set; }

        public PageLayoutMode LayoutMode { get; set; } = PageLayoutMode.Continuous;

        public bool DarkPageMode { get; set; }

        public bool IsUnsavedMerge { get; set; }

        public bool HasUnsavedChanges { get; set; }

        public bool IsUnsaved => IsUnsavedMerge || HasUnsavedChanges;

        public string? DisplayTitle { get; set; }

        public string? OriginalSavePath { get; set; }

        public string? SuggestedSaveDirectory { get; set; }

        public string? TempFilePath { get; set; }

        public DocumentAnnotations? PendingAnnotations { get; set; }

        public List<PageEditSnapshot> UndoStack { get; } = new();

        public List<PageEditSnapshot> RedoStack { get; } = new();
    }
}
