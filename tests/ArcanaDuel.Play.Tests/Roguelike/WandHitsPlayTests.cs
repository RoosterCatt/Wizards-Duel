using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// U22: the wand-hit rule (<see cref="Gear.WandHits"/>) reaches the pool file's CUSTOM and EDITED wands too. The single normalization sits in <c>ContentPackMapper.MapGear</c>, which BOTH
/// the card file's gear and RunPools' gear reader (<c>GearPoolReader</c>) go through, so a custom wand gets 4/5 copies WITHOUT us writing the pool file — and the real deck a duel is built
/// from (<see cref="DuelSetup.ItemCardsOf"/>) deals that many. Worked by hand; the control is reverting <see cref="Gear.WandHits"/> to 1 (the class goes red).
/// </summary>
public class WandHitsPlayTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    // A pool file (built in the test, no disk) with: a custom L20 wand, a custom L30 wand and a custom amulet (all storing copies 1), plus an EDITED copy of a real card-file wand storing
    // copies 1. Every item card points at a spell the pack has, so the duel's deck reader can resolve it.
    private const string File = """
        {"format":"wizardsduel-roguelike-pools","version":1,
         "spells":{"universal":{},"pools":{}},
         "bazaar":{"universal":{},"pools":{},"prices":{}},
         "gear":{"pools":{},
           "custom":[
             {"id":"custom.test-wand-l20","name":"Test Wand 20","slot":"wand","school":"fire","schoolOnly":true,"level":20,"look":"gear.wand.fire","modifiers":{"itemCards":[{"spell":"item.fire.match-tap","copies":1}]}},
             {"id":"custom.test-wand-l30","name":"Test Wand 30","slot":"wand","school":"fire","schoolOnly":true,"level":30,"look":"gear.wand.fire","modifiers":{"itemCards":[{"spell":"item.fire.match-tap","copies":1}]}},
             {"id":"custom.test-amulet-l50","name":"Test Amulet","slot":"amulet","school":"fire","schoolOnly":true,"level":50,"look":"gear.wand.fire","modifiers":{"itemCards":[{"spell":"item.fire.match-tap","copies":1}]}},
             {"id":"custom.test-wand-multi-l50","name":"Multi Wand","slot":"wand","school":"fire","schoolOnly":true,"level":50,"look":"gear.wand.fire","modifiers":{"itemCards":[{"spell":"item.fire.match-tap","copies":4},{"spell":"fire.spark","copies":1}]}}
           ],
           "edited":[
             {"id":"gear.scuffed-plain-wand","name":"Scuffed Plain Wand","slot":"wand","school":"universal","schoolOnly":false,"level":5,"look":"gear.wand.universal","modifiers":{"itemCards":[{"spell":"item.myth.pebble-toss","copies":1}]}}
           ]}}
        """;

    private static ContentPack Applied() => RunPools.Apply(Pack, RunPools.Parse(File)!);

    [Fact]
    public void A_custom_wand_from_the_pool_file_gets_4_or_5_copies_without_writing_the_file()
    {
        var pack = Applied();
        // The file stored copies 1; the code rule (one chokepoint) overrides it by the wand's own level: L20 -> 4, L30 -> 5.
        Assert.Equal(new[] { ("item.fire.match-tap", 4) }, pack.GearById("custom.test-wand-l20").ItemCards);
        Assert.Equal(new[] { ("item.fire.match-tap", 5) }, pack.GearById("custom.test-wand-l30").ItemCards);
        // An EDITED wand (same id as a card-file piece, so it replaces it) is normalised the same way: L5 -> 4.
        Assert.Equal(new[] { ("item.myth.pebble-toss", 4) }, pack.GearById("gear.scuffed-plain-wand").ItemCards);
        // CONTROL (slot guard): a custom AMULET storing copies 1 keeps its single copy — the rule is wands only.
        Assert.Equal(new[] { ("item.fire.match-tap", 1) }, pack.GearById("custom.test-amulet-l50").ItemCards);
        // [E5b] a MULTI-entry custom wand: only the larger stored entry (the strike, match-tap @4) scales to WandHits(50)=5; the other entry (@1) is left alone.
        Assert.Equal(new[] { ("item.fire.match-tap", 5), ("fire.spark", 1) }, pack.GearById("custom.test-wand-multi-l50").ItemCards);
    }

    [Fact]
    public void The_real_deck_a_duel_is_built_from_deals_the_wand_hits()
    {
        var pack = Applied();
        // DuelSetup.ItemCardsOf is the path MakeWizard uses to put worn-gear cards into the duel's main deck.
        Assert.Equal(4, DuelSetup.ItemCardsOf(pack, new[] { pack.GearById("custom.test-wand-l20") }).Count);
        Assert.Equal(5, DuelSetup.ItemCardsOf(pack, new[] { pack.GearById("custom.test-wand-l30") }).Count);
        // A card-file wand down the same path: L5 scuffed-plain-wand -> 4 copies of its hit (not the stored 1).
        var dealt = DuelSetup.ItemCardsOf(Pack, new[] { Pack.GearById("gear.scuffed-plain-wand") });
        Assert.Equal(4, dealt.Count);
        Assert.All(dealt, s => Assert.Equal("item.myth.pebble-toss", s.Id));
    }
}
