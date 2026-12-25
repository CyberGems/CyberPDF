using System.Drawing;
using System.Windows.Forms;
using CyberPDF.Common.Settings;
using CyberPDF.UI;
using CyberPDF.UI.Controls;
using CyberPDF.UI.Theming;
using Xunit;

namespace CyberPDF.Tests;

public sealed class WindowRestoreAndAboutTests
{
    [Theory]
    [InlineData(FormWindowState.Maximized, false, FormWindowState.Maximized)]
    [InlineData(FormWindowState.Maximized, true, FormWindowState.Maximized)]
    [InlineData(FormWindowState.Normal, true, FormWindowState.Maximized)]
    [InlineData(FormWindowState.Minimized, true, FormWindowState.Maximized)]
    [InlineData(FormWindowState.Normal, false, FormWindowState.Normal)]
    [InlineData(FormWindowState.Minimized, false, FormWindowState.Normal)]
    public void ResolveRestoreWindowStatePreservesMaximizedState(
        FormWindowState trackedBeforeMinimize,
        bool placementRestoreToMaximized,
        FormWindowState expected)
    {
        var actual = MainWindow.ResolveRestoreWindowState(trackedBeforeMinimize, placementRestoreToMaximized);
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void AboutDialogCollapsesSuiteSectionWhenDisabled()
    {
        var prevTheme = Theme.CurrentTheme;
        var prevTint = Theme.CurrentTint;
        try
        {
            Theme.Apply(AppTheme.Default, AccentTints.Cyan);
            using var withSuite = new AboutDialog(autoCheckUpdates: false, showSuiteRecommendations: true);
            using var withoutSuite = new AboutDialog(autoCheckUpdates: false, showSuiteRecommendations: false);

            Assert.True(
                withoutSuite.ClientSize.Height < withSuite.ClientSize.Height,
                $"Expected height without suite ({withoutSuite.ClientSize.Height}) < with suite ({withSuite.ClientSize.Height}).");
        }
        finally
        {
            Theme.Apply(prevTheme, prevTint);
        }
    }

    [Theory]
    [InlineData(AppTheme.Default)]
    [InlineData(AppTheme.Gray)]
    [InlineData(AppTheme.Light)]
    public void AboutDialogRendersCleanlyInAllThemes(AppTheme theme)
    {
        var prevTheme = Theme.CurrentTheme;
        var prevTint = Theme.CurrentTint;
        try
        {
            Theme.Apply(theme, AccentTints.Cyan);
            using var dialog = new AboutDialog(autoCheckUpdates: false, showSuiteRecommendations: true);
            Assert.True(dialog.ClientSize.Width > 300);
            Assert.True(dialog.ClientSize.Height > 300);

            using var bmp = new Bitmap(dialog.ClientSize.Width, dialog.ClientSize.Height);
            dialog.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));

            var centerPixel = bmp.GetPixel(bmp.Width / 2, bmp.Height / 2);
            Assert.Equal(255, centerPixel.A);
        }
        finally
        {
            Theme.Apply(prevTheme, prevTint);
        }
    }
}
