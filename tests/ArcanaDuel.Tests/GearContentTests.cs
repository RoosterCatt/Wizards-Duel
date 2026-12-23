using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// C7 W2: the gear section of the card file. The schema carries every gear stat (all optional), the loader, writer and validator agree with it, and the 871 generated
/// pieces of Arc 1 (tools/make-gear.py) map to the exact Core.Gear numbers of the gear data. Every expected number below is worked by hand from the DATA (a stat line and its
/// divide by 100), never read back from the generated file; the totals in <see cref="Every_stat_line_of_the_data_is_in_the_pack"/> are the data's own sums.
/// </summary>
public class GearContentTests
{
    // ---------------------------------------------------------------- schema ----------------------------------------------------------------

    private const string Good = """
        {
          "id": "gc",
          "name": "Gear Content Pack",
          "provenance": "original-authored",
          "schools": [ { "id": "fire", "name": "Fire" }, { "id": "ice", "name": "Ice" } ],
          "spells": [
            { "id": "fire.zap", "name": "Zap", "school": "fire", "pipCost": 2, "accuracy": 0.75, "targetMode": "singleEnemy", "effects": [ { "type": "damage", "amount": 42 } ] },
            { "id": "fire.surge", "name": "Surge", "school": "fire", "pipCost": 1, "accuracy": 1, "targetMode": "allEnemies", "effects": [ { "type": "damage", "amount": 10 } ] }
          ],
          "gear": [
            { "id": "gear.all", "name": "Everything Wand", "slot": "wand", "school": "fire", "schoolOnly": true, "level": 50, "look": "gear.wand.fire",
              "modifiers": { "maxHealth": 120, "damageBoost": 0.03, "healingOut": 0.09, "healingIn": 0.07, "startingPips": 1, "startingPowerPips": 2, "maxMana": 140,
                "deckSize": 18, "maxCopies": 3, "maxSchoolCopies": 6, "sideboard": 7,
                "itemCards": [ { "spell": "fire.zap", "copies": 4 }, { "spell": "fire.surge", "copies": 1 } ],
                "damageBySchool": { "fire": 0.08 }, "accuracyBySchool": { "ice": 0.02 }, "critBySchool": { "fire": 0.25 }, "blockBySchool": { "ice": 0.2 },
                "pierceBySchool": { "fire": 0.03, "ice": 0.04 }, "resist": { "fire": 0.05 },
                "critRating": 55, "blockRating": 8, "critRatingBySchool": { "fire": 24 }, "blockRatingBySchool": { "ice": 20 },
                "stunResist": 0.25, "archmastery": 12, "shadowRating": 40, "pipConversion": 61, "pipConversionBySchool": { "fire": 62 } } },
            { "id": "gear.bare", "name": "Bare Hat" },
            { "id": "gear.universal", "name": "Anyone's Hat", "slot": "hat", "school": "universal" }
          ]
        }
        """;

    private static string Mutate(string from, string to)
    {
        Assert.Contains(from, Good);
        var mutated = Good.Replace(from, to);
        Assert.NotEqual(Good, mutated);
        return mutated;
    }

    private static ContentValidationException Reject(string json)
    {
        var ex = Assert.Throws<ContentValidationException>(() => ContentPackLoader.Load(json));
        Assert.NotEmpty(ex.Errors);
        return ex;
    }

    [Fact]
    public void Control_the_unmodified_template_is_valid()
    {
        var pack = ContentPackLoader.Load(Good);
        Assert.Equal(3, pack.Gear.Count);
    }

    [Fact]
    public void Every_new_field_maps_to_the_core_gear_field_of_the_same_name()
    {
        var g = ContentPackLoader.Load(Good).GearById("gear.all");
        Assert.Equal("wand", g.Slot);
        Assert.Equal("fire", g.School);
        Assert.True(g.SchoolOnly);
        Assert.Equal(50, g.Level);
        Assert.Equal("gear.wand.fire", g.Look);
        Assert.Equal(120, g.MaxHealth);
        Assert.Equal(0.03, g.DamageBoost);
        Assert.Equal(0.09, g.HealingOut);
        Assert.Equal(0.07, g.HealingIn);
        Assert.Equal(1, g.StartingPips);
        Assert.Equal(2, g.StartingPowerPips);
        Assert.Equal(140, g.MaxMana);
        Assert.Equal(18, g.DeckSize);
        Assert.Equal(3, g.MaxCopies);
        Assert.Equal(6, g.MaxSchoolCopies);
        Assert.Equal(7, g.Sideboard);
        Assert.Equal(new[] { ("fire.zap", 5), ("fire.surge", 1) }, g.ItemCards);     // [U22, E5b] a wand (L50): only the strike (fire.zap, the larger stored entry 4->5) scales; fire.surge keeps its stored 1
        Assert.Equal(new Dictionary<string, double> { ["fire"] = 0.08 }, g.DamageBySchool);
        Assert.Equal(new Dictionary<string, double> { ["ice"] = 0.02 }, g.AccuracyBySchool);
        Assert.Equal(new Dictionary<string, double> { ["fire"] = 0.25 }, g.CritBySchool);
        Assert.Equal(new Dictionary<string, double> { ["ice"] = 0.2 }, g.BlockBySchool);
        Assert.Equal(new Dictionary<string, double> { ["fire"] = 0.03, ["ice"] = 0.04 }, g.PierceBySchool);
        Assert.Equal(new Dictionary<string, double> { ["fire"] = 0.05 }, g.Resist);
        Assert.Equal((55.0, 8.0), (g.CritRating, g.BlockRating));
        Assert.Equal(new Dictionary<string, double> { ["fire"] = 24 }, g.CritRatingBySchool);
        Assert.Equal(new Dictionary<string, double> { ["ice"] = 20 }, g.BlockRatingBySchool);
        Assert.Equal((0.25, 12.0, 40.0, 61.0), (g.StunResist, g.Archmastery, g.ShadowRating, g.PipConversion));
        Assert.Equal(new Dictionary<string, double> { ["fire"] = 62 }, g.PipConversionBySchool);
    }

    [Fact]
    public void A_piece_that_says_nothing_is_neutral_in_every_new_field_so_older_gear_still_loads()
    {
        var pack = ContentPackLoader.Load(Good);
        foreach (var g in new[] { pack.GearById("gear.bare"), pack.GearById("gear.universal") })
        {
            Assert.Equal(0, g.MaxHealth);
            Assert.Equal(0.0, g.DamageBoost);
            Assert.Equal(0.0, g.HealingOut);
            Assert.Equal(0.0, g.HealingIn);
            Assert.Equal(0, g.StartingPips);
            Assert.Equal(0, g.StartingPowerPips);
            Assert.Equal(0, g.MaxMana);
            Assert.Null(g.DeckSize);
            Assert.Null(g.MaxCopies);
            Assert.Null(g.MaxSchoolCopies);
            Assert.Null(g.Sideboard);
            Assert.Empty(g.ItemCards);
            Assert.Empty(g.DamageBySchool);
            Assert.Empty(g.AccuracyBySchool);
            Assert.Empty(g.CritBySchool);
            Assert.Empty(g.BlockBySchool);
            Assert.Empty(g.PierceBySchool);
            Assert.Empty(g.Resist);
            Assert.Equal((0.0, 0.0), (g.CritRating, g.BlockRating));
            Assert.Empty(g.CritRatingBySchool);
            Assert.Empty(g.BlockRatingBySchool);
            Assert.Equal((0.0, 0.0, 0.0, 0.0), (g.StunResist, g.Archmastery, g.ShadowRating, g.PipConversion));
            Assert.Empty(g.PipConversionBySchool);
        }
        var bare = pack.GearById("gear.bare");
        Assert.Equal("", bare.Slot);
        Assert.Equal("", bare.School);
        Assert.False(bare.SchoolOnly);
        Assert.Equal(0, bare.Level);
        Assert.Equal("", bare.Look);
        // The five hand-written pieces of the real pack are the same kind of entry: no new field at all.
        var old = SampleContent.StarterPack.GearById("gear.brinestitch-vest");
        Assert.Equal((80, 4.0), (old.MaxHealth, old.BlockRating));
        Assert.Equal("", old.Slot);
        Assert.Empty(old.ItemCards);
        Assert.Empty(old.DamageBySchool);
    }

    [Fact]
    public void Map_then_write_then_map_gives_the_same_pieces_and_a_neutral_piece_writes_none_of_the_new_fields()
    {
        var first = ContentPackLoader.Load(Good);
        var json = ContentPackWriter.Serialize(first);
        var second = ContentPackLoader.Load(json);
        ContentPackStructuralAssert.AssertEqual(first, second);   // compares every gear field, the new ones too
        var third = ContentPackLoader.Load(ContentPackWriter.Serialize(second));
        ContentPackStructuralAssert.AssertEqual(second, third);

        // CONTROL: the full piece does write them ...
        using var doc = System.Text.Json.JsonDocument.Parse(json);
        var gear = doc.RootElement.GetProperty("gear").EnumerateArray().ToDictionary(e => e.GetProperty("id").GetString()!);
        var full = gear["gear.all"];
        Assert.Equal("wand", full.GetProperty("slot").GetString());
        var fm = full.GetProperty("modifiers");
        foreach (var name in new[] { "damageBoost", "healingOut", "healingIn", "startingPips", "startingPowerPips", "maxMana", "deckSize", "maxCopies", "maxSchoolCopies", "sideboard",
                                     "itemCards", "damageBySchool", "accuracyBySchool", "critBySchool", "blockBySchool", "pierceBySchool",
                                     "critRating", "blockRating", "critRatingBySchool", "blockRatingBySchool",
                                     "stunResist", "archmastery", "shadowRating", "pipConversion", "pipConversionBySchool" })
            Assert.True(fm.TryGetProperty(name, out _), $"the full piece does not write '{name}'");
        // ... and the bare one writes none of them.
        var bare = gear["gear.bare"];
        foreach (var name in new[] { "slot", "school", "schoolOnly", "level", "look" }) Assert.False(bare.TryGetProperty(name, out _), $"the bare piece writes '{name}'");
        var bm = bare.GetProperty("modifiers");
        foreach (var name in new[] { "damageBoost", "healingOut", "healingIn", "startingPips", "startingPowerPips", "maxMana", "deckSize", "maxCopies", "maxSchoolCopies", "sideboard",
                                     "itemCards", "damageBySchool", "accuracyBySchool", "critBySchool", "blockBySchool", "pierceBySchool",
                                     "critRating", "blockRating", "critRatingBySchool", "blockRatingBySchool",
                                     "stunResist", "archmastery", "shadowRating", "pipConversion", "pipConversionBySchool" })
            Assert.False(bm.TryGetProperty(name, out _), $"the bare piece writes '{name}'");
    }

    [Fact]
    public void The_whole_shipped_pack_survives_map_write_map()
    {
        var first = SampleContent.StarterPack;
        var second = ContentPackLoader.Load(ContentPackWriter.Serialize(first));
        ContentPackStructuralAssert.AssertEqual(first, second);
        Assert.Equal(876, second.Gear.Count);
    }

    [Theory]
    [InlineData("\"slot\": \"wand\"", "\"slot\": \"cape\"", "unknown slot 'cape'")]
    [InlineData("\"school\": \"fire\", \"schoolOnly\"", "\"school\": \"plasma\", \"schoolOnly\"", "unknown school 'plasma'")]
    [InlineData("\"look\": \"gear.wand.fire\"", "\"look\": \" \"", "look must not be blank")]
    [InlineData("\"level\": 50", "\"level\": -5", "level must be >= 0")]
    [InlineData("\"damageBySchool\": { \"fire\": 0.08 }", "\"damageBySchool\": { \"unlisted\": 0.08 }", "unknown damageBySchool school 'unlisted'")]
    [InlineData("\"accuracyBySchool\": { \"ice\": 0.02 }", "\"accuracyBySchool\": { \"fire\": 0.02, \"nope\": 0.02 }", "unknown accuracyBySchool school 'nope'")]
    [InlineData("\"critBySchool\": { \"fire\": 0.25 }", "\"critBySchool\": { \"fire\": 1.5 }", "critBySchool 'fire' must be between -1 and 1")]
    [InlineData("\"blockBySchool\": { \"ice\": 0.2 }", "\"blockBySchool\": { \"gone\": 0.2 }", "unknown blockBySchool school 'gone'")]
    [InlineData("\"critRating\": 55", "\"critRating\": -1", "critRating must be a number of at least 0")]
    [InlineData("\"blockRating\": 8", "\"blockRating\": -0.5", "blockRating must be a number of at least 0")]
    [InlineData("\"critRating\": 55", "\"critRating\": 1e999", "critRating must be a number of at least 0")]
    [InlineData("\"critRatingBySchool\": { \"fire\": 24 }", "\"critRatingBySchool\": { \"fire\": -24 }", "critRatingBySchool 'fire' must be a number of at least 0")]
    [InlineData("\"blockRatingBySchool\": { \"ice\": 20 }", "\"blockRatingBySchool\": { \"gone\": 20 }", "unknown blockRatingBySchool school 'gone'")]
    [InlineData("\"level\": 50", "\"level\": 50, \"tier\": \"shiny\"", "unknown tier 'shiny'")]
    [InlineData("\"stunResist\": 0.25", "\"stunResist\": 25", "stunResist must be between -1 and 1")]
    [InlineData("\"archmastery\": 12", "\"archmastery\": -1", "archmastery must be a number of at least 0")]
    [InlineData("\"shadowRating\": 40", "\"shadowRating\": -1", "shadowRating must be a number of at least 0")]
    [InlineData("\"pipConversion\": 61", "\"pipConversion\": -1", "pipConversion must be a number of at least 0")]
    [InlineData("\"pipConversionBySchool\": { \"fire\": 62 }", "\"pipConversionBySchool\": { \"fire\": -62 }", "pipConversionBySchool 'fire' must be a number of at least 0")]
    [InlineData("\"pipConversionBySchool\": { \"fire\": 62 }", "\"pipConversionBySchool\": { \"gone\": 62 }", "unknown pipConversionBySchool school 'gone'")]
    [InlineData("\"pierceBySchool\": { \"fire\": 0.03, \"ice\": 0.04 }", "\"pierceBySchool\": { \"fire\": 0.03, \"ice\": -2 }", "pierceBySchool 'ice' must be between -1 and 1")]
    [InlineData("{ \"spell\": \"fire.zap\", \"copies\": 4 }", "{ \"spell\": \"fire.missing\", \"copies\": 4 }", "unknown spell 'fire.missing'")]
    [InlineData("{ \"spell\": \"fire.zap\", \"copies\": 4 }", "{ \"spell\": \"fire.zap\", \"copies\": 0 }", "copies must be >= 1")]
    [InlineData("{ \"spell\": \"fire.zap\", \"copies\": 4 }", "{ \"copies\": 4 }", "missing required field 'spell'")]
    [InlineData("\"startingPips\": 1", "\"startingPips\": -1", "startingPips must be >= 0")]
    [InlineData("\"maxMana\": 140", "\"maxMana\": -3", "maxMana must be >= 0")]
    [InlineData("\"sideboard\": 7", "\"sideboard\": -1", "sideboard must be >= 0")]
    public void A_bad_new_field_is_rejected_and_the_error_names_the_piece(string from, string to, string error)
    {
        var ex = Reject(Mutate(from, to));
        Assert.Contains(ex.Errors, e => e.Contains("gear 'gear.all'") && e.Contains(error));
    }

    [Fact]
    public void A_misspelled_new_field_is_still_refused_by_the_loader()
    {
        // UnmappedMemberHandling.Disallow keeps working for the new fields (in the piece and in its modifiers).
        Reject(Mutate("\"damageBySchool\":", "\"damageBySchol\":"));
        Reject(Mutate("\"look\": \"gear.wand.fire\"", "\"looks\": \"gear.wand.fire\""));
        // CONTROL: the correct spelling is what the template has, and it loads.
        Assert.Contains("\"damageBySchool\":", Good);
        ContentPackLoader.Load(Good);
    }

    [Fact]
    public void The_universal_school_and_every_slot_word_are_accepted()
    {
        foreach (var slot in new[] { "hat", "robe", "boots", "athame", "ring", "amulet", "deck" })
            Assert.Equal(slot, ContentPackLoader.Load(Mutate("\"slot\": \"wand\"", $"\"slot\": \"{slot}\"")).GearById("gear.all").Slot);
        Assert.Equal("wand", ContentPackLoader.Load(Good).GearById("gear.all").Slot);
        Assert.Equal("universal", ContentPackLoader.Load(Good).GearById("gear.universal").School);
    }

    // ---------------------------------------------------------------- the generated pieces ----------------------------------------------------------------

    private static ContentPack Pack => SampleContent.StarterPack;

    /// <summary>The 871 generated pieces (the five hand-written ones before them say no slot).</summary>
    private static List<Gear> Made => Pack.Gear.Where(g => g.Slot != "").ToList();

    [Fact]
    public void All_871_records_of_the_data_are_in_the_pack_as_pieces_of_Arc_1()
    {
        Assert.Equal(876, Pack.Gear.Count);
        Assert.Equal(871, Made.Count);
        var bySlot = Made.GroupBy(g => g.Slot).ToDictionary(g => g.Key, g => g.Count());
        Assert.Equal(new Dictionary<string, int> { ["ring"] = 200, ["athame"] = 180, ["deck"] = 137, ["hat"] = 80, ["robe"] = 80, ["boots"] = 80, ["amulet"] = 79, ["wand"] = 35 }, bySlot);
        var bySchool = Made.GroupBy(g => g.School).ToDictionary(g => g.Key, g => g.Count());
        Assert.Equal(new Dictionary<string, int>
        {
            ["universal"] = 152, ["fire"] = 106, ["ice"] = 103, ["storm"] = 103, ["death"] = 103, ["myth"] = 102, ["life"] = 102, ["balance"] = 100,
        }, bySchool);
        var byLevel = Made.GroupBy(g => g.Level).OrderBy(g => g.Key).Select(g => (g.Key, g.Count())).ToList();
        Assert.Equal(new[] { (5, 94), (10, 93), (15, 73), (20, 84), (25, 84), (30, 78), (35, 77), (40, 98), (45, 95), (50, 95) }, byLevel);
        // School gear is school-only, universal gear is not (the data's schoolOnly flag).
        Assert.All(Made, g => Assert.Equal(g.School != "universal", g.SchoolOnly));
        // Every piece has a look of its slot and school, and the sixty levels the user asked for are steps of 5.
        Assert.All(Made, g => Assert.Equal($"gear.{g.Slot}.{g.School}", g.Look));
        Assert.All(Made, g => Assert.True(g.Level is >= 5 and <= 50 && g.Level % 5 == 0, g.Id));
        // Ids and names are unique (an id is "gear." + the name as a slug).
        Assert.Equal(Pack.Gear.Count, Pack.Gear.Select(g => g.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(Pack.Gear, g => Assert.StartsWith("gear.", g.Id));
    }

    [Fact]
    public void The_level_5_ice_hat_is_health_38_and_nothing_else()
    {
        // Data: ice hat, level 5, "maxHealth 38". Everything else of the piece is neutral.
        var g = Pack.GearById("gear.scuffed-frost-cap");
        Assert.Equal(("hat", "ice", true, 5, "gear.hat.ice"), (g.Slot, g.School, g.SchoolOnly, g.Level, g.Look));
        Assert.Equal(38, g.MaxHealth);
        Assert.Equal(0, g.MaxMana);
        Assert.Equal(0.0, g.DamageBoost + g.AccuracyBonus + g.CritChance + g.BlockChance + g.Pierce + g.PowerPipChance + g.HealingOut + g.HealingIn);
        Assert.Empty(g.Resist);
        Assert.Empty(g.DamageBySchool);
        Assert.Empty(g.ItemCards);
        Assert.Null(g.DeckSize);
    }

    [Fact]
    public void An_ice_school_wand_maps_every_stat_line_and_item_card_by_hand()
    {
        // Data (level 50 ice wand): armor piercing death +3% and ice +3% (percent true), ice damage +8% (percent true), +1 starting power pip,
        // item cards: a Death Shield x1 at -80% (the same numbers as our card of that spell: death.shroud-veil, so it keeps the pack pointer) and a 110 damage 0-pip card x4 that our pack does not have
        // (an item-only spell of its own: item.ice.mitten-nip, drawn as ice.sleet-mite).
        var g = Pack.GearById("gear.grand-frost-stick");
        Assert.Equal(("wand", "ice", true, 50), (g.Slot, g.School, g.SchoolOnly, g.Level));
        Assert.Equal(1, g.StartingPowerPips);
        Assert.Equal(0, g.StartingPips);
        Assert.Equal(new Dictionary<string, double> { ["ice"] = 0.08 }, g.DamageBySchool);
        Assert.Equal(new Dictionary<string, double> { ["death"] = 0.03, ["ice"] = 0.03 }, g.PierceBySchool);
        Assert.Equal(0.0, g.Pierce + g.DamageBoost);                         // school-tagged, so none of it is all-school
        Assert.Equal(new[] { ("death.shroud-veil", 1), ("item.ice.mitten-nip", 5) }, g.ItemCards);     // [U22, E5b] only the strike (item.ice.mitten-nip, larger stored entry 4->5) scales; the gift death.shroud-veil keeps its stored 1
        var hail = Pack.Spell("item.ice.mitten-nip");
        Assert.Equal((true, "ice.sleet-mite", 0, 1.0, 110), (hail.ItemOnly, hail.LooksLike, hail.PipCost, hail.Accuracy, ((DamageEffect)hail.Effects[0]).Min));
        Assert.All(g.ItemCards, c => Assert.Contains(Pack.Spells, s => s.Id == c.SpellId));
    }

    [Fact]
    public void A_flat_damage_line_is_worked_as_a_percent_and_a_rating_stays_the_number_it_is()
    {
        // DO: balance hat level 45, "damage balance +9" (percent false, a flat number): 9 / 100 = 0.09 of balance damage.
        var hat = Pack.GearById("gear.prized-scale-visor");
        Assert.Equal(80, hat.MaxHealth);
        Assert.Equal(new Dictionary<string, double> { ["balance"] = 0.09 }, hat.DamageBySchool);
        Assert.Equal(0.0, hat.DamageBoost);
        // DN: balance robe level 50, "criticalRating balance 22" and "powerPipChance 9%": 22 balance critical rating, 0.09 power pip.
        var robe = Pack.GearById("gear.grand-scale-duster");
        Assert.Equal(new Dictionary<string, double> { ["balance"] = 22 }, robe.CritRatingBySchool);
        Assert.Equal(0.09, robe.PowerPipChance);
        Assert.Equal(0.0, robe.CritRating);
        // Fire robe level 50: accuracy fire +8% (percent), block rating fire 20, critical rating fire 25.
        var fire = Pack.GearById("gear.grand-cinder-duster");
        Assert.Equal(new Dictionary<string, double> { ["fire"] = 0.08 }, fire.AccuracyBySchool);
        Assert.Equal(new Dictionary<string, double> { ["fire"] = 20 }, fire.BlockRatingBySchool);
        Assert.Equal(new Dictionary<string, double> { ["fire"] = 25 }, fire.CritRatingBySchool);
        // A flat damage line with no school ("all", universal ring level 50, +3): the all-school damage boost 0.03, with 158 health and 10% power pips.
        var ring = Pack.GearById("gear.grand-wayfarer-band");
        Assert.Equal((158, 0.1, 0.03), (ring.MaxHealth, ring.PowerPipChance, ring.DamageBoost));
        Assert.Empty(ring.DamageBySchool);
    }

    [Fact]
    public void An_all_schools_resist_line_is_the_seven_base_schools_and_an_unreadable_one_is_left_out()
    {
        // Ice hat level 40: "resistance all +5" (flat number 5 -> 0.05 for each of fire, ice, storm, myth, life, death, balance).
        var hat = Pack.GearById("gear.heirloom-frost-bowler");
        Assert.Equal(236, hat.MaxHealth);
        Assert.Equal(new[] { "balance", "death", "fire", "ice", "life", "myth", "storm" }, hat.Resist.Keys.OrderBy(k => k, StringComparer.Ordinal));
        Assert.All(hat.Resist.Values, v => Assert.Equal(0.05, v));
        // Balance boots level 50: "+6 resist for three schools" the data could not read: only the 86 health is kept (OURS: the unreadable line is not guessed).
        var boots = Pack.GearById("gear.grand-scale-wellies");
        Assert.Equal(86, boots.MaxHealth);
        Assert.Empty(boots.Resist);
    }

    [Fact]
    public void Healing_mana_and_starting_pips_map_to_their_own_fields()
    {
        // Universal athame level 10: read as "outgoingHealing +3%"; the arrow was read backwards (N-q34), so it is 0.03 IN.
        Assert.Equal((0.0, 0.03), (Pack.GearById("gear.patched-sensible-cleaver").HealingOut, Pack.GearById("gear.patched-sensible-cleaver").HealingIn));
        // Universal athame level 20: read as "incomingHealing +7%", so 0.07 OUT, and "powerPipChance +5%".
        var cheese = Pack.GearById("gear.tidy-plain-cheese-slicer");
        Assert.Equal((0.07, 0.0, 0.05), (cheese.HealingOut, cheese.HealingIn, cheese.PowerPipChance));
        // Death athame level 50: 185 health, 140 mana (stored), and a plain "healing +9%" whose arrow could not be read: incoming, as the second source says (N-q34).
        var claw = Pack.GearById("gear.grand-bone-letter-opener");
        Assert.Equal((185, 140, 0.0, 0.09), (claw.MaxHealth, claw.MaxMana, claw.HealingOut, claw.HealingIn));
        // Universal wand level 30: "startingPip +1", item card = the 80 damage 0-pip ice card of the data (an item-only spell, drawn as our nearest damage card of ice).
        var rod = Pack.GearById("gear.gilded-plain-rod");
        Assert.Equal((1, 0), (rod.StartingPips, rod.StartingPowerPips));
        Assert.Equal(new[] { ("item.ice.icicle-poke", 5) }, rod.ItemCards);     // [U22] a wand at L30: Gear.WandHits(30) = 5 (data stored 1)
        Assert.Equal((true, "ice.sleet-mite", 0, 80), (Pack.Spell("item.ice.icicle-poke").ItemOnly, Pack.Spell("item.ice.icicle-poke").LooksLike, Pack.Spell("item.ice.icicle-poke").PipCost, ((DamageEffect)Pack.Spell("item.ice.icicle-poke").Effects[0]).Min));
    }

    [Fact]
    public void The_healing_of_the_card_file_is_the_right_way_round_and_the_pool_file_was_right()
    {
        (int Out, int In) Of(string id) => (Hundredths(Pack.GearById(id).HealingOut), Hundredths(Pack.GearById(id).HealingIn));
        Assert.Equal(36, Made.Count(g => g.HealingOut != 0 || g.HealingIn != 0));
        // Both lines, read 14 out / 15 in: now 15 out / 14 in. One line each way, and an unread one.
        Assert.Equal((15, 14), Of("gear.prized-sensible-dirk"));
        Assert.Equal((0, 23), Of("gear.grand-wayfarer-letter-opener"));
        Assert.Equal((23, 0), Of("gear.grand-sensible-quill-knife"));
        Assert.Equal((0, 8), Of("gear.grand-mitten-knuckle-ring"));
        // Four had been the right way round already (the second source says the same as the file did), so they stay: three athames and the life ring.
        Assert.Equal((0, 6), Of("gear.grand-gloom-cleaver"));
        Assert.Equal((0, 6), Of("gear.grand-scale-cleaver"));
        Assert.Equal((0, 8), Of("gear.grand-frost-cleaver"));
        Assert.Equal((12, 0), Of("gear.grand-dewdrop-knuckle-ring"));
        // The pool file came from that source: no piece up to level 50 has the two mixed up. (Since the steady gear, user 2026-12-22, 385 of them have one: 342 before, sums 4,007 and 1,273.)
        using var doc = System.Text.Json.JsonDocument.Parse(System.Text.Encoding.UTF8.GetString(SampleContent.DefaultRoguePoolBytes));
        var pool = doc.RootElement.GetProperty("gear").GetProperty("custom").EnumerateArray().Where(g => g.GetProperty("level").GetInt32() <= 50).Select(g => g.GetProperty("modifiers")).ToArray();
        int Sum(string key) => pool.Sum(m => m.TryGetProperty(key, out var v) ? Hundredths(v.GetDouble()) : 0);
        Assert.Equal(385, pool.Count(m => m.TryGetProperty("healingOut", out _) || m.TryGetProperty("healingIn", out _)));
        Assert.Equal((1961, 1144), (Sum("healingOut"), Sum("healingIn")));
    }

    // ---------------------------------------------------------------- the kind ----------------------------------------------------------------

    [Theory]
    [InlineData("common", GearTier.Common)]
    [InlineData("uncommon", GearTier.Uncommon)]
    [InlineData("rare", GearTier.Rare)]
    [InlineData("legendary", GearTier.Legendary)]
    public void The_tier_is_loaded_and_written_back(string word, GearTier tier)
    {
        var pack = ContentPackLoader.Load(Mutate("\"level\": 50", $"\"level\": 50, \"tier\": \"{word}\""));
        Assert.Equal(tier, pack.GearById("gear.all").Tier);
        Assert.Equal(GearTier.Common, pack.GearById("gear.universal").Tier);            // says nothing
        string written = ContentPackWriter.Serialize(pack);
        Assert.Equal(tier, ContentPackLoader.Load(written).GearById("gear.all").Tier);
        Assert.Equal(tier != GearTier.Common, written.Contains("\"tier\"", StringComparison.Ordinal));          // a common piece writes as before
    }

    [Theory]
    [InlineData(null, GearTier.Uncommon)]          // our crowns pieces are uncommon by their id
    [InlineData("common", GearTier.Common)]        // what the file says wins, and is written back
    public void A_crowns_piece_is_uncommon_by_its_id(string? word, GearTier tier)
    {
        string json = Good.Replace("\"gear.all\"", "\"custom.gear.fire-wand-c-l50\"");
        if (word is not null) json = json.Replace("\"level\": 50", $"\"level\": 50, \"tier\": \"{word}\"");
        var pack = ContentPackLoader.Load(json);
        Assert.Equal(tier, pack.GearById("custom.gear.fire-wand-c-l50").Tier);
        Assert.Equal(tier, ContentPackLoader.Load(ContentPackWriter.Serialize(pack)).GearById("custom.gear.fire-wand-c-l50").Tier);
    }

    [Fact]
    public void A_deck_piece_carries_the_four_deck_numbers()
    {
        // The fire deck of level 5: size 32, copies 3, school copies 6, sideboard 11 (user 2026-12-22, tools/deck-room.py); the level 10 fire deck of the other kind has no school-copies line.
        var five = Pack.GearById("gear.scuffed-cinder-deck");
        Assert.Equal(("deck", "fire", 5), (five.Slot, five.School, five.Level));
        Assert.Equal((32, 3, 6, 11), (five.DeckSize, five.MaxCopies, five.MaxSchoolCopies, five.Sideboard));
        var ten = Pack.GearById("gear.patched-cinder-binder");
        Assert.Equal((34, 3, (int?)null, 12), (ten.DeckSize, ten.MaxCopies, ten.MaxSchoolCopies, ten.Sideboard));
        var decks = Made.Where(g => g.Slot == "deck").ToList();
        Assert.Equal(137, decks.Count);
        Assert.All(decks, g => Assert.True(g.DeckSize is not null && g.MaxCopies is not null && g.Sideboard is not null, g.Id));
        Assert.Equal(115, decks.Count(g => g.MaxSchoolCopies is not null));
        Assert.All(Made.Where(g => g.Slot != "deck"), g => Assert.True(g.DeckSize is null && g.MaxCopies is null && g.MaxSchoolCopies is null && g.Sideboard is null, g.Id));
    }

    [Fact]
    public void Only_wands_and_amulets_carry_item_cards_and_each_is_a_spell_of_the_pack()
    {
        var withCards = Made.Where(g => g.ItemCards.Count > 0).ToList();
        Assert.Equal(114, withCards.Count);
        Assert.All(withCards, g => Assert.True(g.Slot is "wand" or "amulet", g.Id));
        Assert.Equal(35 + 79, withCards.Count);            // every wand and every amulet of the data brings cards
        var ids = Pack.Spells.Select(s => s.Id).ToHashSet();
        Assert.All(withCards, g => Assert.All(g.ItemCards, c => { Assert.Contains(c.SpellId, ids); Assert.True(c.Copies >= 1); }));
        // The data's copies, summed (1 where it says nothing): 182 as stored. [U22, E5b] the wand rule scales each wand's STRIKE entry (its largest) to Gear.WandHits(level) (4, or 5
        // from L30) and leaves any gift entry alone, raising the wand copies from 75 to 169, so the total is 182 - 75 + 169 = 276 (amulet copies are untouched).
        Assert.Equal(276, withCards.Sum(g => g.ItemCards.Sum(c => c.Copies)));
        // A plain wand of level 5 brings FOUR copies of its card ([U22] Gear.WandHits(5) = 4; the data stored 1): the data's 0-pip 50 damage myth card (an item-only spell, drawn as myth).
        Assert.Equal(new[] { ("item.myth.pebble-toss", 4) }, Pack.GearById("gear.scuffed-plain-wand").ItemCards);
    }

    [Fact]
    public void No_piece_of_the_card_file_or_the_pool_file_has_a_critical_or_block_chance()
    {
        static string[] Old(string json, Func<System.Text.Json.JsonElement, IEnumerable<System.Text.Json.JsonElement>> pieces)
        {
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            var all = pieces(doc.RootElement.GetProperty("gear")).ToArray();
            Assert.Contains(all, g => g.GetRawText().Contains("critRating", StringComparison.Ordinal));      // control: there are pieces, and they have ratings
            return all.Where(g => new[] { "critChance", "blockChance", "critBySchool", "blockBySchool" }.Any(k => g.GetRawText().Contains($"\"{k}\"", StringComparison.Ordinal))).Select(g => g.GetRawText()).ToArray();
        }

        // The loaded pack gives its file's numbers; the pool file is read as it is.
        Assert.All(Pack.Gear, g => Assert.Equal(0.0, g.CritChance + g.BlockChance + g.CritBySchool.Count + g.BlockBySchool.Count));
        string pool = System.Text.Encoding.UTF8.GetString(SampleContent.DefaultRoguePoolBytes);
        Assert.Empty(Old(pool, g => g.GetProperty("custom").EnumerateArray().Concat(g.GetProperty("edited").EnumerateArray())));
        using var file = System.Text.Json.JsonDocument.Parse(pool);
        var hat = file.RootElement.GetProperty("gear").GetProperty("custom").EnumerateArray().Single(g => g.GetProperty("id").GetString() == "custom.gear.fire-hat-c-l50").GetProperty("modifiers");
        Assert.Equal(59, hat.GetProperty("critRating").GetInt32());
    }

    private static int Hundredths(double x) => (int)Math.Round(x * 100);

    [Fact]
    public void Every_stat_line_of_the_data_is_in_the_pack()
    {
        // The data's own totals (computed from roguelike-gear.json by a separate script, not from the generated file): value sums and line counts per stat.
        var m = Made;
        Assert.Equal((555, 55069), (m.Count(g => g.MaxHealth != 0), m.Sum(g => g.MaxHealth)));
        Assert.Equal((307, 24858), (m.Count(g => g.MaxMana != 0), m.Sum(g => g.MaxMana)));
        Assert.Equal((86, 584), (m.Count(g => g.PowerPipChance != 0), m.Sum(g => Hundredths(g.PowerPipChance))));
        Assert.Equal((12, 12), (m.Count(g => g.StartingPips != 0), m.Sum(g => g.StartingPips)));
        Assert.Equal((10, 10), (m.Count(g => g.StartingPowerPips != 0), m.Sum(g => g.StartingPowerPips)));
        Assert.Equal((35, 115), (m.Sum(g => g.AccuracyBySchool.Count), m.Sum(g => g.AccuracyBySchool.Values.Sum(Hundredths))));
        Assert.Equal((14, 45), (m.Sum(g => g.PierceBySchool.Count), m.Sum(g => g.PierceBySchool.Values.Sum(Hundredths))));
        Assert.Equal((12, 300), (m.Sum(g => g.CritRatingBySchool.Count), m.Sum(g => g.CritRatingBySchool.Values.Sum())));
        Assert.Equal((3, 63), (m.Sum(g => g.BlockRatingBySchool.Count), m.Sum(g => g.BlockRatingBySchool.Values.Sum())));
        Assert.Equal((112, 621), (m.Sum(g => g.DamageBySchool.Count), m.Sum(g => g.DamageBySchool.Values.Sum(Hundredths))));   // + 1 all-school line below = the data's 113
        Assert.Equal((1, 3), (m.Count(g => g.DamageBoost != 0), m.Sum(g => Hundredths(g.DamageBoost))));
        Assert.Equal((151, 911), (m.Sum(g => g.Resist.Count), m.Sum(g => g.Resist.Values.Sum(Hundredths))));                    // 98 lines: 88 of one school + 9 of all seven + 1 left out
        // The arrow was read backwards (N-q34): 12 of the 15 lines read as incoming (147 - 20) and one unread one (12) are outgoing; the 18 read as outgoing, the other 9 unread ones and 3 read as incoming (20) are incoming.
        Assert.Equal((13, 139), (m.Count(g => g.HealingOut != 0), m.Sum(g => Hundredths(g.HealingOut))));
        Assert.Equal((30, 237), (m.Count(g => g.HealingIn != 0), m.Sum(g => Hundredths(g.HealingIn))));
        Assert.Equal((137, 6273), (m.Count(g => g.DeckSize is not null), m.Sum(g => g.DeckSize ?? 0)));
        Assert.Equal((137, 497), (m.Count(g => g.MaxCopies is not null), m.Sum(g => g.MaxCopies ?? 0)));
        Assert.Equal((115, 655), (m.Count(g => g.MaxSchoolCopies is not null), m.Sum(g => g.MaxSchoolCopies ?? 0)));
        Assert.Equal((137, 2469), (m.Count(g => g.Sideboard is not null), m.Sum(g => g.Sideboard ?? 0)));
        // The flat fields the data never fills stay empty on every generated piece.
        Assert.All(m, g => Assert.Equal(0.0, g.AccuracyBonus + g.CritChance + g.BlockChance + g.Pierce + g.CritRating + g.BlockRating));
    }

    // ---------------------------------------------------------------- parody names ----------------------------------------------------------------

    /// <summary>Words that must never be in a gear name or look: the game this one follows, its places and people (research only), the names of its item kinds, and ways of saying "the real game".</summary>
    private static readonly string[] Banned =
    {
        "wizard101", "wizard 101", "malistaire", "spiral", "ravenwood", "krokotopia", "marleybone", "celestia", "dragonspyre", "grizzleheim", "mooshu", "zafaria", "azteca",
        "wizard city", "kingsisle", "sylvia", "halston", "ambrose", "moolinda", "cyrus", "real game", "the real", "wysteria", "polaris", "avalon",
        "burrower", "duelist", "spellsword", "elixir", "advanced", "crown shop",
    };

    [Fact]
    public void No_gear_name_or_look_has_a_banned_word_and_none_is_a_known_item_kind_name()
    {
        foreach (var g in Pack.Gear)
        {
            foreach (var b in Banned)
            {
                Assert.False(g.Name.Contains(b, StringComparison.OrdinalIgnoreCase), $"'{b}' in the name '{g.Name}'");
                Assert.False(g.Id.Contains(b.Replace(' ', '-'), StringComparison.OrdinalIgnoreCase), $"'{b}' in the id '{g.Id}'");
                Assert.False(g.Look.Contains(b.Replace(' ', '-'), StringComparison.OrdinalIgnoreCase), $"'{b}' in the look '{g.Look}'");
            }
            Assert.False(g.Name.Contains("w101", StringComparison.OrdinalIgnoreCase));
        }
        // The generated names are not the data's shapes: no "(Any Level)" tag, no "... of the ...", no possessive.
        foreach (var g in Made)
        {
            Assert.False(g.Name.Contains("(any level)", StringComparison.OrdinalIgnoreCase), g.Name);
            Assert.False(g.Name.Contains(" of ", StringComparison.Ordinal), $"'{g.Name}' has the source's \"... of the ...\" shape");
            Assert.False(g.Name.Contains('\''), $"'{g.Name}' has an apostrophe (a possessive of the source)");
        }
        // CONTROL: the list is real (a banned word is found where one is put), and every generated name is our three-part shape: a tier word, a school word, a noun.
        Assert.Contains(Banned, b => "Burrower's Deck".Contains(b, StringComparison.OrdinalIgnoreCase));
        Assert.Contains(Banned, b => "the real game".Contains(b, StringComparison.OrdinalIgnoreCase));
        Assert.All(Made, g => Assert.True(g.Name.Split(' ').Length >= 3, g.Name));
    }
}
