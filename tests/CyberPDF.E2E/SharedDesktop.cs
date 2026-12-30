using System.Runtime.InteropServices;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Exceptions;
using Xunit.Sdk;

namespace CyberPDF.E2E;

/// <summary>
/// Shared helpers for desktop E2E tests on a shared Windows desktop: posted
/// input that does not depend on OS foreground, UI Automation default actions,
/// and native window enumeration for windows UIA omits on this host.
/// </summary>
internal static class SharedDesktop
{
    private const int GwOwner = 4;
    private const int GwlExStyle = -20;
    private const long WsExLayered = 0x00080000;
    private const uint WmMouseMove = 0x0200;
    private const uint WmLButtonDown = 0x0201;
    private const uint WmLButtonUp = 0x0202;
    private const uint WmRButtonDown = 0x0204;
    private const uint WmRButtonUp = 0x0205;

    public static IntPtr FocusedHwnd(IntPtr windowHwnd)
    {
        var focused = GetFocusedChildHwnd(windowHwnd);
        return focused != IntPtr.Zero ? focused : windowHwnd;
    }

    private static IntPtr GetFocusedChildHwnd(IntPtr windowHwnd)
    {
        var result = IntPtr.Zero;
        using var done = new ManualResetEventSlim();
        var thread = new Thread(() =>
        {
            try
            {
                _ = PeekMessage(out _, IntPtr.Zero, 0, 0, 0);
                var windowThread = GetWindowThreadProcessId(windowHwnd, out _);
                var thisThread = GetCurrentThreadId();
                var attached = windowThread != thisThread
                    && AttachThreadInput(thisThread, windowThread, true);
                try
                {
                    result = GetFocus();
                }
                finally
                {
                    if (attached)
                    {
                        AttachThreadInput(thisThread, windowThread, false);
                    }
                }
            }
            finally
            {
                done.Set();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        done.Wait(TimeSpan.FromSeconds(5));
        thread.Join(TimeSpan.FromSeconds(5));
        return result;
    }

    // Posted (queued) messages, not SendMessage: WinForms runs its
    // PreviewKeyDown/KeyDown bubbling from the message pump's
    // PreProcessMessage, which direct SendMessage calls bypass.
    public static void PostChord(IntPtr hwnd, int virtualKey, params int[] modifierVirtualKeys)
    {
        const uint WmKeyDown = 0x0100;
        const uint WmKeyUp = 0x0101;
        foreach (var modifier in modifierVirtualKeys)
        {
            _ = PostMessage(hwnd, WmKeyDown, (IntPtr)modifier, IntPtr.Zero);
            Thread.Sleep(30);
        }
        _ = PostMessage(hwnd, WmKeyDown, (IntPtr)virtualKey, IntPtr.Zero);
        Thread.Sleep(50);
        _ = PostMessage(hwnd, WmKeyUp, (IntPtr)virtualKey, IntPtr.Zero);
        for (var index = modifierVirtualKeys.Length - 1; index >= 0; index--)
        {
            _ = PostMessage(hwnd, WmKeyUp, (IntPtr)modifierVirtualKeys[index], IntPtr.Zero);
        }
    }

    public static void PostKey(IntPtr hwnd, int virtualKey)
    {
        const uint WmKeyDown = 0x0100;
        const uint WmKeyUp = 0x0101;
        _ = PostMessage(hwnd, WmKeyDown, (IntPtr)virtualKey, IntPtr.Zero);
        Thread.Sleep(50);
        _ = PostMessage(hwnd, WmKeyUp, (IntPtr)virtualKey, IntPtr.Zero);
    }

    public static void SignalEditChange(IntPtr editHwnd)
    {
        const uint WmChar = 0x0102;
        const int VkEnd = 0x23;
        PostKey(editHwnd, VkEnd);
        _ = PostMessage(editHwnd, WmChar, (IntPtr)' ', IntPtr.Zero);
        Thread.Sleep(30);
        _ = PostMessage(editHwnd, WmChar, (IntPtr)'\b', IntPtr.Zero);
        Thread.Sleep(80);
    }

    public static bool PostCommand(IntPtr hwnd, int commandId)
        => PostMessage(hwnd, 0x0111, (IntPtr)commandId, IntPtr.Zero);

    public static void PostRightClick(IntPtr hwnd)
    {
        if (!GetClientRect(hwnd, out var rect))
        {
            throw new InvalidOperationException("Target window client rect is available.");
        }
        var x = Math.Max(1, rect.Right / 2);
        var y = Math.Max(1, rect.Bottom / 2);
        var lParam = (IntPtr)((y << 16) | (x & 0xFFFF));
        if (!PostMessage(hwnd, WmMouseMove, IntPtr.Zero, lParam))
        {
            throw new InvalidOperationException("Target window receives mouse move.");
        }
        if (!PostMessage(hwnd, WmRButtonDown, (IntPtr)0x0002, lParam))
        {
            throw new InvalidOperationException("Target window receives right-button down.");
        }
        Thread.Sleep(30);
        if (!PostMessage(hwnd, WmRButtonUp, IntPtr.Zero, lParam))
        {
            throw new InvalidOperationException("Target window receives right-button up.");
        }
    }

    public static void PostLeftClick(IntPtr hwnd)
    {
        if (!GetClientRect(hwnd, out var rect))
        {
            throw new InvalidOperationException("Target window client rect is available.");
        }
        var x = Math.Max(1, rect.Right / 2);
        var y = Math.Max(1, rect.Bottom / 2);
        var lParam = (IntPtr)((y << 16) | (x & 0xFFFF));
        if (!PostMessage(hwnd, WmMouseMove, IntPtr.Zero, lParam))
        {
            throw new InvalidOperationException("Target window receives mouse move.");
        }
        if (!PostMessage(hwnd, WmLButtonDown, (IntPtr)0x0001, lParam))
        {
            throw new InvalidOperationException("Target window receives left-button down.");
        }
        Thread.Sleep(30);
        if (!PostMessage(hwnd, WmLButtonUp, IntPtr.Zero, lParam))
        {
            throw new InvalidOperationException("Target window receives left-button up.");
        }
    }

    public static void PerformDefaultAction(AutomationElement element, string description)
    {
        var invoke = element.Patterns.Invoke.PatternOrDefault;
        if (invoke is not null)
        {
            invoke.Invoke();
            return;
        }
        var legacy = element.Patterns.LegacyIAccessible.PatternOrDefault;
        if (legacy is not null)
        {
            legacy.DoDefaultAction();
            return;
        }
        throw new XunitException($"{description} exposes no invoke or default action pattern.");
    }

    public static bool IsShown(CyberPdfApp app, string automationId)
    {
        var element = app.MainWindow.FindFirstDescendant(cf => cf.ByAutomationId(automationId));
        return element is not null && !element.Properties.IsOffscreen.ValueOrDefault;
    }

    public static bool IsElementNamed(CyberPdfApp app, string automationId, string name)
    {
        var element = app.MainWindow.FindFirstDescendant(cf => cf.ByAutomationId(automationId));
        return element is not null
            && !element.Properties.IsOffscreen.ValueOrDefault
            && element.Name == name;
    }

    public static bool WaitFor(Func<bool> condition, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            try
            {
                if (condition())
                {
                    return true;
                }
            }
            catch (Exception ex) when (IsTransient(ex))
            {
                // The UI may be rebuilding; poll again inside the short window.
            }
            Thread.Sleep(100);
        }
        return false;
    }

    public static bool IsTransient(Exception ex)
        => ex is COMException or ElementNotAvailableException or InvalidOperationException or TimeoutException;

    // The UIA tree of this shared desktop does not list every top-level window,
    // so dialogs are found by walking the process's real HWNDs. The modal
    // backdrop is a layered owned window; callers include it only when they
    // explicitly verify its presence or absence.
    public static HashSet<IntPtr> VisibleTopLevelWindows(uint processId, bool includeLayered = false)
    {
        var result = new HashSet<IntPtr>();
        EnumWindows((hwnd, lparam) =>
        {
            _ = GetWindowThreadProcessId(hwnd, out var owner);
            if (owner == processId && IsWindowVisible(hwnd) && (includeLayered || !IsLayered(hwnd)))
            {
                result.Add(hwnd);
            }
            return true;
        }, IntPtr.Zero);
        return result;
    }

    public static bool IsLayered(IntPtr hwnd)
        => (GetWindowLongPtr(hwnd, GwlExStyle).ToInt64() & WsExLayered) != 0;

    public static IntPtr GetOwner(IntPtr hwnd) => GetWindow(hwnd, GwOwner);

    public static void MaximizeWindow(IntPtr hwnd) => ShowWindow(hwnd, 3);

    public static bool IsWindowEnabled(IntPtr hwnd) => IsWindowEnabledNative(hwnd);

    public static bool IsDialogSized(IntPtr hwnd)
    {
        if (!GetWindowRect(hwnd, out var rect))
        {
            return false;
        }
        return rect.Right - rect.Left > 200 && rect.Bottom - rect.Top > 100;
    }

    public static string GetWindowTextOf(IntPtr hwnd)
    {
        var buffer = new char[256];
        var length = GetWindowText(hwnd, buffer, buffer.Length);
        return new string(buffer, 0, Math.Max(0, length));
    }

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll")]
    private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool attach);

    [DllImport("user32.dll")]
    private static extern IntPtr GetFocus();

    [StructLayout(LayoutKind.Sequential)]
    private struct Msg
    {
        public IntPtr HWnd;
        public uint Message;
        public IntPtr WParam;
        public IntPtr LParam;
        public uint Time;
        public int PtX;
        public int PtY;
    }

    [DllImport("user32.dll")]
    private static extern bool PeekMessage(out Msg msg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax, uint wRemoveMsg);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetClientRect(IntPtr hWnd, out NativeRect rect);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hWnd, int command);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int index);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int command);

    [DllImport("user32.dll", EntryPoint = "IsWindowEnabled")]
    private static extern bool IsWindowEnabledNative(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out WindowRect rect);

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, [Out] char[] text, int maxCount);
}
