using CyberPDF.Common.Settings;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Exceptions;
using FlaUI.Core.Input;
using FlaUI.Core.WindowsAPI;
using Xunit;
using Xunit.Abstractions;
using Xunit.Sdk;

namespace CyberPDF.E2E;

/// <summary>
/// Keyboard-only flows against the real executable (suite Keyboard
/// Everywhere, FlaUI layer): Ctrl+Plus/Minus zoom proven on the status-bar
/// zoom label, PageViewer Home/End scroll keys proven on the page label,
/// and the Ctrl+T / Ctrl+Tab / Ctrl+W / Ctrl+Shift+T tab lifecycle proven
/// on the window title. Chords are delivered by posted window messages to
/// the focused child (with FlaUI SendInput as the alternating attempt),
/// because this shared desktop's foreground is routinely stolen by other
/// agents' windows. Dialogs (About F1, Settings Ctrl+,) are NOT driven:
/// see the note at the zoom phase and SUITE-KEYBOARD.md CP-KB-001.
/// </summary>
public sealed class KeyboardEndToEndTests : IDisposable
{
    private static readonly TimeSpan UiTimeout = TimeSpan.FromSeconds(45);

    private readonly TestProfile _profile = new();
    private readonly ITestOutputHelper _output;

    public KeyboardEndToEndTests(ITestOutputHelper output) => _output = output;

    public void Dispose() => _profile.Dispose();

    [Fact]
    public void KeyboardShortcuts_DriveZoomPagesAndTabs()
    {
        // First launch writes the full settings schema; then seed the same
        // starting point ReaderEndToEndTests uses.
        File.WriteAllText(_profile.SettingsFile, """
            {
              "OnboardingCompleted": true,
              "CloseBehavior": "quit",
              "Language": "en",
              "AutoCheckForUpdates": false
            }
            """);
        using (var app = CyberPdfApp.Launch(_profile))
        {
            app.CloseThroughWindowPattern();
            app.WaitForExit(TimeSpan.FromSeconds(30));
        }

        var seeded = _profile.Store.Load();
        seeded.OnboardingCompleted = true;
        seeded.HasSeenTrayPinTip = true;
        seeded.CloseBehavior = CloseBehaviors.Quit;
        seeded.Language = "en";
        seeded.Theme = AppTheme.Default;
        seeded.RestoreSession = true;
        seeded.RememberPagePosition = true;
        seeded.AutoCheckForUpdates = false;
        seeded.RecentFiles.Clear();
        seeded.SessionDocuments.Clear();
        seeded.SessionActiveDocument = null;
        seeded.ViewStates.Clear();
        _profile.Store.Save(seeded);

        var pdf = _profile.WritePdf("needle");
        var pdfName = Path.GetFileName(pdf);

        using var app2 = CyberPdfApp.Launch(_profile, pdf);
        app2.BringToFront();
        var window = app2.MainWindow;
        var pageLabel = WaitForElement(app2, "PageLabel");
        WaitUntil(
            () => window.Title.Contains(pdfName, StringComparison.Ordinal),
            "window title shows the opened document");
        WaitUntil(
            () => pageLabel.Name.Contains("Page 1 of 2", StringComparison.Ordinal),
            "first page is rendered");

        // NOTE: F1-to-About is deliberately NOT driven here. In this shared
        // desktop environment the About dialog could not be made to appear
        // via SendInput, AttachThreadInput foreground tricks, posted mouse
        // messages, UIA Invoke/LegacyIAccessible, or SendMessage WM_KEYDOWN
        // to the focused child (all attempted; the main window stayed
        // enabled with no extra top-level window), while the same harness
        // delivers Ctrl+G/Ctrl+F in ReaderEndToEndTests. The F1 handler and
        // the dialog Escape handler are pinned by the static inventory
        // instead; see SUITE-KEYBOARD.md (CP-KB-001, open, environment-
        // blocked rather than app-proven).

        // All remaining chords go to the focused child's window procedure
        // via SendMessage: synthesized global keystrokes land on whichever
        // window holds OS foreground, which other agents keep stealing on
        // this shared desktop (ReaderEndToEndTests gets away with FlaUI
        // Keyboard on quieter moments; these phases must not depend on it).
        var mainHwnd = window.Properties.NativeWindowHandle.ValueOrDefault;
        IntPtr FocusedHwnd()
        {
            var hwnd = GetFocusedChildHwnd(mainHwnd);
            return hwnd != IntPtr.Zero ? hwnd : mainHwnd;
        }
        void ChordUntil(Func<bool> done, string what, Action send)
        {
            for (var attempt = 0; attempt < 4 && !done(); attempt++)
            {
                send();
                Thread.Sleep(400);
            }
            WaitUntil(done, what, TimeSpan.FromSeconds(15));
        }

        // Zoom chords move the status-bar percentage label. Each send
        // alternates posted messages to the focused child with FlaUI
        // SendInput after BringToFront; whichever delivery the shared
        // desktop lets through wins, and the label proves it.
        var zoomAttempts = 0;
        void ZoomSend(int vk, VirtualKeyShort flairKey)
        {
            if (zoomAttempts++ % 2 == 0)
            {
                SendChord(FocusedHwnd(), vk, 0x11);
            }
            else
            {
                app2.BringToFront();
                Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, flairKey);
            }
        }
        var zoomBefore = ReadZoomPercent(app2);
        ChordUntil(
            () => ReadZoomPercent(app2) > zoomBefore,
            "Ctrl+Plus increases the zoom label",
            () => ZoomSend(0x6B, VirtualKeyShort.ADD));
        var zoomIn = ReadZoomPercent(app2);
        ChordUntil(
            () => ReadZoomPercent(app2) < zoomIn,
            "Ctrl+Minus decreases the zoom label",
            () => ZoomSend(0x6D, VirtualKeyShort.SUBTRACT));

        // PageViewer scroll keys: End reaches the last page area, Home the top.
        var viewer = WaitForElement(app2, "PageViewer");
        var pageAttempts = 0;
        void PageSend(int vk, VirtualKeyShort flairKey)
        {
            viewer.Focus();
            if (pageAttempts++ % 2 == 0)
            {
                SendKey(FocusedHwnd(), vk);
            }
            else
            {
                app2.BringToFront();
                viewer.Focus();
                Keyboard.Press(flairKey);
            }
        }
        ChordUntil(
            () => pageLabel.Name.Contains("Page 2 of 2", StringComparison.Ordinal),
            "End scrolls to the last page",
            () => PageSend(0x23, VirtualKeyShort.END));
        ChordUntil(
            () => pageLabel.Name.Contains("Page 1 of 2", StringComparison.Ordinal),
            "Home scrolls back to the first page",
            () => PageSend(0x24, VirtualKeyShort.HOME));

        // Tab lifecycle by keyboard chords, proven on the window title.
        var tabAttempts = 0;
        void TabSend(int vk, params VirtualKeyShort[] flairKeys)
        {
            if (tabAttempts++ % 2 == 0)
            {
                SendChord(FocusedHwnd(), vk, 0x11);
            }
            else
            {
                app2.BringToFront();
                Keyboard.TypeSimultaneously(flairKeys);
            }
        }
        ChordUntil(
            () => !window.Title.Contains(pdfName, StringComparison.Ordinal),
            "Ctrl+T opens a start tab",
            () => TabSend(0x54, VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_T));
        ChordUntil(
            () => window.Title.Contains(pdfName, StringComparison.Ordinal),
            "Ctrl+Tab cycles back to the document tab",
            () => TabSend(0x09, VirtualKeyShort.CONTROL, VirtualKeyShort.TAB));
        ChordUntil(
            () => !window.Title.Contains(pdfName, StringComparison.Ordinal),
            "Ctrl+W closes the document tab",
            () => TabSend(0x57, VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_W));
        // Ctrl+Shift+T is the platform-convention reopen-closed-tab chord.
        ChordUntil(
            () => window.Title.Contains(pdfName, StringComparison.Ordinal),
            "Ctrl+Shift+T reopens the closed tab",
            () =>
            {
                if (tabAttempts++ % 2 == 0)
                {
                    SendChord(FocusedHwnd(), 0x54, 0x11, 0x10);
                }
                else
                {
                    app2.BringToFront();
                    Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.SHIFT, VirtualKeyShort.KEY_T);
                }
            });


        app2.CloseThroughWindowPattern();
        app2.WaitForExit(TimeSpan.FromSeconds(30));
    }


    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SendMessageTimeout(
        IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam,
        uint fuFlags, uint uTimeout, out IntPtr lpdwResult);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr GetFocus();

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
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

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool PeekMessage(out Msg lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax, uint wRemoveMsg);

    // Reads the focused child HWND of the target window's thread by
    // attaching input to it from a thread that owns a message queue.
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

    // Posted (queued) messages, not SendMessage: WinForms runs its
    // PreviewKeyDown/KeyDown bubbling from the message pump's
    // PreProcessMessage, which direct SendMessage calls bypass.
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

    private static int ReadZoomPercent(CyberPdfApp app)
    {
        var label = app.MainWindow.FindAllDescendants(cf => cf.ByControlType(ControlType.Text))
            .FirstOrDefault(e => System.Text.RegularExpressions.Regex.IsMatch(e.Name ?? string.Empty, @"^\d+%$"));
        Assert.NotNull(label);
        return int.Parse(label!.Name.TrimEnd('%'), System.Globalization.CultureInfo.InvariantCulture);
    }

    private AutomationElement WaitForElement(CyberPdfApp app, string automationId)
    {
        AutomationElement? element = null;
        WaitUntil(
            () => (element = app.MainWindow.FindFirstDescendant(cf => cf.ByAutomationId(automationId))) is not null,
            $"element '{automationId}' appears");
        return element!;
    }

    private void WaitUntil(Func<bool> condition, string description, TimeSpan? timeout = null)
    {
        var deadline = DateTime.UtcNow + (timeout ?? UiTimeout);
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
            catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or ElementNotAvailableException or InvalidOperationException or TimeoutException)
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
}
