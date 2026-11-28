using CyberPDF.Common.Shell;
using Xunit;

namespace CyberPDF.Tests;

public sealed class TrayTooltipFormatterTests
{
    [Fact]
    public void Format_WithoutSegment_ReturnsAppNameOnly()
    {
        Assert.Equal("CyberPDF", TrayTooltipFormatter.Format(null));
        Assert.Equal("CyberPDF", TrayTooltipFormatter.Format(""));
        Assert.Equal("CyberPDF", TrayTooltipFormatter.Format("   "));
    }

    [Fact]
    public void Format_WithShortSegment_UsesMiddleDotSeparator()
    {
        Assert.Equal("CyberPDF · report.pdf", TrayTooltipFormatter.Format("  report.pdf  "));
    }

    [Fact]
    public void Format_WhenLong_CapsAt63CharsWithEllipsis()
    {
        var longName = new string('a', 80) + ".pdf";
        var formatted = TrayTooltipFormatter.Format(longName);

        Assert.Equal(TrayTooltipFormatter.MaxLength, formatted.Length);
        Assert.EndsWith("…", formatted, StringComparison.Ordinal);
        Assert.StartsWith("CyberPDF · ", formatted, StringComparison.Ordinal);
    }

    [Fact]
    public void Format_AtExactBoundary_KeepsWholeText()
    {
        // Suite parity with CyberWall: the cap is inclusive, and the ellipsis
        // counts towards it only when the text is actually longer.
        var segment = new string('b', TrayTooltipFormatter.MaxLength - "CyberPDF · ".Length);
        var formatted = TrayTooltipFormatter.Format(segment);

        Assert.Equal(TrayTooltipFormatter.MaxLength, formatted.Length);
        Assert.DoesNotContain("…", formatted, StringComparison.Ordinal);
        Assert.Equal($"CyberPDF · {segment}", formatted);
    }

    [Fact]
    public void Format_OnePastBoundary_TruncatesWithEllipsis()
    {
        var segment = new string('c', TrayTooltipFormatter.MaxLength - "CyberPDF · ".Length + 1);
        var formatted = TrayTooltipFormatter.Format(segment);

        Assert.Equal(TrayTooltipFormatter.MaxLength, formatted.Length);
        Assert.EndsWith("…", formatted, StringComparison.Ordinal);
        // 64 chars total: the ellipsis replaces the last two characters so the
        // result is exactly 63, just as CyberWall's formatter does.
        Assert.Equal($"CyberPDF · {segment[..^2]}…", formatted);
    }

    [Theory]
    [InlineData("  report.pdf  ", "CyberPDF · report.pdf")]
    [InlineData("\tPDF.pdf\n", "CyberPDF · PDF.pdf")]
    [InlineData("   ", "CyberPDF")]
    public void Format_TrimsSegmentLikeCyberWall(string segment, string expected)
    {
        Assert.Equal(expected, TrayTooltipFormatter.Format(segment));
    }
}
