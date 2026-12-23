using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>Playtest of 0.8.4.4, bug 7: what a friend does in the bazaar does not build this player's page again, so an open item popup and the scrolled place stay.</summary>
public sealed partial class RogueMultiplayerGlTests
{
    /// <summary>Host and guest at a bazaar behind the first fight, with gold to spend.</summary>
    private (AppRouter Host, AppRouter Guest) BothAtTheBazaar()
    {
        int bazaar = -1;
        var (host, guest, _) = InTheFirstRoom((run, n) =>
        {
            if (n.Kind != EventKind.Duel) return false;
            bazaar = run.Map.Nodes.FirstOrDefault(m => n.Next.Contains(m.Id) && m.Kind == EventKind.Bazaar)?.Id ?? -1;
            return bazaar >= 0;
        });
        Assert.True(Pump(() => host.Current is DuelScreen && guest.Current is DuelScreen && host.Session is not null && guest.Session is not null, host, guest), "the first fight");
        foreach (var r in new[] { host, guest }) r.Lobby!.RogueDone(new DuelStep.DuelOver(0, 3, false) { Before = r.Session!.View, After = r.Session.View });
        foreach (var r in new[] { host, guest })
            while (Pump(() => r.Current is RewardPickPage or RunMapPage, host, guest) && r.Current is RewardPickPage pick)
            {
                if (pick.IsPack) ClickButton(r, "Take them all"); else pick.Take(0);
                Pump(() => false, 0.1, host, guest);
            }
        Assert.True(Pump(() => host.Current is RunMapPage && guest.Current is RunMapPage, host, guest));
        foreach (var r in new[] { host, guest })
            foreach (int id in new[] { 0, 1 }) SetRun(r, id, run => ManyCards(run) with { Gold = 500 });
        foreach (var r in new[] { host, guest }) r.Lobby!.VotePath(bazaar);
        static bool There(AppRouter r) => r.Current is RogueBoardPage { Title: "Bazaar" };
        Assert.True(Pump(() => There(host) && There(guest), host, guest), $"{host.CurrentRoute} / {guest.CurrentRoute}");
        return (host, guest);
    }

    [Fact]
    public void A_friends_deal_or_move_on_keeps_the_bazaar_page_and_tells_the_party_news()
    {
        var (host, guest) = BothAtTheBazaar();
        int Gold(int id) => host.MultiView!.Party.Single(m => m.Id == id).Gold;
        host.Host.Layout(W, H);
        OpenPlace(host, "Sell");
        ClickElement(host, ((RogueBoardPage)host.Current).Buttons["BazaarSellTab_Collection"]);
        host.Host.Layout(W, H);
        var page = (RogueBoardPage)host.Current;
        page.Scroll.ScrollToVerticalOffset(5);
        host.Host.Layout(W, H);
        Assert.Equal(5, page.Scroll.VerticalOffset);
        int friend = guest.Lobby!.MyId, had = Gold(friend);
        guest.Lobby.RerollShop();
        Assert.True(Pump(() => Gold(friend) < had, host, guest), "the host hears of the friend's deal");
        Assert.Same(page, host.Current);
        Assert.Equal(5, page.Scroll.VerticalOffset);
        Assert.Contains(Words(page), t => t.Contains($"{Gold(friend)} gold", StringComparison.Ordinal));

        guest.Lobby.LeaveNode();
        Assert.True(Pump(() => host.MultiView!.Done.Contains(friend), host, guest));
        Assert.Contains("Everybody has to press Move on. Still missing: you.", Words(host.Current!));          // the page stays, its words do not
        Assert.Same(page, host.Current);

        // CONTROL: this player's own deal does draw the page again.
        int mine = host.MultiView!.Me.Gold;
        host.Lobby!.RerollShop();
        Assert.True(Pump(() => host.MultiView!.Me.Gold < mine, host, guest));
        Assert.NotSame(page, host.Current);
    }

    [Fact]
    public void A_friends_deal_does_not_throw_a_player_out_of_the_deck_editor()
    {
        var (host, guest) = BothAtTheBazaar();
        ClickElement(host, OpenPlace(host, "Cards").Buttons["BazaarEditDeck"]);
        var editor = Assert.IsType<DeckEditor>(host.Current);
        int friend = guest.Lobby!.MyId, had = guest.MultiView!.Me.Gold;
        guest.Lobby.RerollShop();
        Assert.True(Pump(() => host.MultiView!.Party.Single(m => m.Id == friend).Gold < had, host, guest));
        Assert.Same(editor, host.Current);
    }
}
