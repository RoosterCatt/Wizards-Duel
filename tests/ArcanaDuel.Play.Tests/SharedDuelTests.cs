using System.Collections.Concurrent;
using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Tests;

/// <summary>A duel shared by several people: every computer runs the whole duel and only the choices travel. Here the "network" is a
/// direct call, so what is tested is the session alone.</summary>
public sealed class SharedDuelTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    /// <summary>Everybody's session, each telling all the others what its person did.</summary>
    internal sealed class Table : IDisposable
    {
        public readonly Dictionary<Seat, DuelSession> Sessions = new();
        public readonly ConcurrentDictionary<(Seat, int Round), ulong> Prints = new();
        private readonly Dictionary<Seat, Link> _links = new();

        public Table(DuelPlan plan, ContentPack? pack = null)
        {
            foreach (var place in plan.People) _links[place] = new Link(this, place);
            foreach (var place in plan.People) Sessions[place] = DuelSession.Start(pack ?? Pack, plan, place, _links[place]);
            foreach (var link in _links.Values) link.Open();
        }

        public void Dispose() { foreach (var s in Sessions.Values) s.Dispose(); }

        private sealed class Link(Table table, Seat place) : IDuelLink
        {
            private readonly ManualResetEventSlim _open = new();
            public void Open() => _open.Set();
            private IEnumerable<DuelSession> Others { get { _open.Wait(); return table.Sessions.Where(s => s.Key != place).Select(s => s.Value); } }
            // On a thread of its own for each message would mix up the order, so one queue for each link, as a real line has.
            private readonly BlockingCollection<Action<DuelSession>> _out = new();
            private Thread? _pump;
            private void Send(Action<DuelSession> a)
            {
                _out.Add(a);
                if (_pump is null)
                {
                    _pump = new Thread(() => { foreach (var m in _out.GetConsumingEnumerable()) foreach (var s in Others) m(s); }) { IsBackground = true };
                    _pump.Start();
                }
            }
            public void Chose(SeatChoice c) => Send(s => s.Feed(place, c));
            public void Round(int round, ulong print) => table.Prints[(place, round)] = print;
            public void Left() => Send(s => s.FeedGone(place, fled: true));
            public bool HostJudges => false;        // this harness feeds picks straight to the others; the host-judge take-back has its own harness (JudgeTable)
            public void Tentative(int round, SeatChoice? choice) { }
            public void Retract(int round) { }
        }
    }

    private static DuelPlan Plan(DuelFormat format, int size, int seed, params Seat[] people)
    {
        SeatPlan[] Side(int team) => Enumerable.Range(0, size)
            .Select(i => people.Contains(new Seat(team, i)) ? new SeatPlan(null, $"Player{team}{i}") : new SeatPlan(null)).ToArray();
        return new DuelPlan(format, seed, Side(0), Side(1));
    }

    /// <summary>A step as everybody must see it: with places instead of one's own view, and nothing about a hand.</summary>
    internal static string Neutral(DuelStep step, int ownTeam)
    {
        int T(int team) => ownTeam == 0 ? team : 1 - team;
        string S(Seat s) => $"{T(s.Team)}.{s.Position}";
        string wizards = string.Join(' ', step.After.Wizards.OrderBy(w => S(w.Seat))
            .Select(w => $"{S(w.Seat)}:{w.Name}:{w.Health}:{w.PlainPips}:{w.PowerPips}:{w.Effects.Count}"));
        string what = step switch
        {
            DuelStep.Cast c => $"{S(c.Caster)} {c.Spell.Id} {c.Outcome} {string.Join(',', c.Hits.Select(h => $"{S(h.Target)}-{h.Damage}+{h.Healing}"))}",
            DuelStep.OverTimeTicked t => $"{S(t.Seat)} {t.Amount} from {(t.Source is { } s ? S(s) : "?")}",
            DuelStep.DuelOver o => $"{(o.Winner is { } w ? T(w) : -1)} {o.Rounds} {o.Ending}",
            DuelStep.Passed p => $"{S(p.Seat)} {p.Reason}",
            DuelStep.PersonLeft p => S(p.Seat),
            DuelStep.PersonBack p => S(p.Seat),
            _ => "",
        };
        return $"{step.GetType().Name} {what} | {wizards}";
    }

    internal static Dictionary<Seat, List<string>> PlayOut(Table table, int seed, AutoPlayer.Policy policy = AutoPlayer.Policy.Random, Action<DuelStep>? see = null)
    {
        var tasks = table.Sessions.Select(kv => Task.Factory.StartNew(() =>
        {
            var lines = new List<string>();
            new AutoPlayer(kv.Value, policy, seed * 31 + kv.Key.GetHashCode()).Run(TimeSpan.FromSeconds(40), step =>
            {
                see?.Invoke(step);
                if (step is not DuelStep.ChoosePrompt) lines.Add(Neutral(step, kv.Key.Team));
            });
            return (kv.Key, lines);
        }, TaskCreationOptions.LongRunning)).ToArray();
        Task.WaitAll(tasks);
        return tasks.ToDictionary(t => t.Result.Key, t => t.Result.lines);
    }

    public static TheoryData<int, string> Tables() => new()
    {
        { 1, "0.0 1.0" }, { 2, "0.0 0.1" }, { 2, "0.0 1.1" }, { 4, "0.3 1.0" }, { 3, "0.0 0.2 1.1" }, { 2, "0.0 0.1 1.0 1.1" }, { 4, "1.0 1.1 1.2 1.3 0.0 0.1 0.2 0.3" },
    };

    private static Seat[] Places(string text) => text.Split(' ').Select(p => new Seat(p[0] - '0', p[2] - '0')).ToArray();

    [Theory]
    [MemberData(nameof(Tables))]
    public void Everybody_sees_the_same_duel(int size, string people)
    {
        foreach (var format in new[] { DuelFormat.PvE, DuelFormat.PvPAlternating })
            for (int seed = 1; seed <= 6; seed++)
            {
                using var table = new Table(Plan(format, size, seed * 100 + size, Places(people)));
                var seen = PlayOut(table, seed);
                var first = seen.First().Value;
                Assert.True(first.Count > 10);
                Assert.Contains("Fought", first[^1]);
                foreach (var (_, lines) in seen) Assert.Equal(PickOrder.Agreed(first), PickOrder.Agreed(lines));
                foreach (var round in table.Prints.Keys.Select(k => k.Round).Distinct())
                    Assert.Single(table.Prints.Where(p => p.Key.Round == round).Select(p => p.Value).Distinct());
            }
    }

    [Fact]
    public void Control_a_choice_that_does_not_arrive_the_same_is_noticed()
    {
        // The same plan, but the second computer is told something else than the first one did.
        var plan = Plan(DuelFormat.PvPAlternating, 1, 5, new Seat(0, 0), new Seat(1, 0));
        using var honest = DuelSession.Start(Pack, plan, new Seat(0, 0), null);
        for (int i = 0; i < 40; i++) honest.Feed(new Seat(1, 0), new SeatChoice(ChoiceKind.Cast, 999, new Seat(0, 0)));
        var over = new AutoPlayer(honest, AutoPlayer.Policy.Sensible, 1).Run(TimeSpan.FromSeconds(10));
        Assert.Equal(DuelEnding.OutOfStep, over.Ending);
        Assert.Null(over.Winner);
        Assert.False(over.Counts);
    }

    [Fact]
    public void Each_person_is_on_their_own_side_with_their_own_hand_and_usernames_show()
    {
        var plan = Plan(DuelFormat.PvE, 2, 9, new Seat(0, 1), new Seat(1, 0));
        using var table = new Table(plan);
        foreach (var (place, s) in table.Sessions)
        {
            Assert.Equal(new Seat(0, place.Position), s.View.Player.Seat);
            Assert.Equal($"Player{place.Team}{place.Position}", s.View.Player.Name);
            Assert.Single(s.View.Wizards, w => w.IsPlayer);
            Assert.Contains(s.View.Wizards, w => w.Seat.Team == 1 && w.Name.StartsWith("Player"));
            Assert.Equal(4, s.View.Wizards.Select(w => w.Name).Distinct().Count());
        }
    }

    [Fact]
    public void A_computer_wizard_never_has_the_first_name_of_a_person()
    {
        string taken = Pack.Characters.First(c => c.Build.Level == 50 && c.Build.SchoolId == "fire").Build.Name.Split(' ')[0];
        var plan = new DuelPlan(DuelFormat.PvE, 1, new[] { new SeatPlan("ice", taken.ToUpperInvariant()) }, new[] { new SeatPlan("fire") });
        using var s = DuelSession.Start(Pack, plan, new Seat(0, 0), null);
        Assert.NotEqual(taken, s.View.Wizards.Single(w => !w.IsPlayer).Name.Split(' ')[0]);
    }

    [Fact]
    public void While_somebody_else_chooses_the_session_says_who()
    {
        var plan = Plan(DuelFormat.PvPAlternating, 1, 3, new Seat(0, 0), new Seat(1, 0));
        using var s = DuelSession.Start(Pack, plan, new Seat(1, 0), null);
        var until = DateTime.UtcNow.AddSeconds(10);
        while (s.WaitingFor is null && DateTime.UtcNow < until)
        {
            if (s.TryTake() is { } step) s.Finished(step);
            else if (s.IsChoosing) s.Pass();
            else Thread.Sleep(1);
        }
        Assert.Equal(new Seat(1, 0), s.WaitingFor);       // the other one, as this person sees it
        Assert.False(s.IsChoosing);
        Assert.False(s.Pass().Accepted);
    }

    // ---- leaving ----

    /// <summary>One person flees after their second prompt; everybody else plays on. Gives what the others saw last.</summary>
    private static (DuelStep.DuelOver Leaver, Dictionary<Seat, List<DuelStep>> Others) OneFlees(DuelPlan plan, Seat leaver)
    {
        using var table = new Table(plan);
        var result = new ConcurrentDictionary<Seat, List<DuelStep>>();
        var tasks = table.Sessions.Select(kv => Task.Factory.StartNew(() =>
        {
            int prompts = 0;
            var steps = new List<DuelStep>();
            new AutoPlayer(kv.Value, AutoPlayer.Policy.Sensible, 1).Run(TimeSpan.FromSeconds(40), step =>
            {
                steps.Add(step);
                if (kv.Key == leaver && step is DuelStep.ChoosePrompt && ++prompts == 2) kv.Value.Flee();
            });
            result[kv.Key] = steps;
        }, TaskCreationOptions.LongRunning)).ToArray();
        Task.WaitAll(tasks);
        return ((DuelStep.DuelOver)result[leaver][^1], result.Where(r => r.Key != leaver).ToDictionary(r => r.Key, r => r.Value));
    }

    [Fact]
    public void Fleeing_from_the_only_other_person_gives_them_the_win()
    {
        foreach (var leaver in new[] { new Seat(0, 0), new Seat(1, 0) })
        {
            var (gone, others) = OneFlees(Plan(DuelFormat.PvPAlternating, 1, 8, new Seat(0, 0), new Seat(1, 0)), leaver);
            Assert.True(gone.Fled);
            Assert.Equal(1, gone.Winner);
            var over = (DuelStep.DuelOver)others.Single().Value[^1];
            Assert.Equal((0, DuelEnding.OtherSideLeft, false, true), (over.Winner, over.Ending, over.Fled, over.Counts));
        }
    }

    [Fact]
    public void When_a_teammate_flees_the_computer_plays_their_wizard_on_and_the_duel_is_fought_to_the_end()
    {
        var (_, others) = OneFlees(Plan(DuelFormat.PvE, 2, 4, new Seat(0, 0), new Seat(0, 1)), new Seat(0, 1));
        var steps = others.Single().Value;
        var left = Assert.Single(steps.OfType<DuelStep.PersonLeft>());
        Assert.Equal(new Seat(0, 1), left.Seat);
        Assert.Contains("left. The computer plays on.", left.Log.Single().ToString());
        Assert.Equal(DuelEnding.Fought, ((DuelStep.DuelOver)steps[^1]).Ending);
        Assert.Contains(steps.SkipWhile(s => s is not DuelStep.PersonLeft).OfType<DuelStep.Cast>(), c => c.Caster == left.Seat);
    }

    [Fact]
    public void Three_people_stay_in_step_when_one_of_them_flees()
    {
        var plan = Plan(DuelFormat.PvPAlternating, 2, 6, new Seat(0, 0), new Seat(1, 0), new Seat(1, 1));
        var (_, others) = OneFlees(plan, new Seat(1, 1));
        var seen = others.Select(o => o.Value.Where(s => s is not DuelStep.ChoosePrompt).Select(s => Neutral(s, o.Key.Team)).ToList()).ToList();
        Assert.Equal(2, seen.Count);
        Assert.Equal(PickOrder.Agreed(seen[0]), PickOrder.Agreed(seen[1]));
        Assert.Contains(seen[0], l => l.StartsWith("PersonLeft 1.1"));
    }

    [Fact]
    public void A_lost_line_gives_no_result_but_what_already_arrived_is_played_first()
    {
        var plan = Plan(DuelFormat.PvPAlternating, 1, 2, new Seat(0, 0), new Seat(1, 0));
        using var s = DuelSession.Start(Pack, plan, new Seat(0, 0), null);
        s.Feed(new Seat(1, 0), new SeatChoice(ChoiceKind.Pass));
        s.FeedGone(new Seat(1, 0), fled: false);
        var steps = new List<DuelStep>();
        var over = new AutoPlayer(s, AutoPlayer.Policy.Sensible, 1).Run(TimeSpan.FromSeconds(10), steps.Add);
        Assert.Contains(steps.OfType<DuelStep.Passed>(), p => p.Seat == new Seat(1, 0));
        Assert.Equal((null, DuelEnding.ConnectionLost, false), (over.Winner, over.Ending, over.Counts));
        Assert.Contains("does not count", over.Log.Single().ToString());
    }

    [Fact]
    public void Only_a_duel_without_other_people_can_be_paused()
    {
        var plan = Plan(DuelFormat.PvPAlternating, 1, 5, new Seat(0, 0), new Seat(1, 0));
        using (var table = new Table(plan))
            Assert.All(table.Sessions.Values, s => Assert.False(s.CanPause));
        using (var alone = DuelSession.Start(Pack, Plan(DuelFormat.PvPAlternating, 1, 5, new Seat(0, 0)), new Seat(0, 0), null))
            Assert.True(alone.CanPause);
        using (var watched = DuelSession.Watch(Pack, Plan(DuelFormat.PvPAlternating, 1, 5)))
            Assert.False(watched.CanPause);
    }
}
