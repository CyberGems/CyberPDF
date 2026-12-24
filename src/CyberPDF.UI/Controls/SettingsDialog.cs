using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms.Automation;
using CyberPDF.Common.I18n;
using CyberPDF.Common.Settings;
using CyberPDF.UI.Services;
using CyberPDF.UI.Theming;

namespace CyberPDF.UI.Controls;

/// <summary>
/// Suite-style settings modal: header with title and close button, left
/// navigation over four sections, described rows with instant-apply controls,
/// an autosave pill and a brand footer that opens About. Theme and language
/// changes apply immediately to the running window. Layout is authored at
/// 96 DPI and WinForms scales it, exactly like MainWindow; the DPI scale
/// factor is only read at paint time. Rows sit directly on the scrolling
/// body (no nested panels) and carry their section index in <c>Tag</c>,
/// because WinForms DPI scaling of hidden nested panels is unreliable.
/// </summary>
public sealed class SettingsDialog : Form
{
    private const int DesignWidth = 840;
    private const int DesignHeight = 580;
    private const int NavWidth = 178;
    private const int BodyPaddingX = 24;
    private const int SectionCount = 4;
    private const int SectionIntroHeight = 56;
    private const int SearchFieldWidth = 280;
    private const int SearchFieldHeight = 32;

    private static readonly int[] CacheBudgets = [64, 128, 256, 512];

    private readonly AppSettings _settings;
    private readonly Action<AppTheme> _onThemeChanged;
    private readonly Action<string> _onTintChanged;
    private readonly Action<Lang> _onLanguageChanged;
    private readonly Action _onSettingsSaved;
    private readonly Action? _onAboutRequested;

    private readonly BufferedPanel _header = new();
    private readonly Label _titleLabel = new();
    private readonly Label _subtitleLabel = new();
    private readonly ToolButton _closeButton = new();
    private readonly BufferedPanel _searchHost = new();
    private readonly UndoableTextBox _searchField = new();
    private readonly ToolButton _searchClearButton = new();

    private readonly BufferedPanel _navPanel = new();
    private readonly List<ToolButton> _navButtons = new();
    private readonly BufferedPanel _autosavePill = new();
    private readonly ToolButton _closeNavButton = new();

    private readonly BufferedPanel _bodyPanel = new();
    private readonly BufferedPanel _resultsPanel = new();
    private readonly Label _searchStatusLabel = new();
    private readonly Label _searchEmptyLabel = new();
    private readonly SettingsSearchResultsView _searchResultsView = new();

    private readonly ToolButton _restoreSessionBtn = new();
    private readonly ToolButton _rememberPosBtn = new();
    private readonly ToolButton _autoUpdateBtn = new();
    private readonly ToolButton _showSuiteBtn = new();
    private readonly List<ToolButton> _closeBehaviorButtons = new();
    private readonly ThemedToolTip _toolTip = new();
    private readonly HashSet<Control> _appearanceCardControls = new();
    private readonly List<ThemeCard> _themeCards = new();
    private readonly List<TintSwatch> _tintCards = new();
    private int _appearanceCardLeft;
    private int _appearanceCardWidth;
    private int _appearanceDividerY;
    private const int AppearanceThemeCardsOffset = 60;
    private const int AppearanceCardBottomPad = 16;
    private readonly List<ToolButton> _langButtons = new();
    private readonly List<ToolButton> _cacheButtons = new();
    private readonly ToolButton _defaultPdfBtn = new();
    private readonly Label _defaultPdfHint = new();
    private readonly ToolButton _welcomeGuideBtn = new();
    private readonly BufferedPanel _footerBar = new();

    /// <summary>Row labels keyed by string id, so a language change relabels every section.</summary>
    private readonly List<(Label Label, string Key)> _localizedLabels = new();

    /// <summary>Section index per row control; Tag stays free for control-specific state.</summary>
    private readonly Dictionary<Control, int> _sectionOf = new();
    private bool _showDefaultPdfHint;
    private int _activeSection;
    private bool _cloaked;
    private bool _hasActivatedOnce;
    private bool _initialFocusQueued;
    private bool _searchActive;
    private bool _suppressSearchEvents;
    private int _sectionBeforeSearch;
    private Point _bodyScrollBeforeSearch;
    private IReadOnlyList<SettingsSearchEntry> _searchResults = Array.Empty<SettingsSearchEntry>();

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
        Action? onAboutRequested = null)
    {
        _settings = settings;
        _onThemeChanged = onThemeChanged;
        _onTintChanged = onTintChanged;
        _onLanguageChanged = onLanguageChanged;
        _onSettingsSaved = onSettingsSaved;
        _onAboutRequested = onAboutRequested;

        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        MaximizeBox = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96f, 96f);
        Font = new Font("Segoe UI", 9f, FontStyle.Regular, GraphicsUnit.Point);
        DoubleBuffered = true;
        SetStyle(
            ControlStyles.AllPaintingInWmPaint
            | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.UserPaint,
            true);
        KeyPreview = true;

        ClientSize = new Size(DesignWidth, DesignHeight);

        SuspendLayout();
        BuildHeader();
        BuildNav();
        BuildBody();
        BuildResults();
        BuildFooter();

        Controls.Add(_bodyPanel);
        Controls.Add(_resultsPanel);
        Controls.Add(_navPanel);
        Controls.Add(_header);
        Controls.Add(_footerBar);

        SelectSection(0);
        RefreshContent();
        ResumeLayout(false);
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            // Fixed-size dialog: clip children and composite off-screen so first-open
            // layout and section controls never paint progressively.
            cp.Style |= 0x02000000;
            cp.ExStyle |= 0x02000000;
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        DwmWindow.TrySetTransitionsForcedDisabled(Handle, disabled: true);
        _cloaked = DwmWindow.TrySetCloaked(Handle, true);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        try
        {
            PerformLayout();
            LayoutCloseBehaviorButtons(DeviceDpi <= 0 ? 1f : DeviceDpi / 96f);
            Invalidate(true);
            Update();
            DwmWindow.Flush();
        }
        finally
        {
            UncloakIfNeeded();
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

    private void UncloakIfNeeded()
    {
        if (_cloaked && IsHandleCreated && !IsDisposed)
        {
            DwmWindow.TrySetCloaked(Handle, false);
        }
        _cloaked = false;
    }

    // --- Construction -------------------------------------------------------

    private void BuildHeader()
    {
        _header.Dock = DockStyle.Top;
        _header.Height = 58;
        _header.Padding = new Padding(0, 0, 0, 1);
        _header.MouseDown += TitleBarMouseDown;
        _header.Paint += (_, e) =>
        {
            var scale = DeviceDpi <= 0 ? 1f : DeviceDpi / 96f;
            var iconSize = Math.Max(12, (int)Math.Round(18 * scale));
            var bounds = new Rectangle(18, (_header.Height - iconSize) / 2, iconSize, iconSize);
            Icons.Draw(e.Graphics, IconKind.Settings, bounds, Theme.Accent, 1.45f);
            using var pen = new Pen(Theme.Border);
            e.Graphics.DrawLine(pen, 0, _header.Height - 1, _header.Width, _header.Height - 1);
        };

        var titleWidth = DesignWidth - 42 - 12 - SearchFieldWidth - 16 - 46;
        _titleLabel.AutoSize = false;
        _titleLabel.BackColor = Theme.Surface;
        _titleLabel.TextAlign = ContentAlignment.MiddleLeft;
        _titleLabel.Font = new Font("Segoe UI", 11.5f, FontStyle.Bold, GraphicsUnit.Point);
        _titleLabel.Bounds = new Rectangle(46, 9, titleWidth, 22);
        _titleLabel.MouseDown += TitleBarMouseDown;

        _subtitleLabel.AutoSize = false;
        _subtitleLabel.BackColor = Theme.Surface;
        _subtitleLabel.TextAlign = ContentAlignment.MiddleLeft;
        _subtitleLabel.Font = new Font("Segoe UI", 8.25f, FontStyle.Regular, GraphicsUnit.Point);
        _subtitleLabel.Bounds = new Rectangle(46, 32, titleWidth, 18);
        _subtitleLabel.MouseDown += TitleBarMouseDown;

        _closeButton.Icon = IconKind.Close;
        _closeButton.Dock = DockStyle.Right;
        _closeButton.Width = 42;
        _closeButton.BackColor = Theme.Surface;
        _closeButton.IsWindowChrome = true;
        _closeButton.CornerRadius = 0;
        _closeButton.IsDanger = true;
        _closeButton.Click += (_, _) => Close();

        _header.Controls.Add(_titleLabel);
        _header.Controls.Add(_subtitleLabel);
        _header.Controls.Add(_closeButton);
        BuildHeaderSearch();
    }

    private void BuildHeaderSearch()
    {
        _searchHost.Name = "SettingsSearchHost";
        _searchHost.BackColor = Theme.Canvas;
        _searchHost.Bounds = new Rectangle(
            DesignWidth - 42 - 12 - SearchFieldWidth,
            (58 - SearchFieldHeight) / 2,
            SearchFieldWidth,
            SearchFieldHeight);
        _searchHost.Padding = new Padding(30, 6, 30, 5);
        _searchHost.Paint += (_, e) =>
        {
            var g = e.Graphics;
            ThemePainter.PrepareHighQuality(g);
            var focused = _searchField.Focused;
            var rect = new Rectangle(0, 0, _searchHost.Width - 1, _searchHost.Height - 1);
            ThemePainter.FillRounded(g, rect, 8, Theme.Canvas);
            ThemePainter.DrawRounded(g, rect, 8, focused ? Theme.Accent : Theme.Border, focused ? 1.5f : 1f);

            var scale = DeviceDpi <= 0 ? 1f : DeviceDpi / 96f;
            var iconSize = Math.Max(12, (int)Math.Round(15 * scale));
            var iconRect = new Rectangle(
                (int)Math.Round(10 * scale),
                (_searchHost.Height - iconSize) / 2,
                iconSize,
                iconSize);
            Icons.Draw(g, IconKind.Search, iconRect, focused ? Theme.Accent : Theme.TextMuted, 1.45f);
        };
        _searchHost.Click += (_, _) => FocusSearch();

        _searchField.Name = "SettingsSearchField";
        _searchField.BorderStyle = BorderStyle.None;
        _searchField.BackColor = Theme.Canvas;
        _searchField.ForeColor = Theme.Text;
        _searchField.Font = new Font("Segoe UI", 9f, FontStyle.Regular, GraphicsUnit.Point);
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
        _searchClearButton.Icon = IconKind.Close;
        _searchClearButton.ShowBorder = false;
        _searchClearButton.CornerRadius = 4;
        _searchClearButton.BackColor = Theme.Canvas;
        _searchClearButton.TabStop = false;
        _searchClearButton.Visible = false;
        _searchClearButton.Bounds = new Rectangle(SearchFieldWidth - 26, 5, 22, 22);
        _searchClearButton.Click += (_, _) => ClearSearch(focusField: true);

        _searchHost.Controls.Add(_searchField);
        _searchHost.Controls.Add(_searchClearButton);
        _header.Controls.Add(_searchHost);
    }

    private void BuildNav()
    {
        _navPanel.Dock = DockStyle.Left;
        _navPanel.Width = NavWidth;
        _navPanel.Padding = new Padding(0, 0, 1, 0);
        _navPanel.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.Border);
            e.Graphics.DrawLine(pen, _navPanel.Width - 1, 0, _navPanel.Width - 1, _navPanel.Height);
        };
        // The docked height is only known once layout runs, so the footer is
        // positioned from the bottom on every resize instead of at build time.
        _navPanel.Resize += (_, _) => PositionNavFooter();

        var kinds = new[] { IconKind.Sliders, IconKind.Palette, IconKind.Gauge, IconKind.Shield };
        for (var i = 0; i < kinds.Length; i++)
        {
            var button = new ToolButton
            {
                Icon = kinds[i],
                ShowBorder = false,
                BackColor = Theme.Surface,
                Bounds = new Rectangle(10, 12 + i * 40, NavWidth - 20, 34),
            };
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

        _autosavePill.Bounds = new Rectangle(10, 0, NavWidth - 20, 24);
        _autosavePill.BackColor = Theme.Surface;
        _autosavePill.Paint += RenderAutosavePill;

        _closeNavButton.ShowBorder = true;
        _closeNavButton.BackColor = Theme.Surface;
        _closeNavButton.Bounds = new Rectangle(10, 0, NavWidth - 20, 32);
        _closeNavButton.Click += (_, _) => Close();

        _navPanel.Controls.Add(_autosavePill);
        _navPanel.Controls.Add(_closeNavButton);
    }

    private void PositionNavFooter()
    {
        _autosavePill.Top = _navPanel.Height - 78;
        _closeNavButton.Top = _navPanel.Height - 44;
    }

    private void BuildBody()
    {
        _bodyPanel.Dock = DockStyle.Fill;
        _bodyPanel.Size = new Size(DesignWidth - NavWidth, DesignHeight);
        _bodyPanel.AutoScroll = true;
        _bodyPanel.Padding = new Padding(BodyPaddingX, 20, BodyPaddingX, 16);
        _bodyPanel.SizeChanged += (_, _) => LayoutCloseBehaviorButtons(DeviceDpi <= 0 ? 1f : DeviceDpi / 96f);
        _bodyPanel.Paint += RenderBodyPanel;

        var width = DesignWidth - NavWidth - BodyPaddingX * 2;
        BuildGeneralSection(width);
        BuildAppearanceSection(width);
        BuildPerformanceSection(width);
        BuildSystemSection(width);

        AddSectionIntro(0, "SettingsNavGeneral", "SettingsNavGeneralDesc", width);
        AddSectionIntro(1, "SettingsNavAppearance", "SettingsNavAppearanceDesc", width);
        AddSectionIntro(2, "SettingsNavPerformance", "SettingsNavPerformanceDesc", width);
        AddSectionIntro(3, "SettingsNavSystem", "SettingsNavSystemDesc", width);
    }

    private void BuildResults()
    {
        _resultsPanel.Name = "SettingsSearchResultsPanel";
        _resultsPanel.Dock = DockStyle.Fill;
        _resultsPanel.BackColor = Theme.Bg;
        _resultsPanel.Padding = new Padding(BodyPaddingX, 20, BodyPaddingX, 16);
        _resultsPanel.Visible = false;

        _searchStatusLabel.Name = "SettingsSearchStatus";
        _searchStatusLabel.Dock = DockStyle.Top;
        _searchStatusLabel.Height = 22;
        _searchStatusLabel.AutoSize = false;
        _searchStatusLabel.AutoEllipsis = true;
        _searchStatusLabel.TextAlign = ContentAlignment.MiddleLeft;
        _searchStatusLabel.Font = new Font("Segoe UI", 8.25f, FontStyle.Regular, GraphicsUnit.Point);
        _searchStatusLabel.BackColor = Theme.Bg;
        _searchStatusLabel.ForeColor = Theme.TextMuted;
        _searchStatusLabel.LiveSetting = AutomationLiveSetting.Polite;

        _searchEmptyLabel.Name = "SettingsSearchEmpty";
        _searchEmptyLabel.Dock = DockStyle.Fill;
        _searchEmptyLabel.AutoSize = false;
        _searchEmptyLabel.TextAlign = ContentAlignment.MiddleCenter;
        _searchEmptyLabel.Font = new Font("Segoe UI", 9f, FontStyle.Regular, GraphicsUnit.Point);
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

    private void AddToSection(Control control, int section)
    {
        _sectionOf[control] = section;
        _bodyPanel.Controls.Add(control);
    }

    /// <summary>
    /// Draws the shared appearance card behind the theme and tint controls. It
    /// lives on the scrolling body because the pickers are direct children of
    /// that body, so DPI scaling and scrolling stay uniform with every other row.
    /// </summary>
    private void RenderBodyPanel(object? sender, PaintEventArgs e)
    {
        if (_activeSection != 1 || _searchActive || _themeCards.Count == 0 || _tintCards.Count == 0)
        {
            return;
        }

        var firstCard = _themeCards[0];
        var lastSwatch = _tintCards.OrderByDescending(swatch => swatch.Bottom).First();
        var cardTop = firstCard.Top - AppearanceThemeCardsOffset;
        var cardBottom = lastSwatch.Bottom + AppearanceCardBottomPad;
        var bounds = new Rectangle(
            _appearanceCardLeft,
            cardTop,
            _appearanceCardWidth,
            Math.Max(1, cardBottom - cardTop));
        PickerCardPainter.Paint(e.Graphics, bounds, cardTop + _appearanceDividerY);
    }

    /// <summary>
    /// Title and one-line purpose at the top of a section. Rows are authored
    /// with absolute offsets, so every control already assigned to the section
    /// moves down by <see cref="SectionIntroHeight"/> first.
    /// </summary>
    private void AddSectionIntro(int section, string titleKey, string descKey, int width)
    {
        var owned = new List<Control>();
        foreach (var pair in _sectionOf)
        {
            if (pair.Value == section)
            {
                owned.Add(pair.Key);
            }
        }
        foreach (var control in owned)
        {
            control.Top += SectionIntroHeight;
        }

        var title = new Label
        {
            AutoSize = false,
            AutoEllipsis = true,
            TextAlign = ContentAlignment.MiddleLeft,
            BackColor = Theme.Bg,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold, GraphicsUnit.Point),
            ForeColor = Theme.Accent,
            Bounds = new Rectangle(0, 0, width, 24),
        };
        var desc = new Label
        {
            AutoSize = false,
            AutoEllipsis = true,
            TextAlign = ContentAlignment.MiddleLeft,
            BackColor = Theme.Bg,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Regular, GraphicsUnit.Point),
            ForeColor = Theme.TextMuted,
            Bounds = new Rectangle(0, 24, width, 18),
        };
        _localizedLabels.Add((title, titleKey));
        _localizedLabels.Add((desc, descKey));
        AddToSection(title, section);
        AddToSection(desc, section);
    }

    private void BuildGeneralSection(int width)
    {
        _restoreSessionBtn.Click += (_, _) =>
        {
            _settings.RestoreSession = !_settings.RestoreSession;
            _onSettingsSaved();
            RefreshContent();
        };
        AddToggleRow(_restoreSessionBtn, "TitleRestoreSession", "RestoreSessionDesc", width, 0, section: 0);

        _rememberPosBtn.Click += (_, _) =>
        {
            _settings.RememberPagePosition = !_settings.RememberPagePosition;
            _onSettingsSaved();
            RefreshContent();
        };
        AddToggleRow(_rememberPosBtn, "TitleRememberPage", "RememberPagePositionDesc", width, 58, section: 0);

        BeginGroupRow();
        var behaviors = new[] { CloseBehaviors.Ask, CloseBehaviors.Tray, CloseBehaviors.Quit };
        foreach (var behavior in behaviors)
        {
            var button = new ToolButton { ShowBorder = true, Tag = behavior };
            var current = behavior;
            button.Click += (_, _) =>
            {
                _settings.CloseBehavior = CloseBehaviors.Normalize(current);
                _onSettingsSaved();
                RefreshContent();
            };
            AddGroupRowControl(button, 142, 116 + 44, section: 0);
            _closeBehaviorButtons.Add(button);
        }
        AddRowLabels("CloseBehaviorLabel", "CloseBehaviorDesc", width, 116, section: 0);

        _autoUpdateBtn.Click += (_, _) =>
        {
            _settings.AutoCheckForUpdates = !_settings.AutoCheckForUpdates;
            _onSettingsSaved();
            RefreshContent();
        };
        AddToggleRow(_autoUpdateBtn, "TitleAutoUpdate", "AutoUpdateDesc", width, 204, section: 0);

        _showSuiteBtn.Click += (_, _) =>
        {
            _settings.ShowSuiteRecommendations = !_settings.ShowSuiteRecommendations;
            _onSettingsSaved();
            RefreshContent();
        };
        AddToggleRow(_showSuiteBtn, "TitleShowSuiteRecommendations", "ShowSuiteRecommendationsDesc", width, 264, section: 0);

        AddRowLabels("SettingsWelcomeGuideTitle", "SettingsWelcomeGuideDesc", width, 322, section: 0);
        BeginGroupRow();
        _welcomeGuideBtn.ShowBorder = true;
        _welcomeGuideBtn.Click += (_, _) =>
        {
            ReplayOnboardingRequested = true;
            Close();
        };
        AddGroupRowControl(_welcomeGuideBtn, 210, 322 + 44, section: 0);
    }

    private void BuildAppearanceSection(int width)
    {
        const int cardPad = 16;
        const int themeCardWidth = 160;
        const int themeGap = 12;
        const int swatchSize = 32;
        const int swatchGap = 10;
        var themeCardHeight = ThemeCard.HeightFor(themeCardWidth);
        var themeCardsWidth = 3 * themeCardWidth + 2 * themeGap;
        var themeStartX = (width - themeCardsWidth) / 2;
        const int cardsY = 60;
        var dividerY = cardsY + themeCardHeight + 14;
        const int tintTitleOffset = 14;
        const int descHeight = 18;
        const int descGap = 20;
        const int swatchOffset = 12;
        var tintTitleY = dividerY + tintTitleOffset;
        var tintDescY = tintTitleY + descGap;
        var swatchY = tintDescY + descHeight + swatchOffset;
        var cardHeight = swatchY + swatchSize + cardPad;

        _appearanceCardLeft = 0;
        _appearanceCardWidth = width;
        _appearanceDividerY = dividerY;

        var themeLabels = AddPickerLabels("Theme", "ThemeDesc", cardPad, 14, width - cardPad * 2, 1);
        _appearanceCardControls.Add(themeLabels.Title);
        _appearanceCardControls.Add(themeLabels.Desc);

        var themes = new[] { AppTheme.Default, AppTheme.Gray, AppTheme.Light };
        for (var i = 0; i < themes.Length; i++)
        {
            var card = new ThemeCard(themes[i]);
            var theme = themes[i];
            card.Click += (_, _) => SelectTheme(theme);
            card.Size = new Size(themeCardWidth, themeCardHeight);
            card.Location = new Point(themeStartX + i * (themeCardWidth + themeGap), cardsY);
            AddAppearanceControl(card, 1);
            _themeCards.Add(card);
        }

        var tintLabels = AddPickerLabels("AccentTint", "AccentTintDesc", cardPad, tintTitleY, width - cardPad * 2, 1);
        _appearanceCardControls.Add(tintLabels.Title);
        _appearanceCardControls.Add(tintLabels.Desc);

        var swatchTotal = AccentTints.All.Count * swatchSize
            + (AccentTints.All.Count - 1) * swatchGap;
        var swatchStartX = (width - swatchTotal) / 2;
        for (var i = 0; i < AccentTints.All.Count; i++)
        {
            var tintId = AccentTints.All[i];
            var swatch = new TintSwatch(tintId)
            {
                Size = new Size(swatchSize, swatchSize),
                Location = new Point(swatchStartX + i * (swatchSize + swatchGap), swatchY),
            };
            swatch.Click += (_, _) => SelectTint(tintId);
            _toolTip.Attach(swatch, () => Strings.Get(AccentTints.LabelKey(tintId)), null);
            AddAppearanceControl(swatch, 1);
            _tintCards.Add(swatch);
        }

        AddRowLabels("Language", "LanguageDesc", width, cardHeight + 18, section: 1);
        // Six languages, laid out in two rows of three so the longest native
        // names (Português (Brasil)) fit without clipping at 96 DPI.
        var languageWidth = (width - 16) / 3;
        for (var i = 0; i < Languages.All.Count; i++)
        {
            var language = Languages.All[i];
            var button = new ToolButton { ShowBorder = true, CornerRadius = 8 };
            button.Click += (_, _) => SelectLanguage(language);
            var row = i / 3;
            var column = i % 3;
            button.Size = new Size(languageWidth, 32);
            button.Location = new Point(column * (languageWidth + 8), cardHeight + 18 + 44 + row * 40);
            AddToSection(button, 1);
            _langButtons.Add(button);
        }
    }

    private void AddAppearanceControl(Control control, int section)
    {
        _appearanceCardControls.Add(control);
        AddToSection(control, section);
    }

    /// <summary>Title and helper above the theme or tint picker inside the shared card.</summary>
    private (Label Title, Label Desc) AddPickerLabels(
        string titleKey, string descKey, int x, int y, int width, int section)
    {
        var title = new Label
        {
            AutoSize = false,
            AutoEllipsis = true,
            TextAlign = ContentAlignment.MiddleLeft,
            BackColor = Theme.Surface,
            Font = new Font("Segoe UI", 10f, FontStyle.Bold, GraphicsUnit.Point),
            ForeColor = Theme.Text,
            Bounds = new Rectangle(x, y, width, 20),
        };
        var desc = new Label
        {
            AutoSize = false,
            AutoEllipsis = true,
            TextAlign = ContentAlignment.MiddleLeft,
            BackColor = Theme.Surface,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Regular, GraphicsUnit.Point),
            ForeColor = Theme.TextMuted,
            Bounds = new Rectangle(x, y + 20, width, 18),
        };
        _localizedLabels.Add((title, titleKey));
        _localizedLabels.Add((desc, descKey));
        AddToSection(title, section);
        AddToSection(desc, section);
        return (title, desc);
    }

    private void BuildPerformanceSection(int width)
    {
        AddRowLabels("RenderCacheBudget", "RenderCacheBudgetDesc", width, 0, section: 2);
        BeginGroupRow();
        foreach (var mb in CacheBudgets)
        {
            var budget = mb;
            var button = new ToolButton { ShowBorder = true, Tag = budget };
            button.Click += (_, _) =>
            {
                _settings.RenderCacheBudgetMb = budget;
                _onSettingsSaved();
                RefreshContent();
            };
            AddGroupRowControl(button, 118, 44, section: 2);
            _cacheButtons.Add(button);
        }
    }

    private void BuildSystemSection(int width)
    {
        AddRowLabels("DefaultPdfApp", "DefaultPdfAppDesc", width, 0, section: 3);
        BeginGroupRow();
        _defaultPdfBtn.Click += (_, _) =>
        {
            var result = PdfAssociationService.SetAsDefaultPdfHandler();
            _showDefaultPdfHint = result == DefaultPdfResult.OpenedWindowsSettings;
            RefreshContent();
        };
        AddGroupRowControl(_defaultPdfBtn, 220, 44, section: 3);

        _defaultPdfHint.AutoSize = false;
        _defaultPdfHint.TextAlign = ContentAlignment.MiddleLeft;
        _defaultPdfHint.Font = new Font("Segoe UI", 8.25f, FontStyle.Regular, GraphicsUnit.Point);
        _defaultPdfHint.Bounds = new Rectangle(0, 80, width, 18);
        _defaultPdfHint.Visible = false;
        AddToSection(_defaultPdfHint, 3);
    }

    private void BuildFooter()
    {
        _footerBar.Dock = DockStyle.Bottom;
        _footerBar.Height = 40;
        _footerBar.BackColor = Theme.Surface;
        _footerBar.AccessibleRole = _onAboutRequested is not null ? AccessibleRole.PushButton : AccessibleRole.StatusBar;
        _footerBar.Paint += (_, e) =>
        {
            var g = e.Graphics;
            ThemePainter.PrepareHighQuality(g);
            var scale = DeviceDpi <= 0 ? 1f : DeviceDpi / 96f;
            using var pen = new Pen(Theme.Border);
            g.DrawLine(pen, 0, 0, _footerBar.Width, 0);

            var iconSize = Math.Max(14, (int)Math.Round(16 * scale));
            var gap = Math.Max(4, (int)Math.Round(6 * scale));
            var metaText = $" · {Strings.Format("VersionLabel", AppVersion.Format())} · © CyberGems";
            const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;

            var wordmarkSize = BrandIconPainter.MeasureWordmark(g, 12f * scale, GraphicsUnit.Pixel);
            using var metaFont = new Font("Segoe UI", 8.25f, FontStyle.Regular, GraphicsUnit.Point);
            var metaSize = TextRenderer.MeasureText(g, metaText, metaFont, new Size(int.MaxValue, int.MaxValue), flags);

            var totalW = iconSize + gap + wordmarkSize.Width + metaSize.Width;
            var x = Math.Max(0, (_footerBar.ClientSize.Width - totalW) / 2);
            var iconY = (_footerBar.ClientSize.Height - iconSize) / 2;

            BrandIconPainter.Draw(g, new Rectangle(x, iconY, iconSize, iconSize));
            x += iconSize + gap;
            x += BrandIconPainter.DrawWordmark(g, x, 0, _footerBar.ClientSize.Height, 12f * scale, GraphicsUnit.Pixel, Theme.Surface);

            var metaY = (_footerBar.ClientSize.Height - metaSize.Height) / 2;
            TextRenderer.DrawText(g, metaText, metaFont, new Point(x, metaY), Theme.TextMuted, flags);
        };
        if (_onAboutRequested is not null)
        {
            _footerBar.Cursor = Cursors.Hand;
            _footerBar.Click += (_, _) => _onAboutRequested();
        }
    }

    // --- Row builders -------------------------------------------------------

    /// <summary>A bold row title above a muted description; the pair is registered for relabeling.</summary>
    private void AddRowLabels(string titleKey, string descKey, int width, int y, int section, int descRightInset = 0)
    {
        var title = new Label
        {
            AutoSize = false,
            AutoEllipsis = true,
            TextAlign = ContentAlignment.MiddleLeft,
            BackColor = Theme.Bg,
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold, GraphicsUnit.Point),
            ForeColor = Theme.Text,
            Bounds = new Rectangle(0, y, width - 120, 20),
        };
        var desc = new Label
        {
            AutoSize = false,
            AutoEllipsis = true,
            TextAlign = ContentAlignment.MiddleLeft,
            BackColor = Theme.Bg,
            Font = new Font("Segoe UI", 8.25f, FontStyle.Regular, GraphicsUnit.Point),
            ForeColor = Theme.TextMuted,
            // A row with a control on the right keeps its description clear of it,
            // so a long translation ellipsizes instead of sliding under the control.
            Bounds = new Rectangle(0, y + 20, width - descRightInset, 18),
        };
        _localizedLabels.Add((title, titleKey));
        _localizedLabels.Add((desc, descKey));
        AddToSection(title, section);
        AddToSection(desc, section);
    }

    /// <summary>A row with one compact toggle control on the right edge.</summary>
    private void AddToggleRow(ToolButton button, string titleKey, string descKey, int width, int y, int section)
    {
        AddRowLabels(titleKey, descKey, width, y, section, descRightInset: 100);
        button.ShowBorder = true;
        button.Size = new Size(84, 30);
        button.Location = new Point(width - button.Width, y + 12);
        AddToSection(button, section);
    }

    /// <summary>One control of a horizontal group under a row description.</summary>
    private void AddGroupRowControl(ToolButton control, int controlWidth, int y, int section)
    {
        control.Size = new Size(controlWidth, 32);
        control.Location = new Point(_groupCursor, y);
        AddToSection(control, section);
        _groupCursor += controlWidth + 8;
    }

    /// <summary>
    /// Keeps the three close-behavior buttons on one row whatever the language
    /// is: each is as wide as its own caption, and all three share the widest, so
    /// a longer translation such as the French "Demander à chaque fois" widens the
    /// group instead of being clipped.
    /// </summary>
    private void LayoutCloseBehaviorButtons(float scale)
    {
        if (_closeBehaviorButtons.Count == 0)
        {
            return;
        }

        var baseWidth = (int)Math.Round(142 * scale);
        var width = baseWidth;
        foreach (var button in _closeBehaviorButtons)
        {
            var preferred = button.MeasurePreferredSize(scale).Width;
            if (preferred > width)
            {
                width = preferred;
            }
        }

        var gap = (int)Math.Round(8 * scale);
        var first = _closeBehaviorButtons[0];
        var available = _bodyPanel.ClientSize.Width - first.Left * 2;
        var total = width * _closeBehaviorButtons.Count + gap * (_closeBehaviorButtons.Count - 1);
        if (available > 0 && total > available)
        {
            var ratio = (double)available / total;
            width = Math.Max(1, (int)Math.Floor(width * ratio));
            gap = Math.Max(1, (int)Math.Floor(gap * ratio));
        }

        var x = first.Left;
        foreach (var button in _closeBehaviorButtons)
        {
            button.SetBounds(x, button.Top, width, button.Height);
            x += width + gap;
        }
    }

    /// <summary>X cursor for group rows; reset before each group via <see cref="BeginGroupRow"/>.</summary>
    private int _groupCursor;

    private void BeginGroupRow()
    {
        _groupCursor = 0;
    }

    // --- Interaction --------------------------------------------------------

    private void SelectSection(int index)
    {
        _activeSection = Math.Clamp(index, 0, SectionCount - 1);
        ApplySectionVisibility();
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
                // RefreshContent owns the hint visibility and its state.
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
        _onThemeChanged(theme);
        RefreshContent();
    }

    private void SelectTint(string tintId)
    {
        _onTintChanged(tintId);
        RefreshContent();
    }

    private void SelectLanguage(Lang lang)
    {
        _onLanguageChanged(lang);
        RefreshContent();
    }

    // --- Search -------------------------------------------------------------

    internal UndoableTextBox SearchField => _searchField;

    internal ToolButton SearchClearButton => _searchClearButton;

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
                _bodyPanel.Visible = true;
                _activeSection = Math.Clamp(_sectionBeforeSearch, 0, SectionCount - 1);
                ApplySectionVisibility();
                RefreshContent();
                _bodyPanel.AutoScrollPosition = _bodyScrollBeforeSearch;
                UpdateSearchResultStatus(announce: false);
            }
            else
            {
                _searchResults = Array.Empty<SettingsSearchEntry>();
                _searchResultsView.SetEntries(_searchResults);
                _resultsPanel.Visible = false;
                _bodyPanel.Visible = true;
            }
            UpdateSearchChrome();
            return;
        }

        if (!_searchActive)
        {
            _searchActive = true;
            _sectionBeforeSearch = _activeSection;
            var scroll = _bodyPanel.AutoScrollPosition;
            _bodyScrollBeforeSearch = new Point(Math.Max(0, -scroll.X), Math.Max(0, -scroll.Y));
        }

        _searchResults = SettingsSearch.Filter(_searchField.Text, Strings.Get, ExtraSearchTexts);
        _searchResultsView.SetEntries(_searchResults);
        _resultsPanel.Visible = true;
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
        _bodyScrollBeforeSearch = Point.Empty;
        ClearQuerySilently();
        SelectSection(targetSection);
        var target = MainControlForEntry(entry.Id);
        if (target is not null)
        {
            target.Visible = true;
            _bodyPanel.ScrollControlIntoView(target);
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
            case "appearance.language":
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

    private ToolButton? ActiveCloseBehaviorButton()
    {
        var current = CloseBehaviors.Normalize(_settings.CloseBehavior);
        return _closeBehaviorButtons.FirstOrDefault(button => string.Equals(button.Tag as string, current, StringComparison.Ordinal))
            ?? _closeBehaviorButtons.FirstOrDefault();
    }

    private ToolButton? ActiveLanguageButton()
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
            if (ActiveControl is not ToolButton)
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

    internal Control? MainControlForEntryForTest(string entryId) => MainControlForEntry(entryId);

    // --- Content refresh ----------------------------------------------------

    private void RefreshContent()
    {
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        _header.BackColor = Theme.Surface;
        _navPanel.BackColor = Theme.Surface;
        _bodyPanel.BackColor = Theme.Bg;
        foreach (Control child in _bodyPanel.Controls)
        {
            if (child is ThemeCard or TintSwatch)
            {
                continue;
            }
            child.BackColor = _appearanceCardControls.Contains(child) ? Theme.Surface : Theme.Bg;
        }
        _footerBar.BackColor = Theme.Surface;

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

        _titleLabel.BackColor = Theme.Surface;
        _titleLabel.Text = Strings.Get("Settings");
        _titleLabel.ForeColor = Theme.Text;
        _subtitleLabel.BackColor = Theme.Surface;
        _subtitleLabel.Text = Strings.Get("SettingsSubtitle");
        _subtitleLabel.ForeColor = Theme.TextMuted;
        _closeButton.BackColor = Theme.Surface;
        _closeButton.AccessibleName = Strings.Get("CloseWindow");

        _searchField.CueText = Strings.Get("SettingsSearchPlaceholder");
        _searchField.AccessibleName = Strings.Get("SettingsSearchLabel");
        _searchClearButton.AccessibleName = Strings.Get("SettingsSearchClear");
        _searchResultsView.RefreshLocalization();
        _searchHost.Invalidate();
        _searchClearButton.Invalidate();

        var navKeys = new[] { "SettingsNavGeneral", "SettingsNavAppearance", "SettingsNavPerformance", "SettingsNavSystem" };
        for (var i = 0; i < _navButtons.Count; i++)
        {
            _navButtons[i].BackColor = Theme.Surface;
            _navButtons[i].Text = Strings.Get(navKeys[i]);
            _navButtons[i].IsActive = i == _activeSection;
            _navButtons[i].AccessibleName = _navButtons[i].Text;
            _navButtons[i].Invalidate();
        }

        _autosavePill.BackColor = Theme.Surface;
        _closeNavButton.BackColor = Theme.Surface;
        _closeNavButton.Text = Strings.Get("SettingsClose");
        _closeNavButton.AccessibleName = Strings.Get("SettingsClose");
        _autosavePill.Invalidate();

        foreach (var (label, key) in _localizedLabels)
        {
            label.Text = Strings.Get(key);
            label.ForeColor = label.Font.Bold ? Theme.Text : Theme.TextMuted;
        }

        _restoreSessionBtn.Text = Strings.Get(_settings.RestoreSession ? "ToggleOn" : "ToggleOff");
        _restoreSessionBtn.Icon = _settings.RestoreSession ? IconKind.Check : IconKind.None;
        _restoreSessionBtn.IsActive = _settings.RestoreSession;
        _restoreSessionBtn.AccessibleName = Strings.Get("TitleRestoreSession");

        _rememberPosBtn.Text = Strings.Get(_settings.RememberPagePosition ? "ToggleOn" : "ToggleOff");
        _rememberPosBtn.Icon = _settings.RememberPagePosition ? IconKind.Check : IconKind.None;
        _rememberPosBtn.IsActive = _settings.RememberPagePosition;
        _rememberPosBtn.AccessibleName = Strings.Get("TitleRememberPage");

        _autoUpdateBtn.Text = Strings.Get(_settings.AutoCheckForUpdates ? "ToggleOn" : "ToggleOff");
        _autoUpdateBtn.Icon = _settings.AutoCheckForUpdates ? IconKind.Check : IconKind.None;
        _autoUpdateBtn.IsActive = _settings.AutoCheckForUpdates;
        _autoUpdateBtn.AccessibleName = Strings.Get("TitleAutoUpdate");

        _showSuiteBtn.Text = Strings.Get(_settings.ShowSuiteRecommendations ? "ToggleOn" : "ToggleOff");
        _showSuiteBtn.Icon = _settings.ShowSuiteRecommendations ? IconKind.Check : IconKind.None;
        _showSuiteBtn.IsActive = _settings.ShowSuiteRecommendations;
        _showSuiteBtn.AccessibleName = Strings.Get("TitleShowSuiteRecommendations");

        var closeBehavior = CloseBehaviors.Normalize(_settings.CloseBehavior);
        var closeKeys = new[] { "CloseBehaviorAsk", "CloseBehaviorTray", "CloseBehaviorQuit" };
        for (var i = 0; i < _closeBehaviorButtons.Count; i++)
        {
            _closeBehaviorButtons[i].Text = Strings.Get(closeKeys[i]);
            _closeBehaviorButtons[i].IsActive = (string)_closeBehaviorButtons[i].Tag! == closeBehavior;
            _closeBehaviorButtons[i].AccessibleName = _closeBehaviorButtons[i].Text;
            _closeBehaviorButtons[i].Invalidate();
        }
        LayoutCloseBehaviorButtons(DeviceDpi <= 0 ? 1f : DeviceDpi / 96f);

        var themeKeys = new[] { "ThemeDefault", "ThemeGray", "ThemeLight" };
        var themes = new[] { AppTheme.Default, AppTheme.Gray, AppTheme.Light };
        for (var i = 0; i < _themeCards.Count; i++)
        {
            _themeCards[i].CardText = Strings.Get(themeKeys[i]);
            _themeCards[i].IsActive = Theme.CurrentTheme == themes[i];
            _themeCards[i].AccessibleName = _themeCards[i].CardText;
            _themeCards[i].Invalidate();
        }

        foreach (var tintCard in _tintCards)
        {
            var label = Strings.Get(AccentTints.LabelKey(tintCard.TintId));
            tintCard.IsActive = string.Equals(Theme.CurrentTint, tintCard.TintId, StringComparison.Ordinal);
            tintCard.AccessibleName = label;
            tintCard.Invalidate();
        }
        _toolTip.RefreshLocalization();
        _bodyPanel.Invalidate();

        // Native names come from the registry, so a new language appears here
        // without touching this loop.
        for (var i = 0; i < _langButtons.Count && i < Languages.All.Count; i++)
        {
            var language = Languages.All[i];
            _langButtons[i].Text = language.NativeName;
            _langButtons[i].IsActive = Strings.Current.Equals(language);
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
            button.AccessibleName = button.Text;
            button.Invalidate();
        }

        var isDefaultPdf = PdfAssociationService.IsDefaultPdfHandler();
        _defaultPdfBtn.Text = isDefaultPdf ? Strings.Get("DefaultPdfActive") : Strings.Get("SetDefaultPdf");
        _defaultPdfBtn.Icon = isDefaultPdf ? IconKind.Check : IconKind.None;
        _defaultPdfBtn.IsActive = isDefaultPdf;
        _defaultPdfBtn.AccessibleName = _defaultPdfBtn.Text;
        var dpiScale = DeviceDpi <= 0 ? 1f : DeviceDpi / 96f;
        _defaultPdfBtn.Width = Math.Min(_defaultPdfBtn.MeasurePreferredSize(dpiScale).Width, (int)Math.Round(420 * dpiScale));
        _defaultPdfHint.Text = Strings.Get("DefaultPdfSettingsHint");
        _defaultPdfHint.ForeColor = Theme.TextMuted;
        _defaultPdfHint.Visible = _showDefaultPdfHint && !isDefaultPdf;

        _welcomeGuideBtn.Text = Strings.Get("SettingsWelcomeGuideBtn");
        _welcomeGuideBtn.Icon = IconKind.BookOpen;
        _welcomeGuideBtn.AccessibleName = _welcomeGuideBtn.Text;
        _welcomeGuideBtn.Width = Math.Min(_welcomeGuideBtn.MeasurePreferredSize(dpiScale).Width, (int)Math.Round(280 * dpiScale));
        _welcomeGuideBtn.Invalidate();

        _footerBar.AccessibleName = $"{Strings.Get("AppTitle")} · {Strings.Format("VersionLabel", AppVersion.Format())} · © CyberGems";
        _footerBar.Invalidate();

        if (_searchActive && SettingsSearch.Tokenize(_searchField.Text).Count > 0)
        {
            _searchResults = SettingsSearch.Filter(_searchField.Text, Strings.Get, ExtraSearchTexts);
            _searchResultsView.SetEntries(_searchResults);
            UpdateSearchResultStatus(announce: true);
        }
        UpdateSearchChrome();
        _resultsPanel.Invalidate(true);
        _searchHost.Invalidate();

        foreach (Control control in Controls)
        {
            control.Invalidate();
        }
        Invalidate();
    }

    private void RenderAutosavePill(object? sender, PaintEventArgs e)
    {
        var rect = _autosavePill.ClientRectangle;
        ThemePainter.FillRounded(e.Graphics, rect, rect.Height / 2, Theme.Hover);
        ThemePainter.DrawRounded(e.Graphics, rect, rect.Height / 2, Theme.Border);

        var scale = DeviceDpi <= 0 ? 1f : DeviceDpi / 96f;
        var dot = Math.Max(5, (int)Math.Round(7 * scale));
        var dotRect = new Rectangle(10, (rect.Height - dot) / 2, dot, dot);
        using (var brush = new SolidBrush(Theme.Accent))
        {
            e.Graphics.FillEllipse(brush, dotRect);
        }
        var textRect = new Rectangle(dotRect.Right + 6, 0, rect.Width - dotRect.Right - 10, rect.Height);
        TextRenderer.DrawText(e.Graphics, Strings.Get("AutosavePill"), _autosavePill.Font, textRect, Theme.TextMuted, TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        if (!_hasActivatedOnce)
        {
            _hasActivatedOnce = true;
            return;
        }
        RefreshContent();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        UncloakIfNeeded();
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _toolTip.Dispose();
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

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var border = new Pen(Theme.BorderStrong);
        e.Graphics.DrawRectangle(border, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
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

}
