using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;
using CyberPDF.Common.I18n;
using CyberPDF.Common.Settings;
using CyberPDF.UI.Services;
using CyberPDF.UI.Theming;

namespace CyberPDF.UI.Controls;

/// <summary>
/// Frameless "About CyberPDF" modal aligned with CyberNotes's AboutModal design:
/// rounded card with dual ambient glows and specular hairline, crisp vector hero
/// and two-tone wordmark, collapsible System &amp; Updates card with keyboard
/// shortcuts action, optional randomized suite strip, and footer links with
/// diagnostics copy feedback.
/// </summary>
public sealed class AboutDialog : Form
{
    private const string RepoUrl = "https://github.com/CyberGems/CyberPDF";
    private const string DonateUrl = $"{RepoUrl}#%EF%B8%8F-donate";
    private const string SiteUrl = "https://cybergems.org";
    private const string SuiteUrl = $"{SiteUrl}/#apps";

    private const int LogicalWidth = 440;
    private const int CardRadius = 14;
    private const int SidePad = 24;
    private const int FooterHeight = 48;

    private enum UpdateUiState
    {
        Idle,
        Checking,
        UpToDate,
        Available,
        Error,
    }

    private sealed record SuiteAppEntry(string Slug, string FileName, string PitchKey, string Site);

    private static readonly ConcurrentDictionary<string, Image?> EmbeddedImageCache = new(StringComparer.OrdinalIgnoreCase);

    private readonly bool _autoCheckUpdates;
    private readonly bool _showSuiteRecommendations;
    private readonly List<SuiteAppEntry> _suitePicks;
    private readonly List<AboutButton> _suiteButtons = [];
    private readonly ThemedToolTip _toolTip = new();
    private readonly System.Windows.Forms.Timer _copiedTimer = new() { Interval = 1800 };
    private CancellationTokenSource? _checkCts;

    private readonly AboutButton _closeButton;
    private readonly AboutButton _checkUpdatesBtn;
    private readonly AboutButton _shortcutsBtn;
    private readonly AboutButton _moreSuiteBtn;
    private readonly AboutButton _brandFooterBtn;
    private readonly AboutButton _copyDiagBtn;
    private readonly AboutButton _starBtn;
    private readonly AboutButton _donateBtn;
    private readonly List<AboutButton> _footerIconButtons = [];

    private readonly Panel _versionBadges = new();
    private readonly VersionBadge _installedBadge = new(false);
    private readonly Label _versionArrow = new();
    private readonly VersionBadge _availableBadge = new(true);

    private Font? _versionLabelFont;
    private Font? _descFont;
    private Font? _sectionFont;
    private Font? _actionFont;
    private Font? _statusHeadlineFont;
    private Font? _statusDetailFont;
    private Font? _badgeFont;
    private Font? _arrowFont;
    private Font? _ghostLinkFont;
    private Font? _footerBrandFont;

    private float _scale = 1f;
    private bool _scaleInitialized;
    private bool _buildingLayout;
    private UpdateUiState _updateState = UpdateUiState.Idle;
    private string? _availableReleaseUrl;
    private string? _statusNoteText;
    private string _availableVersionText = string.Empty;
    private bool _checking;
    private bool _diagCopied;
    private bool _cloaked;
    private string _starStatusKey = "GitHubStar";

    // Cached layout geometry used by both backdrop painting and interactive placement.
    private Rectangle _heroRect;
    private Rectangle _wordmarkRect;
    private int _wordmarkYCenter;
    private Rectangle _versionRect;
    private Rectangle _descRect;
    private Rectangle _editScopeRect;
    private Rectangle _maintenanceHeaderRect;
    private Rectangle _maintenanceCardRect;
    private Rectangle _statusHeadlineRect;
    private Rectangle _statusDetailRect;
    private Rectangle _suiteHeaderRect;
    private Rectangle _footerRect;

    private Bitmap? _backdropCache;
    private AppTheme _backdropTheme;
    private string _backdropTint = AccentTints.Cyan;
    private Size _backdropSize;
    private float _backdropScale;
    private UpdateUiState _backdropUpdateState;
    private string _backdropVersionText = string.Empty;

    public bool OpenShortcutsRequested { get; private set; }

    internal bool OpenUpdateNoticeRequested { get; private set; }

    internal UpdateCheckResult? AvailableUpdateResult { get; private set; }

    public AboutDialog(bool autoCheckUpdates = false, bool showSuiteRecommendations = true)
    {
        _autoCheckUpdates = autoCheckUpdates;
        _showSuiteRecommendations = showSuiteRecommendations;
        _suitePicks = _showSuiteRecommendations ? PickRandomSuiteApps(4) : [];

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
        Text = Strings.Get("AboutTitle");
        MouseDown += DragMouseDown;

        _closeButton = new AboutButton(AboutButtonVariant.CloseIcon)
        {
            Icon = IconKind.Close,
            AccessibleName = Strings.Get("CloseWindow"),
        };
        _closeButton.Click += (_, _) => Close();
        _toolTip.Attach(_closeButton, () => Strings.Get("CloseWindow"), () => "Esc");
        Controls.Add(_closeButton);

        _checkUpdatesBtn = new AboutButton(AboutButtonVariant.ActionRow)
        {
            Icon = IconKind.Reload,
            Text = Strings.Get("CheckUpdates"),
            AccessibleName = Strings.Get("CheckUpdates"),
        };
        _checkUpdatesBtn.Click += (_, _) =>
        {
            if (AvailableUpdateResult is not null)
            {
                OpenUpdateNoticeRequested = true;
                Close();
                return;
            }
            if (!string.IsNullOrEmpty(_availableReleaseUrl))
            {
                OpenUrl(_availableReleaseUrl);
                return;
            }
            _ = CheckForUpdatesAsync();
        };
        Controls.Add(_checkUpdatesBtn);

        _shortcutsBtn = new AboutButton(AboutButtonVariant.ActionRow)
        {
            Icon = IconKind.Keyboard,
            Text = Strings.Get("ShortcutsSheetTitle"),
            AccessibleName = Strings.Get("ShortcutsSheetTitle"),
        };
        _shortcutsBtn.Click += (_, _) =>
        {
            OpenShortcutsRequested = true;
            Close();
        };
        _toolTip.Attach(_shortcutsBtn, () => Strings.Get("ShortcutsSheetTitle"), () => "Ctrl+/");
        Controls.Add(_shortcutsBtn);

        _versionBadges.BackColor = Color.Transparent;
        _versionBadges.Visible = false;
        _installedBadge.Cursor = Cursors.Hand;
        _installedBadge.Click += OpenAvailableRelease;
        _versionArrow.Text = "→";
        _versionArrow.BackColor = Color.Transparent;
        _versionArrow.ForeColor = Theme.TextMuted;
        _versionArrow.TextAlign = ContentAlignment.MiddleCenter;
        _versionArrow.Cursor = Cursors.Hand;
        _versionArrow.Click += OpenAvailableRelease;
        _availableBadge.Cursor = Cursors.Hand;
        _availableBadge.Click += OpenAvailableRelease;
        _versionBadges.Controls.Add(_installedBadge);
        _versionBadges.Controls.Add(_versionArrow);
        _versionBadges.Controls.Add(_availableBadge);
        Controls.Add(_versionBadges);

        foreach (var app in _suitePicks)
        {
            var iconImg = LoadEmbeddedImage(app.FileName);
            var tile = new AboutButton(AboutButtonVariant.SuiteTile)
            {
                TileImage = iconImg,
                AccessibleName = Strings.Get(app.PitchKey),
            };
            var url = app.Site;
            var pitchKey = app.PitchKey;
            tile.Click += (_, _) => OpenUrl(url);
            _toolTip.Attach(tile, () => Strings.Get(pitchKey), null);
            _suiteButtons.Add(tile);
            Controls.Add(tile);
        }

        _moreSuiteBtn = new AboutButton(AboutButtonVariant.GhostLink)
        {
            Text = $"{Strings.Get("AboutSuiteMore")} →",
            AccessibleName = Strings.Get("AboutSuiteMore"),
            Visible = _showSuiteRecommendations,
        };
        _moreSuiteBtn.Click += (_, _) => OpenUrl(SuiteUrl);
        Controls.Add(_moreSuiteBtn);

        _brandFooterBtn = new AboutButton(AboutButtonVariant.FooterBrand)
        {
            Text = "© CyberGems · 2026",
            AccessibleName = Strings.Get("WebsiteTooltip"),
        };
        _brandFooterBtn.Click += (_, _) => OpenUrl(SiteUrl);
        _toolTip.Attach(_brandFooterBtn, () => Strings.Get("WebsiteTooltip"), null);
        Controls.Add(_brandFooterBtn);

        _copyDiagBtn = new AboutButton(AboutButtonVariant.FooterIcon);
        _starBtn = new AboutButton(AboutButtonVariant.FooterIcon);
        _donateBtn = new AboutButton(AboutButtonVariant.FooterIcon);

        var linkButtons = new (AboutButton Button, IconKind Icon, string TooltipKey, Action OnClick)[]
        {
            (new AboutButton(AboutButtonVariant.FooterIcon), IconKind.Gem, "WebsiteTooltip", () => OpenUrl(SiteUrl)),
            (new AboutButton(AboutButtonVariant.FooterIcon), IconKind.BookOpen, "DocsTooltip", () => OpenUrl(Strings.Get("DocsUrl"))),
            (new AboutButton(AboutButtonVariant.FooterIcon), IconKind.GitHub, "GitHubTooltip", () => OpenUrl(RepoUrl)),
            (new AboutButton(AboutButtonVariant.FooterIcon), IconKind.Bug, "IssuesTooltip", () => OpenUrl($"{RepoUrl}/issues")),
            (_copyDiagBtn, IconKind.Copy, "CopyDiagnostics", CopyDiagnosticsToClipboard),
            (new AboutButton(AboutButtonVariant.FooterIcon), IconKind.Tag, "ReleasesTooltip", () => OpenUrl($"{RepoUrl}/releases")),
            (_starBtn, IconKind.Star, "GitHubStar", () => _ = GiveStarAsync()),
            (_donateBtn, IconKind.Heart, "DonateTooltip", () => OpenUrl(DonateUrl)),
        };

        foreach (var entry in linkButtons)
        {
            entry.Button.Icon = entry.Icon;
            entry.Button.AccessibleName = Strings.Get(entry.TooltipKey);
            var action = entry.OnClick;
            entry.Button.Click += (_, _) => action();

            if (ReferenceEquals(entry.Button, _starBtn))
            {
                _toolTip.Attach(entry.Button, () => Strings.Get(_starStatusKey), null);
            }
            else if (ReferenceEquals(entry.Button, _copyDiagBtn))
            {
                _toolTip.Attach(entry.Button, () => Strings.Get(_diagCopied ? "DiagnosticsCopied" : "CopyDiagnostics"), null);
            }
            else
            {
                var key = entry.TooltipKey;
                _toolTip.Attach(entry.Button, () => Strings.Get(key), null);
            }

            _footerIconButtons.Add(entry.Button);
            Controls.Add(entry.Button);
        }

        _donateBtn.IconColorOverride = Theme.DonateHeart;

        _copiedTimer.Tick += (_, _) =>
        {
            _copiedTimer.Stop();
            _diagCopied = false;
            _copyDiagBtn.Icon = IconKind.Copy;
            _copyDiagBtn.IconColorOverride = null;
            _copyDiagBtn.Invalidate();
        };

        if (_autoCheckUpdates)
        {
            _updateState = UpdateUiState.Checking;
            _checkUpdatesBtn.Enabled = false;
        }

        _scale = ResolveInitialScale();
        RebuildFonts();
        RebuildLayout(recenterVertically: false);

        if (_autoCheckUpdates)
        {
            Shown += (_, _) => _ = CheckForUpdatesAsync();
        }
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            // Fixed-width modal: clip children so dynamic updates paint cleanly.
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
                RebuildLayout(recenterVertically: false);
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
            RebuildLayout(recenterVertically: false);
            if (Owner is { IsDisposed: false })
            {
                var ownerCenter = new Point(
                    Owner.Left + Owner.Width / 2,
                    Owner.Top + Owner.Height / 2);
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
        RebuildLayout(recenterVertically: false);
        InvalidateBackdrop();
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
    }

    private void RevealModal()
    {
        if (IsHandleCreated && !IsDisposed)
        {
            ModalBackdrop.RevealWithDialog(this);
        }
        _cloaked = false;
    }

    internal void ApplyProbeUpdateState(string state)
    {
        var normalized = state.Trim().ToLowerInvariant();
        AvailableUpdateResult = null;
        _statusNoteText = null;
        switch (normalized)
        {
            case "available":
                // Derive the sample newer version from the build instead of
                // hardcoding a release number that drifts with every bump.
                var installed = Version.Parse(AppVersion.Format());
                _availableVersionText = new Version(
                    installed.Major,
                    installed.Minor,
                    Math.Max(0, installed.Build) + 1).ToString(3);
                _availableReleaseUrl = $"{RepoUrl}/releases/latest";
                _checkUpdatesBtn.Text = Strings.Get(AppPaths.IsPortable ? "UpdateDownloadPortable" : "UpdateDownload");
                _checkUpdatesBtn.AccessibleName = _checkUpdatesBtn.Text;
                _checkUpdatesBtn.Enabled = true;
                SetUpdateState(UpdateUiState.Available);
                break;
            case "uptodate":
                _availableVersionText = string.Empty;
                _availableReleaseUrl = null;
                _checkUpdatesBtn.Text = Strings.Get("CheckUpdates");
                _checkUpdatesBtn.AccessibleName = _checkUpdatesBtn.Text;
                _checkUpdatesBtn.Enabled = true;
                SetUpdateState(UpdateUiState.UpToDate);
                break;
            case "checking":
                _availableVersionText = string.Empty;
                _availableReleaseUrl = null;
                _checkUpdatesBtn.Text = Strings.Get("CheckUpdates");
                _checkUpdatesBtn.AccessibleName = _checkUpdatesBtn.Text;
                _checkUpdatesBtn.Enabled = false;
                SetUpdateState(UpdateUiState.Checking);
                break;
            case "error":
                _availableVersionText = string.Empty;
                _availableReleaseUrl = null;
                _checkUpdatesBtn.Text = Strings.Get("CheckUpdates");
                _checkUpdatesBtn.AccessibleName = _checkUpdatesBtn.Text;
                _checkUpdatesBtn.Enabled = true;
                SetUpdateState(UpdateUiState.Error);
                break;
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
        DisposeFonts();
        _versionLabelFont = new Font("Segoe UI", 11f * _scale, FontStyle.Bold, GraphicsUnit.Pixel);
        _descFont = new Font("Segoe UI", 12.5f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
        _sectionFont = new Font("Segoe UI", 10f * _scale, FontStyle.Bold, GraphicsUnit.Pixel);
        _actionFont = new Font("Segoe UI Semibold", 12.5f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
        _statusHeadlineFont = new Font("Segoe UI Semibold", 12.5f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
        _statusDetailFont = new Font("Segoe UI", 11.5f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
        _badgeFont = new Font("Segoe UI", 11f * _scale, FontStyle.Bold, GraphicsUnit.Pixel);
        _arrowFont = new Font("Segoe UI", 12f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
        _ghostLinkFont = new Font("Segoe UI Semibold", 11.5f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
        _footerBrandFont = new Font("Segoe UI Semibold", 11f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);

        _checkUpdatesBtn.Font = _actionFont;
        _shortcutsBtn.Font = _actionFont;
        _installedBadge.Font = _badgeFont;
        _availableBadge.Font = _badgeFont;
        _versionArrow.Font = _arrowFont;
        _moreSuiteBtn.Font = _ghostLinkFont;
        _brandFooterBtn.Font = _footerBrandFont;
    }

    private void DisposeFonts()
    {
        _versionLabelFont?.Dispose();
        _descFont?.Dispose();
        _sectionFont?.Dispose();
        _actionFont?.Dispose();
        _statusHeadlineFont?.Dispose();
        _statusDetailFont?.Dispose();
        _badgeFont?.Dispose();
        _arrowFont?.Dispose();
        _ghostLinkFont?.Dispose();
        _footerBrandFont?.Dispose();
        _versionLabelFont = null;
        _descFont = null;
        _sectionFont = null;
        _actionFont = null;
        _statusHeadlineFont = null;
        _statusDetailFont = null;
        _badgeFont = null;
        _arrowFont = null;
        _ghostLinkFont = null;
        _footerBrandFont = null;
    }

    private void RebuildLayout(bool recenterVertically)
    {
        if (_buildingLayout)
        {
            return;
        }
        _buildingLayout = true;
        try
        {
            var oldHeight = Height;
            var width = S(LogicalWidth);
            var pad = S(SidePad);
            var innerW = width - pad * 2;
            var scale = _scale;

            foreach (var btn in new[]
                     {
                         _closeButton, _checkUpdatesBtn, _shortcutsBtn, _moreSuiteBtn, _brandFooterBtn
                     })
            {
                btn.ScaleFactor = scale;
            }
            foreach (var btn in _suiteButtons)
            {
                btn.ScaleFactor = scale;
            }
            foreach (var btn in _footerIconButtons)
            {
                btn.ScaleFactor = scale;
            }

            // Close button (top-right).
            var closeSize = S(28);
            _closeButton.Bounds = new Rectangle(width - S(12) - closeSize, S(12), closeSize, closeSize);

            // Hero section.
            var y = S(28);
            var heroSize = S(72);
            _heroRect = new Rectangle((width - heroSize) / 2, y, heroSize, heroSize);
            y += heroSize + S(12);

            var wordmarkH = S(32);
            _wordmarkRect = new Rectangle(pad, y, innerW, wordmarkH);
            _wordmarkYCenter = y + wordmarkH / 2;
            y += wordmarkH + S(2);

            var versionH = S(18);
            _versionRect = new Rectangle(pad, y, innerW, versionH);
            y += versionH + S(10);

            var descText = Strings.Get("AboutDesc");
            var descWidth = Math.Max(S(200), innerW - S(24));
            var descMeasure = MeasureTextAccurate(
                descText,
                _descFont!,
                TextFormatFlags.WordBreak | TextFormatFlags.HorizontalCenter | TextFormatFlags.TextBoxControl,
                descWidth);
            var descH = Math.Max(S(22), descMeasure.Height + S(4));
            _descRect = new Rectangle((width - descWidth) / 2, y, descWidth, descH);
            y += descH + S(8);

            var scopeText = Strings.Get("AboutEditScope");
            var scopeMeasure = MeasureTextAccurate(
                scopeText,
                _statusDetailFont!,
                TextFormatFlags.WordBreak | TextFormatFlags.HorizontalCenter | TextFormatFlags.TextBoxControl,
                descWidth);
            var scopeH = Math.Max(S(18), scopeMeasure.Height + S(2));
            _editScopeRect = new Rectangle((width - descWidth) / 2, y, descWidth, scopeH);
            y += scopeH + S(16);

            // System & Updates section header.
            var sectionH = S(16);
            _maintenanceHeaderRect = new Rectangle(pad, y, innerW, sectionH);
            y += sectionH + S(10);

            // .about-maintenance rounded card container.
            var cardPad = S(12);
            var btnGap = S(8);
            var actionBtnH = S(36);
            var cardInnerW = innerW - cardPad * 2;
            var cardTop = y;
            var cy = cardTop + cardPad;

            _statusHeadlineRect = Rectangle.Empty;
            _statusDetailRect = Rectangle.Empty;
            _versionBadges.Visible = false;

            if (_updateState != UpdateUiState.Idle)
            {
                switch (_updateState)
                {
                    case UpdateUiState.Checking:
                    case UpdateUiState.Error:
                        _statusDetailRect = new Rectangle(pad + cardPad, cy, cardInnerW, S(20));
                        cy += S(20) + S(10);
                        break;

                    case UpdateUiState.UpToDate:
                        _statusHeadlineRect = new Rectangle(pad + cardPad, cy, cardInnerW, S(18));
                        cy += S(18) + S(3);
                        _statusDetailRect = new Rectangle(pad + cardPad, cy, cardInnerW, S(18));
                        cy += S(18) + S(12);
                        break;

                    case UpdateUiState.Available:
                        _statusHeadlineRect = new Rectangle(pad + cardPad, cy, cardInnerW, S(18));
                        cy += S(18) + S(6);
                        var badgesH = S(22);
                        _versionBadges.Bounds = new Rectangle(pad + cardPad, cy, cardInnerW, badgesH);
                        LayoutVersionBadges(AppVersion.Format(), _availableVersionText);
                        _versionBadges.Visible = true;
                        cy += badgesH;
                        if (!string.IsNullOrEmpty(_statusNoteText))
                        {
                            cy += S(6);
                            var noteMeasure = MeasureTextAccurate(
                                _statusNoteText,
                                _statusDetailFont!,
                                TextFormatFlags.WordBreak | TextFormatFlags.HorizontalCenter | TextFormatFlags.TextBoxControl,
                                cardInnerW);
                            var noteH = Math.Max(S(18), noteMeasure.Height + S(2));
                            _statusDetailRect = new Rectangle(pad + cardPad, cy, cardInnerW, noteH);
                            cy += noteH;
                        }
                        cy += S(12);
                        break;
                }
            }

            _checkUpdatesBtn.Bounds = new Rectangle(pad + cardPad, cy, cardInnerW, actionBtnH);
            cy += actionBtnH + btnGap;
            _shortcutsBtn.Bounds = new Rectangle(pad + cardPad, cy, cardInnerW, actionBtnH);
            cy += actionBtnH + cardPad;

            _maintenanceCardRect = new Rectangle(pad, cardTop, innerW, cy - cardTop);
            y = cy;

            // Optional "More from CyberGems" section.
            if (_showSuiteRecommendations && _suiteButtons.Count > 0)
            {
                y += S(20);
                _suiteHeaderRect = new Rectangle(pad, y, innerW, sectionH);
                y += sectionH + S(12);

                var tileSize = S(42);
                var tileGap = S(10);
                var rowW = _suiteButtons.Count * tileSize + (_suiteButtons.Count - 1) * tileGap;
                var rx = (width - rowW) / 2;
                foreach (var btn in _suiteButtons)
                {
                    btn.Bounds = new Rectangle(rx, y, tileSize, tileSize);
                    btn.Visible = true;
                    rx += tileSize + tileGap;
                }
                y += tileSize + S(8);

                var moreTextSize = MeasureTextAccurate(_moreSuiteBtn.Text, _ghostLinkFont!, TextFormatFlags.SingleLine);
                var moreW = moreTextSize.Width + S(22);
                var moreH = S(26);
                _moreSuiteBtn.Bounds = new Rectangle((width - moreW) / 2, y, moreW, moreH);
                _moreSuiteBtn.Visible = true;
                y += moreH + S(18);
            }
            else
            {
                _suiteHeaderRect = Rectangle.Empty;
                foreach (var btn in _suiteButtons)
                {
                    btn.Visible = false;
                }
                _moreSuiteBtn.Visible = false;
                y += S(22);
            }

            // Footer band.
            var footerH = S(FooterHeight);
            _footerRect = new Rectangle(0, y, width, footerH);
            var footerCenterY = y + footerH / 2;

            var iconBtnSize = S(28);
            var iconGap = S(3);
            var rightX = width - S(14) - iconBtnSize;
            for (var i = _footerIconButtons.Count - 1; i >= 0; i--)
            {
                _footerIconButtons[i].Bounds = new Rectangle(rightX, footerCenterY - iconBtnSize / 2, iconBtnSize, iconBtnSize);
                rightX -= iconBtnSize + iconGap;
            }

            var firstIconLeft = _footerIconButtons.Count > 0 ? _footerIconButtons[0].Left : width - S(14);
            var brandLeft = S(14);
            var maxBrandW = Math.Max(S(60), firstIconLeft - brandLeft - S(8));
            var brandSize = MeasureTextAccurate(_brandFooterBtn.Text, _footerBrandFont!, TextFormatFlags.SingleLine);
            var brandW = Math.Min(maxBrandW, brandSize.Width + S(16));
            var brandH = S(26);
            _brandFooterBtn.Bounds = new Rectangle(brandLeft, footerCenterY - brandH / 2, brandW, brandH);

            var totalHeight = y + footerH;
            var sizeChanged = ClientSize.Width != width || ClientSize.Height != totalHeight;
            ClientSize = new Size(width, totalHeight);

            if (recenterVertically && IsHandleCreated && Visible && oldHeight > 0 && oldHeight != totalHeight)
            {
                var newTop = Top + (oldHeight - totalHeight) / 2;
                var area = Screen.FromControl(this).WorkingArea;
                newTop = Math.Clamp(newTop, area.Top + S(8), Math.Max(area.Top + S(8), area.Bottom - totalHeight - S(8)));
                Top = newTop;
            }

            if (IsHandleCreated && sizeChanged)
            {
                TrayMenuChrome.ApplyWindowRounding(this, S(CardRadius));
            }
            InvalidateBackdrop();
        }
        finally
        {
            _buildingLayout = false;
        }
    }

    private static Size MeasureTextAccurate(string text, Font font, TextFormatFlags flags, int maxWidth = int.MaxValue)
    {
        using var bmp = new Bitmap(1, 1, PixelFormat.Format32bppRgb);
        using var g = Graphics.FromImage(bmp);
        return TextRenderer.MeasureText(g, text, font, new Size(maxWidth, int.MaxValue), flags);
    }

    private void LayoutVersionBadges(string installedVersion, string availableVersion)
    {
        var installed = installedVersion.TrimStart('v', 'V');
        var available = availableVersion.TrimStart('v', 'V');
        var installedText = "v" + installed;
        var availableText = "v" + available;
        var gap = S(8);
        var padding = S(16);
        var badgeH = _versionBadges.Height;

        const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
        var installedWidth = MeasureTextAccurate(installedText, _badgeFont!, flags).Width + padding;
        var availableWidth = MeasureTextAccurate(availableText, _badgeFont!, flags).Width + padding;
        var arrowWidth = Math.Max(S(14), MeasureTextAccurate(_versionArrow.Text, _arrowFont!, flags).Width + S(2));
        var totalWidth = installedWidth + gap + arrowWidth + gap + availableWidth;
        var x = Math.Max(0, (_versionBadges.Width - totalWidth) / 2);

        _installedBadge.Bounds = new Rectangle(x, 0, installedWidth, badgeH);
        _installedBadge.Text = installedText;
        _installedBadge.AccessibleName = Strings.Format("InstalledVersion", installed);
        _versionArrow.Bounds = new Rectangle(x + installedWidth + gap, 0, arrowWidth, badgeH);
        _availableBadge.Bounds = new Rectangle(_versionArrow.Right + gap, 0, availableWidth, badgeH);
        _availableBadge.Text = availableText;
        _availableBadge.AccessibleName = Strings.Format("AvailableVersion", available);
    }

    private async Task GiveStarAsync()
    {
        _starBtn.Enabled = false;
        _starStatusKey = "GitHubStarBusy";
        _starBtn.AccessibleName = Strings.Get(_starStatusKey);
        var result = await GitHubStarService.StarAsync();
        if (IsDisposed)
        {
            return;
        }
        _starStatusKey = $"GitHubStar{result}";
        _starBtn.AccessibleName = Strings.Get(_starStatusKey);
        _starBtn.Icon = result == GitHubStarResult.Starred ? IconKind.StarFilled : IconKind.Star;
        _starBtn.Enabled = result != GitHubStarResult.Starred;
        _starBtn.Invalidate();
    }

    private void OpenAvailableRelease(object? sender, EventArgs e)
    {
        if (AvailableUpdateResult is not null)
        {
            OpenUpdateNoticeRequested = true;
            Close();
            return;
        }
        if (!string.IsNullOrEmpty(_availableReleaseUrl))
        {
            OpenUrl(_availableReleaseUrl);
        }
    }

    private async Task CheckForUpdatesAsync()
    {
        if (_checking || IsDisposed)
        {
            return;
        }

        _checking = true;
        AvailableUpdateResult = null;
        _availableReleaseUrl = null;
        _statusNoteText = null;
        _availableVersionText = string.Empty;
        _checkUpdatesBtn.Text = Strings.Get("CheckUpdates");
        _checkUpdatesBtn.AccessibleName = _checkUpdatesBtn.Text;
        _checkUpdatesBtn.Enabled = false;
        SetUpdateState(UpdateUiState.Checking);

        _checkCts?.Cancel();
        _checkCts?.Dispose();
        _checkCts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var token = _checkCts.Token;

        try
        {
            var result = await UpdateService.CheckForUpdatesAsync(token);
            if (IsDisposed)
            {
                return;
            }

            switch (result.Status)
            {
                case UpdateCheckStatus.Available:
                    AvailableUpdateResult = result;
                    _availableReleaseUrl = result.ReleaseUrl;
                    _availableVersionText = result.LatestVersionLabel.TrimStart('v', 'V');
                    _statusNoteText = null;
                    _checkUpdatesBtn.Text = Strings.Get(result.IsPortable ? "UpdateDownloadPortable" : "UpdateDownload");
                    _checkUpdatesBtn.AccessibleName = _checkUpdatesBtn.Text;
                    SetUpdateState(UpdateUiState.Available);
                    break;

                case UpdateCheckStatus.PackageUnavailable:
                    AvailableUpdateResult = null;
                    _availableReleaseUrl = result.ReleaseUrl;
                    _availableVersionText = result.LatestVersionLabel.TrimStart('v', 'V');
                    _statusNoteText = Strings.Get("UpdatePackageUnavailable");
                    _checkUpdatesBtn.Text = Strings.Get("UpdateViewRelease");
                    _checkUpdatesBtn.AccessibleName = _checkUpdatesBtn.Text;
                    SetUpdateState(UpdateUiState.Available);
                    break;

                case UpdateCheckStatus.UpToDate:
                    AvailableUpdateResult = null;
                    _availableReleaseUrl = null;
                    _statusNoteText = null;
                    _checkUpdatesBtn.Text = Strings.Get("CheckUpdates");
                    _checkUpdatesBtn.AccessibleName = _checkUpdatesBtn.Text;
                    SetUpdateState(UpdateUiState.UpToDate);
                    break;

                default:
                    AvailableUpdateResult = null;
                    _availableReleaseUrl = null;
                    _statusNoteText = null;
                    _checkUpdatesBtn.Text = Strings.Get("CheckUpdates");
                    _checkUpdatesBtn.AccessibleName = _checkUpdatesBtn.Text;
                    SetUpdateState(UpdateUiState.Error);
                    break;
            }
        }
        catch (OperationCanceledException)
        {
            if (!IsDisposed)
            {
                SetUpdateState(UpdateUiState.Error);
            }
        }
        finally
        {
            _checking = false;
            if (!IsDisposed)
            {
                _checkUpdatesBtn.Enabled = true;
            }
        }
    }

    private void SetUpdateState(UpdateUiState state)
    {
        _updateState = state;
        RebuildLayout(recenterVertically: true);
        Invalidate(true);
    }

    private void CopyDiagnosticsToClipboard()
    {
        if (DiagnosticInfo.CopyToClipboard())
        {
            _diagCopied = true;
            _copyDiagBtn.Icon = IconKind.Check;
            _copyDiagBtn.IconColorOverride = Theme.StatusSuccess;
            _copyDiagBtn.Invalidate();
            _copiedTimer.Stop();
            _copiedTimer.Start();
        }
    }

    private static List<SuiteAppEntry> PickRandomSuiteApps(int count)
    {
        var pool = SuiteCatalog.Load("cyberpdf")
            .Select(app => new SuiteAppEntry(app.Slug, $"{app.Slug}.png", SuiteCatalog.PitchKeyFor(app.Slug), app.Site))
            .ToArray();
        Random.Shared.Shuffle(pool);
        var list = new List<SuiteAppEntry>(Math.Min(count, pool.Length));
        for (var i = 0; i < Math.Min(count, pool.Length); i++)
        {
            list.Add(pool[i]);
        }
        return list;
    }

    private static Image? LoadEmbeddedImage(string fileName)
    {
        return EmbeddedImageCache.GetOrAdd(fileName, static nameKey =>
        {
            var assembly = Assembly.GetExecutingAssembly();
            var resourceName = assembly.GetManifestResourceNames()
                .FirstOrDefault(n => n.EndsWith(nameKey, StringComparison.OrdinalIgnoreCase));
            if (resourceName is null)
            {
                return null;
            }
            // GDI+ reads the stream for the whole lifetime of the image.
            var stream = assembly.GetManifestResourceStream(resourceName);
            return stream is null ? null : Image.FromStream(stream);
        });
    }

    private static void OpenUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch (SystemException ex)
        {
            Core.Diagnostics.AppLog.Warn($"OpenUrl failed for {uri.AbsoluteUri}: {ex.Message}");
        }
    }

    private void InvalidateBackdrop()
    {
        _backdropCache?.Dispose();
        _backdropCache = null;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (ClientSize.Width <= 1 || ClientSize.Height <= 1)
        {
            base.OnPaintBackground(e);
            return;
        }
        EnsureBackdropCache();
        if (_backdropCache is not null)
        {
            e.Graphics.DrawImageUnscaled(_backdropCache, 0, 0);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (ClientSize.Width <= 1 || ClientSize.Height <= 1)
        {
            return;
        }
        var g = e.Graphics;
        ThemePainter.PrepareHighQuality(g);
        DrawForegroundText(g, ClientSize.Height);
    }

    private void DrawForegroundText(Graphics g, int h)
    {
        // Two-tone wordmark on the approximate blended surface at its vertical position.
        if (!_wordmarkRect.IsEmpty)
        {
            var t = Math.Clamp(_wordmarkYCenter / (float)Math.Max(1, h), 0f, 1f);
            var approxSurface = Theme.Blend(Theme.AboutCardTop, Theme.AboutCardBottom, t);
            BrandIconPainter.DrawWordmarkCentered(g, _wordmarkRect, 25f * _scale, GraphicsUnit.Pixel, approxSurface);
        }

        // Uppercase version label.
        if (!_versionRect.IsEmpty)
        {
            TextRenderer.DrawText(
                g,
                Strings.Format("VersionLabel", AppVersion.Format()).ToUpperInvariant(),
                _versionLabelFont!,
                _versionRect,
                Theme.TextMuted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        }

        // Concise description.
        if (!_descRect.IsEmpty)
        {
            TextRenderer.DrawText(
                g,
                Strings.Get("AboutDesc"),
                _descFont!,
                _descRect,
                Theme.TextMuted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
        }

        if (!_editScopeRect.IsEmpty)
        {
            TextRenderer.DrawText(
                g,
                Strings.Get("AboutEditScope"),
                _statusDetailFont!,
                _editScopeRect,
                Theme.TextMuted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
        }

        // Section header: System & Updates.
        if (!_maintenanceHeaderRect.IsEmpty)
        {
            DrawSectionHeader(g, _maintenanceHeaderRect, Strings.Get("AboutMaintenance"));
        }

        // Update status copy inside the maintenance card.
        if (_updateState == UpdateUiState.Checking && !_statusDetailRect.IsEmpty)
        {
            TextRenderer.DrawText(
                g,
                Strings.Get("UpdateChecking"),
                _statusDetailFont!,
                _statusDetailRect,
                Theme.TextMuted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        }
        else if (_updateState == UpdateUiState.Error && !_statusDetailRect.IsEmpty)
        {
            TextRenderer.DrawText(
                g,
                Strings.Get("UpdateError"),
                _statusDetailFont!,
                _statusDetailRect,
                Theme.TextMuted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        }
        else if (_updateState == UpdateUiState.UpToDate)
        {
            if (!_statusHeadlineRect.IsEmpty)
            {
                TextRenderer.DrawText(
                    g,
                    Strings.Get("UpToDateHeadline"),
                    _statusHeadlineFont!,
                    _statusHeadlineRect,
                    Theme.StatusSuccess,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            }
            if (!_statusDetailRect.IsEmpty)
            {
                TextRenderer.DrawText(
                    g,
                    Strings.Format("UpToDate", AppVersion.Format()),
                    _statusDetailFont!,
                    _statusDetailRect,
                    Theme.TextMuted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            }
        }
        else if (_updateState == UpdateUiState.Available)
        {
            if (!_statusHeadlineRect.IsEmpty)
            {
                TextRenderer.DrawText(
                    g,
                    Strings.Get("UpdateAvailableHeadline"),
                    _statusHeadlineFont!,
                    _statusHeadlineRect,
                    Theme.Accent,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            }
            if (!string.IsNullOrEmpty(_statusNoteText) && !_statusDetailRect.IsEmpty)
            {
                TextRenderer.DrawText(
                    g,
                    _statusNoteText,
                    _statusDetailFont!,
                    _statusDetailRect,
                    Theme.TextMuted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
            }
        }

        // Section header: More from CyberGems.
        if (!_suiteHeaderRect.IsEmpty)
        {
            DrawSectionHeader(g, _suiteHeaderRect, Strings.Get("AboutSuiteTitle"));
        }
    }

    private void EnsureBackdropCache()
    {
        if (_backdropCache is not null
            && _backdropSize == ClientSize
            && _backdropTheme == Theme.CurrentTheme
            && string.Equals(_backdropTint, Theme.CurrentTint, StringComparison.Ordinal)
            && Math.Abs(_backdropScale - _scale) <= 0.001f
            && _backdropUpdateState == _updateState
            && string.Equals(_backdropVersionText, _availableVersionText, StringComparison.Ordinal))
        {
            return;
        }

        _backdropCache?.Dispose();
        var w = Math.Max(2, ClientSize.Width);
        var h = Math.Max(2, ClientSize.Height);
        var radius = S(CardRadius);
        var bmp = new Bitmap(w, h, PixelFormat.Format32bppRgb);

        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Theme.AboutCardBottom);
            ThemePainter.PrepareHighQuality(g);

            var cardBounds = new Rectangle(0, 0, w - 1, h - 1);
            using var cardPath = ThemePainter.RoundedRect(cardBounds, radius);

            // Base vertical gradient.
            using (var bgBrush = new LinearGradientBrush(cardBounds, Theme.AboutCardTop, Theme.AboutCardBottom, LinearGradientMode.Vertical))
            {
                g.FillPath(bgBrush, cardPath);
            }

            // Clipped interior details: ambient glows, specular hairline, footer surface.
            var clipState = g.Save();
            g.SetClip(cardPath, CombineMode.Intersect);

            if (Theme.AboutAmbientGlowPrimary.A > 0)
            {
                var leftGlow = new Rectangle(-w / 3, -h / 3, (int)(w * 1.15), (int)(h * 0.72));
                DrawRadialGlow(g, leftGlow, Theme.AboutAmbientGlowPrimary);
            }

            if (Theme.AboutAmbientGlowSecondary.A > 0)
            {
                var rightGlow = new Rectangle((int)(w * 0.28), -h / 4, (int)(w * 0.95), (int)(h * 0.62));
                DrawRadialGlow(g, rightGlow, Theme.AboutAmbientGlowSecondary);
            }

            // Top specular highlight line fading out at both ends.
            var specLeft = Math.Max(radius, w / 10);
            var specRight = Math.Min(w - radius, w - w / 10);
            if (specRight > specLeft + 4)
            {
                using var specBrush = new LinearGradientBrush(
                    new Point(specLeft, 1),
                    new Point(specRight, 1),
                    Color.Transparent,
                    Color.Transparent);
                specBrush.InterpolationColors = new ColorBlend
                {
                    Colors = [Color.Transparent, Theme.AboutTopSpecularity, Theme.AboutTopSpecularity, Color.Transparent],
                    Positions = [0f, 0.2f, 0.8f, 1f],
                };
                using var specPen = new Pen(specBrush, 1f);
                g.DrawLine(specPen, specLeft, 1, specRight, 1);
            }

            // Footer band.
            if (!_footerRect.IsEmpty)
            {
                using var footerBrush = new SolidBrush(Theme.AboutFooterBg);
                g.FillRectangle(footerBrush, _footerRect);
                using var footerBorder = new Pen(Theme.Border, 1f);
                g.DrawLine(footerBorder, 0, _footerRect.Top, w, _footerRect.Top);
            }

            g.Restore(clipState);

            // Hero vector icon.
            if (!_heroRect.IsEmpty)
            {
                BrandIconPainter.Draw(g, _heroRect);
            }

            // Rounded .about-maintenance card container.
            if (!_maintenanceCardRect.IsEmpty)
            {
                var cardRadius = S(10);
                ThemePainter.FillRounded(g, _maintenanceCardRect, cardRadius, Theme.AboutMaintenanceBg);
                ThemePainter.DrawRounded(g, _maintenanceCardRect, cardRadius, Theme.AboutMaintenanceBorder, 1f);
            }

            // Outer rounded border.
            using var borderPen = new Pen(Theme.AboutCardBorder, 1.25f);
            g.DrawPath(borderPen, cardPath);
        }

        _backdropCache = bmp;
        _backdropSize = ClientSize;
        _backdropTheme = Theme.CurrentTheme;
        _backdropTint = Theme.CurrentTint;
        _backdropScale = _scale;
        _backdropUpdateState = _updateState;
        _backdropVersionText = _availableVersionText;
    }

    private static void DrawRadialGlow(Graphics g, Rectangle bounds, Color centerColor)
    {
        if (bounds.Width < 2 || bounds.Height < 2)
        {
            return;
        }
        using var path = new GraphicsPath();
        path.AddEllipse(bounds);
        using var brush = new PathGradientBrush(path)
        {
            CenterColor = centerColor,
            SurroundColors = [Color.Transparent],
        };
        g.FillPath(brush, path);
    }

    private void DrawSectionHeader(Graphics g, Rectangle rect, string text)
    {
        var caption = text.ToUpperInvariant();
        const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
        var textSize = TextRenderer.MeasureText(g, caption, _sectionFont!, new Size(int.MaxValue, int.MaxValue), flags);
        var midY = rect.Y + rect.Height / 2;
        var textX = rect.X + (rect.Width - textSize.Width) / 2;
        var textY = rect.Y + (rect.Height - textSize.Height) / 2;
        var lineGap = S(10);
        var lineColor = Color.FromArgb(Theme.CurrentTheme == AppTheme.Gray ? 75 : 96, Theme.Accent);

        var leftEnd = textX - lineGap;
        if (leftEnd > rect.Left + S(8))
        {
            using var leftBrush = new LinearGradientBrush(
                new Point(rect.Left, midY),
                new Point(leftEnd, midY),
                Color.Transparent,
                lineColor);
            using var leftPen = new Pen(leftBrush, 1f);
            g.DrawLine(leftPen, rect.Left, midY, leftEnd, midY);
        }

        var rightStart = textX + textSize.Width + lineGap;
        if (rect.Right - rightStart > S(8))
        {
            using var rightBrush = new LinearGradientBrush(
                new Point(rightStart, midY),
                new Point(rect.Right, midY),
                lineColor,
                Color.Transparent);
            using var rightPen = new Pen(rightBrush, 1f);
            g.DrawLine(rightPen, rightStart, midY, rect.Right, midY);
        }

        TextRenderer.DrawText(g, caption, _sectionFont!, new Point(textX, textY), Theme.Accent, flags);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Escape or Keys.Enter)
        {
            // Enter on a focused button activates it; Escape always closes the dialog.
            if (e.KeyCode == Keys.Escape || ActiveControl is not AboutButton and not ToolButton)
            {
                Close();
                e.Handled = true;
            }
        }
        base.OnKeyDown(e);
    }

    private void DragMouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left)
        {
            return;
        }
        ReleaseCapture();
        SendMessage(Handle, 0x00A1, 2, IntPtr.Zero);
    }

    private void UncloakIfNeeded()
    {
        if (_cloaked && IsHandleCreated && !IsDisposed)
        {
            DwmWindow.TrySetCloaked(Handle, false);
        }
        _cloaked = false;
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
            InvalidateBackdrop();
            DisposeFonts();
            _checkCts?.Cancel();
            _checkCts?.Dispose();
            _copiedTimer.Dispose();
            _toolTip.Dispose();
        }
        base.Dispose(disposing);
    }

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessage(IntPtr hWnd, int message, IntPtr wParam, IntPtr lParam);

    private enum AboutButtonVariant
    {
        CloseIcon,
        ActionRow,
        SuiteTile,
        GhostLink,
        FooterBrand,
        FooterIcon,
    }

    private sealed class AboutButton : Control
    {
        private readonly AboutButtonVariant _variant;
        private bool _hovered;
        private bool _pressed;

        public AboutButton(AboutButtonVariant variant)
        {
            _variant = variant;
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

        public IconKind Icon { get; set; } = IconKind.None;

        public Color? IconColorOverride { get; set; }

        public Image? TileImage { get; set; }

        public float ScaleFactor { get; set; } = 1f;

        private int S(int px) => (int)Math.Round(px * (ScaleFactor > 0f ? ScaleFactor : 1f));

        protected override void OnMouseEnter(EventArgs e)
        {
            _hovered = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hovered = false;
            _pressed = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                _pressed = true;
                Invalidate();
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && _pressed)
            {
                _pressed = false;
                Invalidate();
            }
            base.OnMouseUp(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode is Keys.Enter or Keys.Space && Enabled)
            {
                OnClick(EventArgs.Empty);
                e.Handled = true;
                return;
            }
            base.OnKeyDown(e);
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

        protected override void OnEnabledChanged(EventArgs e)
        {
            Cursor = Enabled ? Cursors.Hand : Cursors.Default;
            Invalidate();
            base.OnEnabledChanged(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            ThemePainter.PrepareHighQuality(g);
            var bounds = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
            var active = Enabled && (_hovered || _pressed);

            switch (_variant)
            {
                case AboutButtonVariant.CloseIcon:
                    if (active)
                    {
                        ThemePainter.FillRounded(g, bounds, S(7), _pressed ? Theme.Pressed : Theme.Hover);
                    }
                    DrawCenteredIcon(g, S(13), active ? Theme.Text : Theme.TextMuted, 1.45f);
                    break;

                case AboutButtonVariant.ActionRow:
                {
                    var radius = S(8);
                    var fill = !Enabled
                        ? Theme.AboutActionBg
                        : _pressed
                            ? Theme.Pressed
                            : _hovered
                                ? Theme.AboutActionHoverBg
                                : Theme.AboutActionBg;
                    var border = active ? Theme.AboutActionHoverBorder : Theme.Border;
                    ThemePainter.FillRounded(g, bounds, radius, fill);
                    ThemePainter.DrawRounded(g, bounds, radius, border, 1f);

                    var ink = !Enabled ? Theme.TextMuted : Theme.Text;
                    var iconInk = !Enabled ? Theme.TextMuted : (_hovered ? Theme.Accent : Theme.TextMuted);
                    var iconSize = S(15);
                    var gap = S(8);
                    const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;
                    var textSize = TextRenderer.MeasureText(g, Text, Font, Size.Empty, flags);
                    var totalW = iconSize + gap + textSize.Width;
                    var startX = Math.Max(S(10), (Width - totalW) / 2);
                    var iconRect = new Rectangle(startX, (Height - iconSize) / 2, iconSize, iconSize);
                    Icons.Draw(g, Icon, iconRect, iconInk, 1.45f);
                    var textRect = new Rectangle(startX + iconSize + gap, 0, Math.Max(1, Width - (startX + iconSize + gap) - S(10)), Height);
                    TextRenderer.DrawText(g, Text, Font, textRect, ink, flags);
                    break;
                }

                case AboutButtonVariant.SuiteTile:
                {
                    var radius = S(10);
                    var fill = _pressed
                        ? Theme.Pressed
                        : _hovered
                            ? Theme.AboutSuiteTileHoverBg
                            : Theme.AboutSuiteTileBg;
                    var border = active ? Theme.AboutSuiteTileHoverBorder : Theme.Border;
                    ThemePainter.FillRounded(g, bounds, radius, fill);
                    ThemePainter.DrawRounded(g, bounds, radius, border, 1f);

                    if (TileImage is not null)
                    {
                        var imgSize = S(26);
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.DrawImage(TileImage, (Width - imgSize) / 2, (Height - imgSize) / 2, imgSize, imgSize);
                    }
                    break;
                }

                case AboutButtonVariant.GhostLink:
                    if (active)
                    {
                        ThemePainter.FillRounded(g, bounds, S(6), _pressed ? Theme.Pressed : Theme.Hover);
                    }
                    TextRenderer.DrawText(
                        g,
                        Text,
                        Font,
                        ClientRectangle,
                        active ? Theme.Accent : Theme.TextMuted,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                    break;

                case AboutButtonVariant.FooterBrand:
                    if (active)
                    {
                        ThemePainter.FillRounded(g, bounds, S(6), _pressed ? Theme.Pressed : Theme.Hover);
                    }
                    TextRenderer.DrawText(
                        g,
                        Text,
                        Font,
                        ClientRectangle,
                        active ? Theme.Text : Theme.TextMuted,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                    break;

                case AboutButtonVariant.FooterIcon:
                    if (active)
                    {
                        ThemePainter.FillRounded(g, bounds, S(6), _pressed ? Theme.Pressed : Theme.Hover);
                    }
                    var footerInk = !Enabled
                        ? Theme.TextMuted
                        : IconColorOverride ?? (active ? Theme.Text : Theme.TextMuted);
                    DrawCenteredIcon(g, S(15), footerInk, 1.45f);
                    break;
            }

            if (Focused && ShowFocusCues && Enabled)
            {
                var focusRadius = _variant switch
                {
                    AboutButtonVariant.SuiteTile => S(10),
                    AboutButtonVariant.ActionRow => S(8),
                    AboutButtonVariant.CloseIcon => S(7),
                    _ => S(6),
                };
                ThemePainter.DrawRounded(g, Rectangle.Inflate(bounds, -1, -1), focusRadius, Theme.Accent, 1f);
            }
        }

        private void DrawCenteredIcon(Graphics g, int size, Color color, float stroke)
        {
            if (Icon == IconKind.None)
            {
                return;
            }
            var rect = new Rectangle((Width - size) / 2, (Height - size) / 2, size, size);
            Icons.Draw(g, Icon, rect, color, stroke);
        }
    }
}
