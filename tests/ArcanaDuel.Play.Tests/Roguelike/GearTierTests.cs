using System.Text;
using System.Text.Json.Nodes;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>0.8.4.4, task 4.1: the kinds of gear (common, uncommon, rare, legendary): what they cost, how often each turns up, and where a piece of the pool file has its kind from.</summary>
public class GearTierTests
{
    private static readonly ContentPack Real = RunPools.FromBytes(SampleContent.DefaultRoguePoolBytes)!.Value.RunPack;

    private static Gear G(string id, GearTier tier, bool school = false, int level = 50) =>
        new(id, id) { Slot = "hat", School = school ? "fire" : "universal", SchoolOnly = school, Level = level, Tier = tier };

    private sealed class Rolls(params double[] values) : IRandom
    {
        private readonly Queue<double> _values = new(values);
        public int Left => _values.Count;
        public double NextDouble() => _values.Dequeue();
    }

    /// <summary>The embedded pool file with every "tier" changed by <paramref name="change"/> (null = taken out).</summary>
    private static RunPools PoolWith(Func<string, string?> change)
    {
        var root = JsonNode.Parse(SampleContent.DefaultRoguePoolBytes)!;
        foreach (var piece in root["gear"]!["custom"]!.AsArray().Select(p => p!.AsObject()))
        {
            piece.Remove("tier");
            if (change(piece["id"]!.GetValue<string>()) is { } tier) piece["tier"] = tier;
        }
        return RunPools.Parse(root.ToJsonString())!;
    }

    private static int Count(RunPools pools, GearTier tier) => pools.CustomGear.Count(g => g.Tier == tier);

    // ---- the price ----

    [Theory]
    [InlineData(GearTier.Common, 50, 190)]         // (8 + 150) x 1.2 = 189.6
    [InlineData(GearTier.Uncommon, 50, 246)]       // x 1.3 = 246.48
    [InlineData(GearTier.Rare, 50, 303)]           // x 1.6 = 303.36
    [InlineData(GearTier.Legendary, 50, 379)]      // x 2 = 379.2
    [InlineData(GearTier.Common, 5, 28)]           // 23 x 1.2 = 27.6
    [InlineData(GearTier.Uncommon, 5, 36)]         // 35.88
    [InlineData(GearTier.Common, 180, 658)]        // 548 x 1.2 = 657.6
    [InlineData(GearTier.Uncommon, 180, 855)]      // 854.88
    public void The_kind_sets_the_price_and_the_school_no_longer_does(GearTier tier, int level, int gold)
    {
        Assert.Equal(gold, RunGear.Price(G("g", tier, school: false, level)));
        Assert.Equal(gold, RunGear.Price(G("g", tier, school: true, level)));
    }

    // ---- where the kind comes from ----

    [Fact]
    public void The_pool_has_740_common_and_549_uncommon_pieces_up_to_level_50_and_3271_and_1560_above()
    {
        var pools = RunPools.Parse(Encoding.UTF8.GetString(SampleContent.DefaultRoguePoolBytes))!;
        Assert.Equal((1289 + 4831, 740 + 3271, 549 + 1560), (pools.CustomGear.Count, Count(pools, GearTier.Common), Count(pools, GearTier.Uncommon)));     // +1 common up to 50: the plain deck of row 50 (N-q51); above it 7 and 49 of level 55 (user 2026-12-22)
        Assert.Equal((740, 549), (pools.CustomGear.Count(g => g.Level <= 50 && g.Tier == GearTier.Common), pools.CustomGear.Count(g => g.Level <= 50 && g.Tier == GearTier.Uncommon)));
        Assert.All(SampleContent.StarterPack.Gear, g => Assert.Equal(GearTier.Common, g.Tier));
    }

    [Fact]
    public void A_pool_file_without_tiers_gets_the_same_kinds_and_a_tier_in_the_file_wins()
    {
        var old = PoolWith(_ => null);
        Assert.Equal((4011, 2109), (Count(old, GearTier.Common), Count(old, GearTier.Uncommon)));
        Assert.Equal(GearTier.Uncommon, old.CustomGear.Single(g => g.Id == "custom.gear.fire-hat-c-l50").Tier);
        Assert.Equal(GearTier.Common, old.CustomGear.Single(g => g.Id == "custom.gear.fire-hat-d-l50").Tier);

        var edited = PoolWith(id => id switch { "custom.gear.fire-hat-c-l50" => "common", "custom.gear.fire-hat-d-l50" => "rare", "custom.gear.fire-hat-r-l50" => "legendary", _ => null });
        Assert.Equal(GearTier.Common, edited.CustomGear.Single(g => g.Id == "custom.gear.fire-hat-c-l50").Tier);
        Assert.Equal((4010, 2108, 1, 1), (Count(edited, GearTier.Common), Count(edited, GearTier.Uncommon), Count(edited, GearTier.Rare), Count(edited, GearTier.Legendary)));

        // A word we do not know is as good as none: the piece is kept.
        var odd = PoolWith(_ => "shiny");
        Assert.Equal((4011, 2109), (Count(odd, GearTier.Common), Count(odd, GearTier.Uncommon)));
    }

    // ---- the draw ----

    [Fact]
    public void The_kind_is_rolled_first_then_school_or_universal_then_the_piece()
    {
        Gear cu = G("cu", GearTier.Common), cs = G("cs", GearTier.Common, true), uu = G("uu", GearTier.Uncommon), us = G("us", GearTier.Uncommon, true), us2 = G("us2", GearTier.Uncommon, true);
        var pool = new[] { cu, uu, cs, us, us2 };
        // Without a school chance (the bazaar): kind, piece.
        Assert.Equal(new[] { cs }, RunGear.DrawByTier(pool, 1, 0.70, new Rolls(0.69, 0.5)));
        Assert.Equal(new[] { uu }, RunGear.DrawByTier(pool, 1, 0.70, new Rolls(0.70, 0.0)));                 // 0.70 itself is not common
        // With one (chest, dungeon): kind, school, piece.
        Assert.Equal(new[] { us2 }, RunGear.DrawByTier(pool, 1, 0.55, new Rolls(0.55, 0.39, 0.5), 0.40));
        Assert.Equal(new[] { uu }, RunGear.DrawByTier(pool, 1, 0.55, new Rolls(0.55, 0.40, 0.9), 0.40));     // 0.40 itself is universal
        // A piece is drawn once, and a kind with nothing left gives way to the other.
        Assert.Equal(new[] { cu, cs, uu }, RunGear.DrawByTier(new[] { cu, uu, cs }, 3, 0.70, new Rolls(0.1, 0.0, 0.1, 0.0, 0.1, 0.0)));
        Assert.Equal(new[] { uu, cu, cs }, RunGear.DrawByTier(new[] { cu, uu, cs }, 3, 0.70, new Rolls(0.9, 0.0, 0.9, 0.0, 0.9, 0.0)));
        // Rare and legendary have no chance of their own yet: they come with the uncommon ones.
        Assert.Equal("r", RunGear.DrawByTier(new[] { cu, G("r", GearTier.Rare) }, 1, 0.70, new Rolls(0.9, 0.0)).Single().Id);
        // Every roll is made even when a kind is empty, so the same seed stays in step.
        var rolls = new Rolls(0.9, 0.1, 0.0, 0.5);
        Assert.Equal(new[] { cu }, RunGear.DrawByTier(new[] { cu }, 1, 0.70, rolls, 0.40));
        Assert.Equal(1, rolls.Left);
        Assert.Empty(RunGear.DrawByTier(Array.Empty<Gear>(), 2, 0.70, new Rolls()));
    }

    private const int Seeds = 10_000;

    /// <summary>The share of common pieces among what <paramref name="first"/> gives over 10,000 seeds.</summary>
    private static double CommonShare(Func<Run, string> first)
    {
        var run = Fx.RunOf("fire", 47);
        int common = 0;
        for (int seed = 1; seed <= Seeds; seed++) if (Real.GearById(first(run with { Seed = seed })).Tier == GearTier.Common) common++;
        return common / (double)Seeds;
    }

    [Fact]
    public void Chest_and_bazaar_give_70_percent_common_and_a_dungeon_55()
    {
        var node = Fx.Node(47, EventKind.Bazaar, 12);
        Assert.InRange(CommonShare(r => RunGear.ChestPieces(r, node, Real)[0]), 0.68, 0.72);
        Assert.InRange(CommonShare(r => RunGear.DungeonPieces(r, node, Real)[1][0]), 0.53, 0.57);
        Assert.InRange(CommonShare(r => RunGear.BazaarGear(r, node, Real, 0).Row1[0]), 0.68, 0.72);
        Assert.InRange(CommonShare(r => RunGear.BazaarGear(r, node, Real, 0).Row2[3]), 0.68, 0.72);
        Assert.InRange(CommonShare(r => RunGear.BazaarGear(r, node, Real, 0).Discount[0].Id), 0.68, 0.72);
        Assert.InRange(CommonShare(r => RunBank.GearPieces(r, Real)[0]), 0.68, 0.72);
        // CONTROL: the pool itself has neither share, so the numbers above are the roll and not the pool.
        var pool = RunGear.Pool(Real, "fire", 47);
        Assert.InRange(pool.Count(g => g.Tier == GearTier.Common) / (double)pool.Count, 0.57, 0.67);
    }

    [Fact]
    public void Within_a_kind_school_gear_keeps_its_40_percent_in_a_chest()
    {
        var node = Fx.Node(47, EventKind.Treasure, 12);
        foreach (var tier in new[] { GearTier.Common, GearTier.Uncommon })
        {
            var got = Enumerable.Range(1, Seeds).Select(s => Real.GearById(RunGear.ChestPieces(Fx47 with { Seed = s }, node, Real)[0])).Where(g => g.Tier == tier).ToArray();
            Assert.InRange(got.Count(g => g.SchoolOnly) / (double)got.Length, 0.37, 0.43);
        }
    }

    private static readonly Run Fx47 = Fx.RunOf("fire", 47);

    [Fact]
    public void Without_an_uncommon_piece_everything_is_common_and_nothing_is_empty()
    {
        var node = Fx.Node(47, EventKind.Bazaar, 12);
        var bare = SampleContent.StarterPack;                  // the card file has only common pieces
        for (int seed = 1; seed <= 50; seed++)
        {
            var run = Fx47 with { Seed = seed };
            Assert.Equal(RunEvents.ChestGearChoices, RunGear.ChestPieces(run, node, bare).Distinct().Count());
            Assert.All(RunGear.DungeonPieces(run, node, bare), l => Assert.Equal(RunEvents.DungeonGearChoices, l.Distinct().Count()));
            var shelf = RunGear.BazaarGear(run, node, bare, 0);
            Assert.Equal(2 * Bazaar.GearRowSlots, shelf.Row1.Concat(shelf.Row2).Distinct().Count());
        }
    }

    [Fact]
    public void The_shelves_show_no_piece_twice_and_are_the_same_on_two_computers()
    {
        var other = RunPools.FromBytes(SampleContent.DefaultRoguePoolBytes)!.Value.RunPack;       // the other computer builds its own pack from the same bytes
        Assert.NotSame(Real, other);
        for (int seed = 1; seed <= 200; seed++)
        {
            var run = Fx47 with { Seed = seed };
            var node = Fx.Node(47, EventKind.Bazaar, 12);
            var (a, b) = (RunGear.BazaarGear(run, node, Real, 0), RunGear.BazaarGear(run, node, other, 0));
            var ids = a.Row1.Concat(a.Row2).Concat(a.Discount.Select(d => d.Id)).ToArray();
            Assert.Equal(2 * Bazaar.GearRowSlots + Bazaar.GearDiscountSlots, ids.Length);
            Assert.Equal(ids.Length, ids.Distinct().Count());
            Assert.Equal((a.Row1, a.Row2, a.Discount), (b.Row1, b.Row2, b.Discount), (x, y) => x.Row1.SequenceEqual(y.Row1) && x.Row2.SequenceEqual(y.Row2) && x.Discount.SequenceEqual(y.Discount));
            Assert.Equal(RunGear.ChestPieces(run, node, Real), RunGear.ChestPieces(run, node, other));
            Assert.Equal(RunGear.DungeonPieces(run, node, Real).SelectMany(l => l), RunGear.DungeonPieces(run, node, other).SelectMany(l => l));
        }
        Assert.NotEqual(RunGear.BazaarGear(Fx47 with { Seed = 1 }, Fx.Node(47, EventKind.Bazaar, 12), Real, 0).Row1, RunGear.BazaarGear(Fx47 with { Seed = 2 }, Fx.Node(47, EventKind.Bazaar, 12), Real, 0).Row1);      // CONTROL
    }
}
