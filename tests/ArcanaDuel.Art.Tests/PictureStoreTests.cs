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
}
