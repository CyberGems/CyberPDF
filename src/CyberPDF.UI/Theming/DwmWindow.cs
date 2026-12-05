using System.Runtime.InteropServices;

namespace CyberPDF.UI.Theming;

/// <summary>
/// Thin DWM helpers for frameless windows: disables OS morph transitions that
/// flash empty frames from the taskbar and supports cloaking until the first
/// composited paint completes.
/// </summary>
internal static class DwmWindow
{
    private const int DwmwaTransitionsForcedDisabled = 3;
    private const int DwmwaCloak = 13;

    public static void TrySetTransitionsForcedDisabled(IntPtr hwnd, bool disabled)
    {
        if (hwnd == IntPtr.Zero)
        {
            return;
        }
        var value = disabled ? 1 : 0;
        _ = DwmSetWindowAttribute(hwnd, DwmwaTransitionsForcedDisabled, ref value, sizeof(int));
    }

    public static bool TrySetCloaked(IntPtr hwnd, bool cloaked)
    {
        if (hwnd == IntPtr.Zero)
        {
            return false;
        }
        var value = cloaked ? 1 : 0;
        return DwmSetWindowAttribute(hwnd, DwmwaCloak, ref value, sizeof(int)) >= 0;
    }

    public static void Flush() => _ = DwmFlush();

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(
        IntPtr hwnd, int dwAttribute, ref int pvAttribute, int cbAttribute);

    [DllImport("dwmapi.dll")]
    private static extern int DwmFlush();
}
