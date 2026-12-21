using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// E5d (user ruling 2026-12-14, choice A): the hit cards a wand gives follow ONE damage ladder by wand level, and every school has a hit card
/// at every wand level, so a custom wand of the pool file can always be given the hit of its own school and level (39 cards added to fill the
/// gaps). The ladder is the one the 35 card-file wands already used: 5:50, 10:55, 15:60, 20:70, 25:75, 30:80, 35:85, 40:90, 45:95, 50:110.
/// Control: removing any one of the 39 new cards turns <see cref="Every_school_has_a_hit_card_at_every_wand_level"/> red and names the gap.
/// </summary>
public class WandHitLadderTests
{
    private static readonly ContentPack Pack = SampleContent.StarterPack;

    private static readonly Dictionary<int, int> Ladder = new()
    {
        [5] = 50, [10] = 55, [15] = 60, [20] = 70, [25] = 75, [30] = 80, [35] = 85, [40] = 90, [45] = 95, [50] = 110,
    };

    private static readonly string[] Schools = { "fire", "ice", "storm", "myth", "life", "death", "balance" };

    /// <summary>The 39 hit cards added to fill the ladder (tools/make-gear.py LADDER_FILL). No card-file piece carries them.</summary>
    internal static readonly string[] FillIds =
    {
        "item.fire.kindling-tap", "item.fire.stovetop-prod",
        "item.ice.frost-tap", "item.ice.snowflake-flick", "item.ice.hailstone-poke", "item.ice.chill-prod", "item.ice.glacier-jab", "item.ice.snowdrift-whack", "item.ice.iceberg-whack",
        "item.storm.crackle-tap", "item.storm.drizzle-flick", "item.storm.gust-tap", "item.storm.squall-poke", "item.storm.raincloud-prod", "item.storm.lightning-jab",
        "item.storm.thunder-whack", "item.storm.gale-whack",
        "item.myth.rumor-poke", "item.myth.ballad-prod", "item.myth.saga-prod",
        "item.life.seed-tap", "item.life.sprout-flick", "item.life.petal-poke", "item.life.leaf-prod", "item.life.vine-prod", "item.life.root-whack", "item.life.oak-whack",
        "item.death.ash-flick", "item.death.bone-tap", "item.death.crypt-poke", "item.death.shade-prod", "item.death.grave-jab", "item.death.coffin-whack",
        "item.balance.coin-tap", "item.balance.tally-flick", "item.balance.measure-tap", "item.balance.weight-poke", "item.balance.ruler-prod", "item.balance.pendulum-whack",
    };

    /// <summary>A wand hit card: item only, 0 pips, never misses, one enemy, one plain fixed hit.</summary>
    private static bool IsHit(Spell s) =>
        s.ItemOnly && s.PipCost == 0 && s.Accuracy == 1.0 && s.Mode == TargetMode.SingleEnemy
        && s.Effects.Count == 1 && s.Effects[0] is DamageEffect { IsRange: false, DrainPercent: 0 };

    private static int Hit(Spell s) => ((DamageEffect)s.Effects[0]).Amount;

    [Fact]
    public void Every_card_file_wand_hit_follows_the_ladder()
    {
        int seen = 0;
        foreach (var g in Pack.Gear.Where(g => g.Slot == "wand"))
            foreach (var (id, _) in g.ItemCards)
            {
                var s = Pack.Spell(id);
                if (!IsHit(s)) continue;           // the grand wands' gift cards (shields) are no hit
                Assert.True(Hit(s) == Ladder[g.Level], $"{g.Id} (L{g.Level}) gives {id} for {Hit(s)}, the ladder says {Ladder[g.Level]}");
                seen++;
            }
        Assert.Equal(35, seen);                   // one hit on each of the 35 wands
    }

    [Fact]
    public void Every_school_has_a_hit_card_at_every_wand_level()
    {
        var hits = Pack.Spells.Where(IsHit).ToList();
        foreach (var school in Schools)
            foreach (var (level, damage) in Ladder)
                Assert.True(hits.Any(s => s.SchoolId == school && Hit(s) == damage), $"no {school} hit card for {damage} (wand level {level})");
    }

    [Fact]
    public void The_new_hit_cards_are_worked_by_hand()
    {
        // Two of the 39, at the two ends of the ladder: a storm L5 hit of 50 (storm had none below L20) and a balance L45 hit of 95.
        var crackle = Pack.Spell("item.storm.crackle-tap");
        Assert.True(IsHit(crackle));
        Assert.Equal("storm", crackle.SchoolId);
        Assert.Equal(50, Hit(crackle));
        var pendulum = Pack.Spell("item.balance.pendulum-whack");
        Assert.True(IsHit(pendulum));
        Assert.Equal("balance", pendulum.SchoolId);
        Assert.Equal(95, Hit(pendulum));
        // 39 added to the 33 hit cards the wands had (35 wands; balance counterweight-thump and myth moral-thump are each on two): 72 in all.
        Assert.Equal(72 + 88, Pack.Spells.Count(IsHit));             // and the 88 of levels 55 to 180
        Assert.Equal(39, FillIds.Distinct().Count());
        Assert.All(FillIds, id => Assert.True(IsHit(Pack.Spell(id)), id));
        // No card-file piece carries a fill (they are for the custom wands of the pool file).
        Assert.DoesNotContain(Pack.Gear.SelectMany(g => g.ItemCards), c => FillIds.Contains(c.SpellId));
    }
}
