using System.Globalization;
using CyberPDF.Common.I18n;
using CyberPDF.Common.Settings;
using CyberPDF.Core.Diagnostics;
using CyberPDF.Core.Rendering;
using CyberPDF.UI.Controls;
using CyberPDF.UI.Services;
using CyberPDF.UI.Theming;

namespace CyberPDF.UI;

/// <summary>
/// Application entry point. Deliberately minimal: no splash screen, no updater
/// check on the startup path, nothing that could delay the first frame. The
/// window is created before the PDF engine so the user sees the UI immediately
/// while the engine thread spins up.
/// </summary>
internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        // One process per session. A second launch (a double-clicked document)
        // forwards the file to the running window instead of starting a copy.
        using var singleInstance = new SingleInstance();
        var isMergeLaunch = args.Any(a => a.Equals("--merge", StringComparison.OrdinalIgnoreCase));
        var requestedFiles = args.Where(a => !a.StartsWith('-') && File.Exists(a)).ToList();
        var requestedFile = requestedFiles.FirstOrDefault();

        if (!singleInstance.IsFirstInstance)
        {
            if (isMergeLaunch && requestedFiles.Count > 0)
            {
                SingleInstance.SendMergeToRunningInstance(requestedFiles);
            }
            else if (requestedFiles.Count > 1)
            {
                foreach (var file in requestedFiles)
                {
                    SingleInstance.SendToRunningInstance(file);
                }
            }
            else
            {
                SingleInstance.SendToRunningInstance(requestedFile);
            }
            // A reader must never leave a headless process behind: without an
            // explicit exit the WinForms runtime keeps running with no window.
            Environment.Exit(0);
            return;
        }

        var store = new SettingsStore();
        var settings = store.Load();
        Strings.Current = SettingsStore.ResolveLanguage(settings);
        var langArg = args.FirstOrDefault(a => a.StartsWith("--lang=", StringComparison.OrdinalIgnoreCase));
        if (langArg is not null && Languages.Find(langArg["--lang=".Length..]) is { } parsedLang)
        {
            Strings.Current = parsedLang;
        }
        var themeArg = args.FirstOrDefault(a => a.StartsWith("--theme=", StringComparison.OrdinalIgnoreCase));
        var activeTheme = settings.Theme;
        if (themeArg is not null && Enum.TryParse<AppTheme>(themeArg.AsSpan("--theme=".Length), ignoreCase: true, out var parsedTheme))
        {
            activeTheme = parsedTheme;
        }
        Theme.Apply(activeTheme, settings.AccentTint, settings.ColorIntensity);

        var budget = (long)settings.RenderCacheBudgetMb * 1024 * 1024;
        using var engine = new PdfEngine(budget);

        using var window = new MainWindow(engine, settings, store);

        // Opening from the command line (file association, "Open with", drag onto
        // the exe) must show the first page as soon as possible, so it is queued
        // before the message loop starts and the window appears over it.
        window.TrayMenuProbeRequested = args.Any(a => a.Equals("--tray-menu", StringComparison.OrdinalIgnoreCase));
        window.TabMenuProbeRequested = args.Any(a => a.Equals("--tab-menu", StringComparison.OrdinalIgnoreCase));
        var switcherHover = args.Any(a => a.Equals("--switcher-hover", StringComparison.OrdinalIgnoreCase));
        var switcherConfirm = args.Any(a => a.Equals("--switcher-confirm", StringComparison.OrdinalIgnoreCase));
        var switcherQueryArg = args.FirstOrDefault(a => a.StartsWith("--switcher-query=", StringComparison.OrdinalIgnoreCase));
        var switcherQuery = switcherQueryArg?.Substring("--switcher-query=".Length);
        window.SwitcherProbeRequested = args.Any(a => a.Equals("--switcher", StringComparison.OrdinalIgnoreCase))
            || switcherHover
            || switcherConfirm
            || switcherQueryArg is not null;
        window.MaximizeProbeRequested = args.Any(a => a.Equals("--maximize", StringComparison.OrdinalIgnoreCase));

        var diag = DiagnosticsProbe.IsRequested(args);
        var shotPath = ScreenshotProbe.OutputPath(args);
        var selfTest = args.Any(a => a.Equals("--selftest", StringComparison.OrdinalIgnoreCase));
        var isAutomatedProbe = diag || shotPath is not null || selfTest || window.TrayMenuProbeRequested || window.TabMenuProbeRequested || window.SwitcherProbeRequested || window.MaximizeProbeRequested;
        if (isAutomatedProbe)
        {
            // The probe banner only matters to whoever runs the probes; a
            // normal launch must not write to stderr on every start.
            Console.Error.WriteLine($"PROBE flag={window.TrayMenuProbeRequested} args=[{string.Join(", ", args)}]");
            window.SuppressPersistenceOnClose();
        }
        if (!isAutomatedProbe)
        {
            try
            {
                PdfAssociationService.RegisterExplorerContextMenuVerbs();
            }
            catch (Exception ex) when (ex is SystemException or UnauthorizedAccessException)
            {
                AppLog.Warn($"Explorer merge verb registration skipped: {ex.Message}");
            }
        }
        var initial = diag
            ? DiagnosticsProbe.TargetFile(args)
            : shotPath is not null
                ? ScreenshotProbe.TargetFile(args)
                : isMergeLaunch
                    ? null
                    : requestedFile;

        if (args.Any(a => a.Equals("--selftest", StringComparison.OrdinalIgnoreCase)))
        {
            window.Shown += async (_, _) =>
            {
                await Task.Delay(2500);
                await window.RunSelectionSelfTestAsync();
                window.Close();
            };
        }

        if (diag)
        {
            var stress = args.Any(a => a.Equals("--stress", StringComparison.OrdinalIgnoreCase));
            window.RequestDiagnostics(stress);
        }
        // Registered first so the document is already opening when the capture
        // handler runs: WinForms invokes Shown handlers in registration order, and
        // a screenshot taken before the document exists shows an empty window.
        window.Shown += (_, _) =>
        {
            // Restored tabs open first so a file passed on the command line is
            // opened last and wins activation.
            window.RestoreSavedSession();
            if (isMergeLaunch && requestedFiles.Count > 0 && !isAutomatedProbe)
            {
                window.QueueExplorerMergeFiles(requestedFiles);
            }
            else if (shotPath is not null)
            {
                foreach (var file in ScreenshotProbe.TargetFiles(args))
                {
                    window.OpenDocument(file);
                }
            }
            else if (!isMergeLaunch && !diag && requestedFiles.Count > 1)
            {
                foreach (var file in requestedFiles)
                {
                    window.OpenDocument(file);
                }
            }
            else if (initial is not null)
            {
                window.OpenDocument(initial);
            }

            // From now on, later launches deliver their file through the mutex
            // owner instead of starting a second process.
            window.AttachSingleInstance(singleInstance);
            singleInstance.Listen(
                window,
                path =>
                {
                    window.RestoreFromSecondLaunch();
                    window.OpenDocument(path);
                    window.Activate();
                },
                () =>
                {
                    window.RestoreFromSecondLaunch();
                    window.Activate();
                },
                paths =>
                {
                    window.RestoreFromSecondLaunch();
                    window.QueueExplorerMergeFiles(paths);
                    window.Activate();
                });

            if (!isAutomatedProbe && !settings.OnboardingCompleted)
            {
                window.BeginInvoke(() => window.ShowOnboarding(isReplay: false));
            }
        };

        if (shotPath is not null)
        {
            var withSelection = args.Any(a => a.Equals("--select", StringComparison.OrdinalIgnoreCase));
            var aboutDialog = args.Any(a => a.Equals("--about", StringComparison.OrdinalIgnoreCase));
            var aboutStateArg = args.FirstOrDefault(a => a.StartsWith("--about-state=", StringComparison.OrdinalIgnoreCase));
            var aboutState = aboutStateArg?.Substring("--about-state=".Length);
            var closeDialog = args.Any(a => a.Equals("--close-modal", StringComparison.OrdinalIgnoreCase));
            var settingsDialog = args.Any(a => a.Equals("--settings", StringComparison.OrdinalIgnoreCase));
            var settingsSectionArg = args.FirstOrDefault(a => a.StartsWith("--settings-section=", StringComparison.OrdinalIgnoreCase));
            int? settingsSection = settingsSectionArg is not null
                && int.TryParse(settingsSectionArg.AsSpan("--settings-section=".Length), CultureInfo.InvariantCulture, out var parsedSection)
                    ? parsedSection
                    : null;
            var settingsQueryArg = args.FirstOrDefault(a => a.StartsWith("--settings-query=", StringComparison.OrdinalIgnoreCase));
            var settingsQuery = settingsQueryArg?.Substring("--settings-query=".Length);
            var settingsSaved = args.Any(a => a.Equals("--settings-saved", StringComparison.OrdinalIgnoreCase));
            var propertiesDialog = args.Any(a => a.Equals("--properties", StringComparison.OrdinalIgnoreCase));
            var passwordDialog = args.Any(a => a.Equals("--password", StringComparison.OrdinalIgnoreCase));
            var onboardingDialog = args.Any(a => a.Equals("--onboarding", StringComparison.OrdinalIgnoreCase));
            var onboardingStepArg = args.FirstOrDefault(a => a.StartsWith("--onboarding-step=", StringComparison.OrdinalIgnoreCase));
            int? onboardingStep = onboardingStepArg is not null
                && int.TryParse(onboardingStepArg.AsSpan("--onboarding-step=".Length), CultureInfo.InvariantCulture, out var parsedOnboardingStep)
                    ? parsedOnboardingStep
                    : null;
            var widthArg = args.FirstOrDefault(a => a.StartsWith("--width=", StringComparison.OrdinalIgnoreCase));
            int? requestedWidth = widthArg is not null
                && int.TryParse(widthArg.AsSpan("--width=".Length), CultureInfo.InvariantCulture, out var parsedWidth)
                    ? parsedWidth
                    : null;
            var toolbarOverflow = args.Any(a => a.Equals("--toolbar-overflow", StringComparison.OrdinalIgnoreCase));
            var moreMenu = args.Any(a => a.Equals("--more-menu", StringComparison.OrdinalIgnoreCase));
            var thumbMenu = args.Any(a => a.Equals("--thumb-menu", StringComparison.OrdinalIgnoreCase));
            var tooltipShot = args.Any(a => a.Equals("--tooltip", StringComparison.OrdinalIgnoreCase));
            var extractDialog = args.Any(a => a.Equals("--extract-dialog", StringComparison.OrdinalIgnoreCase));
            var exportAnnotationsDialog = args.Any(a => a.Equals("--export-annotations-dialog", StringComparison.OrdinalIgnoreCase));
            var exportAnnotationsGallery = args.Any(a => a.Equals("--export-annotations-gallery", StringComparison.OrdinalIgnoreCase));
            var accentIntensityGallery = args.Any(a => a.Equals("--accent-intensity-gallery", StringComparison.OrdinalIgnoreCase));
            var sidePanelTooltipGallery = args.Any(a => a.Equals("--side-panel-tooltip-gallery", StringComparison.OrdinalIgnoreCase));
            var sidePanelHover = args.Any(a => a.Equals("--side-panel-hover", StringComparison.OrdinalIgnoreCase));
            var zoomBannerArg = args.FirstOrDefault(a =>
                a.Equals("--zoom-banner", StringComparison.OrdinalIgnoreCase)
                || a.StartsWith("--zoom-banner=", StringComparison.OrdinalIgnoreCase));
            var zoomBannerMode = zoomBannerArg is null
                ? null
                : zoomBannerArg.Contains('=')
                    ? zoomBannerArg[(zoomBannerArg.IndexOf('=') + 1)..]
                    : "manual";
            var pageMenu = args.Any(a => a.Equals("--page-menu", StringComparison.OrdinalIgnoreCase));
            var mergeDialog = args.Any(a => a.Equals("--merge-dialog", StringComparison.OrdinalIgnoreCase));
            var mergeEmpty = args.Any(a => a.Equals("--merge-empty", StringComparison.OrdinalIgnoreCase));
            var unsavedDialog = args.Any(a => a.Equals("--unsaved-dialog", StringComparison.OrdinalIgnoreCase));
            var shortcutsDialog = args.Any(a => a.Equals("--shortcuts", StringComparison.OrdinalIgnoreCase));
            var updateNotice = args.Any(a => a.Equals("--update-notice", StringComparison.OrdinalIgnoreCase));
            var searchArg = args.FirstOrDefault(a => a.StartsWith("--search=", StringComparison.OrdinalIgnoreCase));
            var searchTerm = searchArg?.Substring("--search=".Length);
            var panelArg = args.FirstOrDefault(a => a.StartsWith("--panel=", StringComparison.OrdinalIgnoreCase));
            var noticeScrollArg = args.FirstOrDefault(a => a.StartsWith("--notice-scroll=", StringComparison.OrdinalIgnoreCase));
            var noticeScroll = noticeScrollArg is not null
                && int.TryParse(noticeScrollArg.AsSpan("--notice-scroll=".Length), CultureInfo.InvariantCulture, out var parsedScroll)
                    ? parsedScroll
                    : 0;
            // A malformed dev flag is ignored like an absent one: an unguarded
            // parse would crash the process before the window ever shows.
            int? panelTab = panelArg is not null
                && int.TryParse(panelArg.AsSpan("--panel=".Length), CultureInfo.InvariantCulture, out var parsedPanel)
                    ? parsedPanel
                    : null;
            var recentHover = args.Any(a => a.Equals("--recent-hover", StringComparison.OrdinalIgnoreCase));
            var panelRotateArg = args.FirstOrDefault(a => a.StartsWith("--panel-rotate=", StringComparison.OrdinalIgnoreCase));
            int? panelRotation = panelRotateArg is not null
                && int.TryParse(panelRotateArg.AsSpan("--panel-rotate=".Length), CultureInfo.InvariantCulture, out var parsedPanelRotation)
                    ? parsedPanelRotation
                    : null;
            window.Shown += async (_, _) =>
            {
                // Opening is asynchronous (the document is loaded on the PDFium
                // thread), so wait for it when a target file was specified.
                if (initial is not null)
                {
                    for (var i = 0; i < 60 && !window.HasDocument; i++)
                    {
                        await Task.Delay(100);
                    }
                }
                else
                {
                    await Task.Delay(300);
                }
                await ScreenshotProbe.CaptureAsync(window, shotPath, withSelection, searchTerm, panelTab, aboutDialog, closeDialog, settingsDialog, updateNotice, noticeScroll, aboutState, shortcutsDialog, settingsSection, settingsQuery, settingsSaved, propertiesDialog, passwordDialog, onboardingDialog, onboardingStep, requestedWidth, toolbarOverflow, moreMenu, pageMenu, mergeDialog, mergeEmpty, unsavedDialog, thumbMenu, tooltipShot, extractDialog, exportAnnotationsDialog, exportAnnotationsGallery, sidePanelHover, zoomBannerMode, panelRotation, switcherHover, recentHover, initial, switcherQuery, switcherConfirm, accentIntensityGallery, sidePanelTooltipGallery);
                window.Close();
            };
        }

        try
        {
            Application.Run(window);
        }
        catch (Exception ex)
        {
            AppLog.Error("Unhandled exception at the message loop", ex);
            ThemedMessageBox.Show(
                $"{Strings.Get("ErrorTitle")}{Environment.NewLine}{Environment.NewLine}{ex.Message}",
                Strings.Get("AppTitle"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }
}
