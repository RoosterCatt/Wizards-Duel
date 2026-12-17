using System.Text;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;
using Xunit.Abstractions;

namespace ArcanaDuel.Play.Tests;

/// <summary>[P4.1] The look of a piece from its id: every real piece (card file and the default pool's custom pieces) gets one, it is deterministic, every part it names is drawn in doodles.txt,
/// and two different pieces of one slot almost never share the whole look. Expected values of the pinned cases were worked out by an independent re-implementation (a Python mirror), not read back from this code.</summary>
public sealed class GearLooksTests(ITestOutputHelper output)
{
    /// <summary>The 8 slots' pieces: the card file's real pieces plus the default pool's custom ones (ids <c>custom.gear.*</c>), each id once.</summary>
    private static IReadOnlyList<Gear> AllPieces()
    {
        var pools = RunPools.Parse(Encoding.UTF8.GetString(SampleContent.DefaultRoguePoolBytes));
        Assert.NotNull(pools);
        var pack = RunPools.Apply(SampleContent.StarterPack, pools!);
        return pack.Gear.Where(g => g.Slot.Length > 0).GroupBy(g => g.Id).Select(g => g.First()).ToArray();
    }

    /// <summary>The entry names of doodles.txt, read the way <c>Doodles.Load</c> does (lines "== name"), from the source file: it is an embedded resource of the App assembly, which this project does not reference.</summary>
    private static HashSet<string> DoodleNames()
    {
        string? dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "src", "ArcanaDuel.App", "Art", "doodles.txt"))) dir = Path.GetDirectoryName(dir);
        Assert.NotNull(dir);
        return File.ReadLines(Path.Combine(dir!, "src", "ArcanaDuel.App", "Art", "doodles.txt"))
            .Select(l => l.Trim()).Where(l => l.StartsWith("== ", StringComparison.Ordinal)).Select(l => l[3..].Trim()).ToHashSet(StringComparer.Ordinal);
    }

    [Fact]
    public void Fnv1a_matches_the_published_test_vectors_over_utf8()
    {
        Assert.Equal(0x811C9DC5u, GearLooks.Fnv1a(""));
        Assert.Equal(0xE40C292Cu, GearLooks.Fnv1a("a"));
        Assert.Equal(0xBF9CF968u, GearLooks.Fnv1a("foobar"));
        Assert.Equal(0x1E9DE8C1u, GearLooks.Fnv1a("é"));          // two UTF-8 bytes (C3 A9), not one UTF-16 unit
        Assert.Equal(0xEC2D6CC2u, GearLooks.Fnv1a("custom.gear.life-robe-c-l10"));
    }

    [Fact]
    public void A_piece_gets_the_same_parts_every_time_and_the_pinned_ones()
    {
        var a = GearLooks.Parts("custom.gear.life-robe-c-l10", "robe", "life");
        Assert.Equal(a, GearLooks.Parts("custom.gear.life-robe-c-l10", "robe", "life"));
        Assert.Equal(new GearLookParts("gearpart.robe.0", "gearpart.trim.2", "gearpart.emblem.life.1", "gearpart.gem.3", "life", "#2f5d8a", "#d98aa0", "#e87fb0"), a);
        // A piece with no gem: the gem colour is the fixed plain one.
        Assert.Equal(new GearLookParts("gearpart.hat.2", "gearpart.trim.1", "gearpart.emblem.ice.1", null, "ice", "#2f5d8a", "#3a3340", GearLooks.NoGemColour),
            GearLooks.Parts("gear.scuffed-frost-cap", "hat", "ice"));
    }

    [Fact]
    public void The_school_is_kept_and_an_unknown_one_is_universal_and_nothing_throws()
    {
        Assert.Equal("fire", GearLooks.Parts("x", "ring", "Fire").School);
        var odd = GearLooks.Parts("x", "ring", "plaid");
        Assert.Equal("universal", odd.School);
        Assert.StartsWith("gearpart.emblem.universal.", odd.Emblem);
        Assert.Equal("universal", GearLooks.Parts("x", "ring", "").School);
        Assert.StartsWith("gearpart.amulet.", GearLooks.Parts("x", "cape", "fire").Base);    // unknown slot: still a look
        Assert.StartsWith("gearpart.ring.", GearLooks.Parts("x", "RING", "fire").Base);
    }

    [Fact]
    public void Every_piece_of_the_card_file_and_the_default_pool_gets_a_look_that_is_drawn()
    {
        var pieces = AllPieces();
        var custom = pieces.Where(g => g.Id.StartsWith("custom.gear.", StringComparison.Ordinal)).ToArray();
        Assert.True(custom.Length > 1000, $"custom pieces: {custom.Length}");
        Assert.True(pieces.Count - custom.Length > 800, $"card file pieces: {pieces.Count - custom.Length}");

        var drawn = DoodleNames();
        var missing = new SortedSet<string>(StringComparer.Ordinal);
        int pieceCount = 0;
        foreach (var g in pieces)
        {
            var p = GearLooks.Parts(g.Id, g.Slot, g.School);
            pieceCount++;
            Assert.StartsWith($"gearpart.{g.Slot}.", p.Base);
            Assert.NotNull(p.Emblem);
            foreach (string? name in new[] { p.Base, p.Trim, p.Emblem, p.Gem })
                if (name is not null && !drawn.Contains(name)) missing.Add(name);
            Assert.Matches("^#[0-9a-f]{6}$", p.BaseColour);
            Assert.Matches("^#[0-9a-f]{6}$", p.TrimColour);
            Assert.Matches("^#[0-9a-f]{6}$", p.GemColour);
        }
        Assert.Empty(missing);
        // The whole vocabulary is drawn, not only what the pieces happen to use (the doodle count is exactly the vocabulary).
        var all = GearLooks.AllPartNames().ToArray();
        Assert.Equal(all.Length, all.Distinct().Count());
        Assert.Equal(8 * GearLooks.BasesPerSlot + GearLooks.Trims + GearLooks.Gems + 8 * GearLooks.EmblemVariants, all.Length);
        Assert.All(all, n => Assert.Contains(n, drawn));
        Assert.Equal(pieces.Count, pieceCount);
    }

    [Fact]
    public void Two_pieces_of_one_slot_almost_never_share_the_whole_look()
    {
        var pieces = AllPieces();
        long total = 0, inClash = 0;
        output.WriteLine($"variants per slot (silhouette x tone x trim x gem x emblem variant, per school): {GearLooks.VariantCount:N0}");
        foreach (string slot in GearLooks.Slots)
        {
            var mine = pieces.Where(g => g.Slot == slot).ToArray();
            var groups = mine.GroupBy(g => GearLooks.Parts(g.Id, g.Slot, g.School)).ToArray();   // record equality: all 8 fields
            long pairs = groups.Sum(grp => (long)grp.Count() * (grp.Count() - 1) / 2);
            long clashPieces = groups.Where(grp => grp.Count() > 1).Sum(grp => (long)grp.Count());
            long allPairs = (long)mine.Length * (mine.Length - 1) / 2;
            output.WriteLine($"{slot,-7} pieces {mine.Length,4}  distinct looks {groups.Length,4}  clashing pairs {pairs}/{allPairs} ({100.0 * pairs / allPairs:F4}%)  pieces in a clash {clashPieces} ({100.0 * clashPieces / mine.Length:F3}%)");
            total += mine.Length;
            inClash += clashPieces;
        }
        output.WriteLine($"TOTAL   pieces {total}  pieces in a clash {inClash} ({100.0 * inClash / total:F3}%)");
        Assert.True(GearLooks.VariantCount > 1000);
        Assert.True(inClash * 100.0 / total < 1.0, $"{inClash} of {total} pieces share their whole look with another");
        // CONTROL: the metric does see a clash: the same id twice is one look, so grouping two copies reports both in a clash.
        var twice = new[] { "a", "a", "b" }.GroupBy(id => GearLooks.Parts(id, "ring", "fire")).Count(grp => grp.Count() > 1);
        Assert.Equal(1, twice);
    }

    [Fact]
    public void Ids_that_differ_only_in_the_last_digits_still_look_different()
    {
        var looks = Enumerable.Range(1, 50).Select(n => GearLooks.Parts("custom.gear.fire-hat-d-l" + n, "hat", "fire")).Distinct().Count();
        Assert.True(looks > 40, $"{looks} distinct looks of 50 near-identical ids");
    }
}
