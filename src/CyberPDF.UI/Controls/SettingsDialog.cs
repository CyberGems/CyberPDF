using System.Reflection;
using System.Runtime.InteropServices;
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

    private readonly BufferedPanel _navPanel = new();
    private readonly List<ToolButton> _navButtons = new();
    private readonly BufferedPanel _autosavePill = new();
    private readonly ToolButton _closeNavButton = new();

    private readonly BufferedPanel _bodyPanel = new();

    private readonly ToolButton _restoreSessionBtn = new();
    private readonly ToolButton _rememberPosBtn = new();
    private readonly ToolButton _autoUpdateBtn = new();
    private readonly List<ToolButton> _closeBehaviorButtons = new();
    private readonly List<ThemeCard> _themeCards = new();
    private readonly List<TintCard> _tintCards = new();
    private readonly List<ToolButton> _langButtons = new();
    private readonly List<ToolButton> _cacheButtons = new();
    private readonly ToolButton _defaultPdfBtn = new();
    private readonly Label _defaultPdfHint = new();
    private readonly ToolButton _welcomeGuideBtn = new();
    private readonly Label _footerLabel = new();

    /// <summary>Row labels keyed by string id, so a language change relabels every section.</summary>
    private readonly List<(Label Label, string Key)> _localizedLabels = new();

    /// <summary>Section index per row control; Tag stays free for control-specific state.</summary>
    private readonly Dictionary<Control, int> _sectionOf = new();
    private bool _showDefaultPdfHint;
    private int _activeSection;
    private bool _cloaked;
    private bool _hasActivatedOnce;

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
        BuildFooter();

        Controls.Add(_bodyPanel);
        Controls.Add(_navPanel);
        Controls.Add(_header);
        Controls.Add(_footerLabel);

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

        _titleLabel.AutoSize = false;
        _titleLabel.BackColor = Theme.Surface;
        _titleLabel.TextAlign = ContentAlignment.MiddleLeft;
        _titleLabel.Font = new Font("Segoe UI", 11.5f, FontStyle.Bold, GraphicsUnit.Point);
        _titleLabel.Bounds = new Rectangle(46, 9, 620, 22);
        _titleLabel.MouseDown += TitleBarMouseDown;

        _subtitleLabel.AutoSize = false;
        _subtitleLabel.BackColor = Theme.Surface;
        _subtitleLabel.TextAlign = ContentAlignment.MiddleLeft;
        _subtitleLabel.Font = new Font("Segoe UI", 8.25f, FontStyle.Regular, GraphicsUnit.Point);
        _subtitleLabel.Bounds = new Rectangle(46, 32, 620, 18);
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
            button.Click += (_, _) => SelectSection(index);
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

        var width = DesignWidth - NavWidth - BodyPaddingX * 2;
        BuildGeneralSection(width);
        BuildAppearanceSection(width);
        BuildPerformanceSection(width);
        BuildSystemSection(width);
    }

    private void AddToSection(Control control, int section)
    {
        _sectionOf[control] = section;
        _bodyPanel.Controls.Add(control);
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

        AddRowLabels("SettingsWelcomeGuideTitle", "SettingsWelcomeGuideDesc", width, 264, section: 0);
        BeginGroupRow();
        _welcomeGuideBtn.ShowBorder = true;
        _welcomeGuideBtn.Click += (_, _) =>
        {
            (Owner as MainWindow)?.ShowOnboarding(isReplay: true);
            RefreshContent();
        };
        AddGroupRowControl(_welcomeGuideBtn, 210, 264 + 44, section: 0);
    }

    private void BuildAppearanceSection(int width)
    {
        AddRowLabels("Theme", "ThemeDesc", width, 0, section: 1);
        var themes = new[] { AppTheme.Default, AppTheme.Gray, AppTheme.Light };
        for (var i = 0; i < themes.Length; i++)
        {
            var card = new ThemeCard(themes[i]);
            var theme = themes[i];
            card.Click += (_, _) => SelectTheme(theme);
            card.Size = new Size(196, 64);
            card.Location = new Point(i * (196 + 8), 44);
            AddToSection(card, 1);
            _themeCards.Add(card);
        }

        AddRowLabels("AccentTint", "AccentTintDesc", width, 128, section: 1);
        const int tintColumns = 4;
        const int tintGap = 8;
        var tintWidth = (width - tintGap * (tintColumns - 1)) / tintColumns;
        for (var i = 0; i < AccentTints.All.Count; i++)
        {
            var tintId = AccentTints.All[i];
            var card = new TintCard(tintId);
            card.Click += (_, _) => SelectTint(tintId);
            var row = i / tintColumns;
            var column = i % tintColumns;
            card.Size = new Size(tintWidth, 34);
            card.Location = new Point(column * (tintWidth + tintGap), 172 + row * 42);
            AddToSection(card, 1);
            _tintCards.Add(card);
        }

        AddRowLabels("Language", "LanguageDesc", width, 268, section: 1);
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
            button.Location = new Point(column * (languageWidth + 8), 268 + 44 + row * 40);
            AddToSection(button, 1);
            _langButtons.Add(button);
        }
    }

    private void BuildPerformanceSection(int width)
    {
        AddRowLabels("RenderCacheBudget", "RenderCacheBudgetDesc", width, 0, section: 2);
        BeginGroupRow();
        var budgets = new[] { 64, 128, 256, 512 };
        foreach (var mb in budgets)
        {
            var button = new ToolButton { ShowBorder = true, Tag = mb };
            button.Click += (_, _) =>
            {
                _settings.RenderCacheBudgetMb = mb;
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
        _footerLabel.Dock = DockStyle.Bottom;
        _footerLabel.Height = 40;
        _footerLabel.TextAlign = ContentAlignment.MiddleCenter;
        _footerLabel.Font = new Font("Segoe UI", 8.25f, FontStyle.Regular, GraphicsUnit.Point);
        _footerLabel.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.Border);
            e.Graphics.DrawLine(pen, 0, 0, _footerLabel.Width, 0);
        };
        if (_onAboutRequested is not null)
        {
            _footerLabel.Cursor = Cursors.Hand;
            _footerLabel.Click += (_, _) => _onAboutRequested();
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
        foreach (Control control in _bodyPanel.Controls)
        {
            control.Visible = _sectionOf.TryGetValue(control, out var section) && section == _activeSection;
        }
        RefreshContent();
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
            if (child is not ThemeCard and not TintCard)
            {
                child.BackColor = Theme.Bg;
            }
        }
        _footerLabel.BackColor = Theme.Surface;

        _titleLabel.BackColor = Theme.Surface;
        _titleLabel.Text = Strings.Get("Settings");
        _titleLabel.ForeColor = Theme.Text;
        _subtitleLabel.BackColor = Theme.Surface;
        _subtitleLabel.Text = Strings.Get("SettingsSubtitle");
        _subtitleLabel.ForeColor = Theme.TextMuted;
        _closeButton.BackColor = Theme.Surface;
        _closeButton.AccessibleName = Strings.Get("CloseWindow");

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
        }

        foreach (var tintCard in _tintCards)
        {
            tintCard.CardText = Strings.Get(AccentTints.LabelKey(tintCard.TintId));
            tintCard.IsActive = string.Equals(Theme.CurrentTint, tintCard.TintId, StringComparison.Ordinal);
            tintCard.AccessibleName = tintCard.CardText;
            tintCard.Invalidate();
        }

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

        _footerLabel.Text = $"{Strings.Get("AppTitle")} · {Strings.Format("VersionLabel", AppVersion.Format())} · © CyberGems";
        _footerLabel.ForeColor = Theme.TextMuted;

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
            UncloakIfNeeded();
        }
        base.Dispose(disposing);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Escape or Keys.Enter)
        {
            // Enter on a focused control activates it; Escape always closes.
            if (e.KeyCode == Keys.Escape || ActiveControl is not ToolButton)
            {
                Close();
                e.Handled = true;
            }
        }
        base.OnKeyDown(e);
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

    /// <summary>A selectable preview card for one theme, drawn from that theme's own palette.</summary>
    private sealed class ThemeCard : Control
    {
        private bool _hovered;
        private bool _active;

        public ThemeCard(AppTheme theme)
        {
            CardTheme = theme;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            MouseEnter += (_, _) => { _hovered = true; Invalidate(); };
            MouseLeave += (_, _) => { _hovered = false; Invalidate(); };
        }

        public AppTheme CardTheme { get; }

        public string CardText { get; set; } = string.Empty;

        public bool IsActive
        {
            get => _active;
            set
            {
                if (_active == value)
                {
                    return;
                }
                _active = value;
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var rect = ClientRectangle;
            ThemePainter.PrepareHighQuality(e.Graphics);
            var back = _active ? Theme.Pressed : (_hovered ? Theme.Hover : Theme.Surface);
            ThemePainter.FillRounded(e.Graphics, rect, 8, back);
            ThemePainter.DrawRounded(e.Graphics, rect, 8, _active ? Theme.Accent : Theme.Border, _active ? 1.6f : 1f);

            const int previewSize = 40;
            var previewRect = new Rectangle(10, (rect.Height - previewSize) / 2, previewSize, previewSize);
            var palette = Theme.PaletteOf(CardTheme);
            ThemePainter.FillRounded(e.Graphics, previewRect, 5, Theme.FromHex(palette.Bg));
            using (var bandBrush = new SolidBrush(Theme.FromHex(palette.SurfaceAlt)))
            {
                e.Graphics.FillRectangle(bandBrush, previewRect.X + 5, previewRect.Y + 7, previewSize - 10, 10);
            }
            using (var accentBrush = new SolidBrush(Theme.AccentOf(CardTheme, Theme.CurrentTint)))
            {
                e.Graphics.FillRectangle(accentBrush, previewRect.X + 5, previewRect.Y + 23, previewSize - 10, 6);
            }
            ThemePainter.DrawRounded(e.Graphics, previewRect, 5, Theme.FromHex(palette.PageBorder));

            var textRect = new Rectangle(previewRect.Right + 8, 0, rect.Width - previewRect.Right - (_active ? 26 : 12), rect.Height);
            TextRenderer.DrawText(e.Graphics, CardText, Font, textRect, _active ? Theme.Accent : Theme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            if (_active)
            {
                Icons.Draw(e.Graphics, IconKind.Check, new Rectangle(rect.Width - 22, (rect.Height - 14) / 2, 14, 14), Theme.Accent);
            }
        }
    }

    /// <summary>Selectable accent tint chip showing a live swatch dot and localized label.</summary>
    private sealed class TintCard : Control
    {
        private bool _hovered;
        private bool _active;

        public TintCard(string tintId)
        {
            TintId = tintId;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            MouseEnter += (_, _) => { _hovered = true; Invalidate(); };
            MouseLeave += (_, _) => { _hovered = false; Invalidate(); };
        }

        public string TintId { get; }

        public string CardText { get; set; } = string.Empty;

        public bool IsActive
        {
            get => _active;
            set
            {
                if (_active == value)
                {
                    return;
                }
                _active = value;
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var rect = ClientRectangle;
            ThemePainter.PrepareHighQuality(e.Graphics);
            var back = _active ? Theme.Pressed : (_hovered ? Theme.Hover : Theme.Surface);
            ThemePainter.FillRounded(e.Graphics, rect, 8, back);
            ThemePainter.DrawRounded(e.Graphics, rect, 8, _active ? Theme.Accent : Theme.Border, _active ? 1.6f : 1f);

            const int dotSize = 14;
            var dotRect = new Rectangle(10, (rect.Height - dotSize) / 2, dotSize, dotSize);
            using (var dotBrush = new SolidBrush(Theme.AccentOf(Theme.CurrentTheme, TintId)))
            {
                e.Graphics.FillEllipse(dotBrush, dotRect);
            }
            using (var dotBorder = new Pen(Color.FromArgb(90, Theme.Text)))
            {
                e.Graphics.DrawEllipse(dotBorder, dotRect);
            }

            var textX = dotRect.Right + 8;
            var textRect = new Rectangle(textX, 0, Math.Max(10, rect.Width - textX - 8), rect.Height);
            TextRenderer.DrawText(
                e.Graphics,
                CardText,
                Font,
                textRect,
                _active ? Theme.Accent : Theme.Text,
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }
    }
}
