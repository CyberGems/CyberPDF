using CyberPDF.Core.Documents;
using CyberPDF.Core.Rendering;
using Xunit;

namespace CyberPDF.Tests;

public sealed class DocumentLayoutEdgeTests
{
    [Fact]
    public void ExtremeZoomSaturatesInsteadOfOverflowing()
    {
        var sizes = new[] { new PageSize(595f, 842f), new PageSize(595f, 842f) };

        var layout = new DocumentLayout(sizes, zoom: 1e30f, gap: 12, horizontalPadding: 10);
        Assert.True(layout.ContentWidth > 0);
        Assert.True(layout.ContentHeight > 0);
        Assert.All(layout.Slots, slot =>
        {
            Assert.True(slot.Top >= 0);
            Assert.True(slot.Width > 0);
            Assert.True(slot.Height > 0);
        });

        var twoPage = new DocumentLayout(sizes, zoom: 1e30f, gap: 12, horizontalPadding: 10, mode: PageLayoutMode.TwoPage);
        Assert.True(twoPage.ContentWidth > 0);
        Assert.True(twoPage.ContentHeight > 0);
        Assert.All(twoPage.Slots, slot => Assert.True(slot.Top >= 0));
    }

    [Fact]
    public void NonFiniteZoomIsRejected()
    {
        var sizes = new[] { new PageSize(595f, 842f) };
        Assert.Throws<ArgumentOutOfRangeException>(() => new DocumentLayout(sizes, float.NaN, 12, 10));
        Assert.Throws<ArgumentOutOfRangeException>(() => new DocumentLayout(sizes, float.PositiveInfinity, 12, 10));
    }
}
