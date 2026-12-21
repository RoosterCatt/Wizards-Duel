using System.Diagnostics;
using System.Reflection;
using System.Text.Json.Nodes;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests;

/// <summary>[task 7.6, user 2026-12-21: "yes any type of roguelike solo or online should"] Runs with others write the record of a solo run into the player's own file, each floor once. Co-op over real loopback sockets.</summary>
[Collection(Alone.Name)]
public sealed class RogueOnlineRecordTests : IDisposable
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private static readonly (string Name, string School)[] People = { ("Hosty", "fire"), ("Ben", "ice"), ("Cy", "life"), ("Dee", "storm") };
    private readonly List<IDisposable> _open = new();
    private readonly Dictionary<Lobby, List<LobbyEvent>> _seen = new();
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "wd-online-records-" + Guid.NewGuid().ToString("N"));
    private readonly PlayerStore _players;
    private RunStore Store => new(_folder);

    public RogueOnlineRecordTests()
    {
        _players = new PlayerStore(Path.Combine(_folder, "players"));
        foreach (var (name, _) in People) _players.SignIn(name, out _);
    }

    public void Dispose()
    {
        foreach (var o in Enumerable.Reverse(_open)) o.Dispose();
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }

    private static DuelStep.DuelOver Over(int? winner, bool fled = false, DuelEnding ending = DuelEnding.Fought) => new(winner, 1, fled) { Before = null!, After = null!, Ending = ending };

    private static async Task Until(Func<bool> done, string what, double seconds = 30)
    {
        var sw = Stopwatch.StartNew();
        while (!done()) { Assert.True(sw.Elapsed.TotalSeconds < seconds, $"This did not happen: {what}"); await Task.Delay(2); }
    }

    private List<LobbyEvent> Events(Lobby lobby)
    {
        if (!_seen.TryGetValue(lobby, out var l)) _seen[lobby] = l = new List<LobbyEvent>();
        while (lobby.TryTake() is { } e) l.Add(e);
        return l;
    }

    private static Run BeforeTheBoss(string school, int floor)
    {
        var run = Runs.New(4711, school, floor, Pack);
        var boss = run.Map.Nodes.Single(n => n.Kind == EventKind.Boss);
        var last = run.Map.Nodes.First(n => n.Next.Contains(boss.Id));
        return run with { At = last.Id, Done = new[] { last.Id }, Score = new PlayerScore(Fights: 3) };
    }

    private async Task<Lobby[]> Resume(int players, Func<string, Run>? runOf = null)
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
        Assert.Null(host.ResumeRoguelike(Store));
        await Until(() => all.All(l => l.RogueState is not null), "every computer has the run");
        return all.ToArray();
    }

    private static Task Same(Lobby[] all, RoguePhase phase) => Until(() => all.All(l => l.RogueState!.Phase == phase), $"everybody is at {phase}");

    /// <summary>The party takes the first room and every fight of it ends as <paramref name="over"/> says. The number of fights.</summary>
    private async Task<int> Step(Lobby[] all, DuelStep.DuelOver over)
    {
        await Same(all, RoguePhase.Choosing);
        int room = all[0].RogueState!.LegalNodes()[0].Id, fights = 0;
        var before = all.ToDictionary(l => l, l => Events(l).OfType<LobbyEvent.RogueFightStarting>().Count());
        foreach (var l in all) l.VotePath(room);
        await Until(() => all.All(l => l.RogueState!.Phase != RoguePhase.Choosing), "the party is in the room");
        while (all[0].RogueState!.Phase is RoguePhase.Fighting or RoguePhase.BeforeFight)
        {
            await PastThePage.IfThere(all);
            foreach (var l in all)
            {
                await Until(() => Events(l).OfType<LobbyEvent.RogueFightStarting>().Count() > before[l] + fights, "the fight starts");
                Events(l).OfType<LobbyEvent.RogueFightStarting>().Last().Session.Dispose();
            }
            foreach (var l in all) l.RogueDone(over);
            await Until(() => all.All(l => l.RogueState!.Phase != RoguePhase.Fighting), "the fight is over");
            fights++;
        }
        if (all[0].RogueState!.Phase == RoguePhase.AtNode)
        {
            await Same(all, RoguePhase.AtNode);
            foreach (var l in all) l.LeaveNode();
        }
        return fights;
    }

    /// <summary>What a screen does with every view: writes this computer's own player.</summary>
    private Player Pay(Lobby l) => RunBank.Record(_players, _players.Find(l.Me.Name)!, l.RogueState!.ViewFor(l.MyId));
    private (int Points, int Runs) Has(string name) => _players.Find(name) is { } p ? (p.RunPoints, p.Runs.Count) : default;

    /// <summary>A cleared floor pays its score on each computer once: the page twice, going on, "Stop and save" and a resume. 3 fights before + the boss (1 + 5) + the floor (2) = 11, x 5.</summary>
    [Fact]
    public async Task A_cleared_floor_of_a_coop_run_is_paid_once_whatever_comes_after()
    {
        var all = await Resume(2, school => BeforeTheBoss(school, 1));
        foreach (var l in all) Pay(l);
        Assert.Equal((0, 0), Has("Ben"));                                              // CONTROL: before the boss nothing
        await Step(all, Over(0));
        await Same(all, RoguePhase.FloorCleared);
        Pay(all[1]);
        Pay(all[1]);
        Assert.Equal((55, 1), Has("Ben"));
        Assert.Equal((0, 0), Has("Hosty"));                                            // each computer writes for its own player alone
        var record = Assert.Single(_players.Find("Ben")!.Runs);
        Assert.Equal((true, 1, "ice", 55, (int?)4711), (record.Cleared, record.Arc, record.School, record.Points, record.Seed));
        foreach (var l in all) l.NextFloor();
        await Same(all, RoguePhase.Choosing);
        foreach (var l in all) Pay(l);                                                 // the host missed the page: floor 1 is paid from floor 2 on
        Assert.Equal(((55, 1), (55, 1)), (Has("Hosty"), Has("Ben")));
        Assert.Equal(0, all[1].RogueState!.RunOf(all[1].MyId).Score.Total);            // floor 2 starts from nothing
        all[0].Dispose();
        var again = await Resume(2);
        foreach (var l in again) Pay(l);
        Assert.Equal(((55, 1), (55, 1)), (Has("Hosty"), Has("Ben")));
        var stats = RunHistoryStats.Of(_players.Find("Ben")!.Runs);
        Assert.Equal((1, 1), (stats.Runs, stats.Cleared));                           // the Roguelike panel counts it
    }

    /// <summary>Stopped at the page of a cleared floor and resumed from it: still once.</summary>
    [Fact]
    public async Task Stop_and_save_at_a_cleared_floor_and_a_resume_pay_it_once()
    {
        var all = await Resume(3, school => BeforeTheBoss(school, 1));
        await Step(all, Over(0));
        await Same(all, RoguePhase.FloorCleared);
        foreach (var l in all) Pay(l);
        all[0].Dispose();
        var again = await Resume(3);
        foreach (var l in again) Pay(l);
        await Step(again, Over(1));
        foreach (var l in again) Pay(l);
        Assert.All(new[] { "Hosty", "Ben", "Cy" }, name => Assert.Equal(55, _players.Find(name)!.RunPoints));
        Assert.All(new[] { "Hosty", "Ben", "Cy" }, name => Assert.Equal(1, _players.Find(name)!.Runs.Count(r => r.Cleared)));
    }

    /// <summary>Ben's line is lost before the boss falls. He is paid nothing then; when the run is resumed with him, once.</summary>
    [Fact]
    public async Task Somebody_away_when_the_boss_fell_is_paid_when_the_run_is_resumed_with_them()
    {
        var all = await Resume(3, school => BeforeTheBoss(school, 1));
        all[1].Dispose();
        var rest = new[] { all[0], all[2] };
        await Until(() => rest.All(l => l.RogueState!.IsLeft(all[1].MyId)), "everybody knows");
        await Step(rest, Over(0));
        await Same(rest, RoguePhase.FloorCleared);
        foreach (var l in rest) Pay(l);
        foreach (var l in rest) l.NextFloor();
        await Same(rest, RoguePhase.Choosing);
        Pay(all[1]);
        Assert.Equal((0, 0), Has("Ben"));
        all[0].Dispose();
        var again = await Resume(3);
        foreach (var l in again) { Pay(l); Pay(l); }
        Assert.All(new[] { "Hosty", "Ben", "Cy" }, name => Assert.Equal((55, 1), Has(name)));
    }

    /// <summary>The whole party falls: the floor's score so far is paid once, as a run not cleared, and the save is gone, so it can not be played on.</summary>
    [Fact]
    public async Task A_party_that_falls_is_paid_once_and_has_nothing_to_resume()
    {
        var all = await Resume(2, school => BeforeTheBoss(school, 1));
        await Step(all, Over(1));
        await Same(all, RoguePhase.Over);
        foreach (var l in all) { Pay(l); Pay(l); }
        Assert.Equal(((15, 1), (15, 1)), (Has("Hosty"), Has("Ben")));
        Assert.False(_players.Find("Ben")!.Runs.Single().Cleared);
        Assert.False(Store.Exists("Hosty") || Store.Exists("Ben"));
        Assert.All(all, l => Assert.Equal("The whole party fell. The run is over.", RunBankText.EndTogether(l.RogueState!.ViewFor(l.MyId))));
    }

    /// <summary>A last fight that was only left or broke off can be played again from the save: it pays nothing, and the floor pays once when it is cleared then.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_fight_that_was_left_pays_nothing_and_the_run_can_be_resumed(bool fled)
    {
        var all = await Resume(2, school => BeforeTheBoss(school, 1));
        await Step(all, fled ? Over(1, fled: true) : Over(null, ending: DuelEnding.ConnectionLost));
        await Same(all, fled ? RoguePhase.Choosing : RoguePhase.Over);          // [task 7.9] a boss that everybody fled stays, and the run goes on
        if (!fled) foreach (var l in all) Pay(l);
        Assert.Equal(((0, 0), (0, 0)), (Has("Hosty"), Has("Ben")));
        Assert.True(Store.Exists("Hosty") && Store.Exists("Ben"));
        all[0].Dispose();
        var again = await Resume(2);
        await Step(again, Over(0));
        await Same(again, RoguePhase.FloorCleared);
        foreach (var l in again) Pay(l);
        Assert.Equal(((55, 1), (55, 1)), (Has("Hosty"), Has("Ben")));
    }

    /// <summary>A whole floor of a party scores step by step what a solo run scores for the same rooms (Play's one rule), a dungeon once for its three fights.</summary>
    [Fact]
    public async Task A_whole_floor_scores_as_a_solo_run()
    {
        var all = await Resume(2, school => Runs.New(4711, school, 2, Pack));
        var expected = new PlayerScore();
        var kinds = new List<EventKind>();
        while (!Runs.IsFloorCleared(all[0].RogueState!.RunOf(0)))
        {
            await Same(all, RoguePhase.Choosing);
            var room = all[0].RogueState!.LegalNodes()[0];
            int fights = await Step(all, Over(0));
            await Until(() => all.All(l => l.RogueState!.RunOf(0).At == room.Id), "the room is done");
            if (fights > 0) { expected = RunContest.ScoreStep(expected, new StepResult(all[1].RogueState!.RunOf(0), false, false) { Won = true }, room); kinds.Add(room.Kind); }
            Assert.Equal(expected, all[1].RogueState!.RunOf(all[1].MyId).Score);
        }
        Assert.True(kinds.Count > 3, string.Join(",", kinds));
        Assert.Equal(1, expected.ArcsCleared);
    }

    [Fact]
    public void A_dungeon_of_a_party_scores_one_fight()
    {
        var run = Runs.New(5, "fire", 1, Pack);
        var room = run.Map.Nodes.First(n => n.Row == 1);
        var map = run.Map with { Nodes = run.Map.Nodes.Select(n => n.Id == room.Id ? n with { Kind = EventKind.Dungeon } : n).ToArray() };
        var s = RogueSession.StartCoop(1, 5, Pack, new[] { (0, "A", (string?)"fire") });
        s.RestoreRuns(new Dictionary<int, Run> { [0] = run with { Map = map } });
        s.GoInto(room.Id);
        foreach (int score in new[] { 0, 0, 1 })
        {
            s.EndFight(true, new Dictionary<int, int>());
            Assert.Equal(score, s.RunOf(0).Score.Total);
        }
    }

    /// <summary>"Boss cheats" off: the record says so and pays as in a solo run.</summary>
    [Fact]
    public async Task Boss_cheats_off_pays_as_in_a_solo_run()
    {
        var all = await Resume(2, school => BeforeTheBoss(school, 1) with { CheatsOff = true });
        await Step(all, Over(0));
        await Same(all, RoguePhase.FloorCleared);
        Pay(all[1]);
        Assert.Equal((55, 1), Has("Ben"));
        Assert.True(_players.Find("Ben")!.Runs.Single().CheatsOff);
    }

    /// <summary>A competitive player's own run: fallen, cleared then stopped, left between two floors; and the PvP wins of the board are not in it.</summary>
    [Fact]
    public void A_competitive_run_is_paid_floor_by_floor_once()
    {
        var me = _players.Find("Ben")!;
        var start = BeforeTheBoss("ice", 1);
        me = RunBank.Record(_players, me, start);                                       // fell here
        me = RunBank.Record(_players, me, start);
        Assert.Equal(((15, 1), false), (Has("Ben"), me.Runs.Single().Cleared));

        var boss = start.Map.Nodes.Single(n => n.Kind == EventKind.Boss);
        var cleared = start with { Seed = 9, At = boss.Id, Done = new[] { boss.Id }, Score = new PlayerScore(Fights: 1, Bosses: 1, ArcsCleared: 1) };
        me = RunBank.Record(_players, me, cleared);                                     // its page
        me = RunBank.Record(_players, me, cleared);                                     // "Stop here"
        Assert.Equal((55, 2), Has("Ben"));
        var next = Runs.NextFloor(cleared)!;
        me = RunBank.Record(_players, me, next);                                        // left before the first room of floor 2: nothing more, as in solo
        Assert.Equal((55, 2), Has("Ben"));
        me = RunBank.Record(_players, me, next with { At = 1, Done = new[] { 1 }, Score = new PlayerScore(Fights: 2) });
        Assert.Equal((65, 3), Has("Ben"));
        Assert.Equal((65, 3), (me.RunPoints, me.Runs.Count));
    }

    /// <summary>The host keeps the runs of both kinds under the players' names: a competitive one is not offered as a co-op run, where it would be paid again.</summary>
    [Fact]
    public async Task A_saved_competitive_run_is_no_coop_run_to_resume()
    {
        var host = HostLobby.Open(Pack, "Hosty", new DuelChoices { Format = DuelFormat.PvPAlternating, SideSize = 2, PlayerSchool = "fire" }, out _, port: 0)!;
        _open.Add(host);
        var (ben, _) = await GuestLobby.Join(Pack, $"127.0.0.1:{host.Port}", "Ben", "ice");
        _open.Add(ben!);
        host.GoTo(LobbyStep.Roguelike);
        host.SetRoguelike(RoguelikeMode.Coop);
        foreach (var name in new[] { "Hosty", "Ben" }) Store.Save(name, Runs.New(5, "fire", 1, Pack));
        Assert.True(host.RogueSaveExists(Store));                                       // CONTROL: a co-op save
        Store.Save("Ben", Runs.New(5, "ice", 1, Pack) with { PvPRooms = true });
        Assert.False(host.RogueSaveExists(Store));
        Assert.Equal("Ben has no saved run to resume.", host.ResumeRoguelike(Store));
    }

    /// <summary>A save from before this version has no list of the floors done: it opens with none.</summary>
    [Fact]
    public void An_old_save_opens()
    {
        Store.Save("Ben", BeforeTheBoss("ice", 2) with { FloorsDone = new[] { new RunRecord { Arc = 1, Points = 5 } } });
        string path = Directory.GetFiles(_folder, "rogue-*.json").Single();
        Assert.True(Store.TryLoad("Ben", out var now, out _));
        Assert.Equal(5, Assert.Single(now!.FloorsDone).Points);
        var json = JsonNode.Parse(File.ReadAllText(path))!;
        Assert.True(json.AsObject().Remove(json.AsObject().Single(p => p.Key.Equals("FloorsDone", StringComparison.OrdinalIgnoreCase)).Key));
        File.WriteAllText(path, json.ToJsonString());
        Assert.True(Store.TryLoad("Ben", out var old, out var problem), problem);
        Assert.Empty(old!.FloorsDone);
    }

    /// <summary>The lobby says whether the host closed it or the line was lost: only the first ends a competitive run.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_guest_knows_a_lost_line_from_a_closed_lobby(bool closed)
    {
        var host = HostLobby.Open(Pack, "Hosty", new DuelChoices { Format = DuelFormat.PvPAlternating, SideSize = 2, PlayerSchool = "fire" }, out _, port: 0)!;
        _open.Add(host);
        var (ben, _) = await GuestLobby.Join(Pack, $"127.0.0.1:{host.Port}", "Ben", "ice");
        _open.Add(ben!);
        if (closed) host.Dispose();
        else
        {
            var line = typeof(GuestLobby).GetField("_line", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(ben)!;
            line.GetType().GetMethod("Cut", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(line, null);
        }
        await Until(() => Events(ben!).OfType<LobbyEvent.Closed>().Any(), "the lobby is closed");
        Assert.Equal(closed, Events(ben!).OfType<LobbyEvent.Closed>().Single().ByHost);
    }
}

/// <summary>[task 7.6] The pairing of a field that gets smaller.</summary>
public sealed class ShrinkingPairingTests
{
    /// <summary>A field that never changes is paired exactly as before, for all sizes and more rounds than a run has.</summary>
    [Fact]
    public void A_field_that_stays_is_paired_as_before()
    {
        for (int n = 2; n <= 8; n++)
            for (int seed = 1; seed <= 20; seed++)
            {
                var past = new List<RunPvPPairing>();
                for (int round = 0; round < 15; round++)
                {
                    var was = RunContest.Pair(seed, round, Enumerable.Range(0, n).ToArray());
                    var now = RunContest.Pair(seed, round, Enumerable.Range(0, n).ToArray(), past);
                    Assert.Equal((was.OddOneOut, string.Join(",", was.Duels)), (now.OddOneOut, string.Join(",", now.Duels)));
                    past.Add(now);
                }
            }
    }

    /// <summary>With players dropping out, everybody left is placed once, two meet again only when no pairing at all avoids it, and nobody meets the computer twice when that can be avoided too. The same twice.</summary>
    [Fact]
    public void Two_meet_again_only_when_it_can_not_be_avoided()
    {
        int worse = 0;
        for (int seed = 1; seed <= 200; seed++)
        {
            var dice = new Random(seed);
            var field = Enumerable.Range(0, dice.Next(3, 9)).ToList();
            var past = new List<RunPvPPairing>();
            for (int round = 0; round < 12 && field.Count > 0; round++)
            {
                var pair = RunContest.Pair(seed, round, field, past);
                var again = RunContest.Pair(seed, round, field, past);
                Assert.Equal((pair.OddOneOut, string.Join(",", pair.Duels)), (again.OddOneOut, string.Join(",", again.Duels)));
                Assert.Equal(field, pair.Duels.SelectMany(d => new[] { d.A, d.B }).Concat(pair.OddOneOut is { } o ? new[] { o } : Array.Empty<int>()).Order());
                var best = All(field).Min(p => Cost(p, past));
                Assert.Equal(best, Cost(pair, past));
                if (Cost(RunContest.Pair(seed, round, field), past).CompareTo(best) > 0) worse++;
                past.Add(pair);
                if (dice.Next(3) == 0) field.RemoveAt(dice.Next(field.Count));
            }
        }
        Assert.True(worse > 20, $"CONTROL: the plain rotation is worse in {worse} rounds");
    }

    private static (int, int) Cost(RunPvPPairing p, List<RunPvPPairing> past) => (p.Duels.Sum(d => past.Count(q => q.Meet(d.A, d.B))), p.OddOneOut is { } o ? past.Count(q => q.OddOneOut == o) : 0);

    private static IEnumerable<RunPvPPairing> All(IReadOnlyList<int> field)
    {
        if (field.Count % 2 == 1) return field.SelectMany(o => All(field.Where(p => p != o).ToArray()).Select(p => p with { OddOneOut = o }));
        if (field.Count == 0) return new[] { new RunPvPPairing(Array.Empty<(int, int)>(), null) };
        return field.Skip(1).SelectMany(b => All(field.Where(p => p != field[0] && p != b).ToArray()).Select(p => p with { Duels = p.Duels.Append((field[0], b)).ToArray() }));
    }
}
