using System.Diagnostics;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests;

/// <summary>[task 7.8, user 2026-12-21: "you should be able to also spend points in multiplayer roguelike lobbies", "online should let you start on reached floors too" (whose: "everyone"), "add the stash to online
/// bazaars too"] Over real loopback sockets; "the same" is the whole state of the session on every computer (<see cref="ReturnParts.All"/>).</summary>
[Collection(Alone.Name)]
public sealed class RogueOnlineStartTests : IDisposable
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private static readonly (string Name, string School)[] People = { ("Hosty", "fire"), ("Ben", "ice"), ("Cy", "life"), ("Dee", "storm") };
    private readonly List<IDisposable> _open = new();
    private readonly Dictionary<Lobby, List<LobbyEvent>> _seen = new();
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "wd-online-start-" + Guid.NewGuid().ToString("N"));
    private RunStore Store => new(Path.Combine(_folder, "runs"));
    private PlayerStore Files => new(_folder);

    public void Dispose()
    {
        foreach (var o in Enumerable.Reverse(_open)) o.Dispose();
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }

    private static async Task Until(Func<bool> done, string what, double seconds = 20)
    {
        var sw = Stopwatch.StartNew();
        while (!done()) { Assert.True(sw.Elapsed.TotalSeconds < seconds, $"This did not happen: {what}"); await Task.Delay(3); }
    }

    private List<LobbyEvent> Events(Lobby lobby)
    {
        if (!_seen.TryGetValue(lobby, out var l)) _seen[lobby] = l = new List<LobbyEvent>();
        while (lobby.TryTake() is { } e) l.Add(e);
        return l;
    }

    /// <summary>A player file with these points (through the record of a run, as they are earned) and this stash.</summary>
    private void Rich(string name, int score = 60, int stash = 0)
    {
        var me = Files.SignIn(name, out string? why);
        Assert.True(me is not null, why);
        var run = Runs.New(99, "fire", 1, Pack) with { Score = new PlayerScore(Fights: score), Stashed = stash };
        Files.AddOnce(me!, RunRecord.Of(run, false, DateTime.UtcNow));
    }
    private (int Points, int Stash) Has(string name) => Files.Find(name) is { } p ? (p.RunPoints, p.StashGold) : (0, 0);

    private async Task<Lobby> Join(HostLobby host, int i, int reached, KeptPlace? back = null)
    {
        var (guest, no) = await GuestLobby.Join(Pack, $"127.0.0.1:{host.Port}", People[i].Name, People[i].School, back: back, places: new PlaceStore(_folder), reached: reached);
        Assert.True(guest is not null, no);
        _open.Add(guest!);
        guest!.Purse = new RunPurse(Files, People[i].Name);
        return guest;
    }

    private async Task<Lobby[]> Party(int players, RoguelikeMode mode, params int[] reached)
    {
        var host = HostLobby.Open(Pack, "Hosty", new DuelChoices { Format = DuelFormat.PvPAlternating, SideSize = 2, PlayerSchool = "fire" }, out string? why, port: 0);
        Assert.True(host is not null, why);
        _open.Add(host!);
        host!.RunSaves = Store;
        host.Purse = new RunPurse(Files, "Hosty");
        host.SetReached(reached.ElementAtOrDefault(0) is > 0 and var r ? r : 5);
        var all = new List<Lobby> { host };
        for (int i = 1; i < players; i++) all.Add(await Join(host, i, reached.ElementAtOrDefault(i) is > 0 and var g ? g : 5));
        host.GoTo(LobbyStep.Roguelike);
        host.SetRoguelike(mode);
        await Until(() => all.All(l => l.State.Roguelike == mode && l.State.People.Count == players), "everybody sees the page");
        return all.ToArray();
    }

    private static async Task Same(Lobby[] all, string what)
    {
        var sw = Stopwatch.StartNew();
        while (true)
        {
            var states = all.Select(ReturnParts.All).ToArray();
            if (states.Distinct().Count() == 1) return;
            Assert.True(sw.Elapsed.TotalSeconds < 20, $"Not the same: {what}; {ReturnParts.Differs(states)}");
            await Task.Delay(5);
        }
    }

    private static Run Mine(Lobby l) => (l.RogueState?.RunOf(l.MyId) ?? l.ContestState?.RunOf(l.MyId))!;

    private static async Task Begin(Lobby[] all, int seed = 4711)
    {
        Assert.Null(((HostLobby)all[0]).StartRoguelike(null, seed));
        await Until(() => all.All(l => l.RogueState is not null || l.ContestState is not null), "every computer has the run");
        await Same(all, "the start");
    }

    // ---- the floor ----

    [Theory]
    [InlineData(RoguelikeMode.Coop)]
    [InlineData(RoguelikeMode.Competitive)]
    public async Task The_floor_is_one_that_everybody_seated_has_reached(RoguelikeMode mode)
    {
        var all = await Party(3, mode, 5, 3, 4);
        var host = (HostLobby)all[0];
        Assert.Equal(1, host.State.StartFloor);
        host.SetStartFloor(4);
        Assert.Equal(1, host.State.StartFloor);
        Assert.EndsWith("Floor 4 is closed: Ben has not reached it.", RunBankText.FloorLine(host.State, mode));
        var everything = host.State with { People = host.State.People.Select(p => p with { Reached = Arcs.All.Count }).ToArray() };
        Assert.DoesNotContain("closed", RunBankText.FloorLine(everything, mode));          // there is no floor after the last
        Assert.Equal("Floor 4 is closed: Ben has not reached it.", host.State.WhyNotFloor(mode, 4));
        Assert.Equal("Floor 5 is closed: Ben and Cy have not reached it.", host.State.WhyNotFloor(mode, 5));
        host.SetStartFloor(3);
        await Until(() => all.All(l => l.State.StartFloor == 3), "everybody sees the floor");

        var dee = await Join(host, 3, reached: 2);
        await Until(() => all.Append(dee).All(l => l.State.StartFloor == 2), "somebody who has not reached it moves it down");
        dee.SetReached(5);
        await Until(() => host.State.WhyNotFloor(mode, 3) is null, "a floor cleared since opens it");

        await Begin(all.Append(dee).ToArray());
        Assert.All(all.Append(dee), l => Assert.Equal((2, Arcs.For(2).StartLevel), (Mine(l).Arc, Mine(l).Level)));
        // The start is the one of a solo run of that seed.
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(mode == RoguelikeMode.Coop ? Runs.New(4711, "fire", 2, Pack) : RunContest.WithPvPRooms(Runs.New(4711, "fire", 2, Pack))),
            System.Text.Json.JsonSerializer.Serialize(Mine(host)));
    }

    public static TheoryData<int, int> Parties() { var d = new TheoryData<int, int>(); for (int f = 1; f <= 5; f++) for (int p = 2; p <= 4; p++) d.Add(f, p); return d; }

    [Theory]
    [MemberData(nameof(Parties))]
    public async Task A_party_starts_on_every_floor_and_gets_into_the_first_fight(int floor, int players)
    {
        var all = await Party(players, RoguelikeMode.Coop);
        ((HostLobby)all[0]).SetStartFloor(floor);
        int seed = Enumerable.Range(1, 500).First(s => Runs.NextNodes(Runs.New(s, "fire", floor, Pack))[0].Kind == EventKind.Duel);
        await Begin(all, seed);
        int room = all[0].RogueState!.LegalNodes()[0].Id;
        foreach (var l in all) l.VotePath(room);
        foreach (var l in all) await Until(() => Events(l).OfType<LobbyEvent.RogueFightStarting>().Any(), $"the fight starts at {l.Me.Name}: {string.Join(" ", Events(l).OfType<LobbyEvent.Closed>().Select(c => c.Why))}");
        await Same(all, "in the fight");
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public async Task A_competitive_run_on_a_later_floor_gets_into_its_first_PvP_duel(int floor)
    {
        var all = await Party(2, RoguelikeMode.Competitive);
        ((HostLobby)all[0]).SetStartFloor(floor);
        await Begin(all);
        foreach (var l in all) l.ReportProgress(RunContest.RoundAfter(floor, 4)!.Value, new PlayerScore(), Mine(l));
        foreach (var l in all) await Until(() => Events(l).OfType<LobbyEvent.RogueFightStarting>().Any(), $"the duel starts at {l.Me.Name}: {string.Join(" ", Events(l).OfType<LobbyEvent.Closed>().Select(c => c.Why))}");
    }

    [Fact]
    public void Every_start_deck_is_one_that_a_guest_takes_and_a_bigger_one_is_not()
    {
        var most = Runs.MostInDeck(Pack);
        foreach (string school in DuelSetup.Schools)
            for (int floor = 1; floor <= 5; floor++)
                Assert.True(DeckRules.IsFine(Pack, Runs.New(1, school, floor, Pack).Deck, most), $"{school} {floor}");
        var deck = Runs.New(1, "fire", 3, Pack).Deck!;
        Assert.False(DeckRules.IsFine(Pack, deck));                       // the rule of an ordinary duel stays
        var full = deck with { Cards = deck.Cards.Select((c, i) => i == 0 ? c with { Copies = c.Copies + most.Cards } : c).ToArray() };
        Assert.False(DeckRules.IsFine(Pack, full, most));
    }

    // ---- the upgrades ----

    [Theory]
    [InlineData(RoguelikeMode.Coop, 2)]
    [InlineData(RoguelikeMode.Coop, 4)]
    [InlineData(RoguelikeMode.Competitive, 3)]
    public async Task Everybody_buys_from_their_own_points_and_pays_once_when_the_run_begins(RoguelikeMode mode, int players)
    {
        Rich("Hosty", 60);
        Rich("Ben", 50, stash: 400);
        var all = await Party(players, mode);
        var (host, ben) = ((HostLobby)all[0], all[1]);
        host.SetStartFloor(2);
        host.SetUpgrades(new(Gear: true));
        await Until(() => ben.State.StartFloor == 2, "the floor");
        ben.SetUpgrades(new(Gear: true, Cards: true, Gold: 200));
        await Until(() => all.All(l => l.State.People.First(p => p.Name == "Ben").Take is { Gold: 200 }), "the choice is with the host");
        Assert.Equal((250, 400), Has("Ben"));                                                                 // nothing before the start

        await Begin(all);
        await Until(() => Has("Ben") == (50, 200) && Has("Hosty") == (200, 0), "both paid");
        Assert.Equal(200, Mine(ben).Gold);
        Assert.Equal(0, Mine(host).Gold);
        await Until(() => all.All(l => l.State.People.All(p => p.Take is null)), "bought for one run only");

        if (mode != RoguelikeMode.Coop) { Assert.Equal(new[] { "gear", "cards", "start" }, Mine(ben).ToPick); return; }
        Assert.Equal(3, Mine(ben) is var run ? RunBank.OpenGear(run, Pack).Count : 0);
        var view = ben.RogueState!.ViewFor(ben.MyId);
        Assert.Equal(RunBank.GearPieces(Runs.New(4711, "ice", 2, Pack), Pack), view.StartGear);
        Assert.Equal(2, view.Rewards.Count);

        // The line goes between the picks: what was paid is still there, and is not paid again.
        string piece = view.StartGear[0];
        ben.TakeGear(piece);
        await Until(() => Mine(ben).ToPick is { Count: 2 }, "the piece is picked");
        Assert.Contains(piece, Mine(ben).GearWorn);
        ben.TakeGear(view.StartGear[1]);                                                                       // one piece only
        var kept = ((GuestLobby)ben).Kept!;
        await Same(all, "after the piece");
        ReturnParts.Cut(ben);
        await Until(() => host.RogueState!.IsLeft(ben.MyId), "the host knows");
        var back = await Join(host, 1, 5, kept);
        await Until(() => back.RogueState is not null, "back");
        all[1] = back;
        await Same(all, "after the return");
        Assert.Equal(new[] { "cards", "start" }, Mine(back).ToPick);
        string kind = back.RogueState!.ViewFor(back.MyId).Rewards[0].PackChoices![0].Kind;
        back.TakePack(kind, CardDestination.MainDeck);
        back.TakeStartPack(CardDestination.Collection);
        await Until(() => Mine(back).ToPick is null, "all is picked");
        await Same(all, "after the packs");
        Assert.Equal((50, 200), Has("Ben"));
        Assert.Equal(Runs.New(4711, "ice", 2, Pack).GearWorn.Count(id => id == view.StartGear[1]), Mine(back).GearWorn.Concat(Mine(back).GearBag).Count(id => id == view.StartGear[1]));
    }

    [Fact]
    public async Task The_host_stops_before_the_picks_and_a_resume_has_them_and_pays_nothing()
    {
        Rich("Hosty");
        Rich("Ben");
        var all = await Party(2, RoguelikeMode.Coop);
        ((HostLobby)all[0]).SetStartFloor(3);
        all[0].SetUpgrades(new(Cards: true));
        all[1].SetUpgrades(new(Gear: true));
        await Until(() => all[0].State.People.All(p => p.Take is not null), "chosen");
        await Begin(all);
        await Until(() => Has("Ben").Points == 200 && Has("Hosty").Points == 200, "paid");
        all[1].Dispose();
        all[0].Dispose();

        var again = await Party(2, RoguelikeMode.Coop, 1, 1);
        again[1].SetUpgrades(new(Cards: true));                                                               // a resume does not sell anything
        await Until(() => again[0].State.People[1].Take is not null, "chosen");
        Assert.Null(((HostLobby)again[0]).ResumeRoguelike(Store));
        await Until(() => again.All(l => l.RogueState is not null), "resumed");
        await Same(again, "after the resume");
        Assert.Equal((3, 200, 200), (Mine(again[1]).Arc, Has("Ben").Points, Has("Hosty").Points));
        Assert.Equal(3, again[1].RogueState!.ViewFor(again[1].MyId).StartGear.Count);
        Assert.Equal(2, again[0].RogueState!.ViewFor(0).Rewards.Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Points_spent_elsewhere_stop_the_start_for_all_and_nobody_pays(bool host)
    {
        Rich("Hosty", 20);
        Rich("Ben", 20);
        var all = await Party(3, RoguelikeMode.Coop);
        all[0].SetUpgrades(new(Gear: true));
        all[1].SetUpgrades(new(Gear: true));
        await Until(() => all[0].State.People.Count(p => p.Take is not null) == 2, "chosen");
        string poor = host ? "Hosty" : "Ben", other = host ? "Ben" : "Hosty";
        Files.Spend(Files.Find(poor)!, new RunUpgrades(Cards: true), 1, out bool paid);
        Assert.True(paid);
        string? why = ((HostLobby)all[0]).StartRoguelike(null, 1);
        if (host) Assert.Equal(RunBankText.YouCanNotPay, why);
        else
        {
            Assert.Null(why);
            await Until(() => Events(all[0]).OfType<LobbyEvent.RogueAborted>().Any(e => e.Why == RunBankText.CanNotPay("Ben")), "the host reads who");
            await Until(() => all.Skip(1).All(l => Events(l).OfType<LobbyEvent.RogueAborted>().Any()), "the others too");
        }
        Assert.All(all, l => Assert.Null(l.RogueState));
        Assert.Equal((0, 100), (Has(poor).Points, Has(other).Points));
    }

    [Fact]
    public async Task Points_of_an_online_run_are_spent_in_solo_and_the_other_way_round()
    {
        // Online earns, solo spends.
        var party = RogueSession.StartCoop(1, 5, Pack, new (int, string, string?)[] { (0, "Hosty", "fire"), (1, "Ben", "ice") });
        var me = Files.SignIn("Hosty", out _)!;
        var view = party.ViewFor(0) with { Phase = RoguePhase.Over, Fell = true };
        view = view with { Me = view.Me with { Score = new PlayerScore(Fights: 20), Stashed = 30 } };
        me = RunBank.Record(Files, me, view);
        RunBank.Record(Files, me, view);                                            // told twice, paid once
        Assert.Equal((100, 30), Has("Hosty"));
        Files.Spend(Files.Find("Hosty")!, new RunUpgrades(Gear: true, Gold: 30), 1, out bool paid);
        Assert.True(paid);
        Assert.Equal((0, 0), Has("Hosty"));
        // Solo earns (Rich is the record of a solo run), online spends.
        Rich("Ben", 20, 50);
        var all = await Party(2, RoguelikeMode.Coop);
        all[1].SetUpgrades(new(Cards: true, Gold: 50));
        await Until(() => all[0].State.People[1].Take is not null, "chosen");
        await Begin(all);
        await Until(() => Has("Ben") == (0, 0), "paid out of what solo earned");
    }

    // ---- the bazaar ----

    [Fact]
    public async Task The_party_bazaar_has_the_stash_the_equip_tick_the_place_of_a_card_and_the_words()
    {
        int seed = 1;
        Run At(string school)
        {
            var run = Runs.New(seed, school, 2, Pack);
            int row = run.Map.Nodes.Min(n => n.Row);
            return run with { Gold = 5000, Stashed = 7, Deck = Runs.StartDeck(Pack, school, 1), Map = run.Map with { Nodes = run.Map.Nodes.Select(n => n.Row == row ? n with { Kind = EventKind.Bazaar } : n).ToArray() } };
        }
        var all = await Party(3, RoguelikeMode.Coop);
        foreach (var (name, school) in People.Take(3)) Assert.True(Store.Save(name, At(school)));
        Assert.Null(((HostLobby)all[0]).ResumeRoguelike(Store));
        await Until(() => all.All(l => l.RogueState is not null), "the run");
        int room = all[0].RogueState!.LegalNodes()[0].Id;
        foreach (var l in all) l.VotePath(room);
        await Until(() => all.All(l => l.RogueState!.Phase == RoguePhase.AtNode), "the bazaar");
        var ben = all[1];
        RogueView View() => ben.RogueState!.ViewFor(ben.MyId);
        async Task Said(string words) { await Until(() => View().Said == words, $"{words} (it says: {View().Said})"); await Same(all, words); }

        ben.PutInStash(50);
        await Said("You put 50 gold in your stash.");
        Assert.Equal((4950, 57, 7), (Mine(ben).Gold, Mine(ben).Stashed, View().StashedBefore));
        ben.PickReward(RogueChoiceKind.Bazaar, "stash:99999");                      // more than the purse holds, and nonsense
        ben.PickReward(RogueChoiceKind.Bazaar, "stash:-5");
        ben.TakeBackStash();
        await Said("You took 50 gold back.");
        Assert.Equal((5000, 7), (Mine(ben).Gold, Mine(ben).Stashed));

        Assert.True(View().Shop!.Spells.Any(o => RunsWouldFit(Mine(ben), o.Spell)), string.Join(" | ", View().Shop!.Spells.Select(o => Runs.WhyStays(Mine(ben), o.Spell, CardDestination.MainDeck, Pack))));
        var offer = View().Shop!.Spells.Select((o, i) => (o, i)).First(x => RunsWouldFit(Mine(ben), x.o.Spell));
        int had = DeckRules.Copies(Mine(ben).Deck!, offer.o.Spell.Id, false);
        ben.BuySpell("flat", offer.i, CardDestination.MainDeck);
        await Said($"You bought {offer.o.Spell.Name}.");
        Assert.Equal(had + 1, DeckRules.Copies(Mine(ben).Deck!, offer.o.Spell.Id, false));

        var gear = View().Shop!.Gear.Select(id => (id, r: Bazaar.WouldReplace(Mine(ben), View().Shop!, Pack, id, true))).ToArray();
        var swap = gear.First(g => g.r is { } r && r.Old.Id != g.id);
        int gold = Mine(ben).Gold;
        ben.BuyGearEquipped(swap.id, sellOld: true);
        await Said($"You bought {swap.r!.New.Name}, put it on and sold {swap.r.Old.Name} for {swap.r.SellPrice} gold.");
        Assert.Contains(swap.id, Mine(ben).GearWorn);
        Assert.DoesNotContain(swap.r.Old.Id, Mine(ben).GearWorn.Concat(Mine(ben).GearBag));
        if (View().Shop!.Gear.Select(id => (id, r: Bazaar.WouldReplace(Mine(ben), View().Shop!, Pack, id, true))).FirstOrDefault(g => g.r is { } r && r.Old.Id != g.id) is { r: not null } keep)
        {
            ben.BuyGearEquipped(keep.id, sellOld: false);
            await Said($"You bought {keep.r.New.Name} and put it on.");
            Assert.Contains(keep.r.Old.Id, Mine(ben).GearBag);
        }
        ben.SellGear(Mine(ben).GearBag.FirstOrDefault() ?? "nothing");
        await Until(() => View().Said.Length > 0, "words");
        Assert.Equal("", all[2].RogueState!.ViewFor(all[2].MyId).Said);             // each has their own

        // It reaches the file with the record of the floor.
        ben.PutInStash(100);
        await Until(() => Mine(ben).Stashed == 107, "stashed");
        var me = Files.SignIn("Ben", out _)!;
        RunBank.Record(Files, me, View() with { Phase = RoguePhase.FloorCleared });
        RunBank.Record(Files, me, View() with { Phase = RoguePhase.FloorCleared });
        Assert.Equal(107, Has("Ben").Stash);
        await Same(all, "at the end");
    }

    private static bool RunsWouldFit(Run run, Spell card) => Runs.WhyStays(run, card, CardDestination.MainDeck, Pack) is null;
}
