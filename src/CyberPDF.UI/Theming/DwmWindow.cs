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
    private const int GwlExStyle = -20;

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

    /// <summary>
    /// Updates an extended window style bit directly via GWL_EXSTYLE without
    /// invoking WinForms UpdateStyles() (which sends SWP_FRAMECHANGED and flashes).
    /// </summary>
    public static void TrySetExStyleBit(IntPtr hwnd, int bit, bool enabled)
    {
        if (hwnd == IntPtr.Zero)
        {
            return;
        }
        var current = GetExStyle(hwnd);
        var next = enabled ? (current | (nint)bit) : (current & ~(nint)bit);
        if (next != current)
        {
            SetExStyle(hwnd, next);
        }
    }

    public static void Flush() => _ = DwmFlush();

    private static nint GetExStyle(IntPtr hwnd)
        => IntPtr.Size == 8 ? GetWindowLongPtr64(hwnd, GwlExStyle) : GetWindowLong32(hwnd, GwlExStyle);

    private static void SetExStyle(IntPtr hwnd, nint value)
    {
        if (IntPtr.Size == 8)
        {
            _ = SetWindowLongPtr64(hwnd, GwlExStyle, value);
        }
        else
        {
            _ = SetWindowLong32(hwnd, GwlExStyle, (int)value);
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(
        IntPtr hwnd, int dwAttribute, ref int pvAttribute, int cbAttribute);

    [DllImport("dwmapi.dll")]
    private static extern int DwmFlush();

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong32(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern nint GetWindowLongPtr64(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static extern int SetWindowLong32(IntPtr hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern nint SetWindowLongPtr64(IntPtr hWnd, int nIndex, nint dwNewLong);
}
