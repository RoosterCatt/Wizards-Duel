using System.Diagnostics;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests;

/// <summary>[task 7.2, N-q20] A co-op run goes on past a floor's boss: the whole party together, over real loopback sockets.</summary>
[Collection(Alone.Name)]
public sealed class RogueCoopFloorTests : IDisposable
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private static readonly DuelStep.DuelOver Won = new(Winner: 0, Rounds: 1, Fled: false) { Before = null!, After = null! };
    private readonly List<IDisposable> _open = new();
    private readonly Dictionary<Lobby, List<LobbyEvent>> _seen = new();
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "wd-coop-floor-" + Guid.NewGuid().ToString("N"));
    private RunStore Store => new(_folder);

    public void Dispose()
    {
        foreach (var o in Enumerable.Reverse(_open)) o.Dispose();
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }

    private static async Task Until(Func<bool> done, string what, double seconds = 30)
    {
        var sw = Stopwatch.StartNew();
        while (!done()) { Assert.True(sw.Elapsed.TotalSeconds < seconds, $"This did not happen: {what}"); await Task.Delay(2); }
    }

    private List<LobbyEvent> Events(Lobby lobby)
    {
        if (!_seen.TryGetValue(lobby, out var l)) _seen[lobby] = l = new List<LobbyEvent>();
        while (lobby.TryTake() is { } e) l.Add(e);
        Assert.True(l.OfType<LobbyEvent.Closed>().FirstOrDefault() is null, $"the lobby of {lobby.Me.Name} closed: {l.OfType<LobbyEvent.Closed>().FirstOrDefault()?.Why}");
        return l;
    }

    private static readonly (string Name, string School)[] People = { ("Hosty", "fire"), ("Ben", "ice"), ("Cy", "life"), ("Dee", "storm") };

    /// <summary>A wounded wizard of the shared map, one step before the boss of <paramref name="floor"/>.</summary>
    private static Run BeforeTheBoss(string school, int floor, int gold, bool cheatsOff = false)
    {
        var run = Runs.New(4711, school, floor, Pack);
        var boss = run.Map.Nodes.Single(n => n.Kind == EventKind.Boss);
        var last = run.Map.Nodes.First(n => n.Next.Contains(boss.Id));
        return run with { Health = 7, Mana = 1, Gold = gold, Level = run.Level + 20, At = last.Id, Done = new[] { last.Id }, CheatsOff = cheatsOff, Collection = new Dictionary<string, int> { ["fire.fire-cat"] = 2 } };
    }

    /// <summary>A lobby of the first <paramref name="players"/> people whose saved runs are what <paramref name="runOf"/> gives, resumed on every computer.</summary>
    private async Task<Lobby[]> Resume(int players, Func<string, Run>? runOf = null, byte[]? pool = null)
    {
        if (runOf is not null) foreach (var (name, school) in People.Take(players)) Assert.True(Store.Save(name, runOf(school)));
        var host = HostLobby.Open(Pack, "Hosty", new DuelChoices { Format = DuelFormat.PvPAlternating, SideSize = 2, PlayerSchool = "fire" }, out string? why, port: 0);
        Assert.True(host is not null, why);
        _open.Add(host!);
        host!.RunSaves = Store;
        var all = new List<Lobby> { host };
        foreach (var (name, school) in People.Take(players).Skip(1))
        {
            var (guest, no) = await GuestLobby.Join(Pack, $"127.0.0.1:{host.Port}", name, school);
            Assert.True(guest is not null, no);
            _open.Add(guest!);
            all.Add(guest!);
        }
        host.GoTo(LobbyStep.Roguelike);
        host.SetRoguelike(RoguelikeMode.Coop);
        await Until(() => all.All(l => l.State.Roguelike == RoguelikeMode.Coop), "everybody sees the co-op page");
        Assert.Null(host.ResumeRoguelike(Store, pool));
        await Until(() => all.All(l => l.RogueState is not null), "every computer has the run");
        return all.ToArray();
    }

    /// <summary>What every computer must agree on: the phase, the floor, the map, and every wizard.</summary>
    private static string Sig(Lobby l)
    {
        var s = l.RogueState!;
        return $"{s.Phase} {s.Arc} " + string.Join("|", s.PartyIds.Select(id =>
        {
            var r = s.RunOf(id);
            return $"{r.School} {r.Arc} {r.At} {r.Level} {r.Xp} {r.Health} {r.Mana} {r.Gold} deck {r.Deck?.Cards.Sum(c => c.Copies)} gear {string.Join(",", r.GearWorn.Concat(r.GearBag))} cards {r.Collection.Values.Sum()} "
                + string.Join(";", r.Map.Nodes.Select(n => $"{n.Id}{n.Kind}{n.Level}>{string.Join(",", n.Next)}"));
        }));
    }

    private static Task Same(Lobby[] all, RoguePhase phase, string what) =>
        Until(() => all.All(l => l.RogueState!.Phase == phase) && all.Select(Sig).Distinct().Count() == 1, $"all computers agree: {what}");

    /// <summary>The party enters the first legal room and every computer ends its fights as won (the tests' own means); gives how many fights there were.</summary>
    private async Task<int> Step(Lobby[] all, int pick = 0)
    {
        await Same(all, RoguePhase.Choosing, "choosing a room");
        var legal = all[0].RogueState!.LegalNodes();
        int room = legal[pick % legal.Count].Id, fights = 0;
        var before = all.ToDictionary(l => l, l => Events(l).OfType<LobbyEvent.RogueFightStarting>().Count());
        foreach (var l in all) l.VotePath(room);
        await Until(() => all.All(l => l.RogueState!.Phase != RoguePhase.Choosing), "the party is in the room");
        while (all[0].RogueState!.Phase is RoguePhase.Fighting or RoguePhase.BeforeFight)
        {
            await PastThePage.IfThere(all);
            foreach (var l in all)
            {
                await Until(() => Events(l).OfType<LobbyEvent.RogueFightStarting>().Count() > before[l] + fights, $"fight {fights + 1} of room {room} on floor {all[0].RogueState!.Arc} starts at {l.Me.Name}");
                Events(l).OfType<LobbyEvent.RogueFightStarting>().Last().Session.Dispose();
            }
            foreach (var l in all) l.RogueDone(Won);
            await Until(() => all.All(l => l.RogueState!.Phase != RoguePhase.Fighting), $"the fight is over");
            fights++;
        }
        if (all[0].RogueState!.Phase == RoguePhase.AtNode)
        {
            await Same(all, RoguePhase.AtNode, "in the room");
            foreach (var l in all) l.LeaveNode();
        }
        return fights;
    }

    private static Player Record(PlayerStore players, Lobby l) => l.RecordLocalRunBadges(players, players.Find(l.Me.Name) ?? players.SignIn(l.Me.Name, out _)!, Pack);

    [Fact]
    public async Task Everybody_goes_on_together_to_the_same_map_with_full_health_and_mana()
    {
        var all = await Resume(3, school => BeforeTheBoss(school, 1, gold: 90));
        await Step(all);
        await Same(all, RoguePhase.FloorCleared, "the floor is cleared");
        var kept = all[0].RogueState!.PartyIds.Select(id => all[0].RogueState!.RunOf(id)).ToArray();
        Assert.All(kept, r => Assert.True(r.Gold > 90 && r.Health < RunGear.MaxHealth(r)));          // the boss has paid, and nobody is healed yet

        all[0].NextFloor();
        all[1].NextFloor();
        await Until(() => all.All(l => l.RogueState!.ViewFor(0).Done.Count == 2), "two are ready on every computer");
        Assert.All(all, l => Assert.Equal(RoguePhase.FloorCleared, l.RogueState!.Phase));              // the third has not pressed
        Assert.Equal("Everybody has to press Continue. Still missing: Cy.", RunBankText.FloorWait(all[0].RogueState!.ViewFor(0), 0));
        Assert.Equal("Everybody has to press Continue. Still missing: you.", RunBankText.FloorWait(all[2].RogueState!.ViewFor(all[2].MyId), all[2].MyId));

        all[2].NextFloor();
        await Same(all, RoguePhase.Choosing, "floor 2");
        var expected = Runs.New(4711, "fire", 2).Map.Nodes.Select(n => (n.Id, n.Kind, n.Level));
        foreach (int i in Enumerable.Range(0, 3))
        {
            var now = all[2].RogueState!.RunOf(all[2].RogueState!.PartyIds[i]);
            Assert.Equal((2, (int?)null, RunGear.MaxHealth(now), (int?)null), (now.Arc, now.At, now.Health, now.Mana));
            Assert.Equal((kept[i].Level, kept[i].Xp, kept[i].Gold, kept[i].School), (now.Level, now.Xp, now.Gold, now.School));
            Assert.Equal(kept[i].Collection.Values.Sum(), now.Collection.Values.Sum());
            Assert.Equal(kept[i].Deck!.Cards, now.Deck!.Cards);
            Assert.Equal(kept[i].GearWorn, now.GearWorn);
            Assert.Equal(expected, now.Map.Nodes.Select(n => (n.Id, n.Kind, n.Level)));
        }
        Assert.Contains(Events(all[1]), e => e is LobbyEvent.RoguePathVote v && v.View.Me.Arc == 2);     // the screen is told to show the new map
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Somebody_who_leaves_between_two_floors_is_not_waited_for_and_the_computer_plays_them(bool pressedFirst)
    {
        var all = await Resume(3, school => BeforeTheBoss(school, 1, gold: 90) with { Health = 4000, Level = 60 });
        await Step(all);
        await Same(all, RoguePhase.FloorCleared, "the floor is cleared");
        int cy = all[2].MyId;
        if (pressedFirst)
        {
            all[2].NextFloor();
            await Until(() => all[0].RogueState!.ViewFor(0).Done.Contains(cy), "Cy is ready");
        }
        else { all[0].NextFloor(); all[1].NextFloor(); await Until(() => all[1].RogueState!.ViewFor(0).Done.Count == 2, "the others are ready"); }
        all[2].Dispose();
        if (pressedFirst)
        {
            await Until(() => all[1].RogueState!.IsLeft(cy), "Ben's computer hears that Cy left");
            Assert.Equal(RoguePhase.FloorCleared, all[0].RogueState!.Phase);                          // control: the two others are still asked
            all[0].NextFloor();
            all[1].NextFloor();
        }
        var rest = all.Take(2).ToArray();
        await Same(rest, RoguePhase.Choosing, "floor 2 without Cy");
        Assert.Equal(2, rest[1].RogueState!.Arc);
        Assert.Equal(3, rest[1].RogueState!.PartyIds.Count);                                          // the party keeps its size

        // The road and the first fight go on without them: the computer plays their wizard, and both computers see the same duel to its end.
        while (!Runs.LeadsToFight(rest[0].RogueState!.RunOf(0), rest[0].RogueState!.LegalNodes()[0])) await Step(rest);
        int room = rest[0].RogueState!.LegalNodes()[0].Id, had = Events(rest[0]).OfType<LobbyEvent.RogueFightStarting>().Count();
        foreach (var l in rest) l.VotePath(room);
        await Until(() => rest.All(l => Events(l).OfType<LobbyEvent.RogueFightStarting>().Count() > (l == rest[0] ? had : 1)), "the fight starts");
        var plays = rest.Select((l, i) => Task.Factory.StartNew(() => new AutoPlayer(Events(l).OfType<LobbyEvent.RogueFightStarting>().Last().Session, AutoPlayer.Policy.Sensible, i + 1).Run(TimeSpan.FromSeconds(90)), TaskCreationOptions.LongRunning)).ToArray();
        var ends = await Task.WhenAll(plays);
        Assert.All(ends, e => Assert.True(e.Counts));
        Assert.Equal(ends[0].Winner, ends[1].Winner);
        Assert.Equal(ends[0].After.Wizards.Select(w => w.Health), ends[1].After.Wizards.Select(w => w.Health));
    }

    [Fact]
    public async Task A_run_saved_between_two_floors_and_one_saved_on_a_later_floor_open_on_the_right_floor()
    {
        var all = await Resume(2, school => BeforeTheBoss(school, 2, gold: 90));
        await Step(all);
        await Same(all, RoguePhase.FloorCleared, "floor 2 is cleared");
        all[1].NextFloor();
        await Until(() => all[0].RogueState!.ViewFor(0).Done.Count == 1, "Ben is ready");
        all[0].Dispose();                                                                              // the host stops here

        var again = await Resume(2);
        await Same(again, RoguePhase.Choosing, "resumed");
        var me = again[1].RogueState!.RunOf(again[1].MyId);
        Assert.Equal((3, (int?)null, RunGear.MaxHealth(me)), (me.Arc, me.At, me.Health));
        await Step(again);
        await Same(again, RoguePhase.Choosing, "after one room of floor 3");
        int? at = again[0].RogueState!.RunOf(0).At;
        Assert.NotNull(at);
        again[0].Dispose();

        var third = await Resume(2);
        await Same(third, RoguePhase.Choosing, "resumed on floor 3");
        Assert.Equal((3, at), (third[1].RogueState!.Arc, third[1].RogueState!.RunOf(third[1].MyId).At));
    }

    [Fact]
    public async Task Each_computer_keeps_the_floor_for_its_own_player_once_also_after_a_resume()
    {
        var players = new PlayerStore(Path.Combine(_folder, "players"));
        foreach (var (name, _) in People) players.SignIn(name, out _);
        var all = await Resume(2, school => BeforeTheBoss(school, 1, gold: 90));
        Assert.All(all, l => Assert.Equal(0, Record(players, l).RogueFloorsCleared));                  // before the boss: nothing
        await Step(all);
        await Same(all, RoguePhase.FloorCleared, "the floor is cleared");
        Assert.Equal(1, Record(players, all[1]).RogueFloorsCleared);
        Assert.Equal(1, Record(players, all[1]).RogueFloorsCleared);
        Assert.Equal(0, players.Find("Hosty")!.RogueFloorsCleared);                                    // Ben's computer writes for Ben alone
        foreach (var l in all) l.NextFloor();
        await Same(all, RoguePhase.Choosing, "floor 2");
        Assert.Equal(1, Record(players, all[0]).RogueFloorsCleared);                                   // read late, floor 1 still counts, and floor 2 does not yet
        all[0].Dispose();
        var again = await Resume(2);
        Assert.All(again, l => Assert.Equal(1, Record(players, l).RogueFloorsCleared));
        Assert.All(again, l => Assert.Equal((0, 0), (players.Find(l.Me.Name)!.RunPoints, players.Find(l.Me.Name)!.Runs.Count)));      // the badges write no points: those are RunBank.Record's (RogueOnlineRecordTests)
    }

    [Fact]
    public async Task Boss_cheats_off_stays_off_on_the_next_floor_and_earns_no_badge()
    {
        var players = new PlayerStore(Path.Combine(_folder, "players"));
        var all = await Resume(2, school => BeforeTheBoss(school, 1, gold: 90, cheatsOff: true));
        await Step(all);
        await Same(all, RoguePhase.FloorCleared, "the floor is cleared");
        foreach (var l in all) l.NextFloor();
        await Same(all, RoguePhase.Choosing, "floor 2");
        Assert.True(all[1].RogueState!.RunOf(all[1].MyId).CheatsOff);
        var ben = Record(players, all[1]);
        Assert.Equal((1, (int?)0), (ben.RogueFloorsCleared, ben.RogueFloorsForBadges));
    }

    /// <summary>The whole road of floors 2 to 5 for a party of 2 and of 4: every room, every fight seated on every computer from the host's plan, every floor's boss, to the end of the run.</summary>
    [Theory]
    [InlineData(2, 0, false)]
    [InlineData(4, 1, false)]
    [InlineData(3, 2, true)]
    public async Task Floors_2_to_5_are_walked_to_the_end(int party, int pick, bool pooled)
    {
        var all = await Resume(party, school => Runs.New(4711 + pick, school, 2, Pack), pooled ? SampleContent.DefaultRoguePoolBytes : null);
        int rooms = 0, fights = 0;
        for (int floor = 2; floor <= 5; floor++)
        {
            await Same(all, RoguePhase.Choosing, $"the start of floor {floor}");
            Assert.Equal(floor, all[^1].RogueState!.Arc);
            for (int row = 1; !Runs.IsFloorCleared(all[0].RogueState!.RunOf(0)); row++, rooms++) { Assert.True(row <= MapMaker.BossRow); fights += await Step(all, pick * row); }
            if (floor == 5) break;
            await Same(all, RoguePhase.FloorCleared, $"floor {floor} is cleared");
            foreach (var l in all) l.NextFloor();
        }
        await Same(all, RoguePhase.Over, "the run is over");
        Assert.All(all, l => Assert.True(l.RogueState!.Cleared));
        Assert.Equal(4 * MapMaker.BossRow, rooms);
        Assert.True(fights >= 20, $"{fights} fights");
        Assert.All(People.Take(party), p => Assert.False(Store.Exists(p.Name)));                       // complete: nothing is left to resume
    }

    /// <summary>A dungeon's prize: the friend who finishes it while this computer still shows the last fight is not forgotten.</summary>
    [Fact]
    public void A_done_that_comes_during_the_last_fight_counts_after_it()
    {
        var run = Runs.New(5, "fire", 1, Pack);
        var s = RogueSession.StartCoop(1, 5, Pack, new[] { (0, "A", (string?)"fire"), (1, "B", (string?)"ice") });
        var room = run.Map.Nodes.First(n => n.Row == 1);
        var dungeon = run.Map with { Nodes = run.Map.Nodes.Select(n => n.Id == room.Id ? n with { Kind = EventKind.Dungeon } : n).ToArray() };
        s.RestoreRuns(new Dictionary<int, Run> { [0] = run with { Map = dungeon }, [1] = Runs.New(5, "ice", 1, Pack) with { Map = dungeon } });
        s.GoInto(room.Id);
        s.EndFight(true, new Dictionary<int, int>());
        s.EndFight(true, new Dictionary<int, int>());
        s.PickReward(1, RogueChoiceKind.Leave, "");
        s.ApplyFightResult(true, new Dictionary<int, int>());
        Assert.Equal(RoguePhase.AtNode, s.Phase);
        s.PickReward(0, RogueChoiceKind.Leave, "");
        Assert.True(s.NodeGateReady);
    }

    [Fact]
    public void The_message_travels()
    {
        Assert.Equal(new NetMessage.RogueLeft(7, 3), NetMessage.Parse(new NetMessage.RogueLeft(7, 3).ToLine().AsSpan()[..^1]));
        Assert.Equal(RogueChoiceKind.NextFloor, Assert.IsType<NetMessage.RogueChoice>(NetMessage.Parse(new NetMessage.RogueChoice(7, 0, RogueChoiceKind.NextFloor, "").ToLine())).Kind);
    }

    /// <summary>Playtest of 0.8.4.4: "Continue" and "Move on" say that everybody has to press it and who is missing, "Stop and save" says what it does, and the saved
    /// run is said to be the host's, under Co-op, where people look for it.</summary>
    [Fact]
    public void The_texts_say_who_is_missing_what_stop_and_save_does_and_who_sees_the_saved_run()
    {
        var view = RogueSession.StartCoop(1, 4242, SampleContent.StarterPack, new[] { (0, "RoosterCat", (string?)"fire"), (1, "Ben", "storm"), (2, "Cleo", "ice") }, 0).ViewFor(0);
        Assert.Equal("Everybody has to press Continue. Still missing: you, Ben and Cleo.", RunBankText.FloorWait(view, 0));
        var one = view with { Done = new[] { 0, 2 } };
        Assert.Equal("Everybody has to press Continue. Still missing: Ben.", RunBankText.FloorWait(one, 0));
        Assert.Equal("Everybody has to press Continue. Still missing: you.", RunBankText.FloorWait(one, 1));
        Assert.Equal("Everybody has to press Move on. Still missing: Ben.", RunBankText.MoveOnWait(one, 0));
        var all = view with { Done = new[] { 0, 1, 2 } };
        Assert.Null(RunBankText.FloorWait(all, 0));
        Assert.Null(RunBankText.MoveOnWait(all, 0));

        var next = Runs.New(4711, "fire", 2);
        Assert.Equal("\"Stop and save\" stops the run for everybody. You can continue it later: only you see the saved run, under Co-op.", RunBankText.Together(view, 0, next).SaveHint);
        Assert.Equal("\"Stop and save\" takes only you out of the run. The host can continue the saved run later: only the host sees it, under Co-op.", RunBankText.Together(view, 1, next).SaveHint);
        Assert.Null(RunBankText.Alone(next, next).SaveHint);                                     // CONTROL: a competitive run is not saved
        Assert.Contains("only you see it, under Co-op", RunBankText.StopTogether(host: true));
        Assert.Contains("only the host sees it, under Co-op", RunBankText.StopTogether(host: false));
        Assert.Contains("Only the host sees a saved co-op run, under Co-op.", GameModes.All.Single(m => m.Title == "Roguelike").About);
        Assert.Equal("A saved run is shown only to the host, under Co-op.", RunBankText.SavedRunIs);
    }
}
