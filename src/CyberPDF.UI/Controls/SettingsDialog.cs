using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms.Automation;
using CyberPDF.Common.I18n;
using CyberPDF.Common.Layout;
using CyberPDF.Common.Settings;
using CyberPDF.UI.Services;
using CyberPDF.UI.Theming;

namespace CyberPDF.UI.Controls;

/// <summary>
/// Suite-style settings modal: rounded frameless card with ambient accent glow,
/// pinned header with live search, left navigation over four sections,
/// card-grouped rows with instant-apply controls and custom thin scrollbar,
/// an autosave status row and a brand footer that opens About. Layout uses
/// explicit monitor-DPI pixel scaling and synchronized modal backdrop reveal.
/// </summary>
public sealed class SettingsDialog : Form
{
    private const int DesignWidth = 960;
    private const int DesignHeight = 716;
    private const int CardRadius = 14;
    private const int HeaderHeight = 56;
    private const int NavWidth = 212;
    private const int FooterHeight = 46;
    private const int BodyPaddingX = 24;
    private const int BodyPaddingTop = 18;
    private const int BodyPaddingBottom = 18;
    private const int SectionCount = 4;
    private const int CardGap = 12;
    private const int CardPadX = 16;
    private const int CardRadiusPx = 12;
    private const int SearchFieldHeight = 32;
    private const int SavePulseDurationMs = 1400;
    private const int SavedPillFadeMs = 200;

    private static readonly int[] CacheBudgets = [64, 128, 256, 512];

    private sealed record CardVisual(int Section, Rectangle LogicalBounds, IReadOnlyList<int> DividerOffsets);
    private sealed record IconBadgeVisual(int Section, IconKind Icon, Rectangle LogicalBounds);

    private readonly AppSettings _settings;
    private readonly Action<AppTheme> _onThemeChanged;
    private readonly Action<string> _onTintChanged;
    private readonly Action<Lang> _onLanguageChanged;
    private readonly Action _onSettingsSaved;
    private readonly Action? _onAboutRequested;
    private readonly Action<int>? _onIntensityPreview;
    private readonly Action<int>? _onIntensityChanged;

    private readonly BufferedPanel _header = new();
    private readonly Label _titleLabel = new();
    private readonly Label _subtitleLabel = new();
    private readonly CloseIconButton _closeButton = new();
    private readonly BufferedPanel _searchHost = new();
    private readonly UndoableTextBox _searchField = new();
    private readonly CloseIconButton _searchClearButton = new();

    private readonly BufferedPanel _navPanel = new();
    private readonly List<NavItemButton> _navButtons = [];
    private readonly BufferedPanel _autosavePill = new();
    private readonly KeyHintButton _closeNavButton = new();

    private readonly BufferedPanel _bodyHost = new();
    private readonly BufferedPanel _bodyPanel = new();
    private readonly ThinScrollBar _bodyScrollBar = new();

    private readonly BufferedPanel _resultsPanel = new();
    private readonly Label _searchStatusLabel = new();
    private readonly Label _searchEmptyLabel = new();
    private readonly SettingsSearchResultsView _searchResultsView = new();

    private readonly SettingsToggleSwitch _restoreSessionBtn = new();
    private readonly SettingsToggleSwitch _rememberPosBtn = new();
    private readonly SettingsToggleSwitch _openSavedPageBtn = new();
    private readonly SettingsToggleSwitch _autoUpdateBtn = new();
    private readonly SettingsToggleSwitch _showSuiteBtn = new();
    private readonly List<OptionPillButton> _closeBehaviorButtons = [];
    private readonly ThemedToolTip _toolTip = new();
    private readonly HashSet<Control> _cardSurfaceControls = [];
    private readonly List<ThemeCard> _themeCards = [];
    private readonly List<TintSwatch> _tintCards = [];
    private readonly AppearanceIntensitySlider _intensitySlider = new();
    private readonly Label _intensityValueLabel = new();
    private readonly List<OptionPillButton> _langButtons = [];
    private readonly List<OptionPillButton> _cacheButtons = [];
    private readonly OptionPillButton _defaultPdfBtn = new();
    private readonly Label _defaultPdfHint = new();
    private readonly OptionPillButton _welcomeGuideBtn = new();
    private readonly BufferedPanel _footerBar = new();

    /// <summary>Row labels keyed by string id, so a language change relabels every section.</summary>
    private readonly List<(Label Label, string Key)> _localizedLabels = [];

    /// <summary>Body labels painted directly onto <see cref="_bodyPanel"/> so scrolling never smears child HWNDs.</summary>
    private readonly HashSet<Label> _paintedBodyLabels = [];

    /// <summary>Boldness of each localized label so theme refresh keeps hierarchy without reading Font.Bold.</summary>
    private readonly Dictionary<Label, LabelTone> _labelTones = [];

    /// <summary>Section index per body control.</summary>
    private readonly Dictionary<Control, int> _sectionOf = [];

    /// <summary>Unscrolled logical bounds (96 DPI design pixels) for each body control.</summary>
    private readonly Dictionary<Control, Rectangle> _logicalBounds = [];

    /// <summary>Painted rounded cards and inner row dividers per section (logical coordinates).</summary>
    private readonly List<CardVisual> _cards = [];

    /// <summary>Painted icon badges inside cards per section (logical coordinates).</summary>
    private readonly List<IconBadgeVisual> _iconBadges = [];

    /// <summary>Total unscrolled logical height of each section.</summary>
    private readonly int[] _sectionContentHeights = new int[SectionCount];

    private int _appearanceCardTop;
    private int _appearanceDividerY;
    private int _appearanceSecondDividerY;
    private int _appearanceCardLeft;
    private int _appearanceCardWidth;
    private int _appearanceCardHeight;
    private int _intensityDraft;

    private Font? _titleFont;
    private Font? _subtitleFont;
    private Font? _searchFont;
    private Font? _navFont;
    private Font? _autosaveFont;
    private Font? _closeNavFont;
    private Font? _sectionTitleFont;
    private Font? _sectionDescFont;
    private Font? _cardTitleFont;
    private Font? _rowTitleFont;
    private Font? _rowDescFont;
    private Font? _pillFont;
    private Font? _footerMetaFont;
    private Font? _searchStatusFont;
    private Font? _searchEmptyFont;

    private float _scale = 1f;
    private bool _scaleInitialized;
    private bool _hasSavedChanges;
    private bool _savePulseActive;
    private readonly System.Diagnostics.Stopwatch _savePulseStopwatch = new();
    private readonly System.Windows.Forms.Timer _savePulseTimer = new() { Interval = 33 };
    private bool _showDefaultPdfHint;
    private bool _defaultPdfHintVisible;
    private bool? _isDefaultPdfCached;
    private int _activeSection;
    private int _bodyScrollOffset;
    private bool _updatingBodyScroll;
    private Bitmap? _bodyLayerCache;
    private int _bodyCacheSection = -1;
    private int _bodyCacheWidth;
    private int _bodyCacheHeight;
    private bool _footerHovered;
    private bool _cloaked;
    private bool _hasActivatedOnce;
    private bool _initialFocusQueued;
    private bool _searchActive;
    private bool _suppressSearchEvents;
    private int _sectionBeforeSearch;
    private int _bodyScrollBeforeSearch;
    private IReadOnlyList<SettingsSearchEntry> _searchResults = Array.Empty<SettingsSearchEntry>();

    private enum LabelTone
    {
        SectionTitle,
        SectionDesc,
        CardTitle,
        RowTitle,
        RowDesc,
    }

    /// <summary>
    /// Set when the welcome-guide button closes Settings so the owner can open
    /// the guide after the modal settings dialog has finished closing.
    /// </summary>
    internal bool ReplayOnboardingRequested { get; private set; }

    public SettingsDialog(
        AppSettings settings,
        Action<AppTheme> onThemeChanged,
        Action<string> onTintChanged,
        Action<Lang> onLanguageChanged,
        Action onSettingsSaved,
        Action? onAboutRequested = null,
        Action<int>? onIntensityPreview = null,
        Action<int>? onIntensityChanged = null)
    {
        _settings = settings;
        _onThemeChanged = onThemeChanged;
        _onTintChanged = onTintChanged;
        _onLanguageChanged = onLanguageChanged;
        _onSettingsSaved = onSettingsSaved;
        _onAboutRequested = onAboutRequested;
        _onIntensityPreview = onIntensityPreview;
        _onIntensityChanged = onIntensityChanged;
        _intensityDraft = AccentTints.NormalizeIntensity(settings.ColorIntensity);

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
        AccessibleName = Strings.Get("Settings");

        _scale = ResolveInitialScale();

        SuspendLayout();
        BuildHeader();
        BuildNav();
        BuildBody();
        BuildResults();
        BuildFooter();

        Controls.Add(_resultsPanel);
        Controls.Add(_bodyHost);
        Controls.Add(_navPanel);
        Controls.Add(_header);
        Controls.Add(_footerBar);

        RebuildFonts();
        RebuildLayout();
        _savePulseTimer.Tick += OnSavePulseTick;
        SelectSection(0);
        ResumeLayout(false);
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            // Fixed-size modal: clip children while avoiding WS_EX_COMPOSITED
            // so scrolling child cards responds smoothly without full-tree stalls.
            // Opening is already cloaked until OnShown finishes painting.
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
            RevealModal();
        }

        ActiveControl = _searchField;
        FocusSearch();
        if (!_initialFocusQueued)
        {
            _initialFocusQueued = true;
            BeginInvoke(new Action(() =>
            {
                if (!IsDisposed && Visible)
                {
                    FocusSearch();
                }
            }));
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

    private Rectangle S(Rectangle rect)
        => new(S(rect.X), S(rect.Y), Math.Max(1, S(rect.Width)), Math.Max(1, S(rect.Height)));

    // --- Fonts & Layout -----------------------------------------------------

    private void RebuildFonts()
    {
        DisposeFonts();
        _titleFont = new Font("Segoe UI", 14.5f * _scale, FontStyle.Bold, GraphicsUnit.Pixel);
        _subtitleFont = new Font("Segoe UI", 11f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
        _searchFont = new Font("Segoe UI", 12f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
        _navFont = new Font("Segoe UI", 12.5f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
        _autosaveFont = new Font("Segoe UI", 10.5f * _scale, FontStyle.Bold, GraphicsUnit.Pixel);
        _closeNavFont = new Font("Segoe UI Semibold", 11.5f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
        _sectionTitleFont = new Font("Segoe UI", 15f * _scale, FontStyle.Bold, GraphicsUnit.Pixel);
        _sectionDescFont = new Font("Segoe UI", 11.5f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
        _cardTitleFont = new Font("Segoe UI", 13f * _scale, FontStyle.Bold, GraphicsUnit.Pixel);
        _rowTitleFont = new Font("Segoe UI", 12.5f * _scale, FontStyle.Bold, GraphicsUnit.Pixel);
        _rowDescFont = new Font("Segoe UI", 11.2f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
        _pillFont = new Font("Segoe UI Semibold", 11.5f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
        _footerMetaFont = new Font("Segoe UI", 11f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
        _searchStatusFont = new Font("Segoe UI", 11f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
        _searchEmptyFont = new Font("Segoe UI", 12.5f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);

        _titleLabel.Font = _titleFont;
        _subtitleLabel.Font = _subtitleFont;
        _searchField.Font = _searchFont;
        _closeButton.ScaleFactor = _scale;
        _searchClearButton.ScaleFactor = _scale;
        _autosavePill.Font = _autosaveFont;
        _closeNavButton.Font = _closeNavFont;
        _searchStatusLabel.Font = _searchStatusFont;
        _searchEmptyLabel.Font = _searchEmptyFont;
        _defaultPdfHint.Font = _rowDescFont;
        _intensityValueLabel.Font = _rowDescFont;
        _intensitySlider.ScaleFactor = _scale;

        foreach (var nav in _navButtons)
        {
            nav.Font = _navFont;
            nav.ScaleFactor = _scale;
        }
        foreach (var (label, _) in _localizedLabels)
        {
            label.Font = FontForTone(_labelTones[label]);
        }
        foreach (var card in _themeCards)
        {
            card.Font = _rowDescFont;
        }
        foreach (var button in _closeBehaviorButtons.Concat(_langButtons).Concat(_cacheButtons))
        {
            button.Font = _pillFont;
            button.ScaleFactor = _scale;
        }
        _defaultPdfBtn.Font = _pillFont;
        _defaultPdfBtn.ScaleFactor = _scale;
        _welcomeGuideBtn.Font = _pillFont;
        _welcomeGuideBtn.ScaleFactor = _scale;
        foreach (var toggle in new[] { _restoreSessionBtn, _rememberPosBtn, _autoUpdateBtn, _showSuiteBtn })
        {
            toggle.ScaleFactor = _scale;
        }
        _searchResultsView.ApplyScale(_scale);
    }

    private Font FontForTone(LabelTone tone) => tone switch
    {
        LabelTone.SectionTitle => _sectionTitleFont!,
        LabelTone.SectionDesc => _sectionDescFont!,
        LabelTone.CardTitle => _cardTitleFont!,
        LabelTone.RowTitle => _rowTitleFont!,
        _ => _rowDescFont!,
    };

    private void DisposeFonts()
    {
        _titleFont?.Dispose();
        _subtitleFont?.Dispose();
        _searchFont?.Dispose();
        _navFont?.Dispose();
        _autosaveFont?.Dispose();
        _closeNavFont?.Dispose();
        _sectionTitleFont?.Dispose();
        _sectionDescFont?.Dispose();
        _cardTitleFont?.Dispose();
        _rowTitleFont?.Dispose();
        _rowDescFont?.Dispose();
        _pillFont?.Dispose();
        _footerMetaFont?.Dispose();
        _searchStatusFont?.Dispose();
        _searchEmptyFont?.Dispose();

        _titleFont = null;
        _subtitleFont = null;
        _searchFont = null;
        _navFont = null;
        _autosaveFont = null;
        _closeNavFont = null;
        _sectionTitleFont = null;
        _sectionDescFont = null;
        _cardTitleFont = null;
        _rowTitleFont = null;
        _rowDescFont = null;
        _pillFont = null;
        _footerMetaFont = null;
        _searchStatusFont = null;
        _searchEmptyFont = null;
    }

    private void RebuildLayout()
    {
        var width = S(DesignWidth);
        var height = S(DesignHeight);
        try
        {
            var point = Owner is { IsDisposed: false }
                ? new Point(Owner.Left + Owner.Width / 2, Owner.Top + Owner.Height / 2)
                : Cursor.Position;
            var area = Screen.FromPoint(point).WorkingArea;
            height = Math.Min(height, Math.Max(S(460), area.Height - S(48)));
            width = Math.Min(width, Math.Max(S(680), area.Width - S(48)));
        }
        catch
        {
            // Keep design size when screen metrics are unavailable.
        }

        Padding = new Padding(1);
        InvalidateBodyCache();
        var sizeChanged = ClientSize.Width != width || ClientSize.Height != height;
        ClientSize = new Size(width, height);

        _header.Height = S(HeaderHeight);
        LayoutHeader();

        _navPanel.Width = S(NavWidth);
        LayoutNav();

        _footerBar.Height = S(FooterHeight);

        _bodyScrollBar.Width = Math.Max(8, S(10));
        _resultsPanel.Padding = new Padding(S(BodyPaddingX), S(BodyPaddingTop), S(BodyPaddingX), S(BodyPaddingBottom));
        _searchStatusLabel.Height = S(26);

        ApplySectionPositions();
        UpdateBodyScroll();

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

        var badgeSize = S(30);
        var badgeLeft = S(18);
        var textX = badgeLeft + badgeSize + S(12);

        var closeSize = S(28);
        var closeLeft = Math.Max(0, w - S(16) - closeSize);
        _closeButton.Bounds = new Rectangle(closeLeft, (h - closeSize) / 2, closeSize, closeSize);

        var textW = Math.Max(80, closeLeft - textX - S(12));
        _titleLabel.Bounds = new Rectangle(textX, S(8), textW, S(22));
        _subtitleLabel.Bounds = new Rectangle(textX, S(30), textW, S(19));
    }

    private void LayoutNav()
    {
        var padX = S(10);
        var innerW = Math.Max(40, _navPanel.Width - padX * 2 - 1);
        var searchH = S(SearchFieldHeight);
        var searchY = S(12);
        _searchHost.Bounds = new Rectangle(padX, searchY, innerW, searchH);

        var innerPadY = Math.Max(4, (searchH - (int)Math.Ceiling(_searchFont?.GetHeight() ?? 15f)) / 2);
        _searchHost.Padding = new Padding(S(30), innerPadY, S(26), Math.Max(2, innerPadY - 1));
        var clearSize = S(20);
        _searchClearButton.Bounds = new Rectangle(Math.Max(0, innerW - clearSize - S(5)), (searchH - clearSize) / 2, clearSize, clearSize);

        var btnH = S(36);
        var y = searchY + searchH + S(12);
        foreach (var nav in _navButtons)
        {
            nav.Bounds = new Rectangle(padX, y, innerW, btnH);
            y += btnH + S(4);
        }

        var footerHeight = _hasSavedChanges ? S(86) : S(56);
        var footerTop = _navPanel.Height - footerHeight;
        _autosavePill.Visible = _hasSavedChanges;
        _autosavePill.Bounds = new Rectangle(padX, Math.Max(y + S(10), footerTop + S(10)), innerW, S(24));
        _closeNavButton.Bounds = new Rectangle(padX, Math.Max(y + S(38), _navPanel.Height - S(45)), innerW, S(34));
    }

    // --- Construction -------------------------------------------------------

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
                var glowRect = new Rectangle(-w / 5, -h, w * 3 / 4, h * 3);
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
            var badgeRect = new Rectangle(S(18), (h - badgeSize) / 2, badgeSize, badgeSize);
            ThemePainter.FillRounded(g, badgeRect, S(8), Theme.ModalAccentBadgeFill);
            ThemePainter.DrawRounded(g, badgeRect, S(8), Theme.ModalAccentBadgeBorder, 1f);
            var iconSize = S(16);
            var iconRect = new Rectangle(
                badgeRect.X + (badgeSize - iconSize) / 2,
                badgeRect.Y + (badgeSize - iconSize) / 2,
                iconSize,
                iconSize);
            var iconInk = Theme.CurrentTheme == AppTheme.Gray ? Theme.Text : Theme.Accent;
            Icons.Draw(g, IconKind.Settings, iconRect, iconInk, 1.45f);

            using var pen = new Pen(Theme.Border);
            g.DrawLine(pen, 0, h - 1, w, h - 1);
        };

        _titleLabel.AutoSize = false;
        _titleLabel.AutoEllipsis = true;
        _titleLabel.BackColor = Color.Transparent;
        _titleLabel.TextAlign = ContentAlignment.MiddleLeft;
        _titleLabel.MouseDown += TitleBarMouseDown;

        _subtitleLabel.AutoSize = false;
        _subtitleLabel.AutoEllipsis = true;
        _subtitleLabel.BackColor = Color.Transparent;
        _subtitleLabel.TextAlign = ContentAlignment.MiddleLeft;
        _subtitleLabel.MouseDown += TitleBarMouseDown;

        _closeButton.GlyphSize = 13;
        _closeButton.AccessibleName = Strings.Get("CloseWindow");
        _closeButton.Click += (_, _) => Close();

        _header.Controls.Add(_titleLabel);
        _header.Controls.Add(_subtitleLabel);
        _header.Controls.Add(_closeButton);
    }

    private void BuildSidebarSearch()
    {
        _searchHost.Name = "SettingsSearchHost";
        _searchHost.BackColor = Theme.Canvas;
        _searchHost.Paint += (_, e) =>
        {
            var g = e.Graphics;
            ThemePainter.PrepareHighQuality(g);
            var focused = _searchField.Focused;
            var rect = new Rectangle(0, 0, Math.Max(1, _searchHost.Width - 1), Math.Max(1, _searchHost.Height - 1));
            ThemePainter.FillRounded(g, rect, S(8), Theme.Canvas);
            ThemePainter.DrawRounded(g, rect, S(8), focused ? Theme.Accent : Theme.Border, focused ? 1.5f : 1f);

            var iconSize = S(13);
            var iconRect = new Rectangle(S(10), (_searchHost.Height - iconSize) / 2, iconSize, iconSize);
            Icons.Draw(g, IconKind.Search, iconRect, focused ? (Theme.CurrentTheme == AppTheme.Gray ? Theme.Text : Theme.Accent) : Theme.TextMuted, 1.45f);
        };
        _searchHost.Click += (_, _) => FocusSearch();

        _searchField.Name = "SettingsSearchField";
        _searchField.BorderStyle = BorderStyle.None;
        _searchField.BackColor = Theme.Canvas;
        _searchField.ForeColor = Theme.Text;
        _searchField.Dock = DockStyle.Fill;
        _searchField.AccessibleRole = AccessibleRole.Text;
        _searchField.TextChanged += (_, _) =>
        {
            if (!_suppressSearchEvents)
            {
                ApplySearch();
            }
        };
        _searchField.GotFocus += (_, _) => _searchHost.Invalidate();
        _searchField.LostFocus += (_, _) => _searchHost.Invalidate();

        _searchClearButton.Name = "SettingsSearchClearButton";
        _searchClearButton.GlyphSize = 10;
        _searchClearButton.BackColor = Theme.Canvas;
        _searchClearButton.TabStop = false;
        _searchClearButton.Visible = false;
        _searchClearButton.Click += (_, _) => ClearSearch(focusField: true);

        _searchHost.Controls.Add(_searchField);
        _searchHost.Controls.Add(_searchClearButton);
        _navPanel.Controls.Add(_searchHost);
    }

    private void BuildNav()
    {
        _navPanel.Dock = DockStyle.Left;
        _navPanel.Width = S(NavWidth);
        _navPanel.BackColor = Theme.AboutFooterBg;
        _navPanel.Paint += (_, e) =>
        {
            var g = e.Graphics;
            using var pen = new Pen(Theme.Border);
            g.DrawLine(pen, _navPanel.Width - 1, 0, _navPanel.Width - 1, _navPanel.Height);
            var footerHeight = _hasSavedChanges ? S(86) : S(56);
            var footerDividerY = _navPanel.Height - footerHeight;
            if (footerDividerY > S(140))
            {
                var lineLeft = S(10);
                var lineRight = _navPanel.Width - S(11);
                g.DrawLine(pen, lineLeft, footerDividerY, lineRight, footerDividerY);
                var pulseAlpha = _savePulseOverrideAlpha ?? ComputeSavePulseAlpha();
                if (_savePulseActive && pulseAlpha > 0.01f && lineRight > lineLeft + 4)
                {
                    var glowRect = new Rectangle(lineLeft, footerDividerY - 1, lineRight - lineLeft, 3);
                    using (var glowBrush = new LinearGradientBrush(
                        new Point(lineLeft, footerDividerY),
                        new Point(lineRight, footerDividerY),
                        Color.Transparent,
                        Color.Transparent))
                    {
                        var glowColor = Color.FromArgb((int)Math.Round(90 * pulseAlpha), Theme.Accent);
                        glowBrush.InterpolationColors = new ColorBlend
                        {
                            Colors = [Color.Transparent, glowColor, Color.Transparent],
                            Positions = [0f, 0.5f, 1f],
                        };
                        g.FillRectangle(glowBrush, glowRect);
                    }
                    using (var lineBrush = new LinearGradientBrush(
                        new Point(lineLeft, footerDividerY),
                        new Point(lineRight, footerDividerY),
                        Color.Transparent,
                        Color.Transparent))
                    {
                        var peak = Color.FromArgb((int)Math.Round(220 * pulseAlpha), Theme.Accent);
                        lineBrush.InterpolationColors = new ColorBlend
                        {
                            Colors = [Color.Transparent, peak, Color.Transparent],
                            Positions = [0f, 0.5f, 1f],
                        };
                        using var pulsePen = new Pen(lineBrush, 1f);
                        g.DrawLine(pulsePen, lineLeft, footerDividerY, lineRight, footerDividerY);
                    }
                }
            }
        };
        _navPanel.Resize += (_, _) => LayoutNav();

        BuildSidebarSearch();

        var kinds = new[] { IconKind.Sliders, IconKind.Palette, IconKind.Gauge, IconKind.Shield };
        for (var i = 0; i < kinds.Length; i++)
        {
            var button = new NavItemButton(kinds[i]);
            var index = i;
            button.Click += (_, _) =>
            {
                if (_searchActive || _searchField.TextLength > 0)
                {
                    ClearQuerySilently();
                }
                SelectSection(index);
            };
            _navButtons.Add(button);
            _navPanel.Controls.Add(button);
        }

        _autosavePill.BackColor = Theme.AboutFooterBg;
        _autosavePill.Visible = false;
        _autosavePill.Paint += RenderAutosavePill;

        _closeNavButton.KeyLabel = "Esc";
        _closeNavButton.Click += (_, _) => Close();

        _navPanel.Controls.Add(_autosavePill);
        _navPanel.Controls.Add(_closeNavButton);
    }

    private void BuildBody()
    {
        _bodyHost.Dock = DockStyle.Fill;
        _bodyHost.BackColor = Theme.Bg;

        _bodyPanel.Dock = DockStyle.Fill;
        _bodyPanel.AutoScroll = false;
        _bodyPanel.BackColor = Theme.Bg;
        _bodyPanel.Paint += RenderBodyPanel;
        _bodyPanel.MouseWheel += BodyMouseWheel;
        _bodyPanel.SizeChanged += (_, _) =>
        {
            InvalidateBodyCache();
            LayoutDynamicBodyControls();
            ApplySectionPositions();
            UpdateBodyScroll();
        };

        _bodyScrollBar.Dock = DockStyle.Right;
        _bodyScrollBar.Orientation = ScrollBarOrientation.Vertical;
        _bodyScrollBar.Width = S(10);
        _bodyScrollBar.BackColor = Theme.Bg;
        _bodyScrollBar.Visible = false;
        _bodyScrollBar.ValueChanged += (_, _) =>
        {
            if (_updatingBodyScroll)
            {
                return;
            }
            SetBodyScrollOffset(_bodyScrollBar.Value);
        };

        _bodyHost.Controls.Add(_bodyPanel);
        _bodyHost.Controls.Add(_bodyScrollBar);

        const int width = DesignWidth - NavWidth - BodyPaddingX * 2 - 4;
        BuildGeneralSection(width);
        BuildAppearanceSection(width);
        BuildPerformanceSection(width);
        BuildSystemSection(width);
    }

    private void BuildResults()
    {
        _resultsPanel.Name = "SettingsSearchResultsPanel";
        _resultsPanel.Dock = DockStyle.Fill;
        _resultsPanel.BackColor = Theme.Bg;
        _resultsPanel.Padding = new Padding(S(BodyPaddingX), S(BodyPaddingTop), S(BodyPaddingX), S(BodyPaddingBottom));
        _resultsPanel.Visible = false;

        _searchStatusLabel.Name = "SettingsSearchStatus";
        _searchStatusLabel.Dock = DockStyle.Top;
        _searchStatusLabel.Height = S(26);
        _searchStatusLabel.AutoSize = false;
        _searchStatusLabel.AutoEllipsis = true;
        _searchStatusLabel.TextAlign = ContentAlignment.MiddleLeft;
        _searchStatusLabel.BackColor = Theme.Bg;
        _searchStatusLabel.ForeColor = Theme.TextMuted;
        _searchStatusLabel.LiveSetting = AutomationLiveSetting.Polite;

        _searchEmptyLabel.Name = "SettingsSearchEmpty";
        _searchEmptyLabel.Dock = DockStyle.Fill;
        _searchEmptyLabel.AutoSize = false;
        _searchEmptyLabel.TextAlign = ContentAlignment.MiddleCenter;
        _searchEmptyLabel.BackColor = Theme.Bg;
        _searchEmptyLabel.ForeColor = Theme.TextMuted;
        _searchEmptyLabel.Visible = false;
        _searchEmptyLabel.LiveSetting = AutomationLiveSetting.Polite;

        _searchResultsView.Name = "SettingsSearchResults";
        _searchResultsView.Dock = DockStyle.Fill;
        _searchResultsView.BackColor = Theme.Bg;
        _searchResultsView.Visible = false;
        _searchResultsView.EntryActivated += (_, entry) => RevealSearchEntry(entry);

        _resultsPanel.Controls.Add(_searchEmptyLabel);
        _resultsPanel.Controls.Add(_searchResultsView);
        _resultsPanel.Controls.Add(_searchStatusLabel);
    }

    private void BuildFooter()
    {
        _footerBar.Dock = DockStyle.Bottom;
        _footerBar.Height = S(FooterHeight);
        _footerBar.BackColor = Theme.AboutFooterBg;
        _footerBar.AccessibleRole = _onAboutRequested is not null ? AccessibleRole.PushButton : AccessibleRole.StatusBar;
        _footerBar.Paint += (_, e) =>
        {
            var g = e.Graphics;
            ThemePainter.PrepareHighQuality(g);
            var surface = _footerHovered && _onAboutRequested is not null ? Theme.Hover : Theme.AboutFooterBg;
            using (var bg = new SolidBrush(surface))
            {
                g.FillRectangle(bg, _footerBar.ClientRectangle);
            }
            using (var pen = new Pen(Theme.Border))
            {
                g.DrawLine(pen, 0, 0, _footerBar.Width, 0);
            }

            var iconSize = Math.Max(14, S(16));
            var gap = Math.Max(4, S(6));
            var metaText = $" · {Strings.Format("VersionLabel", AppVersion.Format())} · © CyberGems";
            const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;

            var wordmarkSize = BrandIconPainter.MeasureWordmark(g, 12.5f * _scale, GraphicsUnit.Pixel);
            var metaFont = _footerMetaFont ?? SystemFonts.DefaultFont;
            var metaSize = TextRenderer.MeasureText(g, metaText, metaFont, new Size(int.MaxValue, int.MaxValue), flags);

            var totalW = iconSize + gap + wordmarkSize.Width + metaSize.Width;
            var x = Math.Max(0, (_footerBar.ClientSize.Width - totalW) / 2);
            var iconY = (_footerBar.ClientSize.Height - iconSize) / 2;

            BrandIconPainter.Draw(g, new Rectangle(x, iconY, iconSize, iconSize));
            x += iconSize + gap;
            x += BrandIconPainter.DrawWordmark(g, x, 0, _footerBar.ClientSize.Height, 12.5f * _scale, GraphicsUnit.Pixel, surface);

            var metaY = (_footerBar.ClientSize.Height - metaSize.Height) / 2;
            TextRenderer.DrawText(g, metaText, metaFont, new Point(x, metaY), Theme.TextMuted, flags);
        };
        if (_onAboutRequested is not null)
        {
            _footerBar.Cursor = Cursors.Hand;
            _footerBar.MouseEnter += (_, _) => { _footerHovered = true; _footerBar.Invalidate(); };
            _footerBar.MouseLeave += (_, _) => { _footerHovered = false; _footerBar.Invalidate(); };
            _footerBar.Click += (_, _) => _onAboutRequested();
        }
    }

    // --- Section builders (96 DPI logical coordinates) ----------------------

    private void AddToSection(Control control, int section, Rectangle logicalBounds, bool insideCard = false)
    {
        _sectionOf[control] = section;
        _logicalBounds[control] = logicalBounds;
        if (insideCard)
        {
            _cardSurfaceControls.Add(control);
        }
        if (control is Label label)
        {
            _paintedBodyLabels.Add(label);
            return;
        }
        control.MouseWheel += BodyMouseWheel;
        _bodyPanel.Controls.Add(control);
    }

    private int AddSectionIntro(int section, string titleKey, string descKey, int width)
    {
        const int x = BodyPaddingX;
        const int y = BodyPaddingTop;
        var title = CreateLocalizedLabel(titleKey, LabelTone.SectionTitle, Theme.Bg, Theme.Text);
        var desc = CreateLocalizedLabel(descKey, LabelTone.SectionDesc, Theme.Bg, Theme.TextMuted);
        AddToSection(title, section, new Rectangle(x, y, width, 24), insideCard: false);
        AddToSection(desc, section, new Rectangle(x, y + 25, width, 22), insideCard: false);
        return y + 56;
    }

    private Label CreateLocalizedLabel(string key, LabelTone tone, Color backColor, Color foreColor)
    {
        var label = new Label
        {
            AutoSize = false,
            AutoEllipsis = true,
            TextAlign = ContentAlignment.MiddleLeft,
            BackColor = backColor,
            ForeColor = foreColor,
            UseMnemonic = false,
        };
        _localizedLabels.Add((label, key));
        _labelTones[label] = tone;
        return label;
    }

    private void BuildGeneralSection(int width)
    {
        const int x = BodyPaddingX;
        const int cardPad = 16;
        var y = AddSectionIntro(0, "SettingsNavGeneral", "SettingsNavGeneralDesc", width);

        // Card 1: Language selection in a clean 2x3 grid.
        var langCardTop = y;
        var langTitle = CreateLocalizedLabel("Language", LabelTone.CardTitle, Theme.Surface, Theme.Text);
        var langDesc = CreateLocalizedLabel("LanguageDesc", LabelTone.RowDesc, Theme.Surface, Theme.TextMuted);
        AddToSection(langTitle, 0, new Rectangle(x + cardPad, langCardTop + 12, width - cardPad * 2, 22), insideCard: true);
        AddToSection(langDesc, 0, new Rectangle(x + cardPad, langCardTop + 34, width - cardPad * 2, 22), insideCard: true);

        const int langGap = 8;
        var langWidth = (width - cardPad * 2 - langGap * 2) / 3;
        var langGridTop = langCardTop + 62;
        for (var i = 0; i < Languages.All.Count; i++)
        {
            var language = Languages.All[i];
            var button = new OptionPillButton();
            button.Click += (_, _) => SelectLanguage(language);
            var row = i / 3;
            var col = i % 3;
            AddToSection(
                button,
                0,
                new Rectangle(x + cardPad + col * (langWidth + langGap), langGridTop + row * 40, langWidth, 34),
                insideCard: true);
            _langButtons.Add(button);
        }

        var langCardHeight = 62 + 2 * 40 - 6 + 14;
        _cards.Add(new CardVisual(0, new Rectangle(x, langCardTop, width, langCardHeight), []));
        y = langCardTop + langCardHeight + CardGap;

        // Card 2: Reading & Session toggles.
        var card1Top = y;
        var dividers1 = new List<int>();
        var rowY = card1Top;

        _restoreSessionBtn.Click += (_, _) =>
        {
            _settings.RestoreSession = !_settings.RestoreSession;
            _onSettingsSaved();
            MarkSaved();
            RefreshContent();
        };
        AddCardToggleRow(0, x, rowY, width, 62, IconKind.Reload, "TitleRestoreSession", "RestoreSessionDesc", _restoreSessionBtn);
        rowY += 62;
        dividers1.Add(rowY - card1Top);

        _rememberPosBtn.Click += (_, _) =>
        {
            _settings.RememberPagePosition = !_settings.RememberPagePosition;
            _onSettingsSaved();
            MarkSaved();
            RefreshContent();
        };
        AddCardToggleRow(0, x, rowY, width, 62, IconKind.Bookmark, "TitleRememberPage", "RememberPagePositionDesc", _rememberPosBtn);
        rowY += 62;
        dividers1.Add(rowY - card1Top);

        _openSavedPageBtn.Click += (_, _) =>
        {
            _settings.OpenSavedPageAfterSave = !_settings.OpenSavedPageAfterSave;
            _onSettingsSaved();
            MarkSaved();
            RefreshContent();
        };
        AddCardToggleRow(0, x, rowY, width, 62, IconKind.Save, "TitleOpenSavedPage", "OpenSavedPageDesc", _openSavedPageBtn);
        rowY += 62;

        _cards.Add(new CardVisual(0, new Rectangle(x, card1Top, width, rowY - card1Top), dividers1));
        y = rowY + CardGap;

        // Card 2: Window close behavior, updates, and suite recommendations.
        var card2Top = y;
        var dividers2 = new List<int>();
        rowY = card2Top;

        var behaviors = new[] { CloseBehaviors.Ask, CloseBehaviors.Tray, CloseBehaviors.Quit };
        foreach (var behavior in behaviors)
        {
            var current = behavior;
            var button = new OptionPillButton { Tag = behavior };
            button.Click += (_, _) =>
            {
                _settings.CloseBehavior = CloseBehaviors.Normalize(current);
                _onSettingsSaved();
                MarkSaved();
                RefreshContent();
            };
            _closeBehaviorButtons.Add(button);
        }
        AddCardGroupHeader(0, x, rowY, width, IconKind.Close, "CloseBehaviorLabel", "CloseBehaviorDesc");
        var btnY = rowY + 58;
        var groupInnerX = x + CardPadX + 40;
        var groupInnerW = width - CardPadX * 2 - 40;
        const int btnGap = 8;
        var initialBtnW = (groupInnerW - btnGap * 2) / 3;
        for (var i = 0; i < _closeBehaviorButtons.Count; i++)
        {
            AddToSection(
                _closeBehaviorButtons[i],
                0,
                new Rectangle(groupInnerX + i * (initialBtnW + btnGap), btnY, initialBtnW, 34),
                insideCard: true);
        }
        rowY = btnY + 34 + 14;
        dividers2.Add(rowY - card2Top);

        _autoUpdateBtn.Click += (_, _) =>
        {
            _settings.AutoCheckForUpdates = !_settings.AutoCheckForUpdates;
            _onSettingsSaved();
            MarkSaved();
            RefreshContent();
        };
        AddCardToggleRow(0, x, rowY, width, 80, IconKind.Reload, "TitleAutoUpdate", "AutoUpdateDesc", _autoUpdateBtn, descHeight: 40);
        rowY += 80;
        dividers2.Add(rowY - card2Top);

        _showSuiteBtn.Click += (_, _) =>
        {
            _settings.ShowSuiteRecommendations = !_settings.ShowSuiteRecommendations;
            _onSettingsSaved();
            MarkSaved();
            RefreshContent();
        };
        AddCardToggleRow(0, x, rowY, width, 62, IconKind.Gem, "TitleShowSuiteRecommendations", "ShowSuiteRecommendationsDesc", _showSuiteBtn);
        rowY += 62;

        _cards.Add(new CardVisual(0, new Rectangle(x, card2Top, width, rowY - card2Top), dividers2));
        y = rowY + CardGap;

        // Card 3: Quick setup replay.
        var card3Top = y;
        _welcomeGuideBtn.Icon = IconKind.BookOpen;
        _welcomeGuideBtn.Click += (_, _) =>
        {
            ReplayOnboardingRequested = true;
            Close();
        };
        AddCardActionRow(0, x, card3Top, width, 80, IconKind.BookOpen, "SettingsWelcomeGuideTitle", "SettingsWelcomeGuideDesc", _welcomeGuideBtn, 196);
        _cards.Add(new CardVisual(0, new Rectangle(x, card3Top, width, 80), []));

        _sectionContentHeights[0] = card3Top + 80 + BodyPaddingBottom;
    }

    private void BuildAppearanceSection(int width)
    {
        const int x = BodyPaddingX;
        var y = AddSectionIntro(1, "SettingsNavAppearance", "SettingsNavAppearanceDesc", width);

        // Card 1: Shared theme, accent tint and accent intensity painted via PickerCardPainter.
        const int cardPad = 16;
        const int themeCardWidth = 172;
        const int themeGap = 14;
        const int swatchSize = 32;
        const int swatchGap = 12;
        const int intensityRowHeight = 30;
        var themeCardHeight = ThemeCard.HeightFor(themeCardWidth);
        var themeCardsWidth = 3 * themeCardWidth + 2 * themeGap;
        var themeStartX = x + (width - themeCardsWidth) / 2;
        var cardTop = y;
        var cardsY = cardTop + 62;
        var dividerY = cardsY + themeCardHeight + 14;
        var tintTitleY = dividerY + 12;
        var tintDescY = tintTitleY + 21;
        var swatchY = tintDescY + 22 + 10;
        var secondDividerY = swatchY + swatchSize + 14;
        var intensityTitleY = secondDividerY + 12;
        var intensityDescY = intensityTitleY + 21;
        var intensityRowY = intensityDescY + 22 + 8;
        var cardHeight = intensityRowY + intensityRowHeight + cardPad - cardTop;

        _appearanceCardLeft = x;
        _appearanceCardWidth = width;
        _appearanceCardTop = cardTop;
        _appearanceDividerY = dividerY - cardTop;
        _appearanceSecondDividerY = secondDividerY - cardTop;
        _appearanceCardHeight = cardHeight;

        var themeTitle = CreateLocalizedLabel("Theme", LabelTone.CardTitle, Theme.Surface, Theme.Text);
        var themeDesc = CreateLocalizedLabel("ThemeDesc", LabelTone.RowDesc, Theme.Surface, Theme.TextMuted);
        AddToSection(themeTitle, 1, new Rectangle(x + cardPad, cardTop + 12, width - cardPad * 2, 22), insideCard: true);
        AddToSection(themeDesc, 1, new Rectangle(x + cardPad, cardTop + 34, width - cardPad * 2, 22), insideCard: true);

        var themes = new[] { AppTheme.Default, AppTheme.Gray, AppTheme.Light };
        for (var i = 0; i < themes.Length; i++)
        {
            var card = new ThemeCard(themes[i]);
            var theme = themes[i];
            card.Click += (_, _) => SelectTheme(theme);
            AddToSection(card, 1, new Rectangle(themeStartX + i * (themeCardWidth + themeGap), cardsY, themeCardWidth, themeCardHeight), insideCard: true);
            _themeCards.Add(card);
        }

        var tintTitle = CreateLocalizedLabel("AccentTint", LabelTone.CardTitle, Theme.Surface, Theme.Text);
        var tintDesc = CreateLocalizedLabel("AccentTintDesc", LabelTone.RowDesc, Theme.Surface, Theme.TextMuted);
        AddToSection(tintTitle, 1, new Rectangle(x + cardPad, tintTitleY, width - cardPad * 2, 21), insideCard: true);
        AddToSection(tintDesc, 1, new Rectangle(x + cardPad, tintDescY, width - cardPad * 2, 22), insideCard: true);

        var swatchTotal = AccentTints.All.Count * swatchSize + (AccentTints.All.Count - 1) * swatchGap;
        var swatchStartX = x + (width - swatchTotal) / 2;
        for (var i = 0; i < AccentTints.All.Count; i++)
        {
            var tintId = AccentTints.All[i];
            var swatch = new TintSwatch(tintId);
            swatch.Click += (_, _) => SelectTint(tintId);
            _toolTip.Attach(swatch, () => Strings.Get(AccentTints.LabelKey(tintId)), null);
            AddToSection(swatch, 1, new Rectangle(swatchStartX + i * (swatchSize + swatchGap), swatchY, swatchSize, swatchSize), insideCard: true);
            _tintCards.Add(swatch);
        }

        var intensityTitle = CreateLocalizedLabel("AccentIntensityLabel", LabelTone.CardTitle, Theme.Surface, Theme.Text);
        var intensityDesc = CreateLocalizedLabel("AccentIntensityDesc", LabelTone.RowDesc, Theme.Surface, Theme.TextMuted);
        AddToSection(intensityTitle, 1, new Rectangle(x + cardPad, intensityTitleY, width - cardPad * 2, 21), insideCard: true);
        AddToSection(intensityDesc, 1, new Rectangle(x + cardPad, intensityDescY, width - cardPad * 2, 22), insideCard: true);

        const int softWidth = 58;
        const int maxWidth = 70;
        const int valueWidth = 44;
        const int itemGap = 10;
        var rowX = x + cardPad;
        var rowRight = x + width - cardPad;
        var valueX = rowRight - valueWidth;
        var maxX = valueX - itemGap - maxWidth;
        var sliderX = rowX + softWidth + itemGap;
        var sliderWidth = Math.Max(80, maxX - itemGap - sliderX);

        var softLabel = CreateLocalizedLabel("AccentIntensitySoft", LabelTone.RowDesc, Theme.Surface, Theme.TextMuted);
        var maxLabel = CreateLocalizedLabel("AccentIntensityMax", LabelTone.RowDesc, Theme.Surface, Theme.TextMuted);
        AddToSection(softLabel, 1, new Rectangle(rowX, intensityRowY, softWidth, intensityRowHeight), insideCard: true);
        AddToSection(maxLabel, 1, new Rectangle(maxX, intensityRowY, maxWidth, intensityRowHeight), insideCard: true);

        _intensitySlider.BackColor = Theme.Surface;
        _intensitySlider.Value = _intensityDraft;
        _intensitySlider.ValueChanged += (_, _) => OnIntensitySliderPreview();
        _intensitySlider.ValueCommitted += (_, _) => CommitIntensity();
        _intensitySlider.PeekHoldStarted += (_, _) => ModalBackdrop.HoldPeek(this);
        _intensitySlider.PeekHoldReleased += (_, _) => ModalBackdrop.ReleasePeek(this);
        _intensitySlider.PeekHoldCanceled += (_, _) => ModalBackdrop.ReleasePeek(this, 0);
        AddToSection(_intensitySlider, 1, new Rectangle(sliderX, intensityRowY, sliderWidth, intensityRowHeight), insideCard: true);

        _intensityValueLabel.AutoSize = false;
        _intensityValueLabel.UseMnemonic = false;
        _intensityValueLabel.TextAlign = ContentAlignment.MiddleRight;
        _intensityValueLabel.BackColor = Theme.Surface;
        _intensityValueLabel.ForeColor = Theme.TextMuted;
        _intensityValueLabel.Text = $"{_intensityDraft}%";
        AddToSection(_intensityValueLabel, 1, new Rectangle(valueX, intensityRowY, valueWidth, intensityRowHeight), insideCard: true);

        _sectionContentHeights[1] = cardTop + cardHeight + BodyPaddingBottom;
    }

    private void BuildPerformanceSection(int width)
    {
        const int x = BodyPaddingX;
        var y = AddSectionIntro(2, "SettingsNavPerformance", "SettingsNavPerformanceDesc", width);

        var cardTop = y;
        AddCardGroupHeader(2, x, cardTop, width, IconKind.Gauge, "RenderCacheBudget", "RenderCacheBudgetDesc");

        var btnY = cardTop + 58;
        var groupInnerX = x + CardPadX + 40;
        var groupInnerW = width - CardPadX * 2 - 40;
        const int gap = 10;
        var btnW = (groupInnerW - gap * (CacheBudgets.Length - 1)) / CacheBudgets.Length;
        for (var i = 0; i < CacheBudgets.Length; i++)
        {
            var budget = CacheBudgets[i];
            var button = new OptionPillButton { Tag = budget };
            button.Click += (_, _) =>
            {
                _settings.RenderCacheBudgetMb = budget;
                _onSettingsSaved();
                MarkSaved();
                RefreshContent();
            };
            AddToSection(button, 2, new Rectangle(groupInnerX + i * (btnW + gap), btnY, btnW, 36), insideCard: true);
            _cacheButtons.Add(button);
        }

        var cardHeight = 58 + 36 + 18;
        _cards.Add(new CardVisual(2, new Rectangle(x, cardTop, width, cardHeight), []));
        _sectionContentHeights[2] = cardTop + cardHeight + BodyPaddingBottom;
    }

    private void BuildSystemSection(int width)
    {
        const int x = BodyPaddingX;
        var y = AddSectionIntro(3, "SettingsNavSystem", "SettingsNavSystemDesc", width);

        var cardTop = y;
        _defaultPdfBtn.Click += (_, _) =>
        {
            var result = PdfAssociationService.SetAsDefaultPdfHandler();
            _showDefaultPdfHint = result == DefaultPdfResult.OpenedWindowsSettings;
            _isDefaultPdfCached = null;
            MarkSaved();
            RefreshContent();
        };
        AddCardActionRow(3, x, cardTop, width, 74, IconKind.Shield, "DefaultPdfApp", "DefaultPdfAppDesc", _defaultPdfBtn, 210);

        _defaultPdfHint.AutoSize = false;
        _defaultPdfHint.UseMnemonic = false;
        _defaultPdfHint.TextAlign = ContentAlignment.MiddleLeft;
        _defaultPdfHint.BackColor = Theme.Bg;
        _defaultPdfHint.ForeColor = Theme.TextMuted;
        _defaultPdfHint.Visible = false;
        AddToSection(_defaultPdfHint, 3, new Rectangle(x + 2, cardTop + 82, width - 4, 22), insideCard: false);

        _cards.Add(new CardVisual(3, new Rectangle(x, cardTop, width, 74), []));
        _sectionContentHeights[3] = cardTop + 114 + BodyPaddingBottom;
    }

    private void AddCardToggleRow(
        int section,
        int cardX,
        int rowY,
        int cardWidth,
        int rowHeight,
        IconKind icon,
        string titleKey,
        string descKey,
        SettingsToggleSwitch toggle,
        int descHeight = 22)
    {
        const int badgeSize = 28;
        var badgeY = rowY + (rowHeight - badgeSize) / 2;
        _iconBadges.Add(new IconBadgeVisual(section, icon, new Rectangle(cardX + CardPadX, badgeY, badgeSize, badgeSize)));

        // 44x24 suite pill inside a 50x30 box to preserve the outer glow when ON.
        const int toggleW = 50;
        const int toggleH = 30;
        var textX = cardX + CardPadX + badgeSize + 12;
        var toggleX = cardX + cardWidth - CardPadX - toggleW + 3;
        var textW = Math.Max(80, toggleX - textX - 14);
        var textTop = rowY + (rowHeight - (21 + descHeight)) / 2;

        var title = CreateLocalizedLabel(titleKey, LabelTone.RowTitle, Theme.Surface, Theme.Text);
        var desc = CreateLocalizedLabel(descKey, LabelTone.RowDesc, Theme.Surface, Theme.TextMuted);
        desc.AutoEllipsis = false;
        desc.TextAlign = ContentAlignment.TopLeft;
        AddToSection(title, section, new Rectangle(textX, textTop, textW, 21), insideCard: true);
        AddToSection(desc, section, new Rectangle(textX, textTop + 21, textW, descHeight), insideCard: true);
        AddToSection(toggle, section, new Rectangle(toggleX, rowY + (rowHeight - toggleH) / 2, toggleW, toggleH), insideCard: true);
    }

    private void AddCardGroupHeader(
        int section,
        int cardX,
        int rowY,
        int cardWidth,
        IconKind icon,
        string titleKey,
        string descKey)
    {
        const int badgeSize = 28;
        _iconBadges.Add(new IconBadgeVisual(section, icon, new Rectangle(cardX + CardPadX, rowY + 16, badgeSize, badgeSize)));
        var textX = cardX + CardPadX + badgeSize + 12;
        var textW = Math.Max(80, cardX + cardWidth - CardPadX - textX);
        var title = CreateLocalizedLabel(titleKey, LabelTone.RowTitle, Theme.Surface, Theme.Text);
        var desc = CreateLocalizedLabel(descKey, LabelTone.RowDesc, Theme.Surface, Theme.TextMuted);
        desc.AutoEllipsis = false;
        desc.TextAlign = ContentAlignment.TopLeft;
        AddToSection(title, section, new Rectangle(textX, rowY + 10, textW, 21), insideCard: true);
        AddToSection(desc, section, new Rectangle(textX, rowY + 32, textW, 22), insideCard: true);
    }

    private void AddCardActionRow(
        int section,
        int cardX,
        int rowY,
        int cardWidth,
        int rowHeight,
        IconKind icon,
        string titleKey,
        string descKey,
        OptionPillButton actionButton,
        int buttonWidth)
    {
        const int badgeSize = 28;
        var badgeY = rowY + (rowHeight - badgeSize) / 2;
        _iconBadges.Add(new IconBadgeVisual(section, icon, new Rectangle(cardX + CardPadX, badgeY, badgeSize, badgeSize)));

        const int buttonH = 34;
        var textX = cardX + CardPadX + badgeSize + 12;
        var btnX = cardX + cardWidth - CardPadX - buttonWidth;
        var textW = Math.Max(80, btnX - textX - 14);

        var title = CreateLocalizedLabel(titleKey, LabelTone.RowTitle, Theme.Surface, Theme.Text);
        var desc = CreateLocalizedLabel(descKey, LabelTone.RowDesc, Theme.Surface, Theme.TextMuted);
        desc.AutoEllipsis = false;
        desc.TextAlign = ContentAlignment.TopLeft;
        AddToSection(title, section, new Rectangle(textX, rowY + (rowHeight - 62) / 2, textW, 21), insideCard: true);
        AddToSection(desc, section, new Rectangle(textX, rowY + (rowHeight - 62) / 2 + 21, textW, 41), insideCard: true);
        AddToSection(actionButton, section, new Rectangle(btnX, rowY + (rowHeight - buttonH) / 2, buttonWidth, buttonH), insideCard: true);
    }

    // --- Dynamic sizing & scrolling -----------------------------------------

    private void LayoutDynamicBodyControls()
    {
        if (_closeBehaviorButtons.Count == 0)
        {
            return;
        }

        // Fit the three close-behavior buttons evenly inside the card, widening
        // if a longer translation (such as French) needs more room.
        var first = _logicalBounds[_closeBehaviorButtons[0]];
        var maxButtonW = 148;
        foreach (var btn in _closeBehaviorButtons)
        {
            var preferred = (int)Math.Ceiling(btn.MeasurePreferredWidth(_scale) / _scale);
            if (preferred > maxButtonW)
            {
                maxButtonW = preferred;
            }
        }
        var card = _cards.FirstOrDefault(c => c.Section == 0 && c.LogicalBounds.Contains(first.Location));
        if (card is not null)
        {
            var avail = Math.Max(120, card.LogicalBounds.Right - CardPadX - first.Left);
            const int gap = 8;
            var total = maxButtonW * _closeBehaviorButtons.Count + gap * (_closeBehaviorButtons.Count - 1);
            if (total > avail)
            {
                maxButtonW = Math.Max(60, (avail - gap * (_closeBehaviorButtons.Count - 1)) / _closeBehaviorButtons.Count);
            }
            var cx = first.Left;
            foreach (var btn in _closeBehaviorButtons)
            {
                _logicalBounds[btn] = new Rectangle(cx, first.Top, maxButtonW, first.Height);
                cx += maxButtonW + gap;
            }
        }

        // Size action buttons cleanly to their localized captions while keeping
        // the row descriptions clear of them.
        ResizeActionRowButton(_welcomeGuideBtn, 140, 260);
        ResizeActionRowButton(_defaultPdfBtn, 150, 280);
    }

    private void ResizeActionRowButton(OptionPillButton button, int minLogicalW, int maxLogicalW)
    {
        if (!_logicalBounds.TryGetValue(button, out var current))
        {
            return;
        }
        var card = _cards.FirstOrDefault(c => c.Section == _sectionOf[button] && c.LogicalBounds.Contains(current.Location));
        if (card is null)
        {
            return;
        }
        var preferred = (int)Math.Ceiling(button.MeasurePreferredWidth(_scale) / _scale);
        var width = Math.Clamp(preferred, minLogicalW, maxLogicalW);
        var newLeft = card.LogicalBounds.Right - CardPadX - width;
        _logicalBounds[button] = new Rectangle(newLeft, current.Top, width, current.Height);

        // Shrink the paired row labels on the same card so text never slides under the button.
        foreach (var pair in _sectionOf)
        {
            if (pair.Value != _sectionOf[button] || pair.Key is not Label label)
            {
                continue;
            }
            if (!_logicalBounds.TryGetValue(label, out var labelBounds))
            {
                continue;
            }
            if (labelBounds.Top >= card.LogicalBounds.Top && labelBounds.Bottom <= card.LogicalBounds.Bottom)
            {
                var maxRight = newLeft - 14;
                var newW = Math.Max(80, maxRight - labelBounds.Left);
                _logicalBounds[label] = new Rectangle(labelBounds.Left, labelBounds.Top, newW, labelBounds.Height);
            }
        }
    }

    private void ApplySectionPositions(bool deferRedraw = false)
    {
        var scrollY = _bodyScrollOffset;
        List<(Control Control, Rectangle Bounds)>? moves = null;
        var allHandlesCreated = _bodyPanel.IsHandleCreated;

        foreach (var (control, section) in _sectionOf)
        {
            if (control is Label label && _paintedBodyLabels.Contains(label))
            {
                continue;
            }
            if (section != _activeSection || !_logicalBounds.TryGetValue(control, out var logical))
            {
                continue;
            }
            var scaled = S(logical);
            var target = new Rectangle(scaled.X, scaled.Y - scrollY, scaled.Width, scaled.Height);
            if (control.Bounds == target)
            {
                continue;
            }
            moves ??= new List<(Control, Rectangle)>();
            moves.Add((control, target));
            if (!control.IsHandleCreated)
            {
                allHandlesCreated = false;
            }
        }

        if (moves is null || moves.Count == 0)
        {
            return;
        }

        _bodyPanel.SuspendLayout();
        try
        {
            if (allHandlesCreated)
            {
                var hdwp = BeginDeferWindowPos(moves.Count);
                if (hdwp != IntPtr.Zero)
                {
                    var flags = SwpNoZOrder | SwpNoActivate | SwpNoCopyBits | (deferRedraw ? SwpNoRedraw : 0);
                    foreach (var (control, target) in moves)
                    {
                        hdwp = DeferWindowPos(
                            hdwp,
                            control.Handle,
                            IntPtr.Zero,
                            target.X,
                            target.Y,
                            target.Width,
                            target.Height,
                            flags);
                        if (hdwp == IntPtr.Zero)
                        {
                            break;
                        }
                    }
                    if (hdwp != IntPtr.Zero && EndDeferWindowPos(hdwp))
                    {
                        return;
                    }
                }
            }

            foreach (var (control, target) in moves)
            {
                control.Bounds = target;
            }
        }
        finally
        {
            _bodyPanel.ResumeLayout(false);
        }
    }

    private void UpdateBodyScroll()
    {
        var contentHeight = S(_sectionContentHeights[Math.Clamp(_activeSection, 0, SectionCount - 1)]);
        var viewHeight = Math.Max(1, _bodyHost.ClientSize.Height);
        var needsScroll = contentHeight > viewHeight;

        _updatingBodyScroll = true;
        try
        {
            _bodyScrollBar.Visible = needsScroll;
            _bodyScrollBar.LargeChange = viewHeight;
            _bodyScrollBar.Maximum = needsScroll ? contentHeight : 0;
            var maxOffset = needsScroll ? Math.Max(0, contentHeight - viewHeight) : 0;
            if (_bodyScrollOffset > maxOffset)
            {
                _bodyScrollOffset = maxOffset;
                ApplySectionPositions();
            }
            _bodyScrollBar.Value = _bodyScrollOffset;
        }
        finally
        {
            _updatingBodyScroll = false;
        }
    }

    private void ScrollTargetIntoView(Control target)
    {
        if (!_logicalBounds.TryGetValue(target, out var logical))
        {
            return;
        }
        var scaledTop = S(logical.Top);
        var scaledBottom = S(logical.Bottom);
        var viewHeight = Math.Max(1, _bodyHost.ClientSize.Height);
        var pad = S(18);
        if (scaledTop - pad < _bodyScrollOffset)
        {
            _bodyScrollOffset = Math.Max(0, scaledTop - pad);
        }
        else if (scaledBottom + pad > _bodyScrollOffset + viewHeight)
        {
            _bodyScrollOffset = scaledBottom + pad - viewHeight;
        }
        UpdateBodyScroll();
        ApplySectionPositions(deferRedraw: _bodyPanel.IsHandleCreated);
        RedrawBodyImmediate();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (e is HandledMouseEventArgs { Handled: true } || _searchActive || !_bodyScrollBar.Visible)
        {
            return;
        }
        if (_bodyHost.IsHandleCreated && _bodyHost.ClientRectangle.Contains(_bodyHost.PointToClient(Cursor.Position)))
        {
            BodyMouseWheel(this, e);
        }
    }

    private void SetBodyScrollOffset(int offset)
    {
        var maxOffset = Math.Max(0, _bodyScrollBar.Maximum - _bodyScrollBar.LargeChange);
        var clamped = Math.Clamp(offset, 0, maxOffset);
        if (clamped == _bodyScrollOffset)
        {
            return;
        }
        _bodyScrollOffset = clamped;
        _updatingBodyScroll = true;
        try
        {
            _bodyScrollBar.Value = clamped;
        }
        finally
        {
            _updatingBodyScroll = false;
        }
        ApplySectionPositions(deferRedraw: _bodyPanel.IsHandleCreated);
        RedrawBodyImmediate();
    }

    private void RedrawBodyImmediate()
    {
        if (_bodyPanel.IsHandleCreated && !_bodyPanel.IsDisposed)
        {
            RedrawWindow(_bodyPanel.Handle, IntPtr.Zero, IntPtr.Zero, RdwInvalidate | RdwAllChildren | RdwUpdateNow);
            if (_bodyScrollBar.Visible && _bodyScrollBar.IsHandleCreated)
            {
                _bodyScrollBar.Update();
            }
        }
        else
        {
            _bodyPanel.Invalidate(true);
        }
    }

    private void BodyMouseWheel(object? sender, MouseEventArgs e)
    {
        if (e is HandledMouseEventArgs { Handled: true })
        {
            return;
        }
        if (!_bodyScrollBar.Visible || _searchActive || e.Delta == 0)
        {
            return;
        }
        if (e is HandledMouseEventArgs handled)
        {
            handled.Handled = true;
        }
        var deltaPx = (int)Math.Round(SmoothScrollPhysics.WheelDeltaToPixels(e.Delta, S(60)));
        if (deltaPx == 0)
        {
            deltaPx = -Math.Sign(e.Delta);
        }
        SetBodyScrollOffset(_bodyScrollOffset + deltaPx);
    }

    // --- Custom Painting ----------------------------------------------------

    private void InvalidateBodyCache()
    {
        _bodyLayerCache?.Dispose();
        _bodyLayerCache = null;
        _bodyCacheSection = -1;
        _bodyCacheWidth = 0;
        _bodyCacheHeight = 0;
    }

    private Bitmap? EnsureBodyLayerCache()
    {
        var width = _bodyPanel.ClientSize.Width;
        var contentHeight = Math.Max(
            _bodyPanel.ClientSize.Height,
            S(_sectionContentHeights[Math.Clamp(_activeSection, 0, SectionCount - 1)]));
        if (width <= 0 || contentHeight <= 0)
        {
            return null;
        }

        if (_bodyLayerCache is not null
            && _bodyCacheSection == _activeSection
            && _bodyCacheWidth == width
            && _bodyCacheHeight == contentHeight)
        {
            return _bodyLayerCache;
        }

        InvalidateBodyCache();
        var bmp = new Bitmap(width, contentHeight, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Theme.Bg);
            ThemePainter.PrepareHighQuality(g);

            if (_activeSection == 1 && _themeCards.Count > 0 && _tintCards.Count > 0)
            {
                var cardRect = S(new Rectangle(_appearanceCardLeft, _appearanceCardTop, _appearanceCardWidth, _appearanceCardHeight));
                PickerCardPainter.Paint(
                    g,
                    cardRect,
                    cardRect.Top + S(_appearanceDividerY),
                    cardRect.Top + S(_appearanceSecondDividerY));
            }

            var radius = S(CardRadiusPx);
            foreach (var card in _cards)
            {
                if (card.Section != _activeSection)
                {
                    continue;
                }
                var rect = S(card.LogicalBounds);
                rect = new Rectangle(rect.X, rect.Y, Math.Max(1, rect.Width - 1), Math.Max(1, rect.Height - 1));
                ThemePainter.FillRounded(g, rect, radius, Theme.Surface);
                ThemePainter.DrawRounded(g, rect, radius, Theme.Border, 1f);

                using var pen = new Pen(Theme.Border, 1f);
                foreach (var divOffset in card.DividerOffsets)
                {
                    var dy = rect.Top + S(divOffset);
                    g.DrawLine(pen, rect.Left + S(16), dy, rect.Right - S(16), dy);
                }
            }

            var badgeRadius = S(7);
            var iconInk = Theme.CurrentTheme == AppTheme.Gray ? Theme.Text : Theme.Accent;
            foreach (var badge in _iconBadges)
            {
                if (badge.Section != _activeSection)
                {
                    continue;
                }
                var rect = S(badge.LogicalBounds);
                ThemePainter.FillRounded(g, rect, badgeRadius, Theme.ModalAccentBadgeFill);
                ThemePainter.DrawRounded(g, rect, badgeRadius, Theme.ModalAccentBadgeBorder, 1f);
                var iconSize = Math.Max(12, S(15));
                var iconRect = new Rectangle(
                    rect.X + (rect.Width - iconSize) / 2,
                    rect.Y + (rect.Height - iconSize) / 2,
                    iconSize,
                    iconSize);
                Icons.Draw(g, badge.Icon, iconRect, iconInk, 1.45f);
            }
        }

        _bodyLayerCache = bmp;
        _bodyCacheSection = _activeSection;
        _bodyCacheWidth = width;
        _bodyCacheHeight = contentHeight;
        return bmp;
    }

    /// <summary>
    /// Blits the cached static card, divider, and icon badge vector layer for
    /// the active section, then draws visible labels directly onto the buffered
    /// screen DC so ClearType stays crisp across all themes.
    /// </summary>
    private void RenderBodyPanel(object? sender, PaintEventArgs e)
    {
        if (_searchActive)
        {
            return;
        }

        var cache = EnsureBodyLayerCache();
        if (cache is null)
        {
            return;
        }

        var g = e.Graphics;
        var scrollY = _bodyScrollOffset;
        var prevMode = g.CompositingMode;
        try
        {
            g.CompositingMode = CompositingMode.SourceCopy;
            g.DrawImageUnscaled(cache, 0, -scrollY);
        }
        finally
        {
            g.CompositingMode = prevMode;
        }

        var bodyH = _bodyPanel.ClientSize.Height;
        foreach (var label in _paintedBodyLabels)
        {
            if (!_sectionOf.TryGetValue(label, out var section) || section != _activeSection)
            {
                continue;
            }
            if (ReferenceEquals(label, _defaultPdfHint) && !_defaultPdfHintVisible)
            {
                continue;
            }
            if (!_logicalBounds.TryGetValue(label, out var logical) || string.IsNullOrEmpty(label.Text))
            {
                continue;
            }
            var scaled = S(logical);
            var rect = new Rectangle(scaled.X, scaled.Y - scrollY, scaled.Width, scaled.Height);
            if (rect.Bottom < 0 || rect.Top > bodyH)
            {
                continue;
            }
            var flags = label.TextAlign == ContentAlignment.TopLeft
                ? TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix
                : TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            TextRenderer.DrawText(g, label.Text, label.Font ?? Font, rect, label.ForeColor, flags);
        }
    }

    private void MarkSaved()
    {
        _hasSavedChanges = true;
        _savePulseActive = true;
        _savePulseStopwatch.Restart();
        LayoutNav();
        if (IsHandleCreated && !IsDisposed)
        {
            _savePulseTimer.Start();
        }
        _navPanel.Invalidate();
        _autosavePill.Invalidate();
    }

    private void OnSavePulseTick(object? sender, EventArgs e)
    {
        if (IsDisposed || !_savePulseActive)
        {
            _savePulseTimer.Stop();
            return;
        }
        var elapsed = _savePulseStopwatch.ElapsedMilliseconds;
        if (elapsed >= SavePulseDurationMs)
        {
            _savePulseActive = false;
            _savePulseTimer.Stop();
        }
        _navPanel.Invalidate();
        if (elapsed <= SavedPillFadeMs + 60)
        {
            _autosavePill.Invalidate();
        }
    }

    private float ComputeSavePulseAlpha()
    {
        if (!_savePulseActive)
        {
            return 0f;
        }
        var t = (float)_savePulseStopwatch.ElapsedMilliseconds / SavePulseDurationMs;
        if (t <= 0f)
        {
            return 0f;
        }
        if (t >= 1f)
        {
            return 0f;
        }
        return t < 0.25f ? t / 0.25f : 1f - (t - 0.25f) / 0.75f;
    }

    internal void TriggerSavedForTest(bool holdPeakForProbe = false)
    {
        _hasSavedChanges = true;
        _autosavePill.Visible = true;
        _savePulseActive = true;
        LayoutNav();
        if (holdPeakForProbe)
        {
            _savePulseTimer.Stop();
            _savePulseStopwatch.Reset();
            // Position the pulse near peak intensity for deterministic screenshots.
            _savePulseOverrideAlpha = 0.92f;
        }
        else
        {
            _savePulseOverrideAlpha = null;
            _savePulseStopwatch.Restart();
            if (IsHandleCreated && !IsDisposed)
            {
                _savePulseTimer.Start();
            }
        }
        _navPanel.Invalidate();
        _autosavePill.Invalidate();
    }

    private float? _savePulseOverrideAlpha;

    private void RenderAutosavePill(object? sender, PaintEventArgs e)
    {
        if (!_hasSavedChanges)
        {
            return;
        }
        var g = e.Graphics;
        ThemePainter.PrepareHighQuality(g);
        var rect = _autosavePill.ClientRectangle;
        using (var bg = new SolidBrush(Theme.AboutFooterBg))
        {
            g.FillRectangle(bg, rect);
        }

        var fade = _savePulseOverrideAlpha.HasValue
            ? 1f
            : _savePulseActive
                ? Math.Clamp((float)_savePulseStopwatch.ElapsedMilliseconds / SavedPillFadeMs, 0.25f, 1f)
                : 1f;

        var font = _autosaveFont ?? _autosavePill.Font;
        var text = Strings.Get("AutosavePill").ToUpperInvariant();
        const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
        var textSize = TextRenderer.MeasureText(g, text, font, new Size(int.MaxValue, int.MaxValue), flags);
        var dot = Math.Max(5, S(7));
        var gap = S(7);
        var totalW = dot + gap + textSize.Width;
        var startX = Math.Max(0, (rect.Width - totalW) / 2);
        var dotY = (rect.Height - dot) / 2;

        var glow = new Rectangle(startX - 2, dotY - 2, dot + 4, dot + 4);
        using (var glowBrush = new SolidBrush(Color.FromArgb((int)Math.Round(72 * fade), Theme.Accent)))
        {
            g.FillEllipse(glowBrush, glow);
        }
        using (var dotBrush = new SolidBrush(Theme.Blend(Theme.AboutFooterBg, Theme.Accent, fade)))
        {
            g.FillEllipse(dotBrush, startX, dotY, dot, dot);
        }

        var textColor = Theme.Blend(Theme.AboutFooterBg, Theme.TextMuted, fade);
        var textRect = new Rectangle(startX + dot + gap, 0, Math.Max(1, rect.Width - (startX + dot + gap)), rect.Height);
        TextRenderer.DrawText(g, text, font, textRect, textColor, flags | TextFormatFlags.VerticalCenter);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        ThemePainter.PrepareHighQuality(g);
        var rect = new Rectangle(0, 0, Math.Max(1, ClientSize.Width - 1), Math.Max(1, ClientSize.Height - 1));
        ThemePainter.DrawRounded(g, rect, S(CardRadius), Theme.AboutCardBorder, 1f);
    }

    // --- Interaction --------------------------------------------------------

    private void SelectSection(int index)
    {
        _activeSection = Math.Clamp(index, 0, SectionCount - 1);
        _bodyScrollOffset = 0;
        InvalidateBodyCache();
        ApplySectionVisibility();
        ApplySectionPositions();
        UpdateBodyScroll();
        RefreshContent();
    }

    private void ApplySectionVisibility()
    {
        foreach (Control control in _bodyPanel.Controls)
        {
            var visible = !_searchActive
                && _sectionOf.TryGetValue(control, out var section)
                && section == _activeSection;
            if (control == _defaultPdfHint)
            {
                if (!visible)
                {
                    control.Visible = false;
                }
                continue;
            }
            control.Visible = visible;
        }
    }

    private void SelectTheme(AppTheme theme)
    {
        ModalBackdrop.Peek(this);
        _onThemeChanged(theme);
        MarkSaved();
        RefreshContent();
    }

    private void SelectTint(string tintId)
    {
        ModalBackdrop.Peek(this);
        _onTintChanged(tintId);
        MarkSaved();
        RefreshContent();
    }

    private void OnIntensitySliderPreview()
    {
        _intensityDraft = AccentTints.NormalizeIntensity(_intensitySlider.Value);
        _intensityValueLabel.Text = $"{_intensityDraft}%";
        ModalBackdrop.Peek(this);
        if (_onIntensityPreview is not null)
        {
            _onIntensityPreview(_intensityDraft);
        }
        else
        {
            Theme.Apply(Theme.CurrentTheme, Theme.CurrentTint, _intensityDraft);
        }
        RefreshContent();
    }

    private void CommitIntensity()
    {
        var value = AccentTints.NormalizeIntensity(_intensitySlider.Value);
        _intensityDraft = value;
        if (_settings.ColorIntensity != value)
        {
            _settings.ColorIntensity = value;
            if (_onIntensityChanged is not null)
            {
                _onIntensityChanged(value);
            }
            else
            {
                Theme.Apply(Theme.CurrentTheme, Theme.CurrentTint, value);
                _onSettingsSaved();
            }
            MarkSaved();
        }
        RefreshContent();
    }

    private void SelectLanguage(Lang lang)
    {
        _onLanguageChanged(lang);
        MarkSaved();
        RefreshContent();
    }

    // --- Search -------------------------------------------------------------

    internal UndoableTextBox SearchField => _searchField;

    internal Control SearchClearButton => _searchClearButton;

    internal SettingsSearchResultsView ResultsView => _searchResultsView;

    internal Label SearchStatusLabel => _searchStatusLabel;

    internal Label SearchEmptyLabel => _searchEmptyLabel;

    internal bool SearchActive => _searchActive;

    internal int ActiveSection => _activeSection;

    internal IReadOnlyList<SettingsSearchEntry> SearchResults => _searchResults;

    internal bool BodyPanelVisible => _bodyPanel.Visible;

    internal bool ResultsPanelVisible => _resultsPanel.Visible;

    internal Control SearchHost => _searchHost;

    internal Control ResultsPanel => _resultsPanel;

    internal bool FocusSearch()
    {
        if (IsDisposed || !Visible || !_searchField.CanFocus)
        {
            return false;
        }
        _searchField.Focus();
        _searchField.SelectAll();
        return _searchField.Focused;
    }

    private void ApplySearch()
    {
        if (_suppressSearchEvents)
        {
            return;
        }

        UpdateSearchChrome();
        var active = SettingsSearch.Tokenize(_searchField.Text).Count > 0;
        if (!active)
        {
            if (_searchActive)
            {
                _searchActive = false;
                _searchResults = Array.Empty<SettingsSearchEntry>();
                _searchResultsView.SetEntries(_searchResults);
                _resultsPanel.Visible = false;
                _bodyHost.Visible = true;
                _bodyPanel.Visible = true;
                _activeSection = Math.Clamp(_sectionBeforeSearch, 0, SectionCount - 1);
                _bodyScrollOffset = _bodyScrollBeforeSearch;
                InvalidateBodyCache();
                ApplySectionVisibility();
                ApplySectionPositions();
                UpdateBodyScroll();
                RefreshContent();
                UpdateSearchResultStatus(announce: false);
            }
            else
            {
                _searchResults = Array.Empty<SettingsSearchEntry>();
                _searchResultsView.SetEntries(_searchResults);
                _resultsPanel.Visible = false;
                _bodyHost.Visible = true;
                _bodyPanel.Visible = true;
            }
            UpdateSearchChrome();
            return;
        }

        if (!_searchActive)
        {
            _searchActive = true;
            _sectionBeforeSearch = _activeSection;
            _bodyScrollBeforeSearch = _bodyScrollOffset;
        }

        _searchResults = SettingsSearch.Filter(_searchField.Text, Strings.Get, ExtraSearchTexts);
        _searchResultsView.SetEntries(_searchResults);
        _resultsPanel.Visible = true;
        _bodyHost.Visible = false;
        _bodyPanel.Visible = false;
        UpdateSearchResultStatus(announce: true);
        UpdateSearchChrome();
    }

    private static IEnumerable<string> ExtraSearchTexts(SettingsSearchEntry entry)
    {
        if (entry.Id == "performance.renderCache")
        {
            foreach (var mb in CacheBudgets)
            {
                yield return Strings.Format("CacheMbFormat", mb);
            }
        }
    }

    private void UpdateSearchChrome()
    {
        _searchClearButton.Visible = _searchField.TextLength > 0;
        _searchHost.Invalidate();
    }

    private void UpdateSearchResultStatus(bool announce)
    {
        if (!_searchActive)
        {
            _searchStatusLabel.Text = string.Empty;
            _searchEmptyLabel.Text = string.Empty;
            _searchEmptyLabel.Visible = false;
            _searchResultsView.Visible = false;
            return;
        }

        var count = _searchResults.Count;
        _searchStatusLabel.Text = count == 1
            ? Strings.Get("SettingsSearchResultOne")
            : Strings.Format("SettingsSearchResultMany", count);
        _searchEmptyLabel.Text = Strings.Get("SettingsSearchEmpty");
        var empty = count == 0;
        _searchEmptyLabel.Visible = empty;
        _searchResultsView.Visible = !empty;

        if (announce && _searchStatusLabel.IsHandleCreated)
        {
            _searchStatusLabel.AccessibilityObject.RaiseLiveRegionChanged();
            if (empty && _searchEmptyLabel.IsHandleCreated)
            {
                _searchEmptyLabel.AccessibilityObject.RaiseLiveRegionChanged();
            }
        }
    }

    private void ClearQuerySilently()
    {
        _suppressSearchEvents = true;
        _searchField.Text = string.Empty;
        _suppressSearchEvents = false;
        _searchActive = false;
        _searchResults = Array.Empty<SettingsSearchEntry>();
        _searchResultsView.SetEntries(_searchResults);
        _resultsPanel.Visible = false;
        _bodyHost.Visible = true;
        _bodyPanel.Visible = true;
        UpdateSearchResultStatus(announce: false);
        UpdateSearchChrome();
    }

    private void ClearSearch(bool focusField)
    {
        if (_searchField.TextLength > 0)
        {
            _suppressSearchEvents = true;
            _searchField.Text = string.Empty;
            _suppressSearchEvents = false;
        }
        ApplySearch();
        if (focusField && Visible)
        {
            FocusSearch();
        }
    }

    internal bool ActivateSelectedSearchResult()
    {
        var entry = _searchResultsView.SelectedEntry;
        if (entry is null)
        {
            return false;
        }
        RevealSearchEntry(entry);
        return true;
    }

    private void RevealSearchEntry(SettingsSearchEntry entry)
    {
        var targetSection = Math.Clamp(entry.Section, 0, SectionCount - 1);
        _sectionBeforeSearch = targetSection;
        _bodyScrollBeforeSearch = 0;
        ClearQuerySilently();
        SelectSection(targetSection);
        var target = MainControlForEntry(entry.Id);
        if (target is not null)
        {
            target.Visible = true;
            ScrollTargetIntoView(target);
            target.Focus();
        }
    }

    private Control? MainControlForEntry(string entryId)
    {
        switch (entryId)
        {
            case "general.restoreSession":
                return _restoreSessionBtn;
            case "general.rememberPage":
                return _rememberPosBtn;
            case "general.openSavedPage":
                return _openSavedPageBtn;
            case "general.closeBehavior":
                return ActiveCloseBehaviorButton();
            case "general.autoUpdate":
                return _autoUpdateBtn;
            case "general.showSuite":
                return _showSuiteBtn;
            case "general.welcomeGuide":
                return _welcomeGuideBtn;
            case "appearance.theme":
                return _themeCards.FirstOrDefault(card => card.CardTheme == Theme.CurrentTheme)
                    ?? _themeCards.FirstOrDefault();
            case "appearance.accentTint":
                return _tintCards.FirstOrDefault(card => string.Equals(card.TintId, Theme.CurrentTint, StringComparison.Ordinal))
                    ?? _tintCards.FirstOrDefault();
            case "appearance.accentIntensity":
                return _intensitySlider;
            case "general.language":
                return ActiveLanguageButton() ?? _langButtons.FirstOrDefault();
            case "performance.renderCache":
                return _cacheButtons.FirstOrDefault(button => button.Tag is int mb && mb == _settings.RenderCacheBudgetMb)
                    ?? _cacheButtons.FirstOrDefault();
            case "system.defaultPdf":
                return _defaultPdfBtn;
            default:
                return null;
        }
    }

    private OptionPillButton? ActiveCloseBehaviorButton()
    {
        var current = CloseBehaviors.Normalize(_settings.CloseBehavior);
        return _closeBehaviorButtons.FirstOrDefault(button => string.Equals(button.Tag as string, current, StringComparison.Ordinal))
            ?? _closeBehaviorButtons.FirstOrDefault();
    }

    private OptionPillButton? ActiveLanguageButton()
    {
        for (var i = 0; i < _langButtons.Count && i < Languages.All.Count; i++)
        {
            if (Strings.Current.Equals(Languages.All[i]))
            {
                return _langButtons[i];
            }
        }
        return _langButtons.FirstOrDefault();
    }

    internal bool HandleDialogKeyDown(Keys keyCode)
    {
        if (keyCode == Keys.Escape)
        {
            if (_searchField.TextLength > 0)
            {
                ClearSearch(focusField: true);
            }
            else
            {
                Close();
            }
            return true;
        }

        if (keyCode == Keys.Enter)
        {
            if (_searchActive)
            {
                if (_searchResults.Count > 0)
                {
                    ActivateSelectedSearchResult();
                }
                return true;
            }
            if (ActiveControl is not (ToolButton or KeyHintButton or OptionPillButton or SettingsToggleSwitch))
            {
                Close();
                return true;
            }
        }

        return false;
    }

    internal void RefreshContentForTest() => RefreshContent();

    internal void SelectLanguageForTest(Lang language) => SelectLanguage(language);

    internal void SetActiveSectionForTest(int section) => SelectSection(section);

    internal void SetSearchQueryForTest(string query) => _searchField.Text = query;

    internal Control? MainControlForEntryForTest(string entryId) => MainControlForEntry(entryId);

    internal void PreviewAccentIntensityForTest(int value)
    {
        _intensitySlider.Value = AccentTints.NormalizeIntensity(value);
        OnIntensitySliderPreview();
    }

    // --- Content refresh ----------------------------------------------------

    private void RefreshContent()
    {
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        _header.BackColor = Theme.AboutFooterBg;
        _navPanel.BackColor = Theme.AboutFooterBg;
        _bodyHost.BackColor = Theme.Bg;
        _bodyPanel.BackColor = Theme.Bg;
        _bodyScrollBar.BackColor = Theme.Bg;
        _footerBar.BackColor = Theme.AboutFooterBg;

        _searchHost.BackColor = Theme.Canvas;
        _searchField.BackColor = Theme.Canvas;
        _searchField.ForeColor = Theme.Text;
        _searchClearButton.BackColor = Theme.Canvas;
        _resultsPanel.BackColor = Theme.Bg;
        _searchStatusLabel.BackColor = Theme.Bg;
        _searchStatusLabel.ForeColor = Theme.TextMuted;
        _searchEmptyLabel.BackColor = Theme.Bg;
        _searchEmptyLabel.ForeColor = Theme.TextMuted;
        _searchResultsView.BackColor = Theme.Bg;

        _titleLabel.Text = Strings.Get("Settings");
        _titleLabel.ForeColor = Theme.Text;
        _subtitleLabel.Text = Strings.Get("SettingsSubtitle");
        _subtitleLabel.ForeColor = Theme.TextMuted;
        _closeButton.AccessibleName = Strings.Get("CloseWindow");

        _searchField.CueText = Strings.Get("SettingsSearchPlaceholder");
        _searchField.AccessibleName = Strings.Get("SettingsSearchLabel");
        _searchClearButton.AccessibleName = Strings.Get("SettingsSearchClear");
        _searchResultsView.RefreshLocalization();

        var navKeys = new[] { "SettingsNavGeneral", "SettingsNavAppearance", "SettingsNavPerformance", "SettingsNavSystem" };
        for (var i = 0; i < _navButtons.Count; i++)
        {
            _navButtons[i].BackColor = Theme.AboutFooterBg;
            _navButtons[i].Text = Strings.Get(navKeys[i]);
            _navButtons[i].IsActive = i == _activeSection;
            _navButtons[i].AccessibleName = _navButtons[i].Text;
            _navButtons[i].Invalidate();
        }

        _autosavePill.BackColor = Theme.AboutFooterBg;
        _closeNavButton.BackColor = Theme.AboutFooterBg;
        _closeNavButton.Text = Strings.Get("SettingsClose");
        _closeNavButton.AccessibleName = Strings.Get("SettingsClose");
        _autosavePill.Invalidate();
        _closeNavButton.Invalidate();

        foreach (var (label, key) in _localizedLabels)
        {
            label.Text = Strings.Get(key);
            var tone = _labelTones[label];
            label.BackColor = _cardSurfaceControls.Contains(label) ? Theme.Surface : Theme.Bg;
            label.ForeColor = tone is LabelTone.SectionTitle or LabelTone.CardTitle or LabelTone.RowTitle
                ? Theme.Text
                : Theme.TextMuted;
        }

        _restoreSessionBtn.Checked = _settings.RestoreSession;
        _restoreSessionBtn.AccessibleName = Strings.Get("TitleRestoreSession");
        _restoreSessionBtn.BackColor = Theme.Surface;

        _rememberPosBtn.Checked = _settings.RememberPagePosition;
        _rememberPosBtn.AccessibleName = Strings.Get("TitleRememberPage");
        _rememberPosBtn.BackColor = Theme.Surface;

        _openSavedPageBtn.Checked = _settings.OpenSavedPageAfterSave;
        _openSavedPageBtn.AccessibleName = Strings.Get("TitleOpenSavedPage");
        _openSavedPageBtn.BackColor = Theme.Surface;

        _autoUpdateBtn.Checked = _settings.AutoCheckForUpdates;
        _autoUpdateBtn.AccessibleName = Strings.Get("TitleAutoUpdate");
        _autoUpdateBtn.BackColor = Theme.Surface;

        _showSuiteBtn.Checked = _settings.ShowSuiteRecommendations;
        _showSuiteBtn.AccessibleName = Strings.Get("TitleShowSuiteRecommendations");
        _showSuiteBtn.BackColor = Theme.Surface;

        var closeBehavior = CloseBehaviors.Normalize(_settings.CloseBehavior);
        var closeKeys = new[] { "CloseBehaviorAsk", "CloseBehaviorTray", "CloseBehaviorQuit" };
        for (var i = 0; i < _closeBehaviorButtons.Count; i++)
        {
            _closeBehaviorButtons[i].Text = Strings.Get(closeKeys[i]);
            _closeBehaviorButtons[i].IsActive = (string)_closeBehaviorButtons[i].Tag! == closeBehavior;
            _closeBehaviorButtons[i].BackColor = Theme.Surface;
            _closeBehaviorButtons[i].AccessibleName = _closeBehaviorButtons[i].Text;
            _closeBehaviorButtons[i].Invalidate();
        }

        var themeKeys = new[] { "ThemeDefault", "ThemeGray", "ThemeLight" };
        var themes = new[] { AppTheme.Default, AppTheme.Gray, AppTheme.Light };
        for (var i = 0; i < _themeCards.Count; i++)
        {
            _themeCards[i].CardText = Strings.Get(themeKeys[i]);
            _themeCards[i].IsActive = Theme.CurrentTheme == themes[i];
            _themeCards[i].BackColor = Theme.Surface;
            _themeCards[i].AccessibleName = _themeCards[i].CardText;
            _themeCards[i].Invalidate();
        }

        foreach (var tintCard in _tintCards)
        {
            var label = Strings.Get(AccentTints.LabelKey(tintCard.TintId));
            tintCard.IsActive = string.Equals(Theme.CurrentTint, tintCard.TintId, StringComparison.Ordinal);
            tintCard.BackColor = Theme.Surface;
            tintCard.AccessibleName = label;
            tintCard.Invalidate();
        }
        _intensitySlider.BackColor = Theme.Surface;
        _intensitySlider.Value = _intensityDraft;
        _intensitySlider.AccessibleName = Strings.Get("AccentIntensityLabel");
        _intensitySlider.AccessibleDescription = Strings.Get("AccentIntensityDesc");
        _intensitySlider.Invalidate();
        _intensityValueLabel.Text = $"{_intensityDraft}%";
        _intensityValueLabel.BackColor = Theme.Surface;
        _intensityValueLabel.ForeColor = Theme.TextMuted;
        _toolTip.RefreshLocalization();

        for (var i = 0; i < _langButtons.Count && i < Languages.All.Count; i++)
        {
            var language = Languages.All[i];
            _langButtons[i].Text = language.NativeName;
            _langButtons[i].Icon = Strings.Current.Equals(language) ? IconKind.Check : IconKind.None;
            _langButtons[i].IsActive = Strings.Current.Equals(language);
            _langButtons[i].BackColor = Theme.Surface;
            _langButtons[i].AccessibleName = language.NativeName;
            _langButtons[i].Invalidate();
        }

        foreach (var button in _cacheButtons)
        {
            if (button.Tag is int mb)
            {
                button.Text = Strings.Format("CacheMbFormat", mb);
                button.IsActive = _settings.RenderCacheBudgetMb == mb;
            }
            button.BackColor = Theme.Surface;
            button.AccessibleName = button.Text;
            button.Invalidate();
        }

        if (_activeSection == 3)
        {
            _isDefaultPdfCached ??= PdfAssociationService.IsDefaultPdfHandler();
        }
        var isDefaultPdf = _isDefaultPdfCached ?? false;
        _defaultPdfBtn.Text = isDefaultPdf ? Strings.Get("DefaultPdfActive") : Strings.Get("SetDefaultPdf");
        _defaultPdfBtn.Icon = isDefaultPdf ? IconKind.Check : IconKind.None;
        _defaultPdfBtn.IsActive = isDefaultPdf;
        _defaultPdfBtn.BackColor = Theme.Surface;
        _defaultPdfBtn.AccessibleName = _defaultPdfBtn.Text;
        _defaultPdfBtn.Invalidate();

        _defaultPdfHint.Text = Strings.Get("DefaultPdfSettingsHint");
        _defaultPdfHint.BackColor = Theme.Bg;
        _defaultPdfHint.ForeColor = Theme.TextMuted;
        _defaultPdfHintVisible = _activeSection == 3 && !_searchActive && _showDefaultPdfHint && !isDefaultPdf;
        _defaultPdfHint.Visible = _defaultPdfHintVisible;

        _welcomeGuideBtn.Text = Strings.Get("SettingsWelcomeGuideBtn");
        _welcomeGuideBtn.Icon = IconKind.BookOpen;
        _welcomeGuideBtn.BackColor = Theme.Surface;
        _welcomeGuideBtn.AccessibleName = _welcomeGuideBtn.Text;
        _welcomeGuideBtn.Invalidate();

        LayoutDynamicBodyControls();
        ApplySectionPositions();
        InvalidateBodyCache();

        _footerBar.AccessibleName = $"{Strings.Get("AppTitle")} · {Strings.Format("VersionLabel", AppVersion.Format())} · © CyberGems";
        _footerBar.Invalidate();

        if (_searchActive && SettingsSearch.Tokenize(_searchField.Text).Count > 0)
        {
            _searchResults = SettingsSearch.Filter(_searchField.Text, Strings.Get, ExtraSearchTexts);
            _searchResultsView.SetEntries(_searchResults);
            UpdateSearchResultStatus(announce: true);
        }
        UpdateSearchChrome();
        if (IsHandleCreated && Visible)
        {
            _header.Invalidate(true);
            _navPanel.Invalidate(true);
            _bodyPanel.Invalidate(true);
            _bodyScrollBar.Invalidate();
            _resultsPanel.Invalidate(true);
            Invalidate();
        }
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        if (!_hasActivatedOnce)
        {
            _hasActivatedOnce = true;
            return;
        }
        if (_activeSection == 3)
        {
            _isDefaultPdfCached = null;
        }
        RefreshContent();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (_intensityDraft != _settings.ColorIntensity)
        {
            var value = AccentTints.NormalizeIntensity(_intensityDraft);
            _settings.ColorIntensity = value;
            if (_onIntensityChanged is not null)
            {
                _onIntensityChanged(value);
            }
            else
            {
                Theme.Apply(Theme.CurrentTheme, Theme.CurrentTint, value);
                _onSettingsSaved();
            }
        }
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _savePulseTimer.Stop();
            _savePulseTimer.Dispose();
            InvalidateBodyCache();
            _toolTip.Dispose();
            foreach (var label in _paintedBodyLabels)
            {
                label.Dispose();
            }
            _paintedBodyLabels.Clear();
            DisposeFonts();
            UncloakIfNeeded();
        }
        base.Dispose(disposing);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if ((e.KeyCode is Keys.Escape or Keys.Enter) && HandleDialogKeyDown(e.KeyCode))
        {
            e.Handled = true;
            e.SuppressKeyPress = true;
        }
        base.OnKeyDown(e);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (HandleCommandKey(keyData))
        {
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    internal bool HandleCommandKey(Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.F))
        {
            FocusSearch();
            return true;
        }

        if (_searchActive)
        {
            if (keyData == Keys.Down)
            {
                _searchResultsView.MoveSelection(1);
                return true;
            }
            if (keyData == Keys.Up)
            {
                _searchResultsView.MoveSelection(-1);
                return true;
            }
            if (keyData == Keys.Enter)
            {
                ActivateSelectedSearchResult();
                return true;
            }
        }

        return false;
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

    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpNoRedraw = 0x0008;
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpNoCopyBits = 0x0100;
    private const uint RdwInvalidate = 0x0001;
    private const uint RdwAllChildren = 0x0080;
    private const uint RdwUpdateNow = 0x0100;

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessage(IntPtr hWnd, int message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RedrawWindow(IntPtr hWnd, IntPtr lprcUpdate, IntPtr hrgnUpdate, uint flags);

    [DllImport("user32.dll")]
    private static extern IntPtr BeginDeferWindowPos(int numWindows);

    [DllImport("user32.dll")]
    private static extern IntPtr DeferWindowPos(
        IntPtr hWinPosInfo,
        IntPtr hWnd,
        IntPtr hWndInsertAfter,
        int x,
        int y,
        int cx,
        int cy,
        uint flags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EndDeferWindowPos(IntPtr hWinPosInfo);

    // --- Styled modal sub-controls ------------------------------------------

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

    private sealed class NavItemButton : Control
    {
        private readonly IconKind _icon;
        private bool _hovered;
        private bool _pressed;
        private bool _active;

        public NavItemButton(IconKind icon)
        {
            _icon = icon;
            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw
                | ControlStyles.UserPaint
                | ControlStyles.Selectable,
                true);
            TabStop = true;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.PageTab;
        }

        public float ScaleFactor { get; set; } = 1f;

        public bool IsActive
        {
            get => _active;
            set { if (_active != value) { _active = value; Invalidate(); } }
        }

        private int S(int px) => (int)Math.Round(px * (ScaleFactor > 0f ? ScaleFactor : 1f));

        protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hovered = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _pressed = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { if (e.Button == MouseButtons.Left && _pressed) { _pressed = false; Invalidate(); } base.OnMouseUp(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode is Keys.Enter or Keys.Space)
            {
                e.Handled = true;
                OnClick(EventArgs.Empty);
                return;
            }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            ThemePainter.PrepareHighQuality(g);
            g.Clear(BackColor);

            var rect = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
            var radius = S(8);
            if (_active)
            {
                ThemePainter.FillRounded(g, rect, radius, Theme.ModalAccentBadgeFill);
                ThemePainter.DrawRounded(g, rect, radius, Theme.ModalAccentBadgeBorder, 1f);
                var barH = Math.Max(10, Height - S(16));
                var barRect = new Rectangle(S(4), (Height - barH) / 2, Math.Max(2, S(3)), barH);
                ThemePainter.FillRounded(g, barRect, barRect.Width / 2, Theme.CurrentTheme == AppTheme.Gray ? Theme.Text : Theme.Accent);
            }
            else if (_hovered || _pressed)
            {
                ThemePainter.FillRounded(g, rect, radius, _pressed ? Theme.Pressed : Theme.Hover);
            }

            if (Focused && ShowFocusCues)
            {
                ThemePainter.DrawRounded(g, Rectangle.Inflate(rect, -1, -1), radius, Theme.Accent, 1.5f);
            }

            var accentInk = Theme.CurrentTheme == AppTheme.Gray ? Theme.Text : Theme.Accent;
            var iconInk = _active ? accentInk : (_hovered ? Theme.Text : Theme.TextMuted);
            var textInk = _active ? Theme.Text : (_hovered ? Theme.Text : Theme.TextMuted);
            var iconSize = S(16);
            var iconRect = new Rectangle(S(14), (Height - iconSize) / 2, iconSize, iconSize);
            Icons.Draw(g, _icon, iconRect, iconInk, 1.45f);

            var textX = iconRect.Right + S(10);
            var textRect = new Rectangle(textX, 0, Math.Max(1, Width - textX - S(8)), Height);
            using var drawFont = _active ? new Font(Font, FontStyle.Bold) : null;
            TextRenderer.DrawText(
                g,
                Text,
                drawFont ?? Font,
                textRect,
                textInk,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }
    }

    internal sealed class SettingsToggleSwitch : Control
    {
        private bool _checked;
        private bool _hovered;
        private bool _pressed;

        public SettingsToggleSwitch()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw
                | ControlStyles.UserPaint
                | ControlStyles.Selectable,
                true);
            TabStop = true;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.CheckButton;
        }

        public float ScaleFactor { get; set; } = 1f;

        public bool Checked
        {
            get => _checked;
            set { if (_checked != value) { _checked = value; Invalidate(); } }
        }

        private int S(int px) => Math.Max(1, (int)Math.Round(px * (ScaleFactor > 0f ? ScaleFactor : 1f)));

        public void PerformClick()
        {
            if (Enabled)
            {
                OnClick(EventArgs.Empty);
            }
        }

        protected override AccessibleObject CreateAccessibilityInstance()
            => new ToggleAccessibleObject(this);

        protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hovered = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _pressed = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { if (e.Button == MouseButtons.Left && _pressed) { _pressed = false; Invalidate(); } base.OnMouseUp(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode is Keys.Space or Keys.Enter)
            {
                e.Handled = true;
                PerformClick();
                return;
            }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            ThemePainter.PrepareHighQuality(g);
            g.Clear(BackColor);

            // Suite toggle dimensions match CyberNotes .custom-switch (44x24 pill
            // with 18x18 circular thumb), leaving a small outer margin for glow.
            var padOuter = S(3);
            var pill = new Rectangle(
                padOuter,
                padOuter,
                Math.Max(12, Width - padOuter * 2),
                Math.Max(12, Height - padOuter * 2));
            var radius = pill.Height / 2;

            if (_checked)
            {
                var glow = Theme.SwitchOnGlow;
                if (glow.A > 0)
                {
                    ThemePainter.FillRounded(g, Rectangle.Inflate(pill, S(3), S(3)), radius + S(3), Color.FromArgb(glow.A / 2, glow));
                    ThemePainter.FillRounded(g, Rectangle.Inflate(pill, S(2), S(2)), radius + S(2), glow);
                }

                var fill = _pressed
                    ? Theme.Blend(Theme.Accent, Color.Black, 0.12)
                    : _hovered ? Theme.Blend(Theme.Accent, Color.White, 0.08) : Theme.Accent;
                ThemePainter.FillRounded(g, pill, radius, fill);
            }
            else
            {
                var fill = _pressed
                    ? Theme.Blend(Theme.SwitchOffBg, Color.Black, 0.10)
                    : _hovered ? Theme.Blend(Theme.SwitchOffBg, Color.White, 0.08) : Theme.SwitchOffBg;
                ThemePainter.FillRounded(g, pill, radius, fill);
                if (Theme.SwitchOffBorder.A > 0)
                {
                    ThemePainter.DrawRounded(g, pill, radius, Theme.SwitchOffBorder, 1f);
                }
            }

            var thumbInset = S(3);
            var thumbSize = Math.Max(8, pill.Height - thumbInset * 2);
            var thumbX = _checked ? pill.Right - thumbInset - thumbSize : pill.Left + thumbInset;
            var thumbY = pill.Top + (pill.Height - thumbSize) / 2;
            var thumbRect = new Rectangle(thumbX, thumbY, thumbSize, thumbSize);

            // Soft drop shadow under thumb.
            using (var shadowBrush = new SolidBrush(Color.FromArgb(64, 0, 0, 0)))
            {
                g.FillEllipse(shadowBrush, thumbRect.X, thumbRect.Y + 1, thumbRect.Width, thumbRect.Height);
            }

            using (var thumbBrush = new SolidBrush(_checked ? Theme.SwitchOnThumb : Theme.SwitchOffThumb))
            {
                g.FillEllipse(thumbBrush, thumbRect);
            }

            if (_checked)
            {
                // Draw the suite checkmark centered inside the white thumb.
                var state = g.Save();
                var checkSize = thumbSize * 0.67f;
                var checkX = thumbRect.X + (thumbRect.Width - checkSize) / 2f;
                var checkY = thumbRect.Y + (thumbRect.Height - checkSize) / 2f;
                g.TranslateTransform(checkX, checkY);
                g.ScaleTransform(checkSize / 16f, checkSize / 16f);
                using var checkPen = new Pen(Theme.SwitchOnCheck, 2.0f)
                {
                    StartCap = LineCap.Round,
                    EndCap = LineCap.Round,
                    LineJoin = LineJoin.Round,
                };
                g.DrawLines(checkPen, [new PointF(3.2f, 8.35f), new PointF(6.45f, 11.45f), new PointF(12.8f, 4.7f)]);
                g.Restore(state);
            }

            if (Focused && ShowFocusCues)
            {
                ThemePainter.DrawRounded(g, Rectangle.Inflate(pill, S(2), S(2)), radius + S(2), Theme.Accent, 1.5f);
            }
        }

        private sealed class ToggleAccessibleObject : ControlAccessibleObject
        {
            private readonly SettingsToggleSwitch _owner;

            public ToggleAccessibleObject(SettingsToggleSwitch owner) : base(owner) => _owner = owner;

            public override AccessibleRole Role => AccessibleRole.CheckButton;

            public override AccessibleStates State =>
                base.State | (_owner.Checked ? AccessibleStates.Checked : AccessibleStates.None);

            public override void DoDefaultAction() => _owner.PerformClick();
        }
    }

    private sealed class OptionPillButton : Control
    {
        private bool _hovered;
        private bool _pressed;
        private bool _active;

        public OptionPillButton()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw
                | ControlStyles.UserPaint
                | ControlStyles.Selectable,
                true);
            TabStop = true;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.PushButton;
        }

        public float ScaleFactor { get; set; } = 1f;

        public IconKind Icon { get; set; } = IconKind.None;

        public bool IsActive
        {
            get => _active;
            set { if (_active != value) { _active = value; Invalidate(); } }
        }

        public int MeasurePreferredWidth(float scale)
        {
            var s = scale > 0f ? scale : 1f;
            var iconW = Icon == IconKind.None ? 0 : (int)Math.Round(14 * s) + (int)Math.Round(6 * s);
            const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
            var textW = TextRenderer.MeasureText(Text ?? string.Empty, Font, Size.Empty, flags).Width;
            return textW + iconW + (int)Math.Round(26 * s);
        }

        public void PerformClick()
        {
            if (Enabled)
            {
                OnClick(EventArgs.Empty);
            }
        }

        private int S(int px) => (int)Math.Round(px * (ScaleFactor > 0f ? ScaleFactor : 1f));

        protected override AccessibleObject CreateAccessibilityInstance()
            => new PickerAccessibleObject(this, AccessibleRole.PushButton, PerformClick);

        protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hovered = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _pressed = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { if (e.Button == MouseButtons.Left && _pressed) { _pressed = false; Invalidate(); } base.OnMouseUp(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode is Keys.Enter or Keys.Space)
            {
                e.Handled = true;
                PerformClick();
                return;
            }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            ThemePainter.PrepareHighQuality(g);
            g.Clear(BackColor);

            var rect = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
            var radius = S(8);
            var fill = _active
                ? Theme.ModalAccentBadgeFill
                : _pressed ? Theme.Pressed : _hovered ? Theme.Hover : Theme.SurfaceAlt;
            var border = _active
                ? (Theme.CurrentTheme == AppTheme.Gray ? Theme.Text : Theme.Accent)
                : _hovered ? Theme.BorderStrong : Theme.Border;
            var ink = _active
                ? Theme.Text
                : _hovered ? Theme.Text : Theme.TextMuted;

            ThemePainter.FillRounded(g, rect, radius, fill);
            ThemePainter.DrawRounded(g, rect, radius, border, _active ? 1.4f : 1f);
            if (Focused && ShowFocusCues)
            {
                ThemePainter.DrawRounded(g, Rectangle.Inflate(rect, -2, -2), Math.Max(2, radius - 2), Theme.Accent, 1.4f);
            }

            const TextFormatFlags flags =
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            if (Icon != IconKind.None)
            {
                var iconSize = S(14);
                var gap = S(6);
                var textSize = TextRenderer.MeasureText(g, Text, Font, new Size(int.MaxValue, int.MaxValue), flags);
                var totalW = Math.Min(Width - S(16), iconSize + gap + textSize.Width);
                var startX = Math.Max(S(10), (Width - totalW) / 2);
                var iconInk = _active ? (Theme.CurrentTheme == AppTheme.Gray ? Theme.Text : Theme.Accent) : ink;
                Icons.Draw(g, Icon, new Rectangle(startX, (Height - iconSize) / 2, iconSize, iconSize), iconInk, 1.5f);
                var textRect = new Rectangle(startX + iconSize + gap, 0, Math.Max(1, Width - (startX + iconSize + gap) - S(8)), Height);
                TextRenderer.DrawText(g, Text, Font, textRect, ink, flags);
            }
            else
            {
                var textRect = new Rectangle(S(8), 0, Math.Max(1, Width - S(16)), Height);
                TextRenderer.DrawText(
                    g,
                    Text,
                    Font,
                    textRect,
                    ink,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        }
    }
}
