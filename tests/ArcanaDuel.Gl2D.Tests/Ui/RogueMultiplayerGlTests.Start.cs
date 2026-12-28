using ArcanaDuel.Art;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;
using RogueRun = ArcanaDuel.Play.Roguelike.Run;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>[task 7.8, user 2026-12-21: "you should be able to also spend points in multiplayer roguelike lobbies", "online should let you start on reached floors too"] Two routers joined for real: the floor and the
/// upgrades in the lobby, the picks at the start, what it costs, and the way back in between.</summary>
public sealed partial class RogueMultiplayerGlTests
{
    private PlayerStore FilesOf(string computer) => new(Path.Combine(_root, computer, "players"));

    /// <summary>A player with 300 points (60 of score), this stash and these floors cleared, before the game opens.</summary>
    private void Rich(string computer, string name, int stash, int cleared)
    {
        var files = FilesOf(computer);
        var me = files.AddOnce(files.SignIn(name, out _)!, RunRecord.Of(Runs.New(99, "fire", 1, Pack) with { Score = new PlayerScore(Fights: 60), Stashed = stash }, false, DateTime.UtcNow));
        files.SetRogueFloors(me, cleared, out _);
    }
    private (int Points, int Stash) Has(string computer, string name) => FilesOf(computer).Find(name) is { } p ? (p.RunPoints, p.StashGold) : default;

    /// <summary>Every offer of the start until the map: the first kind of a pack to choose, all cards of the others. Gives how many there were.</summary>
    private int TakePacks(AppRouter r, AppRouter other)
    {
        int taken = 0;
        for (; r.Current is RewardPickPage page && taken < 5; taken++)
        {
            r.Host.Layout(W, H);
            if (page.PackKindButtons.Count > 0) ClickElement(r, page.PackKindButtons.Values.First());
            ClickButton(r, "Take them all");
            Pump(() => false, 0.08, r, other);
        }
        return taken;
    }

    private static RogueLobbyScreen LobbyOf(AppRouter r) => Assert.IsType<RogueLobbyScreen>(r.Current);

    [Theory]
    [InlineData(RoguelikeMode.Coop)]
    [InlineData(RoguelikeMode.Competitive)]
    public void The_lobby_has_the_floor_and_the_upgrades_and_the_run_begins_with_what_each_bought(RoguelikeMode mode)
    {
        Rich("one", "RoosterCat", stash: 0, cleared: 3);
        Rich("two", "Ben", stash: 150, cleared: 1);
        var (host, guest) = OnTheRoguelikePage(mode);
        Pump(() => false, 0.3, host, guest);

        // The floor: the host picks, up to the floor both have reached, and the page says whose floor it is not.
        Assert.Contains("Floor 3 is closed: Ben has not reached it.", LobbyOf(host).FloorLine);
        LobbyOf(host).FloorButtons[1].Pick.Tap();
        LobbyOf(host).FloorButtons[2].Pick.Tap();
        Assert.Equal(2, host.Lobby!.State.StartFloor);
        Assert.True(Pump(() => LobbyOf(guest).FloorButtons[1].Pick.On() && LobbyOf(host).FloorButtons[1].Pick.On(), host, guest), "the guest sees the floor");
        LobbyOf(guest).FloorButtons[0].Pick.Tap();          // and only looks
        Pump(() => false, 0.2, host, guest);
        Assert.Equal((2, 2), (host.Lobby.State.StartFloor, guest.Lobby!.State.StartFloor));

        // Ben buys all, RoosterCat the cards.
        Assert.Contains("You have 300 points.", Words(LobbyOf(guest)));
        LobbyOf(guest).Upgrades.GearPick.Tap();
        LobbyOf(guest).Upgrades.CardsPick.Tap();
        ClickElement(guest, LobbyOf(guest).Upgrades.GoldMost);
        Assert.Equal(new RunUpgrades(true, true, 150), LobbyOf(guest).Upgrades.Upgrades);
        LobbyOf(host).Upgrades.CardsPick.Tap();
        int ben = guest.Lobby.Me.Id;
        Assert.True(Pump(() => host.Lobby.State.People.Single(p => p.Id == ben).Take == new RunUpgrades(true, true, 150), host, guest));
        Assert.Equal((300, 150), Has("two", "Ben"));                                                             // CONTROL: nothing is paid in the lobby

        ClickButton(host, "Start the run");
        Assert.True(Pump(() => host.Current is RewardPickPage && guest.Current is StartGearPage, host, guest), $"{host.CurrentRoute} / {guest.CurrentRoute}");
        Assert.Equal((100, 0), Has("two", "Ben"));
        Assert.Equal((200, 0), Has("one", "RoosterCat"));
        Assert.Equal((2, 150), (guest.MultiView!.Me.Arc, guest.MultiView.Me.Gold));
        Assert.True(Pump(() => host.Lobby.State.People.All(p => p.Take is null), host, guest), "the next run starts with nothing bought");

        // The line goes before he picked: he is back at the same pick.
        CutTheLine(guest, host);
        Assert.True(Pump(() => guest.Current is StartGearPage, host, guest), $"the pick is still there: {guest.CurrentRoute}");
        string piece = ((StartGearPage)guest.Current!).Pieces[0];
        ClickButton(guest, "Take");
        Assert.True(Pump(() => guest.Current is RewardPickPage, host, guest), $"then the packs: {guest.CurrentRoute}");
        Assert.Equal(2, TakePacks(guest, host));
        Assert.Equal(2, TakePacks(host, guest));
        Assert.True(Pump(() => host.Current is RunMapPage && guest.Current is RunMapPage, host, guest), $"{host.CurrentRoute} / {guest.CurrentRoute}");
        RogueRun Mine() => mode == RoguelikeMode.Coop ? StateOf(host.Lobby).RunOf(ben) : guest.MultiRun!;
        Assert.True(Pump(() => Mine().ToPick is null, host, guest));
        Assert.Contains(piece, RunGear.Worn(Mine(), guest.MultiPack).Select(g => g.Id));
        Assert.Equal((100, 0), Has("two", "Ben"));                                                               // the return cost nothing
        if (mode == RoguelikeMode.Coop) return;          // the bazaar of a party: below

        // A bazaar of the competitive run has the stash too, and the run goes on with what he put in.
        int gold = Mine().Gold;
        typeof(AppRouter).GetMethod("MultiEnterNode", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(guest, new object[] { Mine().Map.Nodes.First(n => n.Row == 1) with { Kind = EventKind.Bazaar } });
        var bazaar = Assert.IsType<RunEventPage>(guest.Current);
        bazaar.ChooseBazaarTab("Stash");
        guest.Host.Layout(W, H);
        ClickElement(guest, bazaar.Button("StashPut_50")!);
        bazaar.LeaveBazaar();
        Assert.True(Pump(() => guest.Current is RunMapPage, host, guest), guest.CurrentRoute.ToString());
        Assert.Equal((gold - 50, 50), (Mine().Gold, Mine().Stashed));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Points_that_are_gone_stop_the_start_say_so_and_the_choice_is_dropped(bool hosts)
    {
        Rich("one", "RoosterCat", stash: 0, cleared: 0);
        Rich("two", "Ben", stash: 0, cleared: 0);
        var (host, guest) = OnTheRoguelikePage(RoguelikeMode.Coop);
        Pump(() => false, 0.3, host, guest);
        var (who, computer, name) = hosts ? (host, "one", "RoosterCat") : (guest, "two", "Ben");
        LobbyOf(who).Upgrades.GearPick.Tap();
        Assert.True(Pump(() => host.Lobby!.State.People.Count(p => p.Take is not null) == 1, host, guest));
        FilesOf(computer).Spend(FilesOf(computer).Find(name)!, new RunUpgrades(true, true), 1, out _);
        FilesOf(computer).Spend(FilesOf(computer).Find(name)!, new RunUpgrades(true), 1, out _);
        var told = new List<string>();
        Sketch.Answer = text => { told.Add(text); return true; };
        ClickButton(host, "Start the run");
        Assert.True(Pump(() => who.Lobby!.Me.Take is null && (hosts || told.Count == 2) && !LobbyOf(who).Upgrades.Upgrades.Gear, host, guest));
        Pump(() => false, 0.2, host, guest);
        Assert.Contains("You have 0 points.", Words(LobbyOf(who)));
        if (hosts) Assert.Contains(RunBankText.YouCanNotPay, Words(LobbyOf(host)));
        else Assert.True(told.Any(t => t.Contains(RunBankText.YouCanNotPay)) && told.Any(t => t.Contains(RunBankText.CanNotPay("Ben"))), string.Join(" | ", told));
        Assert.Equal((0, 0), Has(computer, name));
        Assert.False(host.InMultiRun || guest.InMultiRun);
    }

    [Fact]
    public void Who_sits_a_run_out_is_told_so_and_buys_nothing()
    {
        using var host = HostLobby.Open(Pack, "RoosterCat", new DuelChoices { SideSize = 4, Format = DuelFormat.PvPAlternating }, out string? why, port: 0)!;
        host.GoTo(LobbyStep.Roguelike);
        host.SetRoguelike(RoguelikeMode.Coop);
        var guests = Enumerable.Range(1, 4).Select(i => Task.Run(() => GuestLobby.Join(Pack, $"127.0.0.1:{host.Port}", $"Guest{i}", "storm")).Result.Lobby!).ToArray();
        try
        {
            Assert.True(Wait(() => guests[3].State.People.Count == 5 && guests[3].State.Roguelike == RoguelikeMode.Coop), why);
            foreach (var (lobby, plays) in new[] { ((Lobby)guests[3], false), (guests[0], true) })
            {
                var page = new RogueLobbyScreen(lobby);
                page.ShowPurse((300, 0));
                if (NewLook.On)
                {
                    Assert.Equal(plays, page.Boards.ContainsKey("RunUpgradeGear"));
                    Assert.Equal(!plays, Words(page).Contains(RunBankText.SitsOut));
                    continue;
                }
                Assert.Equal(plays ? Visibility.Visible : Visibility.Collapsed, page.Upgrades.Visibility);
                Assert.Equal(!plays, All<TextBlock>(page).Single(t => t.Text == RunBankText.SitsOut).Visibility == Visibility.Visible);
            }
        }
        finally { foreach (var g in guests) g.Dispose(); }
    }

    /// <summary>[user 2026-12-21: "yes add the stash to online bazaars too. any updates to solo should also be in online"] The stash, the line about the last deal and the place of a bought card at a party bazaar.</summary>
    [Fact]
    public void A_party_bazaar_has_the_stash_the_line_of_the_last_deal_and_a_card_goes_where_the_setting_says()
    {
        var (lobby, s, _) = CoopAt(EventKind.Bazaar, before: r => r with { Gold = 5000 });
        var state = AtPlace(s, "Stash");
        RogueBoardPage Page(out UiHost ui, bool addWon)
        {
            var view = s.ViewFor(0);
            state.Observe(view);
            var page = RogueScreens.CoopNode(view, 0, lobby, lobby.RunCards, state, addWonCards: addWon);
            ui = Mount(page, TallW, TallH);
            return page;
        }
        var page = Page(out var ui, true);
        Assert.False(page.Buttons["StashBack"].IsEnabled);
        Press(ui, page, "StashPut_50");
        Assert.Equal((4950, 50), (s.RunOf(0).Gold, s.RunOf(0).Stashed));
        page = Page(out ui, true);
        Assert.Contains("You put 50 gold in your stash.", Words(page));
        Assert.Contains("Stashed this run: 50 gold", Words(page));
        Press(ui, page, "StashBack");
        Assert.Equal((5000, 0), (s.RunOf(0).Gold, s.RunOf(0).Stashed));

        foreach (bool deck in new[] { true, false })
        {
            state.Tab.Choose("School");
            var offers = s.ViewFor(0).Shop!.SchoolSpells;
            int at = Enumerable.Range(0, offers.Count).First(i => MainCopies(s.RunOf(0), offers[i].Spell.Id) == 0);
            var card = offers[at].Spell;
            page = Page(out ui, deck);
            Press(ui, page, Buys("school", at, offers));
            Assert.Equal(deck ? 1 : 0, MainCopies(s.RunOf(0), card.Id));
            Assert.Equal(1, s.RunOf(0).Collection.GetValueOrDefault(card.Id));
            Assert.Contains(Words(Page(out ui, deck)), w => w.Contains(card.Name));
        }
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public void A_piece_that_replaces_one_asks_first_at_a_party_bazaar_unless_the_tick_is_off(bool tick, bool sell)
    {
        var (lobby, s, _) = CoopAt(EventKind.Bazaar, before: r => r with { Gold = 5000 });
        var (pack, shop) = (lobby.RunCards, s.ViewFor(0).Shop!);
        var (offer, old, wearing) = (from o in shop.GearOffers from g in pack.Gear
                                     where g.Slot == pack.GearById(o.Id).Slot && g.Id != o.Id && RunGear.IsReal(g) && RunGear.FitsSchool(g, s.RunOf(0).School) && g.Level <= s.RunOf(0).Level
                                     let run = RunGear.Gain(s.RunOf(0), pack, g.Id, equip: true)
                                     where Bazaar.WouldReplace(run, shop, pack, o.Id, true)?.Old.Id == g.Id
                                     select (o, g, run)).First();
        SetRunOn(lobby, 0, _ => wearing);
        var asked = new List<string>();
        Sketch.Answer = text => { asked.Add(text); return sell; };
        var state = new CoopNodeState();
        var page = Shown(out var ui, lobby, s, state, equipDefault: tick);
        Press(ui, page, Key($"BuyGear_{offer.Id}"));
        Assert.Equal(tick ? 1 : 0, asked.Count(t => t.Contains(old.Name)));
        Assert.Equal(tick, s.RunOf(0).GearWorn.Contains(offer.Id));
        Assert.Equal(tick && !sell, s.RunOf(0).GearBag.Contains(old.Id));
        Assert.Contains(Words(Shown(out ui, lobby, s, state, equipDefault: tick)), w => w.StartsWith($"You bought {pack.GearById(offer.Id).Name}", StringComparison.Ordinal));
    }
}
