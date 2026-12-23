using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// C5 scope 0b: the duel of a question mark (RunDuels.ForMystery). The run is a level 60 fire wizard with 777 health on a question mark of level 90, so the three
/// levels that matter are told apart: the player's and the teammates' 60, the node's 90 (the enemies), and 33 (the PvP wizard of the outcome). Seat counts are
/// worked out by hand from the outcome: a team of n is n on each side (the player and n - 1 teammates against n), an ambush is 1 against its enemies.
/// </summary>
public class MysteryDuelsTests
{
    private static ContentPack Pack => Fx.NoEnemyContent;   // plain wizards: the seat rules of C5 (the floor's own enemies are RunEnemiesTests)

    private static Run Hero(int seed = 77) => Fx.RunOf("fire", 60, health: 777, seed: seed);

    private static MapNode Qm(int id = 7) => Fx.Node(90, EventKind.Mystery, id);

    private static DuelSetup.Built Build(DuelPlan plan) =>
        DuelSetup.Build(Pack, plan, new Seat(0, 0), _ => new GreedyAiController(Array.Empty<Spell>()));

    /// <summary>The school the seed of a purpose gives, worked from RunSeeds (so a test can name the purpose a seat must have been rolled by).</summary>
    private static string SchoolOf(Run run, MapNode node, string purpose) =>
        DuelSetup.Schools[(int)(new SeededRandom(RunSeeds.For(run.Seed, run.Arc, node.Id, purpose)).NextDouble() * DuelSetup.Schools.Count)];

    // ---- team ----

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Team_PlayerAndTeammatesAgainstTheSameNumber(int size)
    {
        var duel = RunDuels.ForMystery(Hero(), Qm(), Pack, new MysteryOutcome(MysteryKind.Team) { TeamSize = size });
        var plan = duel.Plan;
        Assert.Equal(DuelFormat.PvE, plan.Format);
        Assert.Equal((size, size), (plan.SideA.Count, plan.SideB.Count));          // 2v2, 3v3, 4v4: n against n
        Assert.Equal(size, duel.EnemyElite.Count);                                  // a flag for each enemy, none for the teammates

        // Place 1 (seat 0) is the player: the run's school, exact level, carried health, its own (empty) person name.
        var me = plan.SideA[0];
        Assert.Equal(("fire", "", 60, 777), (me.School, me.Person, me.Level, me.StartHealth));
        // The rest of side A are computer teammates of the PLAYER's level at full health, with a deck dealt to them.
        Assert.Equal(size - 1, plan.SideA.Skip(1).Count());
        Assert.All(plan.SideA.Skip(1), t =>
        {
            Assert.Null(t.Person);
            Assert.Equal(60, t.Level);
            Assert.Null(t.StartHealth);
            Assert.Contains(t.School!, DuelSetup.Schools);
            Assert.NotNull(t.Deck);
        });
        // The enemies are computer wizards of the NODE's level.
        Assert.All(plan.SideB, e =>
        {
            Assert.Null(e.Person);
            Assert.Equal(90, e.Level);
            Assert.NotNull(e.Deck);
        });
        Assert.Equal(90, plan.Level);
        Assert.Equal(new[] { new Seat(0, 0) }, plan.People);                        // the only person is the player

        // The plan builds and runs as the numbers say: the player at 777 of the level 60 maximum, the teammates full at 60, the enemies full at 90.
        var built = Build(plan);
        Assert.Equal((size, size), (built.State.TeamA.Count, built.State.TeamB.Count));
        var player = built.State.TeamA[0];
        Assert.Equal(("fire", 777, WizardLevels.Exact("fire", 60).Health, 60), (player.SchoolId, player.Health, player.MaxHealth, built.Seats.LevelOf(player)));
        foreach (var mate in built.State.TeamA.Skip(1))
        {
            Assert.Equal(60, built.Seats.LevelOf(mate));
            Assert.Equal(WizardLevels.Exact(mate.SchoolId, 60).Health, mate.MaxHealth);
            Assert.Equal(mate.MaxHealth, mate.Health);
        }
        foreach (var enemy in built.State.TeamB)
        {
            Assert.Equal(90, built.Seats.LevelOf(enemy));
            // Fewer than four wizards face enemies with less health (user 2026-12-22): at level 60 for the highest of the side, 21% less against two, 7% against three.
            int share = size switch { 2 => 79, 3 => 93, _ => 100 };
            Assert.Equal((int)Math.Round(WizardLevels.Exact(enemy.SchoolId, 90).Health * share / 100m, MidpointRounding.AwayFromZero), enemy.MaxHealth);
        }
        // CONTROL: the teammates' level (60) is not the node's (90), and the two levels give different health, so the check above can tell them apart.
        Assert.NotEqual(WizardLevels.Exact("storm", 60).Health, WizardLevels.Exact("storm", 90).Health);
    }

    [Fact]
    public void Team_EveryComputerSeatIsRolledApart()
    {
        // Each school is the one of its own purpose: mateschool{j} for teammate j (place j + 1), enemyschool{i} for enemy i. Worked from RunSeeds, so a seat that
        // rolled by another seat's purpose would show.
        int mateEqualsEnemy = 0, matesDiffer = 0;
        for (int seed = 1; seed <= 60; seed++)
        {
            var run = Hero(seed);
            var node = Qm();
            var plan = RunDuels.ForMystery(run, node, Pack, new MysteryOutcome(MysteryKind.Team) { TeamSize = 4 }).Plan;
            for (int j = 0; j < 3; j++) Assert.Equal(SchoolOf(run, node, $"mateschool{j}"), plan.SideA[j + 1].School);
            for (int i = 0; i < 4; i++) Assert.Equal(SchoolOf(run, node, $"enemyschool{i}"), plan.SideB[i].School);
            if (plan.SideA[1].School == plan.SideB[0].School) mateEqualsEnemy++;
            if (plan.SideA[1].School != plan.SideA[2].School) matesDiffer++;
        }
        // CONTROL: teammate 0 does not just copy enemy 0 (7 schools: about 1 in 7 coincide), and teammates differ from each other. Not vacuous.
        Assert.InRange(mateEqualsEnemy, 1, 30);
        Assert.InRange(matesDiffer, 30, 60);
    }

    [Fact]
    public void Team_EliteFlagsAreForTheEnemiesOnly()
    {
        var team = new MysteryOutcome(MysteryKind.Team) { TeamSize = 3 };
        var all = RunDuels.ForMystery(Hero(), Qm(), Pack, team, 1.0);
        Assert.Equal(new[] { true, true, true }, all.EnemyElite);                    // three enemies, not five seats
        Assert.Equal(6, all.Plan.SideA.Count + all.Plan.SideB.Count);
        var none = RunDuels.ForMystery(Hero(), Qm(), Pack, team, 0.0);
        Assert.Equal(new[] { false, false, false }, none.EnemyElite);
        // An elite takes the place of an enemy, so the seats are the same either way.
        Assert.Equal(none.Plan.SideB.Select(s => (s.School, s.Level)), all.Plan.SideB.Select(s => (s.School, s.Level)));
    }

    // ---- ambush ----

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public void Ambush_TheLonePlayerAgainstTheEnemiesOfTheNodesLevel(int enemies)
    {
        var duel = RunDuels.ForMystery(Hero(), Qm(), Pack, new MysteryOutcome(MysteryKind.Ambush) { Enemies = enemies });
        Assert.Equal(DuelFormat.PvE, duel.Plan.Format);
        Assert.Equal((1, enemies), (duel.Plan.SideA.Count, duel.Plan.SideB.Count));  // 1v3, 1v4
        Assert.Equal(enemies, duel.EnemyElite.Count);
        Assert.Equal(("fire", "", 60, 777), (duel.Plan.SideA[0].School, duel.Plan.SideA[0].Person, duel.Plan.SideA[0].Level, duel.Plan.SideA[0].StartHealth));
        Assert.All(duel.Plan.SideB, e => Assert.Equal(90, e.Level));
        // It is today's lone-player duel against that many: the same plan as Against gives.
        var direct = RunDuels.Against(Hero(), Qm(), Pack, enemies, RunDuels.EliteChance, DuelFormat.PvE);
        Assert.Equal(direct.Plan.Seed, duel.Plan.Seed);
        Assert.Equal(direct.Plan.SideB.Select(s => (s.School, s.Deck)), duel.Plan.SideB.Select(s => (s.School, s.Deck)));
        Assert.Equal(direct.EnemyElite, duel.EnemyElite);
        // CONTROL: the elite flag follows the chance, as in any duel.
        Assert.All(RunDuels.ForMystery(Hero(), Qm(), Pack, new MysteryOutcome(MysteryKind.Ambush) { Enemies = enemies }, 1.0).EnemyElite, e => Assert.True(e));
    }

    // ---- PvP ----

    [Fact]
    public void PvP_OneEnemyAtTheRolledLevel_NotTheNodes_InPvPFormat()
    {
        var banned = Pack.Spells.Where(s => !s.AllowedInPvP).Select(s => s.Id).ToHashSet();
        Assert.NotEmpty(banned);
        for (int seed = 1; seed <= 20; seed++)
        {
            var duel = RunDuels.ForMystery(Hero(seed), Qm(), Pack, new MysteryOutcome(MysteryKind.PvP) { WizardLevel = 33 });
            var plan = duel.Plan;
            Assert.Equal(DuelFormat.PvPAlternating, plan.Format);
            Assert.Equal((1, 1), (plan.SideA.Count, plan.SideB.Count));
            Assert.Equal(33, plan.SideB[0].Level);                                  // the rolled level, not the node's 90
            Assert.Equal(33, plan.Level);                                           // so the deck rules of the duel are those of 33
            Assert.Equal(("fire", 60, 777), (plan.SideA[0].School, plan.SideA[0].Level, plan.SideA[0].StartHealth));
            Assert.Single(duel.EnemyElite);
            // The enemy's deck holds nothing PvP bans.
            Assert.DoesNotContain(plan.SideB[0].Deck!.Cards.Concat(plan.SideB[0].Deck!.SideCards), c => banned.Contains(c.SpellId));
        }
        var alone = RunDuels.ForMystery(Hero(), Qm(), Pack, new MysteryOutcome(MysteryKind.PvP) { WizardLevel = 33 }).Plan;
        var built = Build(alone);
        var enemy = built.State.TeamB[0];
        Assert.Equal(33, built.Seats.LevelOf(enemy));
        Assert.Equal(WizardLevels.Exact(enemy.SchoolId, 33).Health + (alone.SideB[0].GearIds ?? Array.Empty<string>()).Sum(id => Pack.GearById(id).MaxHealth), enemy.MaxHealth);     // and the few pieces it may wear (user 2026-12-23)
        Assert.Equal(60, built.Seats.LevelOf(built.State.TeamA[0]));
        // CONTROL: an ordinary PvP duel node of the same level gives its enemy the NODE's level, so the 33 above is the outcome's doing.
        var node = Fx.Node(90, EventKind.PvPDuel, 7);
        Assert.Equal(90, RunDuels.Duel(Hero(), node, Pack).Plan.SideB[0].Level);
    }

    // ---- miniboss ----

    [Fact]
    public void Miniboss_OneEnemySlot_NeverFlaggedElite()
    {
        var mini = new MysteryOutcome(MysteryKind.Miniboss);
        // Even at an elite chance of 1 the slot is not an elite (C6 puts the miniboss there).
        var duel = RunDuels.ForMystery(Hero(), Qm(), Pack, mini, 1.0);
        Assert.Equal(DuelFormat.PvE, duel.Plan.Format);
        Assert.Equal((1, 1), (duel.Plan.SideA.Count, duel.Plan.SideB.Count));
        Assert.Equal(new[] { false }, duel.EnemyElite);
        Assert.Equal(90, duel.Plan.SideB[0].Level);
        Assert.Equal(new[] { false }, RunDuels.ForMystery(Hero(), Qm(), Pack, mini).EnemyElite);
        // CONTROL: the same one slot of an ambush-like duel at chance 1 IS an elite, so the false above is the miniboss rule.
        Assert.Equal(new[] { true }, RunDuels.Against(Hero(), Qm(), Pack, 1, 1.0, DuelFormat.PvE).EnemyElite);
    }

    // ---- the rest ----

    [Theory]
    [InlineData(MysteryKind.Story)]
    [InlineData(MysteryKind.Event)]
    public void NoDuelOfItsOwn_Throws(MysteryKind kind)
    {
        Assert.Throws<ArgumentException>(() => RunDuels.ForMystery(Hero(), Qm(), Pack, new MysteryOutcome(kind)));
    }

    [Fact]
    public void ForMystery_IsDeterministic_AndOfTheNode()
    {
        var team = new MysteryOutcome(MysteryKind.Team) { TeamSize = 3 };
        var a = RunDuels.ForMystery(Hero(), Qm(), Pack, team);
        var b = RunDuels.ForMystery(Hero(), Qm(), Pack, team);
        Assert.Equal(a.Plan.Seed, b.Plan.Seed);
        Assert.Equal(a.EnemyElite, b.EnemyElite);
        Assert.Equal(a.Plan.SideA.Select(s => (s.School, s.Deck)), b.Plan.SideA.Select(s => (s.School, s.Deck)));
        Assert.Equal(a.Plan.SideB.Select(s => (s.School, s.Deck)), b.Plan.SideB.Select(s => (s.School, s.Deck)));
        // CONTROL: another question mark of the same run is another duel.
        Assert.NotEqual(a.Plan.Seed, RunDuels.ForMystery(Hero(), Qm(8), Pack, team).Plan.Seed);
    }

    [Fact]
    public void ExistingDuels_RollExactlyAsBefore()
    {
        // Values MEASURED on the C4 commit (7d516f5), before teammates and the enemy-level override existed: a level 43 fire run, seed 1, 501 health, on a level 40
        // duel node (id 5) and a level 40 dungeon node (id 9). The new parameters default to nothing, so every existing seed purpose and seat is the same.
        var run = Fx.RunOf("fire", 43, health: 501, seed: 1);
        var duel = RunDuels.Duel(run, Fx.Node(40, EventKind.Duel, 5), Pack);
        Assert.Equal(-1210314702, duel.Plan.Seed);
        Assert.Equal(new[] { ("ice", "deck.wizard-ice-close-the-door"), ("fire", "deck.wizard-fire") }, duel.Plan.SideB.Select(s => (s.School!, s.Deck!.Id)));
        Assert.Equal(new[] { false, false }, duel.EnemyElite);
        Assert.Single(duel.Plan.SideA);
        Assert.Equal(40, duel.Plan.Level);

        var elite = RunEvents.DungeonFights(run, Fx.Node(40, EventKind.Dungeon, 9), Pack)[1];
        Assert.Equal(FightKind.Elite, elite.Kind);
        Assert.Equal(976667023, elite.Duel.Plan.Seed);
        Assert.Equal(new[] { ("balance", "deck.wizard-balance"), ("life", "deck.wizard-life-one-last-acorn") }, elite.Duel.Plan.SideB.Select(s => (s.School!, s.Deck!.Id)));
        Assert.Equal(new[] { true, true }, elite.Duel.EnemyElite);

        // The real elite chance: seed 12 (512 health, node id 6) rolls an elite in the second slot only.
        var rolled = RunDuels.Duel(Fx.RunOf("fire", 43, health: 512, seed: 12), Fx.Node(40, EventKind.Duel, 6), Pack);
        Assert.Equal(816814144, rolled.Plan.Seed);
        Assert.Equal(new[] { false, true }, rolled.EnemyElite);
    }
}
