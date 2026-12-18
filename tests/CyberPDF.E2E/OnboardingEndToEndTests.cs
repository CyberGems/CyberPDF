using System.Diagnostics;
using System.Runtime.InteropServices;
using CyberPDF.Common.Settings;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Conditions;
using FlaUI.Core.Input;
using FlaUI.Core.WindowsAPI;
using Xunit;
using Xunit.Abstractions;
using Xunit.Sdk;

namespace CyberPDF.E2E;

/// <summary>
/// First-run and replay onboarding against the real executable. On this shared
/// desktop UIA does not enumerate every top-level window, so dialogs are found
/// by walking the process's visible HWNDs and driven with posted key messages,
/// the same approach KeyboardEndToEndTests uses.
/// </summary>
public sealed class OnboardingEndToEndTests : IDisposable
{
    private const int GwOwner = 4;
    private const int GwlExStyle = -20;
    private const long WsExLayered = 0x00080000;
    private static readonly TimeSpan UiTimeout = TimeSpan.FromSeconds(45);

    private readonly TestProfile _profile = new();
    private readonly ITestOutputHelper _output;

    public OnboardingEndToEndTests(ITestOutputHelper output) => _output = output;

    public void Dispose() => _profile.Dispose();

    [Fact]
    public void FirstRunOnboarding_SkipsWithEscape_AndReplaysFromSettings()
    {
        var app = CyberPdfApp.Launch(_profile);
        try
        {
            app.BringToFront();
            var processId = (uint)app.MainWindow.Properties.ProcessId.ValueOrDefault;
            var mainHwnd = WaitForMainWindow(processId);
            var onboardingHwnd = WaitForOnboarding(processId, mainHwnd, "first-run onboarding appears");
            WaitForBackdrop(processId, mainHwnd, "onboarding backdrop appears");
            Assert.Contains("CyberPDF", GetWindowTextOf(onboardingHwnd), StringComparison.OrdinalIgnoreCase);

            SendEscapeUntilClosed(processId, onboardingHwnd);
            WaitUntil(() => !VisibleTopLevelWindows(processId).Contains(onboardingHwnd), "onboarding closes on Escape");
            WaitUntil(() => !VisibleTopLevelWindows(processId).Any(IsLayered), "onboarding backdrop closes");
            WaitUntil(() => File.Exists(_profile.SettingsFile) && _profile.Store.Load().OnboardingCompleted, "Escape persists onboarding completion");

            // Let the post-dialog save finish before rewriting the profile, so
            // the next launch stays quiet with no update notice or tray tip.
            Thread.Sleep(500);
            var persisted = _profile.Store.Load();
            persisted.AutoCheckForUpdates = false;
            persisted.HasSeenTrayPinTip = true;
            persisted.CloseBehavior = CloseBehaviors.Quit;
            persisted.Language = "en";
            _profile.Store.Save(persisted);

            // Kill the process (fresh profile may show the close-confirmation
            // dialog) before launching the same profile again.
            using (var process = Process.GetProcessById((int)processId))
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit(5000);
            }
        }
        finally
        {
            app.Dispose();
        }

        // Closing and reopening on the same profile must not show onboarding again.
        using var second = CyberPdfApp.Launch(_profile);
        second.BringToFront();
        var secondPid = (uint)second.MainWindow.Properties.ProcessId.ValueOrDefault;
        var secondMainHwnd = WaitForMainWindow(secondPid);
        HashSet<IntPtr> SecondWindows() => VisibleTopLevelWindows(secondPid);
        Thread.Sleep(1200);
        var secondWindows = SecondWindows();
        Assert.DoesNotContain(secondWindows, IsLayered);
        Assert.DoesNotContain(secondWindows, h => h != secondMainHwnd && !IsLayered(h) && IsDialogSized(h));

        // Settings > General > Welcome guide opens onboarding after the modal
        // Settings dialog has closed instead of stacking two modals.
        var known = SecondWindows();
        IntPtr settingsHwnd = IntPtr.Zero;
        for (var attempt = 0; attempt < 6 && settingsHwnd == IntPtr.Zero; attempt++)
        {
            if (attempt % 2 == 0)
            {
                SendChord(FocusedHwnd(secondMainHwnd), 0xBC, 0x11); // Ctrl+,
            }
            else
            {
                second.BringToFront();
                Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, (VirtualKeyShort)0xBC);
            }
            Thread.Sleep(600);
            settingsHwnd = SecondWindows().FirstOrDefault(h => !known.Contains(h) && !IsLayered(h) && IsDialogSized(h));
        }
        Assert.NotEqual(IntPtr.Zero, settingsHwnd);
        WaitForBackdrop(secondPid, secondMainHwnd, "Settings backdrop appears");

        var settingsElement = second.Desktop.Automation.FromHandle(settingsHwnd);
        Assert.NotNull(WaitForDescendant(
            settingsElement,
            cf => cf.ByAutomationId("SettingsSearchField"),
            "the Settings search field appears"));
        var welcomeButton = WaitForDescendant(
            settingsElement,
            cf => cf.ByName("Show welcome guide"),
            "the Settings welcome guide button appears");
        var invoke = welcomeButton.Patterns.Invoke.PatternOrDefault;
        Assert.NotNull(invoke);
        invoke!.Invoke();

        WaitUntil(() => !SecondWindows().Contains(settingsHwnd), "Settings closes when replay is requested");
        var replayHwnd = WaitForOnboarding(secondPid, secondMainHwnd, "welcome guide replays from Settings");
        WaitForBackdrop(secondPid, secondMainHwnd, "replay backdrop appears");
        Thread.Sleep(400);
        Assert.Single(SecondWindows(), h => h != secondMainHwnd && !IsLayered(h) && IsDialogSized(h));
        Assert.Single(SecondWindows(), h => IsLayered(h) && GetOwner(h) == secondMainHwnd);
        Assert.True(_profile.Store.Load().OnboardingCompleted);

        SendEscapeUntilClosed(secondPid, replayHwnd);
        WaitUntil(() => !SecondWindows().Contains(replayHwnd), "replayed welcome guide closes on Escape");
        WaitUntil(
            () => !SecondWindows().Any(IsLayered) && !SecondWindows().Any(h => h != secondMainHwnd && !IsLayered(h) && IsDialogSized(h)),
            "replayed welcome guide backdrop closes");
        Assert.True(_profile.Store.Load().OnboardingCompleted);
    }

    // Escape goes to the focused child (normal WinForms key bubbling) and, if
    // that was not focused yet on this shared desktop, directly to the dialog.
    private static void SendEscapeUntilClosed(uint processId, IntPtr windowHwnd)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(15);
        var attempt = 0;
        while (VisibleTopLevelWindows(processId).Contains(windowHwnd) && DateTime.UtcNow < deadline)
        {
            if (attempt % 2 == 0)
            {
                SendKey(FocusedHwnd(windowHwnd), 0x1B);
            }
            else
            {
                SendKey(windowHwnd, 0x1B);
            }
            attempt++;
            Thread.Sleep(300);
        }
    }

    private IntPtr WaitForMainWindow(uint processId)
    {
        var found = IntPtr.Zero;
        WaitUntil(
            () => (found = VisibleTopLevelWindows(processId).FirstOrDefault(h => GetOwner(h) == IntPtr.Zero)) != IntPtr.Zero,
            "the main window appears");
        return found;
    }

    private IntPtr WaitForOnboarding(uint processId, IntPtr mainHwnd, string what)
    {
        var found = IntPtr.Zero;
        WaitUntil(
            () => (found = VisibleTopLevelWindows(processId).FirstOrDefault(h => h != mainHwnd && GetOwner(h) == mainHwnd && !IsLayered(h) && IsDialogSized(h))) != IntPtr.Zero,
            what);
        return found;
    }

    private IntPtr WaitForBackdrop(uint processId, IntPtr mainHwnd, string what)
    {
        var found = IntPtr.Zero;
        WaitUntil(
            () => (found = VisibleTopLevelWindows(processId).FirstOrDefault(h => GetOwner(h) == mainHwnd && IsLayered(h))) != IntPtr.Zero,
            what);
        return found;
    }

    private AutomationElement WaitForDescendant(AutomationElement root, Func<ConditionFactory, ConditionBase> condition, string what)
    {
        AutomationElement? found = null;
        try
        {
            WaitUntil(
                () => (found = root.FindFirstDescendant(condition)) is not null,
                what);
        }
        catch (XunitException)
        {
            var descendants = root.FindAllDescendants()
                .Select(e => $"{e.ControlType} | {e.Name} | {e.AutomationId}")
                .Take(120);
            throw new XunitException($"{what}. Descendants:{Environment.NewLine}{string.Join(Environment.NewLine, descendants)}");
        }
        return found!;
    }

    private void WaitUntil(Func<bool> condition, string description)
    {
        var deadline = DateTime.UtcNow + UiTimeout;
        Exception? lastError = null;
        while (DateTime.UtcNow < deadline)
        {
            try
            {
                if (condition())
                {
                    return;
                }
            }
            catch (Exception ex) when (ex is COMException or FlaUI.Core.Exceptions.ElementNotAvailableException or InvalidOperationException or TimeoutException)
            {
                lastError = ex;
            }
            Thread.Sleep(100);
        }

        var detail = lastError is null ? string.Empty : $" Last automation error: {lastError.Message}";
        _output.WriteLine(_profile.Describe());
        throw new XunitException(
            $"{description} did not happen within {UiTimeout.TotalSeconds:0}s.{detail}{Environment.NewLine}{_profile.Describe()}");
    }

    private static IntPtr FocusedHwnd(IntPtr windowHwnd)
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
                    if (attached) AttachThreadInput(thisThread, windowThread, false);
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

    private static void SendChord(IntPtr hwnd, int virtualKey, params int[] modifierVirtualKeys)
    {
        const uint WM_KEYDOWN = 0x0100;
        const uint WM_KEYUP = 0x0101;
        foreach (var modifier in modifierVirtualKeys)
        {
            _ = PostMessage(hwnd, WM_KEYDOWN, (IntPtr)modifier, IntPtr.Zero);
            Thread.Sleep(30);
        }
        _ = PostMessage(hwnd, WM_KEYDOWN, (IntPtr)virtualKey, IntPtr.Zero);
        Thread.Sleep(50);
        _ = PostMessage(hwnd, WM_KEYUP, (IntPtr)virtualKey, IntPtr.Zero);
        for (var i = modifierVirtualKeys.Length - 1; i >= 0; i--)
        {
            _ = PostMessage(hwnd, WM_KEYUP, (IntPtr)modifierVirtualKeys[i], IntPtr.Zero);
        }
    }

    private static void SendKey(IntPtr hwnd, int virtualKey)
    {
        const uint WM_KEYDOWN = 0x0100;
        const uint WM_KEYUP = 0x0101;
        _ = PostMessage(hwnd, WM_KEYDOWN, (IntPtr)virtualKey, IntPtr.Zero);
        Thread.Sleep(50);
        _ = PostMessage(hwnd, WM_KEYUP, (IntPtr)virtualKey, IntPtr.Zero);
    }

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hWnd, int command);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int index);

    private static IntPtr GetOwner(IntPtr hwnd) => GetWindow(hwnd, GwOwner);

    private static bool IsLayered(IntPtr hwnd)
        => (GetWindowLongPtr(hwnd, GwlExStyle).ToInt64() & WsExLayered) != 0;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, [Out] char[] text, int maxCount);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("user32.dll")]
    private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool attach);

    [DllImport("user32.dll")]
    private static extern IntPtr GetFocus();

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll")]
    private static extern bool PeekMessage(out MSG msg, IntPtr hWnd, uint min, uint max, uint remove);

    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG
    {
        public IntPtr hwnd;
        public uint message;
        public IntPtr wParam;
        public IntPtr lParam;
        public uint time;
        public int ptX;
        public int ptY;
    }

    private static HashSet<IntPtr> VisibleTopLevelWindows(uint processId)
    {
        var result = new HashSet<IntPtr>();
        EnumWindows((hwnd, lparam) =>
        {
            _ = GetWindowThreadProcessId(hwnd, out var owner);
            if (owner == processId && IsWindowVisible(hwnd)) result.Add(hwnd);
            return true;
        }, IntPtr.Zero);
        return result;
    }

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    // Dialogs and the onboarding window are larger than transient tooltips.
    private static bool IsDialogSized(IntPtr hwnd)
    {
        if (!GetWindowRect(hwnd, out var rect))
        {
            return false;
        }
        return rect.Right - rect.Left > 200 && rect.Bottom - rect.Top > 100;
    }

    private static string GetWindowTextOf(IntPtr hwnd)
    {
        var buffer = new char[256];
        var length = GetWindowText(hwnd, buffer, buffer.Length);
        return new string(buffer, 0, Math.Max(0, length));
    }
}
