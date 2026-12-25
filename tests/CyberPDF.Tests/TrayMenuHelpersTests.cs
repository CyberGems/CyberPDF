using CyberPDF.Common.Shell;
using Xunit;

namespace CyberPDF.Tests;

/// <summary>
/// Pure checks for the tray flyout helpers. No window is created: the point of
/// these tests is the arithmetic and the click guard, not UI automation.
/// </summary>
public sealed class TrayMenuHelpersTests
{
    [Fact]
    public void Position_InsideWorkingArea_UsesCursor()
    {
        var (left, top) = TrayMenuPosition.Clamp(500, 400, 260, 320, 0, 0, 1920, 1040);
        Assert.Equal((500, 400), (left, top));
    }

    [Fact]
    public void Position_NearTaskbar_ClampsToWorkingArea()
    {
        var (left, top) = TrayMenuPosition.Clamp(1900, 1030, 260, 320, 0, 0, 1920, 1040);
        Assert.Equal((1660, 720), (left, top));
    }

    [Fact]
    public void Position_AboveOrLeftOfOrigin_ClampsToLowerBounds()
    {
        var (left, top) = TrayMenuPosition.Clamp(-20, -10, 260, 320, 100, 80, 1920, 1040);
        Assert.Equal((100, 80), (left, top));
    }

    [Fact]
    public void Position_OversizedMenu_StaysAtWorkingAreaOrigin()
    {
        var (left, top) = TrayMenuPosition.Clamp(500, 400, 1000, 900, 0, 0, 800, 600);
        Assert.Equal((0, 0), (left, top));

        var (oddLeft, oddTop) = TrayMenuPosition.Clamp(10, 10, 801, 601, 0, 0, 800, 600);
        Assert.Equal((0, 0), (oddLeft, oddTop));
    }

    [Fact]
    public void Position_DegenerateBounds_AreReturnedUnchanged()
    {
        Assert.Equal((3, 4), TrayMenuPosition.Clamp(3, 4, 260, 320, 10, 10, 10, 10));
        Assert.Equal((3, 4), TrayMenuPosition.Clamp(3, 4, 0, 320, 0, 0, 1920, 1040));
    }

    [Fact]
    public void SectionLabel_TrimsAndUppercases()
    {
        Assert.Equal("RECENT DOCUMENTS", TrayMenuText.SectionLabel("  recent documents "));
        Assert.Equal("DOCUMENTOS RECIENTES", TrayMenuText.SectionLabel("documentos recientes"));
        Assert.Equal(string.Empty, TrayMenuText.SectionLabel(null));
    }

    [Fact]
    public void TrayMenuMetrics_LeavesRoomForCommandLabels()
    {
        Assert.Equal(
            TrayMenuMetrics.CardWidth - TrayMenuMetrics.CardPadding * 2,
            TrayMenuMetrics.RowWidth);
        Assert.True(TrayMenuMetrics.CommandTextWidth(false) > 190);
        Assert.True(TrayMenuMetrics.CommandTextWidth(true) > 180);
        Assert.True(TrayMenuMetrics.FlyoutGap <= 4);
    }

    [Theory]
    [InlineData(@"C:\Docs\report.pdf", "report.pdf")]
    [InlineData("/home/user/notes.pdf", "notes.pdf")]
    [InlineData("  D:\\Archive\\Q3 summary.pdf  ", "Q3 summary.pdf")]
    [InlineData("standalone.pdf", "standalone.pdf")]
    public void RecentFileName_ReturnsOnlyFileName(string path, string expected)
    {
        Assert.Equal(expected, TrayMenuText.RecentFileName(path));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void RecentFileName_BlankPathIsEmpty(string? path)
    {
        Assert.Equal(string.Empty, TrayMenuText.RecentFileName(path));
    }

    [Theory]
    [InlineData("CyberPDF v0.3.1", "CyberPDF", "v0.3.1")]
    [InlineData("CyberPDF", "CyberPDF", "")]
    [InlineData("  CyberPDF v1.2  ", "CyberPDF", "v1.2")]
    [InlineData("", "", "")]
    public void SplitVersionHeader_SplitsOnlyTrailingVersion(string input, string name, string version)
    {
        var result = TrayMenuText.SplitVersionHeader(input);
        Assert.Equal((name, version), result);
    }

    [Fact]
    public void ClickGuard_BlocksRapidRepeatsAndRecoversAfterInterval()
    {
        var guard = new TrayClickGuard(350);
        Assert.True(guard.Allow(1000));
        Assert.False(guard.Allow(1200));
        Assert.False(guard.Allow(1349));
        Assert.True(guard.Allow(1350));
    }

    [Fact]
    public void ClickGuard_StampSuppressesReopenThenResetClearsIt()
    {
        var guard = new TrayClickGuard(350);
        guard.Stamp(5000);
        Assert.False(guard.Allow(5200));
        Assert.True(guard.Allow(5350));

        guard.Stamp(6000);
        guard.Reset();
        Assert.True(guard.Allow(6100));
    }

    [Fact]
    public void ClickGuard_ZeroIntervalAlwaysAllowsAndWrapIsSafe()
    {
        var zero = new TrayClickGuard(0);
        Assert.True(zero.Allow(10));
        Assert.True(zero.Allow(10));

        var guard = new TrayClickGuard(350);
        Assert.True(guard.Allow(long.MaxValue - 10));
        Assert.True(guard.Allow(-100)); // TickCount64 wrap: not a rapid repeat.
    }

    [Fact]
    public void PlaceFlyout_RightSideCardOpensLeftAndBottomAligns()
    {
        var (left, top, opensLeft) = TrayMenuPosition.PlaceFlyout(
            cardLeft: 1620,
            cardTop: 620,
            cardWidth: 268,
            cardHeight: 380,
            flyoutWidth: 246,
            flyoutHeight: 310,
            gap: 6,
            workLeft: 0,
            workTop: 0,
            workRight: 1920,
            workBottom: 1032);

        Assert.True(opensLeft);
        Assert.Equal(1620 - 6 - 246, left);
        Assert.Equal(620 + 380 - 310, top);
    }

    [Fact]
    public void PlaceFlyout_LeftSideCardOpensRightAndClampsNearTopTaskbar()
    {
        var (left, top, opensLeft) = TrayMenuPosition.PlaceFlyout(
            cardLeft: 120,
            cardTop: 48,
            cardWidth: 268,
            cardHeight: 360,
            flyoutWidth: 264,
            flyoutHeight: 420,
            gap: 6,
            workLeft: 0,
            workTop: 40,
            workRight: 1920,
            workBottom: 1080);

        Assert.False(opensLeft);
        Assert.Equal(120 + 268 + 6, left);
        Assert.Equal(48, top);
    }

    [Theory]
    [InlineData("CyberClock: desktop clock, alarms & timers", "Desktop clock, alarms & timers")]
    [InlineData("CyberNotes: notas rápidas siempre a mano", "Notas rápidas siempre a mano")]
    [InlineData("CyberWall: Bildschirm-Hintergründe", "Bildschirm-Hintergründe")]
    [InlineData("just a description", "Just a description")]
    [InlineData("", "")]
    public void SuiteDescription_StripsAppPrefixAndCapitalizes(string input, string expected)
    {
        Assert.Equal(expected, TrayMenuText.SuiteDescription(input));
    }
}
