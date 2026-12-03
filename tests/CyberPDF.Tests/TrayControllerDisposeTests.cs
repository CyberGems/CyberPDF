using System.Runtime.ExceptionServices;
using CyberPDF.UI.Services;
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
