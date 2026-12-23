using System.Diagnostics;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests;

/// <summary>[playtest 0.8.4.4, item 3] A line lost in the middle of a co-op fight, over real loopback sockets: the fight waits for the player, after a while the computer plays for them, and in both cases they play on in the
/// SAME fight when they are back. Every computer must have seen the same duel, step by step.</summary>
[Collection(Alone.Name)]
public sealed class RogueFightReturnTests : IDisposable
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private static readonly (string Name, string School)[] People = { ("Hosty", "fire"), ("Ben", "ice"), ("Cy", "life"), ("Dee", "storm") };
    /// <summary>A fight that lasts: an ordinary one of the first floor is often over in round 2.</summary>
    private const EventKind Room = EventKind.Boss;
    private readonly List<IDisposable> _open = new();
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "wd-fight-return-" + Guid.NewGuid().ToString("N"));
    private TimeSpan _waits = TimeSpan.FromSeconds(60);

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

    /// <summary>One player at a computer: their lobby, their duel, and a hand that plays it on a thread of its own up to <see cref="PlayTo"/> rounds.</summary>
    private sealed class Seated : IDisposable
    {
        private readonly Thread _hand;
        private volatile bool _stop;
        public Lobby Lobby { get; }
        public List<LobbyEvent> Events { get; } = new();
        public volatile DuelSession? Session;
        public volatile int PlayTo;             // up to this round they choose
        public volatile DuelStep.DuelOver? Over;
        public volatile Exception? Error;
        public readonly List<string> Seen = new();
        public readonly List<DuelStep> Steps = new();
        public int Chose;
        public int Round => Session?.View.Round ?? 0;
        public bool Finish = true;              // tells the lobby that the fight is over, as the screen does

        public Seated(Lobby lobby, int playTo, int seed, AutoPlayer.Policy policy)
        {
            Lobby = lobby;
            PlayTo = playTo;
            _hand = new Thread(() =>
            {
                try { Run(seed, policy); }
                catch (Exception ex) { Error = ex; }
            }) { IsBackground = true };
            _hand.Start();
        }

        public LobbyEvent[] News { get { lock (Events) return Events.ToArray(); } }

        private void Run(int seed, AutoPlayer.Policy policy)
        {
            AutoPlayer? auto = null;
            while (!_stop)
            {
                while (Lobby.TryTake() is { } e)
                {
                    lock (Events) Events.Add(e);
                    if (e is LobbyEvent.RogueFightStarting f && Session is null) { Session = f.Session; auto = new AutoPlayer(f.Session, policy, seed); }
                }
                if (Session is not { } duel || Over is not null) { Thread.Sleep(2); continue; }
                if (duel.Error is { } wrong) throw wrong;
                if (duel.TryTake() is { } step)
                {
                    lock (Seen) { Steps.Add(step); if (step is not DuelStep.ChoosePrompt) Seen.Add(SharedDuelTests.Neutral(step, 0)); }
                    duel.Finished(step);
                    if (step is DuelStep.DuelOver over) { if (Finish) Lobby.RogueDone(over); Over = over; }
                }
                else if (duel.IsChoosing && !duel.HasHeldPick && duel.View.Round <= PlayTo) { auto!.ActOnce(duel.View); Interlocked.Increment(ref Chose); }
                else duel.WaitForWork(3);
            }
        }

        public void Stop() { _stop = true; _hand.Join(); }
        public void Dispose() => Stop();
    }

    private static Run First(string school, EventKind kind)
    {
        var run = Runs.New(4711, school, 1, Pack);
        int row = run.Map.Nodes.Min(n => n.Row);
        return run with { Map = run.Map with { Nodes = run.Map.Nodes.Select(n => n.Row == row ? n with { Kind = kind } : n).ToArray() } };
    }

    private Seated Sit(Lobby lobby, int playTo, int seed = 1, AutoPlayer.Policy policy = AutoPlayer.Policy.Random)
    {
        var s = new Seated(lobby, playTo, seed + lobby.MyId * 31, policy);
        _open.Add(s);
        return s;
    }

    /// <summary>A party in its first fight; everybody chooses up to round <paramref name="playTo"/>.</summary>
    private async Task<Seated[]> Fight(int players, int playTo, int seed = 1, Func<string, Run, Run>? change = null, AutoPlayer.Policy policy = AutoPlayer.Policy.Random)
    {
        var store = new RunStore(_folder);
        foreach (var (name, school) in People.Take(players)) Assert.True(store.Save(name, change is null ? First(school, Room) : change(name, First(school, Room))));
        var host = HostLobby.Open(Pack, "Hosty", new DuelChoices { Format = DuelFormat.PvPAlternating, SideSize = 2, PlayerSchool = "fire" }, out string? why, port: 0);
        Assert.True(host is not null, why);
        _open.Add(host!);
        (host!.RunSaves, host.FightWaits) = (store, _waits);
        var all = new List<Lobby> { host };
        for (int i = 1; i < players; i++)
        {
            var (guest, no) = await GuestLobby.Join(Pack, $"127.0.0.1:{host.Port}", People[i].Name, People[i].School);
            Assert.True(guest is not null, no);
            _open.Add(guest!);
            all.Add(guest!);
        }
        host.GoTo(LobbyStep.Roguelike);
        host.SetRoguelike(RoguelikeMode.Coop);
        await Until(() => all.All(l => l.State.Roguelike == RoguelikeMode.Coop), "everybody sees the co-op page");
        Assert.Null(host.ResumeRoguelike(store, null));
        await Until(() => all.All(l => l.RogueState is not null), "every computer has the run");
        int room = host.RogueState!.LegalNodes()[0].Id;
        foreach (var l in all) l.VotePath(room);
        var seated = all.Select(l => Sit(l, playTo, seed, policy)).ToArray();
        await Until(() => seated.All(s => s.Session is not null), "the fight");
        return seated;
    }

    private static string State(params Seated[] all) => string.Join(" | ", all.Select(s => $"{s.Lobby.Me.Name}: round {s.Round} choosing {s.Session?.IsChoosing} held {s.Session?.HasHeldPick} waits {s.Session?.WaitingFor} over {s.Over?.Ending} error {s.Error?.Message} last {(s.Steps.Count > 0 ? s.Steps[^1].GetType().Name : "-")}"));

    private static async Task UntilAt(Seated[] all, Func<bool> done, string what, double seconds = 10)
    {
        var sw = Stopwatch.StartNew();
        while (!done()) { Assert.True(sw.Elapsed.TotalSeconds < seconds, $"This did not happen: {what}. {State(all)}"); await Task.Delay(3); }
    }

    private static async Task Lose(Seated who)
    {
        who.Stop();
        ReturnParts.Cut(who.Lobby);
        who.Session?.Dispose();
        await Task.Yield();
    }

    private async Task<Seated> Return(Seated host, Seated gone, int playTo, int seed = 1, AutoPlayer.Policy policy = AutoPlayer.Policy.Random)
    {
        var kept = ((GuestLobby)gone.Lobby).Kept;
        Assert.NotNull(kept);
        var (back, no) = await GuestLobby.Join(Pack, $"127.0.0.1:{((HostLobby)host.Lobby).Port}", kept!.Player, null, back: kept);
        Assert.True(back is not null, no);
        _open.Add(back!);
        Assert.True(back!.IsBack);
        return Sit(back, playTo, seed + 7, policy);
    }

    private static void Same(params Seated[] all)
    {
        foreach (var s in all) Assert.Null(s.Error);
        foreach (var s in all) Assert.Equal(DuelEnding.Fought, s.Over!.Ending);
        var first = PickOrder.Agreed(all[0].Seen, returns: true);
        foreach (var s in all.Skip(1)) Assert.Equal(first, PickOrder.Agreed(s.Seen, returns: true));
    }

    private static async Task ToTheEnd(params Seated[] all)
    {
        foreach (var s in all) s.PlayTo = int.MaxValue;
        await Until(() => all.All(s => s.Over is not null || s.Error is not null), $"the end of the fight; {string.Join(" ", all.Select(s => $"{s.Lobby.Me.Name}:r{s.Round}{(s.Session!.IsChoosing ? " chooses" : "")} waits for {s.Session.WaitingFor}"))}", 40);
    }

    private static async Task SameRun(params Seated[] all)
    {
        var sw = Stopwatch.StartNew();
        while (true)
        {
            bool there = all[0].Lobby.RogueState!.Phase != RoguePhase.Fighting;      // looked at first: a host that goes on between the two looks must not count
            var states = all.Select(s => ReturnParts.All(s.Lobby)).ToArray();
            if (states.Distinct().Count() == 1 && there) return;
            Assert.True(sw.Elapsed.TotalSeconds < 15, $"The runs are not the same: {ReturnParts.Differs(states)}");
            await Task.Delay(5);
        }
    }

    /// <summary>He is back while the fight waits: nobody played for him, he chooses his very turn, and the fight goes on to its end as if nothing had been.</summary>
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public async Task Back_while_the_fight_waits(int players)
    {
        var all = await Fight(players, playTo: 1);
        await Until(() => all.All(s => s.Round == 2 && s.Session!.IsChoosing), "round 2");
        var ben = all[1];
        await Lose(ben);
        var rest = all.Where(s => s != ben).ToArray();
        await Until(() => rest.All(s => s.Session!.Away is { SecondsLeft: > 50 and <= 60 }), "the others see that the fight waits, and for how long");
        Assert.All(rest, s => Assert.Equal(new Seat(0, 1), s.Session!.Away!.Value.Seat));
        foreach (var s in rest) s.PlayTo = 2;
        await Task.Delay(300);
        Assert.All(rest, s => Assert.Equal(2, s.Round));             // it waits
        all[1] = ben = await Return(all[0], ben, playTo: 1);
        await Until(() => ben.Session?.IsChoosing == true, "he may choose");
        Assert.Equal(2, ben.Round);
        await Until(() => rest.All(s => s.Session!.Away is null), "nobody waits any more");
        await ToTheEnd(all);
        Same(all);
        Assert.All(all, s => Assert.DoesNotContain(s.Steps, x => x is DuelStep.PersonLeft or DuelStep.PersonBack));
        Assert.True(ben.Chose > 0);
        await SameRun(all);
    }

    /// <summary>The wait is over before he is back: the computer plays for him, and from the next round but one he plays himself again.</summary>
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public async Task Back_after_the_computer_took_over(int players)
    {
        _waits = TimeSpan.FromMilliseconds(100);
        var all = await Fight(players, playTo: 1);
        await Until(() => all.All(s => s.Round == 2 && s.Session!.IsChoosing), "round 2");
        await Lose(all[1]);
        var rest = all.Where((_, i) => i != 1).ToArray();
        foreach (var s in rest) s.PlayTo = 2;
        await UntilAt(rest, () => rest.All(s => s.Round == 3 && s.Session!.IsLive), "the fight goes on without him");
        all[1] = await Return(all[0], all[1], playTo: int.MaxValue);
        await Until(() => all[1].Session is not null, "he is in the fight");
        await ToTheEnd(all);
        Same(all);
        Assert.All(all, s =>
        {
            Assert.Single(s.Steps.OfType<DuelStep.PersonLeft>());
            var back = Assert.Single(s.Steps.OfType<DuelStep.PersonBack>());
            Assert.Equal((new Seat(0, 1), 4), (back.Seat, back.Before.Round));
            Assert.Contains("plays on", back.Log.Single().ToString());
        });
        Assert.True(all[1].Chose > 0);
        await SameRun(all);
    }

    /// <summary>Lines go at any moment, also while cards are drawn and thrown away, several times, for a short or a long time: every computer sees one and the same duel to its end.</summary>
    [Theory]
    [InlineData(1, 0)]
    [InlineData(2, 30)]
    [InlineData(3, 0)]
    [InlineData(4, 60)]
    [InlineData(5, 5)]
    [InlineData(6, 1000)]
    public async Task Lines_that_go_again_and_again(int seed, int waits)
    {
        _waits = TimeSpan.FromMilliseconds(waits);
        var dice = new Random(seed);
        var all = await Fight(3, playTo: int.MaxValue, seed);
        for (int i = 0; i < 6; i++)
        {
            await Task.Delay(dice.Next(60));
            int who = 1 + dice.Next(2);
            if (all[0].Over is not null) break;
            await Lose(all[who]);
            await Task.Delay(dice.Next(120));
            all[who] = await Return(all[0], all[who], playTo: int.MaxValue, seed: seed + i);
        }
        await Until(() => all[0].Over is not null || all.Any(s => s.Error is not null), "the end", 40);
        Assert.All(all, s => Assert.Null(s.Error));
        var fought = all.Where(s => s.Session is not null).ToArray();
        await Until(() => fought.All(s => s.Over is not null || s.Error is not null), "everybody's end");
        Same(fought);
        await SameRun(all);
    }

    /// <summary>A fighter whose wizard can not choose keeps nobody waiting: knocked out in the first rounds, then the line goes.</summary>
    [Fact]
    public async Task Nobody_waits_for_a_wizard_who_is_knocked_out()
    {
        var all = await Fight(3, playTo: int.MaxValue, change: (name, run) => name == "Ben" ? run with { Health = 1 } : run);
        await Until(() => all.All(s => s.Over is not null || s.Session!.View.Wizards.First(w => w.Seat == new Seat(0, 1)).HealthLeft == 0), "Ben is knocked out", 40);
        if (all[0].Over is not null) return;
        await Lose(all[1]);
        var clock = Stopwatch.StartNew();
        await ToTheEnd(all[0], all[2]);
        Assert.True(clock.Elapsed.TotalSeconds < 30, "It waited for somebody who could not choose.");
        Same(all[0], all[2]);
    }

    /// <summary>He closed his game in the fight: the computer plays at once, nobody waits. He opens it again and plays on.</summary>
    [Fact]
    public async Task Left_on_purpose_and_back()
    {
        var all = await Fight(2, playTo: 1);
        await Until(() => all.All(s => s.Round == 2 && s.Session!.IsChoosing), "round 2");
        all[1].Stop();
        var kept = ((GuestLobby)all[1].Lobby).Kept;
        all[1].Lobby.Dispose();
        all[0].PlayTo = 2;
        await Until(() => all[0].Round == 3 && all[0].Session!.IsLive, "nobody waits for him");
        Assert.NotNull(kept);
        all[1] = await Return(all[0], all[1], playTo: int.MaxValue);
        await Until(() => all[1].Session is not null, "he is in the fight");
        await ToTheEnd(all);
        Same(all);
        Assert.Empty(all[0].Over!.Fleers);          // he fought it to the end
        await SameRun(all);
    }

    /// <summary>He fled the fight and then lost his line: that fight is over for him, he watches the rest.</summary>
    [Fact]
    public async Task Who_fled_the_fight_does_not_get_it_back()
    {
        var all = await Fight(2, playTo: 1);
        await Until(() => all.All(s => s.Round == 2 && s.Session!.IsChoosing), "round 2");
        all[1].Session!.Flee();
        await Until(() => all[1].Over is not null && !all[0].Lobby.State.People.First(p => p.Name == "Ben").InDuel, "he fled");
        await Lose(all[1]);
        await Until(() => all[0].Lobby.State.People.All(p => p.Name != "Ben"), "the host knows");
        all[1] = await Return(all[0], all[1], playTo: int.MaxValue);
        await Until(() => all[1].News.OfType<LobbyEvent.Watching>().Any(), "he watches");
        Assert.Null(all[1].Session);
        all[0].PlayTo = int.MaxValue;
        await Until(() => all[0].Over is not null, "the end");
        await SameRun(all);
    }

    /// <summary>The host's wizard fled while the fight waits for the only other one: it is not over, he comes back and fights it to its end alone.</summary>
    [Fact]
    public async Task The_fight_is_not_over_while_it_waits_for_somebody()
    {
        var all = await Fight(2, playTo: 1);
        await Until(() => all.All(s => s.Round == 2 && s.Session!.IsChoosing), "round 2");
        await Lose(all[1]);
        await Until(() => all[0].Session!.Away is not null, "the fight waits");
        all[0].Session!.Flee();
        await Until(() => all[0].Over is not null, "the host fled");
        Assert.Equal(RoguePhase.Fighting, all[0].Lobby.RogueState!.Phase);
        all[1] = await Return(all[0], all[1], playTo: int.MaxValue);
        await Until(() => all[1].Over is not null || all[1].Error is not null, "he fights it to its end", 40);
        Assert.Null(all[1].Error);
        Assert.Equal(DuelEnding.Fought, all[1].Over!.Ending);
        await SameRun(all);
    }

    /// <summary>The same, and he does not come back: when the wait is over so is the fight.</summary>
    [Fact]
    public async Task The_fight_is_over_when_nobody_comes_back()
    {
        _waits = TimeSpan.FromMilliseconds(400);
        var all = await Fight(2, playTo: 1);
        await Until(() => all.All(s => s.Round == 2 && s.Session!.IsChoosing), "round 2");
        await Lose(all[1]);
        await Until(() => all[0].Session!.Away is not null, "the fight waits");
        all[0].Session!.Flee();
        await Until(() => all[0].Over is not null, "the host fled");
        await Until(() => all[0].Lobby.RogueState!.Phase != RoguePhase.Fighting, "the fight is over");
    }

    /// <summary>A replay of a fight somebody lost and came back into goes as the fight went, at every computer that saved one, also after the file was written and read.</summary>
    [Fact]
    public async Task The_replay_of_such_a_fight()
    {
        _waits = TimeSpan.FromMilliseconds(50);
        var all = await Fight(2, playTo: 1);
        await Until(() => all.All(s => s.Round == 2 && s.Session!.IsChoosing), "round 2");
        await Lose(all[1]);
        all[0].PlayTo = 2;
        await Until(() => all[0].Round == 3, "round 3");
        all[1] = await Return(all[0], all[1], playTo: int.MaxValue);
        await Until(() => all[1].Session is not null, "he is in the fight");
        await ToTheEnd(all);
        var fight = PickOrder.Agreed(all[0].Seen, returns: true);
        foreach (var s in all)
        {
            string path = Path.Combine(_folder, $"{s.Lobby.MyId}.wdreplay");
            s.Session!.Record("A fight", "test").Save(path);
            var replay = Replay.Load(Pack, path, out string? why);
            Assert.True(replay is not null, why);
            using var again = replay!.Play(Pack);
            var seen = new List<string>();
            var clock = Stopwatch.StartNew();
            while (seen.Count == 0 || !seen[^1].StartsWith("DuelOver", StringComparison.Ordinal))
            {
                Assert.True(clock.Elapsed.TotalSeconds < 20 && again.Error is null, $"The replay stands still in round {again.View.Round}. {again.Error}");
                if (again.TryTake() is not { } step) { again.WaitForWork(3); continue; }
                seen.Add(SharedDuelTests.Neutral(step, 0));
                again.Finished(step);
            }
            Assert.Equal(fight, PickOrder.Agreed(seen, returns: true));
        }
    }
}
