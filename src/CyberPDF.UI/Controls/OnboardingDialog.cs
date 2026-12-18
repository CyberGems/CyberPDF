using System.Runtime.InteropServices;
using CyberPDF.Common.I18n;
using CyberPDF.Common.Settings;
using CyberPDF.UI.Services;
using CyberPDF.UI.Theming;

namespace CyberPDF.UI.Controls;

/// <summary>
/// First-run and replayable three-step welcome guide for CyberPDF: language and
/// theme selection, default reader and session options, and quick reading tips.
/// Uses the same flat self-painted layout strategy as <see cref="SettingsDialog"/>
/// so WinForms DPI scaling stays uniform across all three steps.
/// </summary>
public sealed class OnboardingDialog : Form
{
    private const int DesignWidth = 600;
    private const int HeaderHeight = 58;
    private const int FooterHeight = 58;
    private const int BodyPaddingX = 26;
    private const int BodyPaddingTop = 22;
    private const int BodyPaddingBottom = 20;
    private const int StepCount = 3;

    private readonly AppSettings _settings;
    private readonly Action<AppTheme> _onThemeChanged;
    private readonly Action<string> _onTintChanged;
    private readonly Action<Lang> _onLanguageChanged;
    private readonly Action _onSettingsSaved;
    private readonly bool _isReplay;
    private readonly ThemedToolTip _toolTip = new();

    private readonly BufferedPanel _header = new();
    private readonly Label _brandLabel = new();
    private readonly ToolButton _closeButton = new();
    private readonly List<StepPill> _stepPills = new();

    private readonly BufferedPanel _bodyPanel = new();
    private readonly BufferedPanel _footer = new();
    private readonly ToolButton _skipButton = new();
    private readonly ToolButton _backButton = new();
    private readonly PrimaryActionButton _nextButton = new();

    private readonly Label _welcomeHeading = new();
    private readonly Label _welcomeSubtitle = new();
    private readonly Label _langHeader = new();
    private readonly List<ToolButton> _langButtons = new();
    private readonly Label _themeHeader = new();
    private readonly List<ThemePreviewCard> _themeCards = new();
    private readonly Label _tintHeader = new();
    private readonly List<TintSwatchControl> _tintSwatches = new();

    private readonly Label _setupHeading = new();
    private readonly Label _setupSubtitle = new();
    private readonly Label _defaultPdfTitle = new();
    private readonly Label _defaultPdfDesc = new();
    private readonly ToolButton _defaultPdfBtn = new();
    private readonly Label _defaultPdfHint = new();
    private readonly Label _restoreTitle = new();
    private readonly Label _restoreDesc = new();
    private readonly ToolButton _restoreBtn = new();
    private readonly Label _rememberTitle = new();
    private readonly Label _rememberDesc = new();
    private readonly ToolButton _rememberBtn = new();

    private readonly Label _readyHeading = new();
    private readonly Label _readySubtitle = new();
    private readonly List<TipCard> _tipCards = new();

    private readonly Dictionary<Control, int> _stepOf = new();

    private int _defaultPdfRowY;
    private int _defaultPdfTextWidth;
    private int _restoreTitleY;
    private int _rememberTitleY;
    private bool _showDefaultPdfHint;
    private int _activeStep;

    public OnboardingDialog(
        AppSettings settings,
        bool isReplay,
        Action<AppTheme> onThemeChanged,
        Action<string> onTintChanged,
        Action<Lang> onLanguageChanged,
        Action onSettingsSaved)
    {
        _settings = settings;
        _isReplay = isReplay;
        _onThemeChanged = onThemeChanged;
        _onTintChanged = onTintChanged;
        _onLanguageChanged = onLanguageChanged;
        _onSettingsSaved = onSettingsSaved;

        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        MaximizeBox = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96f, 96f);
        Font = new Font("Segoe UI", 9f, FontStyle.Regular, GraphicsUnit.Point);
        DoubleBuffered = true;
        KeyPreview = true;
        AccessibleRole = AccessibleRole.Dialog;

        ClientSize = new Size(DesignWidth, 480);

        _bodyPanel.Dock = DockStyle.Fill;
        _bodyPanel.AutoScroll = true;
        _bodyPanel.BackColor = Theme.Bg;

        BuildHeader();
        BuildFooter();
        BuildSteps();

        // Docked controls are laid out from the last added control backwards.
        // The body fills the gap between the fixed header and footer, and only
        // the body scrolls when the dialog is clamped to a short work area.
        Controls.Add(_bodyPanel);
        Controls.Add(_header);
        Controls.Add(_footer);

        SelectStep(0);
        RefreshContent();
    }

    public int CurrentStep => _activeStep;

    public void SelectStep(int step)
    {
        var next = Math.Clamp(step, 0, StepCount - 1);
        var changed = next != _activeStep;
        _activeStep = next;
        foreach (var (control, ownerStep) in _stepOf)
        {
            control.Visible = ownerStep == _activeStep;
        }
        if (_activeStep == 1)
        {
            _defaultPdfHint.Visible = _showDefaultPdfHint && !PdfAssociationService.IsDefaultPdfHandler();
        }
        RefreshContent();
        if (changed)
        {
            _bodyPanel.AutoScrollPosition = Point.Empty;
            _bodyPanel.PerformLayout();
            if (IsHandleCreated && Visible)
            {
                FocusActiveStepControl();
            }
        }
    }

    private void BuildHeader()
    {
        _header.Dock = DockStyle.Top;
        _header.Height = HeaderHeight;
        _header.MouseDown += TitleBarMouseDown;
        _header.Resize += (_, _) => LayoutHeader();
        _header.Paint += (_, e) =>
        {
            var scale = DeviceDpi <= 0 ? 1f : DeviceDpi / 96f;
            var iconSize = Math.Max(14, (int)Math.Round(18 * scale));
            var badgeRect = new Rectangle(18, (_header.Height - iconSize) / 2, iconSize, iconSize);
            Icons.Draw(e.Graphics, IconKind.BookOpen, badgeRect, Theme.Accent, 1.5f);
            using var pen = new Pen(Theme.Border);
            e.Graphics.DrawLine(pen, 0, _header.Height - 1, _header.Width, _header.Height - 1);
        };

        _brandLabel.AutoSize = false;
        _brandLabel.BackColor = Color.Transparent;
        _brandLabel.Text = "CyberPDF";
        _brandLabel.TextAlign = ContentAlignment.MiddleLeft;
        _brandLabel.Font = new Font("Segoe UI", 10.5f, FontStyle.Bold, GraphicsUnit.Point);
        _brandLabel.Bounds = new Rectangle(42, 0, 108, HeaderHeight - 1);
        _brandLabel.MouseDown += TitleBarMouseDown;
        _header.Controls.Add(_brandLabel);

        const int pillWidth = 86;
        const int pillGap = 6;
        var totalPillsW = StepCount * pillWidth + (StepCount - 1) * pillGap;
        var pillStartX = (DesignWidth - totalPillsW) / 2;
        for (var i = 0; i < StepCount; i++)
        {
            var pill = new StepPill
            {
                Bounds = new Rectangle(pillStartX + i * (pillWidth + pillGap), (HeaderHeight - 26) / 2, pillWidth, 26),
            };
            _stepPills.Add(pill);
            _header.Controls.Add(pill);
        }

        _closeButton.Icon = IconKind.Close;
        _closeButton.Bounds = new Rectangle(DesignWidth - 2 - 42, 0, 42, HeaderHeight - 1);
        _closeButton.IsWindowChrome = true;
        _closeButton.IsDanger = true;
        _closeButton.CornerRadius = 0;
        _closeButton.Click += (_, _) => FinishOnboarding();
        _header.Controls.Add(_closeButton);
    }

    private void BuildFooter()
    {
        _footer.Dock = DockStyle.Bottom;
        _footer.Height = FooterHeight;
        _footer.Resize += (_, _) => LayoutFooterButtons(ScaleFactor);
        _footer.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.Border);
            e.Graphics.DrawLine(pen, 0, 0, _footer.Width, 0);
        };

        _skipButton.ShowBorder = false;
        _skipButton.Bounds = new Rectangle(20, 12, 92, 34);
        _skipButton.Click += (_, _) => FinishOnboarding();

        _backButton.ShowBorder = true;
        _backButton.CornerRadius = 8;
        _backButton.Bounds = new Rectangle(DesignWidth - 2 - 20 - 134 - 8 - 96, 12, 96, 34);
        _backButton.Click += (_, _) => SelectStep(_activeStep - 1);

        _nextButton.Bounds = new Rectangle(DesignWidth - 2 - 20 - 134, 12, 134, 34);
        _nextButton.Click += (_, _) => AdvanceOrFinish();

        _footer.Controls.Add(_skipButton);
        _footer.Controls.Add(_backButton);
        _footer.Controls.Add(_nextButton);
    }

    private void BuildSteps()
    {
        var contentW = DesignWidth - BodyPaddingX * 2;
        var yTop = BodyPaddingTop;

        BuildWelcomeStep(contentW, yTop);
        BuildSetupStep(contentW, yTop);
        BuildReadyStep(contentW, yTop);
    }

    private void BuildWelcomeStep(int width, int yTop)
    {
        ConfigureHeading(_welcomeHeading, new Rectangle(BodyPaddingX, yTop, width, 30), step: 0);
        ConfigureSubtitle(_welcomeSubtitle, new Rectangle(BodyPaddingX, yTop + 32, width, 36), step: 0);

        ConfigureSectionHeader(_langHeader, new Rectangle(BodyPaddingX, yTop + 82, width, 20), step: 0);
        // Six languages in two rows of three: the native names are longer than
        // "English"/"Spanish", so a single row of six would clip or shrink.
        var langW = (width - 20) / 3;
        for (var i = 0; i < Languages.All.Count; i++)
        {
            var lang = Languages.All[i];
            var row = i / 3;
            var column = i % 3;
            var btn = new ToolButton
            {
                ShowBorder = true,
                CornerRadius = 8,
                Bounds = new Rectangle(BodyPaddingX + column * (langW + 10), yTop + 108 + row * 44, langW, 40),
            };
            btn.Click += (_, _) =>
            {
                _onLanguageChanged(lang);
                RefreshContent();
            };
            RegisterControl(btn, step: 0);
            _langButtons.Add(btn);
        }

        ConfigureSectionHeader(_themeHeader, new Rectangle(BodyPaddingX, yTop + 206, width, 20), step: 0);
        var cardW = (width - 20) / 3;
        var themes = new[] { AppTheme.Default, AppTheme.Gray, AppTheme.Light };
        for (var i = 0; i < themes.Length; i++)
        {
            var theme = themes[i];
            var card = new ThemePreviewCard(theme)
            {
                Bounds = new Rectangle(BodyPaddingX + i * (cardW + 10), yTop + 230, cardW, 84),
            };
            card.Click += (_, _) =>
            {
                _onThemeChanged(theme);
                RefreshContent();
            };
            RegisterControl(card, step: 0);
            _themeCards.Add(card);
        }

        ConfigureSectionHeader(_tintHeader, new Rectangle(BodyPaddingX, yTop + 324, width, 20), step: 0);
        // Spread the swatches across the full content width so the row reads as
        // a balanced palette instead of clustering on the left.
        const int swatchSize = 30;
        var swatchCount = AccentTints.All.Count;
        var swatchGap = swatchCount > 1 ? (width - swatchCount * swatchSize) / (swatchCount - 1) : 0;
        for (var i = 0; i < swatchCount; i++)
        {
            var tintId = AccentTints.All[i];
            var swatch = new TintSwatchControl(tintId)
            {
                Bounds = new Rectangle(BodyPaddingX + i * (swatchSize + swatchGap), yTop + 348, swatchSize, swatchSize),
            };
            swatch.Click += (_, _) =>
            {
                _onTintChanged(tintId);
                RefreshContent();
            };
            RegisterControl(swatch, step: 0);
            _toolTip.Attach(swatch, () => Strings.Get(AccentTints.LabelKey(tintId)), null);
            _tintSwatches.Add(swatch);
        }
    }

    private void BuildSetupStep(int width, int yTop)
    {
        ConfigureHeading(_setupHeading, new Rectangle(BodyPaddingX, yTop, width, 30), step: 1);
        ConfigureSubtitle(_setupSubtitle, new Rectangle(BodyPaddingX, yTop + 32, width, 36), step: 1);

        var rowY = yTop + 82;
        _defaultPdfRowY = rowY;
        _defaultPdfTextWidth = width - 204;
        ConfigureRowPair(_defaultPdfTitle, _defaultPdfDesc, _defaultPdfTextWidth, rowY, step: 1);
        _defaultPdfBtn.ShowBorder = true;
        _defaultPdfBtn.CornerRadius = 8;
        _defaultPdfBtn.Bounds = new Rectangle(BodyPaddingX + width - 192, rowY + 6, 192, 34);
        _defaultPdfBtn.Click += (_, _) =>
        {
            var result = PdfAssociationService.SetAsDefaultPdfHandler();
            _showDefaultPdfHint = result == DefaultPdfResult.OpenedWindowsSettings;
            RefreshContent();
        };
        RegisterControl(_defaultPdfBtn, step: 1);

        _defaultPdfHint.AutoSize = false;
        _defaultPdfHint.AutoEllipsis = true;
        _defaultPdfHint.BackColor = Color.Transparent;
        _defaultPdfHint.Font = new Font("Segoe UI", 8.25f, FontStyle.Regular, GraphicsUnit.Point);
        _defaultPdfHint.Bounds = new Rectangle(BodyPaddingX, rowY + 66, width, 18);
        _defaultPdfHint.Visible = false;
        RegisterControl(_defaultPdfHint, step: 1);

        rowY += 86;
        _restoreTitleY = rowY;
        ConfigureRowPair(_restoreTitle, _restoreDesc, width - 110, rowY, step: 1);
        _restoreBtn.ShowBorder = true;
        _restoreBtn.CornerRadius = 8;
        _restoreBtn.Bounds = new Rectangle(BodyPaddingX + width - 96, rowY + 8, 96, 32);
        _restoreBtn.Click += (_, _) =>
        {
            _settings.RestoreSession = !_settings.RestoreSession;
            _onSettingsSaved();
            RefreshContent();
        };
        RegisterControl(_restoreBtn, step: 1);

        rowY += 76;
        _rememberTitleY = rowY;
        ConfigureRowPair(_rememberTitle, _rememberDesc, width - 110, rowY, step: 1);
        _rememberBtn.ShowBorder = true;
        _rememberBtn.CornerRadius = 8;
        _rememberBtn.Bounds = new Rectangle(BodyPaddingX + width - 96, rowY + 8, 96, 32);
        _rememberBtn.Click += (_, _) =>
        {
            _settings.RememberPagePosition = !_settings.RememberPagePosition;
            _onSettingsSaved();
            RefreshContent();
        };
        RegisterControl(_rememberBtn, step: 1);
    }

    private void BuildReadyStep(int width, int yTop)
    {
        ConfigureHeading(_readyHeading, new Rectangle(BodyPaddingX, yTop, width, 30), step: 2);
        ConfigureSubtitle(_readySubtitle, new Rectangle(BodyPaddingX, yTop + 32, width, 32), step: 2);

        var icons = new[] { IconKind.Document, IconKind.Highlight, IconKind.Pin };
        var rowY = yTop + 78;
        for (var i = 0; i < icons.Length; i++)
        {
            var card = new TipCard(icons[i])
            {
                // 78 px leaves room for a two-line description (40 px) plus title,
                // which the longer translations need.
                Bounds = new Rectangle(BodyPaddingX, rowY + i * 88, width, 78),
            };
            RegisterControl(card, step: 2);
            _tipCards.Add(card);
        }
    }

    private void ConfigureHeading(Label label, Rectangle bounds, int step)
    {
        label.AutoSize = false;
        label.BackColor = Color.Transparent;
        label.TextAlign = ContentAlignment.MiddleLeft;
        label.Font = new Font("Segoe UI", 14f, FontStyle.Bold, GraphicsUnit.Point);
        label.Bounds = bounds;
        RegisterControl(label, step);
    }

    private void ConfigureSubtitle(Label label, Rectangle bounds, int step)
    {
        label.AutoSize = false;
        label.BackColor = Color.Transparent;
        label.TextAlign = ContentAlignment.TopLeft;
        label.Font = new Font("Segoe UI", 9.25f, FontStyle.Regular, GraphicsUnit.Point);
        label.Bounds = bounds;
        RegisterControl(label, step);
    }

    private void ConfigureSectionHeader(Label label, Rectangle bounds, int step)
    {
        label.AutoSize = false;
        label.BackColor = Color.Transparent;
        label.TextAlign = ContentAlignment.MiddleLeft;
        label.Font = new Font("Segoe UI", 8.25f, FontStyle.Bold, GraphicsUnit.Point);
        label.Bounds = bounds;
        RegisterControl(label, step);
    }

    private void ConfigureRowPair(Label title, Label desc, int textWidth, int y, int step)
    {
        title.AutoSize = false;
        title.AutoEllipsis = true;
        title.BackColor = Color.Transparent;
        title.TextAlign = ContentAlignment.MiddleLeft;
        title.Font = new Font("Segoe UI", 10f, FontStyle.Bold, GraphicsUnit.Point);
        title.Bounds = new Rectangle(BodyPaddingX, y, textWidth, 22);

        desc.AutoSize = false;
        desc.BackColor = Color.Transparent;
        desc.TextAlign = ContentAlignment.TopLeft;
        desc.Font = new Font("Segoe UI", 8.5f, FontStyle.Regular, GraphicsUnit.Point);
        desc.Bounds = new Rectangle(BodyPaddingX, y + 23, textWidth, 40);

        RegisterControl(title, step);
        RegisterControl(desc, step);
    }

    private void RegisterControl(Control control, int step)
    {
        _stepOf[control] = step;
        _bodyPanel.Controls.Add(control);
    }

    /// <summary>
    /// Lays out the default-PDF row. The button keeps the width its translation
    /// needs, capped to the content width; the description takes the rest and may
    /// wrap to two lines. When the caption is wide enough that the description
    /// would need more than two lines beside it, the button moves to its own line
    /// and the description uses the full width, so nothing is clipped. All heights
    /// are measured through this form's device context, so the result matches the
    /// label rendering at any DPI.
    /// </summary>
    private void LayoutDefaultPdfButton(float scale)
    {
        var padX = (int)Math.Round(BodyPaddingX * scale);
        var contentWidth = (int)Math.Round((DesignWidth - BodyPaddingX * 2) * scale);
        var rowY = (int)Math.Round(_defaultPdfRowY * scale);
        var titleHeight = (int)Math.Round(22 * scale);
        var descGap = (int)Math.Round(23 * scale);
        var buttonHeight = (int)Math.Round(34 * scale);
        var baseWidth = (int)Math.Round(192 * scale);
        var preferred = _defaultPdfBtn.MeasurePreferredSize(scale).Width;
        var width = Math.Min(contentWidth, Math.Max(baseWidth, preferred));
        var gap = (int)Math.Round(12 * scale);
        var inlineTextWidth = contentWidth - width - gap;

        const TextFormatFlags na = TextFormatFlags.WordBreak | TextFormatFlags.NoPadding;
        int oneLine;
        int inlineHeight;
        int fullHeight;
        using (var graphics = CreateGraphics())
        {
            oneLine = TextRenderer.MeasureText(graphics, "Ag", _defaultPdfDesc.Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding).Height;
            inlineHeight = TextRenderer.MeasureText(
                graphics, _defaultPdfDesc.Text, _defaultPdfDesc.Font, new Size(Math.Max((int)Math.Round(160 * scale), inlineTextWidth), int.MaxValue), na).Height;
            fullHeight = TextRenderer.MeasureText(
                graphics, _defaultPdfDesc.Text, _defaultPdfDesc.Font, new Size(contentWidth, int.MaxValue), na).Height;
        }

        var twoLine = oneLine * 2 + 2;
        var stacked = inlineTextWidth < (int)Math.Round(160 * scale) || inlineHeight > twoLine;
        var usedHeight = stacked ? Math.Max(fullHeight, twoLine) : Math.Max(inlineHeight, twoLine);
        var hintHeight = (int)Math.Round(18 * scale);

        if (stacked)
        {
            _defaultPdfTitle.SetBounds(padX, rowY, contentWidth, titleHeight);
            _defaultPdfDesc.SetBounds(padX, rowY + descGap, contentWidth, usedHeight);
            var buttonTop = rowY + descGap + usedHeight + (int)Math.Round(6 * scale);
            _defaultPdfBtn.SetBounds(padX + contentWidth - width, buttonTop, width, buttonHeight);
            _defaultPdfHint.SetBounds(padX, buttonTop + (int)Math.Round(40 * scale), contentWidth, hintHeight);
        }
        else
        {
            _defaultPdfBtn.SetBounds(padX + contentWidth - width, rowY + (int)Math.Round(6 * scale), width, buttonHeight);
            _defaultPdfTitle.SetBounds(padX, rowY, inlineTextWidth, titleHeight);
            _defaultPdfDesc.SetBounds(padX, rowY + descGap, inlineTextWidth, usedHeight);
            _defaultPdfHint.SetBounds(padX, rowY + descGap + usedHeight + (int)Math.Round(6 * scale), contentWidth, hintHeight);
        }

        // Push the two rows below down by whatever the taller first row added.
        var baseNextRow = (int)Math.Round(86 * scale);
        var extra = Math.Max(0, (descGap + usedHeight + (int)Math.Round(6 * scale) + buttonHeight + (int)Math.Round(8 * scale)) - baseNextRow);
        if (!stacked)
        {
            extra = Math.Max(0, (descGap + usedHeight + (int)Math.Round(8 * scale)) - baseNextRow);
        }
        var restoreTitleY = (int)Math.Round(_restoreTitleY * scale) + extra;
        var rememberTitleY = (int)Math.Round(_rememberTitleY * scale) + extra;
        _restoreTitle.Top = restoreTitleY;
        _restoreDesc.Top = restoreTitleY + descGap;
        _restoreBtn.Top = restoreTitleY + (int)Math.Round(8 * scale);
        _rememberTitle.Top = rememberTitleY;
        _rememberDesc.Top = rememberTitleY + descGap;
        _rememberBtn.Top = rememberTitleY + (int)Math.Round(8 * scale);
    }

    private float ScaleFactor => DeviceDpi <= 0 ? 1f : DeviceDpi / 96f;

    private void LayoutChrome()
    {
        LayoutHeader();
        LayoutFooterButtons(ScaleFactor);
    }

    private void LayoutHeader()
    {
        if (_header.ClientSize.Width <= 0)
        {
            return;
        }
        var scale = ScaleFactor;
        _closeButton.SetBounds(_header.ClientSize.Width - (int)Math.Round(42 * scale), 0, (int)Math.Round(42 * scale), _header.ClientSize.Height - 1);
        if (_stepPills.Count == 0)
        {
            return;
        }
        var gap = (int)Math.Round(6 * scale);
        var total = _stepPills.Sum(pill => pill.Width) + gap * (_stepPills.Count - 1);
        var x = Math.Max(0, (_header.ClientSize.Width - total) / 2);
        foreach (var pill in _stepPills)
        {
            pill.SetBounds(x, Math.Max(0, (_header.ClientSize.Height - pill.Height) / 2), pill.Width, pill.Height);
            x += pill.Width + gap;
        }
    }

    /// <summary>
    /// Sizes the footer buttons to their captions in every language and keeps
    /// Skip on the left and Back plus the primary action on the right.
    /// </summary>
    private void LayoutFooterButtons(float scale)
    {
        if (_footer.ClientSize.Width <= 0 || _footer.ClientSize.Height <= 0)
        {
            return;
        }
        var pad = (int)Math.Round(20 * scale);
        var gap = (int)Math.Round(8 * scale);
        var height = (int)Math.Round(34 * scale);
        var top = Math.Max(0, (_footer.ClientSize.Height - height) / 2);
        var skipWidth = Math.Max((int)Math.Round(92 * scale), _skipButton.MeasurePreferredSize(scale).Width);
        var backWidth = Math.Max((int)Math.Round(96 * scale), _backButton.MeasurePreferredSize(scale).Width);
        var nextWidth = Math.Max((int)Math.Round(134 * scale), _nextButton.MeasurePreferredSize(scale).Width);
        _skipButton.SetBounds(pad, top, skipWidth, height);
        var nextX = _footer.ClientSize.Width - pad - nextWidth;
        var backX = nextX - gap - backWidth;
        _backButton.SetBounds(backX, top, backWidth, height);
        _nextButton.SetBounds(nextX, top, nextWidth, height);
    }

    private void FocusActiveStepControl()
    {
        if (!IsHandleCreated || IsDisposed)
        {
            return;
        }
        Control? target = _activeStep switch
        {
            0 => _langButtons.FirstOrDefault(button => button.IsActive) ?? _langButtons.FirstOrDefault(),
            1 => _defaultPdfBtn,
            _ => _nextButton,
        };
        if (target is null || !target.Visible)
        {
            return;
        }
        target.Focus();
        _bodyPanel.ScrollControlIntoView(target);
    }

    private void AdvanceOrFinish()
    {
        if (_activeStep < StepCount - 1)
        {
            SelectStep(_activeStep + 1);
            return;
        }
        FinishOnboarding();
    }

    internal static Rectangle ClampToWorkArea(Rectangle bounds, Rectangle workArea, int margin = 16)
    {
        var maxWidth = Math.Max(1, workArea.Width - margin * 2);
        var maxHeight = Math.Max(1, workArea.Height - margin * 2);
        var width = Math.Max(1, Math.Min(bounds.Width, maxWidth));
        var height = Math.Max(1, Math.Min(bounds.Height, maxHeight));
        var centeredX = bounds.Left + (bounds.Width - width) / 2;
        var centeredY = bounds.Top + (bounds.Height - height) / 2;
        var left = workArea.Left + margin;
        var top = workArea.Top + margin;
        var maxLeft = workArea.Right - margin - width;
        var maxTop = workArea.Bottom - margin - height;
        if (maxLeft < left)
        {
            left = workArea.Left;
            maxLeft = Math.Max(left, workArea.Right - width);
        }
        if (maxTop < top)
        {
            top = workArea.Top;
            maxTop = Math.Max(top, workArea.Bottom - height);
        }
        return new Rectangle(
            Math.Clamp(centeredX, left, maxLeft),
            Math.Clamp(centeredY, top, maxTop),
            width,
            height);
    }

    /// <summary>Height of the visible step content in body coordinates.</summary>
    private int ActiveContentBottom()
    {
        var scrollY = _bodyPanel.AutoScrollPosition.Y;
        var bottom = 0;
        foreach (Control child in _bodyPanel.Controls)
        {
            if (!child.Visible || child.Height <= 0)
            {
                continue;
            }
            bottom = Math.Max(bottom, child.Bottom - scrollY);
        }
        return bottom;
    }

    private void FitToWorkArea()
    {
        var scale = ScaleFactor;
        var headerHeight = _header.Height > 0 ? _header.Height : (int)Math.Round(HeaderHeight * scale);
        var footerHeight = _footer.Height > 0 ? _footer.Height : (int)Math.Round(FooterHeight * scale);
        var contentHeight = ActiveContentBottom() + (int)Math.Round(BodyPaddingBottom * scale);
        var desired = new Size(
            (int)Math.Round(DesignWidth * scale),
            headerHeight + footerHeight + Math.Max(contentHeight, (int)Math.Round(240 * scale)));
        var owner = Owner;
        var screen = owner is { IsHandleCreated: true } && !owner.IsDisposed
            ? Screen.FromHandle(owner.Handle)
            : Screen.FromControl(this);
        var area = screen.WorkingArea;
        var centered = owner is { IsHandleCreated: true } && !owner.IsDisposed
            ? new Rectangle(
                owner.Left + (owner.Width - desired.Width) / 2,
                owner.Top + (owner.Height - desired.Height) / 2,
                desired.Width,
                desired.Height)
            : new Rectangle(
                area.Left + (area.Width - desired.Width) / 2,
                area.Top + (area.Height - desired.Height) / 2,
                desired.Width,
                desired.Height);
        Bounds = ClampToWorkArea(centered, area);
        LayoutChrome();
    }

    private void RefreshContent()
    {
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        _header.BackColor = Theme.Surface;
        _bodyPanel.BackColor = Theme.Bg;
        _footer.BackColor = Theme.Surface;

        Text = Strings.Get("OnboardingTitle");
        AccessibleName = Text;
        _brandLabel.ForeColor = Theme.Text;
        _closeButton.AccessibleName = Strings.Get("CloseWindow");

        var stepKeys = new[] { "OnboardingStep1", "OnboardingStep2", "OnboardingStep3" };
        for (var i = 0; i < _stepPills.Count; i++)
        {
            var label = Strings.Get(stepKeys[i]);
            _stepPills[i].LabelText = label;
            _stepPills[i].AccessibleName = i == _activeStep
                ? Strings.Format("OnboardingStepProgress", i + 1, StepCount, label)
                : label;
            _stepPills[i].State = i == _activeStep
                ? StepPillState.Active
                : (i < _activeStep ? StepPillState.Done : StepPillState.Upcoming);
            _stepPills[i].Invalidate();
        }

        _welcomeHeading.Text = Strings.Get("OnboardingWelcomeHeading");
        _welcomeHeading.ForeColor = Theme.Text;
        _welcomeSubtitle.Text = Strings.Get("OnboardingWelcomeSubtitle");
        _welcomeSubtitle.ForeColor = Theme.TextMuted;
        _langHeader.Text = Strings.Get("OnboardingLanguageLabel").ToUpperInvariant();
        _langHeader.ForeColor = Theme.Accent;
        _themeHeader.Text = Strings.Get("OnboardingThemeLabel").ToUpperInvariant();
        _themeHeader.ForeColor = Theme.Accent;
        _tintHeader.Text = Strings.Get("OnboardingTintLabel").ToUpperInvariant();
        _tintHeader.ForeColor = Theme.Accent;

        // Native names come from the registry; picking one applies it through
        // _onLanguageChanged, which relabels the dialog in place.
        for (var i = 0; i < _langButtons.Count && i < Languages.All.Count; i++)
        {
            var language = Languages.All[i];
            _langButtons[i].Text = language.NativeName;
            _langButtons[i].IsActive = Strings.Current.Equals(language);
            _langButtons[i].Icon = _langButtons[i].IsActive ? IconKind.Check : IconKind.None;
            _langButtons[i].AccessibleName = language.NativeName;
            _langButtons[i].Invalidate();
        }

        var themeKeys = new[] { "ThemeDefault", "ThemeGray", "ThemeLight" };
        for (var i = 0; i < _themeCards.Count; i++)
        {
            _themeCards[i].CardText = Strings.Get(themeKeys[i]);
            _themeCards[i].IsActive = Theme.CurrentTheme == _themeCards[i].CardTheme;
            _themeCards[i].AccessibleName = _themeCards[i].CardText;
            _themeCards[i].Invalidate();
        }

        for (var i = 0; i < _tintSwatches.Count; i++)
        {
            var swatch = _tintSwatches[i];
            var label = Strings.Get(AccentTints.LabelKey(swatch.TintId));
            swatch.IsActive = string.Equals(Theme.CurrentTint, swatch.TintId, StringComparison.OrdinalIgnoreCase);
            swatch.AccessibleName = label;
            swatch.Invalidate();
        }
        _toolTip.RefreshLocalization();

        _setupHeading.Text = Strings.Get("OnboardingSetupHeading");
        _setupHeading.ForeColor = Theme.Text;
        _setupSubtitle.Text = Strings.Get("OnboardingSetupSubtitle");
        _setupSubtitle.ForeColor = Theme.TextMuted;

        _defaultPdfTitle.Text = Strings.Get("OnboardingDefaultPdfTitle");
        _defaultPdfTitle.ForeColor = Theme.Text;
        _defaultPdfDesc.Text = Strings.Get("OnboardingDefaultPdfDesc");
        _defaultPdfDesc.ForeColor = Theme.TextMuted;
        var isDefaultPdf = PdfAssociationService.IsDefaultPdfHandler();
        _defaultPdfBtn.Text = isDefaultPdf ? Strings.Get("DefaultPdfActive") : Strings.Get("SetDefaultPdf");
        _defaultPdfBtn.Icon = isDefaultPdf ? IconKind.Check : IconKind.None;
        _defaultPdfBtn.IsActive = isDefaultPdf;
        _defaultPdfBtn.AccessibleName = _defaultPdfBtn.Text;
        LayoutDefaultPdfButton(ScaleFactor);
        _defaultPdfHint.Text = Strings.Get("DefaultPdfSettingsHint");
        _defaultPdfHint.ForeColor = Theme.TextMuted;
        _defaultPdfHint.Visible = _activeStep == 1 && _showDefaultPdfHint && !isDefaultPdf;

        _restoreTitle.Text = Strings.Get("OnboardingRestoreSessionTitle");
        _restoreTitle.ForeColor = Theme.Text;
        _restoreDesc.Text = Strings.Get("OnboardingRestoreSessionDesc");
        _restoreDesc.ForeColor = Theme.TextMuted;
        _restoreBtn.Text = Strings.Get(_settings.RestoreSession ? "ToggleOn" : "ToggleOff");
        _restoreBtn.Icon = _settings.RestoreSession ? IconKind.Check : IconKind.None;
        _restoreBtn.IsActive = _settings.RestoreSession;
        _restoreBtn.AccessibleName = _restoreTitle.Text;

        _rememberTitle.Text = Strings.Get("OnboardingRememberPageTitle");
        _rememberTitle.ForeColor = Theme.Text;
        _rememberDesc.Text = Strings.Get("OnboardingRememberPageDesc");
        _rememberDesc.ForeColor = Theme.TextMuted;
        _rememberBtn.Text = Strings.Get(_settings.RememberPagePosition ? "ToggleOn" : "ToggleOff");
        _rememberBtn.Icon = _settings.RememberPagePosition ? IconKind.Check : IconKind.None;
        _rememberBtn.IsActive = _settings.RememberPagePosition;
        _rememberBtn.AccessibleName = _rememberTitle.Text;

        _readyHeading.Text = Strings.Get("OnboardingReadyHeading");
        _readyHeading.ForeColor = Theme.Text;
        _readySubtitle.Text = Strings.Get("OnboardingReadySubtitle");
        _readySubtitle.ForeColor = Theme.TextMuted;

        var tipKeys = new[]
        {
            ("OnboardingTipOpenTitle", "OnboardingTipOpenDesc"),
            ("OnboardingTipAnnotateTitle", "OnboardingTipAnnotateDesc"),
            ("OnboardingTipTrayTitle", "OnboardingTipTrayDesc"),
        };
        for (var i = 0; i < _tipCards.Count; i++)
        {
            _tipCards[i].TitleText = Strings.Get(tipKeys[i].Item1);
            _tipCards[i].DescText = Strings.Get(tipKeys[i].Item2);
            _tipCards[i].Invalidate();
        }

        _skipButton.Text = Strings.Get("OnboardingSkip");
        _skipButton.AccessibleName = _skipButton.Text;
        _skipButton.Visible = _activeStep < StepCount - 1;
        _backButton.Text = Strings.Get("OnboardingBack");
        _backButton.AccessibleName = _backButton.Text;
        _backButton.Visible = _activeStep > 0;
        _nextButton.LabelText = Strings.Get(_activeStep < StepCount - 1 ? "OnboardingNext" : "OnboardingFinish");
        _nextButton.AccessibleName = _nextButton.LabelText;
        _nextButton.Invalidate();
        LayoutFooterButtons(ScaleFactor);
        if (IsHandleCreated)
        {
            _bodyPanel.PerformLayout();
        }
        if (IsHandleCreated && Visible)
        {
            FitToWorkArea();
        }

        Invalidate();
    }

    private void FinishOnboarding()
    {
        if (!_isReplay && !_settings.OnboardingCompleted)
        {
            _settings.OnboardingCompleted = true;
            _onSettingsSaved();
        }
        Close();
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        FitToWorkArea();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        RefreshContent();
        LayoutChrome();
        FocusActiveStepControl();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape)
        {
            FinishOnboarding();
            e.Handled = true;
            return;
        }
        if (e.KeyCode == Keys.Enter && !e.Shift && !IsKeyboardHandledControl(ActiveControl))
        {
            AdvanceOrFinish();
            e.Handled = true;
            return;
        }
        base.OnKeyDown(e);
    }

    private static bool IsKeyboardHandledControl(Control? control) => control is
        ToolButton or PrimaryActionButton or ThemePreviewCard or TintSwatchControl;

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var border = new Pen(Theme.BorderStrong);
        e.Graphics.DrawRectangle(border, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _toolTip.Dispose();
        }
        base.Dispose(disposing);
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

    /// <summary>
    /// Default accessibility action for the self-painted onboarding controls, so
    /// screen readers and UI Automation can invoke them like a click or Space.
    /// </summary>
    private sealed class ActionAccessibleObject : ControlAccessibleObject
    {
        private readonly Control _owner;
        private readonly AccessibleRole _role;
        private readonly Action _invoke;

        public ActionAccessibleObject(Control owner, AccessibleRole role, Action invoke) : base(owner)
        {
            _owner = owner;
            _role = role;
            _invoke = invoke;
        }

        public override AccessibleRole Role => _role;

        public override string? DefaultAction => _owner.Enabled ? "Press" : null;

        public override void DoDefaultAction()
        {
            if (_owner.Enabled)
            {
                _invoke();
            }
        }
    }

    private enum StepPillState { Upcoming, Active, Done }

    private sealed class StepPill : Control
    {
        public StepPill()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            AccessibleRole = AccessibleRole.StaticText;
        }

        public string LabelText { get; set; } = string.Empty;
        public StepPillState State { get; set; }

        protected override void OnPaint(PaintEventArgs e)
        {
            ThemePainter.PrepareHighQuality(e.Graphics);
            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            var bg = State == StepPillState.Active ? Color.FromArgb(36, Theme.Accent) : Theme.SurfaceAlt;
            var border = State switch
            {
                StepPillState.Active => Theme.Accent,
                StepPillState.Done => Theme.BorderStrong,
                _ => Theme.Border,
            };
            var fg = State switch
            {
                StepPillState.Active => Theme.Accent,
                StepPillState.Done => Theme.Text,
                _ => Theme.TextMuted,
            };

            ThemePainter.FillRounded(e.Graphics, rect, rect.Height / 2, bg);
            ThemePainter.DrawRounded(e.Graphics, rect, rect.Height / 2, border);
            TextRenderer.DrawText(e.Graphics, LabelText, Font, ClientRectangle, fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }
    }

    private sealed class PrimaryActionButton : Control
    {
        private bool _hovered;
        private bool _pressed;

        public PrimaryActionButton()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.UserPaint
                | ControlStyles.Selectable,
                true);
            TabStop = true;
            AccessibleRole = AccessibleRole.PushButton;
            Cursor = Cursors.Hand;
            Font = new Font("Segoe UI", 9f, FontStyle.Bold, GraphicsUnit.Point);
            MouseEnter += (_, _) => { _hovered = true; Invalidate(); };
            MouseLeave += (_, _) => { _hovered = false; _pressed = false; Invalidate(); };
            MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) { _pressed = true; Invalidate(); } };
            MouseUp += (_, e) => { _pressed = false; Invalidate(); };
        }

        public string LabelText { get; set; } = string.Empty;

        public void PerformClick()
        {
            if (Enabled)
            {
                OnClick(EventArgs.Empty);
            }
        }

        protected override AccessibleObject CreateAccessibilityInstance()
            => new ActionAccessibleObject(this, AccessibleRole.PushButton, PerformClick);

        public Size MeasurePreferredSize(float scale = 1f)
        {
            if (scale <= 0)
            {
                scale = 1f;
            }
            var text = TextRenderer.MeasureText(
                LabelText,
                Font,
                new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
            return new Size(
                text.Width + (int)Math.Round(18 * scale) * 2,
                Math.Max((int)Math.Round(34 * scale), text.Height + (int)Math.Round(12 * scale)));
        }

        protected override void OnGotFocus(EventArgs e)
        {
            Invalidate();
            base.OnGotFocus(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            Invalidate();
            base.OnLostFocus(e);
        }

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
            ThemePainter.PrepareHighQuality(e.Graphics);
            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            var back = _pressed
                ? Color.FromArgb(200, Theme.Accent)
                : (_hovered ? Color.FromArgb(230, Theme.Accent) : Theme.Accent);
            ThemePainter.FillRounded(e.Graphics, rect, 8, back);
            TextRenderer.DrawText(e.Graphics, LabelText, Font, ClientRectangle, Theme.AccentText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            if (Focused && ShowFocusCues)
            {
                ThemePainter.DrawRounded(e.Graphics, Rectangle.Inflate(rect, -3, -3), 6, Theme.AccentText);
            }
        }
    }

    private sealed class ThemePreviewCard : Control
    {
        private bool _hovered;

        public ThemePreviewCard(AppTheme theme)
        {
            CardTheme = theme;
            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.UserPaint
                | ControlStyles.ResizeRedraw
                | ControlStyles.Selectable,
                true);
            TabStop = true;
            AccessibleRole = AccessibleRole.RadioButton;
            Cursor = Cursors.Hand;
            MouseEnter += (_, _) => { _hovered = true; Invalidate(); };
            MouseLeave += (_, _) => { _hovered = false; Invalidate(); };
        }

        public AppTheme CardTheme { get; }
        public string CardText { get; set; } = string.Empty;
        public bool IsActive { get; set; }

        public void PerformClick()
        {
            if (Enabled)
            {
                OnClick(EventArgs.Empty);
            }
        }

        protected override AccessibleObject CreateAccessibilityInstance()
            => new ActionAccessibleObject(this, AccessibleRole.RadioButton, PerformClick);

        protected override void OnGotFocus(EventArgs e)
        {
            Invalidate();
            base.OnGotFocus(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            Invalidate();
            base.OnLostFocus(e);
        }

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
            ThemePainter.PrepareHighQuality(e.Graphics);
            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            var back = IsActive ? Theme.Pressed : (_hovered ? Theme.Hover : Theme.Surface);
            ThemePainter.FillRounded(e.Graphics, rect, 9, back);
            ThemePainter.DrawRounded(e.Graphics, rect, 9, IsActive ? Theme.Accent : Theme.Border, IsActive ? 1.6f : 1f);
            if (Focused && ShowFocusCues)
            {
                ThemePainter.DrawRounded(e.Graphics, Rectangle.Inflate(rect, -3, -3), 7, Theme.Accent);
            }

            var previewRect = new Rectangle(12, 10, Width - 24, 42);
            var palette = Theme.PaletteOf(CardTheme);
            ThemePainter.FillRounded(e.Graphics, previewRect, 6, Theme.FromHex(palette.Bg));
            using (var bandBrush = new SolidBrush(Theme.FromHex(palette.SurfaceAlt)))
            {
                e.Graphics.FillRectangle(bandBrush, previewRect.X + 8, previewRect.Y + 8, previewRect.Width - 16, 10);
            }
            using (var accentBrush = new SolidBrush(Theme.AccentOf(CardTheme, Theme.CurrentTint)))
            {
                e.Graphics.FillRectangle(accentBrush, previewRect.X + 8, previewRect.Y + 24, previewRect.Width / 2, 7);
            }
            ThemePainter.DrawRounded(e.Graphics, previewRect, 6, Theme.FromHex(palette.PageBorder));

            var textRect = new Rectangle(8, previewRect.Bottom + 4, Width - 16, Height - previewRect.Bottom - 6);
            TextRenderer.DrawText(e.Graphics, CardText, Font, textRect, IsActive ? Theme.Accent : Theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }
    }

    private sealed class TintSwatchControl : Control
    {
        private bool _hovered;

        public TintSwatchControl(string tintId)
        {
            TintId = tintId;
            AccessibleRole = AccessibleRole.PushButton;
            TabStop = true;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        }

        public string TintId { get; }
        public bool IsActive { get; set; }

        public void PerformClick()
        {
            if (Enabled)
            {
                OnClick(EventArgs.Empty);
            }
        }

        protected override AccessibleObject CreateAccessibilityInstance()
            => new ActionAccessibleObject(this, AccessibleRole.PushButton, PerformClick);

        protected override void OnMouseEnter(EventArgs e)
        {
            _hovered = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hovered = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            Invalidate();
            base.OnGotFocus(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            Invalidate();
            base.OnLostFocus(e);
        }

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
            ThemePainter.PrepareHighQuality(e.Graphics);
            using (var bgBrush = new SolidBrush(Theme.Bg))
            {
                e.Graphics.FillRectangle(bgBrush, ClientRectangle);
            }

            var outer = new Rectangle(2, 2, Width - 5, Height - 5);
            if (IsActive || _hovered || Focused)
            {
                using var ringPen = new Pen(IsActive ? Theme.Text : Theme.BorderStrong, IsActive ? 1.8f : 1.2f);
                e.Graphics.DrawEllipse(ringPen, outer);
            }

            var dot = new Rectangle(6, 6, Width - 13, Height - 13);
            using (var dotBrush = new SolidBrush(Theme.AccentOf(Theme.CurrentTheme, TintId)))
            {
                e.Graphics.FillEllipse(dotBrush, dot);
            }
            using (var rimPen = new Pen(Theme.Border, 1f))
            {
                e.Graphics.DrawEllipse(rimPen, dot);
            }
        }
    }

    private sealed class TipCard : Control
    {
        private readonly IconKind _icon;

        public TipCard(IconKind icon)
        {
            _icon = icon;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        public string TitleText { get; set; } = string.Empty;
        public string DescText { get; set; } = string.Empty;

        protected override void OnPaint(PaintEventArgs e)
        {
            ThemePainter.PrepareHighQuality(e.Graphics);
            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            ThemePainter.FillRounded(e.Graphics, rect, 9, Theme.Surface);
            ThemePainter.DrawRounded(e.Graphics, rect, 9, Theme.Border);

            var iconBox = new Rectangle(14, (Height - 36) / 2, 36, 36);
            ThemePainter.FillRounded(e.Graphics, iconBox, 8, Color.FromArgb(30, Theme.Accent));
            ThemePainter.DrawRounded(e.Graphics, iconBox, 8, Color.FromArgb(90, Theme.Accent));
            Icons.Draw(e.Graphics, _icon, new Rectangle(iconBox.X + 9, iconBox.Y + 9, 18, 18), Theme.Accent, 1.45f);

            var textX = iconBox.Right + 14;
            var textW = Math.Max(40, Width - textX - 14);
            using var titleFont = new Font("Segoe UI", 9.5f, FontStyle.Bold, GraphicsUnit.Point);
            using var descFont = new Font("Segoe UI", 8.5f, FontStyle.Regular, GraphicsUnit.Point);
            TextRenderer.DrawText(e.Graphics, TitleText, titleFont, new Rectangle(textX, 9, textW, 20), Theme.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(e.Graphics, DescText, descFont, new Rectangle(textX, 30, textW, 40), Theme.TextMuted, TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak);
        }
    }
}
