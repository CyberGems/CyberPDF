using System.ComponentModel;
using System.Diagnostics;
using CyberPDF.Common.Settings;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Input;
using FlaUI.Core.WindowsAPI;
using FlaUI.UIA3;
using Application = FlaUI.Core.Application;

namespace CyberPDF.E2E;

/// <summary>
/// Owns one real CyberPDF process and the UI Automation session attached to it.
/// </summary>
internal sealed class CyberPdfApp : IDisposable
{
    private readonly Application _application;
    private readonly UIA3Automation _automation;

    private CyberPdfApp(Application application, UIA3Automation automation, Window mainWindow)
    {
        _application = application;
        _automation = automation;
        MainWindow = mainWindow;
    }

    public Window MainWindow { get; }

    public AutomationElement Desktop => _automation.GetDesktop();

    public static CyberPdfApp Launch(TestProfile profile, string? documentPath = null)
        => LaunchCore(profile, documentPath is null ? [] : [documentPath]);

    public static CyberPdfApp LaunchWithDocuments(TestProfile profile, params string[] documentPaths)
        => LaunchCore(profile, documentPaths);

    private static CyberPdfApp LaunchCore(TestProfile profile, IReadOnlyList<string> documentPaths)
    {
        KillLeftoverInstances();

        var executable = Path.Combine(AppContext.BaseDirectory, "CyberPDF.exe");
        if (!File.Exists(executable))
        {
            throw new InvalidOperationException($"CyberPDF.exe was not copied to the test output: {executable}");
        }

        var startInfo = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            WorkingDirectory = AppContext.BaseDirectory,
        };
        startInfo.Environment[AppPaths.UserDataDirEnvVar] = profile.Root;
        startInfo.ArgumentList.Add("--lang=en");
        foreach (var documentPath in documentPaths)
        {
            startInfo.ArgumentList.Add(documentPath);
        }

        var application = Application.Launch(startInfo);
        var automation = new UIA3Automation();
        try
        {
            var window = application.GetMainWindow(automation, TimeSpan.FromSeconds(60))
                ?? throw new InvalidOperationException("CyberPDF started but never showed a main window.");
            return new CyberPdfApp(application, automation, window);
        }
        catch
        {
            automation.Dispose();
            application.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Puts the window in front so real keyboard input reaches it. The app is
    /// the only CyberPDF process by construction, but Windows still needs the
    /// foreground transfer for synthesized keys.
    /// </summary>
    public void BringToFront()
    {
        MainWindow.SetForeground();
        MainWindow.Focus();
        Thread.Sleep(150);
    }

    public IEnumerable<Window> TopLevelWindows() => _application.GetAllTopLevelWindows(_automation);

    public void WaitForExit(TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (!_application.HasExited && DateTime.UtcNow < deadline)
        {
            Thread.Sleep(100);
        }

        if (!_application.HasExited)
        {
            throw new TimeoutException($"CyberPDF did not exit within {timeout.TotalSeconds:0}s.");
        }
    }

    /// <summary>Closes through the window pattern, used for setup/teardown launches.</summary>
    public void CloseThroughWindowPattern()
    {
        var windowPattern = MainWindow.Patterns.Window.PatternOrDefault;
        if (windowPattern is not null)
        {
            windowPattern.Close();
            return;
        }
        _application.Close();
    }

    public void Dispose()
    {
        try
        {
            if (!_application.HasExited)
            {
                // Graceful first; Close(true) kills the process if the window
                // refuses to go away within the FlaUI timeout.
                _application.Close(killIfCloseFails: true);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or TimeoutException)
        {
            // The process already died or cannot be signalled; nothing left to own.
        }
        _automation.Dispose();
        _application.Dispose();
    }

    // The app is single-instance per session, so a leftover process from an
    // earlier failed run would swallow this launch through the handoff. The
    // suite authorizes stopping CyberPDF for tests; nothing else is touched.
    private static void KillLeftoverInstances()
    {
        foreach (var process in Process.GetProcessesByName("CyberPDF"))
        {
            using (process)
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                    process.WaitForExit(5000);
                }
                catch (InvalidOperationException)
                {
                    // Exited between enumeration and kill.
                }
                catch (Win32Exception)
                {
                    // Access denied: the process belongs to another user.
                }
            }
        }
    }
}
