using CyberPDF.Common.Settings;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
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
                    if (!SharedDesktop.WaitFor(() => SharedDesktop.IsShown(app, "SearchField"), TimeSpan.FromMilliseconds(700)))
                    {
                        return;
                    }
                    Keyboard.Type("needle");
                },
                () => SharedDesktop.IsElementNamed(app, "SearchResults", "1 of 1"),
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
            ClipboardSta.SetTextWhenAvailable("__cyberpdf_e2e__", UiTimeout);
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
            SharedDesktop.PerformDefaultAction(closeButton!, "Close window");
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
                if (!SharedDesktop.WaitFor(() => SharedDesktop.IsShown(app, "PageJumpField"), TimeSpan.FromMilliseconds(700)))
                {
                    return;
                }
                Keyboard.Type(pageNumber);
                Keyboard.Press(VirtualKeyShort.RETURN);
            },
            () => pageLabel.Name.Contains(expectedLabel, StringComparison.Ordinal),
            description);
    }

    private void OpenAndInvokeViewerMenuItem(CyberPdfApp app, AutomationElement viewer, string name)
    {
        var hwnd = viewer.Properties.NativeWindowHandle.ValueOrDefault;
        Assert.NotEqual(IntPtr.Zero, hwnd);
        AutomationElement? item = null;
        for (var attempt = 0; attempt < 10; attempt++)
        {
            SharedDesktop.PostRightClick(hwnd);
            if (SharedDesktop.WaitFor(() => (item = FindMenuItem(app, name)) is not null, RetryWindow))
            {
                SharedDesktop.PerformDefaultAction(item!, $"menu item '{name}'");
                return;
            }
        }

        _output.WriteLine(_profile.Describe());
        throw new XunitException(
            $"menu item '{name}' did not appear after repeated right-clicks.{Environment.NewLine}{_profile.Describe()}");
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
            if (SharedDesktop.WaitFor(condition, RetryWindow))
            {
                return;
            }
        }

        WaitUntil(condition, description, TimeSpan.FromSeconds(10));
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
            catch (Exception ex) when (SharedDesktop.IsTransient(ex))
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

    private static bool SamePath(string left, string right)
        => string.Equals(Path.GetFullPath(left), Path.GetFullPath(right), StringComparison.OrdinalIgnoreCase);
}
