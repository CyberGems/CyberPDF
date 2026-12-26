using System.Drawing.Drawing2D;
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
    private readonly ToolButton _closeButton = new();
    private readonly List<StepPill> _stepPills = new();

    private readonly BufferedPanel _bodyPanel = new();
    private readonly BufferedPanel _footer = new();
    private readonly ToolButton _skipButton = new();
    private readonly ToolButton _backButton = new();
    private readonly KeyHintButton _nextButton = new();

    private readonly Label _welcomeHeading = new();
    private readonly Label _welcomeSubtitle = new();
    private readonly Label _langHeader = new();
    private readonly List<ToolButton> _langButtons = new();
    private readonly Label _themeHeader = new();
    private readonly Label _themeHelper = new();
    private readonly List<ThemeCard> _themeCards = new();
    private readonly Label _tintHeader = new();
    private readonly Label _tintHelper = new();
    private readonly List<TintSwatch> _tintSwatches = new();
    private int _appearanceCardLeft;
    private int _appearanceCardWidth;
    private int _appearanceCardBottomPad;

    private readonly Label _setupHeading = new();
    private readonly Label _setupSubtitle = new();
    private readonly Label _defaultPdfTitle = new();
    private readonly Label _defaultPdfDesc = new();
    private readonly ToolButton _defaultPdfBtn = new();
    private readonly Label _defaultPdfHint = new();
    private readonly Label _restoreTitle = new();
    private readonly Label _restoreDesc = new();
    private readonly SettingsDialog.SettingsToggleSwitch _restoreBtn = new();
    private readonly Label _rememberTitle = new();
    private readonly Label _rememberDesc = new();
    private readonly SettingsDialog.SettingsToggleSwitch _rememberBtn = new();

    private readonly Label _readyHeading = new();
    private readonly Label _readySubtitle = new();
    private readonly List<TipCard> _tipCards = new();

    private readonly Dictionary<Control, int> _stepOf = new();

    private int _defaultPdfRowY;
    private int _defaultPdfTextWidth;
    private int _restoreTitleY;
    private int _rememberTitleY;
    private int _langCardTop;
    private int _langCardHeight;
    private Rectangle _setupCard1Bounds;
    private Rectangle _setupCard2Bounds;
    private int _setupCard2DividerY;
    private Size _lastRoundedSize;
    private bool _showDefaultPdfHint;
    private bool? _isDefaultPdfCached;
    private bool _hasActivatedOnce;
    private bool _cloaked;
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
            _isDefaultPdfCached ??= PdfAssociationService.IsDefaultPdfHandler();
            _defaultPdfHint.Visible = _showDefaultPdfHint && !_isDefaultPdfCached.Value;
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
            var g = e.Graphics;
            var scale = ScaleFactor;
            ThemePainter.PrepareHighQuality(g);
            var w = _header.Width;
            var h = _header.Height;
            var bounds = new Rectangle(0, 0, Math.Max(1, w), Math.Max(1, h));
            using (var bg = new LinearGradientBrush(bounds, Theme.AboutCardTop, Theme.AboutFooterBg, LinearGradientMode.Vertical))
            {
                g.FillRectangle(bg, bounds);
            }
            if (Theme.AboutAmbientGlowPrimary.A > 0 && w > 4 && h > 4)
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
            var cardRadius = (int)Math.Round(14 * scale);
            if (w > cardRadius * 2 + 4)
            {
                using var specBrush = new LinearGradientBrush(
                    new Point(cardRadius, 0),
                    new Point(w - cardRadius, 0),
                    Color.Transparent,
                    Color.Transparent);
                specBrush.InterpolationColors = new ColorBlend
                {
                    Colors = [Color.Transparent, Theme.AboutTopSpecularity, Theme.AboutTopSpecularity, Color.Transparent],
                    Positions = [0f, 0.2f, 0.8f, 1f],
                };
                using var specPen = new Pen(specBrush, 1f);
                g.DrawLine(specPen, cardRadius, 0, w - cardRadius, 0);
            }
            var iconSize = Math.Max(16, (int)Math.Round(20 * scale));
            var iconX = (int)Math.Round(18 * scale);
            var badgeRect = new Rectangle(iconX, (h - iconSize) / 2, iconSize, iconSize);
            BrandIconPainter.Draw(g, badgeRect);
            BrandIconPainter.DrawWordmark(
                g,
                badgeRect.Right + (int)Math.Round(8 * scale),
                0,
                h - 1,
                13.5f * scale,
                GraphicsUnit.Pixel,
                Theme.AboutFooterBg);
            using var pen = new Pen(Theme.Border);
            g.DrawLine(pen, 0, h - 1, w, h - 1);
        };

        const int pillWidth = 104;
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
        _closeButton.Bounds = new Rectangle(DesignWidth - 14 - 28, (HeaderHeight - 28) / 2, 28, 28);
        _closeButton.IsWindowChrome = false;
        _closeButton.IsDanger = false;
        _closeButton.ShowBorder = false;
        _closeButton.CornerRadius = 7;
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

        _nextButton.KeyLabel = "↵";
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

        const int cardPadX = 14;
        _langCardTop = yTop + 76;
        _langCardHeight = 126;
        ConfigureSectionHeader(_langHeader, new Rectangle(BodyPaddingX + cardPadX, _langCardTop + 10, width - cardPadX * 2, 20), step: 0);
        _langHeader.BackColor = Theme.Surface;

        // Six languages in two rows of three inside a rounded card matching Settings -> General.
        var langW = (width - cardPadX * 2 - 16) / 3;
        for (var i = 0; i < Languages.All.Count; i++)
        {
            var lang = Languages.All[i];
            var row = i / 3;
            var column = i % 3;
            var btn = new ToolButton
            {
                ShowBorder = true,
                CornerRadius = 8,
                Bounds = new Rectangle(BodyPaddingX + cardPadX + column * (langW + 8), _langCardTop + 34 + row * 40, langW, 34),
            };
            btn.Click += (_, _) =>
            {
                _onLanguageChanged(lang);
                RefreshContent();
            };
            RegisterControl(btn, step: 0);
            _langButtons.Add(btn);
        }

        const int themeCardWidth = 150;
        const int themeCardGap = 12;
        const int themeCardsTop = 56;
        const int themeCardHeight = 113;
        const int dividerOffset = themeCardsTop + themeCardHeight + 12;
        const int tintTitleOffset = dividerOffset + 12;
        const int tintDescOffset = tintTitleOffset + 20;
        const int swatchOffset = tintDescOffset + 18 + 8;
        const int swatchSize = 30;
        const int swatchGap = 14;

        var cardTop = _langCardTop + _langCardHeight + 16;
        _appearanceCardLeft = BodyPaddingX;
        _appearanceCardWidth = width;
        _appearanceCardBottomPad = cardPadX;
        _bodyPanel.Paint += RenderBodyPanel;

        _themeHeader.TextAlign = ContentAlignment.MiddleLeft;
        _themeHeader.Font = new Font("Segoe UI", 10f, FontStyle.Bold, GraphicsUnit.Point);
        _themeHeader.Bounds = new Rectangle(BodyPaddingX + cardPadX, cardTop + 12, width - cardPadX * 2, 20);
        _themeHeader.BackColor = Theme.Surface;
        RegisterControl(_themeHeader, step: 0);

        _themeHelper.AutoSize = false;
        _themeHelper.AutoEllipsis = true;
        _themeHelper.TextAlign = ContentAlignment.MiddleLeft;
        _themeHelper.Font = new Font("Segoe UI", 8.5f, FontStyle.Regular, GraphicsUnit.Point);
        _themeHelper.Bounds = new Rectangle(BodyPaddingX + cardPadX, cardTop + 32, width - cardPadX * 2, 18);
        _themeHelper.BackColor = Theme.Surface;
        RegisterControl(_themeHelper, step: 0);

        var themeCardsWidth = 3 * themeCardWidth + 2 * themeCardGap;
        var themeStartX = BodyPaddingX + (width - themeCardsWidth) / 2;
        var themes = new[] { AppTheme.Default, AppTheme.Gray, AppTheme.Light };
        for (var i = 0; i < themes.Length; i++)
        {
            var theme = themes[i];
            var card = new ThemeCard(theme)
            {
                Bounds = new Rectangle(
                    themeStartX + i * (themeCardWidth + themeCardGap),
                    cardTop + themeCardsTop,
                    themeCardWidth,
                    themeCardHeight),
            };
            card.Click += (_, _) =>
            {
                _onThemeChanged(theme);
                RefreshContent();
            };
            RegisterControl(card, step: 0);
            _themeCards.Add(card);
        }

        _tintHeader.TextAlign = ContentAlignment.MiddleLeft;
        _tintHeader.Font = new Font("Segoe UI", 10f, FontStyle.Bold, GraphicsUnit.Point);
        _tintHeader.Bounds = new Rectangle(BodyPaddingX + cardPadX, cardTop + tintTitleOffset, width - cardPadX * 2, 20);
        _tintHeader.BackColor = Theme.Surface;
        RegisterControl(_tintHeader, step: 0);

        _tintHelper.AutoSize = false;
        _tintHelper.AutoEllipsis = true;
        _tintHelper.TextAlign = ContentAlignment.MiddleLeft;
        _tintHelper.Font = new Font("Segoe UI", 8.5f, FontStyle.Regular, GraphicsUnit.Point);
        _tintHelper.Bounds = new Rectangle(BodyPaddingX + cardPadX, cardTop + tintDescOffset, width - cardPadX * 2, 18);
        _tintHelper.BackColor = Theme.Surface;
        RegisterControl(_tintHelper, step: 0);

        var swatchCount = AccentTints.All.Count;
        var swatchTotal = swatchCount * swatchSize + (swatchCount - 1) * swatchGap;
        var swatchStartX = BodyPaddingX + (width - swatchTotal) / 2;
        for (var i = 0; i < swatchCount; i++)
        {
            var tintId = AccentTints.All[i];
            var swatch = new TintSwatch(tintId)
            {
                Bounds = new Rectangle(
                    swatchStartX + i * (swatchSize + swatchGap),
                    cardTop + swatchOffset,
                    swatchSize,
                    swatchSize),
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

    /// <summary>Paints the rounded cards behind each step's grouped controls.</summary>
    private void RenderBodyPanel(object? sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        ThemePainter.PrepareHighQuality(g);
        var scale = ScaleFactor;
        var radius = Math.Max(6, (int)Math.Round(10 * scale));
        var scrollY = _bodyPanel.AutoScrollPosition.Y;

        if (_activeStep == 0)
        {
            var padX = 14;
            var padTop = 10;
            var padBottom = 12;
            var cardLeft = _langButtons.Count > 0 ? Math.Max(0, _langButtons.Min(b => b.Left) - padX) : _appearanceCardLeft;
            var cardRight = _langButtons.Count > 0 ? _langButtons.Max(b => b.Right) + padX : _appearanceCardLeft + _appearanceCardWidth;
            var cardWidth = Math.Max(1, cardRight - cardLeft);

            if (_langButtons.Count > 0)
            {
                var langTop = _langHeader.Top - padTop;
                var langBottom = _langButtons.Max(btn => btn.Bottom) + padBottom;
                var cardRect = new Rectangle(cardLeft, langTop, Math.Max(1, cardWidth - 1), Math.Max(1, langBottom - langTop));
                ThemePainter.FillRounded(g, cardRect, radius, Theme.Surface);
                ThemePainter.DrawRounded(g, cardRect, radius, Theme.Border, 1f);
            }

            if (_themeCards.Count > 0 && _tintSwatches.Count > 0)
            {
                var cardTop = _themeHeader.Top - 12;
                var cardBottom = _tintSwatches.Max(swatch => swatch.Bottom) + _appearanceCardBottomPad;
                var dividerY = (_themeCards.Max(c => c.Bottom) + _tintHeader.Top) / 2;
                var bounds = new Rectangle(
                    cardLeft,
                    cardTop,
                    cardWidth,
                    Math.Max(1, cardBottom - cardTop));
                PickerCardPainter.Paint(g, bounds, dividerY);
            }
            return;
        }

        if (_activeStep == 1)
        {
            var badgeSize = Math.Max(22, (int)Math.Round(28 * scale));
            var badgeRadius = Math.Max(5, (int)Math.Round(7 * scale));
            var badgeInset = (int)Math.Round(14 * scale);
            var iconInk = Theme.CurrentTheme == AppTheme.Gray ? Theme.Text : Theme.Accent;

            if (!_setupCard1Bounds.IsEmpty)
            {
                var c1 = new Rectangle(
                    _setupCard1Bounds.X,
                    _setupCard1Bounds.Y + scrollY,
                    Math.Max(1, _setupCard1Bounds.Width - 1),
                    Math.Max(1, _setupCard1Bounds.Height - 1));
                ThemePainter.FillRounded(g, c1, radius, Theme.Surface);
                ThemePainter.DrawRounded(g, c1, radius, Theme.Border, 1f);
                var b1 = new Rectangle(c1.X + badgeInset, _defaultPdfTitle.Top + (int)Math.Round(6 * scale), badgeSize, badgeSize);
                DrawIconBadge(g, b1, badgeRadius, IconKind.Shield, iconInk, scale);
            }

            if (!_setupCard2Bounds.IsEmpty)
            {
                var c2 = new Rectangle(
                    _setupCard2Bounds.X,
                    _setupCard2Bounds.Y + scrollY,
                    Math.Max(1, _setupCard2Bounds.Width - 1),
                    Math.Max(1, _setupCard2Bounds.Height - 1));
                ThemePainter.FillRounded(g, c2, radius, Theme.Surface);
                ThemePainter.DrawRounded(g, c2, radius, Theme.Border, 1f);

                var divY = _setupCard2DividerY + scrollY;
                using (var pen = new Pen(Theme.Border, 1f))
                {
                    g.DrawLine(pen, c2.Left + badgeInset, divY, c2.Right - badgeInset, divY);
                }

                var row1BadgeY = _restoreTitle.Top + (int)Math.Round(12 * scale);
                var row2BadgeY = _rememberTitle.Top + (int)Math.Round(12 * scale);
                DrawIconBadge(g, new Rectangle(c2.X + badgeInset, row1BadgeY, badgeSize, badgeSize), badgeRadius, IconKind.Reload, iconInk, scale);
                DrawIconBadge(g, new Rectangle(c2.X + badgeInset, row2BadgeY, badgeSize, badgeSize), badgeRadius, IconKind.Bookmark, iconInk, scale);
            }
        }
    }

    private static void DrawIconBadge(Graphics g, Rectangle rect, int radius, IconKind kind, Color ink, float scale)
    {
        ThemePainter.FillRounded(g, rect, radius, Theme.ModalAccentBadgeFill);
        ThemePainter.DrawRounded(g, rect, radius, Theme.ModalAccentBadgeBorder, 1f);
        var iconSize = Math.Max(12, (int)Math.Round(15 * scale));
        var iconRect = new Rectangle(
            rect.X + (rect.Width - iconSize) / 2,
            rect.Y + (rect.Height - iconSize) / 2,
            iconSize,
            iconSize);
        Icons.Draw(g, kind, iconRect, ink, 1.45f);
    }

    private void BuildSetupStep(int width, int yTop)
    {
        ConfigureHeading(_setupHeading, new Rectangle(BodyPaddingX, yTop, width, 30), step: 1);
        ConfigureSubtitle(_setupSubtitle, new Rectangle(BodyPaddingX, yTop + 32, width, 36), step: 1);

        var rowY = yTop + 82;
        _defaultPdfRowY = rowY;
        const int cardPad = 14;
        const int badgeReserve = 40;
        _defaultPdfTextWidth = width - cardPad * 2 - badgeReserve - 196;
        ConfigureRowPair(_defaultPdfTitle, _defaultPdfDesc, _defaultPdfTextWidth, rowY + 12, step: 1);
        _defaultPdfTitle.Left = BodyPaddingX + cardPad + badgeReserve;
        _defaultPdfDesc.Left = BodyPaddingX + cardPad + badgeReserve;
        _defaultPdfTitle.BackColor = Theme.Surface;
        _defaultPdfDesc.BackColor = Theme.Surface;

        _defaultPdfBtn.ShowBorder = true;
        _defaultPdfBtn.CornerRadius = 8;
        _defaultPdfBtn.Bounds = new Rectangle(BodyPaddingX + width - cardPad - 184, rowY + 22, 184, 34);
        _defaultPdfBtn.Click += (_, _) =>
        {
            var result = PdfAssociationService.SetAsDefaultPdfHandler();
            _showDefaultPdfHint = result == DefaultPdfResult.OpenedWindowsSettings;
            _isDefaultPdfCached = null;
            RefreshContent();
        };
        RegisterControl(_defaultPdfBtn, step: 1);

        _defaultPdfHint.AutoSize = false;
        _defaultPdfHint.AutoEllipsis = true;
        _defaultPdfHint.BackColor = Color.Transparent;
        _defaultPdfHint.Font = new Font("Segoe UI", 8.25f, FontStyle.Regular, GraphicsUnit.Point);
        _defaultPdfHint.Bounds = new Rectangle(BodyPaddingX + 2, rowY + 94, width - 4, 18);
        _defaultPdfHint.Visible = false;
        RegisterControl(_defaultPdfHint, step: 1);

        rowY += 126;
        _restoreTitleY = rowY;
        ConfigureRowPair(_restoreTitle, _restoreDesc, width - cardPad * 2 - badgeReserve - 64, rowY, step: 1);
        _restoreTitle.Left = BodyPaddingX + cardPad + badgeReserve;
        _restoreDesc.Left = BodyPaddingX + cardPad + badgeReserve;
        _restoreTitle.BackColor = Theme.Surface;
        _restoreDesc.BackColor = Theme.Surface;
        _restoreBtn.Bounds = new Rectangle(BodyPaddingX + width - cardPad - 50, rowY + 12, 50, 30);
        _restoreBtn.BackColor = Theme.Surface;
        _restoreBtn.Click += (_, _) =>
        {
            _settings.RestoreSession = !_settings.RestoreSession;
            _onSettingsSaved();
            RefreshContent();
        };
        RegisterControl(_restoreBtn, step: 1);

        rowY += 78;
        _rememberTitleY = rowY;
        ConfigureRowPair(_rememberTitle, _rememberDesc, width - cardPad * 2 - badgeReserve - 64, rowY, step: 1);
        _rememberTitle.Left = BodyPaddingX + cardPad + badgeReserve;
        _rememberDesc.Left = BodyPaddingX + cardPad + badgeReserve;
        _rememberTitle.BackColor = Theme.Surface;
        _rememberDesc.BackColor = Theme.Surface;
        _rememberBtn.Bounds = new Rectangle(BodyPaddingX + width - cardPad - 50, rowY + 12, 50, 30);
        _rememberBtn.BackColor = Theme.Surface;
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
        var scrollY = _bodyPanel.AutoScrollPosition.Y;
        var cardLeft = (int)Math.Round(BodyPaddingX * scale);
        var cardWidth = (int)Math.Round((DesignWidth - BodyPaddingX * 2) * scale);
        var cardPad = (int)Math.Round(14 * scale);
        var badgeReserve = (int)Math.Round(40 * scale);
        var innerLeft = cardLeft + cardPad + badgeReserve;
        var innerWidth = Math.Max((int)Math.Round(160 * scale), cardWidth - cardPad * 2 - badgeReserve);
        var cardTop = (int)Math.Round(_defaultPdfRowY * scale);
        var rowTop = cardTop + (int)Math.Round(12 * scale);
        var titleHeight = (int)Math.Round(22 * scale);
        var descGap = (int)Math.Round(23 * scale);
        var buttonHeight = (int)Math.Round(34 * scale);
        var baseWidth = (int)Math.Round(176 * scale);
        var preferred = _defaultPdfBtn.MeasurePreferredSize(scale).Width;
        var btnWidth = Math.Min(innerWidth, Math.Max(baseWidth, preferred));
        var gap = (int)Math.Round(12 * scale);
        var inlineTextWidth = innerWidth - btnWidth - gap;

        const TextFormatFlags na = TextFormatFlags.WordBreak | TextFormatFlags.NoPadding;
        int oneLine;
        int inlineHeight;
        int fullHeight;
        using (var graphics = CreateGraphics())
        {
            oneLine = TextRenderer.MeasureText(graphics, "Ag", _defaultPdfDesc.Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding).Height;
            inlineHeight = TextRenderer.MeasureText(
                graphics, _defaultPdfDesc.Text, _defaultPdfDesc.Font, new Size(Math.Max((int)Math.Round(140 * scale), inlineTextWidth), int.MaxValue), na).Height;
            fullHeight = TextRenderer.MeasureText(
                graphics, _defaultPdfDesc.Text, _defaultPdfDesc.Font, new Size(innerWidth, int.MaxValue), na).Height;
        }

        var twoLine = oneLine * 2 + 2;
        var stacked = inlineTextWidth < (int)Math.Round(150 * scale) || inlineHeight > twoLine;
        var usedHeight = stacked ? Math.Max(fullHeight, twoLine) : Math.Max(inlineHeight, twoLine);
        var hintHeight = (int)Math.Round(18 * scale);

        int card1Bottom;
        if (stacked)
        {
            _defaultPdfTitle.SetBounds(innerLeft, rowTop, innerWidth, titleHeight);
            _defaultPdfDesc.SetBounds(innerLeft, rowTop + descGap, innerWidth, usedHeight);
            var buttonTop = rowTop + descGap + usedHeight + (int)Math.Round(8 * scale);
            _defaultPdfBtn.SetBounds(cardLeft + cardWidth - cardPad - btnWidth, buttonTop, btnWidth, buttonHeight);
            card1Bottom = buttonTop + buttonHeight + (int)Math.Round(14 * scale);
        }
        else
        {
            _defaultPdfBtn.SetBounds(cardLeft + cardWidth - cardPad - btnWidth, rowTop + (int)Math.Round(10 * scale), btnWidth, buttonHeight);
            _defaultPdfTitle.SetBounds(innerLeft, rowTop, inlineTextWidth, titleHeight);
            _defaultPdfDesc.SetBounds(innerLeft, rowTop + descGap, inlineTextWidth, usedHeight);
            card1Bottom = Math.Max(rowTop + descGap + usedHeight, _defaultPdfBtn.Bottom) + (int)Math.Round(14 * scale);
        }

        _setupCard1Bounds = new Rectangle(cardLeft, cardTop - scrollY, cardWidth, Math.Max(1, card1Bottom - cardTop));
        _defaultPdfHint.SetBounds(cardLeft + (int)Math.Round(2 * scale), card1Bottom + (int)Math.Round(6 * scale), cardWidth - (int)Math.Round(4 * scale), hintHeight);

        var card2Top = card1Bottom + (int)Math.Round(_defaultPdfHint.Visible ? 30 * scale : 14 * scale);
        var toggleW = (int)Math.Round(50 * scale);
        var toggleH = (int)Math.Round(30 * scale);
        var toggleTextW = Math.Max((int)Math.Round(120 * scale), innerWidth - toggleW - (int)Math.Round(14 * scale));
        var rowPadTop = (int)Math.Round(12 * scale);
        var rowPadBottom = (int)Math.Round(10 * scale);

        var r1Top = card2Top + rowPadTop;
        _restoreTitle.SetBounds(innerLeft, r1Top, toggleTextW, titleHeight);
        _restoreDesc.SetBounds(innerLeft, r1Top + descGap, toggleTextW, twoLine);
        _restoreBtn.ScaleFactor = scale;
        _restoreBtn.SetBounds(cardLeft + cardWidth - cardPad - toggleW + (int)Math.Round(3 * scale), r1Top + (titleHeight + descGap - toggleH) / 2 + (int)Math.Round(6 * scale), toggleW, toggleH);

        var dividerY = Math.Max(_restoreDesc.Bottom, _restoreBtn.Bottom) + rowPadBottom;
        _setupCard2DividerY = dividerY - scrollY;

        var r2Top = dividerY + rowPadTop;
        _rememberTitle.SetBounds(innerLeft, r2Top, toggleTextW, titleHeight);
        _rememberDesc.SetBounds(innerLeft, r2Top + descGap, toggleTextW, twoLine);
        _rememberBtn.ScaleFactor = scale;
        _rememberBtn.SetBounds(cardLeft + cardWidth - cardPad - toggleW + (int)Math.Round(3 * scale), r2Top + (titleHeight + descGap - toggleH) / 2 + (int)Math.Round(6 * scale), toggleW, toggleH);

        var card2Bottom = Math.Max(_rememberDesc.Bottom, _rememberBtn.Bottom) + (int)Math.Round(12 * scale);
        _setupCard2Bounds = new Rectangle(cardLeft, card2Top - scrollY, cardWidth, Math.Max(1, card2Bottom - card2Top));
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
        var closeSize = (int)Math.Round(28 * scale);
        _closeButton.SetBounds(
            _header.ClientSize.Width - (int)Math.Round(14 * scale) - closeSize,
            Math.Max(0, (_header.ClientSize.Height - closeSize) / 2),
            closeSize,
            closeSize);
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
        var nextWidth = Math.Max((int)Math.Round(134 * scale), _nextButton.MeasureWidth(scale));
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
        _header.BackColor = Theme.AboutFooterBg;
        _bodyPanel.BackColor = Theme.Bg;
        _footer.BackColor = Theme.AboutFooterBg;

        Text = Strings.Get("OnboardingTitle");
        AccessibleName = Text;
        _header.Invalidate();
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
        _langHeader.ForeColor = Theme.CurrentTheme == AppTheme.Gray ? Theme.Text : Theme.Accent;
        _langHeader.BackColor = Theme.Surface;
        _themeHeader.Text = Strings.Get("Theme");
        _themeHeader.ForeColor = Theme.Text;
        _themeHeader.BackColor = Theme.Surface;
        _themeHelper.Text = Strings.Get("ThemeDesc");
        _themeHelper.ForeColor = Theme.TextMuted;
        _themeHelper.BackColor = Theme.Surface;
        _tintHeader.Text = Strings.Get("AccentTint");
        _tintHeader.ForeColor = Theme.Text;
        _tintHeader.BackColor = Theme.Surface;
        _tintHelper.Text = Strings.Get("AccentTintDesc");
        _tintHelper.ForeColor = Theme.TextMuted;
        _tintHelper.BackColor = Theme.Surface;
        _bodyPanel.Invalidate();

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
        _defaultPdfTitle.BackColor = Theme.Surface;
        _defaultPdfDesc.Text = Strings.Get("OnboardingDefaultPdfDesc");
        _defaultPdfDesc.ForeColor = Theme.TextMuted;
        _defaultPdfDesc.BackColor = Theme.Surface;
        if (_activeStep == 1)
        {
            _isDefaultPdfCached ??= PdfAssociationService.IsDefaultPdfHandler();
        }
        var isDefaultPdf = _isDefaultPdfCached ?? false;
        _defaultPdfBtn.Text = isDefaultPdf ? Strings.Get("DefaultPdfActive") : Strings.Get("SetDefaultPdf");
        _defaultPdfBtn.Icon = isDefaultPdf ? IconKind.Check : IconKind.None;
        _defaultPdfBtn.IsActive = isDefaultPdf;
        _defaultPdfBtn.BackColor = Theme.Surface;
        _defaultPdfBtn.AccessibleName = _defaultPdfBtn.Text;
        _defaultPdfHint.Text = Strings.Get("DefaultPdfSettingsHint");
        _defaultPdfHint.ForeColor = Theme.TextMuted;
        _defaultPdfHint.Visible = _activeStep == 1 && _showDefaultPdfHint && !isDefaultPdf;
        LayoutDefaultPdfButton(ScaleFactor);

        _restoreTitle.Text = Strings.Get("OnboardingRestoreSessionTitle");
        _restoreTitle.ForeColor = Theme.Text;
        _restoreTitle.BackColor = Theme.Surface;
        _restoreDesc.Text = Strings.Get("OnboardingRestoreSessionDesc");
        _restoreDesc.ForeColor = Theme.TextMuted;
        _restoreDesc.BackColor = Theme.Surface;
        _restoreBtn.Checked = _settings.RestoreSession;
        _restoreBtn.BackColor = Theme.Surface;
        _restoreBtn.AccessibleName = _restoreTitle.Text;

        _rememberTitle.Text = Strings.Get("OnboardingRememberPageTitle");
        _rememberTitle.ForeColor = Theme.Text;
        _rememberTitle.BackColor = Theme.Surface;
        _rememberDesc.Text = Strings.Get("OnboardingRememberPageDesc");
        _rememberDesc.ForeColor = Theme.TextMuted;
        _rememberDesc.BackColor = Theme.Surface;
        _rememberBtn.Checked = _settings.RememberPagePosition;
        _rememberBtn.BackColor = Theme.Surface;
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
        _nextButton.Text = Strings.Get(_activeStep < StepCount - 1 ? "OnboardingNext" : "OnboardingFinish");
        _nextButton.AccessibleName = _nextButton.Text;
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

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        DwmWindow.TrySetTransitionsForcedDisabled(Handle, disabled: true);
        TrayMenuChrome.ApplyWindowRounding(this, (int)Math.Round(14 * ScaleFactor));
        _lastRoundedSize = ClientSize;
        _cloaked = DwmWindow.TrySetCloaked(Handle, true);
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        FitToWorkArea();
        TrayMenuChrome.ApplyWindowRounding(this, (int)Math.Round(14 * ScaleFactor));
        _lastRoundedSize = ClientSize;
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (IsHandleCreated && ClientSize != _lastRoundedSize && ClientSize.Width > 2 && ClientSize.Height > 2)
        {
            TrayMenuChrome.ApplyWindowRounding(this, (int)Math.Round(14 * ScaleFactor));
            _lastRoundedSize = ClientSize;
        }
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        try
        {
            LayoutChrome();
            FitToWorkArea();
            Update();
        }
        finally
        {
            RevealModal();
        }
        FocusActiveStepControl();
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        if (!_hasActivatedOnce)
        {
            _hasActivatedOnce = true;
            return;
        }
        if (_activeStep == 1)
        {
            _isDefaultPdfCached = null;
            RefreshContent();
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        UncloakIfNeeded();
        base.OnFormClosing(e);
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
        ToolButton or KeyHintButton or ThemeCard or TintSwatch or SettingsDialog.SettingsToggleSwitch;

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        ThemePainter.PrepareHighQuality(g);
        var radius = (int)Math.Round(14 * ScaleFactor);
        var rect = new Rectangle(0, 0, Math.Max(1, ClientSize.Width - 1), Math.Max(1, ClientSize.Height - 1));
        ThemePainter.DrawRounded(g, rect, radius, Theme.AboutCardBorder, 1.25f);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            UncloakIfNeeded();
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
            var g = e.Graphics;
            ThemePainter.PrepareHighQuality(g);
            var accent = Theme.CurrentTheme == AppTheme.Gray ? Theme.Text : Theme.Accent;
            var rect = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
            var bg = State == StepPillState.Active ? Theme.ModalAccentBadgeFill : Theme.SurfaceAlt;
            var border = State switch
            {
                StepPillState.Active => Theme.ModalAccentBadgeBorder,
                StepPillState.Done => Theme.BorderStrong,
                _ => Theme.Border,
            };
            var fg = State switch
            {
                StepPillState.Active => accent,
                StepPillState.Done => Theme.Text,
                _ => Theme.TextMuted,
            };

            ThemePainter.FillRounded(g, rect, rect.Height / 2, bg);
            ThemePainter.DrawRounded(g, rect, rect.Height / 2, border);
            if (State == StepPillState.Done)
            {
                var scale = DeviceDpi > 0 ? DeviceDpi / 96f : 1f;
                var iconSize = Math.Max(10, (int)Math.Round(11 * scale));
                var textSize = TextRenderer.MeasureText(g, LabelText, Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                var gap = Math.Max(3, (int)Math.Round(4 * scale));
                var totalW = Math.Min(Width - 8, iconSize + gap + textSize.Width);
                var startX = Math.Max(4, (Width - totalW) / 2);
                Icons.Draw(g, IconKind.Check, new Rectangle(startX, (Height - iconSize) / 2, iconSize, iconSize), accent, 1.55f);
                var textRect = new Rectangle(startX + iconSize + gap, 0, Math.Max(1, Width - (startX + iconSize + gap) - 4), Height);
                TextRenderer.DrawText(g, LabelText, Font, textRect, fg, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }
            else
            {
                TextRenderer.DrawText(g, LabelText, Font, ClientRectangle, fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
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
            var scale = DeviceDpi > 0 ? DeviceDpi / 96f : 1f;
            var accent = Theme.CurrentTheme == AppTheme.Gray ? Theme.Text : Theme.Accent;
            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            ThemePainter.FillRounded(e.Graphics, rect, 10, Theme.Surface);
            ThemePainter.DrawRounded(e.Graphics, rect, 10, Theme.Border);

            var badgeSize = Math.Max(28, (int)Math.Round(34 * scale));
            var iconBox = new Rectangle((int)Math.Round(14 * scale), (Height - badgeSize) / 2, badgeSize, badgeSize);
            ThemePainter.FillRounded(e.Graphics, iconBox, 8, Theme.ModalAccentBadgeFill);
            ThemePainter.DrawRounded(e.Graphics, iconBox, 8, Theme.ModalAccentBadgeBorder);
            var iconSize = Math.Max(14, (int)Math.Round(18 * scale));
            Icons.Draw(e.Graphics, _icon, new Rectangle(iconBox.X + (badgeSize - iconSize) / 2, iconBox.Y + (badgeSize - iconSize) / 2, iconSize, iconSize), accent, 1.45f);

            var textX = iconBox.Right + (int)Math.Round(14 * scale);
            var textW = Math.Max(40, Width - textX - (int)Math.Round(14 * scale));
            using var titleFont = new Font("Segoe UI", 9.5f, FontStyle.Bold, GraphicsUnit.Point);
            using var descFont = new Font("Segoe UI", 8.5f, FontStyle.Regular, GraphicsUnit.Point);
            TextRenderer.DrawText(e.Graphics, TitleText, titleFont, new Rectangle(textX, 9, textW, 20), Theme.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(e.Graphics, DescText, descFont, new Rectangle(textX, 30, textW, 40), Theme.TextMuted, TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        }
    }
}
