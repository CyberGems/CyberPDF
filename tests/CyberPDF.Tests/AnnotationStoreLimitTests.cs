using CyberPDF.Common.Settings;
using Xunit;

namespace CyberPDF.Tests;

public sealed class AnnotationStoreLimitTests
{
    [Fact]
    public void SanitizePreservesAllHighlightsBookmarksAndTextLengths()
    {
        var entry = new DocumentAnnotations();
        for (var i = 0; i < 700; i++)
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

        // The UI confirms every add action, so no valid annotation may be
        // dropped by a storage cap behind its back.
        Assert.Equal(700, stored.Highlights.Count);
        Assert.Equal(700, stored.Bookmarks.Count);
        Assert.All(stored.Highlights, h => Assert.Equal(900, h.Snippet.Length));
        Assert.All(stored.Bookmarks, b => Assert.Equal(400, b.Label.Length));
    }
}
