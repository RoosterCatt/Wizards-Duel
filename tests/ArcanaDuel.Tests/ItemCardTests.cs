using System.Text.Json;
using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// C7 item cards (user ruling 2026-12-08: "an item card may have different numbers from the regular card and the treasure card of the same spell; keep each as read"; item cards
/// can not be enchanted; only gear grants them). A card of gear that has the numbers of ours keeps pointing at ours; one with other numbers is an ITEM-ONLY spell
/// (<see cref="Spell.ItemOnly"/>) of its own, drawn with the picture of ours (<see cref="Spell.LooksLike"/>, no version). tools/make-gear.py writes them; every expected number below
/// is worked by hand from the card TEXT of the gear data (never read back from the generated file).
/// </summary>
public class ItemCardTests
{
    /// <summary>The item-only spells of the pack: 45 cards whose numbers differ from our card of the same spell + 33 wand cards that our pack has no card for
    /// + 39 wand hits that fill the damage ladder (E5d, <see cref="WandHitLadderTests.FillIds"/>).</summary>
    internal const int LowItemSpells = 117;            // levels 5 to 50: 78 of C7 and the 39 wand hits of E5d
    internal const int ItemOnlySpells = LowItemSpells + 399;      // and those of levels 55 to 180 (HighItemCardTests)

    private static readonly ContentPack Pack = SampleContent.StarterPack;
    private static Spell[] Items => Pack.Spells.Where(s => s.ItemOnly).Take(LowItemSpells).ToArray();       // those of levels 5 to 50, the first; HighItemCardTests has the others

    private static string P(double x) => x.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);

    private static string Show(SpellEffect e) => e switch
    {
        DamageEffect d => d.IsRange ? $"dmg {d.Min}-{d.Max}" : $"dmg {d.Min}",
        DotEffect d => $"dot {d.Total}/{d.Ticks}",
        HealEffect h => $"heal {h.Amount}",
        AbsorbEffect a => $"absorb {a.Amount}",
        ShieldEffect s => $"shield {P(s.Percent)}",
        BladeEffect b => $"blade {P(b.Percent)}",
        TrapEffect t => $"trap {P(t.Percent)}",
        WeaknessEffect w => $"weakness {P(w.Percent)}",
        CharmEffect c => $"charm {P(c.Percent)}",
        GlobalEffect g => "global " + string.Join(",", g.Modifiers.Select(m => $"{m.Stat}:{P(m.Percent)}")),
        _ => e.GetType().Name,
    };

    /// <summary>Pips, accuracy in percent, and every number the effects carry, in reading order.</summary>
    private static string Say(Spell s) => $"{s.PipCost}p {Math.Round(s.Accuracy * 100)}% " + string.Join(" ", s.Effects.Concat(s.CasterEffects).Select(Show));

    // ---------------------------------------------------------------- the pack ----------------------------------------------------------------

    [Fact]
    public void The_pack_holds_117_item_only_spells_after_its_1127_other_spells()
    {
        Assert.Equal(ItemOnlySpells, Pack.Spells.Count(s => s.ItemOnly));
        Assert.Equal(1127, Pack.Spells.Count(s => !s.ItemOnly));
        Assert.Equal(1127 + ItemOnlySpells, Pack.Spells.Count);
        Assert.All(Pack.Spells.Skip(1127), s => Assert.True(s.ItemOnly, s.Id));          // appended: every other spell keeps its place
        Assert.All(Items, s => Assert.StartsWith($"item.{s.SchoolId}.", s.Id));
        Assert.Equal(Items.Length, Items.Select(s => s.Id).Distinct().Count());
        // 45 clones of one of our cards (the same name and school, the numbers of the item card) + 33 wand cards and 39 ladder fills (0 pips, a name of their own).
        Assert.Equal(45, Items.Count(s => s.LooksLike is { } l && Pack.Spell(l).Name == s.Name));
        Assert.Equal(33 + 39, Items.Count(s => Pack.Spell(s.LooksLike!).Name != s.Name));
    }

    [Fact]
    public void An_item_only_spell_has_no_level_no_copy_rule_no_version_and_stands_in_no_deck()
    {
        Assert.All(Items, s =>
        {
            Assert.Null(s.Level);
            Assert.Null(s.PvPLevel);
            Assert.Null(s.MaxCopies);
            Assert.Null(s.VersionOf);
            Assert.Null(s.Version);
            Assert.Null(s.Fusion);
            Assert.False(s.HasVersions);
            Assert.True(s.AllowedInPvE, s.Id);
            Assert.Equal(s.LooksLike, s.PictureKey);
            Assert.Equal(s.Id, s.Family);            // it is its own family: it shares no copy limit with the card it looks like
        });
        var ids = Items.Select(s => s.Id).ToHashSet();
        Assert.DoesNotContain(Pack.Decks.SelectMany(d => d.Cards.Concat(d.SideCards)), c => ids.Contains(c.SpellId));
        Assert.DoesNotContain(Pack.Characters.Where(c => c.Build.Deck is not null).SelectMany(c => c.Build.Deck!.Cards.Concat(c.Build.Deck.SideCards)), c => ids.Contains(c.SpellId));
        // Only gear points at one, and every one is pointed at, except the 39 ladder fills (E5d): those are for the custom wands of the pool file.
        var pointed = Pack.Gear.SelectMany(g => g.ItemCards).Select(c => c.SpellId).Where(ids.Contains).ToHashSet();
        Assert.Equal(ids.Except(pointed).Order(), WandHitLadderTests.FillIds.Order());
    }

    [Fact]
    public void Every_item_only_spell_wears_a_picture_of_a_card_that_has_one_of_its_own()
    {
        Assert.All(Items, s =>
        {
            var look = Pack.Spell(s.LooksLike!);
            Assert.False(look.ItemOnly, s.Id);
            Assert.Null(look.LooksLike);
            Assert.Null(look.VersionOf);        // so its picture key is its own id (doodles.txt has one for every such card: DoodleTests)
            Assert.Equal(look.Id, look.PictureKey);
        });
        // CONTROL: an ordinary card draws as itself and a version as its card (as before).
        Assert.Equal("fire.spark", Pack.Spell("fire.spark").PictureKey);
        Assert.Equal("fire.meteor-at-midnight", Pack.Spells.First(s => s.Version == "B" && s.VersionOf == "fire.meteor-at-midnight").PictureKey);
    }

    [Fact]
    public void An_item_card_keeps_its_own_numbers_beside_the_numbers_of_our_card_of_the_same_spell()
    {
        // (item spell, our card, what the item card's text says, what our card says). The item text is quoted from the gear data; ours from the card file, unchanged.
        var cases = new (string Item, string Ours, string ItemSays, string OursSays)[]
        {
            // "Fire Shield: -85% fire ward" beside the -80% of ours (the user's own example): a shield percent.
            ("item.fire.hearthguard", "fire.hearthguard", "0p 100% shield 0.85", "0p 100% shield 0.8"),
            // "Troll: myth, 2 pips, 80%, 200-240 damage" against ours 170-210.
            ("item.myth.rockjaw-brute", "myth.rockjaw-brute", "2p 80% dmg 200-240", "2p 80% dmg 170-210"),
            // "Weakness: balance, 0 pips, 90%, -30% to the next spell of the target": accuracy 90 and 30 percent.
            ("item.balance.muted-resolve", "balance.muted-resolve", "0p 90% weakness 0.3", "0p 100% weakness 0.25"),
            // "Rebirth: life, 7 pips, 90%, heals 730 and a 450 absorb ward on all allies": 7 pips, not 8.
            ("item.life.group-hug", "life.group-hug", "7p 90% heal 730 absorb 450", "8p 90% heal 870 absorb 400"),
            // "Fire Dragon: 495 damage + 395 fire over 3 rounds to all enemies": the 395 does not divide by 3, so the card has a total.
            ("item.fire.caldera-tortoise", "fire.caldera-tortoise", "7p 75% dmg 495 dot 395/3", "7p 75% dmg 540 dot 435/3"),
            // "Ether Shield: -75% life and death wards on self": one number for both wards.
            ("item.myth.fablewall", "myth.fablewall", "0p 100% shield 0.75 shield 0.75", "0p 100% shield 0.7 shield 0.7"),
            // "Doom and Gloom: -75% healing, global": a global's own percent.
            ("item.death.rain-on-your-parade", "death.rain-on-your-parade", "2p 100% global Healing:-0.75", "2p 100% global Healing:-0.5"),
            // "Dryad: heal 225 per pip", "Heck Hound: 135 per pip over 3 rounds", "Ice Armor: absorbs 135 per pip": X cards keep being X cards.
            ("item.life.tip-jar-fairy", "life.tip-jar-fairy", "1p 90% heal 225", "1p 90% heal 200"),
            ("item.fire.very-bad-dog", "fire.very-bad-dog", "1p 75% dot 135/3", "1p 75% dot 130/3"),
            ("item.ice.frozen-overalls", "ice.frozen-overalls", "1p 90% absorb 135", "1p 90% absorb 125"),
            // "Storm Trap: +35% storm trap on the target": LOWER than ours (40): the item card is not simply stronger.
            ("item.storm.snare-gust", "storm.snare-gust", "0p 100% trap 0.35", "0p 100% trap 0.4"),
            // "Precision: +20% accuracy charm" (ours +25%); "Mythblade: +40%" and "Deathblade: +45% ... blade" (ours 35%).
            ("item.balance.steady-hand", "balance.steady-hand", "0p 100% charm 0.2", "0p 100% charm 0.25"),
            ("item.myth.mosaic-edge", "myth.mosaic-edge", "0p 100% blade 0.4", "0p 100% blade 0.35"),
            ("item.death.grave-edge", "death.grave-edge", "0p 100% blade 0.45", "0p 100% blade 0.35"),
            // "Hydra: 265 fire, 265 ice and 265 storm damage" (ours 230 each).
            ("item.balance.three-headed-argument", "balance.three-headed-argument", "6p 85% dmg 265 dmg 265 dmg 265", "6p 85% dmg 230 dmg 230 dmg 230"),
            // "Thermic Golem: 365-525 damage, -70% ice and fire wards on self": the damage differs, the wards (the same 70%) are kept.
            ("item.storm.lodestone-sentinel", "storm.lodestone-sentinel", "4p 70% dmg 365-525 shield 0.7 shield 0.7", "4p 70% dmg 325-485 shield 0.7 shield 0.7"),
        };
        foreach (var (item, ours, itemSays, oursSays) in cases)
        {
            var i = Pack.Spell(item);
            var o = Pack.Spell(ours);
            Assert.True(i.ItemOnly && !o.ItemOnly, item);
            Assert.Equal(itemSays, Say(i));
            Assert.Equal(oursSays, Say(o));                    // ours are unchanged
            Assert.Equal((o.Name, o.SchoolId, o.Mode, ours), (i.Name, i.SchoolId, i.Mode, i.LooksLike));       // the same spell: the name, school and target are ours, the picture is ours
        }
    }

    [Fact]
    public void A_card_of_gear_that_has_our_numbers_keeps_pointing_at_our_card()
    {
        // "Death Shield: -80% to next death" is ours exactly (a shield 80%); so is "Life Shield: -80% to next life". A piece that carries it points at the pack spell.
        // [U22, E5b] this is a wand (L50): only the STRIKE (the larger stored entry, item.ice.mitten-nip 4->5) scales; the gift death.shroud-veil keeps its stored 1. Ids unchanged.
        Assert.Equal(new[] { ("death.shroud-veil", 1), ("item.ice.mitten-nip", 5) }, Pack.GearById("gear.grand-frost-stick").ItemCards);
        Assert.Equal("shield 0.8", Show(Pack.Spell("death.shroud-veil").Effects[0]));
        // 149 (piece, card) entries on 114 pieces: 120 point at an item-only spell (the bucket of -55% since 0.8.4.4) and 29 at one of ours (counted by tools/make-gear.py from the data).
        var entries = Pack.Gear.SelectMany(g => g.ItemCards).ToArray();
        Assert.Equal(149, entries.Length);
        Assert.Equal(120, entries.Count(c => Pack.Spell(c.SpellId).ItemOnly));
        Assert.Equal(29, entries.Count(c => !Pack.Spell(c.SpellId).ItemOnly));
        // The five old hand-written pieces carry none.
        Assert.All(Pack.Gear.Where(g => g.Level == 0), g => Assert.Empty(g.ItemCards));
    }

    /// <summary>The 33 wand cards the pack has no spell for: (id, school, damage, the card it is drawn as). 0 pips, 100%, one hit of that damage on one enemy.</summary>
    private static readonly (string Id, string School, int Damage, string Looks)[] Wands =
    {
        ("item.myth.pebble-toss", "myth", 50, "myth.dusk-flutter"), ("item.myth.pebble-fling", "myth", 55, "myth.dusk-flutter"), ("item.myth.riddle-poke", "myth", 55, "myth.dusk-flutter"),
        ("item.myth.riddle-prod", "myth", 60, "myth.dusk-flutter"), ("item.myth.fable-jab", "myth", 85, "myth.dusk-flutter"), ("item.myth.fable-whack", "myth", 90, "myth.dusk-flutter"),
        ("item.myth.tall-tale-whack", "myth", 95, "myth.dusk-flutter"), ("item.myth.moral-thump", "myth", 110, "myth.dusk-flutter"),
        ("item.death.dust-tap", "death", 50, "death.gloom-prick"), ("item.death.cobweb-flick", "death", 70, "death.gloom-prick"), ("item.death.gravel-whack", "death", 95, "death.gloom-prick"),
        ("item.death.tombstone-thump", "death", 110, "death.gloom-prick"),
        ("item.fire.match-tap", "fire", 50, "fire.spark"), ("item.fire.candle-tap", "fire", 55, "fire.spark"), ("item.fire.kettle-puff", "fire", 70, "fire.spark"),
        ("item.fire.toast-poke", "fire", 75, "fire.spark"), ("item.fire.griddle-pop", "fire", 80, "fire.spark"), ("item.fire.ember-prod", "fire", 90, "fire.spark"),
        ("item.fire.hearth-prod", "fire", 95, "fire.spark"), ("item.fire.oven-slap", "fire", 110, "fire.spark"),
        ("item.life.twig-tap", "life", 60, "life.thistle-kit"), ("item.life.bramble-prod", "life", 85, "life.thistle-kit"), ("item.life.thorn-whack", "life", 110, "life.thistle-kit"),
        ("item.ice.sleet-tap", "ice", 60, "ice.sleet-mite"), ("item.ice.icicle-poke", "ice", 80, "ice.sleet-mite"), ("item.ice.slush-whack", "ice", 110, "ice.sleet-mite"),
        ("item.ice.mitten-nip", "ice", 110, "ice.sleet-mite"),
        ("item.storm.static-zap", "storm", 70, "storm.static-newt"), ("item.storm.thunderclap-thump", "storm", 110, "storm.static-newt"),
        ("item.balance.abacus-tap", "balance", 80, "balance.abacus-beetle"), ("item.balance.ledger-poke", "balance", 85, "balance.abacus-beetle"),
        ("item.balance.scale-whack", "balance", 90, "balance.abacus-beetle"), ("item.balance.counterweight-thump", "balance", 110, "balance.abacus-beetle"),
    };

    [Fact]
    public void The_33_wand_cards_are_0_pip_single_hit_spells_with_the_damage_the_data_reads()
    {
        Assert.Equal(33, Wands.Length);
        foreach (var (id, school, damage, looks) in Wands)
        {
            var s = Pack.Spell(id);
            Assert.True(s.ItemOnly, id);
            Assert.Equal(($"0p 100% dmg {damage}", school, TargetMode.SingleEnemy, looks), (Say(s), s.SchoolId, s.Mode, s.LooksLike));
        }
        Assert.Equal(Wands.Select(w => w.Id).Concat(WandHitLadderTests.FillIds).Order(), Items.Where(s => Pack.Spell(s.LooksLike!).Name != s.Name).Select(s => s.Id).Order());       // no other item-only spell is a wand card (the 39 ladder fills are, by design)
    }

    // ---------------------------------------------------------------- names ----------------------------------------------------------------

    /// <summary>The real names of the 33 wand cards: none may be a name in the game (player-facing).</summary>
    private static readonly string[] RealWandNames =
    {
        "Flash", "Death Touch", "Flare", "Major Flash", "Major Flare", "Major Strike", "Super Strike", "Super Life Ire", "Super Ice Shard", "Fireball", "Death Chill", "Shock", "Major Fireball",
        "Super Ice Blast", "Super Clash", "Super Fireball", "Minor Crusade", "Minor Wrath", "Minor Heroic Hit", "Heroic Hit", "Fire Scorch", "Crusade", "Major Fire Scorch", "Death Blow",
        "Major Heroic Hit", "Hail", "Burst", "Sear", "Jolt", "Blitz", "Rage", "Bane", "Arctic Sting",
    };

    [Fact]
    public void A_wand_card_has_a_name_of_its_own_that_is_no_real_name_and_a_clone_has_the_name_of_its_card()
    {
        var wandIds = Wands.Select(w => w.Id).ToHashSet();
        var names = Items.Where(s => wandIds.Contains(s.Id)).Select(s => s.Name).ToArray();
        Assert.Equal(33, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        var others = Pack.Spells.Where(s => !wandIds.Contains(s.Id)).Select(s => s.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.All(names, n => Assert.DoesNotContain(n, others));                // no other spell has a wand card's name
        foreach (var real in RealWandNames)
            Assert.All(names, n => Assert.False(n.Equals(real, StringComparison.OrdinalIgnoreCase) || n.Contains(real.Replace(" ", ""), StringComparison.OrdinalIgnoreCase) && real.Length >= 5, $"{n} is {real}"));
        string[] banned = { "wizard101", "wizard 101", "spiral", "ravenwood", "krokotopia", "marleybone", "celestia", "dragonspyre", "grizzleheim", "mooshu", "zafaria", "azteca", "malistaire", "the real" };
        Assert.All(Items, s => Assert.DoesNotContain(banned, b => s.Name.Contains(b, StringComparison.OrdinalIgnoreCase) || s.Id.Contains(b.Replace(' ', '-'), StringComparison.OrdinalIgnoreCase)));
        // The 45 clones share the name of their card (the same spell, other numbers: "-85% Fire Shield beside the -80% trained one"): CONTROL that the names ARE shared.
        Assert.Equal(45, Items.Count(s => !wandIds.Contains(s.Id) && Pack.Spells.Any(o => !o.ItemOnly && o.Name == s.Name)));
    }

    // ---------------------------------------------------------------- schema ----------------------------------------------------------------

    private const string Small = """
        {
          "id": "ic", "name": "Item Pack", "provenance": "original-authored",
          "schools": [ { "id": "fire", "name": "Fire" } ],
          "spells": [
            { "id": "fire.zap", "name": "Zap", "school": "fire", "pipCost": 2, "accuracy": 0.75, "targetMode": "singleEnemy", "effects": [ { "type": "damage", "amount": 42 } ] },
            { "id": "item.fire.zap", "name": "Zap", "school": "fire", "pipCost": 2, "accuracy": 0.75, "itemOnly": true, "looksLike": "fire.zap", "targetMode": "singleEnemy", "effects": [ { "type": "damage", "amount": 50 } ] }
          ]
        }
        """;

    [Fact]
    public void The_two_fields_load_round_trip_and_are_written_only_when_set()
    {
        var pack = ContentPackLoader.Load(Small);
        var zap = pack.Spell("fire.zap");
        var item = pack.Spell("item.fire.zap");
        Assert.Equal((false, null), (zap.ItemOnly, zap.LooksLike));            // absent = a normal card
        Assert.Equal((true, "fire.zap", "fire.zap"), (item.ItemOnly, item.LooksLike, item.PictureKey));
        var json = ContentPackWriter.Serialize(pack);
        using var doc = JsonDocument.Parse(json);
        var spells = doc.RootElement.GetProperty("spells").EnumerateArray().ToDictionary(e => e.GetProperty("id").GetString()!);
        Assert.True(spells["item.fire.zap"].GetProperty("itemOnly").GetBoolean());
        Assert.Equal("fire.zap", spells["item.fire.zap"].GetProperty("looksLike").GetString());
        Assert.False(spells["fire.zap"].TryGetProperty("itemOnly", out _));         // an existing spell serializes as before
        Assert.False(spells["fire.zap"].TryGetProperty("looksLike", out _));
        ContentPackStructuralAssert.AssertEqual(pack, ContentPackLoader.Load(json));
        // CONTROL: the whole starter pack round-trips with them, and its own text (the generated file) has them on exactly the 117.
        var starter = SampleContent.StarterPack;
        ContentPackStructuralAssert.AssertEqual(starter, ContentPackLoader.Load(ContentPackWriter.Serialize(starter)));
        Assert.Equal(ItemOnlySpells - 55, starter.Spells.Count(s => s.ItemOnly && s.LooksLike is not null));        // 55 of levels 55 to 180 have a drawing of their own
    }

    private static ContentValidationException Reject(string json) => Assert.Throws<ContentValidationException>(() => ContentPackLoader.Load(json));

    [Fact]
    public void LooksLike_must_name_an_existing_card_that_has_a_picture_of_its_own()
    {
        Assert.Contains(Reject(Small.Replace("\"looksLike\": \"fire.zap\"", "\"looksLike\": \"fire.nothing\"")).Errors, e => e.Contains("unknown spell 'fire.nothing' in looksLike"));
        Assert.Contains(Reject(Small.Replace("\"looksLike\": \"fire.zap\"", "\"looksLike\": \"item.fire.zap\"")).Errors, e => e.Contains("cannot look like itself"));
        // A card that looks like another is no card to look like (its own picture key is not a picture).
        var chain = Small.Replace("\"effects\": [ { \"type\": \"damage\", \"amount\": 42 } ] },", "\"looksLike\": \"item.fire.zap\", \"effects\": [ { \"type\": \"damage\", \"amount\": 42 } ] },");
        Assert.Contains(Reject(chain).Errors, e => e.Contains("has no drawing of its own"));
        Assert.NotNull(ContentPackLoader.Load(Small));          // CONTROL: the template itself is valid
    }

    // ---------------------------------------------------------------- they cast ----------------------------------------------------------------

    [Fact]
    public void A_0_pip_item_card_casts_at_once_and_deals_its_damage_exactly()
    {
        // The engine needed nothing: a 0-pip single-enemy hit is an ordinary spell (the shadow school has 0-pip hits too). Hand-worked: 50 damage, 100% accuracy,
        // no blades/wards/resist/crit on either side => the target loses exactly 50, the caster pays no pip.
        var resolver = new TurnResolver(ScriptedRandom.AlwaysHit);
        foreach (var (id, expected) in new[] { ("item.fire.match-tap", 50), ("item.balance.counterweight-thump", 110), ("item.myth.tall-tale-whack", 95) })
        {
            var spell = Pack.Spell(id);
            var caster = new Combatant("caster", spell.SchoolId, 1000, startingPips: 0);
            var target = new Combatant("target", "storm", 1000);
            var duel = new DuelState(new[] { caster }, new[] { target });
            var result = resolver.Cast(duel, caster, spell, target);
            Assert.Equal(CastOutcome.Resolved, result.Outcome);
            Assert.Equal(expected, result.DamageDealt);
            Assert.Equal(1000 - expected, target.Health);
            Assert.Equal(0, caster.Pips.Count);                  // 0 pips: nothing was paid (and none were there to pay)
        }
        // CONTROL: our 1-pip card of the same picture needs a pip, so with none it does not cast (the harness can tell).
        var one = Pack.Spell("fire.spark");
        var poor = new Combatant("poor", "fire", 1000, startingPips: 0);
        var foe = new Combatant("foe", "storm", 1000);
        Assert.Equal(CastOutcome.Rejected, resolver.Cast(new DuelState(new[] { poor }, new[] { foe }), poor, one, foe).Outcome);
        Assert.Equal(1000, foe.Health);
    }
}
