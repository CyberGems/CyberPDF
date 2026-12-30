using CyberPDF.Common.Settings;
using Xunit;

namespace CyberPDF.Tests;

public sealed class AnnotationStoreLimitTests
{
    [Fact]
    public void SanitizeCapsHighlightsBookmarksAndTextLengths()
    {
        var entry = new DocumentAnnotations();
        for (var i = 0; i < 600; i++)
        {
            entry.Highlights.Add(new TextHighlight
            {
                Id = "h" + i,
                PageIndex = i,
                Start = 0,
                Length = 1,
                Snippet = new string('x', 900),
            });
            entry.Bookmarks.Add(new PersonalBookmark
            {
                PageIndex = i,
                Label = new string('y', 400),
            });
        }

        var collection = new AnnotationSet();
        AnnotationStore.SetForDocument(collection, @"C:\docs\big.pdf", entry);
        var stored = AnnotationStore.GetForDocument(collection, @"C:\docs\big.pdf");

        Assert.Equal(500, stored.Highlights.Count);
        Assert.Equal(500, stored.Bookmarks.Count);
        Assert.All(stored.Highlights, h => Assert.Equal(512, h.Snippet.Length));
        Assert.All(stored.Bookmarks, b => Assert.Equal(200, b.Label.Length));
    }
}
