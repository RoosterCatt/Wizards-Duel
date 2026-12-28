using System.Windows.Controls;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Tests;

/// <summary>Playtest of 0.8.4.4, bug 7: what a friend does in the bazaar does not build this player's page again, so an open item popup and the scrolled place stay.</summary>
public sealed partial class CoopF2ScreenTests
{
    [Fact]
    public void A_friends_deal_or_move_on_keeps_the_bazaar_page_and_tells_the_party_news() => Sta.Run(() =>
    {
        var (host, guest) = Joined();
        try
        {
            var (seed, path) = PathTo(host, EventKind.Bazaar);
            Started(seed, host, guest);
            GiveGold(host, guest, 500);
            foreach (var card in Pack.Spells.Where(s => s.Level is not null && s.GoesInDecks && s.VersionOf is null && !s.HasVersions).Take(120))          // a list long enough to scroll
                foreach (var w in new[] { host, guest }) w.Lobby!.RogueState!.GiveCardsForTest(0, card.Id, 1);
            Walk(host, guest, path);
            Assert.True(Sta.Pump(() => OnPage(host, "Bazaar") && OnPage(guest, "Bazaar"), Wait), "both windows are at the bazaar");
            int Gold(int id) => host.MultiView!.Party.Single(m => m.Id == id).Gold;
            bool Says(int gold) => Words(Page<RogueBoardPage>(host)).Any(t => t.Contains($"{gold} gold", StringComparison.Ordinal));

            Press(host, "BazaarTab_Sell");
            Press(host, "BazaarSellTab_Collection");
            var page = Page<RogueBoardPage>(host);
            var list = ArcanaDuel.Art.NewLook.On ? Sta.Descendants(page).OfType<System.Windows.Controls.ScrollViewer>().Single(v => v.ScrollableHeight > 60) : page.Scroll;
            list.ScrollToVerticalOffset(60);
            Sta.Layout(page, 1280, 720);
            Assert.Equal(60, list.VerticalOffset);
            int friend = guest.Lobby!.MyId, had = Gold(friend);
            Press(guest, "RerollShelves");
            Assert.True(Sta.Pump(() => Gold(friend) < had, Wait), "the host hears of the friend's deal");
            Assert.Same(page, host.Content);
            if (!ArcanaDuel.Art.NewLook.On) Assert.Equal(60, list.VerticalOffset);          // the new page is drawn again and puts its list back: NewLookListPlaceTests
            Assert.True(Says(Gold(friend)), "the party list has the friend's new gold");

            Assert.Contains("Everybody has to press Move on. Still missing: you and Ben.", Words(page));
            Press(guest, "NodeLeave");
            Assert.True(Sta.Pump(() => host.MultiView!.Done.Contains(friend), Wait));
            Assert.Same(page, host.Content);
            Assert.Contains("Everybody has to press Move on. Still missing: you.", Words(page));          // the page stays, its words do not

            // CONTROL: this player's own deal does draw the page again, with the new shelves.
            int mine = host.MultiView!.Me.Gold;
            if (ArcanaDuel.Art.NewLook.On) Press(host, "BazaarTab_Gear");          // new goods are asked for beside the goods
            Press(host, "RerollShelves");
            Assert.True(Sta.Pump(() => host.MultiView!.Me.Gold < mine, Wait));
            Assert.NotSame(page, host.Content);
            Press(host, "BazaarTab_Cards");
            Assert.All(host.MultiView!.Shop!.SchoolSpells, o => Assert.Contains($"Buy_{o.Spell.Id}", BuyIds(Page<RogueBoardPage>(host))));
        }
        finally { Finish(guest, host); }
    });

    [Fact]
    public void A_friends_deal_does_not_throw_a_player_out_of_the_deck_editor() => Sta.Run(() =>
    {
        var (host, guest) = Joined();
        try
        {
            var (seed, path) = PathTo(host, EventKind.Bazaar);
            Started(seed, host, guest);
            GiveGold(host, guest, 500);
            Walk(host, guest, path);
            Assert.True(Sta.Pump(() => OnPage(host, "Bazaar") && OnPage(guest, "Bazaar"), Wait), "both windows are at the bazaar");
            Press(host, "BazaarTab_Cards");
            Press(host, "BazaarEditDeck");
            var editor = Page<DeckEditor>(host);
            int friend = guest.Lobby!.MyId, had = guest.MultiView!.Me.Gold;
            Press(guest, "RerollShelves");
            Assert.True(Sta.Pump(() => host.MultiView!.Party.Single(m => m.Id == friend).Gold < had, Wait));
            Assert.Same(editor, host.Content);
        }
        finally { Finish(guest, host); }
    });
}
