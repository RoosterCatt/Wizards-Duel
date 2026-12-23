using System.Collections.Concurrent;
using System.Diagnostics;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;

namespace ArcanaDuel.Play.Tests;

/// <summary>
/// Item 12 (Coordinator, 2026-12-07): MULTIPLAYER PvE take-back, host-as-judge. A person's pick travels as a tentative; a take-back as a
/// retraction; the host sends ONE "side locked" message once every living person on a side holds a pick, and every computer resolves ONLY
/// those locked picks. So no race lets two computers resolve different picks: a take-back that reaches the host after the lock is refused.
/// These tests prove the judge's lock logic directly and prove that several real sessions, wired through the real <see cref="DuelJudge"/>,
/// all resolve the same duel even while a take-back races the last pick. Each names its control.
/// </summary>
public sealed class TakeBackMpTests
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private static readonly Seat A = new(0, 0), B = new(0, 1), C = new(0, 2);

    // ---------------------------------------------------------------- the judge alone ----------------------------------------------------------------

    [Fact]
    public void A_side_locks_only_when_every_person_on_it_holds_a_pick()
    {
        var judge = new DuelJudge(new Dictionary<Seat, int> { [A] = 0, [B] = 0, [C] = 0 });
        var (pa, pb, pc) = (Cast(1), Cast(2), Cast(3));

        Assert.Null(judge.Tentative(A, 1, pa).Lock);        // one in
        Assert.Null(judge.Tentative(B, 1, pb).Lock);        // two in
        var v = judge.Tentative(C, 1, pc);                  // the last one completes the side
        Assert.Equal(0, v.Lock);
        Assert.Equal(new[] { pa, pb, pc }, v.Picks.Select(p => p.What).ToArray());   // ordered by seat
        Assert.Equal(new[] { A, B, C }, v.Picks.Select(p => p.Place).ToArray());

        // CONTROL: with one person still missing there is no lock. (Drop C's pick above and no Lock ever comes — the side waits forever,
        // which is exactly why the lock must not fire early.)
        var judge2 = new DuelJudge(new Dictionary<Seat, int> { [A] = 0, [B] = 0, [C] = 0 });
        Assert.Null(judge2.Tentative(A, 1, pa).Lock);
        Assert.Null(judge2.Tentative(B, 1, pb).Lock);
        // C never picks → still no lock
        Assert.Null(judge2.Tentative(A, 1, Cast(9)).Lock);  // A re-picks, still only two of three
    }

    [Fact]
    public void A_person_who_sits_the_round_out_is_counted_by_a_skip()
    {
        // A knocked-out / stunned / resting person sends a skip (null pick); the judge counts it so the side can still lock, and the skip
        // contributes no pick to resolve.
        var judge = new DuelJudge(new Dictionary<Seat, int> { [A] = 0, [B] = 0 });
        Assert.Null(judge.Tentative(A, 1, Cast(1)).Lock);
        var v = judge.Tentative(B, 1, null);               // B sits out
        Assert.Equal(0, v.Lock);
        Assert.Single(v.Picks);                            // only A's real pick resolves
        Assert.Equal(A, v.Picks[0].Place);
    }

    [Fact]
    public void A_take_back_before_the_lock_is_accepted_and_after_the_lock_is_refused()
    {
        var judge = new DuelJudge(new Dictionary<Seat, int> { [A] = 0, [B] = 0 });

        // Before the lock: A picks, then takes it back — accepted, and the side is not complete, so no lock yet.
        Assert.Null(judge.Tentative(A, 1, Cast(1)).Lock);
        var back = judge.Retract(A, 1);
        Assert.Null(back.Refused);                          // accepted
        Assert.Null(judge.Tentative(B, 1, Cast(2)).Lock);   // B in, but A took theirs back → still waiting
        var locked = judge.Tentative(A, 1, Cast(7));        // A re-picks → now the side locks, with the RE-pick
        Assert.Equal(0, locked.Lock);
        Assert.Equal(7, locked.Picks.First(p => p.Place == A).What.CardId);

        // After the lock: a take-back that arrives too late is refused and changes nothing.
        var late = judge.Retract(A, 1);
        Assert.Equal(A, late.Refused);
        Assert.Null(late.Lock);

        // CONTROL: the refusal rides on the round tag (round <= the side's locked round). Were that guard removed, the post-lock retract above
        // would come back with Refused == null (accepted) and the assertion Assert.Equal(A, late.Refused) would fail. The next round's pick is
        // gathered fresh and is independent.
        Assert.Null(judge.Tentative(A, 2, Cast(1)).Lock);
        Assert.Equal(0, judge.Tentative(B, 2, Cast(2)).Lock);
    }

    [Fact]
    public void A_stale_message_for_an_already_locked_round_does_nothing()
    {
        var judge = new DuelJudge(new Dictionary<Seat, int> { [A] = 0 });
        Assert.Equal(0, judge.Tentative(A, 1, Cast(1)).Lock);   // one-person side locks at once
        Assert.Null(judge.Tentative(A, 1, Cast(5)).Lock);       // a late tentative for round 1 is ignored (no second lock)
        Assert.Equal(A, judge.Retract(A, 1).Refused);           // a late take-back for round 1 is refused
        Assert.Equal(0, judge.Tentative(A, 2, Cast(2)).Lock);   // round 2 proceeds normally
    }

    [Fact]
    public void When_a_person_leaves_the_judge_stops_waiting_for_them()
    {
        var judge = new DuelJudge(new Dictionary<Seat, int> { [A] = 0, [B] = 0 });
        Assert.Null(judge.Tentative(A, 1, Cast(1)).Lock);   // A in, B still to pick
        var v = judge.Left(B);                              // B leaves → the side is complete with just A
        Assert.Equal(0, v.Lock);
        Assert.Single(v.Picks);
        Assert.Equal(A, v.Picks[0].Place);
    }

    // ---------------------------------------------------------------- several real sessions through the real judge ----------------------------------------------------------------

    [Theory]
    [InlineData(2)]
    [InlineData(6)]
    public void Three_people_co_op_in_PvE_and_every_computer_resolves_the_same_duel(int seed)
    {
        // Host + two guests, all on one side of a PvE duel against computers, wired through the real DuelJudge exactly as the host wires it.
        var plan = CoOp(seed);
        using var table = new JudgeTable(plan);
        var seen = table.PlayOut(seed);
        var first = seen.First().Value;
        Assert.True(first.Count > 10);
        Assert.Contains("Fought", first[^1]);
        foreach (var (_, lines) in seen) Assert.Equal(PickOrder.Agreed(first), PickOrder.Agreed(lines));
        // The round fingerprints agree on every computer — the real no-desync check.
        foreach (var round in table.Prints.Keys.Select(k => k.Round).Distinct())
            Assert.Single(table.Prints.Where(p => p.Key.Round == round).Select(p => p.Value).Distinct());
    }

    [Fact]
    public void A_take_back_racing_the_others_picks_leaves_every_computer_with_the_same_duel()
    {
        // Three people co-op. One of them (A) takes a pick back and re-picks EVERY round, so a retraction is always racing the others' picks and
        // the lock. Because the host decides the one locked set, every computer still resolves the same duel — the fingerprints agree every round
        // and all three see the same steps. (The racing take-back is sometimes refused for coming after the lock; the duel stays in step either
        // way.)
        var plan = CoOp(seed: 101);
        using var table = new JudgeTable(plan);
        var seen = table.DriveWithRetractingSeat(A);
        Assert.Null(table.PumpError);
        var first = seen.First().Value;
        Assert.True(first.Count > 10);
        Assert.Contains("Fought", first[^1]);
        foreach (var (_, lines) in seen) Assert.Equal(PickOrder.Agreed(first), PickOrder.Agreed(lines));
        foreach (var round in table.Prints.Keys.Select(k => k.Round).Distinct())
            Assert.Single(table.Prints.Where(p => p.Key.Round == round).Select(p => p.Value).Distinct());
    }

    [Fact]
    public void A_choose_prompt_left_over_from_a_take_back_that_the_lock_overtook_does_not_reopen_the_turn()
    {
        // Found in C5 (0.8.4.1): A takes a pick back (the session re-shows the choose prompt), picks again, and the host locks the side before
        // A's screen has shown that re-shown prompt. The lock resolves A's turn. When the screen then finishes the old prompt, the turn must NOT
        // count as open again: before the fix IsChoosing came back true while no turn was open, the next Cast waited for one forever, and the
        // engine waited for the screen to show its next steps (a frozen window; the racing test below hung on seed 101).
        // CONTROL: in DuelSession.Finished set IsChoosing for every finished ChoosePrompt again and the last assertion fails.
        var plan = CoOp(seed: 2);
        using var table = new JudgeTable(plan);
        var (a, b, c) = (table.Sessions[A], table.Sessions[B], table.Sessions[C]);
        foreach (var s in new[] { a, b, c }) ToChoosing(s);

        Assert.True(a.Pass().Accepted);                     // held, tentative
        Assert.True(a.TakeBack().Accepted);                 // the prompt is shown again; A's screen does not take it yet
        Assert.True(a.Pass().Accepted);                     // A picks again
        Assert.True(b.Pass().Accepted);
        Assert.True(c.Pass().Accepted);                     // the side is complete: the host locks it

        Assert.True(Until(() => !a.IsChoosing), "the lock resolves A's turn");
        var left = new List<DuelStep>();
        while (a.TryTake() is { } step)
        {
            left.Add(step);
            a.Finished(step);
            if (step is DuelStep.ChoosePrompt) break;     // the old prompt from the take-back
        }
        Assert.Contains(left, st => st is DuelStep.ChoosePrompt);
        Assert.False(a.IsChoosing);                         // no turn is open: a pick now would wait forever
    }

    [Fact]
    public async Task A_take_back_the_lock_overtook_and_a_discard_after_it_leave_every_computer_with_the_same_duel()
    {
        // Checked after C5 (0.8.4.1). A holds a pick; B and C pick, so the host locks the side, but the lock is slow to reach A. A takes the pick
        // back (too late: the host refuses it) and, before the lock arrives, discards a card. The others get A's locked pick first and the discard
        // after it. Every computer must still have the same duel at the start of the next round.
        var plan = CoOp(seed: 2);
        using var table = new JudgeTable(plan) { SlowLockTo = A };
        var (a, b, c) = (table.Sessions[A], table.Sessions[B], table.Sessions[C]);
        foreach (var s in new[] { a, b, c }) ToChoosing(s);
        int round = a.View.Round;

        Assert.True(a.Pass().Accepted);                     // held, tentative
        Assert.True(b.Pass().Accepted);
        Assert.True(c.Pass().Accepted);                     // the side is complete: the host locks it
        Assert.True(Until(() => !b.IsChoosing && !c.IsChoosing), "B and C have the lock");
        Assert.True(a.TakeBack().Accepted);                 // A does not know of the lock yet
        var discard = Task.Run(() => a.Discard(a.View.Hand[0].Id));     // waits for the host's answer to the take-back
        Assert.True(await Task.WhenAny(discard, Task.Delay(300)) != discard, "A's discard did not wait for the host's answer to the take-back");
        table.LetLockThrough.Set();                         // the answer is the lock: the discard is void
        Assert.True(await Task.WhenAny(discard, Task.Delay(TimeSpan.FromSeconds(10))) == discard, "the discard never came back");
        Assert.False((await discard).Accepted);

        await PlayToNextRound(table, round, a, b, c);
    }

    [Fact]
    public async Task A_take_back_the_host_takes_lets_a_discard_after_it_go_on()
    {
        // The common case of the test above: the side has not locked yet, so the host takes A's take-back and A's discard goes on at once.
        var plan = CoOp(seed: 2);
        using var table = new JudgeTable(plan);
        var (a, b, c) = (table.Sessions[A], table.Sessions[B], table.Sessions[C]);
        foreach (var s in new[] { a, b, c }) ToChoosing(s);
        int round = a.View.Round;

        Assert.True(a.Pass().Accepted);
        Assert.True(a.TakeBack().Accepted);
        Assert.True(a.Discard(a.View.Hand[0].Id).Accepted);    // went on: the host had taken the take-back
        Assert.True(a.Pass().Accepted);
        Assert.True(b.Pass().Accepted);
        Assert.True(c.Pass().Accepted);
        await PlayToNextRound(table, round, a, b, c);
    }

    [Fact]
    public async Task A_discard_on_a_held_pick_takes_the_pick_back_first_and_the_lock_voids_it()
    {
        // The session lets a discard come while a pick is held (the screens do not). It takes the pick back first and waits for the host,
        // as after a take-back; the lock was there first, so the discard is void and every computer has the same duel.
        var plan = CoOp(seed: 2);
        using var table = new JudgeTable(plan) { SlowLockTo = A };
        var (a, b, c) = (table.Sessions[A], table.Sessions[B], table.Sessions[C]);
        foreach (var s in new[] { a, b, c }) ToChoosing(s);
        int round = a.View.Round;

        Assert.True(a.Pass().Accepted);
        Assert.True(b.Pass().Accepted);
        Assert.True(c.Pass().Accepted);
        Assert.True(Until(() => !b.IsChoosing && !c.IsChoosing), "B and C have the lock");
        var discard = Task.Run(() => a.Discard(a.View.Hand[0].Id));
        Assert.True(await Task.WhenAny(discard, Task.Delay(300)) != discard, "the discard did not wait for the host");
        table.LetLockThrough.Set();
        Assert.True(await Task.WhenAny(discard, Task.Delay(TimeSpan.FromSeconds(10))) == discard, "the discard never came back");
        Assert.False((await discard).Accepted);
        await PlayToNextRound(table, round, a, b, c);
    }

    /// <summary>Shows every step on all three computers until each has begun the next round, then checks that they agree on it.</summary>
    private static async Task PlayToNextRound(JudgeTable table, int round, params DuelSession[] sessions)
    {
        using var stop = new CancellationTokenSource();
        var pumps = sessions.Select(s => Task.Factory.StartNew(() =>
        {
            while (!stop.IsCancellationRequested)
                if (s.TryTake() is { } step) s.Finished(step); else s.WaitForWork(15);
        }, TaskCreationOptions.LongRunning)).ToArray();
        bool next = Until(() => new[] { A, B, C }.All(p => table.Prints.ContainsKey((p, round + 1))));
        stop.Cancel();
        await Task.WhenAll(pumps);
        Assert.Null(table.PumpError);
        Assert.True(next, "every computer reached the next round");
        Assert.Single(new[] { A, B, C }.Select(p => table.Prints[(p, round + 1)]).Distinct());
    }

    private static void ToChoosing(DuelSession s)
    {
        var clock = Stopwatch.StartNew();
        while (!s.IsChoosing)
        {
            Assert.Null(s.Error);
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), "no turn");
            if (s.TryTake() is { } step) s.Finished(step); else s.WaitForWork(15);
        }
    }

    private static bool Until(Func<bool> done)
    {
        var clock = Stopwatch.StartNew();
        while (!done()) { if (clock.Elapsed > TimeSpan.FromSeconds(10)) return false; Thread.Sleep(5); }
        return true;
    }

    [Fact]
    public void Control_without_the_single_locked_set_a_racing_take_back_desyncs_the_computers()
    {
        // CONTROL for the test above: break the host's authority — do not clear the gathered picks after a lock, so a late re-pick pushes a
        // SECOND, different locked set (as if each computer resolved from its own queue). The computers that applied the first pick and those that
        // applied the re-pick now disagree, so the per-round fingerprints differ. With the real single-locked-set path this cannot happen (the
        // test above proves the fingerprints always agree).
        var plan = CoOp(seed: 101);
        using var table = new JudgeTable(plan) { BreakLock = true };
        bool desync;
        try { table.DriveWithRetractingSeat(A); desync = PrintsDiffer(table); }
        catch { desync = true; }        // a desync may also abort a session with OutOfStep; that too is the broken path showing
        Assert.True(desync || PrintsDiffer(table), "breaking the single locked set should let a racing take-back desync the computers.");
    }

    private static bool PrintsDiffer(JudgeTable table) =>
        table.Prints.Keys.Select(k => k.Round).Distinct()
            .Any(round => table.Prints.Where(p => p.Key.Round == round).Select(p => p.Value).Distinct().Count() > 1);

    // ---------------------------------------------------------------- helpers ----------------------------------------------------------------

    private static SeatChoice Cast(int id) => new(ChoiceKind.Cast, id);

    /// <summary>A 3-against-3 PvE plan with the three team-0 places played by people (co-op), team 1 all computers.</summary>
    private static DuelPlan CoOp(int seed)
    {
        SeatPlan[] Side(int team) => Enumerable.Range(0, 3)
            .Select(i => team == 0 ? new SeatPlan(null, $"Player{i}") : new SeatPlan(null, null, Difficulty: Difficulty.Easy)).ToArray();
        return new DuelPlan(DuelFormat.PvE, seed, Side(0), Side(1)) { StartingTeam = 0 };
    }

    /// <summary>Several real sessions wired through ONE real <see cref="DuelJudge"/>, as the host wires them: a tentative/retract reaches the
    /// judge (serialized), the judge's one locked set is pushed to every session, and a sub-action is fed to the others at once. Each link has
    /// its own ordered queue, as a real line does.</summary>
    internal sealed class JudgeTable : IDisposable
    {
        public readonly Dictionary<Seat, DuelSession> Sessions = new();
        public readonly ConcurrentDictionary<(Seat, int Round), ulong> Prints = new();
        public volatile Exception? PumpError;
        /// <summary>Control: when true the single locked set is NOT used — each session is instead told to resolve the last pick it saw for a
        /// seat (as if each computer resolved from its own queue). A racing take-back then desyncs them.</summary>
        public bool BreakLock;
        /// <summary>A slow line: the locked set reaches this seat only once <see cref="LetLockThrough"/> is set (the others get it at once).</summary>
        public Seat? SlowLockTo;
        public readonly ManualResetEventSlim LetLockThrough = new();

        private readonly DuelJudge _judge;
        private readonly object _gate = new();
        private readonly Dictionary<Seat, Link> _links = new();

        public JudgeTable(DuelPlan plan)
        {
            _judge = new DuelJudge(plan.People.ToDictionary(s => s, s => s.Team));
            foreach (var place in plan.People) _links[place] = new Link(this, place);
            foreach (var place in plan.People) Sessions[place] = DuelSession.Start(Pack, plan, place, _links[place]);
            foreach (var link in _links.Values) link.Open();
        }

        public void Dispose() { foreach (var s in Sessions.Values) s.Dispose(); }

        private void OnTentative(Seat place, int round, SeatChoice? what)
        {
            lock (_gate)
            {
                foreach (var (seat, s) in Sessions) if (seat != place) { if (what is { } c) s.FeedTentative(place, c); else s.RetractTentative(place); }
                Apply(_judge.Tentative(place, round, what), place);
            }
        }

        private void OnRetract(Seat place, int round)
        {
            lock (_gate)
            {
                foreach (var (seat, s) in Sessions) if (seat != place) s.RetractTentative(place);
                var verdict = _judge.Retract(place, round);
                Apply(verdict, place);
                if (verdict.Refused is null) Sessions[place].TakeBackTaken();   // as the host answers a take-back it took
            }
        }

        private void Apply(DuelJudge.Verdict v, Seat origin)
        {
            if (v.Refused is not null) Sessions[origin].NoteTakeBackRefused();
            if (v.Lock is null) return;
            foreach (var (seat, s) in Sessions)
            {
                // Control: this computer resolves its OWN seat from its own queue (a Pass here) instead of the one locked set the others get — the
                // very split the single "side locked" message exists to prevent. It desyncs that computer from the rest.
                var picks = BreakLock && seat == A
                    ? v.Picks.Select(p => p.Place == A ? p with { What = new SeatChoice(ChoiceKind.Pass) } : p).ToArray()
                    : v.Picks;
                if (seat == SlowLockTo)
                {
                    var (late, round) = (s, v.Round);
                    new Thread(() => { LetLockThrough.Wait(); late.Lock(round, picks); }) { IsBackground = true }.Start();
                    continue;
                }
                s.Lock(v.Round, picks);
            }
        }

        private void OnLeft(Seat place)
        {
            lock (_gate)
            {
                foreach (var (seat, s) in Sessions) if (seat != place) s.FeedGone(place, fled: true);
                Apply(_judge.Left(place), place);
            }
        }

        // ---- driving ----

        /// <summary>Plays every session to the end with AutoPlayer and returns the neutral step lines each saw.</summary>
        public Dictionary<Seat, List<string>> PlayOut(int seed)
        {
            var tasks = Sessions.Select(kv => Task.Factory.StartNew(() =>
            {
                var lines = new List<string>();
                new AutoPlayer(kv.Value, AutoPlayer.Policy.Random, seed * 31 + kv.Key.GetHashCode()).Run(TimeSpan.FromSeconds(40), step =>
                {
                    if (step is not DuelStep.ChoosePrompt) lines.Add(Neutral(step, kv.Key.Team));
                });
                return (kv.Key, lines);
            }, TaskCreationOptions.LongRunning)).ToArray();
            Task.WaitAll(tasks);
            return tasks.ToDictionary(t => t.Result.Key, t => t.Result.lines);
        }

        /// <summary>Plays every session to the end; the named seat takes a pick back and re-picks each round, so a retraction always races the
        /// others' picks and the lock. Returns the neutral step lines each saw.</summary>
        public Dictionary<Seat, List<string>> DriveWithRetractingSeat(Seat retractor)
        {
            var tasks = Sessions.Select(kv => Task.Factory.StartNew(() =>
            {
                var driver = new RetractingDriver(kv.Value, kv.Key == retractor, kv.Key.Team, kv.Key.GetHashCode());
                driver.Run(TimeSpan.FromSeconds(40));
                return (kv.Key, driver.Lines);
            }, TaskCreationOptions.LongRunning)).ToArray();
            Task.WaitAll(tasks);
            return tasks.ToDictionary(t => t.Result.Key, t => t.Result.Lines);
        }

        private sealed class Link(JudgeTable table, Seat place) : IDuelLink
        {
            private readonly ManualResetEventSlim _open = new();
            public void Open() => _open.Set();
            private IEnumerable<(Seat, DuelSession)> Others { get { _open.Wait(); return table.Sessions.Where(s => s.Key != place).Select(s => (s.Key, s.Value)); } }
            private readonly BlockingCollection<Action> _out = new();
            private Thread? _pump;
            private void Send(Action a)
            {
                _out.Add(a);
                if (_pump is null) { _pump = new Thread(() => { foreach (var m in _out.GetConsumingEnumerable()) try { m(); } catch (Exception ex) { table.PumpError ??= ex; } }) { IsBackground = true }; _pump.Start(); }
            }
            public bool HostJudges => true;
            // Under the table's lock, as HostLobby passes it on under its Gate: without it a computer that got a round's lock first could send a discard of the next round
            // past that lock to the others, and they were out of step (seen 2026-12-22, about one duel in 40 on a busy computer).
            public void Chose(SeatChoice c) => Send(() => { lock (table._gate) foreach (var (_, s) in Others) s.Feed(place, c); });
            public void Tentative(int round, SeatChoice? c) => Send(() => table.OnTentative(place, round, c));
            public void Retract(int round) => Send(() => table.OnRetract(place, round));
            public void Round(int round, ulong print) => table.Prints[(place, round)] = print;
            public void Left() => Send(() => table.OnLeft(place));
        }
    }

    /// <summary>Control driver: plays a seat with AutoPlayer-like random picks but, for the chosen seat, takes the first terminal pick of each
    /// round back once and picks again — so a take-back is always racing the others' picks.</summary>
    private sealed class RetractingDriver
    {
        private readonly DuelSession _s;
        private readonly bool _retracts;
        private readonly int _team;
        public readonly List<string> Lines = new();
        private bool _tookBackThisRound;

        public RetractingDriver(DuelSession s, bool retracts, int team, int seed) { _s = s; _retracts = retracts; _team = team; }

        public void Run(TimeSpan timeout)
        {
            var sw = Stopwatch.StartNew();
            while (sw.Elapsed < timeout)
            {
                var step = _s.TryTake();
                if (step is not null)
                {
                    if (step is DuelStep.RoundStarted) _tookBackThisRound = false;
                    if (step is not DuelStep.ChoosePrompt) Lines.Add(Neutral(step, _team));
                    _s.Finished(step);
                    if (step is DuelStep.DuelOver) return;
                    continue;
                }
                if (_s.Error is not null) return;
                if (_s.IsChoosing && !_s.HasHeldPick) Act();
                else if (_s.HasHeldPick && _retracts && !_tookBackThisRound) { _tookBackThisRound = true; _s.TakeBack(); }
                else _s.WaitForWork(15);
            }
        }

        private void Act()
        {
            var v = _s.View;
            var card = v.Hand.FirstOrDefault(c => c.CanPay && !c.Spell.IsEnchant && WhyNot.Cast(v, c.Id, isChoosing: true) is null);
            if (card is null) { _s.Pass(); return; }
            Seat? t = card.Spell.Mode switch
            {
                TargetMode.SingleEnemy => v.Wizards.Where(w => w.Side == 1 && !w.IsDefeated && w.IsInPlay).Select(w => (Seat?)w.Seat).FirstOrDefault(),
                TargetMode.SelfOrAlly => v.Player.Seat,
                _ => null,
            };
            if (t is null && card.Spell.Mode is TargetMode.SingleEnemy) { _s.Pass(); return; }
            if (!_s.Cast(card.Id, t).Accepted) _s.Pass();
        }
    }

    /// <summary>A step as everybody must see it (places, no hand), for comparing what each computer saw.</summary>
    private static string Neutral(DuelStep step, int ownTeam)
    {
        int T(int team) => ownTeam == 0 ? team : 1 - team;
        string S(Seat s) => $"{T(s.Team)}.{s.Position}";
        string wizards = string.Join(' ', step.After.Wizards.OrderBy(w => S(w.Seat))
            .Select(w => $"{S(w.Seat)}:{w.Name}:{w.Health}:{w.PlainPips}:{w.PowerPips}:{w.Effects.Count}"));
        string what = step switch
        {
            DuelStep.Cast c => $"{S(c.Caster)} {c.Spell.Id} {c.Outcome} {string.Join(',', c.Hits.Select(h => $"{S(h.Target)}-{h.Damage}+{h.Healing}"))}",
            DuelStep.DuelOver o => $"{(o.Winner is { } w ? T(w) : -1)} {o.Rounds} {o.Ending}",
            DuelStep.Passed p => $"{S(p.Seat)} {p.Reason}",
            _ => "",
        };
        return $"{step.GetType().Name} {what} | {wizards}";
    }
}
