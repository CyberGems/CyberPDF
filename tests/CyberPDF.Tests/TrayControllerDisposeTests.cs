using System.Runtime.ExceptionServices;
using CyberPDF.Common.Settings;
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
