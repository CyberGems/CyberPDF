using System.Drawing;
using System.Reflection;
using CyberPDF.Common.Settings;
using CyberPDF.UI.Controls;
using CyberPDF.UI.Theming;
using Xunit;

namespace CyberPDF.Tests;

public sealed class AppearanceIntensityTests
{
    [Fact]
    public void SliderHoldsPeekFromPointerDownUntilReleaseOrCancel()
    {
        using var slider = new AppearanceIntensitySlider { Size = new Size(300, 30), ScaleFactor = 1f };
        slider.Value = 50;
        var events = new List<string>();
        slider.PeekHoldStarted += (_, _) => events.Add("hold");
        slider.PeekHoldReleased += (_, _) => events.Add("release");
        slider.PeekHoldCanceled += (_, _) => events.Add("cancel");
        slider.ValueChanged += (_, _) => events.Add("change");
        slider.ValueCommitted += (_, _) => events.Add("commit");

        slider.SimulatePointerDownForTest(150);
        Assert.Equal(50, slider.Value);
        Assert.Equal(["hold"], events);

        slider.SimulatePointerUpForTest(225);
        Assert.Equal(75, slider.Value);
        Assert.Equal(["hold", "change", "release", "commit"], events);

        events.Clear();
        slider.Value = 50;
        slider.SimulatePointerDownForTest(75);
        Assert.Equal(25, slider.Value);
        slider.SimulatePointerCancelForTest();
        Assert.Equal(["hold", "change", "cancel", "commit"], events);
        Assert.False(slider.IsDragging);
    }

    [Fact]
    public void TintSwatchPreviewUsesTheCurrentIntensity()
    {
        var previousTheme = Theme.CurrentTheme;
        var previousTint = Theme.CurrentTint;
        var previousIntensity = Theme.CurrentIntensity;
        try
        {
            var settings = new AppSettings { Theme = AppTheme.Default, AccentTint = AccentTints.Cyan, ColorIntensity = 100 };
            using var swatch = new TintSwatch(AccentTints.Cyan) { Size = new Size(64, 64), BackColor = Theme.Surface };

            Theme.Apply(AppTheme.Default, settings.AccentTint, settings.ColorIntensity);
            var full = RenderCenterPixel(swatch);
            Theme.Apply(AppTheme.Default, settings.AccentTint, 0);
            var soft = RenderCenterPixel(swatch);

            Assert.Equal(Theme.AccentOf(AppTheme.Default, AccentTints.Cyan, 100).ToArgb(), full);
            Assert.Equal(Theme.AccentOf(AppTheme.Default, AccentTints.Cyan, 0).ToArgb(), soft);
            Assert.NotEqual(full, soft);
        }
        finally
        {
            Theme.Apply(previousTheme, previousTint, previousIntensity);
        }
    }

    private static int RenderCenterPixel(Control control)
    {
        using var bitmap = new Bitmap(control.Width, control.Height);
        using (var g = Graphics.FromImage(bitmap))
        {
            var onPaint = control.GetType().GetMethod("OnPaint", BindingFlags.Instance | BindingFlags.NonPublic)!;
            onPaint.Invoke(control, [new PaintEventArgs(g, new Rectangle(0, 0, control.Width, control.Height))]);
        }
        return bitmap.GetPixel(control.Width / 2, control.Height / 2).ToArgb();
    }
}
