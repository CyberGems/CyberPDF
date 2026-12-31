using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Windows.Forms;
using CyberPDF.Common.I18n;
using CyberPDF.Common.Settings;
using CyberPDF.Common.Shell;
using CyberPDF.Core.Rendering;
using CyberPDF.UI;
using Xunit;

namespace CyberPDF.Tests;

public sealed class TaskbarTitleFormatterTests
{
    [Theory]
    [InlineData(null, "CyberPDF")]
    [InlineData("", "CyberPDF")]
    [InlineData("   ", "CyberPDF")]
    public void Format_WithoutContext_ReturnsAppNameOnly(string? context, string expected)
    {
        Assert.Equal(expected, TaskbarTitleFormatter.Format(context));
        Assert.Equal(expected, TaskbarTitleFormatter.Format(context, unsaved: true));
    }

    [Theory]
    [InlineData("report.pdf", "CyberPDF · report.pdf")]
    [InlineData("  report.pdf  ", "CyberPDF · report.pdf")]
    [InlineData("New tab", "CyberPDF · New tab")]
    [InlineData("Nueva pestaña", "CyberPDF · Nueva pestaña")]
    public void Format_WithContext_UsesAppFirstAndMiddleDot(string context, string expected)
    {
        var formatted = TaskbarTitleFormatter.Format(context);

        Assert.Equal(expected, formatted);
        Assert.StartsWith("CyberPDF · ", formatted, StringComparison.Ordinal);
        Assert.DoesNotContain("—", formatted, StringComparison.Ordinal);
        Assert.DoesNotContain("*", formatted, StringComparison.Ordinal);
    }

    [Fact]
    public void Format_WithUnsavedContext_AppendsAsterisk()
    {
        Assert.Equal("CyberPDF · report.pdf*", TaskbarTitleFormatter.Format("report.pdf", unsaved: true));
        Assert.Equal("CyberPDF · Merged document*", TaskbarTitleFormatter.Format("Merged document", unsaved: true));
    }

    [Fact]
    public void MainWindow_InitialTaskbarTitle_UsesSuiteFormat()
    {
        var previousLanguage = Strings.Current;
        RunOnSta(() =>
        {
            Strings.Current = Languages.English;
            var tempDir = Path.Combine(Path.GetTempPath(), $"cyberpdf-title-test-{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempDir);
            try
            {
                var store = new SettingsStore(tempDir);
                using var engine = new PdfEngine(8 * 1024 * 1024);
                using var window = new MainWindow(engine, store.Load(), store);

                Assert.Equal("CyberPDF", window.Text);

                var showStartTab = typeof(MainWindow).GetMethod(
                    "OpenStartTab", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.NotNull(showStartTab);
                showStartTab.Invoke(window, null);
                Assert.Equal("CyberPDF · New tab", window.Text);

                Strings.Current = Languages.Spanish;
                var refresh = typeof(MainWindow).GetMethod(
                    "RefreshLocalization", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.NotNull(refresh);
                refresh.Invoke(window, null);
                Assert.Equal("CyberPDF · Nueva pestaña", window.Text);
            }
            finally
            {
                Strings.Current = previousLanguage;
                try { Directory.Delete(tempDir, recursive: true); } catch { }
            }
        });
    }

    private static void RunOnSta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null)
        {
            ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }
}
