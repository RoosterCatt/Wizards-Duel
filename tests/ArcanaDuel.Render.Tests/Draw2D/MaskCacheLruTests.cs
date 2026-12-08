using ArcanaDuel.Render.Draw2D;

namespace ArcanaDuel.Render.Tests.Draw2D;

/// <summary>The bound on the mask cache: least recently used goes first, by count and by bytes, and every dropped mask is reported.</summary>
public class MaskCacheLruTests
{
    private static CoverageMask Mask(int side) => new(new byte[side * side], side, side, 0, 0);

    [Fact]
    public void The_count_is_bounded_and_the_oldest_goes_first()
    {
        var cache = new MaskCache(maxEntries: 3);
        var gone = new List<CoverageMask>();
        cache.Evicted += gone.Add;
        var a = cache.GetOrAdd("a", 1, null, () => Mask(2));
        cache.GetOrAdd("b", 1, null, () => Mask(2));
        cache.GetOrAdd("c", 1, null, () => Mask(2));
        Assert.Equal(3, cache.Count);
        Assert.Same(a, cache.GetOrAdd("a", 1, null, () => throw new Exception("a is cached")));   // a is the freshest now; b is the oldest
        cache.GetOrAdd("d", 1, null, () => Mask(2));
        Assert.Equal(3, cache.Count);
        Assert.Single(gone);
        Assert.False(cache.TryGet("b", 1, null, out _));
        Assert.True(cache.TryGet("a", 1, null, out var again) && ReferenceEquals(again, a));
        for (int i = 0; i < 1000; i++) cache.GetOrAdd("n" + i, 1, null, () => Mask(2));
        Assert.Equal(3, cache.Count);                       // 1000 new keys later it still holds three
        Assert.Equal(1001, gone.Count);                // b, then one for every new key
    }

    [Fact]
    public void The_bytes_are_bounded_too()
    {
        var cache = new MaskCache(maxEntries: 1000, maxBytes: 250);      // masks of 10 x 10 = 100 bytes: two fit
        for (int i = 0; i < 20; i++) cache.GetOrAdd("m" + i, 1, null, () => Mask(10));
        Assert.Equal(2, cache.Count);
        Assert.Equal(200, cache.Bytes);
    }

    [Fact]
    public void The_newest_is_never_dropped_even_when_it_is_larger_than_the_bound()
    {
        var cache = new MaskCache(maxEntries: 5, maxBytes: 50);
        var big = cache.GetOrAdd("big", 1, null, () => Mask(20));         // 400 bytes against a bound of 50
        Assert.Equal(1, cache.Count);
        Assert.Same(big, cache.GetOrAdd("big", 1, null, () => throw new Exception("cached")));
    }

    [Fact]
    public void Clear_reports_every_mask_and_the_default_bounds_are_set()
    {
        var cache = new MaskCache();
        Assert.Equal(MaskCache.DefaultMaxEntries, cache.MaxEntries);
        int gone = 0;
        cache.Evicted += _ => gone++;
        for (int i = 0; i < 5; i++) cache.GetOrAdd("k" + i, 1, null, () => Mask(2));
        cache.Clear();
        Assert.Equal(0, cache.Count);
        Assert.Equal(0, cache.Bytes);
        Assert.Equal(5, gone);
    }

    [Fact]
    public void A_key_is_the_path_the_scale_and_the_pen_as_before()
    {
        var cache = new MaskCache(maxEntries: 10);
        int made = 0;
        CoverageMask Make() { made++; return Mask(2); }
        var pen = new StrokePen(2f);
        var a = cache.GetOrAdd("p", 1.0, null, Make);
        Assert.Same(a, cache.GetOrAdd("p", 1.0, null, Make));
        cache.GetOrAdd("p", 2.0, null, Make);
        cache.GetOrAdd("p", 1.0, pen, Make);
        Assert.Equal(3, made);
        Assert.Same(cache.GetOrAdd("p", 1.0, pen, Make), cache.GetOrAdd("p", 1.0, new StrokePen(2f), Make));
        Assert.Equal(3, made);
    }

    [Fact]
    public void LruMap_weighs_and_reports()
    {
        var map = new LruMap<string, string>(maxEntries: 4, maxWeight: 10, weigh: s => s.Length);
        var gone = new List<string>();
        map.Evicted += (k, _) => gone.Add(k);
        map.Set("a", "1234");
        map.Set("b", "1234");
        map.Set("c", "1234");           // 12 > 10: a goes
        Assert.Equal(new[] { "a" }, gone);
        Assert.Equal(8, map.Weight);
        Assert.True(map.TryGet("b", out _));
        map.Set("d", "12");             // 10: fits
        Assert.Equal(3, map.Count);
        map.Set("b", "1");              // replacing b lightens the map
        Assert.Equal(7, map.Weight);
        Assert.Throws<ArgumentOutOfRangeException>(() => new LruMap<string, string>(0));
    }
}
