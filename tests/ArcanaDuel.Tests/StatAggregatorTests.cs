using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// Phase 3 stat aggregation goldens. PINNED order: base -> level -> gear (additive) -> clamp.
/// Every expected number is hand-computed from the base vector below.
/// </summary>
public class StatAggregatorTests
{
    // Base vector used across the goldens.
    private static EffectiveStats Base() => new(
        MaxHealth: 500, StartingPips: 2, StartingPowerPips: 1,
        AccuracyBonus: 0.05, CritChance: 0.10, BlockChance: 0.10, Pierce: 0.05, PowerPipChance: 0.20,
        Resist: new Dictionary<string, double> { ["fire"] = 0.25 });

    private static Gear Piece(string id, int hp = 0, double acc = 0, double crit = 0, double block = 0,
        double pierce = 0, double pp = 0, params (string School, double Value)[] resist) =>
        new(id, id)
        {
            MaxHealth = hp, AccuracyBonus = acc, CritChance = crit, BlockChance = block,
            Pierce = pierce, PowerPipChance = pp,
            Resist = resist.ToDictionary(r => r.School, r => r.Value),
        };

    private static readonly IReadOnlyList<Gear> NoGear = Array.Empty<Gear>();

    [Fact]
    public void Gear_defaults_are_neutral()
    {
        var g = new Gear("g", "G");
        Assert.Equal(0, g.MaxHealth);
        Assert.Equal(0.0, g.AccuracyBonus);
        Assert.Equal(0.0, g.CritChance);
        Assert.Equal(0.0, g.BlockChance);
        Assert.Equal(0.0, g.Pierce);
        Assert.Equal(0.0, g.PowerPipChance);
        Assert.NotNull(g.Resist);
        Assert.Empty(g.Resist);
    }

    [Fact]
    public void Base_only_is_identity()
    {
        var r = StatAggregator.Aggregate(Base(), level: 1, healthPerLevel: 40, NoGear);
        Assert.Equal(500, r.MaxHealth);
        Assert.Equal(2, r.StartingPips);
        Assert.Equal(1, r.StartingPowerPips);
        Assert.Equal(0.05, r.AccuracyBonus);
        Assert.Equal(0.10, r.CritChance);
        Assert.Equal(0.10, r.BlockChance);
        Assert.Equal(0.05, r.Pierce);
        Assert.Equal(0.20, r.PowerPipChance);
        Assert.Single(r.Resist);
        Assert.Equal(0.25, r.Resist["fire"]);
    }

    [Fact]
    public void Level_adds_exactly_level_minus_one_times_health_per_level_and_nothing_else()
    {
        var r = StatAggregator.Aggregate(Base(), level: 5, healthPerLevel: 20, NoGear);
        Assert.Equal(580, r.MaxHealth); // 500 + (5-1)*20
        Assert.Equal(2, r.StartingPips);
        Assert.Equal(1, r.StartingPowerPips);
        Assert.Equal(0.05, r.AccuracyBonus);
        Assert.Equal(0.10, r.CritChance);
        Assert.Equal(0.10, r.BlockChance);
        Assert.Equal(0.05, r.Pierce);
        Assert.Equal(0.20, r.PowerPipChance);
        Assert.Equal(0.25, r.Resist["fire"]);
    }

    [Fact]
    public void One_gear_piece_adds_each_stat()
    {
        var g = Piece("robe", hp: 50, acc: 0.02, crit: 0.15, block: 0.10, pierce: 0.10, pp: 0.05,
            resist: new[] { ("fire", 0.10), ("ice", 0.20) });
        var r = StatAggregator.Aggregate(Base(), level: 1, healthPerLevel: 0, new[] { g });
        Assert.Equal(550, r.MaxHealth);
        Assert.Equal(0.07, r.AccuracyBonus, 10);
        Assert.Equal(0.25, r.CritChance, 10);
        Assert.Equal(0.20, r.BlockChance, 10);
        Assert.Equal(0.15, r.Pierce, 10);
        Assert.Equal(0.25, r.PowerPipChance, 10);
        Assert.Equal(0.35, r.Resist["fire"], 10);  // 0.25 + 0.10
        Assert.Equal(0.20, r.Resist["ice"], 10);   // new school from gear
        Assert.Equal(2, r.StartingPips);           // gear never touches pips
        Assert.Equal(1, r.StartingPowerPips);
    }

    [Fact]
    public void Two_gear_pieces_sum_additively_before_clamp()
    {
        // crit: base 0.10 + 0.60 + 0.60 = 1.30 -> clamps to 1.0. If clamped per-piece first it would
        // be min(0.70,1)+... order-sensitive; instead check a sum that stays in range and one that
        // only lands in range because of a negative second piece (clamp must see the SUM).
        var g1 = Piece("a", hp: 30, crit: 0.60, block: 0.80);
        var g2 = Piece("b", hp: 20, crit: -0.50, block: 0.50);
        var r = StatAggregator.Aggregate(Base(), 1, 0, new[] { g1, g2 });
        Assert.Equal(550, r.MaxHealth);                 // 500+30+20
        Assert.Equal(0.20, r.CritChance, 10);           // 0.10+0.60-0.50, in range (sum-then-clamp)
        Assert.Equal(1.0, r.BlockChance, 10);           // 0.10+0.80+0.50 = 1.40 -> 1.0
    }

    [Fact]
    public void Chances_and_pierce_clamp_above_one_and_below_zero()
    {
        var hi = Piece("hi", crit: 2.0, block: 2.0, pierce: 2.0, pp: 2.0);
        var r1 = StatAggregator.Aggregate(Base(), 1, 0, new[] { hi });
        Assert.Equal(1.0, r1.CritChance);
        Assert.Equal(1.0, r1.BlockChance);
        Assert.Equal(1.0, r1.Pierce);
        Assert.Equal(1.0, r1.PowerPipChance);

        var lo = Piece("lo", crit: -2.0, block: -2.0, pierce: -2.0, pp: -2.0);
        var r2 = StatAggregator.Aggregate(Base(), 1, 0, new[] { lo });
        Assert.Equal(0.0, r2.CritChance);
        Assert.Equal(0.0, r2.BlockChance);
        Assert.Equal(0.0, r2.Pierce);
        Assert.Equal(0.0, r2.PowerPipChance);
    }

    [Fact]
    public void Resist_sums_per_school_then_clamps_each_entry()
    {
        var g1 = Piece("a", resist: new[] { ("fire", 0.50), ("ice", -0.30) });
        var g2 = Piece("b", resist: new[] { ("fire", 0.50), ("ice", 0.10) });
        var r = StatAggregator.Aggregate(Base(), 1, 0, new[] { g1, g2 });
        Assert.Equal(1.0, r.Resist["fire"], 10);        // 0.25+0.50+0.50 = 1.25 -> 1.0
        Assert.Equal(-0.2, r.Resist["ice"], 10);        // -0.30+0.10 = -0.20: a weakness (0.8.4.4; it was 0.0 before)
    }

    [Fact]
    public void MaxHealth_is_floored_at_one()
    {
        var curse = Piece("curse", hp: -100000);
        var r = StatAggregator.Aggregate(Base(), 3, 10, new[] { curse });
        Assert.Equal(1, r.MaxHealth);
    }

    [Fact]
    public void AccuracyBonus_is_not_clamped()
    {
        var g = Piece("lens", acc: 2.5);
        var r = StatAggregator.Aggregate(Base(), 1, 0, new[] { g });
        Assert.Equal(2.55, r.AccuracyBonus, 10);        // survives > 1
        var neg = StatAggregator.Aggregate(Base(), 1, 0, new[] { Piece("fog", acc: -3.0) });
        Assert.Equal(-2.95, neg.AccuracyBonus, 10);     // and < 0
    }

    [Fact]
    public void Aggregate_does_not_mutate_inputs()
    {
        var b = Base();
        var g = Piece("a", resist: new[] { ("fire", 0.5) });
        StatAggregator.Aggregate(b, 1, 0, new[] { g });
        Assert.Equal(0.25, b.Resist["fire"]);
        Assert.Equal(0.5, g.Resist["fire"]);
    }
}
