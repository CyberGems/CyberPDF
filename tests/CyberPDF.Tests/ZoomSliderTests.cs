using System.Reflection;
using System.Runtime.ExceptionServices;
using CyberPDF.Common.Settings;
using CyberPDF.Core.Rendering;
using CyberPDF.UI;
using CyberPDF.UI.Controls;
using CyberPDF.UI.Theming;
using Xunit;

namespace CyberPDF.Tests;

public sealed class ZoomSliderTests
{
    private static readonly AppTheme[] AllThemes = [AppTheme.Default, AppTheme.Gray, AppTheme.Light];
    private static readonly bool[] EnabledStates = [true, false];

    [Fact]
    public void ScaleMappingRoundTripsAndCentersDefaultZoom()
    {
        Assert.Equal(0f, ZoomSlider.ZoomToNormalized(ZoomSlider.MinZoom), precision: 4);
        Assert.Equal(0.5f, ZoomSlider.ZoomToNormalized(ZoomSlider.DefaultZoom), precision: 4);
        Assert.Equal(1f, ZoomSlider.ZoomToNormalized(ZoomSlider.MaxZoom), precision: 4);

        Assert.Equal(ZoomSlider.MinZoom, ZoomSlider.NormalizedToZoom(-0.25f));
        Assert.Equal(ZoomSlider.MaxZoom, ZoomSlider.NormalizedToZoom(1.25f));

        foreach (var zoom in new[] { 0.10f, 0.25f, 0.50f, 0.75f, 1.00f, 1.50f, 2.00f, 4.00f, 8.00f })
        {
            var t = ZoomSlider.ZoomToNormalized(zoom);
            var roundTripped = ZoomSlider.NormalizedToZoom(t);
            Assert.InRange(Math.Abs(roundTripped - zoom), 0f, 0.02f);
        }

        // Magnetic center detent snaps positions close to 0.5 to exact 100%.
        Assert.Equal(1.00f, ZoomSlider.NormalizedToZoom(0.515f, snapToDefault: true));
        Assert.Equal(1.00f, ZoomSlider.NormalizedToZoom(0.485f, snapToDefault: true));
        Assert.NotEqual(1.00f, ZoomSlider.NormalizedToZoom(0.60f, snapToDefault: true));
    }

    [Fact]
    public void KeyboardAndResetActionsCommitExpectedZoomValues()
    {
        RunOnStaThread(() =>
        {
            using var slider = new ZoomSlider { Size = new Size(120, 28) };
            float? committed = null;
            slider.ZoomCommitted += (_, z) => committed = z;

            slider.SetZoom(1.0f);
            Assert.Equal(1.0f, slider.Zoom);
            Assert.Null(committed);

            slider.ApplyKeyForTest(Keys.Right);
            Assert.True(committed > 1.0f);

            var afterRight = slider.Zoom;
            slider.ApplyKeyForTest(Keys.Left);
            Assert.True(committed < afterRight);

            slider.ApplyKeyForTest(Keys.PageUp);
            Assert.True(slider.Zoom > 1.1f);

            slider.ApplyKeyForTest(Keys.PageDown);
            Assert.InRange(slider.Zoom, 0.90f, 1.10f);

            slider.ApplyKeyForTest(Keys.Home);
            Assert.Equal(ZoomSlider.MinZoom, slider.Zoom);

            slider.ApplyKeyForTest(Keys.End);
            Assert.Equal(ZoomSlider.MaxZoom, slider.Zoom);

            slider.ResetToDefaultForTest();
            Assert.Equal(ZoomSlider.DefaultZoom, slider.Zoom);
        });
    }

    [Fact]
    public void ZoomSliderRendersAcrossAllThemesEnabledAndDisabled()
    {
        RunOnStaThread(() =>
        {
            var prevTheme = Theme.CurrentTheme;
            try
            {
                using var slider = new ZoomSlider { Size = new Size(116, 28) };
                foreach (var theme in AllThemes)
                {
                    Theme.Apply(theme, AccentTints.Cyan);
                    slider.BackColor = Theme.Surface;

                    foreach (var enabled in EnabledStates)
                    {
                        slider.Enabled = enabled;
                        slider.SetZoom(enabled ? 1.5f : 1.0f);
                        using var bmp = new Bitmap(slider.Width, slider.Height);
                        slider.DrawToBitmap(bmp, slider.ClientRectangle);
                        Assert.True(bmp.Width > 0 && bmp.Height > 0);
                    }
                }
            }
            finally
            {
                Theme.Apply(prevTheme);
            }
        });
    }

    [Fact]
    public void MainWindowHostsZoomClusterInStatusBarNotToolbar()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"cyberpdf-zoom-cluster-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            RunOnStaThread(() =>
            {
                var store = new SettingsStore(dir);
                using var engine = new PdfEngine(8 * 1024 * 1024);
                using var window = new MainWindow(engine, store.Load(), store);

                var statusBar = GetField<Control>(window, "_statusBar");
                var toolbar = GetField<Control>(window, "_toolbar");
                var zoomCluster = GetField<Control>(window, "_zoomCluster");
                var zoomSlider = GetField<ZoomSlider>(window, "_zoomSlider");
                var zoomOut = GetField<Control>(window, "_zoomOutButton");
                var zoomIn = GetField<Control>(window, "_zoomInButton");
                var zoomLabel = GetField<Label>(window, "_zoomLabel");

                Assert.Same(statusBar, zoomCluster.Parent);
                Assert.Same(zoomCluster, zoomOut.Parent);
                Assert.Same(zoomCluster, zoomSlider.Parent);
                Assert.Same(zoomCluster, zoomIn.Parent);
                Assert.Same(zoomCluster, zoomLabel.Parent);
                Assert.False(toolbar.Contains(zoomOut));
                Assert.False(toolbar.Contains(zoomIn));
                Assert.False(zoomSlider.Enabled);
            });
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { }
        }
    }

    private static T GetField<T>(object target, string name) where T : class
        => (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(target)!;

    private static void RunOnStaThread(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error is not null)
        {
            ExceptionDispatchInfo.Capture(error).Throw();
        }
    }
}
