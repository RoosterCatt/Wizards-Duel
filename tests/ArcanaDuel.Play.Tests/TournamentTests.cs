using System.Diagnostics;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;

namespace ArcanaDuel.Play.Tests;

/// <summary>Tournaments: who fights whom, lives, places, random wizards, and whole ones alone and with others over the network.</summary>
public sealed class TournamentTests : IDisposable
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private readonly List<IDisposable> _open = new();
    public void Dispose() { foreach (var o in Enumerable.Reverse(_open)) o.Dispose(); }

    private static WizardChoice Wizard(string? school) => new(school);

    private static Tournament New(int size, TournamentRules rules, int seed = 1, params (int, string, IReadOnlyList<WizardChoice>)[] people) =>
        new(Pack, rules, DuelFormat.PvPAlternating, 50, Difficulty.Medium, people, size, seed);

    private static readonly (int, string, IReadOnlyList<WizardChoice>) Me = (0, "RoosterCat", new[] { Wizard("storm"), Wizard("ice"), Wizard(null) });

    // ---- the rules ----

    [Fact]
    public void With_one_life_it_is_a_knockout()
    {
        var t = New(8, new TournamentRules(1), 1, Me);
        Assert.Equal((8, 7), (t.State.Entrants.Count, t.State.Entrants.Count(e => !e.IsPerson)));
        foreach (int duels in new[] { 4, 2, 1 })
        {
            var round = t.NextRound();
            Assert.Equal(duels, round.Count);
            Assert.Empty(t.NextRound());                        // not before this one is over
            foreach (var d in round) t.Report(d.Match, 0);
        }
        Assert.True(t.State.IsOver);
        Assert.Equal(new int?[] { 1, 2, 3, 3, 5, 5, 5, 5 }, t.State.Entrants.Select(e => e.Place).Order());
        Assert.Equal((3, 0), (t.State.Champion!.Won, t.State.Champion.Lost));
        Assert.Empty(t.NextRound());
    }

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(6)]
    [InlineData(8)]
    public void With_three_lives_each_loss_brings_the_next_wizard_and_the_third_puts_you_out(int size)
    {
        for (int seed = 0; seed < 30; seed++)
        {
            var t = New(size, new TournamentRules(3), seed, Me);
            var dice = new Random(seed);
            var mine = t.State.Find(0)!;
            Assert.Equal(new[] { "storm", "ice" }, mine.Schools.Take(2));
            Assert.True(DuelSetup.IsMainSchool(mine.Schools[2]));                                   // the random one is drawn at the start
            Assert.All(t.State.Entrants, e => Assert.Equal(3, e.Schools.Count));
            for (int rounds = 0; !t.State.IsOver; rounds++)
            {
                Assert.True(rounds < 40, "it never ends");
                var before = t.State.Entrants.ToDictionary(e => e.Id);
                var duels = t.NextRound();
                var now = t.State.Matches.Where(m => m.Round == t.State.Round).ToArray();
                // Everybody who is still in is in exactly one match, at most one of them without an opponent.
                Assert.Equal(before.Values.Where(e => e.IsIn).Select(e => e.Id).Order(), now.SelectMany(m => new[] { m.A, m.B }).OfType<int>().Order());
                Assert.True(now.Count(m => m.B is null) <= 1);
                foreach (var m in now.Where(m => m.B is not null))
                {
                    Assert.Equal(before[m.A].Schools[before[m.A].Lost], m.SchoolA);
                    Assert.Equal(before[m.B!.Value].Schools[before[m.B.Value].Lost], m.SchoolB);
                    var plan = duels.Single(d => d.Match == m.Id).Plan;
                    Assert.Equal((m.SchoolA, m.SchoolB), (plan.SideA[0].School, plan.SideB[0].School));
                }
                foreach (var d in duels) t.Report(d.Match, dice.Next(2));
            }
            Assert.NotNull(t.State.Champion);
            Assert.All(t.State.Entrants, e => Assert.Equal(e.Place == 1, e.LivesLeft > 0));
            Assert.Equal(1, t.State.Entrants.Count(e => e.Place == 1));
        }
    }

    [Fact]
    public void Nobody_sits_out_twice_before_the_others_did_and_rematches_wait()
    {
        for (int seed = 0; seed < 40; seed++)
        {
            var t = New(6, new TournamentRules(3), seed);
            var first = t.NextRound();
            foreach (var d in first) t.Report(d.Match, 0);
            t.NextRound();
            var pairs = t.State.Matches.Where(m => m.B is not null).Select(m => (Math.Min(m.A, m.B!.Value), Math.Max(m.A, m.B.Value))).ToArray();
            Assert.Equal(pairs.Length, pairs.Distinct().Count());
        }
    }

    [Fact]
    public void Random_wizards_are_new_for_every_duel()
    {
        var t = New(4, new TournamentRules(3, RandomWizards: true), 5, Me);
        Assert.All(t.State.Entrants, e => Assert.Empty(e.Schools));
        var seen = new List<(string?, string?)>();
        while (!t.State.IsOver)
            foreach (var d in t.NextRound())
            {
                foreach (var seat in d.Plan.SideA.Concat(d.Plan.SideB))
                {
                    Assert.True(seat.Deck is not null && seat.Deck.School == seat.School);
                    if (seat.Person is not null) seen.Add((seat.School, seat.Deck.Name));
                }
                t.Report(d.Match, t.State.Round % 2);
            }
        Assert.True(seen.Count >= 3 && seen.Distinct().Count() > 1);
        Assert.DoesNotContain(seen.Take(2), s => s.Item1 is null);
    }

    [Fact]
    public void Somebody_who_leaves_is_out_and_the_opponent_wins()
    {
        var t = New(4, new TournamentRules(3), 2, Me, (1, "Ben", new[] { Wizard("fire") }));
        t.NextRound();
        var match = t.State.MatchOf(1)!;
        t.Withdraw(1);
        Assert.Equal(match.A == 1 ? match.B : match.A, t.State.Matches.First(m => m.Id == match.Id).Winner);
        Assert.Equal(0, t.State.Find(1)!.LivesLeft);
        t.Report(match.Id, match.A == 1 ? 0 : 1);                   // too late
        Assert.Equal(1, t.State.Entrants.Sum(e => e.Won));
        foreach (var m in t.State.Matches.Where(m => m.Winner is null).ToArray()) t.Report(m.Id, 0);
        Assert.Equal(4, t.State.Find(1)!.Place);
        Assert.DoesNotContain(1, t.NextRound().SelectMany(d => t.State.Matches.Where(m => m.Id == d.Match)).SelectMany(m => new[] { m.A, m.B!.Value }));
    }

    [Fact]
    public void No_computer_has_the_first_name_of_a_person_and_the_duel_uses_its_name()
    {
        string taken = SeatMap.SpareNames[2].Split(' ')[0];
        var t = New(8, new TournamentRules(1), 3, (0, taken, Array.Empty<WizardChoice>()));
        Assert.Equal(8, t.State.Entrants.Select(e => e.Name.Split(' ')[0].ToLowerInvariant()).Distinct().Count());
        var duel = t.NextRound().First(d => d.Plan.People.Any());
        var me = duel.Plan.People.Single();
        using var session = DuelSession.Start(Pack, duel.Plan, me, null);
        var match = t.State.Matches.First(m => m.Id == duel.Match);
        var other = t.State.Find(match.A == 0 ? match.B : match.A)!;
        Assert.Equal((taken, other.Name), (session.View[new Seat(0, 0)].Name, session.View[new Seat(1, 0)].Name));
        session.Flee();
    }

    [Fact]
    public void A_duel_needs_a_winner_a_draw_goes_to_the_healthier_one()
    {
        var plan = new DuelPlan(DuelFormat.PvE, 7, new[] { new SeatPlan("fire", "Me") }, new[] { new SeatPlan("ice", "You") });
        using var session = DuelSession.Start(Pack, plan, new Seat(0, 0), null);
        var view = session.View;
        session.Flee();
        DuelStep.DuelOver Over(int? winner, int mine, int theirs, DuelEnding ending = DuelEnding.Fought)
        {
            var after = view with { Wizards = view.Wizards.Select(w => w with { MaxHealth = w.Seat.Team == 0 ? 1000 : 2000, Health = w.Seat.Team == 0 ? mine : theirs }).ToArray() };
            return new DuelStep.DuelOver(winner, 100, ending == DuelEnding.YouFled) { Before = view, After = after, Ending = ending };
        }
        var (a, b) = (new Seat(0, 0), new Seat(1, 0));
        Assert.Equal((0, 1), (Tournament.WinnerOf(Over(0, 5, 0), plan, a)!.Value, Tournament.WinnerOf(Over(0, 5, 0), plan, b)!.Value));
        Assert.Equal((1, 0), (Tournament.WinnerOf(Over(1, 5, 0, DuelEnding.YouFled), plan, a)!.Value, Tournament.WinnerOf(Over(1, 5, 0, DuelEnding.YouFled), plan, b)!.Value));
        Assert.Equal(0, Tournament.WinnerOf(Over(null, 600, 1100), plan, a));            // 60% against 55%
        Assert.Equal(1, Tournament.WinnerOf(Over(null, 600, 1100), plan, b));            // the same numbers seen from side B
        Assert.Equal(1, Tournament.WinnerOf(Over(null, 500, 1100), plan, a));
        Assert.NotNull(Tournament.WinnerOf(Over(null, 500, 1000), plan, a));             // exactly the same: the seed decides
        Assert.Null(Tournament.WinnerOf(Over(null, 500, 10, DuelEnding.ConnectionLost), plan, a));
    }

    // ---- in a lobby ----

    private static async Task Until(Func<bool> done, string what, double seconds = 30)
    {
        var sw = Stopwatch.StartNew();
        while (!done())
        {
            Assert.True(sw.Elapsed.TotalSeconds < seconds, $"This did not happen: {what}");
            await Task.Delay(5);
        }
    }

    private HostLobby Host(int size, TournamentRules rules, bool alone, bool easy = true)
    {
        var choices = new DuelChoices { SideSize = size / 2, Difficulty = easy ? Difficulty.Easy : Difficulty.Medium, Format = DuelFormat.PvPAlternating, Level = 20 };
        var host = alone ? HostLobby.Alone(Pack, "Hosty", choices, out string? why) : HostLobby.Open(Pack, "Hosty", choices, out why, port: 0);
        Assert.True(host is not null, why);
        _open.Add(host);
        host.SetTournament(rules);
        return host;
    }

    /// <summary>Plays every duel this lobby starts, as the screen would, until told to stop.</summary>
    private static Task Play(Lobby lobby, Func<bool> stop, List<DuelPlan> played, int seed) => Task.Run(async () =>
    {
        while (!stop())
        {
            if (lobby.TryTake() is LobbyEvent.DuelStarted d)
            {
                lock (played) played.Add(d.Plan);
                var over = new AutoPlayer(d.Session, AutoPlayer.Policy.Sensible, seed).Run(TimeSpan.FromSeconds(60));
                lobby.DuelDone(over);
            }
            else await Task.Delay(2);
        }
    });

    [Theory]
    [InlineData(1, false)]
    [InlineData(3, false)]
    [InlineData(3, true)]
    public async Task A_whole_tournament_alone(int lives, bool random)
    {
        var host = Host(8, new TournamentRules(lives, random), alone: true);
        Assert.True(host.IsAlone);
        host.PickWizards(new[] { Wizard("fire"), Wizard("ice"), Wizard("life") });
        Assert.NotNull(host.NextRound());                           // nothing has started
        Assert.Null(host.StartTournament(4));
        Assert.NotNull(host.StartTournament(5));
        var played = new List<DuelPlan>();
        var player = Play(host, () => host.State.Standing!.IsOver, played, 1);
        while (!host.State.Standing!.IsOver)
        {
            await Until(() => host.State.WhyNotNextRound() is null || host.State.Standing!.IsOver, "the round ends", 90);
            if (!host.State.Standing.IsOver) Assert.Null(host.NextRound());
        }
        await player;
        var end = host.State.Standing;
        Assert.Equal(played.Count, end.Matches.Count(m => m.Has(0) && m.B is not null));
        Assert.Equal(played.Count, end.Find(0)!.Won + end.Find(0)!.Lost);
        Assert.Equal((lives, random), (TournamentRecord.Of(end, 0, 20)!.Lives, TournamentRecord.Of(end, 0, 20)!.RandomWizards));
        // The host's difficulty is Easy here: every computer wizard the tournament seated plays simply, and only Easy makes the record Gentle (Medium and Hard are Hard).
        Assert.All(played.SelectMany(p => p.SideA.Concat(p.SideB)).Where(s => s.Person is null), s => Assert.Equal(Difficulty.Easy, s.Difficulty));
        Assert.True(TournamentRecord.Of(end, 0, 20, Difficulty.Easy)!.Gentle);
        Assert.False(TournamentRecord.Of(end, 0, 20, Difficulty.Medium)!.Gentle);
        Assert.False(TournamentRecord.Of(end, 0, 20, Difficulty.Hard)!.Gentle);
        Assert.False(TournamentRecord.Of(end, 0, 20)!.Gentle);                       // not told: Medium
        host.EndTournament();
        Assert.Null(host.State.Standing);
        Assert.Null(host.StartTournament(6));                       // and another one
    }

    [Fact]
    public async Task A_whole_tournament_with_three_people_and_several_duels_at_once()
    {
        var host = Host(4, new TournamentRules(3), alone: false);
        var guests = new List<GuestLobby>();
        foreach (string name in new[] { "Ben", "Cleo" })
        {
            var (g, why) = await GuestLobby.Join(Pack, $"127.0.0.1:{host.Port}", name, null);
            Assert.True(g is not null, why);
            _open.Add(g);
            guests.Add(g);
        }
        Assert.Contains("not ready", host.StartTournament(1));
        var deck = DeckRules.Ready(Pack, "myth")[1];
        guests[0].PickWizards(new[] { new WizardChoice("myth", deck), Wizard("death"), Wizard(null) });
        guests[1].PickWizards(new[] { Wizard("balance"), Wizard("storm"), Wizard("fire") });
        host.PickWizards(new[] { Wizard("ice"), Wizard("ice"), Wizard("ice") });
        foreach (var g in guests) g.SetReady(true);
        await Until(() => host.State.WhyNotStart() is null, "everybody is ready");
        Assert.Null(host.StartTournament(11));
        Assert.Equal(new[] { "myth", "death" }, host.State.Standing!.Entrants[1].Schools.Take(2));

        bool stop = false;
        var plans = new[] { new List<DuelPlan>(), new List<DuelPlan>(), new List<DuelPlan>() };
        var players = new Lobby[] { host, guests[0], guests[1] }.Select((l, i) => Play(l, () => Volatile.Read(ref stop), plans[i], i + 5)).ToArray();
        int together = 0;
        while (!host.State.Standing!.IsOver)
        {
            await Until(() => host.State.WhyNotNextRound() is null || host.State.Standing!.IsOver, "the round ends", 120);
            if (host.State.Standing.IsOver) break;
            Assert.Null(host.NextRound());
            if (host.State.Standing.Matches.Count(m => m.Round == host.State.Standing.Round && (m.A >= 0 || m.B >= 0) && m.B is not null) > 1) together++;
        }
        var end = host.State.Standing;
        foreach (var g in guests) await Until(() => g.State.Standing is { IsOver: true }, "the guests see the end");
        Volatile.Write(ref stop, true);
        await Task.WhenAll(players);

        Assert.True(together > 0, "two duels with people at the same time");
        foreach (var g in guests)
        {
            Assert.Equal(end.Entrants.Select(e => (e.Id, e.Name, e.Won, e.Lost, e.Place)), g.State.Standing!.Entrants.Select(e => (e.Id, e.Name, e.Won, e.Lost, e.Place)));
            Assert.Equal(end.Matches, g.State.Standing.Matches);
            Assert.Equal(plans[g.MyId].Count, end.Matches.Count(m => m.Has(g.MyId) && m.B is not null));
        }
        Assert.Equal(deck.Name, plans[1][0].At(plans[1][0].People.First(p => plans[1][0].At(p).Person == "Ben")).Deck!.Name);
        Assert.Contains(end.Matches, m => m.A >= 0 && m.B >= 0);                  // two people met
    }

    [Fact]
    public async Task A_guest_who_leaves_in_the_middle_is_out_and_the_others_go_on()
    {
        var host = Host(2, new TournamentRules(3), alone: false);
        var (ben, why) = await GuestLobby.Join(Pack, $"127.0.0.1:{host.Port}", "Ben", "ice");
        Assert.True(ben is not null, why);
        _open.Add(ben);
        ben.SetReady(true);
        await Until(() => host.State.WhyNotStart() is null, "Ben is ready");
        Assert.Null(host.StartTournament(1));
        Assert.Null(host.NextRound());
        Assert.NotNull(host.StartDuel());                                          // no single duel in between
        host.SetRules(DuelFormat.PvE, 4, Difficulty.Easy, 100);                               // and no other rules
        Assert.Equal((1, 20), (host.State.SideSize, host.State.Level));
        await Until(() => ben.TryTake() is LobbyEvent.DuelStarted, "Ben's duel starts");
        LobbyEvent.DuelStarted? mine = null;
        await Until(() => (mine = host.TryTake() as LobbyEvent.DuelStarted ?? mine) is not null, "the host's duel starts");
        ben.Dispose();
        var over = new AutoPlayer(mine!.Session, AutoPlayer.Policy.Sensible, 1).Run(TimeSpan.FromSeconds(30));
        Assert.Equal((0, DuelEnding.OtherSideLeft), (over.Winner, over.Ending));
        host.DuelDone(over);
        await Until(() => host.State.Standing is { IsOver: true }, "the tournament is over");
        Assert.Equal("Hosty", host.State.Standing!.Champion!.Name);
        Assert.Equal(1, host.State.Standing.Champion.Won);
    }

    [Fact]
    public void A_tournament_is_kept_in_the_players_file()
    {
        string folder = Path.Combine(Path.GetTempPath(), "wizardsduel-cup-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new PlayerStore(folder);
            var player = store.SignIn("Ben", out _)!;
            Assert.Null(player.Tournaments);
            store.Add(player, new TournamentRecord { Place = 1, Entrants = 8, Lives = 3, RandomWizards = true, Level = 60, People = new[] { "Cleo" } }, out bool saved);
            Assert.True(saved);
            var again = Assert.Single(new PlayerStore(folder).Find("ben")!.Tournaments!);
            Assert.Equal((1, 8, 3, true, 60, "Cleo"), (again.Place, again.Entrants, again.Lives, again.RandomWizards, again.Level, again.People.Single()));
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }
    }

    /// <summary>Item 10 (user, 0.8.4.1): a finished tournament duel, kept in the lobby for the round, shows as finished (<see cref="LiveDuel.Over"/>)
    /// and the host refuses to watch it. Control: make <c>IsOver</c> always false and the Over assertion fails.</summary>
    [Fact]
    public async Task A_finished_tournament_duel_shows_as_over_and_is_not_watched()
    {
        var host = Host(8, new TournamentRules(1), alone: true);          // knockout: it ends quickly
        host.PickWizards(new[] { Wizard("fire"), Wizard("ice"), Wizard("life") });
        Assert.Null(host.StartTournament(5));

        var played = new List<DuelPlan>();
        var player = Play(host, () => host.State.Standing!.IsOver, played, 1);
        while (!host.State.Standing!.IsOver)
        {
            await Until(() => host.State.WhyNotNextRound() is null || host.State.Standing!.IsOver, "the round ends", 90);
            if (!host.State.Standing!.IsOver) Assert.Null(host.NextRound());
        }
        await player;

        // The final round's duels are still kept to watch, and every finished one now reports itself over.
        await Until(() => host.State.Live is { Count: > 0 } l && l.All(d => d.Over), "every finished duel shows as finished", 15);
        var over = host.State.Live!;
        Assert.NotEmpty(over);
        Assert.All(over, d => Assert.True(d.Over, $"duel {d.Id} ('{d.Title}') is finished but did not show as over."));

        // The host does not watch a finished duel: no LobbyEvent.Watching comes.
        while (host.TryTake() is not null) { }
        host.Watch(over[0].Id);
        await Task.Delay(300);
        bool watched = false;
        while (host.TryTake() is { } ev) watched |= ev is LobbyEvent.Watching;
        Assert.False(watched, "the host watched a finished duel.");
    }

    // ---- U15: a new draft tournament after one finishes deals new packs ----

    private static readonly DraftRules Deal = new(3, 10, new[] { new PackKind(PackTheme.Fusion), new PackKind(PackTheme.Minion) }, 7);

    /// <summary>The ids of every card an entrant opens, pack by pack, under these draft rules.</summary>
    private static string[] PackIds(DraftRules rules) =>
        Draft.Open(Pack, rules, "RoosterCat", 20).SelectMany(p => p.Select(s => s.Id)).ToArray();

    /// <summary>U15 (user, 0.8.4.3): when a draft tournament finishes, the next one deals NEW packs. The packs are a pure function of
    /// <see cref="DraftRules.Seed"/> (+ name + pack index), so the host draws a fresh seed when the tournament is cleared and it travels in the
    /// shared state. FAILS before the fix: the second tournament keeps the first draft's seed and so the identical packs.</summary>
    [Fact]
    public async Task A_second_draft_tournament_deals_new_packs()
    {
        var host = Host(2, new TournamentRules(1) { Draft = Deal }, alone: true);        // 2 entrants, knockout: one quick duel
        host.NextDraftSeed = () => 123456;                       // the host's fresh seed: a value that travels, never a clock
        host.PickWizards(new[] { Wizard("fire"), Wizard("ice"), Wizard("life") });

        int seed1 = host.State.Tournament!.Draft!.Seed;          // the configured seed (7)
        var packs1 = PackIds(host.State.Tournament.Draft);

        Assert.Null(host.StartTournament(5));
        var played = new List<DuelPlan>();
        var player = Play(host, () => host.State.Standing!.IsOver, played, 1);
        while (!host.State.Standing!.IsOver)
        {
            await Until(() => host.State.WhyNotNextRound() is null || host.State.Standing!.IsOver, "the round ends", 90);
            if (!host.State.Standing.IsOver) Assert.Null(host.NextRound());
        }
        await player;

        host.EndTournament();                                    // U15: the chokepoint reseeds the draft for the next tournament
        Assert.Null(host.State.Standing);

        int seed2 = host.State.Tournament!.Draft!.Seed;          // reseeded (123456) under the fix; still 7 before it
        var packs2 = PackIds(host.State.Tournament.Draft);

        Assert.NotEqual(seed1, seed2);                           // before the fix both are 7 → this fails (bug reproduced)
        Assert.NotEqual(packs1, packs2);                         // and the packs the next entrant draws differ

        Assert.Null(host.StartTournament(6));                    // the second draft tournament really runs, on the new packs
        Assert.NotNull(host.State.Standing);
    }

    /// <summary>Control for U15: the reseed draws from the host's own seed source at <see cref="HostLobby.EndTournament"/> (goes red if the
    /// reseed is removed), and <see cref="Draft.Open"/> stays a pure function of the seed — the same seed gives the same packs, a new seed is the
    /// only way to new ones (the root cause of the reuse).</summary>
    [Fact]
    public void The_reseed_draws_a_fresh_draft_seed_from_the_host_source()
    {
        var host = Host(2, new TournamentRules(1) { Draft = Deal }, alone: true);
        host.NextDraftSeed = () => 999;
        host.PickWizards(new[] { Wizard("fire") });
        Assert.Null(host.StartTournament(5));
        host.EndTournament();                                    // end before its time: the reseed still runs
        Assert.Equal(999, host.State.Tournament!.Draft!.Seed);   // RED if EndTournament stops reseeding

        var a = PackIds(Deal);
        Assert.Equal(a, PackIds(Deal));                          // pure function: same seed, same packs
        Assert.NotEqual(a, PackIds(Deal with { Seed = 999 }));   // a new seed is what gives new packs
    }
}
