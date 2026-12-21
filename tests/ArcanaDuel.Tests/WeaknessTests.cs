using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>0.8.4.4: a resist below 0 is a weakness (mechanics.md section 2): the hit grows by it, after the wards, and pierce does nothing to it.</summary>
public class WeaknessTests
{
    private static Combatant Foe(double storm, int health = 2000) => new("foe", "fire", health, resist: new Dictionary<string, double> { ["storm"] = storm });

    private static Spell Bolt(params SpellEffect[] effects) =>
        new("bolt", "Bolt", "storm", 0, 1.0, TargetMode.SingleEnemy, effects.Length == 0 ? [new DamageEffect(100)] : effects);

    /// <summary>100 storm damage on this one: what it loses. One roll, the accuracy.</summary>
    private static int Hit(Combatant foe, double pierce = 0.0)
    {
        var me = new Combatant("me", "storm", 1000, pierce: pierce);
        var dice = new ScriptedRandom(0.0);
        int before = foe.Health;
        new TurnResolver(dice).CastAt(new DuelState([me], [foe]), me, Bolt(), [foe]);
        Assert.Equal(0, dice.Remaining);
        return before - foe.Health;
    }

    [Theory]
    [InlineData(-0.45, 0.0, 145)]
    [InlineData(-0.45, 0.3, 145)]       // pierce does nothing to a weakness
    [InlineData(-1.0, 0.0, 200)]
    [InlineData(0.0, 0.0, 100)]         // control
    [InlineData(0.0, 0.3, 100)]         // ... and pierce makes none
    [InlineData(0.2, 0.0, 80)]
    [InlineData(0.2, 0.1, 90)]
    [InlineData(0.2, 0.3, 100)]         // a resist that is pierced stops at 0
    public void A_resist_below_zero_means_more_damage(double resist, double pierce, int lost) => Assert.Equal(lost, Hit(Foe(resist), pierce));

    private static void Shield(Combatant foe) =>
        new TurnResolver(new ScriptedRandom(0.0)).CastAt(new DuelState([foe], [new("other", "ice", 1)]), foe, new Spell("shield", "Shield", "ice", 0, 1.0, TargetMode.Self, [new ShieldEffect(0.5, ["storm"])]), [foe]);

    [Fact]
    public void It_comes_after_the_wards()
    {
        // 100 x 0.5 = 50, x 1.45 = 72.5.
        var foe = Foe(-0.45);
        Shield(foe);
        Assert.Equal(73, Hit(foe));
        foe = Foe(0.0);
        Shield(foe);
        Assert.Equal(50, Hit(foe));     // control
    }

    [Fact]
    public void Another_school_does_no_more()
    {
        var foe = new Combatant("foe", "fire", 2000, resist: new Dictionary<string, double> { ["ice"] = -0.45 });
        Assert.Equal(100, Hit(foe));
        Assert.Equal([("ice", 0.45)], foe.Weaknesses);
        Assert.Empty(Foe(0.2).Weaknesses);
    }

    [Theory]
    [InlineData(-0.45, 290)]
    [InlineData(0.0, 200)]
    public void A_tick_over_time_meets_it_too(double resist, int lost)
    {
        // 100 in each of two rounds.
        var foe = Foe(resist);
        var me = W3Kit.Wizard(W3Kit.Piles([Bolt(new DotEffect(100, 2))], [W3Kit.Skill("side")]), "me");
        W3Kit.Run(me, new W3Kit.Play(W3Kit.Cast("bolt", foe)), foe, new W3Kit.Old(), 3, DuelFormat.PvE, 0.0);
        Assert.Equal(lost, 2000 - foe.Health);
    }

    [Fact]
    public void Gear_can_take_a_resist_below_zero_and_no_further_than_one()
    {
        Gear Takes(double v) => new("g", "g") { Resist = new Dictionary<string, double> { ["storm"] = v } };
        var bare = new EffectiveStats(100, 0, 0, 0, 0, 0, 0, 0, new Dictionary<string, double> { ["storm"] = 0.1 });
        Assert.Equal(-0.2, StatAggregator.Aggregate(bare, 1, 0, [Takes(-0.3)]).Resist["storm"], 10);
        Assert.Equal(-1.0, StatAggregator.Aggregate(bare, 1, 0, [Takes(-0.9), Takes(-0.9)]).Resist["storm"]);
        Assert.Equal(1.0, StatAggregator.Aggregate(bare, 1, 0, [Takes(0.9), Takes(0.9)]).Resist["storm"]);
        // The chances still stop at 0.
        Assert.Equal(0.0, StatAggregator.Aggregate(bare, 1, 0, [new Gear("g", "g") { CritChance = -0.5 }]).CritChance);
    }

    /// <summary>The first arc's weaknesses, from the gear video: the numbers of tools\make-arc1-roster.py.</summary>
    [Fact]
    public void The_first_arc_has_the_weaknesses_of_its_script()
    {
        var weak = SampleContent.StarterPack.Characters.Where(c => c.Roguelike is not { Arc: >= 2 })    // arcs 2 to 5 (0.8.4.4): HighRosterTests, from the research
            .SelectMany(c => c.Build.BaseResist.Where(r => r.Value < 0).Select(r => $"{c.Id} {r.Key} {-r.Value}")).Order(StringComparer.Ordinal);
        Assert.Equal(new[]
        {
            "rogue.candlewick-scout ice 0.1", "rogue.dr-von-sparkenstein myth 0.5", "rogue.flaming-courier ice 0.4", "rogue.gravel-sphinx-intern fire 0.2",
            "rogue.honking-bugle storm 0.1", "rogue.lord-deadly-berry life 0.2", "rogue.rented-spook life 0.4", "rogue.sleepy-pickpocket death 0.3",
            "rogue.sleepy-pickpocket life 0.3", "rogue.sleepy-pickpocket myth 0.3", "rogue.thundercloud-doorman myth 0.2", "rogue.tin-foil-knight fire 0.4",
        }, weak);
        var sphinx = SampleContent.StarterPack.CharacterById("rogue.gravel-sphinx-intern").Build.Build();
        Assert.Equal((-0.2, 0.2), (sphinx.ResistFor("fire"), sphinx.ResistFor("ice")));
    }

    [Fact]
    public void The_computer_wizards_count_with_it_and_play_on()
    {
        // Two enemies of the same health, the second weak to storm: 100 x 1.45 would knock it out. Control: without the weakness the first one is hit.
        bool PicksTheWeakOne(double resist, int health = 140)
        {
            var me = new Combatant("me", "storm", 1000);
            Combatant a = Foe(0.0, health), b = Foe(resist, health);
            return new DuelistAiController([Bolt()]).SelectAction(new DuelState([me], [a, b]), me).Target == b;
        }
        Assert.True(PicksTheWeakOne(-0.45));
        Assert.False(PicksTheWeakOne(0.0));

        // Whole fights at the ends of the range, on both sides and with every thinking wizard: each ends with a winner or the limit, and nobody's health is nonsense.
        foreach (double resist in new[] { -1.0, -0.45, 1.0 })
            foreach (bool plans in new[] { false, true })
            {
                var everything = new[] { "fire", "ice", "storm", "myth", "life", "death", "balance" }.ToDictionary(s => s, _ => resist);
                Combatant Side(string name) => new(name, "storm", 900, 1, 0, resist: everything) { IsCharacter = true };
                var deck = new[] { Bolt(), new Spell("burn", "Burn", "storm", 2, 1.0, new DotEffect(300, 3)), W3Kit.Mend };
                Combatant a = Side("a"), b = Side("b");
                IDuelController Mind() => plans ? new DuelistAiController(deck) : new GreedyAiController(deck);
                new DuelEngine(new SeededRandom(5)).Run(new DuelState([a], [b]), new Dictionary<Combatant, IDuelController> { [a] = Mind(), [b] = Mind() }, 12, DuelFormat.PvE, 0, _ =>
                {
                    Assert.InRange(a.Health, 0, 900);
                    Assert.InRange(b.Health, 0, 900);
                });
                Assert.Equal(resist < 1.0, a.Health < 900 || b.Health < 900);
            }
    }
}
