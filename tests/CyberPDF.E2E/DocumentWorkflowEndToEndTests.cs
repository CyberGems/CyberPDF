using System.Globalization;
using System.Runtime.InteropServices;
using CyberPDF.Core.Documents;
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
/// Document workflows against the real executable: Save As, Extract pages and
/// Merge PDFs, driven through the real toolbar, shortcuts and native file
/// dialogs, then verified by reopening the written files with PDFium.
/// </summary>
public sealed class DocumentWorkflowEndToEndTests : IDisposable
{
    private static readonly TimeSpan UiTimeout = TimeSpan.FromSeconds(45);

    private readonly TestProfile _profile = new();
    private readonly ITestOutputHelper _output;

    public DocumentWorkflowEndToEndTests(ITestOutputHelper output) => _output = output;

    public void Dispose() => _profile.Dispose();

    [Fact]
    public void SaveExtractAndMerge_WriteRealPdfsThroughTheUi()
    {
        File.WriteAllText(_profile.SettingsFile, """
            {
              "OnboardingCompleted": true,
              "HasSeenTrayPinTip": true,
              "CloseBehavior": "quit",
              "Language": "en",
              "AutoCheckForUpdates": false,
              "RestoreSession": false
            }
            """);

        var first = _profile.WriteNamedPdf("first.pdf", "first-page-one", "first-page-two");
        var second = _profile.WriteNamedPdf("second.pdf", "second-page-one", "second-page-two");
        var savedCopy = Path.Combine(_profile.Root, "saved-copy.pdf");
        var extracted = Path.Combine(_profile.Root, "extracted.pdf");
        var merged = Path.Combine(_profile.Root, "merged.pdf");

        using var app = CyberPdfApp.LaunchWithDocuments(_profile, first, second);
        app.BringToFront();
        var window = app.MainWindow;
        var pageLabel = WaitForElement(app, "PageLabel");
        WaitUntil(
            () => window.Title.Contains("second.pdf", StringComparison.OrdinalIgnoreCase),
            "second document is active");
        WaitUntil(
            () => pageLabel.Name.Contains("Page 1 of 2", StringComparison.Ordinal),
            "second PDF renders");

        var processId = (uint)window.Properties.ProcessId.ValueOrDefault;
        var mainHwnd = window.Properties.NativeWindowHandle.ValueOrDefault;
        HashSet<IntPtr> VisibleWindows() => SharedDesktop.VisibleTopLevelWindows(processId);

        // Save a copy with Ctrl+S through the real native SaveFileDialog.
        var known = VisibleWindows();
        SendChordUntilTitle(app, processId, mainHwnd, 0x53, known, "Save PDF copy", "Ctrl+S opens Save As");
        CompleteSaveFileDialog(app, processId, mainHwnd, "Save PDF copy", savedCopy);
        WaitUntil(
            () => File.Exists(savedCopy) && new FileInfo(savedCopy).Length > 0,
            "saved copy is written");
        Assert.Equal(2, PageCount(savedCopy));

        // Extract the current page with Ctrl+E, accepting the default range.
        known = VisibleWindows();
        var extractHwnd = SendChordUntilTitle(app, processId, mainHwnd, 0x45, known, "Extract pages", "Ctrl+E opens Extract pages");
        var extractDialog = app.Desktop.Automation.FromHandle(extractHwnd);
        var extractButton = WaitForButton(extractDialog, "Extract...", "the Extract button appears");
        WaitUntil(() => extractButton.IsEnabled, "the Extract button is enabled");
        SharedDesktop.PerformDefaultAction(extractButton, "Extract...");
        WaitUntil(() => !VisibleWindows().Contains(extractHwnd), "the Extract pages dialog closes");
        CompleteSaveFileDialog(app, processId, mainHwnd, "Save extracted PDF", extracted);
        WaitUntil(
            () => File.Exists(extracted) && new FileInfo(extracted).Length > 0,
            "extracted PDF is written");
        WaitUntil(
            () => window.Title.Contains("extracted.pdf", StringComparison.OrdinalIgnoreCase),
            "the extracted PDF opens in a new tab");
        Assert.Equal(1, PageCount(extracted));

        // Merge the open tabs from the toolbar button. Maximize first so the
        // toolbar does not collapse the Merge button into its overflow menu.
        SharedDesktop.MaximizeWindow(mainHwnd);
        Thread.Sleep(500);
        known = VisibleWindows();
        var mergeButton = WaitForButton(window, "Merge PDFs...", "the Merge PDFs toolbar button appears");
        WaitUntil(() => mergeButton.IsEnabled, "the Merge PDFs toolbar button is enabled");
        var mergeHwnd = IntPtr.Zero;
        for (var attempt = 0; attempt < 6 && mergeHwnd == IntPtr.Zero; attempt++)
        {
            mergeButton = WaitForButton(window, "Merge PDFs...", "the Merge PDFs toolbar button appears");
            var nativeHandle = mergeButton.Properties.NativeWindowHandle.ValueOrDefault;
            if (nativeHandle != IntPtr.Zero)
            {
                if (attempt % 2 == 0)
                {
                    SharedDesktop.PostKey(nativeHandle, 0x20);
                }
                else
                {
                    SharedDesktop.PostLeftClick(nativeHandle);
                }
            }
            var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(3);
            while (DateTime.UtcNow < deadline && mergeHwnd == IntPtr.Zero)
            {
                Thread.Sleep(100);
                mergeHwnd = FindNewWindow(processId, known);
            }
        }
        Assert.NotEqual(IntPtr.Zero, mergeHwnd);
        var mergeDialog = app.Desktop.Automation.FromHandle(mergeHwnd);
        var mergeSave = WaitForButton(mergeDialog, "Merge & Save...", "the Merge & Save button appears");
        WaitUntil(() => mergeSave.IsEnabled, "Merge & Save is enabled after open tabs are probed");
        SharedDesktop.PerformDefaultAction(mergeSave, "Merge & Save...");
        WaitUntil(() => !VisibleWindows().Contains(mergeHwnd), "the Merge PDFs dialog closes");
        CompleteSaveFileDialog(app, processId, mainHwnd, "Save merged PDF", merged);
        WaitUntil(
            () => File.Exists(merged) && new FileInfo(merged).Length > 0,
            "merged PDF is written");
        WaitUntil(
            () => window.Title.Contains("merged.pdf", StringComparison.OrdinalIgnoreCase),
            "the merged PDF opens in a new tab");
        Assert.Equal(5, PageCount(merged));

        app.CloseThroughWindowPattern();
        app.WaitForExit(TimeSpan.FromSeconds(30));
    }

    private IntPtr SendChordUntilTitle(
        CyberPdfApp app,
        uint processId,
        IntPtr mainHwnd,
        int virtualKey,
        HashSet<IntPtr> known,
        string expectedTitle,
        string description)
    {
        IntPtr found = IntPtr.Zero;
        for (var attempt = 0; attempt < 6 && found == IntPtr.Zero; attempt++)
        {
            if (attempt % 2 == 0)
            {
                SharedDesktop.PostChord(SharedDesktop.FocusedHwnd(mainHwnd), virtualKey, 0x11);
            }
            else
            {
                app.BringToFront();
                Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, (VirtualKeyShort)virtualKey);
            }
            var waitUntil = DateTime.UtcNow + TimeSpan.FromSeconds(3);
            while (DateTime.UtcNow < waitUntil && found == IntPtr.Zero)
            {
                Thread.Sleep(100);
                found = SharedDesktop.VisibleTopLevelWindows(processId)
                    .FirstOrDefault(h => !known.Contains(h)
                        && SharedDesktop.GetWindowTextOf(h).Contains(expectedTitle, StringComparison.OrdinalIgnoreCase));
            }
        }

        if (found == IntPtr.Zero)
        {
            _output.WriteLine(_profile.Describe());
            throw new XunitException($"{description} did not happen within the chord retries.");
        }
        return found;
    }

    private void CompleteSaveFileDialog(
        CyberPdfApp app,
        uint processId,
        IntPtr mainHwnd,
        string expectedTitle,
        string outputPath)
    {
        var hwnd = WaitForWindowWithTitle(processId, expectedTitle, $"the '{expectedTitle}' dialog appears and is enabled");
        var saveButton = WaitForSaveButton(app, hwnd, expectedTitle);

        // A native file dialog updates its own state from edit notifications.
        // Setting the UIA value alone does not always raise EN_CHANGE, so the
        // edit gets a harmless append/backspace and the dialog is confirmed
        // through Enter, IDOK or its Save button, whichever the host accepts.
        for (var attempt = 0; attempt < 5; attempt++)
        {
            if (!SharedDesktop.VisibleTopLevelWindows(processId).Contains(hwnd))
            {
                break;
            }
            var editHwnd = SetSaveFileName(app, hwnd, expectedTitle, outputPath);
            SharedDesktop.SignalEditChange(editHwnd);
            Thread.Sleep(150);
            if (attempt == 0)
            {
                SharedDesktop.PostKey(editHwnd, 0x0D);
            }
            else if (attempt == 1)
            {
                SharedDesktop.PostCommand(hwnd, 1);
            }
            else
            {
                saveButton = WaitForSaveButton(app, hwnd, expectedTitle);
                SharedDesktop.PerformDefaultAction(saveButton, $"Save in '{expectedTitle}'");
            }

            var waitUntil = DateTime.UtcNow + TimeSpan.FromSeconds(2.5);
            while (DateTime.UtcNow < waitUntil && SharedDesktop.VisibleTopLevelWindows(processId).Contains(hwnd))
            {
                var prompt = SharedDesktop.VisibleTopLevelWindows(processId)
                    .FirstOrDefault(h => h != hwnd && h != mainHwnd);
                if (prompt != IntPtr.Zero)
                {
                    _output.WriteLine($"Unexpected native prompt: '{SharedDesktop.GetWindowTextOf(prompt)}'");
                    SharedDesktop.PostCommand(prompt, 2);
                    Thread.Sleep(300);
                    break;
                }
                Thread.Sleep(100);
            }
            if (!SharedDesktop.VisibleTopLevelWindows(processId).Contains(hwnd))
            {
                break;
            }
        }

        WaitUntil(() => !SharedDesktop.VisibleTopLevelWindows(processId).Contains(hwnd), $"the '{expectedTitle}' dialog closes");
        WaitUntil(() => SharedDesktop.IsWindowEnabled(mainHwnd), "the main window is re-enabled after saving");
        WaitUntil(() => File.Exists(outputPath) && new FileInfo(outputPath).Length > 0, $"'{Path.GetFileName(outputPath)}' exists");
    }

    private AutomationElement WaitForSaveButton(CyberPdfApp app, IntPtr hwnd, string expectedTitle)
    {
        AutomationElement? saveButton = null;
        var dialog = app.Desktop.Automation.FromHandle(hwnd);
        WaitUntil(
            () =>
            {
                var buttons = dialog.FindAllDescendants(cf => cf.ByControlType(ControlType.Button));
                saveButton = buttons.FirstOrDefault(button =>
                        string.Equals((button.Name ?? string.Empty).Replace("&", string.Empty), "Guardar", StringComparison.OrdinalIgnoreCase)
                        || string.Equals((button.Name ?? string.Empty).Replace("&", string.Empty), "Save", StringComparison.OrdinalIgnoreCase))
                    ?? buttons.FirstOrDefault(button => button.AutomationId is "1" or "IDOK")
                    ?? buttons.FirstOrDefault(button =>
                        (button.Name ?? string.Empty).Contains("Guardar", StringComparison.OrdinalIgnoreCase)
                        || (button.Name ?? string.Empty).Contains("Save", StringComparison.OrdinalIgnoreCase));
                return saveButton is not null && saveButton.IsEnabled;
            },
            $"the '{expectedTitle}' Save button is available");
        return saveButton!;
    }

    private IntPtr SetSaveFileName(CyberPdfApp app, IntPtr hwnd, string expectedTitle, string outputPath)
    {
        for (var attempt = 0; attempt < 30; attempt++)
        {
            try
            {
                var dialog = app.Desktop.Automation.FromHandle(hwnd);
                var edit = dialog.FindFirstDescendant(cf => cf.ByAutomationId("1001"));
                if (edit is null)
                {
                    edit = dialog.FindAllDescendants(cf => cf.ByControlType(ControlType.Edit))
                        .FirstOrDefault(e => !e.Properties.IsOffscreen.ValueOrDefault && e.IsEnabled);
                }
                if (edit is not null
                    && edit.IsEnabled
                    && !edit.Properties.IsOffscreen.ValueOrDefault
                    && edit.Patterns.Value.PatternOrDefault is { } value)
                {
                    value.SetValue(outputPath);
                    if (string.Equals(value.Value, outputPath, StringComparison.Ordinal))
                    {
                        return edit.Properties.NativeWindowHandle.ValueOrDefault;
                    }
                }
            }
            catch (Exception ex) when (ex is ElementNotEnabledException or COMException or InvalidOperationException or TimeoutException)
            {
                // The shell file dialog enables its child controls as the folder view loads.
            }
            Thread.Sleep(150);
        }

        _output.WriteLine(_profile.Describe());
        throw new XunitException($"Could not fill the file name in the '{expectedTitle}' dialog.");
    }

    private IntPtr WaitForWindowWithTitle(
        uint processId,
        string expectedTitle,
        string description)
    {
        var found = IntPtr.Zero;
        WaitUntil(
            () =>
            {
                found = SharedDesktop.VisibleTopLevelWindows(processId)
                    .FirstOrDefault(h => SharedDesktop.IsWindowEnabled(h)
                        && SharedDesktop.GetWindowTextOf(h).Contains(expectedTitle, StringComparison.OrdinalIgnoreCase));
                return found != IntPtr.Zero;
            },
            description);
        return found;
    }

    private static IntPtr FindNewWindow(uint processId, HashSet<IntPtr> known)
        => SharedDesktop.VisibleTopLevelWindows(processId)
            .FirstOrDefault(h => !known.Contains(h) && SharedDesktop.IsDialogSized(h));

    private IntPtr WaitForNewWindow(uint processId, HashSet<IntPtr> known, string description)
    {
        var found = IntPtr.Zero;
        WaitUntil(
            () =>
            {
                found = FindNewWindow(processId, known);
                return found != IntPtr.Zero;
            },
            description);
        return found;
    }

    private AutomationElement WaitForElement(CyberPdfApp app, string automationId)
    {
        AutomationElement? element = null;
        WaitUntil(
            () => (element = app.MainWindow.FindFirstDescendant(cf => cf.ByAutomationId(automationId))) is not null,
            $"element '{automationId}' appears");
        return element!;
    }

    private AutomationElement WaitForButton(AutomationElement root, string name, string description)
    {
        AutomationElement? element = null;
        WaitUntil(
            () =>
            {
                element = root.FindFirstDescendant(cf => cf.ByName(name).And(cf.ByControlType(ControlType.Button)))
                    ?? root.FindFirstDescendant(cf => cf.ByName(name));
                return element is not null && !element.Properties.IsOffscreen.ValueOrDefault;
            },
            description);
        return element!;
    }

    private static int PageCount(string path)
    {
        var opened = PdfDocument.Open(path);
        Assert.True(opened.Success, $"PDFium opens '{Path.GetFileName(path)}' (error: {opened.Error}).");
        using var document = opened.Document!;
        return document.PageCount;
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
            string.Create(CultureInfo.InvariantCulture, $"{description} did not happen within {limit.TotalSeconds:0}s.{detail}{Environment.NewLine}{_profile.Describe()}"));
    }
}
