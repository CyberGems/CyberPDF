using System.Runtime.ExceptionServices;
using CyberPDF.Common.I18n;
using CyberPDF.Common.Settings;
using CyberPDF.Common.Shell;
using CyberPDF.UI.Controls;
using CyberPDF.UI.Services;
using CyberPDF.UI.Theming;
using Xunit;

namespace CyberPDF.Tests;

public sealed class TrayControllerDisposeTests
{
    [Fact]
    public void Dispose_WhileTrayPinTipIsOpen_DoesNotThrow()
    {
        RunOnStaThread(() =>
        {
            using var controller = new TrayController(
                ownerHandle: IntPtr.Zero,
                icon: null,
                isWindowVisible: () => false,
                getRecentFiles: () => [],
                onToggleVisibility: () => { },
                onShowAndOpen: () => { },
                onOpenRecent: _ => { },
                onSettings: () => { },
                onAbout: _ => { },
                onCheckUpdates: () => { },
                onExit: () => { });

            controller.ShowTrayPinTip(automatic: false);
            controller.ShowTrayPinTip(automatic: false);
            controller.Dispose();
            controller.Dispose();
        });
    }

    [Fact]
    public void RefreshLabels_ReappliesLanguageToOpenTrayPinTip()
    {
        RunOnStaThread(() =>
        {
            using var controller = new TrayController(
                ownerHandle: IntPtr.Zero,
                icon: null,
                isWindowVisible: () => false,
                getRecentFiles: () => [],
                onToggleVisibility: () => { },
                onShowAndOpen: () => { },
                onOpenRecent: _ => { },
                onSettings: () => { },
                onAbout: _ => { },
                onCheckUpdates: () => { },
                onExit: () => { });

            controller.ShowTrayPinTip(automatic: false);
            var tip = controller.TrayPinTipFormForTest;
            Assert.NotNull(tip);

            var previous = Strings.Current;
            try
            {
                foreach (var language in Languages.All.Where(language => language != previous))
                {
                    Strings.Current = language;
                    controller.RefreshLabels();
                    Assert.Equal(Strings.Get("TrayPinTitle"), tip!.Text);
                }
            }
            finally
            {
                Strings.Current = previous;
            }
        });
    }

    [Fact]
    public void TrayMenu_OpensFlyouts_AppliesAllThemesAndDisposesCleanly()
    {
        RunOnStaThread(() =>
        {
            using var controller = new TrayController(
                ownerHandle: IntPtr.Zero,
                icon: null,
                isWindowVisible: () => true,
                getRecentFiles: () => [@"C:\docs\sample-report.pdf"],
                onToggleVisibility: () => { },
                onShowAndOpen: () => { },
                onOpenRecent: _ => { },
                onSettings: () => { },
                onAbout: _ => { },
                onCheckUpdates: () => { },
                onExit: () => { });

            try
            {
                controller.ShowContextMenuForTest();
                var menu = controller.ActiveTrayFormForTest;
                Assert.NotNull(menu);
                Assert.True(menu!.Visible);

                menu.OpenFlyoutForTest("help");
                Assert.NotNull(menu.ActiveFlyoutForTest);
                Assert.True(menu.ActiveFlyoutForTest!.Visible);

                menu.OpenFlyoutForTest("suite");
                Assert.NotNull(menu.ActiveFlyoutForTest);
                Assert.True(menu.ActiveFlyoutForTest!.Visible);

                foreach (var theme in new[] { AppTheme.Default, AppTheme.Gray, AppTheme.Light })
                {
                    Theme.Apply(theme);
                    controller.RefreshLabels();
                }

                controller.Dispose();
                controller.Dispose();
                Assert.Null(controller.ActiveTrayFormForTest);
            }
            finally
            {
                Theme.Apply(AppTheme.Default);
            }
        });
    }

    [Fact]
    public void TrayMenu_HoverTooltipOnRecentItem_DoesNotDeactivateOrCloseMenu()
    {
        RunOnStaThread(() =>
        {
            var tempPdf = Path.Combine(Path.GetTempPath(), $"cyberpdf-tray-hover-{Guid.NewGuid():N}.pdf");
            File.WriteAllText(tempPdf, "%PDF-1.4\n");

            try
            {
                using var controller = new TrayController(
                    ownerHandle: IntPtr.Zero,
                    icon: null,
                    isWindowVisible: () => true,
                    getRecentFiles: () => [tempPdf],
                    onToggleVisibility: () => { },
                    onShowAndOpen: () => { },
                    onOpenRecent: _ => { },
                    onSettings: () => { },
                    onAbout: _ => { },
                    onCheckUpdates: () => { },
                    onExit: () => { });

                controller.ShowContextMenuForTest();
                var menu = controller.ActiveTrayFormForTest;
                Assert.NotNull(menu);

                var deactivated = false;
                var deactivatedDuringTooltipSequence = false;
                var visibleDuringShow = false;
                var visibleAfterHide = false;
                menu!.Deactivate += (_, _) => deactivated = true;

                using var timer = new System.Windows.Forms.Timer { Interval = 50 };
                var stage = 0;
                timer.Tick += (_, _) =>
                {
                    stage++;
                    if (stage == 1)
                    {
                        menu.TriggerRecentTooltipForTest();
                        Application.DoEvents();
                        visibleDuringShow = menu.Visible && controller.ActiveTrayFormForTest is not null;
                    }
                    else if (stage == 2)
                    {
                        menu.TriggerHeaderTooltipForTest();
                        Application.DoEvents();
                        visibleDuringShow = visibleDuringShow && menu.Visible && controller.ActiveTrayFormForTest is not null;
                    }
                    else if (stage == 3)
                    {
                        menu.DismissTooltipForTest();
                        Application.DoEvents();
                        visibleAfterHide = menu.Visible && controller.ActiveTrayFormForTest is not null;
                    }
                    else
                    {
                        timer.Stop();
                        // The cleanup close itself deactivates the menu, so freeze
                        // the verdict before DismissAll: what this test guards is
                        // deactivation during the tooltip sequence, not during close.
                        deactivatedDuringTooltipSequence = deactivated;
                        menu.DismissAll();
                    }
                };
                menu.Activate();
                timer.Start();
                System.Windows.Forms.Application.Run(menu);

                Assert.False(string.IsNullOrWhiteSpace(Strings.Get("TrayAboutTooltip")));
                Assert.False(deactivatedDuringTooltipSequence);
                Assert.True(visibleDuringShow);
                Assert.True(visibleAfterHide);
            }
            finally
            {
                if (File.Exists(tempPdf))
                {
                    File.Delete(tempPdf);
                }
            }
        });
    }

    [Fact]
    public void TrayMenu_HelpFlyout_MatchesSuiteOrderAndNeverClipsInAnyLanguage()
    {
        RunOnStaThread(() =>
        {
            var previous = Strings.Current;
            try
            {
                foreach (var language in Languages.All)
                {
                    Strings.Current = language;
                    using var controller = new TrayController(
                        ownerHandle: IntPtr.Zero,
                        icon: null,
                        isWindowVisible: () => true,
                        getRecentFiles: () => [],
                        onToggleVisibility: () => { },
                        onShowAndOpen: () => { },
                        onOpenRecent: _ => { },
                        onSettings: () => { },
                        onAbout: _ => { },
                        onCheckUpdates: () => { },
                        onExit: () => { },
                        onShortcuts: () => { });

                    controller.ShowContextMenuForTest();
                    var menu = controller.ActiveTrayFormForTest;
                    Assert.NotNull(menu);
                    menu!.OpenFlyoutForTest("help");
                    var flyout = menu.ActiveFlyoutForTest;
                    Assert.NotNull(flyout);

                    var expectedKeys = new string?[]
                    {
                        "ShortcutsSheetTitle",
                        "TrayOnlineDocs",
                        "TrayFaq",
                        "TrayChangelog",
                        "TrayReportIssue",
                        "TrayCopyDiagnosticInfo",
                        null,
                        "GitHubStar",
                        "TrayOfficialWebsite",
                        "TrayDonate",
                        null,
                        "TrayKeepVisibleInTray",
                        null,
                        "TrayCheckUpdates",
                        "TrayAbout",
                    };

                    var rows = flyout!.RowsForTest;
                    Assert.Equal(expectedKeys.Length, rows.Count);
                    var scale = flyout.ScaleForTest;
                    for (var i = 0; i < expectedKeys.Length; i++)
                    {
                        var expectedKey = expectedKeys[i];
                        var row = rows[i];
                        if (expectedKey is null)
                        {
                            Assert.Equal(TrayRowKind.Separator, row.Kind);
                            continue;
                        }
                        Assert.Equal(TrayRowKind.Action, row.Kind);
                        Assert.Equal(Strings.Get(expectedKey), row.Text);

                        var measured = TextRenderer.MeasureText(
                            row.Text,
                            flyout.RowFontForTest,
                            Size.Empty,
                            TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
                        var requiredWidth = (int)Math.Round(TrayMenuMetrics.CardPadding * 2 * scale)
                            + (int)Math.Round(TrayMenuMetrics.CommandTextX * scale)
                            + measured
                            + (int)Math.Round(TrayMenuMetrics.CommandReserve * scale);
                        Assert.True(
                            flyout.ClientSize.Width >= requiredWidth,
                            $"Locale {language.Code} clipped '{row.Text}': width={flyout.ClientSize.Width} < required={requiredWidth}");
                    }

                    Assert.True(
                        flyout.ClientSize.Width < (int)Math.Round(520 * scale),
                        $"Locale {language.Code} Help flyout grew abnormally wide: {flyout.ClientSize.Width}px at scale {scale}");
                }
            }
            finally
            {
                Strings.Current = previous;
            }
        });
    }

    [Fact]
    public void TrayMenu_SuiteFlyout_ScrollbarStaysInRightGutter()
    {
        RunOnStaThread(() =>
        {
            using var controller = new TrayController(
                ownerHandle: IntPtr.Zero,
                icon: null,
                isWindowVisible: () => true,
                getRecentFiles: () => [],
                onToggleVisibility: () => { },
                onShowAndOpen: () => { },
                onOpenRecent: _ => { },
                onSettings: () => { },
                onAbout: _ => { },
                onCheckUpdates: () => { },
                onExit: () => { });

            controller.ShowContextMenuForTest();
            var menu = controller.ActiveTrayFormForTest;
            Assert.NotNull(menu);
            menu!.OpenFlyoutForTest("suite");
            var flyout = menu.ActiveFlyoutForTest;
            Assert.NotNull(flyout);

            var thumb = flyout!.ScrollThumbRectForTest;
            if (!thumb.IsEmpty)
            {
                var scale = flyout.ScaleForTest;
                Assert.True(
                    thumb.Left >= flyout.ClientSize.Width - (int)Math.Round(16 * scale),
                    $"Scrollbar thumb overlaps list content: thumb={thumb}, width={flyout.ClientSize.Width}");
                Assert.True(
                    thumb.Right <= flyout.ClientSize.Width,
                    $"Scrollbar thumb overflows right edge: thumb={thumb}, width={flyout.ClientSize.Width}");
            }
        });
    }

    [Fact]
    public void TrayMenu_ReusesCachedFlyouts_AndSupportsKeyboardNavigation()
    {
        RunOnStaThread(() =>
        {
            using var controller = new TrayController(
                ownerHandle: IntPtr.Zero,
                icon: null,
                isWindowVisible: () => true,
                getRecentFiles: () => [],
                onToggleVisibility: () => { },
                onShowAndOpen: () => { },
                onOpenRecent: _ => { },
                onSettings: () => { },
                onAbout: _ => { },
                onCheckUpdates: () => { },
                onExit: () => { },
                onShortcuts: () => { });

            controller.ShowContextMenuForTest();
            var menu = controller.ActiveTrayFormForTest;
            Assert.NotNull(menu);
            Assert.True(TrayMenuForm.HoverOpenDelayMsForTest <= 50);

            menu.OpenFlyoutForTest("help");
            var firstHelp = menu.ActiveFlyoutForTest;
            Assert.NotNull(firstHelp);
            Assert.True(firstHelp!.Visible);
            Assert.True(firstHelp.HandleKeyDown(Keys.Down));
            Assert.Equal(0, firstHelp.HoveredSlotForTest);
            Assert.True(firstHelp.HandleKeyDown(Keys.Down));
            Assert.Equal(1, firstHelp.HoveredSlotForTest);
            Assert.True(firstHelp.HandleKeyDown(Keys.Up));
            Assert.Equal(0, firstHelp.HoveredSlotForTest);

            menu.OpenFlyoutForTest("suite");
            var suite = menu.ActiveFlyoutForTest;
            Assert.NotNull(suite);
            Assert.False(firstHelp.Visible);
            Assert.True(suite!.Visible);

            menu.OpenFlyoutForTest("help");
            Assert.Same(firstHelp, menu.ActiveFlyoutForTest);
            Assert.True(firstHelp.Visible);
            Assert.False(suite.Visible);
        });
    }

    [Fact]
    public void MoreHelpMenu_DiagnosticsLabelAndOrderMatchSuiteStandardInAllLanguages()
    {
        RunOnStaThread(() =>
        {
            var previous = Strings.Current;
            try
            {
                var expectedKeys = new string?[]
                {
                    "ShortcutsSheetTitle",
                    "TrayOnlineDocs",
                    "TrayFaq",
                    "TrayChangelog",
                    "TrayReportIssue",
                    "TrayCopyDiagnosticInfo",
                    null,
                    "GitHubStar",
                    "TrayOfficialWebsite",
                    null,
                    "TrayKeepVisibleInTray",
                    null,
                    "TrayCheckUpdates",
                    "TrayAbout",
                };

                foreach (var language in Languages.All)
                {
                    Strings.Current = language;
                    Assert.Equal(Strings.Get("TrayCopyDiagnosticInfo"), Strings.Get("CopyDiagnostics"));

                    var items = expectedKeys.Select(key => key is null
                        ? ContextMenuItem.Separator()
                        : key == "ShortcutsSheetTitle"
                            ? new ContextMenuItem(Strings.Get(key), () => { }, IconKind.Keyboard) { InputGestureText = "Ctrl+/" }
                            : new ContextMenuItem(Strings.Get(key), () => { }, IconKind.Info)).ToArray();

                    using var menu = ThemedContextMenu.Create(items);
                    Assert.Equal(expectedKeys.Length, menu.Items.Count);
                    for (var i = 0; i < expectedKeys.Length; i++)
                    {
                        var key = expectedKeys[i];
                        if (key is null)
                        {
                            Assert.IsType<ToolStripSeparator>(menu.Items[i]);
                            continue;
                        }
                        var entry = Assert.IsType<ToolStripMenuItem>(menu.Items[i]);
                        Assert.Equal(Strings.Get(key), entry.Text);
                        var measured = TextRenderer.MeasureText(
                            entry.Text,
                            menu.Font,
                            Size.Empty,
                            TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
                        Assert.True(
                            entry.Width >= measured + 40,
                            $"Locale {language.Code} item '{entry.Text}' too narrow: width={entry.Width}, measured={measured}.");
                    }
                }
            }
            finally
            {
                Strings.Current = previous;
            }
        });
    }

    private static void RunOnStaThread(Action action)
    {
        ExceptionDispatchInfo? captured = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                captured = ExceptionDispatchInfo.Capture(ex);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        captured?.Throw();
    }
}
