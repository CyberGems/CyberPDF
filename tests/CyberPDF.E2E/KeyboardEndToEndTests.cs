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
/// Keyboard-only flows against the real executable (suite Keyboard
/// Everywhere, FlaUI layer): Ctrl+Plus/Minus zoom proven on the status-bar
/// zoom label, PageViewer Home/End scroll keys proven on the page label,
/// the reader shortcuts Ctrl+G/Ctrl+F/Ctrl+C/Alt+T proven on page jump,
/// search, clipboard and persisted theme, and the Ctrl+T / Ctrl+Tab / Ctrl+W /
/// Ctrl+Shift+T tab lifecycle proven on the window title, plus the About (F1)
/// and Settings (Ctrl+,) dialogs opened and closed with Escape. Chords are
/// delivered by posted window messages to the focused child (with FlaUI
/// SendInput as the alternating attempt), because this shared desktop's
/// foreground is routinely stolen by other agents' windows. The dialogs are
/// located by native HWND because this host's UIA top-level tree does not
/// expose them (CP-KB-001).
/// </summary>
public sealed class KeyboardEndToEndTests : IDisposable
{
    private static readonly TimeSpan UiTimeout = TimeSpan.FromSeconds(45);
    private static readonly TimeSpan RetryWindow = TimeSpan.FromSeconds(1.5);

    private readonly TestProfile _profile = new();
    private readonly ITestOutputHelper _output;

    public KeyboardEndToEndTests(ITestOutputHelper output) => _output = output;

    public void Dispose() => _profile.Dispose();

    [Fact]
    public void KeyboardShortcuts_DriveZoomPagesAndTabs()
    {
        var pdf = SeedProfile();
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

        // Posted key messages to the focused child avoid depending on the OS
        // foreground, which other agents keep stealing on this shared desktop.
        var mainHwnd = window.Properties.NativeWindowHandle.ValueOrDefault;
        IntPtr FocusedHwnd() => SharedDesktop.FocusedHwnd(mainHwnd);

        // Dialogs: F1 opens About and Ctrl+, opens Settings. Both are real
        // windows, but this host's UIA top-level enumeration does not expose
        // them (CP-KB-001 probe, 2026-12-17: the native window exists, is
        // visible, and UIA reaches it by handle), so they are located by HWND
        // and driven with posted key messages like the other chords.
        var processId = (uint)window.Properties.ProcessId.ValueOrDefault;
        HashSet<IntPtr> VisibleWindows() => SharedDesktop.VisibleTopLevelWindows(processId);

        // The Settings dialog has no window caption, so a new visible HWND is
        // what identifies a dialog; each caller then asserts something about it.
        IntPtr WaitForNewWindow(HashSet<IntPtr> known, string what)
        {
            var found = IntPtr.Zero;
            WaitUntil(() =>
            {
                found = VisibleWindows().FirstOrDefault(h => !known.Contains(h));
                return found != IntPtr.Zero;
            }, what);
            return found;
        }

        var knownWindows = VisibleWindows();
        SharedDesktop.PostKey(FocusedHwnd(), 0x70); // F1
        var aboutHwnd = WaitForNewWindow(knownWindows, "the About dialog appears after F1");
        Assert.Contains("About", SharedDesktop.GetWindowTextOf(aboutHwnd), StringComparison.OrdinalIgnoreCase);
        SharedDesktop.PostKey(aboutHwnd, 0x1B); // Escape
        WaitUntil(() => !VisibleWindows().Contains(aboutHwnd), "the About dialog closes on Escape");

        // Let the main window finish re-enabling after the modal about closes,
        // then retry the chord if the first posted message lands too early.
        Thread.Sleep(800);
        knownWindows = VisibleWindows();
        IntPtr settingsHwnd = IntPtr.Zero;
        for (var attempt = 0; attempt < 5 && settingsHwnd == IntPtr.Zero; attempt++)
        {
            // Posted messages do not carry the Ctrl state into ProcessCmdKey
            // (the trace showed a bare Oemcomma), so alternate with real input.
            if (attempt % 2 == 0)
            {
                SharedDesktop.PostChord(FocusedHwnd(), 0xBC, 0x11); // Ctrl+,
            }
            else
            {
                app2.BringToFront();
                Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, (VirtualKeyShort)0xBC);
            }
            Thread.Sleep(700);
            settingsHwnd = VisibleWindows().FirstOrDefault(h => !knownWindows.Contains(h));
        }
        Assert.NotEqual(IntPtr.Zero, settingsHwnd);
        var settingsElement = app2.Desktop.Automation.FromHandle(settingsHwnd);
        Assert.NotNull(settingsElement.FindFirstDescendant(cf => cf.ByAutomationId("SettingsSearchField")));
        SharedDesktop.PostKey(settingsHwnd, 0x1B); // Escape
        WaitUntil(() => !VisibleWindows().Contains(settingsHwnd), "the Settings dialog closes on Escape");

        // Zoom chords move the status-bar percentage label. Each send
        // alternates posted messages to the focused child with FlaUI
        // SendInput after BringToFront; whichever delivery the shared
        // desktop lets through wins, and the label proves it.
        var zoomAttempts = 0;
        void ZoomSend(int vk, VirtualKeyShort flairKey)
        {
            if (zoomAttempts++ % 2 == 0)
            {
                SharedDesktop.PostChord(FocusedHwnd(), vk, 0x11);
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

        // Right-clicking ZoomLabel opens the inline custom zoom editor; entering
        // "135%" and pressing Enter commits 135% and closes the editor.
        var zoomLabel = WaitForElement(app2, "ZoomLabel");
        var zoomLabelHwnd = zoomLabel.Properties.NativeWindowHandle.ValueOrDefault;
        var zoomEditAttempts = 0;
        RepeatUntil(
            () =>
            {
                var real = zoomEditAttempts++ % 2 != 0;
                if (!real && zoomLabelHwnd != IntPtr.Zero)
                {
                    SharedDesktop.PostRightClick(zoomLabelHwnd);
                }
                else
                {
                    app2.BringToFront();
                    Mouse.RightClick(zoomLabel.GetClickablePoint());
                }
                if (!SharedDesktop.WaitFor(() => SharedDesktop.IsShown(app2, "ZoomEditField"), TimeSpan.FromMilliseconds(700)))
                {
                    return;
                }
                var field = app2.MainWindow.FindFirstDescendant(cf => cf.ByAutomationId("ZoomEditField"));
                var value = field?.Patterns.Value.PatternOrDefault;
                if (value is null)
                {
                    return;
                }
                value.SetValue("135%");
                var editHwnd = field!.Properties.NativeWindowHandle.ValueOrDefault;
                if (!real && editHwnd != IntPtr.Zero)
                {
                    SharedDesktop.PostKey(editHwnd, 0x0D);
                }
                else
                {
                    app2.BringToFront();
                    Keyboard.Press(VirtualKeyShort.RETURN);
                }
            },
            () => ReadZoomPercent(app2) == 135 && !SharedDesktop.IsShown(app2, "ZoomEditField"),
            "ZoomEditField commits 135%");

        // PageViewer scroll keys: End reaches the last page area, Home the top.
        var viewer = WaitForElement(app2, "PageViewer");
        var pageAttempts = 0;
        void PageSend(int vk, VirtualKeyShort flairKey)
        {
            viewer.Focus();
            if (pageAttempts++ % 2 == 0)
            {
                SharedDesktop.PostKey(FocusedHwnd(), vk);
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
                SharedDesktop.PostChord(FocusedHwnd(), vk, 0x11);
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
                    SharedDesktop.PostChord(FocusedHwnd(), 0x54, 0x11, 0x10);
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

    [Fact]
    public void ReadingShortcuts_DrivePageJumpSearchCopyAndTheme()
    {
        var pdf = SeedProfile();
        var pdfName = Path.GetFileName(pdf);

        using var app = CyberPdfApp.Launch(_profile, pdf);
        app.BringToFront();
        var window = app.MainWindow;
        var pageLabel = WaitForElement(app, "PageLabel");
        var viewer = WaitForElement(app, "PageViewer");
        WaitUntil(
            () => window.Title.Contains(pdfName, StringComparison.Ordinal),
            "window title shows the opened document");
        WaitUntil(
            () => pageLabel.Name.Contains("Page 1 of 2", StringComparison.Ordinal),
            "first page is rendered");

        var mainHwnd = window.Properties.NativeWindowHandle.ValueOrDefault;
        IntPtr FocusedHwnd() => SharedDesktop.FocusedHwnd(mainHwnd);
        var readingAttempts = 0;
        bool UseRealInput() => readingAttempts++ % 2 != 0;

        // Ctrl+G opens the page jump field, then the value is committed with
        // Enter. Posted and real input alternate on each attempt.
        RepeatUntil(
            () =>
            {
                var real = UseRealInput();
                if (!real)
                {
                    SharedDesktop.PostChord(FocusedHwnd(), 0x47, 0x11);
                }
                else
                {
                    app.BringToFront();
                    Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_G);
                }
                if (!SharedDesktop.WaitFor(() => SharedDesktop.IsShown(app, "PageJumpField"), TimeSpan.FromMilliseconds(700)))
                {
                    return;
                }
                var field = app.MainWindow.FindFirstDescendant(cf => cf.ByAutomationId("PageJumpField"));
                var value = field?.Patterns.Value.PatternOrDefault;
                if (value is null)
                {
                    return;
                }
                value.SetValue("2");
                if (!real)
                {
                    SharedDesktop.PostKey(FocusedHwnd(), 0x0D);
                }
                else
                {
                    app.BringToFront();
                    Keyboard.Press(VirtualKeyShort.RETURN);
                }
            },
            () => pageLabel.Name.Contains("Page 2 of 2", StringComparison.Ordinal),
            "Ctrl+G moves to page 2");

        // Ctrl+F opens the search pill; the query runs on the focused field.
        RepeatUntil(
            () =>
            {
                var real = UseRealInput();
                if (!real)
                {
                    SharedDesktop.PostChord(FocusedHwnd(), 0x46, 0x11);
                }
                else
                {
                    app.BringToFront();
                    Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_F);
                }
            },
            () => SharedDesktop.IsShown(app, "SearchField"),
            "Ctrl+F opens the search field");

        var searchField = WaitForElement(app, "SearchField");
        var searchValue = searchField.Patterns.Value.PatternOrDefault;
        Assert.NotNull(searchValue);
        searchValue!.SetValue("needle");
        WaitUntil(
            () => SharedDesktop.IsElementNamed(app, "SearchResults", "1 of 1"),
            "search reports one match");

        var searchHwnd = searchField.Properties.NativeWindowHandle.ValueOrDefault;
        Assert.NotEqual(IntPtr.Zero, searchHwnd);
        RepeatUntil(
            () =>
            {
                var real = UseRealInput();
                if (!real)
                {
                    SharedDesktop.PostKey(searchHwnd, 0x1B);
                }
                else
                {
                    app.BringToFront();
                    searchField.Focus();
                    Keyboard.Press(VirtualKeyShort.ESCAPE);
                }
            },
            () => !SharedDesktop.IsShown(app, "SearchField"),
            "Escape closes the search field");

        WaitUntil(
            () => pageLabel.Name.Contains("Page 2 of 2", StringComparison.Ordinal),
            "page 2 stays current after closing search");

        var copyButton = WaitForElement(app, "CopyButton");
        RepeatUntil(
            () =>
            {
                var real = UseRealInput();
                if (!real)
                {
                    SharedDesktop.PostChord(FocusedHwnd(), 0x41, 0x11);
                }
                else
                {
                    app.BringToFront();
                    viewer.Focus();
                    Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_A);
                }
            },
            () => copyButton.IsEnabled,
            "Ctrl+A selects the page text");

        ClipboardSta.SetTextWhenAvailable("__cyberpdf_e2e__", UiTimeout);
        RepeatUntil(
            () =>
            {
                var real = UseRealInput();
                if (!real)
                {
                    SharedDesktop.PostChord(FocusedHwnd(), 0x43, 0x11);
                }
                else
                {
                    app.BringToFront();
                    viewer.Focus();
                    Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_C);
                }
            },
            () => ClipboardSta.GetText().Contains("needle", StringComparison.Ordinal),
            "Ctrl+C copies the selected page text");

        RepeatUntil(
            () =>
            {
                var real = UseRealInput();
                if (!real)
                {
                    SharedDesktop.PostChord(FocusedHwnd(), 0x54, 0x12);
                }
                else
                {
                    app.BringToFront();
                    Keyboard.TypeSimultaneously(VirtualKeyShort.ALT, VirtualKeyShort.KEY_T);
                }
            },
            () => _profile.Store.Load().Theme == AppTheme.Gray,
            "Alt+T cycles the theme to Gray");
        Assert.Equal(AppTheme.Gray, _profile.Store.Load().Theme);

        app.CloseThroughWindowPattern();
        app.WaitForExit(TimeSpan.FromSeconds(30));
    }

    private string SeedProfile()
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
        return _profile.WritePdf("needle");
    }

    private void ChordUntil(Func<bool> done, string what, Action send)
    {
        for (var attempt = 0; attempt < 4 && !done(); attempt++)
        {
            send();
            Thread.Sleep(400);
        }
        WaitUntil(done, what, TimeSpan.FromSeconds(15));
    }

    private void RepeatUntil(Action action, Func<bool> condition, string description, int attempts = 6)
    {
        for (var attempt = 0; attempt < attempts; attempt++)
        {
            action();
            if (SharedDesktop.WaitFor(condition, RetryWindow))
            {
                return;
            }
        }

        WaitUntil(condition, description, TimeSpan.FromSeconds(10));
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
}
