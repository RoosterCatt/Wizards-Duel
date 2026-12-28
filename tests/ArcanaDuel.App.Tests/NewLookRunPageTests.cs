using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Art;
using ArcanaDuel.Content;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Tests;

/// <summary>What a page of a run remembers, in the new look: it is drawn once before the window has told it the player's settings.</summary>
public sealed class NewLookRunPageTests : IDisposable
{
    public NewLookRunPageTests() => (NewLook.On, NewLook.Wait) = (false, false);
    public void Dispose() => Sta.AsStarted();

    private static ContentPack Pack => SampleContent.StarterPack;
    private static MapNode At(EventKind kind) => new(40, 5, 2, kind, 12, Array.Empty<int>());
    private static Run Rich() => Runs.New(3, "fire", 1, Pack) with { Level = 12, Gold = 5000, Collection = new Dictionary<string, int> { ["fire.spark"] = 3 } };      // three of a card: there is something to combine

    /// <summary>The place picked last for won cards is where a combined card goes too (user 2026-12-22). The first drawing asked for it and kept the answer from before the settings.</summary>
    [Theory]
    [InlineData(EventKind.Campfire, false), InlineData(EventKind.Campfire, true), InlineData(EventKind.Bazaar, false), InlineData(EventKind.Bazaar, true)]
    public void The_place_picked_last_is_the_one_a_combined_card_goes_to(EventKind kind, bool newLook) => Sta.Run(() =>
    {
        NewLook.On = newLook;
        var page = new RunEventPage(Rich(), At(kind), Pack, stash: true) { CardPlace = CardDestination.Treasure, AddWonCardsToDeck = true, EquipNewGear = true };
        Sta.Layout(page, 1280, 720);
        Assert.Equal(CardDestination.Treasure, page.CombineDestination);
        page.ChooseCombineDestination(CardDestination.Collection);                       // CONTROL: a pick on the page itself wins and stays
        page.CardPlace = CardDestination.MainDeck;
        Assert.Equal(CardDestination.Collection, page.CombineDestination);
        var off = new RunEventPage(Rich(), At(kind), Pack, stash: true) { AddWonCardsToDeck = false };
        Assert.Equal(CardDestination.Collection, off.CombineDestination);                // nothing picked yet: as the switch says
    });

    /// <summary>And the page shows it: the same picture as after a click on that place.</summary>
    [Theory]
    [InlineData(EventKind.Campfire), InlineData(EventKind.Bazaar)]
    public void The_page_shows_the_place_picked_last(EventKind kind) => Sta.Run(() =>
    {
        (NewLook.On, NewLook.Wait) = (true, true);
        RunEventPage Page(CardDestination place) => new(Rich(), At(kind), Pack, stash: true) { EquipNewGear = true, AddWonCardsToDeck = true, CardPlace = place };
        byte[] Drawn(RunEventPage page)
        {
            if (kind == EventKind.Bazaar) page.ChooseBazaarTab("Cards");
            Sta.Layout(page, 1280, 720);
            var target = new RenderTargetBitmap(1280, 720, 96, 96, PixelFormats.Pbgra32);
            target.Render(page);
            var px = new byte[1280 * 720 * 4];
            target.CopyPixels(px, 1280 * 4, 0);
            return px;
        }
        var clicked = Page(CardDestination.MainDeck);
        clicked.ChooseCombineDestination(CardDestination.Treasure);
        byte[] told = Drawn(Page(CardDestination.Treasure));
        Assert.True(Drawn(clicked).AsSpan().SequenceEqual(told));
        Assert.False(Drawn(Page(CardDestination.MainDeck)).AsSpan().SequenceEqual(told));    // CONTROL: the place can be seen on the page
    });
}
