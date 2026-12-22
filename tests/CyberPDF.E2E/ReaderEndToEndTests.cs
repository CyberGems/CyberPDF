using System.Runtime.InteropServices;
using CyberPDF.Common.Settings;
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
/// Desktop end-to-end flow against the real executable: real mouse and keyboard
/// events, an isolated profile, and assertions on the persisted settings rather
/// than only on the UI tree.
/// </summary>
public sealed class ReaderEndToEndTests : IDisposable
{
    private static readonly TimeSpan UiTimeout = TimeSpan.FromSeconds(45);
    private static readonly TimeSpan RetryWindow = TimeSpan.FromSeconds(1.5);

    private readonly TestProfile _profile = new();
    private readonly ITestOutputHelper _output;

    public ReaderEndToEndTests(ITestOutputHelper output) => _output = output;

    public void Dispose() => _profile.Dispose();

    [Fact]
    public void OpensDocument_HandlesRealInput_AndPersistsStateAcrossRestart()
    {
        // First launch: the app writes its full settings schema. The seed only
        // carries what is needed to start without onboarding or a close prompt.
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
        Assert.Contains("\"RenderCacheBudgetMb\"", File.ReadAllText(_profile.SettingsFile), StringComparison.Ordinal);

        // Seed real values through the app's own store, then relaunch.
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

        using (var app = CyberPdfApp.Launch(_profile, pdf))
        {
            app.BringToFront();
            var window = app.MainWindow;
            var pageLabel = WaitForElement(app, "PageLabel");
            WaitUntil(
                () => window.Title.Contains(Path.GetFileName(pdf), StringComparison.Ordinal),
                "window title shows the opened document");
            WaitUntil(
                () => pageLabel.Name.Contains("Page 1 of 2", StringComparison.Ordinal),
                "first page is rendered");

            // Keyboard: page jump field, type a page number, Enter.
            JumpToPage(app, pageLabel, "2", "Page 2 of 2", "Ctrl+G moves to page 2");

            // Keyboard: search pill, type a term that only exists on page 2.
            RepeatUntil(
                app,
                () =>
                {
                    Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_F);
                    if (!WaitFor(() => IsShown(app, "SearchField"), TimeSpan.FromMilliseconds(700)))
                    {
                        return;
                    }
                    Keyboard.Type("needle");
                },
                () => IsElementNamed(app, "SearchResults", "1 of 1"),
                "search reports one match");
            Keyboard.Press(VirtualKeyShort.RETURN);
            Keyboard.Press(VirtualKeyShort.ESCAPE);

            // Match navigation keeps context above the hit, so the page at the
            // viewport top can be page 1 again. Select all acts on that page;
            // pin page 2 first so the selection has a known target.
            JumpToPage(app, pageLabel, "2", "Page 2 of 2", "page 2 is current before selecting");

            // Right-click: post the mouse messages to the viewer's own window so
            // the context menu opens even when another process owns the shared
            // desktop foreground. Invoke Select all through its accessibility
            // action instead of a screen-coordinate click that could hit another
            // window.
            var viewer = WaitForElement(app, "PageViewer");
            OpenAndInvokeViewerMenuItem(app, viewer, "Select all");

            var copyButton = WaitForElement(app, "CopyButton");
            WaitUntil(() => copyButton.IsEnabled, "Select all enables Copy");

            // The selection is real text: copy it and read the clipboard back.
            // The context menu took the foreground, so the window is raised
            // again (with retries) before the shortcut is sent.
            SeedClipboard("__cyberpdf_e2e__");
            RepeatUntil(
                app,
                () =>
                {
                    viewer.Focus();
                    Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_C);
                },
                () => ClipboardSta.GetText().Contains("needle", StringComparison.Ordinal),
                "Ctrl+C copies the selected text");

            // Keyboard: theme cycle is persisted immediately.
            RepeatUntil(
                app,
                () => Keyboard.TypeSimultaneously(VirtualKeyShort.ALT, VirtualKeyShort.KEY_T),
                () => _profile.Store.Load().Theme == AppTheme.Gray,
                "theme change is written to settings");

            // Close through the window's own close button, letting the app
            // persist the session on the real user-closing path.
            var closeButton = window.FindFirstDescendant(cf => cf.ByName("Close window"));
            Assert.NotNull(closeButton);
            PerformDefaultAction(closeButton!, "Close window");
            app.WaitForExit(TimeSpan.FromSeconds(30));
        }

        var persisted = _profile.Store.Load();
        Assert.Equal(AppTheme.Gray, persisted.Theme);
        Assert.Contains(persisted.RecentFiles, path => SamePath(path, pdf));
        Assert.Contains(persisted.SessionDocuments, path => SamePath(path, pdf));
        Assert.True(persisted.ViewStates.TryGetValue(pdf, out var viewState), "view state for the document was saved");
        Assert.Equal(1, viewState.Page);

        // Restart: the stored session and page position come back.
        using (var app = CyberPdfApp.Launch(_profile))
        {
            var window = app.MainWindow;
            var pageLabel = WaitForElement(app, "PageLabel");
            WaitUntil(
                () => window.Title.Contains(Path.GetFileName(pdf), StringComparison.Ordinal),
                "session is restored on restart");
            WaitUntil(
                () => pageLabel.Name.Contains("Page 2 of 2", StringComparison.Ordinal),
                "saved page position is restored");
            app.CloseThroughWindowPattern();
            app.WaitForExit(TimeSpan.FromSeconds(30));
        }
    }

    private void JumpToPage(
        CyberPdfApp app,
        AutomationElement pageLabel,
        string pageNumber,
        string expectedLabel,
        string description)
    {
        RepeatUntil(
            app,
            () =>
            {
                Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_G);
                if (!WaitFor(() => IsShown(app, "PageJumpField"), TimeSpan.FromMilliseconds(700)))
                {
                    return;
                }
                Keyboard.Type(pageNumber);
                Keyboard.Press(VirtualKeyShort.RETURN);
            },
            () => pageLabel.Name.Contains(expectedLabel, StringComparison.Ordinal),
            description);
    }

    private static bool IsShown(CyberPdfApp app, string automationId)
    {
        var element = app.MainWindow.FindFirstDescendant(cf => cf.ByAutomationId(automationId));
        return element is not null && !element.Properties.IsOffscreen.ValueOrDefault;
    }

    private static bool IsElementNamed(CyberPdfApp app, string automationId, string name)
    {
        var element = app.MainWindow.FindFirstDescendant(cf => cf.ByAutomationId(automationId));
        return element is not null
            && !element.Properties.IsOffscreen.ValueOrDefault
            && element.Name == name;
    }

    private void OpenAndInvokeViewerMenuItem(CyberPdfApp app, AutomationElement viewer, string name)
    {
        AutomationElement? item = null;
        for (var attempt = 0; attempt < 10; attempt++)
        {
            PostViewerRightClick(viewer);
            if (WaitFor(() => (item = FindMenuItem(app, name)) is not null, RetryWindow))
            {
                PerformDefaultAction(item!, $"menu item '{name}'");
                return;
            }
        }

        _output.WriteLine(_profile.Describe());
        throw new XunitException(
            $"menu item '{name}' did not appear after repeated right-clicks.{Environment.NewLine}{_profile.Describe()}");
    }

    private static void PostViewerRightClick(AutomationElement viewer)
    {
        var hwnd = viewer.Properties.NativeWindowHandle.ValueOrDefault;
        Assert.NotEqual(IntPtr.Zero, hwnd);
        Assert.True(GetClientRect(hwnd, out var rect), "PageViewer client rect is available.");
        var x = Math.Max(1, rect.Right / 2);
        var y = Math.Max(1, rect.Bottom / 2);
        var lParam = (IntPtr)((y << 16) | (x & 0xFFFF));
        const uint WmMouseMove = 0x0200;
        const uint WmRButtonDown = 0x0204;
        const uint WmRButtonUp = 0x0205;
        Assert.True(PostMessage(hwnd, WmMouseMove, IntPtr.Zero, lParam), "PageViewer receives mouse move.");
        Assert.True(PostMessage(hwnd, WmRButtonDown, (IntPtr)0x0002, lParam), "PageViewer receives right-button down.");
        Thread.Sleep(30);
        Assert.True(PostMessage(hwnd, WmRButtonUp, IntPtr.Zero, lParam), "PageViewer receives right-button up.");
    }

    private static void SeedClipboard(string text)
    {
        var deadline = DateTime.UtcNow + UiTimeout;
        while (true)
        {
            try
            {
                ClipboardSta.SetText(text);
                return;
            }
            catch (Exception ex) when (ex is InvalidOperationException or ExternalException)
            {
                if (DateTime.UtcNow >= deadline)
                {
                    throw;
                }
                Thread.Sleep(150);
            }
        }
    }

    private static void PerformDefaultAction(AutomationElement element, string description)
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

    private AutomationElement WaitForElement(CyberPdfApp app, string automationId)
    {
        AutomationElement? element = null;
        WaitUntil(
            () => (element = app.MainWindow.FindFirstDescendant(cf => cf.ByAutomationId(automationId))) is not null,
            $"element '{automationId}' appears");
        return element!;
    }

    private static AutomationElement? FindMenuItem(CyberPdfApp app, string name)
    {
        foreach (var window in app.TopLevelWindows())
        {
            var item = window.FindFirstDescendant(
                cf => cf.ByName(name).And(cf.ByControlType(ControlType.MenuItem)));
            if (item is not null)
            {
                return item;
            }
        }
        return app.Desktop.FindFirstDescendant(
            cf => cf.ByName(name).And(cf.ByControlType(ControlType.MenuItem)));
    }

    private void RepeatUntil(
        CyberPdfApp app,
        Action action,
        Func<bool> condition,
        string description,
        int attempts = 6)
    {
        for (var attempt = 0; attempt < attempts; attempt++)
        {
            app.BringToFront();
            action();
            if (WaitFor(condition, RetryWindow))
            {
                return;
            }
        }

        WaitUntil(condition, description, TimeSpan.FromSeconds(10));
    }

    private static bool WaitFor(Func<bool> condition, TimeSpan timeout)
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

    private void WaitUntil(Func<bool> condition, string description, TimeSpan? timeout = null)
    {
        var limit = timeout ?? UiTimeout;
        var deadline = DateTime.UtcNow + limit;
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
            catch (Exception ex) when (IsTransient(ex))
            {
                lastError = ex;
            }
            Thread.Sleep(100);
        }

        var detail = lastError is null ? string.Empty : $" Last automation error: {lastError.Message}";
        _output.WriteLine(_profile.Describe());
        throw new XunitException(
            $"{description} did not happen within {limit.TotalSeconds:0}s.{detail}{Environment.NewLine}{_profile.Describe()}");
    }

    private static bool IsTransient(Exception ex)
        => ex is COMException or ElementNotAvailableException or InvalidOperationException or TimeoutException;

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);


    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetClientRect(IntPtr hWnd, out NativeRect rect);

    private static bool SamePath(string left, string right)
        => string.Equals(Path.GetFullPath(left), Path.GetFullPath(right), StringComparison.OrdinalIgnoreCase);
}
