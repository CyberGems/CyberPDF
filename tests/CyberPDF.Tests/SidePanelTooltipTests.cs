using System.Reflection;
using System.Runtime.ExceptionServices;
using CyberPDF.Common.I18n;
using CyberPDF.Common.Settings;
using CyberPDF.Core.Rendering;
using CyberPDF.UI;
using CyberPDF.UI.Controls;
using CyberPDF.UI.Theming;
using Xunit;

namespace CyberPDF.Tests;

public sealed class SidePanelTooltipTests
{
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

    private static T Field<T>(object instance, string name)
        => (T)instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(instance)!;

    [Fact]
    public void SidePanelHandleTooltipOnlyShowsWhenThePanelIsCollapsed()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"cyberpdf-sidebar-tooltip-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var pdfPath = PdfWriter.Write(Path.Combine(tempDir, "sample.pdf"), 1);
            RunOnSta(() =>
            {
                var previousLanguage = Strings.Current;
                var previousTheme = Theme.CurrentTheme;
                try
                {
                    Strings.Current = Languages.English;
                    Theme.Apply(AppTheme.Default, AccentTints.Cyan);
                    var store = new SettingsStore(tempDir);
                    using var engine = new PdfEngine(8 * 1024 * 1024);
                    using var window = new MainWindow(engine, store.Load(), store)
                    {
                        StartPosition = FormStartPosition.Manual,
                        Location = new Point(-4000, -4000),
                        Size = new Size(1000, 700),
                    };
                    window.SuppressPersistenceOnClose();
                    window.Show();
                    window.OpenDocument(pdfPath);
                    Application.DoEvents();
                    var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
                    while (!window.HasDocument && DateTime.UtcNow < deadline)
                    {
                        Application.DoEvents();
                        Thread.Sleep(25);
                    }
                    Assert.True(window.HasDocument);

                    var handle = Field<SidePanelHandle>(window, "_sidePanelHandle");
                    var tip = Field<ThemedToolTip>(window, "_toolTip");
                    var toggle = typeof(MainWindow).GetMethod("ToggleSidePanel", BindingFlags.Instance | BindingFlags.NonPublic)!;

                    window.ShowSidePanel(0);
                    Application.DoEvents();
                    Assert.True(handle.Visible);
                    Assert.True(handle.IsPanelOpen);
                    Assert.Equal(Strings.Get("ToggleSidePanel"), handle.AccessibleName);
                    tip.ShowNow(handle);
                    Application.DoEvents();
                    Assert.False(tip.IsVisibleForTest);

                    toggle.Invoke(window, null);
                    Application.DoEvents();
                    Assert.False(handle.IsPanelOpen);
                    Assert.Equal("Show pages and bookmarks", handle.AccessibleName);
                    tip.ShowNow(handle);
                    Application.DoEvents();
                    Assert.True(tip.IsVisibleForTest);
                    Assert.Equal("Show pages and bookmarks", tip.CurrentTextForTest);
                    var firstWidth = tip.WindowWidthForTest;
                    tip.Dismiss();
                    tip.ShowNow(handle);
                    Application.DoEvents();
                    Assert.Equal(firstWidth, tip.WindowWidthForTest);

                    Strings.Current = Languages.Spanish;
                    Assert.Equal("Mostrar páginas y marcadores", Strings.Get("ShowSidePanelTooltip"));

                    toggle.Invoke(window, null);
                    Application.DoEvents();
                    Assert.True(handle.IsPanelOpen);
                    Assert.False(tip.IsVisibleForTest);
                }
                finally
                {
                    Strings.Current = previousLanguage;
                    Theme.Apply(previousTheme);
                }
            });
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }
}
