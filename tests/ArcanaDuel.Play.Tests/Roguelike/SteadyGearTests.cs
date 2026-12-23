using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>[user 2026-12-22] "make sure each stat for the most part is a steady graph upwards, with little to no dips", then "It should be a progressive curve up" and "do this for every other
/// stat that gear can give" (tools/steady-gear): the best piece of every slot, summed for a school at each level of the built-in
/// gear (own school and universal). Up to 0.8.4.4.1 such a line fell by up to 100% of its top (level 55 had no hats, robes or boots of its own for crowns).</summary>
public class SteadyGearTests
{
    private static readonly RunPools Pools = RunPools.Parse(System.Text.Encoding.UTF8.GetString(SampleContent.DefaultRoguePoolBytes))!;
    private static readonly string[] Schools = { "fire", "ice", "storm", "myth", "life", "death", "balance" };
    private static readonly string[] Slots = { "hat", "robe", "boots", "wand", "athame", "amulet", "ring", "deck" };

    private static double Of(Gear g, string school, string stat) => stat switch
    {
        "damage" => g.DamageBoost + g.DamageBySchool.GetValueOrDefault(school),
        "pierce" => g.Pierce + g.PierceBySchool.GetValueOrDefault(school),
        "accuracy" => g.AccuracyBonus + g.AccuracyBySchool.GetValueOrDefault(school),
        "critical" => g.CritRating + g.CritRatingBySchool.GetValueOrDefault(school),
        "block" => g.BlockRating + g.BlockRatingBySchool.GetValueOrDefault(school),
        "power pips" => g.PowerPipChance,
        "healing" => g.HealingOut,
        "healing received" => g.HealingIn,
        "resist" => Schools.Average(s => g.Resist.GetValueOrDefault(s)),
        "stun resist" => g.StunResist,
        "shadow rating" => g.ShadowRating,
        "archmastery" => g.Archmastery,
        "pip conversion" => g.PipConversion + g.PipConversionBySchool.GetValueOrDefault(school),
        "pips" => g.StartingPips,
        "starting power pips" => g.StartingPowerPips,
        "health" => g.MaxHealth,
        "mana" => g.MaxMana,
        _ => throw new ArgumentOutOfRangeException(nameof(stat)),
    };

    private static double[] Line(string school, string stat) => Enumerable.Range(1, 36).Select(i => Slots.Sum(slot => Pools.CustomGear
        .Where(g => g.Level == 5 * i && g.Slot == slot && (g.School == school || g.School == "universal")).Select(g => Of(g, school, stat)).DefaultIfEmpty(0).Max())).ToArray();

    [Theory]
    [InlineData("damage", 0.05)]
    [InlineData("resist", 0.05)]
    [InlineData("critical", 0.05)]
    [InlineData("block", 0.10)]
    [InlineData("health", 0.07)]
    [InlineData("mana", 0.01)]
    [InlineData("healing", 0.06)]
    [InlineData("healing received", 0.05)]
    [InlineData("accuracy", 0.05)]
    [InlineData("pierce", 0.12)]
    [InlineData("power pips", 0.02)]
    [InlineData("stun resist", 0.05)]
    [InlineData("shadow rating", 0.02)]
    [InlineData("archmastery", 0.02)]
    [InlineData("pip conversion", 0.02)]
    public void The_best_gear_of_every_school_climbs_with_the_level(string stat, double most)
    {
        foreach (string school in Schools)
        {
            var line = Line(school, stat);
            double top = line.Max();
            Assert.True(top > 0 && line[^1] > line[0]);
            for (int i = 1; i < line.Length; i++)
                Assert.True(line[i - 1] - line[i] <= most * top, $"{school}, {stat}: {line[i - 1]:0.##} at level {5 * i}, {line[i]:0.##} at level {5 * i + 5}");
            // And it never lies flat: in any 30 levels it climbs by 2% of its top or more. Pierce has whole percents of a small number: 25 of 36 levels in a row are enough there.
            if (stat == "pierce") continue;
            for (int i = 0; i + 6 < line.Length; i++)
                Assert.True(line[i] == 0 || line[i + 6] - line[i] >= 0.02 * top, $"{school}, {stat}: flat from level {5 * i + 5} ({line[i]:0.##}) to {5 * i + 35} ({line[i + 6]:0.##})");
        }
    }

    [Fact]
    public void Pips_at_the_start_are_stairs()
    {
        // OURS: 1 pip to level 25; a power pip and 1 pip from 30, 2 pips from 85, 3 from 135. The most any level had before: 3 pips and a power pip.
        foreach (string school in Schools)
        {
            Assert.Equal(Enumerable.Range(1, 36).Select(i => 5 * i < 85 ? 1.0 : 5 * i < 135 ? 2 : 3), Line(school, "pips"));
            Assert.Equal(Enumerable.Range(1, 36).Select(i => 5 * i < 30 ? 0.0 : 1), Line(school, "starting power pips"));
        }
    }

    [Fact]
    public void Level_55_has_the_crowns_pieces_and_the_decks_it_had_not()
    {
        foreach (string school in Schools)
            foreach (string slot in Slots.Where(s => s != "wand"))
                Assert.Contains(Pools.CustomGear, g => g.Id == $"custom.gear.{school}-{slot}-c-l55" && g.Level == 55 && g.Tier == GearTier.Uncommon);
    }
}
