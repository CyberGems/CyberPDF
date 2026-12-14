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
            Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_G);
            Keyboard.Type("2");
            Keyboard.Press(VirtualKeyShort.RETURN);
            WaitUntil(
                () => pageLabel.Name.Contains("Page 2 of 2", StringComparison.Ordinal),
                "Ctrl+G moves to page 2");

            // Keyboard: search pill, type a term that only exists on page 2.
            Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_F);
            Keyboard.Type("needle");
            var searchResults = WaitForElement(app, "SearchResults");
            WaitUntil(() => searchResults.Name == "1 of 1", "search reports one match");
            Keyboard.Press(VirtualKeyShort.RETURN);
            Keyboard.Press(VirtualKeyShort.ESCAPE);

            // Match navigation keeps context above the hit, so the page at the
            // viewport top can be page 1 again. Select all acts on that page;
            // pin page 2 first so the selection has a known target.
            Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_G);
            Keyboard.Type("2");
            Keyboard.Press(VirtualKeyShort.RETURN);
            WaitUntil(
                () => pageLabel.Name.Contains("Page 2 of 2", StringComparison.Ordinal),
                "page 2 is current before selecting");

            // Mouse: right-click the page, choose Select all from the themed menu.
            var viewer = WaitForElement(app, "PageViewer");
            viewer.RightClick();
            WaitForMenuItem(app, "Select all").Click();

            var copyButton = WaitForElement(app, "CopyButton");
            WaitUntil(() => copyButton.IsEnabled, "Select all enables Copy");

            // The selection is real text: copy it and read the clipboard back.
            // The context menu took the foreground, so the window is raised
            // again before the shortcut is sent.
            ClipboardSta.SetText("__cyberpdf_e2e__");
            app.BringToFront();
            viewer.Focus();
            Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_C);
            var copied = string.Empty;
            var copyDeadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
            while (DateTime.UtcNow < copyDeadline)
            {
                copied = ClipboardSta.GetText();
                if (copied.Contains("needle", StringComparison.Ordinal))
                {
                    break;
                }
                Thread.Sleep(100);
            }
            Assert.Contains("needle", copied, StringComparison.Ordinal);

            // Keyboard: theme cycle is persisted immediately.
            app.BringToFront();
            Keyboard.TypeSimultaneously(VirtualKeyShort.ALT, VirtualKeyShort.KEY_T);
            WaitUntil(
                () => _profile.Store.Load().Theme == AppTheme.Gray,
                "theme change is written to settings");

            // Close through the window's own close button, letting the app
            // persist the session on the real user-closing path.
            var closeButton = window.FindFirstDescendant(cf => cf.ByName("Close window"));
            Assert.NotNull(closeButton);
            closeButton!.Click();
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

    private AutomationElement WaitForElement(CyberPdfApp app, string automationId)
    {
        AutomationElement? element = null;
        WaitUntil(
            () => (element = app.MainWindow.FindFirstDescendant(cf => cf.ByAutomationId(automationId))) is not null,
            $"element '{automationId}' appears");
        return element!;
    }

    private AutomationElement WaitForMenuItem(CyberPdfApp app, string name)
    {
        AutomationElement? item = null;
        WaitUntil(
            () =>
            {
                foreach (var window in app.TopLevelWindows())
                {
                    item = window.FindFirstDescendant(
                        cf => cf.ByName(name).And(cf.ByControlType(ControlType.MenuItem)));
                    if (item is not null)
                    {
                        return true;
                    }
                }
                item = app.Desktop.FindFirstDescendant(
                    cf => cf.ByName(name).And(cf.ByControlType(ControlType.MenuItem)));
                return item is not null;
            },
            $"menu item '{name}' appears");
        return item!;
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
            catch (Exception ex) when (ex is COMException or ElementNotAvailableException or InvalidOperationException or TimeoutException)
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

    private static bool SamePath(string left, string right)
        => string.Equals(Path.GetFullPath(left), Path.GetFullPath(right), StringComparison.OrdinalIgnoreCase);
}
