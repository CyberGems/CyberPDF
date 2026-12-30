using CyberPDF.Common.Settings;
using CyberPDF.Core.Rendering;
using Xunit;

namespace CyberPDF.Tests;

public sealed class PageBitmapCacheValidityTests
{
    [Fact]
    public void AddAndRetainWithDisposedPageDoesNotEvictExistingEntries()
    {
        using var cache = new PageBitmapCache(200_000);
        var existing = TestPage.Create(100, 100);
        var key = new CacheKey(0, 100, 100, 0);
        Assert.True(cache.AddAndRetain(key, existing));

        var disposed = TestPage.Create(100, 100);
        disposed.Dispose();
        Assert.False(cache.AddAndRetain(new CacheKey(1, 100, 100, 0), disposed));

        Assert.Equal(1, cache.Count);
        Assert.True(cache.TryGetRetained(key, out var retained));
        Assert.Same(existing, retained);
        retained!.Dispose();
        existing.Dispose();
    }

    [Fact]
    public void AddWithDisposedPageDoesNotEvictExistingEntries()
    {
        using var cache = new PageBitmapCache(200_000);
        var existing = TestPage.Create(100, 100);
        var key = new CacheKey(0, 100, 100, 0);
        Assert.True(cache.AddAndRetain(key, existing));

        var disposed = TestPage.Create(100, 100);
        disposed.Dispose();
        Assert.False(cache.Add(new CacheKey(1, 100, 100, 0), disposed));

        Assert.Equal(1, cache.Count);
        Assert.True(cache.TryGetRetained(key, out var retained));
        Assert.Same(existing, retained);
        retained!.Dispose();
        existing.Dispose();
    }
}
