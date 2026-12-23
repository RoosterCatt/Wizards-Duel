using System.Diagnostics;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests;

/// <summary>[task 7.7, user 2026-12-21] A player whose line was lost comes back into a competitive run, over real loopback sockets. Each computer plays its own run as the screens do: <see cref="Walk"/> is a room of it, and
/// <see cref="RunReturn.Into"/> says how somebody goes on who is back.</summary>
[Collection(Alone.Name)]
public sealed class RogueContestReturnTests : IDisposable
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private static readonly (string Name, string School)[] People = { ("Hosty", "fire"), ("Ben", "ice"), ("Cara", "life"), ("Dee", "storm") };
    private readonly List<IDisposable> _open = new();
    private readonly Dictionary<Lobby, List<LobbyEvent>> _seen = new();
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "wd-contest-return-" + Guid.NewGuid().ToString("N"));

    /// <summary>What the screen of each computer keeps: the own run between two steps, and its score.</summary>
    private readonly Dictionary<Lobby, (Run Mine, PlayerScore Score)> _own = new();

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

    private List<T> Events<T>(Lobby lobby)
    {
        if (!_seen.TryGetValue(lobby, out var l)) _seen[lobby] = l = new List<LobbyEvent>();
        while (lobby.TryTake() is { } e) l.Add(e);
        return l.OfType<T>().ToList();
    }

    private async Task<Lobby[]> Start(int players)
    {
        var host = HostLobby.Open(Pack, "Hosty", new DuelChoices { Format = DuelFormat.PvPAlternating, SideSize = 2, PlayerSchool = "fire" }, out string? why, port: 0);
        Assert.True(host is not null, why);
        _open.Add(host!);
        host!.RunSaves = new RunStore(_folder);
        var all = new List<Lobby> { host };
        foreach (var (name, school) in People.Take(players).Skip(1))
        {
            var (guest, no) = await GuestLobby.Join(Pack, $"127.0.0.1:{host.Port}", name, school, places: new PlaceStore(_folder));
            Assert.True(guest is not null, no);
            _open.Add(guest!);
            all.Add(guest!);
        }
        host.GoTo(LobbyStep.Roguelike);
        host.SetRoguelike(RoguelikeMode.Competitive);
        await Until(() => all.All(l => l.State.Roguelike == RoguelikeMode.Competitive), "everybody sees the page");
        Assert.Null(host.StartRoguelike(null, seed: 4242));
        await Until(() => all.All(l => l.ContestState is not null), "every computer has the contest");
        foreach (var l in all) _own[l] = (l.ContestState!.RunOf(l.MyId), new PlayerScore());
        return all.ToArray();
    }

    private static async Task Same(Lobby[] all, string what, ContestPhase? phase = null)
    {
        var sw = Stopwatch.StartNew();
        while (true)
        {
            bool there = phase is null || all[0].ContestState!.Phase == phase;      // looked at first: a host that goes on between the two looks must not count
            var states = all.Select(ReturnParts.All).ToArray();
            if (states.Distinct().Count() == 1 && there) return;
            Assert.True(sw.Elapsed.TotalSeconds < 20, $"Not the same: {what}; {string.Join(" ", all.Select(l => l.ContestState!.Phase))}; {ReturnParts.Differs(states)}");
            await Task.Delay(5);
        }
    }

    private static async Task Lost(Lobby gone, params Lobby[] rest)
    {
        int id = gone.MyId;
        ReturnParts.Cut(gone);
        await Until(() => rest.All(l => l.ContestState!.IsLeft(id)), "the others know");
    }

    /// <summary>He joins again and goes on as the screens do. <paramref name="restarted"/>: his game was closed in between, so nothing of his own screen is left.</summary>
    private async Task<(Lobby Lobby, RunReturn Into)> Back(Lobby host, Lobby gone, bool restarted = false, bool atGate = false, bool over = false)
    {
        var places = new PlaceStore(_folder);
        var kept = restarted ? places.Find("Ben") : ((GuestLobby)gone).Kept;
        var (lobby, why) = await GuestLobby.Join(Pack, kept!.Address, kept.Player, null, back: kept, places: places);
        Assert.True(lobby is { IsBack: true }, why);
        _open.Add(lobby!);
        await Until(() => Events<LobbyEvent.RogueReturned>(lobby!).Count == 1, "the run is there again");
        var into = RunReturn.Into(Events<LobbyEvent.RogueReturned>(lobby!)[0].View, lobby!.MyId, restarted ? null : new OwnRun(_own[gone].Mine, _own[gone].Score, atGate, over), Pack);
        _own[lobby] = (into.Mine, into.Score);
        if (into.IsOwn) lobby.ReportProgress(into.Round, into.Score, into.Mine, into.Ended);
        _ = host;
        return (lobby, into);
    }

    /// <summary>One room of a player's own run, won or walked through; reported like the screens report it. Gives the PvP round it leads to, or -1.</summary>
    private int Walk(Lobby l, bool report = true)
    {
        var (run, score) = _own[l];
        var node = Runs.NextNodes(run)[0];
        run = RunEvents.Finished(run, node) with { Gold = run.Gold + 10 };
        score = score with { Fights = score.Fights + 1, PvPWins = l.ContestState!.ScoreOf(l.MyId).PvPWins };
        _own[l] = (run, score);
        int round = RunContest.RoundAfter(run.Arc, node.Row) ?? -1;
        if (round <= l.ContestState.Round) round = -1;
        if (report) l.ReportProgress(round, score, run);
        return round;
    }

    private int WalkToTheNextRound(Lobby l)
    {
        int round;
        do round = Walk(l); while (round < 0);
        return round;
    }

    /// <summary>The round that is due: those in it end their duels, give the boons they owe and are back on their own run.</summary>
    private async Task Round(Lobby[] all, Lobby[] fight, int round)
    {
        await Until(() => all.All(l => l.ContestState!.Phase == ContestPhase.Dueling && l.ContestState.Round == round), $"round {round} opens everywhere");
        var pairing = all[0].ContestState!.Pairing!;
        Assert.Equal(fight.Select(l => l.MyId).Order(), pairing.Duels.SelectMany(d => new[] { d.A, d.B }).Concat(pairing.OddOneOut is { } o ? new[] { o } : Array.Empty<int>()).Order());
        await EndTheDuels(all, fight);
    }

    private async Task EndTheDuels(Lobby[] all, Lobby[] fight)
    {
        int round = all[0].ContestState!.Round;
        foreach (var l in fight)
        {
            await Until(() => Events<LobbyEvent.RogueFightStarting>(l).Count > 0, $"{l.Me.Name} fights");
            Events<LobbyEvent.RogueFightStarting>(l)[^1].Session.Dispose();
        }
        foreach (var l in fight) l.RogueDone(new DuelStep.DuelOver(0, 1, false) { Before = null!, After = null! });
        await Until(() => all.All(l => l.ContestState!.Phase != ContestPhase.Dueling), "the duels are over");
        await Boons(all);
        await Same(all, $"after round {round}", ContestPhase.Running);
        foreach (var l in fight) _own[l] = (l.ContestState!.RunOf(l.MyId), l.ContestState.ScoreOf(l.MyId));
        foreach (var l in fight) l.ReportProgress(-1, _own[l].Score, _own[l].Mine);
        await Until(() => all.All(l => fight.All(f => l.ContestState!.ViewFor(f.MyId).PvPPay is null)), "their card picks are reported");
    }

    private static Task Boons(Lobby[] all) => Until(() =>
    {
        foreach (var l in all)
            foreach (var d in l.ContestState!.ViewFor(l.MyId).Decisions.Where(d => !d.Made))
                if (d.Voting) l.VoteBoon(d.Recipient, d.Offers[0].Id); else l.PickBoon(d.Offers[0].Id);
        return all.All(l => l.ContestState!.Phase == ContestPhase.Running);
    }, "the boons are given");

    /// <summary>Everybody's run ends: the same standings on every computer.</summary>
    private async Task ToTheEnd(Lobby[] all)
    {
        foreach (var l in all.Where(l => !l.ContestState!.HasEnded(l.MyId))) l.ReportProgress(-1, _own[l].Score, _own[l].Mine, runOver: true);
        await Same(all, "the end", ContestPhase.Over);
        await Until(() => all.All(l => Events<LobbyEvent.RogueRunOver>(l).Count > 0), "the standings");
        Assert.Single(all.Select(l => string.Join(",", l.ContestState!.Standings().Select(s => (s.Id, s.Score.Total)))).Distinct());
    }

    /// <summary>On the map, with a step the others have not heard of. The line was lost: the step is still his. His game was closed: the last run the host knows. Then the next round is with him.</summary>
    [Theory]
    [InlineData(2, false)]
    [InlineData(3, false)]
    [InlineData(4, true)]
    public async Task Back_on_the_map(int players, bool restarted)
    {
        var all = await Start(players);
        Walk(all[1]);
        await Until(() => all.All(l => l.ContestState!.RunOf(all[1].MyId).Done.Count == 1), "his first room is known");
        await Lost(all[1], all.Where(l => l != all[1]).ToArray());
        Walk(all[1], report: false);          // done on his own screen as the line went: nobody heard of it
        (all[1], var into) = await Back(all[0], all[1], restarted);
        Assert.Equal((restarted ? 1 : 2, false, false, !restarted, false), (into.Mine.Done.Count, into.AtGate, into.Ended, into.IsOwn, into.StartPack));
        Assert.Equal(restarted ? 1 : 2, into.Score.Total);
        await Until(() => all.All(l => l.ContestState!.RunOf(all[1].MyId).Done.Count == into.Mine.Done.Count), "everybody has his run");
        await Same(all, "back");
        foreach (var l in all) WalkToTheNextRound(l);
        await Round(all, all, 0);
        await ToTheEnd(all);
    }

    /// <summary>Before his first room, after a restart: the pack of the start is open again. With his own screen still there it is not given twice.</summary>
    [Fact]
    public async Task Back_before_the_first_room()
    {
        var all = await Start(2);
        await Lost(all[1], all[0]);
        (all[1], var into) = await Back(all[0], all[1], restarted: true);
        Assert.True(into.StartPack);
        await Lost(all[1], all[0]);
        (all[1], into) = await Back(all[0], all[1]);
        Assert.False(into.StartPack);
        var (run, score) = _own[all[1]];
        all[1].ReportProgress(-1, score, Runs.GainCards(run, RunRewards.StartPackOffer(run, Pack)!.Cards, Pack, CardDestination.MainDeck));          // taken, and known to the others
        await Until(() => all[0].ContestState!.RunOf(all[1].MyId).Deck!.Cards.Sum(c => c.Copies) > run.Deck!.Cards.Sum(c => c.Copies), "the pack is taken");
        await Lost(all[1], all[0]);
        (all[1], into) = await Back(all[0], all[1], restarted: true);
        Assert.False(into.StartPack);
        await Same(all, "back");
    }

    /// <summary>In a fight of his own run: it is a new try with fresh dice, also when only the host's copy is left, because the screens report the try when the fight starts. No gold, no point.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Back_in_a_fight_of_his_own(bool restarted)
    {
        var all = await Start(2);
        var node = Runs.NextNodes(_own[all[1]].Mine).First(n => Runs.LeadsToFight(_own[all[1]].Mine, n));
        var before = RunDuels.Duel(Runs.CountFightTry(_own[all[1]].Mine, node), node, Pack, null).Plan.Seed;
        _own[all[1]] = (Runs.CountFightTry(_own[all[1]].Mine, node), new PlayerScore());
        all[1].ReportProgress(-1, _own[all[1]].Score, _own[all[1]].Mine);          // what the screens send as the fight starts
        await Same(all, "the try is counted");
        await Lost(all[1], all[0]);
        (all[1], var into) = await Back(all[0], all[1], restarted);
        Assert.NotEqual(before, RunDuels.Duel(Runs.CountFightTry(into.Mine, node), node, Pack, null).Plan.Seed);
        Assert.Equal((0, 0, 0), (into.Mine.Done.Count, into.Mine.Gold, into.Score.Total));
        await ToTheEnd(all);
    }

    /// <summary>One, two and three rounds behind: a round that is over is passed by, without a duel, and nobody waits there; he is in again from the first round that has not begun.</summary>
    [Theory]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(2, true)]
    [InlineData(3, false)]
    public async Task Rounds_behind(int behind, bool restarted)
    {
        var all = await Start(3);
        Walk(all[1]);
        await Until(() => all[0].ContestState!.RunOf(all[1].MyId).Done.Count == 1, "his first room is known");
        var rest = new[] { all[0], all[2] };
        await Lost(all[1], rest);
        for (int r = 0; r < behind; r++) { foreach (var l in rest) WalkToTheNextRound(l); await Round(rest, rest, r); if (r == 2) foreach (var l in rest) NextFloor(l); }
        (all[1], _) = await Back(all[0], all[1], restarted);
        await Same(all, "back", ContestPhase.Running);
        foreach (var l in rest) Assert.Equal(behind, WalkToTheNextRound(l));
        await Until(() => all.All(l => l.ContestState!.Gate is { } g && g.Arrived.Count == 2), "the others are at the next round");
        await Task.Delay(100);
        Assert.Equal(ContestPhase.Running, all[0].ContestState!.Phase);          // CONTROL: he is in it, so it waits for him
        while (_own[all[1]].Mine.Done.Count < 12 || behind == 3)
        {
            if (Runs.NextNodes(_own[all[1]].Mine) is [{ Kind: EventKind.Boss }]) { Walk(all[1]); NextFloor(all[1]); }
            if (Walk(all[1]) >= 0) break;
        }
        await Round(all, all, behind);
        await ToTheEnd(all);

        void NextFloor(Lobby l)
        {
            while (!Runs.IsFloorCleared(_own[l].Mine)) Walk(l);
            _own[l] = (Runs.NextFloor(_own[l].Mine)!, _own[l].Score);
            l.ReportProgress(-1, _own[l].Score, _own[l].Mine);
        }
    }

    /// <summary>He comes back while the others fight a round: he goes on with his own run meanwhile, his score counts, and when he is at the next round before the others are out of this one, the round knows it.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Back_during_a_round_of_the_others(bool hurries)
    {
        var all = await Start(3);
        var rest = new[] { all[0], all[2] };
        await Lost(all[1], rest);
        foreach (var l in rest) WalkToTheNextRound(l);
        await Until(() => rest.All(l => l.ContestState!.Phase == ContestPhase.Dueling), "the others fight");
        (all[1], var into) = await Back(all[0], all[1]);
        Assert.False(into.AtGate);
        await Same(all, "back", ContestPhase.Dueling);
        if (hurries) Assert.Equal(1, WalkToTheNextRound(all[1])); else Walk(all[1]);
        int rooms = _own[all[1]].Mine.Done.Count;
        await Until(() => all.All(l => l.ContestState!.RunOf(all[1].MyId).Done.Count == rooms && l.ContestState.ScoreOf(all[1].MyId).Total == rooms), "his report counts in the middle of the round");
        await Same(all, "in the round", ContestPhase.Dueling);
        await EndTheDuels(all, rest);
        Assert.Equal(hurries, all[2].ContestState!.Gate is { Round: 1 } g && g.Arrived.SequenceEqual(new[] { all[1].MyId }));
        foreach (var l in hurries ? rest : all) WalkToTheNextRound(l);
        await Round(all, all, 1);
        await ToTheEnd(all);
    }

    /// <summary>He waits at the round's gate as the line goes. Back before it opens: he still waits and is in it. The others end their runs meanwhile: he meets a computer.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task Back_at_the_gate(bool restarted, bool arrivalLost)
    {
        var all = await Start(3);
        if (arrivalLost) { ReturnParts.Cut(all[1]); await Until(() => all[0].ContestState!.IsLeft(all[1].MyId), "gone"); do { } while (Walk(all[1], report: false) < 0); }
        else { WalkToTheNextRound(all[1]); await Until(() => all[0].ContestState!.Gate is not null, "he is at the gate"); await Lost(all[1], all[0], all[2]); }
        (all[1], var into) = await Back(all[0], all[1], restarted, atGate: true);
        Assert.Equal((true, arrivalLost), (into.AtGate, into.IsOwn));
        await Until(() => all.All(l => l.ContestState!.Gate is { } g && g.Arrived.Contains(all[1].MyId)), "his arrival is known");
        await Same(all, "back", ContestPhase.Running);
        WalkToTheNextRound(all[0]);
        WalkToTheNextRound(all[2]);
        await Round(all, all, 0);
        await ToTheEnd(all);
    }

    /// <summary>The line goes in his PvP duel, and he is back before the round is over: it ends as it did, he gives the boon he owes himself, and his run has what the round gave it. Then the other one goes too: nobody is
    /// left to report the duel, and the round still ends.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Back_during_his_own_round(bool theOtherGoesToo)
    {
        var all = await Start(3);
        foreach (var l in all) WalkToTheNextRound(l);
        await Until(() => all.All(l => l.ContestState!.Phase == ContestPhase.Dueling && Events<LobbyEvent.RogueFightStarting>(l).Count == 1), "the round is on");
        // whoever has a guest against them: the pairing is the seed's
        var pair = all[0].ContestState!.Pairing!;
        var gone = all.Skip(1).First(l => pair.OpponentOf(l.MyId) is not null);
        int at = Array.IndexOf(all, gone);
        var foe = all.Single(l => l.MyId == pair.OpponentOf(gone.MyId));
        await Lost(gone, all.Where(l => l != gone).ToArray());
        var kept = ((GuestLobby)gone).Kept!;
        var (again, why) = await GuestLobby.Join(Pack, kept.Address, kept.Player, null, back: kept, places: new PlaceStore(_folder));
        Assert.True(again is { IsBack: true }, why);
        _open.Add(again!);
        all[at] = again!;
        await Until(() => again!.ContestState is not null, "back");
        await Same(all, "back in the round", ContestPhase.Dueling);
        var into = RunReturn.Into(again!.ContestState!.ViewFor(again.MyId), again.MyId, new OwnRun(_own[gone].Mine, _own[gone].Score, AtGate: true, Over: false), Pack);
        Assert.Equal((true, false), (into.AtGate, into.IsOwn));
        _own[again] = (into.Mine, into.Score);
        var here = all.ToList();
        if (theOtherGoesToo && foe is GuestLobby) { await Lost(foe, all.Where(l => l != foe).ToArray()); here.Remove(foe); }
        else if (!Events<LobbyEvent.RogueFightStarting>(foe)[^1].Session.IsRunning) { }
        foreach (var l in here.Where(l => l != again))
        {
            Events<LobbyEvent.RogueFightStarting>(l)[^1].Session.Dispose();
            l.RogueDone(new DuelStep.DuelOver(0, 1, false) { Before = null!, After = null! });
        }
        await Boons(here.ToArray());
        await Same(here.ToArray(), "after the round", ContestPhase.Running);
        Assert.NotNull(again.ContestState.BoonOf(again.MyId));
        await ToTheEnd(here.ToArray());
    }

    /// <summary>His line goes in the middle of their duel, and the one who stayed hears that it broke off: who stayed has won the round, as when he had fled. Their pages know the mana, and the boon they then gave.</summary>
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public async Task Who_stays_wins_the_round_when_the_others_line_is_lost(int players)
    {
        var all = await Start(players);
        foreach (var l in all) WalkToTheNextRound(l);
        await Until(() => all.All(l => l.ContestState!.Phase == ContestPhase.Dueling && Events<LobbyEvent.RogueFightStarting>(l).Count == 1), "the round is on");
        var pair = all[0].ContestState!.Pairing!;
        var gone = all.Skip(1).First(l => pair.OpponentOf(l.MyId) is not null);
        var stays = all.Single(l => l.MyId == pair.OpponentOf(gone.MyId));
        var rest = all.Where(l => l != gone).ToArray();
        await Lost(gone, rest);
        DuelStep.DuelOver? over = null;
        await Task.Run(() => new AutoPlayer(Events<LobbyEvent.RogueFightStarting>(stays)[^1].Session, AutoPlayer.Policy.Sensible, 1).Run(TimeSpan.FromSeconds(20), s => over = s as DuelStep.DuelOver ?? over));
        Assert.Equal((DuelEnding.ConnectionLost, (int?)null), (over!.Ending, over.Winner));
        stays.RogueDone(over);
        await Until(() => rest.All(l => l.ContestState!.ScoreOf(stays.MyId).PvPWins == 1 && l.ContestState.ScoreOf(gone.MyId).PvPWins == 0), "the one who stayed has the win on every computer");

        foreach (var l in rest.Where(l => l != stays))
        {
            Events<LobbyEvent.RogueFightStarting>(l)[^1].Session.Dispose();
            l.RogueDone(new DuelStep.DuelOver(0, 1, false) { Before = null!, After = null! });
        }
        await Until(() => stays.ContestState!.Phase == ContestPhase.Awarding, "the boons");
        var view = stays.ContestState!.ViewFor(stays.MyId);
        Assert.Equal((RunGear.ManaOf(view.Me, stays.RunCards), RunGear.MaxMana(view.Me, stays.RunCards)), (view.Mana, view.MaxMana));
        Assert.True(view.MaxMana > 0);
        if (view.Decisions.FirstOrDefault(d => !d.Voting && !d.Made) is { } owed && players == 3)          // the third wizard's choices keep the award open
        {
            Assert.Null(owed.Chosen);
            stays.PickBoon(owed.Offers[1].Id);
            await Until(() => stays.ContestState.Phase != ContestPhase.Awarding || stays.ContestState.ViewFor(stays.MyId).Decisions.Any(d => d.Recipient == owed.Recipient && d.Chosen == owed.Offers[1].Id), "their page knows which boon they gave");
        }
    }

    /// <summary>The boon he owed was given for him while he was away: it stays. And a round he won pays once, also when the line went before he heard of it.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Back_after_his_own_round(bool restarted)
    {
        var all = await Start(2);
        foreach (var l in all) WalkToTheNextRound(l);
        await Until(() => all.All(l => Events<LobbyEvent.RogueFightStarting>(l).Count == 1), "the duel");
        foreach (var l in all) Events<LobbyEvent.RogueFightStarting>(l)[^1].Session.Dispose();
        all[1].RogueDone(new DuelStep.DuelOver(0, 1, false) { Before = null!, After = null! });          // he won
        await Until(() => all.All(l => l.ContestState!.Phase == ContestPhase.Awarding), "the boons");
        await Until(() => all[1].ContestState!.ViewFor(all[1].MyId).Decisions.Count == 1, "he owes one");
        await Lost(all[1], all[0]);
        string his = all[0].ContestState!.ViewFor(1).Decisions.Count == 0 ? "" : "?";
        Assert.Equal("", his);
        (all[1], _) = await Back(all[0], all[1], restarted, atGate: true);          // before the host gives the boon it owes him: he is paid when the round ends
        await Same(all, "back", ContestPhase.Awarding);
        await Boons(all);
        await Same(all, "after the round", ContestPhase.Running);
        int gold = all[0].ContestState!.RunOf(all[1].MyId).Gold;
        Assert.True(gold > _own[all[1]].Mine.Gold, "the room paid the winner");
        await Lost(all[1], all[0]);
        (all[1], var into) = await Back(all[0], all[1], restarted, atGate: true);
        Assert.Equal((gold, false, false), (into.Mine.Gold, into.IsOwn, into.AtGate));
        Assert.NotNull(all[1].ContestState!.ViewFor(all[1].MyId).PvPPay);          // its card picks are still his
        Assert.Equal(1, into.Score.PvPWins);
        await Same(all, "back again");
        await ToTheEnd(all);
    }

    /// <summary>Everybody else's run ended while he was away, so the standings were out: his own run still waits for him. He is back, the contest is open again, he meets a computer in the rounds, and the standings come
    /// once more when he is done.</summary>
    [Fact]
    public async Task Back_when_everybody_else_has_ended()
    {
        var all = await Start(3);
        Walk(all[1]);
        await Until(() => all[0].ContestState!.RunOf(all[1].MyId).Done.Count == 1, "his first room is known");
        var rest = new[] { all[0], all[2] };
        await Lost(all[1], rest);
        foreach (var l in rest) l.ReportProgress(-1, new PlayerScore(Fights: 1), _own[l].Mine, runOver: true);
        await Until(() => rest.All(l => l.ContestState!.Phase == ContestPhase.Over), "the standings");
        (all[1], var into) = await Back(all[0], all[1]);
        Assert.False(into.Ended);
        await Same(all, "back", ContestPhase.Running);
        WalkToTheNextRound(all[1]);
        await Round(all, new[] { all[1] }, 0);
        await ToTheEnd(all);
        Assert.Equal(all[1].MyId, all[0].ContestState!.Standings()[0].Id);
    }

    /// <summary>Whose run had ended (fallen, or left on purpose) watches with their score, and nothing they send changes it. Also when only their own screen knew that it had ended.</summary>
    [Theory]
    [InlineData("reported")]
    [InlineData("left")]
    [InlineData("only here")]
    public async Task Back_with_a_run_that_has_ended(string how)
    {
        var all = await Start(3);
        Walk(all[1]);
        await Until(() => all[0].ContestState!.RunOf(all[1].MyId).Done.Count == 1, "his first room is known");
        var rest = new[] { all[0], all[2] };
        if (how != "only here") all[1].ReportProgress(-1, _own[all[1]].Score, _own[all[1]].Mine, runOver: true);
        if (how == "left") { all[1].Dispose(); await Until(() => rest.All(l => l.ContestState!.IsLeft(all[1].MyId)), "he left"); }
        else { if (how == "reported") await Until(() => rest.All(l => l.ContestState!.HasEnded(all[1].MyId)), "his run ended"); await Lost(all[1], rest); }
        (all[1], var into) = await Back(all[0], all[1], restarted: how == "left", over: how == "only here");
        Assert.Equal((true, 1), (into.Ended, into.Score.Total));
        await Until(() => all.All(l => l.ContestState!.HasEnded(all[1].MyId)), "his run has ended everywhere");
        await Same(all, "back");
        foreach (var l in rest) WalkToTheNextRound(l);
        await Round(all, rest, 0);          // he is not in it
        await ToTheEnd(all);
        Assert.Contains((all[1].MyId, 1), all[2].ContestState!.Standings().Select(s => (s.Id, s.Score.Total)));
    }
}
