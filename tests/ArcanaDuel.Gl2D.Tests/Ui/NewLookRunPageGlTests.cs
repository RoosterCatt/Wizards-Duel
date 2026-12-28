using ArcanaDuel.Art;
using ArcanaDuel.Content;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;
using RogueRun = ArcanaDuel.Play.Roguelike.Run;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>The GL twin of the App's <c>NewLookRunPageTests</c>.</summary>
public sealed class NewLookRunPageGlTests : IDisposable
{
    public void Dispose() => Seen.AsStarted();

    private static ContentPack Pack => SampleContent.StarterPack;
    private static MapNode At(EventKind kind) => new(40, 5, 2, kind, 12, Array.Empty<int>());
    private static RogueRun Rich() => Runs.New(3, "fire", 1, Pack) with { Level = 12, Gold = 5000, Collection = new Dictionary<string, int> { ["fire.spark"] = 3 } };      // three of a card: there is something to combine

    [Theory]
    [InlineData(EventKind.Campfire, false), InlineData(EventKind.Campfire, true), InlineData(EventKind.Bazaar, false), InlineData(EventKind.Bazaar, true)]
    public void The_place_picked_last_is_the_one_a_combined_card_goes_to(EventKind kind, bool newLook)
    {
        NewLook.On = newLook;
        var page = new RunEventPage(Rich(), At(kind), Pack, stash: true) { CardPlace = CardDestination.Treasure, AddWonCardsToDeck = true, EquipNewGear = true };
        Assert.Equal(CardDestination.Treasure, page.CombineDestination);
        page.ChooseCombineDestination(CardDestination.Collection);                       // CONTROL: a pick on the page itself wins and stays
        page.CardPlace = CardDestination.MainDeck;
        Assert.Equal(CardDestination.Collection, page.CombineDestination);
        var off = new RunEventPage(Rich(), At(kind), Pack, stash: true) { AddWonCardsToDeck = false };
        Assert.Equal(CardDestination.Collection, off.CombineDestination);                // nothing picked yet: as the switch says
    }

    private static int Furthest(byte[] a, byte[] b) => a.Zip(b, (x, y) => Math.Abs(x - y)).Max();

    /// <summary>And the page shows it: the same picture as after a click on that place.</summary>
    [Theory]
    [InlineData(EventKind.Campfire), InlineData(EventKind.Bazaar)]
    public void The_page_shows_the_place_picked_last(EventKind kind)
    {
        (NewLook.On, NewLook.Wait) = (true, true);
        RunEventPage Page(CardDestination place) => new(Rich(), At(kind), Pack, stash: true) { EquipNewGear = true, AddWonCardsToDeck = true, CardPlace = place };
        byte[] Drawn(RunEventPage page)
        {
            if (kind == EventKind.Bazaar) page.ChooseBazaarTab("Cards");
            var host = new UiHost(UiFonts.Lato()) { Root = page };
            return Draw2DSurface.RenderRgba(1280, 720, c => { host.Layout(1280, 720); host.Render(c); });
        }
        var clicked = Page(CardDestination.MainDeck);
        clicked.ChooseCombineDestination(CardDestination.Treasure);
        byte[] told = Drawn(Page(CardDestination.Treasure));
        Assert.InRange(Furthest(Drawn(clicked), told), 0, 2);                            // the graphics card may round a colour another way
        Assert.True(Furthest(Drawn(Page(CardDestination.MainDeck)), told) > 40);                    // CONTROL: the place can be seen on the page
    }
}
