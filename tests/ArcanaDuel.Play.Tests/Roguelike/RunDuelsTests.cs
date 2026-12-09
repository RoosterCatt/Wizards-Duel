using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>Task 2 of C4: the per-seat level, health and gear of a duel plan, and the plan of a step of a run. The numbers are written out by hand:
/// storm is the school where the old ten-step table and the exact chart differ (1200 against 1233 at level 50), the other levels are from
/// <see cref="LevelExactTests"/> (storm 400 at level 1, 2133 at level 100) and, for level 33, from the generated exact table (storm 944; the old
/// table rounds 33 to 30 and says 893).</summary>
public class RunDuelsTests
{
    private static ContentPack Pack => Fx.NoEnemyContent;   // plain wizards: the seat rules of C4 (the floor's own enemies are RunEnemiesTests)

    private static DuelSetup.Built Build(DuelPlan plan) =>
        DuelSetup.Build(Pack, plan, new Seat(0, 0), _ => new GreedyAiController(Array.Empty<Spell>()));

    private static DuelPlan Storms(SeatPlan a, SeatPlan b, int level = 50) =>
        new(DuelFormat.PvE, 11, new[] { a }, new[] { b }) { Level = level };

    private static string Cards(Combatant c) => string.Join(",", c.Deck!.Cards.Select(d => $"{d.SpellId}x{d.Copies}"));

    private static Run RunAt(int level, int health, int seed = 77, int arc = 1) =>
        new(seed, "fire", arc, level, 0, health, 0, new Dictionary<string, int>(), null, Array.Empty<string>(), Array.Empty<string>(),
            MapMaker.Make(seed, Arcs.For(arc)), null, Array.Empty<int>(), Run.CurrentVersion);

    private static MapNode Node(int level, EventKind kind = EventKind.Duel, int id = 3) =>
        new(id, 2, 1, kind, level, Array.Empty<int>());

    // ---- B/C: the per-seat values ----

    [Fact]
    public void OldPlan_Unchanged()
    {
        // Every per-seat field null: the old formulas. Storm at level 50: health 1200 (old table), power pips 40%, archmastery 0.8 x 50 = 40.
        var built = Build(Storms(new SeatPlan("storm", ""), new SeatPlan("storm")));
        foreach (var c in new[] { built.State.TeamA[0], built.State.TeamB[0] })
        {
            Assert.Equal((1200, 1200, 0.40, 40.0, 50), (c.MaxHealth, c.Health, c.PowerPipChance, c.Archmastery, c.Level));
            Assert.Equal(50, built.Seats.LevelOf(c));
        }
        // The old level rounds to a tenth: a plan at level 33 is built at 30 (storm 893, power pips 25%, archmastery 1.0 below level 50).
        var rounded = Build(Storms(new SeatPlan("storm", ""), new SeatPlan("storm"), level: 33));
        Assert.Equal((893, 893, 0.25, 1.0, 30), (rounded.State.TeamA[0].MaxHealth, rounded.State.TeamA[0].Health, rounded.State.TeamA[0].PowerPipChance,
            rounded.State.TeamA[0].Archmastery, rounded.State.TeamA[0].Level));

        // The dice are the same as before, too: giving one seat its level (the same one the plan has) draws nothing more or less, so the
        // other seat gets the same cards, and so does the seat itself.
        var plain = Build(Storms(new SeatPlan("storm", ""), new SeatPlan("storm")));
        var same = Build(Storms(new SeatPlan("storm", "") { Level = 50 }, new SeatPlan("storm")));
        Assert.Equal(Cards(plain.State.TeamB[0]), Cards(same.State.TeamB[0]));
        Assert.Equal(Cards(plain.State.TeamA[0]), Cards(same.State.TeamA[0]));

        // CONTROL: the check can see a change. A seat level of 50 is the exact chart (storm 1233), not the old 1200.
        Assert.Equal(1233, same.State.TeamA[0].MaxHealth);
        Assert.NotEqual(plain.State.TeamA[0].MaxHealth, same.State.TeamA[0].MaxHealth);
        Assert.Equal(1200, same.State.TeamB[0].MaxHealth);
    }

    [Theory]
    [InlineData(1, 400, 0.0, 1.0)]
    [InlineData(33, 944, 0.27, 1.0)]
    [InlineData(100, 2133, 0.40, 80.0)]
    public void SeatLevel_SetsHealthFromExact(int level, int health, double powerPips, double archmastery)
    {
        var built = Build(Storms(new SeatPlan("storm", "") { Level = level }, new SeatPlan("storm")));
        var c = built.State.TeamA[0];
        Assert.Equal(health, c.MaxHealth);
        Assert.Equal(WizardLevels.Exact("storm", level).Health, c.MaxHealth);
        Assert.Equal(health, c.Health);
        Assert.Equal(powerPips, c.PowerPipChance, 6);
        Assert.Equal(archmastery, c.Archmastery, 6);
        Assert.Equal((level, level), (c.Level, built.Seats.LevelOf(c)));
        // CONTROL: the other seat has no level of its own and keeps the plan's (1200 at 50), and a different level gives a different health.
        Assert.Equal(1200, built.State.TeamB[0].MaxHealth);
        Assert.NotEqual(1200, c.MaxHealth);
        var other = Build(Storms(new SeatPlan("storm", "") { Level = level + 1 }, new SeatPlan("storm"))).State.TeamA[0];
        Assert.NotEqual(c.MaxHealth, other.MaxHealth);
    }

    [Theory]
    [InlineData(30, 1.0)]
    [InlineData(49, 1.0)]
    [InlineData(50, 40.0)]
    [InlineData(100, 80.0)]
    public void SeatLevel_ArchmasteryIsNeverZero(int level, double expected)
    {
        // Question BO: 1.0 below level 50, 0.8 x level from 50 on (exact-level granularity). The chart itself says 0 below 50 and is not used there.
        var c = Build(Storms(new SeatPlan("storm", "") { Level = level }, new SeatPlan("storm"))).State.TeamA[0];
        Assert.Equal(expected, c.Archmastery, 6);
        // CONTROL: health still comes from the chart, and the raw chart value below 50 is 0 (which the build must not use).
        Assert.Equal(WizardLevels.Exact("storm", level).Health, c.MaxHealth);
        if (level < 50)
        {
            Assert.Equal(0.0, WizardLevels.Exact("storm", level).Archmastery);
            Assert.NotEqual(WizardLevels.Exact("storm", level).Archmastery, c.Archmastery);
        }
        else Assert.Equal(WizardLevels.Exact("storm", level).Archmastery, c.Archmastery);
    }

    [Fact]
    public void StartHealth_CarriesIn()
    {
        var built = Build(Storms(new SeatPlan("storm", "") { Level = 100, StartHealth = 500 }, new SeatPlan("storm") { StartHealth = 99999 }));
        Assert.Equal((500, 2133), (built.State.TeamA[0].Health, built.State.TeamA[0].MaxHealth));
        // Past the top it starts full; and at least 1 whatever it is told.
        Assert.Equal((1200, 1200), (built.State.TeamB[0].Health, built.State.TeamB[0].MaxHealth));
        Assert.Equal(1, Build(Storms(new SeatPlan("storm", "") { StartHealth = 0 }, new SeatPlan("storm"))).State.TeamA[0].Health);
        // CONTROL: null starts at the top.
        var full = Build(Storms(new SeatPlan("storm", "") { Level = 100 }, new SeatPlan("storm"))).State.TeamA[0];
        Assert.Equal((2133, 2133), (full.Health, full.MaxHealth));
    }

    // ---- D: the plan of a step of a run ----

    [Fact]
    public void RunDuel_IgnoresSandbox()
    {
        // CONTROL first: the same sandbox rules DO reach an ordinary plan.
        var rules = new GameRules { Stats = new WizardStats { Health = 150 }, FastPvP = true, PetPlaces = true };
        var ordinary = DuelSetup.PlanFor(Pack, new DuelChoices { Seed = 3, Format = DuelFormat.PvPAlternating, Rules = rules });
        Assert.NotNull(ordinary.Stats);
        Assert.True(ordinary.FastPvP);
        Assert.True(ordinary.PetPlaces);

        foreach (var kind in new[] { EventKind.Duel, EventKind.PvPDuel })
        {
            var plan = RunDuels.Duel(RunAt(40, 900), Node(40, kind), Pack).Plan;
            Assert.Null(plan.Stats);
            Assert.False(plan.FastPvP);
            Assert.False(plan.PetPlaces);
        }
    }

    [Fact]
    public void PvPDuel_BansPvPBannedCards()
    {
        var banned = Pack.Spells.Where(s => !s.AllowedInPvP).Select(s => s.Id).ToHashSet();
        Assert.NotEmpty(banned);
        bool Holds(Deck d) => d.Cards.Concat(d.SideCards).Any(c => banned.Contains(c.SpellId));

        // CONTROL: the pack has a ready-made deck with a PvP-banned card ("kitchen-disaster" has the caldera tortoise). The rules throw it out of a
        // PvP duel and keep it in a PvE one, so the format is what the checks below depend on.
        var kitchen = Pack.Decks.Single(d => d.Id == "deck.wizard-fire-kitchen-disaster");
        Assert.True(Holds(kitchen));
        Assert.NotEmpty(DeckRules.NotAllowed(Pack, kitchen, DuelFormat.PvPAlternating, 50));
        Assert.Empty(DeckRules.NotAllowed(Pack, kitchen, DuelFormat.PvE, 50));

        for (int seed = 1; seed <= 40; seed++)
        {
            var pvp = RunDuels.Duel(RunAt(50, 1000, seed), Node(50, EventKind.PvPDuel), Pack).Plan;
            Assert.Equal(DuelFormat.PvPAlternating, pvp.Format);
            Assert.Equal(DuelFormat.PvE, RunDuels.Duel(RunAt(50, 1000, seed), Node(50), Pack).Plan.Format);
            // The decks dealt to the enemies, and the decks of the wizards as built, hold nothing PvP bans.
            foreach (var enemy in pvp.SideB)
            {
                Assert.NotNull(enemy.Deck);
                Assert.Empty(DeckRules.NotAllowed(Pack, enemy.Deck!, DuelFormat.PvPAlternating, 50));
                Assert.False(Holds(enemy.Deck!));
            }
            Assert.All(Build(pvp).State.TeamB, e => Assert.False(Holds(e.Deck!)));
        }
    }

    [Fact]
    public void Enemies_OneBelowN_TwoFromN()
    {
        // [user] One enemy below RunDuels.TwoEnemiesFromLevel, two from it. The threshold is a user lever (P1 Wave 3, now 20): the test reads the constant so it never hardcodes the number.
        int n = RunDuels.TwoEnemiesFromLevel;
        foreach (int level in new[] { 1, n - 1, n, n + 50 })
            foreach (var kind in new[] { EventKind.Duel, EventKind.PvPDuel })
            {
                var plan = RunDuels.Duel(RunAt(level, 400), Node(level, kind), Pack).Plan;
                Assert.Equal(RunDuels.EnemyCount(level), plan.SideB.Count);           // the public rule
                Assert.Equal(level < n ? 1 : 2, plan.SideB.Count);                    // one below, two from
                Assert.Single(plan.SideA);
                Assert.All(plan.SideB, s => Assert.Equal(level, s.Level));
            }
        // CONTROL: one below the threshold has fewer enemies than at it.
        Assert.NotEqual(RunDuels.Duel(RunAt(n - 1, 400), Node(n - 1), Pack).Plan.SideB.Count,
                        RunDuels.Duel(RunAt(n, 400), Node(n), Pack).Plan.SideB.Count);
    }

    [Fact]
    public void Elite_ReplacesNeverAdds()
    {
        var run = RunAt(60, 1000);
        var node = Node(60);
        var none = RunDuels.Duel(run, node, Pack, 0.0);
        var all = RunDuels.Duel(run, node, Pack, 1.0);
        Assert.All(none.EnemyElite, e => Assert.False(e));
        Assert.All(all.EnemyElite, e => Assert.True(e));
        // Same seats either way: an elite takes the place of a regular enemy, same school and level, never an extra seat.
        Assert.Equal(2, none.Plan.SideB.Count);
        Assert.Equal(none.Plan.SideB.Count, all.Plan.SideB.Count);
        Assert.Equal(none.EnemyElite.Count, none.Plan.SideB.Count);
        Assert.Equal(all.EnemyElite.Count, all.Plan.SideB.Count);
        Assert.Equal(none.Plan.SideB.Select(s => (s.School, s.Level)), all.Plan.SideB.Select(s => (s.School, s.Level)));

        // The real chance (8%) over many nodes: elites do happen, most slots are regular, and the seat count never grows.
        int slots = 0, elites = 0;
        for (int seed = 1; seed <= 300; seed++)
            foreach (int level in new[] { 5, 60 })
            {
                var r = RunDuels.Duel(RunAt(level, 500, seed), Node(level), Pack);
                Assert.Equal(RunDuels.EnemyCount(level), r.Plan.SideB.Count);
                Assert.Equal(r.Plan.SideB.Count, r.EnemyElite.Count);
                slots += r.EnemyElite.Count;
                elites += r.EnemyElite.Count(e => e);
            }
        Assert.Equal(900, slots);
        Assert.InRange(elites, 40, 110);   // 8% of 900 is 72
    }

    [Fact]
    public void RunDuel_IsDeterministic_AndBuildsTheRunsWizard()
    {
        var run = RunAt(60, 777);
        var node = Node(60);
        var a = RunDuels.Duel(run, node, Pack);
        var b = RunDuels.Duel(run, node, Pack);
        Assert.Equal(a.Plan.Seed, b.Plan.Seed);
        Assert.Equal(a.EnemyElite, b.EnemyElite);
        Assert.Equal(a.Plan.SideB.Select(s => (s.School, s.Deck)), b.Plan.SideB.Select(s => (s.School, s.Deck)));
        // CONTROL: another node of the same run is another duel.
        Assert.NotEqual(a.Plan.Seed, RunDuels.Duel(run, Node(60, id: 4), Pack).Plan.Seed);

        // The plan runs: the player's wizard is the run's school, at the run's exact level and carried health; enemies are the node's level.
        var built = Build(a.Plan);
        var me = built.State.TeamA[0];
        Assert.Equal(("fire", WizardLevels.Exact("fire", 60).Health, 777, 60), (me.SchoolId, me.MaxHealth, me.Health, built.Seats.LevelOf(me)));
        Assert.All(built.State.TeamB, e => Assert.Equal(60, built.Seats.LevelOf(e)));
        Assert.All(built.State.TeamB, e => Assert.Equal(WizardLevels.Exact(e.SchoolId, 60).Health, e.MaxHealth));
        Assert.All(built.State.TeamB, e => Assert.Equal(e.MaxHealth, e.Health));
    }
}
