using System.Diagnostics;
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
/// desktop UIA does not enumerate every top-level window, so SharedDesktop
/// locates dialogs by walking the process's visible HWNDs and the tests drive
/// them with posted key messages, the same approach KeyboardEndToEndTests uses.
/// </summary>
public sealed class OnboardingEndToEndTests : IDisposable
{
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
            Assert.Contains("CyberPDF", SharedDesktop.GetWindowTextOf(onboardingHwnd), StringComparison.OrdinalIgnoreCase);

            SendEscapeUntilClosed(processId, onboardingHwnd);
            WaitUntil(
                () => !SharedDesktop.VisibleTopLevelWindows(processId).Contains(onboardingHwnd),
                "onboarding closes on Escape");
            WaitUntil(
                () => !SharedDesktop.VisibleTopLevelWindows(processId, includeLayered: true).Any(h => SharedDesktop.IsLayered(h)),
                "onboarding backdrop closes");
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
        HashSet<IntPtr> SecondWindows() => SharedDesktop.VisibleTopLevelWindows(secondPid, includeLayered: true);
        Thread.Sleep(1200);
        var secondWindows = SecondWindows();
        Assert.DoesNotContain(secondWindows, h => SharedDesktop.IsLayered(h));
        Assert.DoesNotContain(secondWindows, h => h != secondMainHwnd && !SharedDesktop.IsLayered(h) && SharedDesktop.IsDialogSized(h));

        // Settings > General > Welcome guide opens onboarding after the modal
        // Settings dialog has closed instead of stacking two modals.
        var known = SecondWindows();
        IntPtr settingsHwnd = IntPtr.Zero;
        for (var attempt = 0; attempt < 6 && settingsHwnd == IntPtr.Zero; attempt++)
        {
            if (attempt % 2 == 0)
            {
                SharedDesktop.PostChord(SharedDesktop.FocusedHwnd(secondMainHwnd), 0xBC, 0x11); // Ctrl+,
            }
            else
            {
                second.BringToFront();
                Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, (VirtualKeyShort)0xBC);
            }
            Thread.Sleep(600);
            settingsHwnd = SecondWindows().FirstOrDefault(h => !known.Contains(h) && !SharedDesktop.IsLayered(h) && SharedDesktop.IsDialogSized(h));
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
        SharedDesktop.PerformDefaultAction(welcomeButton, "the Settings welcome guide button");

        WaitUntil(() => !SecondWindows().Contains(settingsHwnd), "Settings closes when replay is requested");
        var replayHwnd = WaitForOnboarding(secondPid, secondMainHwnd, "welcome guide replays from Settings");
        WaitForBackdrop(secondPid, secondMainHwnd, "replay backdrop appears");
        Thread.Sleep(400);
        Assert.Single(SecondWindows(), h => h != secondMainHwnd && !SharedDesktop.IsLayered(h) && SharedDesktop.IsDialogSized(h));
        Assert.Single(SecondWindows(), h => SharedDesktop.IsLayered(h) && SharedDesktop.GetOwner(h) == secondMainHwnd);
        Assert.True(_profile.Store.Load().OnboardingCompleted);

        SendEscapeUntilClosed(secondPid, replayHwnd);
        WaitUntil(() => !SecondWindows().Contains(replayHwnd), "replayed welcome guide closes on Escape");
        WaitUntil(
            () => !SecondWindows().Any(h => SharedDesktop.IsLayered(h))
                && !SecondWindows().Any(h => h != secondMainHwnd && !SharedDesktop.IsLayered(h) && SharedDesktop.IsDialogSized(h)),
            "replayed welcome guide backdrop closes");
        Assert.True(_profile.Store.Load().OnboardingCompleted);
    }

    // Escape goes to the focused child (normal WinForms key bubbling) and, if
    // that was not focused yet on this shared desktop, directly to the dialog.
    private static void SendEscapeUntilClosed(uint processId, IntPtr windowHwnd)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(15);
        var attempt = 0;
        while (SharedDesktop.VisibleTopLevelWindows(processId).Contains(windowHwnd) && DateTime.UtcNow < deadline)
        {
            if (attempt % 2 == 0)
            {
                SharedDesktop.PostKey(SharedDesktop.FocusedHwnd(windowHwnd), 0x1B);
            }
            else
            {
                SharedDesktop.PostKey(windowHwnd, 0x1B);
            }
            attempt++;
            Thread.Sleep(300);
        }
    }

    private IntPtr WaitForMainWindow(uint processId)
    {
        var found = IntPtr.Zero;
        WaitUntil(
            () => (found = SharedDesktop.VisibleTopLevelWindows(processId).FirstOrDefault(h => SharedDesktop.GetOwner(h) == IntPtr.Zero)) != IntPtr.Zero,
            "the main window appears");
        return found;
    }

    private IntPtr WaitForOnboarding(uint processId, IntPtr mainHwnd, string what)
    {
        var found = IntPtr.Zero;
        WaitUntil(
            () => (found = SharedDesktop.VisibleTopLevelWindows(processId).FirstOrDefault(
                h => h != mainHwnd
                    && SharedDesktop.GetOwner(h) == mainHwnd
                    && SharedDesktop.IsDialogSized(h))) != IntPtr.Zero,
            what);
        return found;
    }

    private IntPtr WaitForBackdrop(uint processId, IntPtr mainHwnd, string what)
    {
        var found = IntPtr.Zero;
        WaitUntil(
            () => (found = SharedDesktop.VisibleTopLevelWindows(processId, includeLayered: true).FirstOrDefault(
                h => SharedDesktop.GetOwner(h) == mainHwnd && SharedDesktop.IsLayered(h))) != IntPtr.Zero,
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
            catch (Exception ex) when (SharedDesktop.IsTransient(ex))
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
