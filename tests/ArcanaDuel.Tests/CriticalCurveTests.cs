using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// 0.8.4.4: critical and block from ratings (mechanics.md section 1). The curve, and a cast that rolls its critical once (N-q46, user 2026-12-20):
/// that one roll is held against each target's own chance, and every target that takes the critical has its own block roll and its own size of the
/// critical. Numbers are worked by hand; <see cref="ScriptedRandom"/> throws when a roll too many is asked for, and <c>Remaining</c> shows one too few.
/// </summary>
public class CriticalCurveTests
{
    private const string Fire = "fire", Ice = "ice";

    // ---- the curve ----

    [Theory]
    [InlineData(100, 100, 100, 0, 0.75)]       // the three examples of the source
    [InlineData(200, 100, 100, 0, 0.857)]
    [InlineData(100, 200, 100, 0, 0.60)]
    [InlineData(73, 0, 50, 50, 0.407)]         // 219 / 269, half of it at level 50
    [InlineData(100, 100, 170, 0, 0.75)]       // above level 100 the level gives nothing more
    [InlineData(0, 50, 100, 100, 0.0)]
    [InlineData(0, 0, 100, 0, 0.0)]            // no 0 / 0
    public void Chance_of_a_critical(double c, double b, int casterLevel, int targetLevel, double chance) =>
        Assert.Equal(chance, CriticalCurve.Chance(c, b, casterLevel, targetLevel), 3);

    [Theory]
    [InlineData(100, 100, 0.25)]
    [InlineData(200, 100, 0.143)]
    [InlineData(100, 200, 0.40)]
    [InlineData(100, 0, 0.0)]
    [InlineData(0, 0, 0.0)]
    public void Chance_to_block_it(double c, double b, double chance) => Assert.Equal(chance, CriticalCurve.BlockChance(c, b), 3);

    [Theory]
    [InlineData(100, 100, 1.25)]
    [InlineData(200, 100, 1.40)]
    [InlineData(100, 200, 1.143)]
    [InlineData(10, 0, 2.0)]
    [InlineData(0, 0, 2.0)]
    [InlineData(0, 50, 1.0)]
    public void Damage_of_a_critical(double c, double b, double factor) => Assert.Equal(factor, CriticalCurve.Factor(c, b), 3);

    // ---- a cast: one critical roll, and one block roll for each target that takes the critical ----

    /// <summary>Level 100, so the caster's level takes nothing off and a target's level is 100 under the line.</summary>
    private static Combatant Wizard(string name, double crit = 0, double block = 0, double critChance = 0, double blockChance = 0, int level = 100) =>
        new(name, Fire, 2000, critChance: critChance, blockChance: blockChance) { Level = level, CritRating = crit, BlockRating = block };

    private static Spell Wave => new("wave", "Wave", Fire, 0, 1.0, TargetMode.AllEnemies, [new DamageEffect(100)]);
    private static Spell Bolt => new("bolt", "Bolt", Fire, 0, 1.0, TargetMode.SingleEnemy, [new DamageEffect(100)]);

    /// <summary>Casts with exactly these rolls: one too many throws, one too few fails here.</summary>
    private static IReadOnlyList<(int Damage, bool Crit, bool Blocked)> Cast(Combatant caster, Spell spell, Combatant[] foes, Combatant[] on, params double[] rolls)
    {
        var dice = new ScriptedRandom(rolls);
        var result = new TurnResolver(dice).CastAt(new DuelState([caster], foes), caster, spell, on);
        Assert.Equal(0, dice.Remaining);
        return result.Targets.Select(t => (t.DamageDealt, t.WasCrit, t.WasBlocked)).ToArray();
    }

    [Fact]
    public void One_critical_roll_for_every_target_and_each_blocks_on_its_own()
    {
        // C 100. Against B 0: 300 / 400 = 0.75, no block, x2. Against B 100: 300 / 500 = 0.60, block 100 / 400 = 0.25, x1.25.
        // Accuracy, the one critical roll (0.59 is under both), block of b. A roll for each target would take 0.25 as b's critical and then want a block roll.
        Combatant[] Foes() => [Wizard("a"), Wizard("b", block: 100)];
        var both = Foes();
        Assert.Equal([(200, true, false), (125, true, false)], Cast(Wizard("me", crit: 100), Wave, both, both, 0.0, 0.59, 0.25));
        both = Foes();
        Assert.Equal([(200, true, false), (100, false, true)], Cast(Wizard("me", crit: 100), Wave, both, both, 0.0, 0.59, 0.24));
    }

    [Fact]
    public void The_one_roll_is_held_against_each_targets_own_chance()
    {
        // 0.61 is under a's 0.75 and over b's 0.60: a takes the critical, b not, and b rolls no block.
        Combatant[] foes = [Wizard("a"), Wizard("b", block: 100)];
        Assert.Equal([(200, true, false), (100, false, false)], Cast(Wizard("me", crit: 100), Wave, foes, foes, 0.0, 0.61));
        foes = [Wizard("a"), Wizard("b", block: 100)];      // control: over both, nobody; still one roll
        Assert.Equal([(100, false, false), (100, false, false)], Cast(Wizard("me", crit: 100), Wave, foes, foes, 0.0, 0.76));
    }

    [Fact]
    public void Each_target_counts_with_its_own_level()
    {
        // C 100, B 0: level 100 is 300 / 400 = 0.75, level 300 is 300 / 600 = 0.50.
        Combatant[] foes = [Wizard("a", level: 100), Wizard("b", level: 300)];
        Assert.Equal([(200, true, false), (100, false, false)], Cast(Wizard("me", crit: 100), Wave, foes, foes, 0.0, 0.6));
    }

    [Fact]
    public void A_target_met_again_in_a_further_part_keeps_its_result()
    {
        // 100 to a, then 100 to everybody: one roll (0.1), a keeps its critical, b takes it from the same roll.
        var spell = Bolt with { Also = [new SpellPart(TargetMode.AllEnemies, [new DamageEffect(100)])] };
        Combatant[] foes = [Wizard("a"), Wizard("b")];
        Assert.Equal([(400, true, false), (200, true, false)], Cast(Wizard("me", crit: 100), spell, foes, [foes[0]], 0.0, 0.1));
    }

    [Fact]
    public void A_hit_on_the_caster_meets_the_casters_own_block_and_level()
    {
        // The caster has B 100: on itself 0.60 and block 0.25 and x1.25; its enemy has none: 0.75 and x2. The hit on itself comes first and takes the roll.
        var spell = Bolt with { SelfHits = [new DamageEffect(100)] };
        var foe = Wizard("a");
        Assert.Equal([(125, true, false), (200, true, false)], Cast(Wizard("me", crit: 100, block: 100), spell, [foe], [foe], 0.0, 0.59, 0.25));
        foe = Wizard("a");
        Assert.Equal([(100, false, false), (200, true, false)], Cast(Wizard("me", crit: 100, block: 100), spell, [foe], [foe], 0.0, 0.61));
    }

    [Fact]
    public void A_hit_that_goes_back_is_a_hit_on_the_caster_and_meets_the_same_roll()
    {
        // Two hits that may go back (20%). The aimed one first: the roll 0.1, critical. Hit 1 (0.9) lands: 200. Hit 2 (0.1) goes back: the caster takes the
        // critical of the same roll (0.1 is under its 0.60) and rolls its own block: 0.24 blocks it, 100.
        var hit = new DamageEffect(100) { Backfires = 0.2 };
        var foe = Wizard("a");
        Assert.Equal([(200, true, false), (100, false, true)], Cast(Wizard("me", crit: 100, block: 100), Bolt with { Effects = [hit, hit] }, [foe], [foe], 0.0, 0.1, 0.9, 0.1, 0.24));
        foe = Wizard("a");      // control: nothing goes back, nobody else is asked
        Assert.Equal([(400, true, false)], Cast(Wizard("me", crit: 100, block: 100), Bolt with { Effects = [hit, hit] }, [foe], [foe], 0.0, 0.1, 0.9, 0.9));
    }

    [Fact]
    public void A_cast_on_one_target_rolls_as_before()
    {
        // Control for N-q46: one target, so the one roll is the roll it always had, then its block.
        var foe = Wizard("a", block: 100);
        Assert.Equal([(125, true, false)], Cast(Wizard("me", crit: 100), Bolt, [foe], [foe], 0.0, 0.59, 0.25));
        foe = Wizard("a", block: 100);
        Assert.Equal([(100, false, false)], Cast(Wizard("me", crit: 100), Bolt, [foe], [foe], 0.0, 0.60));
    }

    // ---- ratings and plain chances side by side ----

    [Fact]
    public void A_plain_chance_is_added_to_what_the_ratings_give()
    {
        // 0.60 + 0.10 = 0.70 critical, 0.25 + 0.10 = 0.35 block.
        Combatant Foe(double plain = 0.10) => Wizard("a", block: 100, blockChance: plain);
        (int, bool, bool) One(Combatant me, Combatant foe, params double[] rolls) => Assert.Single(Cast(me, Bolt, [foe], [foe], rolls));
        Assert.Equal((125, true, false), One(Wizard("me", crit: 100, critChance: 0.10), Foe(), 0.0, 0.69, 0.35));
        Assert.Equal((100, false, true), One(Wizard("me", crit: 100, critChance: 0.10), Foe(), 0.0, 0.69, 0.34));
        Assert.Equal((100, false, false), One(Wizard("me", crit: 100, critChance: 0.10), Foe(), 0.0, 0.70));
        Assert.Equal((100, false, false), One(Wizard("me", crit: 100), Foe(), 0.0, 0.69));              // control: without the plain chances
        Assert.Equal((125, true, false), One(Wizard("me", crit: 100), Foe(plain: 0.0), 0.0, 0.59, 0.34));
    }

    [Fact]
    public void The_size_of_a_critical_goes_by_the_ratings_alone()
    {
        // No critical rating, a plain chance of 0.50: x2 against nobody's block rating, x1 against any (2 - 3b / 3b), and then the block is sure too.
        var foe = Wizard("a");
        Assert.Equal([(200, true, false)], Cast(Wizard("me", critChance: 0.5), Bolt, [foe], [foe], 0.0, 0.49));
        foe = Wizard("a", block: 1);
        Assert.Equal([(100, false, true)], Cast(Wizard("me", critChance: 0.5), Bolt, [foe], [foe], 0.0, 0.49, 0.99));
        Assert.Equal(1.0, CriticalCurve.Factor(0, 1));
    }

    [Fact]
    public void NoRating_RollsNothing()
    {
        // Nobody has a critical: the accuracy roll is the only one, whatever the targets could block.
        Combatant[] foes = [Wizard("a", block: 100, blockChance: 0.5), Wizard("b")];
        Assert.Equal([(100, false, false), (100, false, false)], Cast(Wizard("me", block: 100), Wave, foes, foes, 0.0));
        // Over time alone is no hit: no roll either, with any rating.
        var burn = new Spell("burn", "Burn", Fire, 0, 1.0, TargetMode.SingleEnemy, [new DotEffect(30, 3)]);
        foes = [Wizard("a")];
        Assert.Equal([(0, false, false)], Cast(Wizard("me", crit: 100), burn, foes, foes, 0.0));
    }

    // ---- where the ratings come from ----

    private static Dictionary<string, double> By(string school, double rating) => new() { [school] = rating };

    [Fact]
    public void Ratings_of_the_base_and_of_every_piece_add_up_for_their_school_and_never_stop_at_1()
    {
        var w = new CharacterBuild("W", Fire)
        {
            BaseMaxHealth = 1000, BaseCritRating = 7, BaseBlockRating = 3,
            Gear = [new Gear("a", "a") { CritRating = 55, CritRatingBySchool = By(Fire, 24) }, new Gear("b", "b") { BlockRating = 8, CritRatingBySchool = By(Fire, 1), BlockRatingBySchool = By(Ice, 20) }],
        }.Build();
        Assert.Equal((87.0, 62.0), (w.CritRatingFor(Fire), w.CritRatingFor(Ice)));
        Assert.Equal((11.0, 31.0), (w.BlockRatingFor(Fire), w.BlockRatingFor(Ice)));
        Assert.Equal((0.0, 0.0), (w.CritChanceFor(Fire), w.BlockChanceFor(Ice)));      // control: no plain chance comes out of a rating
        var under = new CharacterBuild("W", Fire) { BaseMaxHealth = 1000, Gear = [new Gear("a", "a") { CritRating = -5, BlockRating = -5, CritRatingBySchool = By(Ice, -5), BlockRatingBySchool = By(Ice, -5) }] }.Build();
        Assert.Equal((0.0, 0.0, 0.0, 0.0), (under.CritRating, under.BlockRating, under.CritRatingFor(Ice), under.BlockRatingFor(Ice)));
    }

    [Fact]
    public void A_polymorphed_wizard_has_no_ratings_of_its_own()
    {
        var me = new Combatant("me", Fire, 1000) { CritRating = 55, BlockRating = 8, CritRatingBySchool = By(Fire, 5) };
        Assert.Equal((60.0, 8.0), (me.CritRatingFor(Fire), me.BlockRatingFor(Fire)));
        var rock = new ShapeKind("shape.rock", "Rock", Ice, 3000, [Bolt]);
        var be = new Spell("be", "be", Fire, 0, 1.0, TargetMode.Self, [new ShapeEffect(rock, 2)]);
        new TurnResolver(ScriptedRandom.AlwaysHit).Cast(new DuelState([me], [Wizard("a")]), me, be, me);
        Assert.NotNull(me.Shape);
        Assert.Equal((0.0, 0.0), (me.CritRatingFor(Fire), me.BlockRatingFor(Fire)));
    }
}
