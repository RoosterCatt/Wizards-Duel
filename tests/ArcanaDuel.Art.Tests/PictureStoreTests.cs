[assembly: CollectionBehavior(DisableTestParallelization = true)]     // NewLook.Wait is one switch for the program

namespace ArcanaDuel.Art.Tests;

public class PictureStoreTests : IDisposable
{
    public PictureStoreTests() => NewLook.Wait = false;
    public void Dispose() => NewLook.Wait = false;

    private static PictureKey Key(string name, double scale = 1) => new(name, false, "#d8432a", scale);

    [Fact]
    public void A_picture_is_painted_beside_the_screen_once_and_then_it_is_there()
    {
        int made = 0;
        var store = new PictureStore<Picture>(ArtBook.Game, p => { Interlocked.Increment(ref made); return p; }, 1 << 26);
        using var ready = new CountdownEvent(3);
        for (int i = 0; i < 3; i++) Assert.Null(store.Take(Key("fire.meteor-delivery", 4), _ => ready.Signal()));
        Assert.True(ready.Wait(TimeSpan.FromSeconds(20)));
        Assert.NotNull(store.Take(Key("fire.meteor-delivery", 4)));
        Assert.Equal(1, made);
    }

    [Fact]
    public void With_wait_it_is_there_at_once_and_the_one_not_used_for_longest_goes_first()
    {
        NewLook.Wait = true;
        var store = new PictureStore<Picture>(ArtBook.Game, p => p, 400_000);
        var a = store.Take(Key("fire.meteor-delivery", 2))!;
        for (int i = 0; i < 12; i++)
        {
            Assert.NotNull(store.Take(Key(ArtBook.Game.OldNames.ElementAt(i * 7), 1.5)));
            Assert.Same(a, store.Take(Key("fire.meteor-delivery", 2)));     // used every time: it stays
            Assert.True(store.Bytes <= 400_000 + a.Pixels.Length);
        }
    }

    [Fact]
    public void A_picture_that_cannot_be_painted_stops_nothing()
    {
        var store = new PictureStore<Picture>(ArtBook.Game, p => p, 1 << 26);
        using var ready = new ManualResetEventSlim();
        Assert.Null(store.Take(Key("no.such-thing"), _ => Assert.Fail("there is none")));
        Assert.Null(store.Take(Key("fire.meteor-delivery"), _ => ready.Set()));
        Assert.True(ready.Wait(TimeSpan.FromSeconds(20)));
        Assert.Null(store.Take(Key("no.such-thing")));
    }

    [Fact]
    public void What_the_screen_wants_comes_before_what_is_only_asked_for_and_can_be_waited_for()
    {
        int made = 0, told = 0;
        var store = new PictureStore<Picture>(ArtBook.Game, p => { Interlocked.Increment(ref made); return p; }, 1L << 30);
        var cards = ArtBook.Game.OldNames.Where(n => n.StartsWith("fire.", StringComparison.Ordinal)).Take(80).ToArray();
        foreach (string name in cards.Skip(5)) store.Ask(Key(name, 4));
        Assert.False(store.IsWanted);
        foreach (string name in cards.Take(5)) Assert.Null(store.Take(Key(name, 1), _ => Interlocked.Increment(ref told)));
        Assert.True(store.IsWanted);
        Assert.True(store.WaitForWanted(TimeSpan.FromSeconds(20)));
        Assert.True(made < cards.Length, "it waited for what nobody looks at");
        Assert.Equal(5, told);
        foreach (string name in cards.Take(5)) Assert.NotNull(store.Take(Key(name, 1)));
        Assert.NotNull(store.Take(Key(cards[^1], 4)) ?? (store.WaitForWanted(TimeSpan.FromSeconds(20)) ? store.Take(Key(cards[^1], 4)) : null));     // asked for first, wanted later
    }

    [Fact]
    public void A_picture_that_cannot_be_painted_is_not_waited_for_and_says_so_once()
    {
        var said = new List<string>();
        var store = new PictureStore<Picture>(ArtBook.Game, p => p, 1 << 26) { Failed = (name, _) => { lock (said) said.Add(name); } };
        Assert.Null(store.Take(Key("no.such-thing")));
        Assert.True(store.WaitForWanted(TimeSpan.FromSeconds(20)));
        Assert.Null(store.Take(Key("no.such-thing", 2)));
        Assert.False(store.IsWanted);
        Assert.True(store.CannotPaint("no.such-thing"));
        Assert.False(store.CannotPaint("fire.meteor-delivery"));
        Assert.Equal(new[] { "no.such-thing" }, said);
    }
}
