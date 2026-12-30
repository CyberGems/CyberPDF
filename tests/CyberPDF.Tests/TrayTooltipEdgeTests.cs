using CyberPDF.Common.Shell;
using Xunit;

namespace CyberPDF.Tests;

public sealed class TrayTooltipEdgeTests
{
    [Fact]
    public void TruncationNeverSplitsASurrogatePair()
    {
        // 50 ASCII chars put the next emoji exactly across the 62-unit cut.
        var segment = new string('a', 50) + "🙂" + new string('b', 30);
        var formatted = TrayTooltipFormatter.Format(segment);

        Assert.Equal($"CyberPDF · {new string('a', 50)}…", formatted);
        Assert.True(formatted.Length <= TrayTooltipFormatter.MaxLength);
        Assert.DoesNotContain('\uFFFD', formatted);
    }
}
