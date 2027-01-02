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

public sealed class SidePanelToggleTests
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

    private static void Toggle(MainWindow window)
    {
        typeof(MainWindow)
            .GetMethod("ToggleSidePanel", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(window, null);
        Application.DoEvents();
    }

    [Fact]
    public void TogglingTheSidePanelKeepsThePageAnchorAndReusesCachedThumbnails()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"cyberpdf-panel-toggle-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var pdfPath = PdfWriter.Write(Path.Combine(tempDir, "long.pdf"), pages: 8);
            RunOnSta(() =>
            {
                var previousLanguage = Strings.Current;
                var previousTheme = Theme.CurrentTheme;
                try
                {
                    Strings.Current = Languages.English;
                    Theme.Apply(AppTheme.Default, AccentTints.Cyan);
                    var store = new SettingsStore(tempDir);
                    var settings = store.Load();
                    settings.SidePanelOpen = false;
                    using var engine = new PdfEngine(16 * 1024 * 1024);
                    using var window = new MainWindow(engine, settings, store)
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

                    var viewer = Field<PageViewer>(window, "_viewer");
                    var panel = Field<SidePanel>(window, "_sidePanel");
                    Assert.False(panel.Visible);

                    viewer.ScrollToPage(3);
                    viewer.ScrollTo(viewer.ScrollY + 140);
                    Application.DoEvents();
                    var pageBefore = viewer.FirstVisiblePage;
                    var heightBefore = viewer.LayoutSlots[pageBefore].Height;
                    var fractionBefore = (viewer.ScrollY - viewer.LayoutSlots[pageBefore].Top) / (double)heightBefore;

                    Toggle(window);
                    Assert.True(panel.Visible);
                    Assert.Equal(pageBefore, viewer.FirstVisiblePage);
                    var heightOpen = viewer.LayoutSlots[viewer.FirstVisiblePage].Height;
                    var fractionOpen = (viewer.ScrollY - viewer.LayoutSlots[viewer.FirstVisiblePage].Top) / (double)heightOpen;
                    Assert.InRange(Math.Abs(fractionOpen - fractionBefore), 0, 0.02);

                    deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
                    while (panel.ThumbnailCount == 0 && DateTime.UtcNow < deadline)
                    {
                        Application.DoEvents();
                        Thread.Sleep(25);
                    }
                    Assert.True(panel.ThumbnailCount > 0);
                    var thumbnailsBeforeClose = panel.ThumbnailCount;
                    panel.ScrollValue = 36;

                    Toggle(window);
                    Assert.False(panel.Visible);
                    Assert.Equal(pageBefore, viewer.FirstVisiblePage);
                    var heightClosed = viewer.LayoutSlots[viewer.FirstVisiblePage].Height;
                    var fractionClosed = (viewer.ScrollY - viewer.LayoutSlots[viewer.FirstVisiblePage].Top) / (double)heightClosed;
                    Assert.InRange(Math.Abs(fractionClosed - fractionBefore), 0, 0.02);

                    Toggle(window);
                    Assert.True(panel.Visible);
                    Assert.Equal(36, panel.ScrollValue);
                    Assert.True(panel.ThumbnailCount >= thumbnailsBeforeClose);
                    Toggle(window);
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

    [Fact]
    public void TogglingTheSidePanelWhenUserZoomedDoesNotRebuildTheLayout()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"cyberpdf-panel-zoom-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var pdfPath = PdfWriter.Write(Path.Combine(tempDir, "zoomed.pdf"), pages: 4);
            RunOnSta(() =>
            {
                var previousLanguage = Strings.Current;
                var previousTheme = Theme.CurrentTheme;
                try
                {
                    Strings.Current = Languages.English;
                    Theme.Apply(AppTheme.Default, AccentTints.Cyan);
                    var store = new SettingsStore(tempDir);
                    var settings = store.Load();
                    settings.SidePanelOpen = false;
                    using var engine = new PdfEngine(16 * 1024 * 1024);
                    using var window = new MainWindow(engine, settings, store)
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

                    var viewer = Field<PageViewer>(window, "_viewer");
                    typeof(MainWindow)
                        .GetMethod("ApplyZoom", BindingFlags.Instance | BindingFlags.NonPublic)!
                        .Invoke(window, [1.5f, true, false]);
                    Application.DoEvents();
                    viewer.ScrollToPage(2);
                    viewer.ScrollTo(viewer.ScrollY + 90);
                    Application.DoEvents();
                    var pageBefore = viewer.FirstVisiblePage;
                    var slotBefore = viewer.LayoutSlots[pageBefore];
                    var layoutBefore = viewer.LayoutSlots;
                    var fractionBefore = (viewer.ScrollY - slotBefore.Top) / (double)slotBefore.Height;

                    Toggle(window);
                    Assert.Same(layoutBefore, viewer.LayoutSlots);
                    Assert.Equal(pageBefore, viewer.FirstVisiblePage);
                    var fractionAfter = (viewer.ScrollY - viewer.LayoutSlots[pageBefore].Top)
                        / (double)viewer.LayoutSlots[pageBefore].Height;
                    Assert.InRange(Math.Abs(fractionAfter - fractionBefore), 0, 0.001);

                    Toggle(window);
                    Assert.Same(layoutBefore, viewer.LayoutSlots);
                    Toggle(window);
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
