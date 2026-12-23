using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests;

/// <summary>[task 7.7, user 2026-12-21: "a player should be able to reconnect if disconnected and maintain their spot"] Co-op, over real loopback sockets, with lines that are really cut. "The same" is the whole state of
/// the session, every private field, on every computer (<see cref="ReturnParts.All"/>).</summary>
[Collection(Alone.Name)]
public sealed class RogueCoopReturnTests : IDisposable
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private static readonly DuelStep.DuelOver Won = new(Winner: 0, Rounds: 1, Fled: false) { Before = null!, After = null! };
    private static readonly (string Name, string School)[] People = { ("Hosty", "fire"), ("Ben", "ice"), ("Cy", "life"), ("Dee", "storm") };
    private readonly List<IDisposable> _open = new();
    private readonly Dictionary<Lobby, List<LobbyEvent>> _seen = new();
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "wd-coop-return-" + Guid.NewGuid().ToString("N"));
    private RunStore Store => new(_folder);
    private PlaceStore Places => new(_folder);

    public void Dispose()
    {
        foreach (var o in Enumerable.Reverse(_open)) o.Dispose();
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }

    private static async Task Until(Func<bool> done, string what, double seconds = 30)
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

    private int Fights(Lobby l) => Events(l).OfType<LobbyEvent.RogueFightStarting>().Count();

    /// <summary>A run whose first rooms are all of this kind (a question mark: a story).</summary>
    private static Run First(string school, EventKind kind)
    {
        for (int seed = 4711; ; seed++)
        {
            var run = Runs.New(seed, school, 1, Pack);
            int row = run.Map.Nodes.Min(n => n.Row);
            run = run with { Gold = 5000, Map = run.Map with { Nodes = run.Map.Nodes.Select(n => n.Row == row ? n with { Kind = kind } : n).ToArray() } };
            if (kind != EventKind.Mystery || run.Map.Nodes.Where(n => n.Row == row).All(n => Mystery.Roll(run, n).Kind == MysteryKind.Story)) return run;
        }
    }

    private static Run BeforeTheBoss(string school, int floor)
    {
        var run = Runs.New(4711, school, floor, Pack);
        var boss = run.Map.Nodes.Single(n => n.Kind == EventKind.Boss);
        var last = run.Map.Nodes.First(n => n.Next.Contains(boss.Id));
        return run with { Health = 7, Mana = 1, At = last.Id, Done = new[] { last.Id }, Deck = Runs.New(4711, school, 1, Pack).Deck };
    }

    private async Task<Lobby> Join(HostLobby host, string name, string? school = null, KeptPlace? back = null, int? port = null)
    {
        var (guest, no) = await GuestLobby.Join(Pack, $"127.0.0.1:{port ?? host.Port}", name, school, back: back, places: Places);
        Assert.True(guest is not null, no);
        _open.Add(guest!);
        return guest!;
    }

    private async Task<Lobby[]> Start(int players, Func<string, Run>? runOf = null, Func<HostLobby, int, int>? portOf = null, byte[]? pool = null, bool resume = false)
    {
        if (runOf is not null) foreach (var (name, school) in People.Take(players)) Assert.True(Store.Save(name, runOf(school)));
        var host = HostLobby.Open(Pack, "Hosty", new DuelChoices { Format = DuelFormat.PvPAlternating, SideSize = 2, PlayerSchool = "fire" }, out string? why, port: 0);
        Assert.True(host is not null, why);
        _open.Add(host!);
        host!.RunSaves = Store;
        var all = new List<Lobby> { host };
        for (int i = 1; i < players; i++) all.Add(await Join(host, People[i].Name, People[i].School, port: portOf?.Invoke(host, i)));
        host.GoTo(LobbyStep.Roguelike);
        host.SetRoguelike(RoguelikeMode.Coop);
        await Until(() => all.All(l => l.State.Roguelike == RoguelikeMode.Coop), "everybody sees the co-op page");
        Assert.Null(runOf is null && !resume ? host.StartRoguelike(pool, seed: 4711) : host.ResumeRoguelike(Store, pool));
        await Until(() => all.All(l => l.RogueState is not null), "every computer has the run");
        return all.ToArray();
    }

    private static async Task Same(Lobby[] all, string what, RoguePhase? phase = null)
    {
        var sw = Stopwatch.StartNew();
        while (true)
        {
            // The phase first: a host that goes on between the two looks must not count as everybody being there.
            bool there = phase is null || all[0].RogueState!.Phase == phase;
            var states = all.Select(ReturnParts.All).ToArray();
            if (states.Distinct().Count() == 1 && there) return;
            Assert.True(sw.Elapsed.TotalSeconds < 20, $"Not the same: {what}; {string.Join(" ", all.Select(l => l.RogueState!.Phase))}; {ReturnParts.Differs(states)}");
            await Task.Delay(5);
        }
    }

    private static async Task Lost(Lobby gone, params Lobby[] rest)
    {
        int id = gone.MyId;
        ReturnParts.Cut(gone);
        await Until(() => rest.All(l => l.RogueState!.IsLeft(id) && l.State.People.All(p => p.Id != id)), "the others know");
    }

    /// <summary>The same player at the same computer: the lobby object is a new one, the place is the kept one.</summary>
    private async Task<Lobby> Back(Lobby host, Lobby gone, KeptPlace? place = null)
    {
        var kept = place ?? ((GuestLobby)gone).Kept;
        Assert.NotNull(kept);
        var back = (GuestLobby)await Join((HostLobby)host, kept!.Player, back: kept);
        Assert.True(back.IsBack);
        await Until(() => Events(back).OfType<LobbyEvent.RogueReturned>().Count() == 1, "the run is there again");
        return back;
    }

    /// <summary>Those who have a seat in the fight that is on end it as won.</summary>
    private async Task Fight(Lobby[] seated, Dictionary<Lobby, int> had)
    {
        await PastThePage.IfThere(seated);
        foreach (var l in seated)
        {
            await Until(() => Fights(l) > had.GetValueOrDefault(l), $"the fight starts at {l.Me.Name}; {string.Join(" | ", Events(l).TakeLast(6).Select(e => e is LobbyEvent.Closed c ? c.Why : e.GetType().Name))}; {l.RogueState!.Phase} {l.RogueState.FightingAt}", 5);
            had[l] = had.GetValueOrDefault(l) + 1;
            Events(l).OfType<LobbyEvent.RogueFightStarting>().Last().Session.Dispose();
        }
        foreach (var l in seated) l.RogueDone(Won);
    }

    /// <summary>Everybody walks on: one room, with its fights and its leaving; a cleared floor is left too.</summary>
    private async Task Step(Lobby[] all)
    {
        await Same(all, "before a step");
        if (all[0].RogueState!.Phase == RoguePhase.FloorCleared)
        {
            foreach (var l in all) l.NextFloor();
            await Same(all, "the next floor", RoguePhase.Choosing);
            return;
        }
        var had = all.ToDictionary(l => l, Fights);
        int room = all[0].RogueState!.LegalNodes()[0].Id;
        foreach (var l in all) l.VotePath(room);
        await Until(() => all.All(l => l.RogueState!.Phase != RoguePhase.Choosing), "the party is in the room");
        while (all[0].RogueState!.Phase is RoguePhase.Fighting or RoguePhase.BeforeFight) await Fight(all, had);
        if (all[0].RogueState!.Phase == RoguePhase.AtNode) await Leave(all);
        await Same(all, "after a step");
    }

    private static async Task Leave(Lobby[] all)
    {
        await Same(all, "in the room", RoguePhase.AtNode);
        foreach (var l in all) l.LeaveNode();
        await Same(all, "the room is left", RoguePhase.Choosing);
    }

    public static IEnumerable<object[]> Rooms() =>
        from kind in new[] { EventKind.Treasure, EventKind.Bazaar, EventKind.Mystery, EventKind.Campfire }
        from players in kind == EventKind.Bazaar ? new[] { 2, 3, 4 } : new[] { 3 }
        select new object[] { kind, players };

    /// <summary>In a room: things were bought and picked before and while Ben was away; he is back at the same open choices, takes his own, and the party waits for him and goes on with him.</summary>
    [Theory]
    [MemberData(nameof(Rooms))]
    public async Task Back_in_a_room(EventKind kind, int players)
    {
        var all = await Start(players, s => kind == EventKind.Treasure ? Rich(First(s, kind)) : First(s, kind));          // there is no gear for a room of level 1
        static Run Rich(Run run) => run with { Level = 30, Map = run.Map with { Nodes = run.Map.Nodes.Select(n => n with { Level = 30 }).ToArray() } };
        int room = all[0].RogueState!.LegalNodes()[0].Id;
        foreach (var l in all) l.VotePath(room);
        await Same(all, "in the room", RoguePhase.AtNode);
        Do(all[1]);
        if (kind is EventKind.Treasure or EventKind.Campfire) await Until(() => all[0].RogueState!.ViewFor(all[1].MyId).Took.Count > 0, "his choice reached the host");
        await Lost(all[1], all.Where(l => l != all[1]).ToArray());
        Do(all[0]);
        all[1] = await Back(all[0], all[1]);
        await Same(all, "back", RoguePhase.AtNode);
        Assert.False(all[0].RogueState!.IsLeft(all[1].MyId));
        var mine = all[1].RogueState!.ViewFor(all[1].MyId);
        if (kind == EventKind.Treasure) Assert.Equal(new[] { mine.Chest!.GearPicks[0] }, mine.Took);
        if (kind == EventKind.Campfire) Assert.Equal(new[] { "strengthen" }, mine.Took);
        Do(all[1]);
        foreach (var l in all.Where(l => l != all[1])) l.LeaveNode();
        await Until(() => all[1].RogueState!.ViewFor(0).WaitingFor.SequenceEqual(new[] { "Ben" }), "the others wait for him again");
        Assert.Equal(RoguePhase.AtNode, all[0].RogueState!.Phase);
        all[1].LeaveNode();
        await Same(all, "on the road", RoguePhase.Choosing);
        for (int i = 0; i < 4; i++) await Step(all);

        void Do(Lobby l)
        {
            var v = l.RogueState!.ViewFor(l.MyId);
            switch (kind)
            {
                case EventKind.Treasure:
                    if (v.Chest!.GearPicks.Count > 0) l.TakeGear(v.Chest.GearPicks[0]);
                    if (v.Rewards.Count > 0) l.TakeChestCard(v.Rewards[0].Cards[0].Id, CardDestination.Collection);
                    break;
                case EventKind.Bazaar: l.BuySpell("school", 0); l.RerollShop(); l.FillBottle(); break;
                case EventKind.Mystery: l.ChooseStory(0); break;
                default: l.Campfire(strengthen: true); break;
            }
        }
    }

    /// <summary>On the map with votes in, and with the picks of the last fight open: the votes, the picks taken and the picks left are the same for him; the party waits for his vote again.</summary>
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task Back_on_the_map_with_votes_and_card_picks_open(int players)
    {
        var all = await Start(players, s => First(s, EventKind.Duel));
        await Step(all);
        Assert.NotEmpty(all[0].RogueState!.ViewFor(all[1].MyId).Rewards);
        await Lost(all[1], all.Where(l => l != all[1]).ToArray());
        all[0].TakeReward(all[0].RogueState!.ViewFor(0).Rewards[0].Cards[0].Id, CardDestination.Collection);
        int room = all[0].RogueState!.LegalNodes()[0].Id;
        if (players == 4) { all[2].VotePath(room); await Until(() => all[0].RogueState!.ViewFor(0).Votes.Count == 1, "a vote is in"); }
        all[1] = await Back(all[0], all[1]);
        await Same(all, "back", RoguePhase.Choosing);
        var mine = all[1].RogueState!.ViewFor(all[1].MyId);
        Assert.Equal(players == 4 ? 1 : 0, mine.Votes.Count);
        Assert.Equal(0, mine.RewardsTaken);
        Assert.Equal(1, all[1].RogueState!.ViewFor(0).RewardsTaken);
        all[1].TakeReward(mine.Rewards[0].Cards[0].Id, CardDestination.Collection);
        await Until(() => all.All(l => l.RogueState!.ViewFor(all[1].MyId).RewardsTaken == 1), "his pick is in everywhere");
        foreach (var l in all.Where(l => l != all[1])) l.VotePath(room);
        await Task.Delay(100);
        Assert.Equal(RoguePhase.Choosing, all[0].RogueState!.Phase);          // CONTROL: he is asked
        for (int i = 0; i < 3; i++) await Step(all);
    }

    /// <summary>On the page of the cleared floor; and a floor cleared while he was away. The next floor is the same for all, and each floor is written into his file once.</summary>
    [Theory]
    [InlineData(false, 3)]
    [InlineData(true, 3)]
    [InlineData(true, 2)]
    public async Task Back_on_a_cleared_floor(bool goneBefore, int players)
    {
        var all = await Start(players, s => BeforeTheBoss(s, 1));
        var file = new PlayerStore(Path.Combine(_folder, "ben"));
        var ben = file.SignIn("Ben", out _)!;
        var rest = all.Where(l => l != all[1]).ToArray();
        if (goneBefore)
        {
            await Lost(all[1], rest);
            await Step(rest);
        }
        else
        {
            await Step(all);
            ben = RunBank.Record(file, ben, all[1].RogueState!.ViewFor(all[1].MyId));
            await Lost(all[1], rest);
            all[0].NextFloor();
        }
        all[1] = await Back(all[0], all[1]);
        await Same(all, "back", RoguePhase.FloorCleared);
        ben = RunBank.Record(file, all[1].RecordLocalRunBadges(file, ben, Pack), Events(all[1]).OfType<LobbyEvent.RogueReturned>().Single().View);
        Assert.Equal(1, ben.RogueFloorsCleared);
        await Step(all);
        Assert.Equal(2, all[1].RogueState!.Arc);
        ben = RunBank.Record(file, ben, all[1].RogueState!.ViewFor(all[1].MyId));
        Assert.Single(ben.Runs);
        for (int i = 0; i < 3; i++) await Step(all);
    }

    /// <summary>During a fight: he has his seat in it again (what happens in the fight itself: <see cref="RogueFightReturnTests"/>), its result is also his, and he has his seat in the next fight.</summary>
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public async Task Back_during_a_fight(int players)
    {
        var all = await Start(players, s => First(s, EventKind.Duel));
        var had = all.ToDictionary(l => l, Fights);
        int room = all[0].RogueState!.LegalNodes()[0].Id;
        foreach (var l in all) l.VotePath(room);
        await Until(() => all.All(l => Fights(l) == 1), "the fight");
        var rest = all.Where(l => l != all[1]).ToArray();
        await Lost(all[1], rest);
        all[1] = await Back(all[0], all[1]);
        await Until(() => Fights(all[1]) == 1, "he is in the fight");
        Assert.Equal("Ben", Events(all[1]).OfType<LobbyEvent.RogueFightStarting>().Single() is var f ? f.Plan.At(f.Own).Person : null);
        Assert.Empty(Events(all[1]).OfType<LobbyEvent.Watching>());
        await Same(all, "in the fight", RoguePhase.Fighting);
        if (players == 3)          // a quick friend is done first and picks at once: that waits everywhere for the result of the fight
        {
            all[2].RogueDone(Won);
            all[2].TakeReward(all[2].RogueState!.ViewFor(all[2].MyId).Rewards[0].Cards[0].Id, CardDestination.Collection);
            await Task.Delay(50);
            await Fight(new[] { all[0], all[1] }, had);
        }
        else await Fight(all, had);
        await Same(all, "after the fight", RoguePhase.Choosing);
        Assert.NotEmpty(all[1].RogueState!.ViewFor(all[1].MyId).Rewards);
        for (int i = 0; i < 4; i++) await Step(all);
    }

    /// <summary>Ben was the only friend of the host: alone in the fight the host still chooses every turn, only Ben's wizard is played by the computer. (The host's game passed for them to the end of the fight.)</summary>
    [Fact]
    public async Task The_host_who_is_left_alone_in_a_fight_still_chooses()
    {
        var all = await Start(2, s => First(s, EventKind.Duel));
        int room = all[0].RogueState!.LegalNodes()[0].Id;
        foreach (var l in all) l.VotePath(room);
        await Until(() => all.All(l => Fights(l) == 1), "the fight");
        var duel = Events(all[0]).OfType<LobbyEvent.RogueFightStarting>().Single().Session;
        async Task MyTurn()
        {
            await Until(() =>
            {
                while (!duel.IsChoosing && duel.TryTake() is { } step) duel.Finished(step);
                if (duel.TryTake() is { } prompt) duel.Finished(prompt);
                return duel.IsChoosing;
            }, "the host may choose");
        }
        await MyTurn();
        ((HostLobby)all[0]).FightWaits = TimeSpan.FromMilliseconds(100);
        await Lost(all[1], all[0]);
        await Task.Delay(300);
        await MyTurn();
        int Moves() => duel.Record("", "").Moves.Count(m => m.Choice is not null);
        Assert.Equal(0, Moves());                                                   // nobody passed for them
        Assert.True(duel.Pass().Accepted);
        await Until(() => Moves() == 1, "their own pass counts");                  // CONTROL: the host's game locks it in, with nobody else there
        await MyTurn();
        await Task.Delay(300);
        Assert.Equal(1, Moves());
    }

    /// <summary>In a dungeon: he comes back in the first or the second of its three fights, and stands in it and in the ones after it.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Back_in_a_dungeon(int fight)
    {
        var all = await Start(3, s => First(s, EventKind.Dungeon));
        var had = all.ToDictionary(l => l, Fights);
        int room = all[0].RogueState!.LegalNodes()[0].Id;
        foreach (var l in all) l.VotePath(room);
        await PastThePage.Fight(all);
        await Until(() => all.All(l => Fights(l) == 1), "the first fight");
        var rest = new[] { all[0], all[2] };
        await Lost(all[1], rest);
        for (int i = 1; i < fight; i++) await Fight(rest, had);
        await PastThePage.IfThere(rest);
        await Until(() => rest.All(l => Fights(l) == fight), "the others fight");
        all[1] = await Back(all[0], all[1]);
        await Same(all, "in the dungeon", RoguePhase.Fighting);
        Assert.Equal(fight, all[1].RogueState!.DungeonFightNumber);
        await Fight(all, had);
        while (all[0].RogueState!.Phase is RoguePhase.Fighting or RoguePhase.BeforeFight) await Fight(all, had);
        Assert.Equal(4 - fight, Fights(all[1]));
        await Same(all, "the prize", RoguePhase.AtNode);
        await Leave(all);
        for (int i = 0; i < 2; i++) await Step(all);
    }

    /// <summary>Two returns one after the other, and two who are away at the same time, on a run with a pool file of its own.</summary>
    [Fact]
    public async Task Twice_and_two_at_once()
    {
        var all = await Start(4, pool: SampleContent.DefaultRoguePoolBytes);
        foreach (var l in all) l.TakeStartPack(CardDestination.Collection);
        for (int i = 0; i < 2; i++)
        {
            await Same(all, "before");
            await Lost(all[1], all[0], all[2], all[3]);
            await Step(new[] { all[0], all[2], all[3] });
            all[1] = await Back(all[0], all[1]);
            Assert.NotSame(Pack, all[1].RunCards);
            await Same(all, "back");
        }
        await Lost(all[1], all[0], all[2], all[3]);
        await Lost(all[3], all[0], all[2]);
        await Step(new[] { all[0], all[2] });
        all[3] = await Back(all[0], all[3]);
        await Step(new[] { all[0], all[2], all[3] });
        all[1] = await Back(all[0], all[1]);
        await Same(all, "both are back");
        for (int i = 0; i < 3; i++) await Step(all);
    }

    /// <summary>He left on purpose; the place is taken from the file, as after a restart of the game; and the run goes to its end, which takes the file away.</summary>
    [Fact]
    public async Task Back_after_a_restart_and_to_the_end()
    {
        var all = await Start(3, s => BeforeTheBoss(s, 5));
        int id = all[1].MyId;
        var seat = all[1].Me.Place;
        all[1].Dispose();
        await Until(() => all[0].RogueState!.IsLeft(id), "he left");
        var newcomer = await Join((HostLobby)all[0], "Newcomer");          // sits down on the free place
        Assert.Equal(seat, newcomer.Me.Place);
        var kept = Places.Find("ben");
        Assert.NotNull(kept);
        Assert.Equal(("Ben", "Hosty", all[0].RogueState!.Run), (kept!.Player, kept.Host, kept.Run));
        Assert.Null(Places.Find("Nobody"));
        all[1] = await Back(all[0], all[1], kept);
        await Same(all, "back");
        Assert.Equal((id, "Ben", seat, "ice"), (all[1].MyId, all[1].Me.Name, all[1].Me.Place, all[1].Me.School));
        await Until(() => new[] { all[0], all[2] }.All(l => Events(l).Contains(new LobbyEvent.News("Ben is back."))), "the others hear it");
        Assert.DoesNotContain(new LobbyEvent.News("Ben joined."), Events(all[2]).SkipWhile(e => !e.Equals(new LobbyEvent.News("Ben left."))));
        Assert.NotNull(Places.Find("Ben"));
        await Step(all);
        Assert.Equal((RoguePhase.Over, true), (all[1].RogueState!.Phase, all[1].RogueState!.Cleared));
        Assert.Null(Places.Find("Ben"));
    }

    /// <summary>The run ended while he was away: he sees the end and is paid for it, and the place is forgotten.</summary>
    [Fact]
    public async Task Back_when_the_run_is_over()
    {
        var all = await Start(3, s => BeforeTheBoss(s, 5));
        var rest = new[] { all[0], all[2] };
        await Lost(all[1], rest);
        await Step(rest);
        Assert.NotNull(Places.Find("Ben"));
        all[1] = await Back(all[0], all[1]);
        await Until(() => Events(all[1]).OfType<LobbyEvent.RogueRunOver>().Any(), "the end");
        await Same(all, "over", RoguePhase.Over);
        var store = new PlayerStore(Path.Combine(_folder, "ben"));
        Assert.Single(RunBank.Record(store, store.SignIn("Ben", out _)!, Events(all[1]).OfType<LobbyEvent.RogueRunOver>().Single().View).Runs);
        Assert.Null(Places.Find("Ben"));
    }

    /// <summary>His name, a wrong secret and the secret of somebody else give nothing: whoever comes with them is somebody new. When he comes himself he has his id, name and seat, and the other one goes.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("wrong")]
    [InlineData("other")]
    public async Task Nobody_else_gets_the_place(string? secret)
    {
        var all = await Start(3, s => First(s, EventKind.Campfire));
        int id = all[1].MyId;
        var seat = all[1].Me.Place;
        var kept = ((GuestLobby)all[1]).Kept!;
        string? sent = secret == "wrong" ? kept.Secret[..^1] + (kept.Secret[^1] == '0' ? '1' : '0') : secret == "other" ? ((GuestLobby)all[2]).Kept!.Secret : null;
        Assert.NotEqual(kept.Secret, ((GuestLobby)all[2]).Kept!.Secret);
        await Lost(all[1], all[0], all[2]);
        var thief = (GuestLobby)await Join((HostLobby)all[0], "Ben", back: sent is null ? null : With(kept, sent));
        await Task.Delay(100);
        Assert.False(thief.IsBack);
        Assert.NotEqual(id, thief.MyId);
        Assert.Null(thief.RogueState);
        Assert.Null(thief.Kept);
        Assert.True(all[0].RogueState!.IsLeft(id));
        Assert.False(all[2].RogueState!.IsLeft(all[2].MyId));

        all[1] = await Back(all[0], all[1], kept);
        await Same(all, "back");
        Assert.Equal((id, "Ben", seat), (all[1].MyId, all[1].Me.Name, all[1].Me.Place));
        await Until(() => Events(thief).OfType<LobbyEvent.Closed>().Any(), "the other one goes");
        Assert.True(Events(thief).OfType<LobbyEvent.Closed>().Single().ByHost);
        Assert.Single(all[0].State.People, p => p.Name == "Ben");
        await Step(all);
    }

    private static KeptPlace With(KeptPlace place, string secret, string? address = null) =>
        new() { Address = address ?? place.Address, Run = place.Run, Secret = secret, Player = place.Player, Host = place.Host, SinceUtc = DateTime.UtcNow };

    /// <summary>Ben's deck with one card less, and a sale: two things he does while the line is dead.</summary>
    private static Deck EditAndSell(Lobby ben)
    {
        var deck = ben.RogueState!.RunOf(ben.MyId).Deck!;
        deck = deck with { Cards = deck.Cards.Skip(1).ToArray() };
        ben.EditDeck(deck);
        ben.SellGear("gear.nobody-has");
        return deck;
    }

    private static string[] MainOf(Lobby l, int player) => l.RogueState!.RunOf(player).Deck!.Cards.Select(c => $"{c.SpellId} {c.Copies}").Order(StringComparer.Ordinal).ToArray();

    /// <summary>[2026-12-22] The line is dead and nobody hung up yet. The game says so, takes nothing more, and after the return the change of the deck goes out again; the sale does not, and Ben is told.</summary>
    [Fact]
    public async Task What_was_done_on_a_dead_line_is_not_lost_without_a_word()
    {
        SilentLine? line = null;
        var all = await Start(2, s => First(s, EventKind.Campfire), (host, _) => { _open.Add(line = new SilentLine(host.Port)); return line.Port; });
        var ben = (GuestLobby)all[1];
        int id = ben.MyId;
        var kept = ben.Kept!;
        ben.SellGear("gear.first");
        await Until(() => ben.Lost!.Answered == 1 && ben.Lost.Open.Count == 0, "CONTROL: the host answers");
        Assert.Null(ben.NotSentYet);

        line!.GoSilent();
        var deck = EditAndSell(ben);
        Assert.Null(ben.NotSentYet);                                    // a moment is nothing to speak of
        await Until(() => ben.NotSentYet is not null, "it says that it is not sent yet", 4);
        ben.SellGear("gear.later");
        ben.EquipGear("gear.later");
        Assert.Equal(2, ben.Lost!.Open.Count);                          // the clicks after that are not taken

        ReturnParts.Cut(ben);
        await Until(() => Events(ben).OfType<LobbyEvent.Closed>().Any(), "the line is lost");
        Assert.Null(ben.NotSentYet);                                    // the page of a lost line says the rest
        var lost = ben.Lost!;
        all[1] = await Back(all[0], ben, With(kept, kept.Secret, $"127.0.0.1:{((HostLobby)all[0]).Port}"));
        Assert.NotEqual(MainOf(all[0], id).Length, deck.Cards.Count);    // CONTROL: the host never heard of it
        Assert.Equal(new[] { new OpenChoice(RogueChoiceKind.Bazaar, RogueSession.BazaarSellGear + "gear.nobody-has") }, ((GuestLobby)all[1]).TakeUp(lost));
        await Until(() => all.All(l => MainOf(l, id).SequenceEqual(deck.Cards.Select(c => $"{c.SpellId} {c.Copies}").Order(StringComparer.Ordinal))), "the deck is changed on both computers");
        await Same(all, "after the return");
        await Step(all);
    }

    /// <summary>[2026-12-22] The host heard it all and only the answer was lost: nothing is done twice and nothing is said.</summary>
    [Fact]
    public async Task What_the_host_did_hear_is_not_sent_again()
    {
        SilentLine? line = null;
        var all = await Start(2, s => First(s, EventKind.Campfire), (host, _) => { _open.Add(line = new SilentLine(host.Port)); return line.Port; });
        var ben = (GuestLobby)all[1];
        int id = ben.MyId;
        var kept = ben.Kept!;
        line!.HostGoesSilent();
        var deck = EditAndSell(ben);
        await Until(() => MainOf(all[0], id).Length == deck.Cards.Count, "the host heard it");
        await Task.Delay(100);
        ReturnParts.Cut(ben);
        var lost = ben.Lost!;
        Assert.Equal(2, lost.Open.Count);
        all[1] = await Back(all[0], ben, With(kept, kept.Secret, $"127.0.0.1:{((HostLobby)all[0]).Port}"));
        Assert.Empty(((GuestLobby)all[1]).TakeUp(lost));
        Assert.Empty(((GuestLobby)all[1]).Lost!.Open);
        await Same(all, "after the return");
        await Step(all);
    }

    /// <summary>The host still thinks that the old line lives (it fell silent and nobody hung up): the right secret closes it and takes over at once. Nobody's secret goes to anybody else.</summary>
    [Fact]
    public async Task The_old_line_is_not_dead_yet()
    {
        var lines = new List<SilentLine>();
        var all = await Start(3, s => First(s, EventKind.Campfire), (host, _) => { lines.Add(new SilentLine(host.Port)); _open.Add(lines[^1]); return lines[^1].Port; });
        int id = all[1].MyId;
        var kept = ((GuestLobby)all[1]).Kept!;
        lines[0].GoSilent();
        ReturnParts.Cut(all[1]);
        await Task.Delay(200);
        Assert.Contains(all[0].State.People, p => p.Id == id);          // CONTROL: the host has not noticed
        var clock = Stopwatch.StartNew();
        all[1] = await Back(all[0], all[1], With(kept, kept.Secret, $"127.0.0.1:{((HostLobby)all[0]).Port}"));
        Assert.True(clock.Elapsed.TotalSeconds < 10, "it did not wait for the silence limit");
        await Same(all, "back");
        await Step(all);
        Assert.DoesNotContain(kept.Secret, lines[1].FromHost);
        Assert.Contains(((GuestLobby)all[2]).Kept!.Secret, lines[1].FromHost);          // CONTROL: this is where it would be seen
    }

    /// <summary>The host's game was opened again and the saved run goes on in a new lobby: an old place is worth nothing there, he joins as anybody. The newer place is not touched by that.</summary>
    [Fact]
    public async Task An_old_place_after_the_host_resumed()
    {
        var all = await Start(2, s => First(s, EventKind.Campfire));
        await Step(all);
        var kept = ((GuestLobby)all[1]).Kept!;
        await Lost(all[1], all[0]);
        all[0].Dispose();
        var again = await Start(2, resume: true);          // the same two in a new lobby
        var newer = ((GuestLobby)again[1]).Kept!;
        Assert.NotEqual(kept.Secret, newer.Secret);
        Assert.Equal(newer.Secret, Places.Find("Ben")!.Secret);
        await Lost(again[1], again[0]);
        var old = (GuestLobby)await Join((HostLobby)again[0], "Ben", back: kept);
        await Task.Delay(100);
        Assert.False(old.IsBack);
        Assert.Null(old.RogueState);
        Assert.Equal(newer.Secret, Places.Find("Ben")!.Secret);
        again[1] = await Back(again[0], again[1]);
        await Same(again, "back with the new one");
        await Step(again);
    }

    /// <summary>The host's game is not open any more: it says so and the place is forgotten. A host who closes the lobby takes it away too.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_host_is_gone(bool closes)
    {
        var all = await Start(2);
        var kept = ((GuestLobby)all[1]).Kept!;
        if (!closes) await Lost(all[1], all[0]);
        Assert.NotNull(Places.Find("Ben"));
        all[0].Dispose();
        if (!closes)
        {
            var (none, why) = await GuestLobby.Join(Pack, kept.Address, "Ben", null, back: kept, places: Places);
            Assert.Null(none);
            Assert.Contains("over", why);
        }
        else await Until(() => Events(all[1]).OfType<LobbyEvent.Closed>().Any(), "closed");
        Assert.Null(Places.Find("Ben"));
    }

    /// <summary>A file that was tampered with, is too old or belongs to somebody else is no place.</summary>
    [Fact]
    public void A_bad_file_is_no_place()
    {
        KeptPlace Place(double days) => new() { Address = "25.1.2.3", Run = 1, Secret = "AB", Player = "Ben", Host = "Hosty", SinceUtc = DateTime.UtcNow.AddDays(-days) };
        Places.Save(Place(0.9));
        Assert.Equal("AB", Places.Find("Ben")!.Secret);
        string path = Directory.GetFiles(_folder, "place-*.json").Single(), good = File.ReadAllText(path);
        foreach (string text in new[] { "", "null", "{", "[]", "{\"Secret\":null}", good.Replace("25.1.2.3", "a b"), good.Replace("Ben", "Bob") })
        {
            File.WriteAllText(path, text);
            Assert.Null(Places.Find("Ben"));
        }
        Places.Save(Place(1.1));
        Assert.Null(Places.Find("Ben"));
        Assert.DoesNotContain("AB", Place(0).ToString());
    }

    /// <summary>A hello or a return that makes no sense crashes nobody and gives nothing.</summary>
    [Fact]
    public async Task Broken_messages()
    {
        var all = await Start(2, s => First(s, EventKind.Campfire));
        await Lost(all[1], all[0]);
        foreach (string place in new[] { "\"\"", "\"x\"", $"\"{new string('A', 100_000)}\"", "null" })
        {
            using var raw = new TcpClient();
            await raw.ConnectAsync(IPAddress.Loopback, ((HostLobby)all[0]).Port);
            await raw.GetStream().WriteAsync(System.Text.Encoding.UTF8.GetBytes($"{{\"t\":\"hello\",\"stamp\":\"{GameStamp.Value}\",\"name\":\"Ben\",\"place\":{place}}}\n"));
            var line = await new StreamReader(raw.GetStream()).ReadLineAsync();
            Assert.Contains("welcome", line);
            Assert.DoesNotContain("\"back\":true", line);
            raw.Client.LingerState = new LingerOption(true, 0);
            raw.Close();
            await Until(() => all[0].State.People.Count == 1, "gone again");
        }

        foreach (string state in new[] { "{}", "null", "[1]", "{\"players\":[null]}", "{\"mode\":\"Coop\",\"players\":[{\"id\":1,\"name\":\"Ben\"}],\"past\":[null]}", "{\"mode\":\"Competitive\",\"players\":[],\"contest\":{\"members\":[{\"id\":1}]}}" })
        {
            var door = new TcpListener(IPAddress.Loopback, 0);
            door.Start();
            var fake = Task.Run(async () =>
            {
                using var client = await door.AcceptTcpClientAsync();
                var reader = new StreamReader(client.GetStream());
                await reader.ReadLineAsync();
                var lobby = all[0].State with { People = new[] { all[0].State.People[0], new LobbyPerson(1, "Ben", "ice", new Seat(1, 0), false, false) } };
                var chunks = RoguePoolChunks.Make(5, System.Text.Encoding.UTF8.GetBytes(state));
                foreach (var m in chunks.Cast<NetMessage>().Prepend(new NetMessage.Welcome(1, lobby, Back: true)).Append(new NetMessage.RogueReturn(5, null, 0, chunks.Count)))
                    await client.GetStream().WriteAsync(m.ToLine());
                await reader.ReadToEndAsync();
            });
            var (guest, _) = await GuestLobby.Join(Pack, $"127.0.0.1:{((IPEndPoint)door.LocalEndpoint).Port}", "Ben", null, back: new KeptPlace { Secret = "x", Player = "Ben", Host = "Hosty" }, places: Places);
            _open.Add(guest!);
            await Until(() => Events(guest!).OfType<LobbyEvent.Closed>().Any(), $"the line is closed after {state}");
            Assert.Contains("run", Events(guest!).OfType<LobbyEvent.Closed>().Single().Why);
            Assert.Empty(Events(guest!).OfType<LobbyEvent.RogueReturned>());
            await fake;
            door.Stop();
        }
    }

    /// <summary>The longest run: a return on floor 5. The state still comes at once, and the run goes to its end.</summary>
    [Fact]
    public async Task A_whole_run_and_then_back()
    {
        var all = await Start(2);
        while (all[0].RogueState! is not { Arc: 5, Phase: RoguePhase.Choosing } || all[0].RogueState!.LegalNodes()[0].Row < 4) await Step(all);
        await Lost(all[1], all[0]);
        var clock = Stopwatch.StartNew();
        all[1] = await Back(all[0], all[1]);
        await Same(all, "back on floor 5");
        Assert.True(clock.Elapsed.TotalSeconds < 10, $"it took {clock.Elapsed.TotalSeconds:0.0} s");
        while (all[0].RogueState!.Phase != RoguePhase.Over) await Step(all);
    }
}
