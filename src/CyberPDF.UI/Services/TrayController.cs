using System.Diagnostics;
using System.Runtime.InteropServices;
using CyberPDF.Common.I18n;
using CyberPDF.Common.Settings;
using CyberPDF.Common.Shell;
using CyberPDF.UI.Controls;
using CyberPDF.UI.Theming;

namespace CyberPDF.UI.Services;

/// <summary>
/// Manages CyberPDF's system tray icon and themed context menu following the
/// suite's CyberWall pattern: dynamic Show/Hide, Open PDF, Settings, inline
/// recent documents, Help and suite submenus, About/Update check, and Exit.
/// </summary>
public sealed class TrayController : IDisposable
{
    internal const string RepoUrl = "https://github.com/CyberGems/CyberPDF";
    internal const string ReleasesUrl = $"{RepoUrl}/releases";
    internal const string ChangelogUrl = $"{RepoUrl}/blob/main/CHANGELOG.md";
    internal const string WebsiteUrl = "https://cybergems.org";
    private const string SuiteUrl = $"{WebsiteUrl}/#apps";
    internal const string DonateUrl = $"{RepoUrl}#%EF%B8%8F-donate";

    private const int MaxInlineRecents = 4;
    private const int MaxRecents = 8;

    // Mirrors CyberWall: the shell can miss the first NIM_ADD while Explorer is
    // still coming up, and a right-click can deliver more than one notification.
    private static readonly TimeSpan IconWatchdogInterval = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan IconWatchdogDuration = TimeSpan.FromMinutes(3);
    private const int MaxIconRepairs = 10;
    private const string WinFormsWindowClassPrefix = "WindowsForms10.Window";
    private const uint MaxNotifyIconId = 64;

    private readonly IntPtr _ownerHandle;
    private readonly Func<bool> _isWindowVisible;
    private readonly Func<IReadOnlyList<string>> _getRecentFiles;
    private readonly Action _onToggleVisibility;
    private readonly Action _onShowAndOpen;
    private readonly Action<string> _onOpenRecent;
    private readonly Action _onSettings;
    private readonly Action<bool> _onAbout;
    private readonly Action _onCheckUpdates;
    private readonly Action _onExit;
    private readonly Action? _onShortcuts;
    private readonly NotifyIcon _notifyIcon;
    private readonly System.Windows.Forms.Timer _iconWatchdog;
    private readonly Stopwatch _runtime = Stopwatch.StartNew();
    private readonly TrayClickGuard _leftClickGuard = new(250);
    private readonly TrayClickGuard _menuReopenGuard = new(350);

    private TrayMenuForm? _activeMenu;
    private TrayPinTipForm? _trayPinTipForm;
    private System.Windows.Forms.Timer? _trayPinTipTimer;
    private string? _lastSegment;
    private bool _disposed;
    private bool _isClosing;
    private bool _suppressNextRightMenuClick;
    private int _iconRepairs;

    public TrayController(
        IntPtr ownerHandle,
        Icon? icon,
        Func<bool> isWindowVisible,
        Func<IReadOnlyList<string>> getRecentFiles,
        Action onToggleVisibility,
        Action onShowAndOpen,
        Action<string> onOpenRecent,
        Action onSettings,
        Action<bool> onAbout,
        Action onCheckUpdates,
        Action onExit,
        Action? onShortcuts = null)
    {
        _ownerHandle = ownerHandle;
        _isWindowVisible = isWindowVisible;
        _getRecentFiles = getRecentFiles;
        _onToggleVisibility = onToggleVisibility;
        _onShowAndOpen = onShowAndOpen;
        _onOpenRecent = onOpenRecent;
        _onSettings = onSettings;
        _onAbout = onAbout;
        _onCheckUpdates = onCheckUpdates;
        _onExit = onExit;
        _onShortcuts = onShortcuts;

        _notifyIcon = new NotifyIcon
        {
            Icon = icon ?? SystemIcons.Application,
            Text = TrayTooltipFormatter.Format(),
            Visible = true,
        };
        _notifyIcon.MouseDown += OnNotifyIconMouseDown;
        _notifyIcon.MouseUp += OnNotifyIconMouseUp;

        Theme.Changed += OnThemeChanged;
        _iconWatchdog = new System.Windows.Forms.Timer { Interval = (int)IconWatchdogInterval.TotalMilliseconds };
        _iconWatchdog.Tick += (_, _) => CheckShellRegistration();
        _iconWatchdog.Start();

        ScheduleTrayPinTipIfUnseen();
    }

    public void UpdateTooltip(string? activeSegment)
    {
        if (_disposed)
        {
            return;
        }
        _lastSegment = activeSegment;
        _notifyIcon.Text = TrayTooltipFormatter.Format(activeSegment);
    }

    /// <summary>Re-applies the current language and theme to the tray UI.</summary>
    public void RefreshLabels()
    {
        if (_disposed)
        {
            return;
        }
        UpdateTooltip(_lastSegment);
        _activeMenu?.ApplyTheme();
        _trayPinTipForm?.RefreshLanguage();
    }

    private void OnThemeChanged() => _activeMenu?.ApplyTheme();

    private void OnNotifyIconMouseDown(object? sender, MouseEventArgs e)
    {
        if (_disposed || e.Button != MouseButtons.Right)
        {
            return;
        }
        _suppressNextRightMenuClick = _activeMenu?.Visible == true
            || !_menuReopenGuard.Allow(Environment.TickCount64);
    }

    private void OnNotifyIconMouseUp(object? sender, MouseEventArgs e)
    {
        if (_disposed)
        {
            return;
        }

        if (e.Button == MouseButtons.Right)
        {
            ShowContextMenu();
        }
        else if (e.Button == MouseButtons.Left && _leftClickGuard.Allow(Environment.TickCount64))
        {
            _onToggleVisibility();
        }
    }

    /// <summary>Shows the tray flyout, for the hidden --tray-menu probe.</summary>
    public void ShowContextMenuForTest() => ShowContextMenu();

    /// <summary>The open custom tray card, for tray tests and visual QA.</summary>
    internal TrayMenuForm? ActiveTrayFormForTest => _activeMenu;

    /// <summary>The open pin tip, for localization tests.</summary>
    internal TrayPinTipForm? TrayPinTipFormForTest => _trayPinTipForm;

    private void ShowContextMenu()
    {
        if (_disposed || _isClosing)
        {
            return;
        }

        var suppressReopen = _suppressNextRightMenuClick;
        _suppressNextRightMenuClick = false;

        if (_activeMenu is { Visible: true })
        {
            // A second right-click over the icon toggles the flyout shut instead
            // of rebuilding it on top of the old one.
            CloseActiveMenu(clearGuard: true);
            return;
        }
        if (suppressReopen)
        {
            return;
        }

        CloseActiveMenu(clearGuard: false);

        var version = AppVersion.Format();
        var visible = _isWindowVisible();

        var recents = CollectRecentDocuments();
        var recentRows = BuildRecentRows(recents.Take(MaxInlineRecents));
        if (recents.Count == 0)
        {
            recentRows.Add(TrayMenuRow.EmptyHint(Strings.Get("TrayNoRecents")));
        }
        else if (recents.Count > MaxInlineRecents)
        {
            var recentsFlyout = new TrayFlyoutModel(
                id: "recents",
                width: TrayMenuMetrics.RecentsFlyoutWidth,
                rows: BuildRecentRows(recents));
            recentRows.Add(TrayMenuRow.Submenu(
                Strings.Format("TraySeeAllRecents", recents.Count),
                IconKind.Recent,
                recentsFlyout));
        }

        // Fixed order per SUITE-TRAY-HELP.md: shortcuts, docs, FAQ, changelog,
        // report, diagnostics, separator, star, website, donate, separator,
        // pin, separator, updates, about.
        var helpRows = new List<TrayMenuRow>();
        if (_onShortcuts is not null)
        {
            helpRows.Add(TrayMenuRow.Action(Strings.Get("ShortcutsSheetTitle"), IconKind.Keyboard, _onShortcuts));
        }
        helpRows.AddRange(
        [
            TrayMenuRow.Action(Strings.Get("TrayOnlineDocs"), IconKind.BookOpen, () => OpenExternal(Strings.Get("DocsUrl"))),
            TrayMenuRow.Action(Strings.Get("TrayFaq"), IconKind.Help, () => OpenExternal(Strings.Get("FaqUrl"))),
            TrayMenuRow.Action(Strings.Get("TrayChangelog"), IconKind.Tag, () => OpenExternal(ChangelogUrl)),
            TrayMenuRow.Action(Strings.Get("TrayReportIssue"), IconKind.Bug, () => OpenExternal($"{RepoUrl}/issues")),
            TrayMenuRow.Action(Strings.Get("TrayCopyDiagnosticInfo"), IconKind.Copy, CopyDiagnosticsToClipboard),
            TrayMenuRow.Separator(),
            TrayMenuRow.Action(Strings.Get("GitHubStar"), IconKind.Star, () => _ = StarFromTrayAsync()),
            TrayMenuRow.Action(Strings.Get("TrayOfficialWebsite"), IconKind.Gem, () => OpenExternal(WebsiteUrl)),
            TrayMenuRow.Action(Strings.Get("TrayDonate"), IconKind.Heart, () => OpenExternal(DonateUrl), heartAccent: true),
            TrayMenuRow.Separator(),
            TrayMenuRow.Action(Strings.Get("TrayKeepVisibleInTray"), IconKind.Pin, () => ShowTrayPinTip(automatic: false)),
            TrayMenuRow.Separator(),
            TrayMenuRow.Action(Strings.Get("TrayCheckUpdates"), IconKind.Reload, _onCheckUpdates),
            TrayMenuRow.Action(Strings.Get("TrayAbout"), IconKind.Info, () => _onAbout(false)),
        ]);
        var helpFlyout = new TrayFlyoutModel(
            id: "help",
            width: TrayMenuMetrics.HelpFlyoutWidth,
            rows: helpRows,
            autoSizeWidth: true);

        // Gate: persisted preference, re-read so a Settings change applies
        // without restarting. When off, neither the entry nor the flyout is
        // built. Host app excluded via the slug filter in SuiteCatalog.
        var showSuite = new SettingsStore().Load().ShowSuiteRecommendations;
        TrayFlyoutModel? suiteFlyout = null;
        if (showSuite)
        {
            var catalog = SuiteCatalog.Load("cyberpdf");
            var suiteApps = new List<TraySuiteEntry>(catalog.Count);
            foreach (var app in catalog)
            {
                suiteApps.Add(new TraySuiteEntry(
                    app.Slug,
                    app.Name,
                    TrayMenuText.SuiteDescription(Strings.Get(SuiteCatalog.PitchKeyFor(app.Slug))),
                    app.Site));
            }
            if (suiteApps.Count > 0)
            {
                suiteFlyout = new TrayFlyoutModel(
                    id: "suite",
                    width: TrayMenuMetrics.SuiteFlyoutWidth,
                    suiteApps: suiteApps,
                    showSuiteBrandHeader: true,
                    onBrandClick: () => OpenExternal(WebsiteUrl),
                    footerButtonText: Strings.Get("TrayAllApps"),
                    onFooterClick: () => OpenExternal(SuiteUrl));
            }
        }

        var rows = new List<TrayMenuRow>
        {
            TrayMenuRow.Action(visible ? Strings.Get("TrayHide") : Strings.Get("TrayShow"), IconKind.ShowHide, _onToggleVisibility),
            TrayMenuRow.Action(Strings.Get("TrayOpenPdf"), IconKind.Open, _onShowAndOpen),
            TrayMenuRow.Action(Strings.Get("TraySettings"), IconKind.Settings, _onSettings),
            TrayMenuRow.Separator(),
            TrayMenuRow.Section(Strings.Get("TrayRecentsSection")),
        };
        rows.AddRange(recentRows);
        var tailRows = new List<TrayMenuRow>
        {
            TrayMenuRow.Separator(),
            TrayMenuRow.Submenu(Strings.Get("TrayHelp"), IconKind.Help, helpFlyout),
        };
        if (suiteFlyout is not null)
        {
            tailRows.Add(TrayMenuRow.Submenu(Strings.Get("TrayMoreFromCyberGems"), IconKind.Gem, suiteFlyout));
        }
        tailRows.Add(TrayMenuRow.Separator());
        tailRows.Add(TrayMenuRow.Action(Strings.Get("TrayExit"), IconKind.Power, _onExit, danger: true));
        rows.AddRange(tailRows);

        var model = new TrayMenuModel(
            appName: "CyberPDF",
            version: version,
            statusText: visible ? Strings.Get("TrayStatusVisible") : Strings.Get("TrayStatusHidden"),
            statusActive: visible,
            rows: rows,
            onHeaderClick: () => _onAbout(false),
            headerTooltip: Strings.Get("TrayAboutTooltip"),
            closeTooltip: Strings.Get("TrayPinClose"));

        var menu = new TrayMenuForm(model);
        menu.FormClosed += (_, _) =>
        {
            if (ReferenceEquals(_activeMenu, menu) && !_isClosing)
            {
                _activeMenu = null;
                _menuReopenGuard.Stamp(Environment.TickCount64);
            }
            menu.Dispose();
        };
        _activeMenu = menu;

        if (_ownerHandle != IntPtr.Zero)
        {
            SetForegroundWindow(_ownerHandle);
        }
        try
        {
            menu.PresentAtCursor(Cursor.Position);
        }
        catch (Exception ex)
        {
            Core.Diagnostics.AppLog.Error("Tray flyout failed to open", ex);
            menu.Dispose();
            _activeMenu = null;
            return;
        }
        Core.Diagnostics.AppLog.Info($"Tray flyout open at {menu.Left},{menu.Top} size {menu.Width}x{menu.Height}");
    }

    private void CloseActiveMenu(bool clearGuard)
    {
        var menu = _activeMenu;
        if (menu is null)
        {
            return;
        }
        _isClosing = true;
        try
        {
            if (!menu.IsDisposed)
            {
                menu.DismissAll();
            }
        }
        catch (ObjectDisposedException)
        {
            // Already gone; the flyout is still safe to release below.
        }
        finally
        {
            _isClosing = false;
        }
        if (ReferenceEquals(_activeMenu, menu))
        {
            _activeMenu = null;
        }
        if (!menu.IsDisposed)
        {
            menu.Dispose();
        }
        if (clearGuard)
        {
            _menuReopenGuard.Reset();
        }
    }

    /// <summary>Valid recent paths with the file-name-only label used by the tray rows.</summary>
    private List<(string Path, string Name)> CollectRecentDocuments()
    {
        var documents = new List<(string Path, string Name)>();
        foreach (var path in _getRecentFiles())
        {
            if (documents.Count >= MaxRecents)
            {
                break;
            }
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                continue;
            }
            var name = TrayMenuText.RecentFileName(path);
            if (name.Length == 0)
            {
                continue;
            }
            documents.Add((path, name));
        }
        return documents;
    }

    private List<TrayMenuRow> BuildRecentRows(IEnumerable<(string Path, string Name)> documents)
    {
        var rows = new List<TrayMenuRow>();
        foreach (var (path, name) in documents)
        {
            var captured = path;
            rows.Add(TrayMenuRow.Action(name, IconKind.Document, () => _onOpenRecent(captured), tooltip: captured));
        }
        return rows;
    }



    /// <summary>Copies the same diagnostic block the About dialog offers.</summary>
    private static void CopyDiagnosticsToClipboard()
    {
        try
        {
            Clipboard.SetText(string.Join(Environment.NewLine, new[]
            {
                $"CyberPDF {AppVersion.Format()}",
                $".NET: {Environment.Version}",
                $"OS: {Environment.OSVersion.VersionString} ({RuntimeInformation.OSArchitecture})",
                $"Locale: {Strings.Current.NativeName} ({Strings.Current.Code})",
                $"Theme: {Theme.CurrentTheme}",
                "Renderer: PDFium",
            }));
        }
        catch (ExternalException)
        {
            // Clipboard held by another process; skip without interrupting.
        }
    }

    private static async Task StarFromTrayAsync()
    {
        var result = await GitHubStarService.StarAsync();
        if (result == GitHubStarResult.Failed)
        {
            MessageBox.Show(
                Strings.Get("GitHubStarFailed"),
                Strings.Get("AppTitle"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }
    }

    private static void OpenExternal(string target)
    {
        if (!Uri.TryCreate(target, UriKind.Absolute, out var uri)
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
            Core.Diagnostics.AppLog.Warn($"Tray OpenExternal failed for {uri.AbsoluteUri}: {ex.Message}");
        }
    }

    private static bool IsAutomatedProbeArgs()
    {
        var args = Environment.GetCommandLineArgs();
        return args.Any(a => a.StartsWith("--screenshot", StringComparison.OrdinalIgnoreCase)
            || a.Equals("--shot", StringComparison.OrdinalIgnoreCase)
            || a.Equals("--tray-menu", StringComparison.OrdinalIgnoreCase)
            || a.Equals("--diagnostics", StringComparison.OrdinalIgnoreCase)
            || a.Equals("--diag", StringComparison.OrdinalIgnoreCase)
            || a.Equals("--selftest", StringComparison.OrdinalIgnoreCase));
    }

    private void ScheduleTrayPinTipIfUnseen()
    {
        if (IsAutomatedProbeArgs())
        {
            return;
        }
        var current = new SettingsStore().Load();
        if (!current.OnboardingCompleted || current.HasSeenTrayPinTip)
        {
            return;
        }
        ScheduleTrayPinTipAfterDelay(2000);
    }

    /// <summary>Schedules the tray-pinning tip shortly after first-run onboarding completes.</summary>
    public void NotifyOnboardingCompleted()
    {
        if (_disposed || _isClosing || IsAutomatedProbeArgs())
        {
            return;
        }
        var current = new SettingsStore().Load();
        if (!current.OnboardingCompleted || current.HasSeenTrayPinTip)
        {
            return;
        }
        ScheduleTrayPinTipAfterDelay(1500);
    }

    private void ScheduleTrayPinTipAfterDelay(int delayMs)
    {
        _trayPinTipTimer?.Stop();
        _trayPinTipTimer?.Dispose();
        _trayPinTipTimer = new System.Windows.Forms.Timer { Interval = delayMs };
        _trayPinTipTimer.Tick += (_, _) =>
        {
            _trayPinTipTimer?.Stop();
            _trayPinTipTimer?.Dispose();
            _trayPinTipTimer = null;
            if (!_disposed)
            {
                var latest = new SettingsStore().Load();
                if (latest.OnboardingCompleted && !latest.HasSeenTrayPinTip)
                {
                    ShowTrayPinTip(automatic: true);
                }
            }
        };
        _trayPinTipTimer.Start();
    }

    public void ShowTrayPinTip(bool automatic)
    {
        if (_disposed || _isClosing)
        {
            return;
        }
        _trayPinTipTimer?.Stop();
        _trayPinTipTimer?.Dispose();
        _trayPinTipTimer = null;
        CloseTrayPinTip();

        var form = new TrayPinTipForm(
            automatic,
            markSeen =>
            {
                if (markSeen)
                {
                    new SettingsStore().MarkTrayPinTipSeen();
                }
            },
            OpenExternal);
        form.FormClosed += (_, _) =>
        {
            if (ReferenceEquals(_trayPinTipForm, form))
            {
                _trayPinTipForm = null;
            }
            form.Dispose();
        };
        _trayPinTipForm = form;
        var anchor = TryGetTrayIconRect(out var trayIconRect) ? (Rectangle?)trayIconRect : null;
        form.Present(anchor);
    }

    /// <summary>
    /// Screen rectangle of the app's own tray icon, so the pin tip can anchor
    /// to the display that owns it instead of always using the primary one.
    /// </summary>
    private static bool TryGetTrayIconRect(out Rectangle rect)
    {
        var result = Rectangle.Empty;
        try
        {
            var processId = Environment.ProcessId;
            EnumWindows((hWnd, _) =>
            {
                if (GetWindowThreadProcessId(hWnd, out var windowProcessId) == 0 || windowProcessId != (uint)processId)
                {
                    return true;
                }
                if (!GetWindowClassName(hWnd).StartsWith(WinFormsWindowClassPrefix, StringComparison.Ordinal))
                {
                    return true;
                }
                for (uint id = 1; id <= MaxNotifyIconId; id++)
                {
                    var identifier = new NotifyIconIdentifier
                    {
                        Size = (uint)Marshal.SizeOf<NotifyIconIdentifier>(),
                        Window = hWnd,
                        Id = id,
                        Item = Guid.Empty,
                    };
                    if (Shell_NotifyIconGetRect(ref identifier, out WindowRect windowRect) >= 0)
                    {
                        var candidate = Rectangle.FromLTRB(windowRect.Left, windowRect.Top, windowRect.Right, windowRect.Bottom);
                        if (candidate.Width > 0 && candidate.Height > 0)
                        {
                            result = candidate;
                            return false;
                        }
                    }
                }
                return true;
            }, IntPtr.Zero);
        }
        catch
        {
            result = Rectangle.Empty;
        }
        rect = result;
        return rect.Width > 0 && rect.Height > 0;
    }

    /// <summary>
    /// Re-asserts the icon while the notification area settles. WinForms ignores
    /// a failed NIM_ADD, so a missed registration would otherwise hide the only
    /// way back into a window that was closed to the tray.
    /// </summary>
    private void CheckShellRegistration()
    {
        if (_disposed || _runtime.Elapsed > IconWatchdogDuration || _iconRepairs >= MaxIconRepairs)
        {
            _iconWatchdog.Stop();
            return;
        }
        if (!IsIconRegistered())
        {
            _iconRepairs++;
            ReRegisterIcon();
        }
    }

    /// <summary>
    /// Called before hiding the window. Returns false when the tray icon is
    /// really missing, so the caller can keep the window visible instead of
    /// stranding the user with no way to restore it.
    /// </summary>
    public bool EnsureIconAvailable()
    {
        if (_disposed)
        {
            return false;
        }
        if (IsIconRegistered())
        {
            return true;
        }
        ReRegisterIcon();
        // NIM_ADD is synchronous, but reading the icon rectangle immediately
        // can still race the notification area refresh.
        for (var attempt = 0; attempt < 6; attempt++)
        {
            Thread.Sleep(50);
            if (IsIconRegistered())
            {
                return true;
            }
        }
        return false;
    }

    public void ShowTrayUnavailableBalloon()
    {
        if (_disposed)
        {
            return;
        }
        try
        {
            _notifyIcon.BalloonTipTitle = Strings.Get("TrayUnavailableTitle");
            _notifyIcon.BalloonTipText = Strings.Get("TrayUnavailableDesc");
            _notifyIcon.BalloonTipIcon = ToolTipIcon.Warning;
            _notifyIcon.ShowBalloonTip(6000);
        }
        catch (SystemException ex)
        {
            Core.Diagnostics.AppLog.Warn($"Tray warning balloon failed: {ex.Message}");
        }
    }

    private void ReRegisterIcon()
    {
        try
        {
            // Toggling Visible sends NIM_DELETE + NIM_ADD; setting it to true
            // alone would only send NIM_MODIFY, which cannot repair a failed add.
            _notifyIcon.Visible = false;
            _notifyIcon.Visible = true;
            _notifyIcon.Text = TrayTooltipFormatter.Format(_lastSegment);
        }
        catch (SystemException ex)
        {
            Core.Diagnostics.AppLog.Warn($"Tray icon re-registration failed: {ex.Message}");
        }
    }

    private static bool IsIconRegistered()
    {
        try
        {
            var processId = Environment.ProcessId;
            var registered = false;
            EnumWindows((hWnd, _) =>
            {
                if (GetWindowThreadProcessId(hWnd, out var windowProcessId) == 0 || windowProcessId != (uint)processId)
                {
                    return true;
                }
                if (!GetWindowClassName(hWnd).StartsWith(WinFormsWindowClassPrefix, StringComparison.Ordinal))
                {
                    return true;
                }
                for (uint id = 1; id <= MaxNotifyIconId; id++)
                {
                    var identifier = new NotifyIconIdentifier
                    {
                        Size = (uint)Marshal.SizeOf<NotifyIconIdentifier>(),
                        Window = hWnd,
                        Id = id,
                        Item = Guid.Empty,
                    };
                    // S_OK and S_FALSE both mean the icon is present; S_FALSE
                    // only puts it in the overflow flyout.
                    if (Shell_NotifyIconGetRect(ref identifier, out WindowRect _) >= 0)
                    {
                        registered = true;
                        return false;
                    }
                }
                return true;
            }, IntPtr.Zero);
            return registered;
        }
        catch
        {
            // A failed probe must never block normal behaviour: assume the icon
            // is fine when the shell gives us no answer.
            return true;
        }
    }

    private static string GetWindowClassName(IntPtr hWnd)
    {
        var buffer = new char[256];
        var length = GetClassName(hWnd, buffer, buffer.Length);
        return length > 0 ? new string(buffer, 0, length) : string.Empty;
    }

    /// <summary>
    /// Closes and releases the pin tip window if it is open. The window's own
    /// FormClosed handler clears <see cref="_trayPinTipForm"/> and disposes the
    /// form, so the field must not be read again after Close: the window is
    /// captured in a local and the field is cleared first. Reading the field a
    /// second time crashed with a NullReferenceException when the app closed
    /// while a tip was still on screen.
    /// </summary>
    private void CloseTrayPinTip()
    {
        var tip = _trayPinTipForm;
        _trayPinTipForm = null;
        if (tip is null || tip.IsDisposed)
        {
            return;
        }
        tip.Close();
        if (!tip.IsDisposed)
        {
            tip.Dispose();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        _isClosing = true;
        _iconWatchdog.Stop();
        _iconWatchdog.Dispose();
        _trayPinTipTimer?.Stop();
        _trayPinTipTimer?.Dispose();
        _trayPinTipTimer = null;
        CloseTrayPinTip();
        Theme.Changed -= OnThemeChanged;
        CloseActiveMenu(clearGuard: false);
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _isClosing = false;
    }

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct NotifyIconIdentifier
    {
        public uint Size;
        public IntPtr Window;
        public uint Id;
        public Guid Item;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetClassNameW")]
    private static extern int GetClassName(IntPtr hWnd, [Out] char[] className, int maxCount);

    [DllImport("shell32.dll")]
    private static extern int Shell_NotifyIconGetRect(ref NotifyIconIdentifier identifier, out WindowRect rect);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);
}
