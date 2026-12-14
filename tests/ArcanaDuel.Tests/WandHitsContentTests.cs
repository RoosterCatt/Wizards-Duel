using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// U22 (user order; supervisor ruling E5a): every wand gives 4 copies of each of its item cards, 5 from the WAND's own level 30 (was 1). Keyed on <see cref="Gear.Level"/>, applied to
/// <see cref="Gear.Slot"/> == "wand" pieces only, at the ONE place every <see cref="Gear"/> is built (<c>ContentPackMapper.MapGear</c>), so the card file and the pool file's edited/custom
/// wands agree. Every number here is worked by hand from <see cref="Gear.WandHits"/>; the control is reverting that helper to 1 (the whole class goes red).
/// </summary>
public class WandHitsContentTests
{
    private static readonly ContentPack Pack = SampleContent.StarterPack;

    [Fact]
    public void WandHits_is_4_below_level_30_and_5_from_30()
    {
        Assert.Equal(4, Gear.WandHits(0));
        Assert.Equal(4, Gear.WandHits(5));
        Assert.Equal(4, Gear.WandHits(29));
        Assert.Equal(5, Gear.WandHits(30));
        Assert.Equal(5, Gear.WandHits(50));
    }

    [Fact]
    public void A_card_file_wand_gives_4_hits_below_30_and_5_from_30_each_item_card()
    {
        // L5 wand, one item card: 4 copies (was 1).
        Assert.Equal(new[] { ("item.myth.pebble-toss", 4) }, Pack.GearById("gear.scuffed-plain-wand").ItemCards);
        // L25 wand: still 4.
        Assert.Equal(new[] { ("item.fire.toast-poke", 4) }, Pack.GearById("gear.handsome-plain-switch").ItemCards);
        // L30 wand: 5.
        Assert.Equal(new[] { ("item.ice.icicle-poke", 5) }, Pack.GearById("gear.gilded-plain-rod").ItemCards);
        // [E5b] L50 wand with TWO item-card entries: ONLY the strike (the larger stored entry, item.ice.mitten-nip 4->5) scales; the bundled gift
        // card death.shroud-veil keeps its stored 1 (scaling it would be an unordered balance change).
        Assert.Equal(new[] { ("death.shroud-veil", 1), ("item.ice.mitten-nip", 5) }, Pack.GearById("gear.grand-frost-stick").ItemCards);
    }

    [Fact]
    public void Every_wand_scales_its_strike_entry_and_a_non_wand_item_card_is_left_alone()
    {
        Assert.Equal(35, Pack.Gear.Count(g => g.Slot == "wand"));
        foreach (var g in Pack.Gear.Where(g => g.Slot == "wand"))
        {
            var strike = g.ItemCards.MaxBy(c => c.Copies);          // the entry the rule scales (greatest stored copies, ties -> first)
            Assert.Equal(Gear.WandHits(g.Level), strike.Copies);    // the strike matches the rule
            Assert.True(strike.Copies >= 4, $"{g.Id} strike gives only {strike.Copies}");     // and is at least 4 (so reverting WandHits to 1 turns this red, not a tautology)
        }
        // CONTROL (slot guard): an amulet of the same level as a 4-hit wand keeps its own single copy — the rule touches wands only.
        Assert.Equal(5, Pack.GearById("gear.scuffed-plain-charm").Level);
        Assert.Equal(new[] { ("item.fire.scorch-lance", 1) }, Pack.GearById("gear.scuffed-plain-charm").ItemCards);
    }

    [Fact]
    public void A_multi_entry_wand_scales_only_its_largest_copies_entry_and_leaves_the_gift_alone()
    {
        // [E5b] the 7 grand school wands bundle a GIFT card (stored 1) beside the strike (stored 4). Only the strike scales to WandHits(50)=5.
        var g = Pack.GearById("gear.grand-frost-stick");
        Assert.Equal(1, g.ItemCards.Single(c => c.SpellId == "death.shroud-veil").Copies);        // gift: left at its stored 1 (the pre-revision scale-all rule would make this 5 -> red)
        Assert.Equal(5, g.ItemCards.Single(c => c.SpellId == "item.ice.mitten-nip").Copies);      // strike: scaled
        // every grand school wand is the same shape: exactly one entry at its stored 1 and one scaled to 5.
        foreach (var id in new[] { "gear.grand-frost-stick", "gear.grand-scale-stick", "gear.grand-cinder-stick", "gear.grand-gust-stick",
                                   "gear.grand-fable-stick", "gear.grand-bramble-stick", "gear.grand-gloom-stick" })
        {
            var w = Pack.GearById(id);
            Assert.Equal(2, w.ItemCards.Count);
            Assert.Equal(1, w.ItemCards.Count(c => c.Copies == 1));     // the gift stayed 1
            Assert.Equal(1, w.ItemCards.Count(c => c.Copies == 5));     // the strike scaled to 5
        }
    }
}
