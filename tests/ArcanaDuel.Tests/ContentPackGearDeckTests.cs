using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// Phase 3 content pipeline extension: <c>gear[]</c> and <c>decks[]</c>. Mirrors
/// <see cref="ContentPackValidationTests"/>: each negative test mutates a known-good pack (control:
/// the unmodified template loads) and asserts a <see cref="ContentValidationException"/> whose
/// <c>Errors</c> name the offending record. Gear/decks absent is VALID.
/// </summary>
public class ContentPackGearDeckTests
{
    private const string Good = """
        {
          "id": "gd",
          "name": "Gear Deck Pack",
          "provenance": "original-authored",
          "schools": [ { "id": "fire", "name": "Fire" }, { "id": "ice", "name": "Ice" } ],
          "spells": [
            { "id": "fire.zap", "name": "Zap", "school": "fire", "pipCost": 2, "accuracy": 0.75, "targetMode": "singleEnemy", "effects": [ { "type": "damage", "amount": 42 } ] },
            { "id": "fire.surge", "name": "Surge", "school": "fire", "pipCost": 1, "accuracy": 1, "targetMode": "allEnemies", "effects": [ { "type": "damage", "amount": 10 } ] }
          ],
          "gear": [
            { "id": "gear.full", "name": "Full Robe", "modifiers": { "maxHealth": 50, "accuracyBonus": 0.1, "critChance": 0.05, "blockChance": 0.04, "pierce": 0.03, "powerPipChance": 0.02, "resist": { "fire": 0.1, "ice": -0.05 } } },
            { "id": "gear.bare", "name": "Bare Hat" }
          ],
          "decks": [
            { "id": "deck.fire", "name": "Fire Deck", "school": "fire", "cards": [ { "spell": "fire.zap", "copies": 2 }, { "spell": "fire.surge", "copies": 1 } ] }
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

    // ---- control + mapping ----

    [Fact]
    public void Control_the_unmodified_template_is_valid()
    {
        var pack = ContentPackLoader.Load(Good);
        Assert.Equal(2, pack.Gear.Count);
        Assert.Single(pack.Decks);
    }

    [Fact]
    public void Maps_gear_modifiers_to_core_gear_with_exact_values()
    {
        var g = ContentPackLoader.Load(Good).GearById("gear.full");
        Assert.Equal("Full Robe", g.Name);
        Assert.Equal(50, g.MaxHealth);
        Assert.Equal(0.1, g.AccuracyBonus);
        Assert.Equal(0.05, g.CritChance);
        Assert.Equal(0.04, g.BlockChance);
        Assert.Equal(0.03, g.Pierce);
        Assert.Equal(0.02, g.PowerPipChance);
        Assert.Equal(2, g.Resist.Count);
        Assert.Equal(0.1, g.Resist["fire"]);
        Assert.Equal(-0.05, g.Resist["ice"]);
    }

    [Fact]
    public void Gear_without_modifiers_maps_to_all_neutral_with_empty_resist()
    {
        var g = ContentPackLoader.Load(Good).GearById("gear.bare");
        Assert.Equal(0, g.MaxHealth);
        Assert.Equal(0.0, g.AccuracyBonus);
        Assert.Equal(0.0, g.CritChance);
        Assert.Equal(0.0, g.BlockChance);
        Assert.Equal(0.0, g.Pierce);
        Assert.Equal(0.0, g.PowerPipChance);
        Assert.Empty(g.Resist);
    }

    [Fact]
    public void Gear_with_modifiers_but_no_resist_has_an_empty_resist_dictionary()
    {
        var json = Mutate(", \"resist\": { \"fire\": 0.1, \"ice\": -0.05 }", "");
        var g = ContentPackLoader.Load(json).GearById("gear.full");
        Assert.NotNull(g.Resist);
        Assert.Empty(g.Resist);
        Assert.Equal(50, g.MaxHealth);
    }

    [Fact]
    public void Maps_decks_to_core_decks_with_cards()
    {
        var d = ContentPackLoader.Load(Good).DeckById("deck.fire");
        Assert.Equal("Fire Deck", d.Name);
        Assert.Equal("fire", d.School);
        Assert.Equal(new[] { new DeckCard("fire.zap", 2), new DeckCard("fire.surge", 1) }, d.Cards);
        Assert.True(d.Allows("fire.zap"));
        Assert.False(d.Allows("ice.anything"));
    }

    [Fact]
    public void GearById_and_DeckById_throw_KeyNotFound_naming_the_pack()
    {
        var pack = ContentPackLoader.Load(Good);
        var g = Assert.Throws<KeyNotFoundException>(() => pack.GearById("nope"));
        Assert.Contains("nope", g.Message);
        Assert.Contains("gd", g.Message);
        var d = Assert.Throws<KeyNotFoundException>(() => pack.DeckById("nope"));
        Assert.Contains("nope", d.Message);
        Assert.Contains("gd", d.Message);
    }

    [Fact]
    public void The_five_arg_ctor_is_unchanged_and_defaults_gear_and_decks_to_empty()
    {
        var pack = new ContentPack("p", "P", ContentPack.OriginalAuthored,
            new[] { new School("fire", "Fire") }, Array.Empty<Spell>());
        Assert.Empty(pack.Gear);
        Assert.Empty(pack.Decks);
    }

    // ---- absent / null gear+decks is VALID ----

    [Fact]
    public void Gear_and_decks_absent_is_valid_and_maps_to_empty_lists()
    {
        var json = Good[..Good.IndexOf(",\n  \"gear\"", StringComparison.Ordinal)] + "\n}";
        Assert.DoesNotContain("\"gear\"", json);
        Assert.DoesNotContain("\"decks\"", json);
        var pack = ContentPackLoader.Load(json);
        Assert.Empty(pack.Gear);
        Assert.Empty(pack.Decks);
        Assert.Equal(2, pack.Spells.Count);
    }

    [Fact]
    public void Gear_and_decks_explicit_null_is_valid_and_maps_to_empty_lists()
    {
        var json = Good[..Good.IndexOf(",\n  \"gear\"", StringComparison.Ordinal)] + ", \"gear\": null, \"decks\": null }";
        var pack = ContentPackLoader.Load(json);
        Assert.Empty(pack.Gear);
        Assert.Empty(pack.Decks);
    }

    // ---- gear failure modes ----

    [Fact]
    public void Rejects_an_unknown_resist_school_naming_the_gear_and_the_school()
    {
        var ex = Reject(Mutate("\"fire\": 0.1, \"ice\": -0.05", "\"fire\": 0.1, \"void\": -0.05"));
        Assert.Contains(ex.Errors, e => e.Contains("gear.full") && e.Contains("resist") && e.Contains("void"));
    }

    [Fact]
    public void Rejects_duplicate_gear_ids()
    {
        var ex = Reject(Mutate("\"id\": \"gear.bare\"", "\"id\": \"gear.full\""));
        Assert.Contains(ex.Errors, e => e.Contains("duplicate") && e.Contains("gear") && e.Contains("gear.full"));
    }

    [Fact]
    public void Rejects_a_gear_entry_missing_its_name()
    {
        var ex = Reject(Mutate("\"id\": \"gear.bare\", \"name\": \"Bare Hat\"", "\"id\": \"gear.bare\""));
        Assert.Contains(ex.Errors, e => e.Contains("gear.bare") && e.Contains("name") && e.Contains("missing"));
    }

    [Theory]
    [InlineData("critChance", "1.5")]
    [InlineData("critChance", "-1.5")]
    [InlineData("blockChance", "1.01")]
    [InlineData("blockChance", "-2")]
    [InlineData("powerPipChance", "3")]
    [InlineData("powerPipChance", "-1.2")]
    [InlineData("pierce", "1.5")]
    [InlineData("pierce", "-1.5")]
    public void Rejects_gear_chance_and_pierce_magnitudes_outside_minus_one_to_one(string field, string bad)
    {
        var original = field switch
        {
            "critChance" => "\"critChance\": 0.05",
            "blockChance" => "\"blockChance\": 0.04",
            "powerPipChance" => "\"powerPipChance\": 0.02",
            _ => "\"pierce\": 0.03",
        };
        var ex = Reject(Mutate(original, $"\"{field}\": {bad}"));
        Assert.Contains(ex.Errors, e => e.Contains("gear.full") && e.Contains(field) && e.Contains(bad));
    }

    [Theory]
    [InlineData("1.5")]
    [InlineData("-1.5")]
    public void Rejects_a_gear_resist_value_outside_minus_one_to_one_naming_the_school(string bad)
    {
        var ex = Reject(Mutate("\"fire\": 0.1", $"\"fire\": {bad}"));
        Assert.Contains(ex.Errors, e => e.Contains("gear.full") && e.Contains("resist") && e.Contains("fire") && e.Contains(bad));
    }

    [Theory]
    [InlineData("1")]
    [InlineData("-1")]
    public void Accepts_gear_modifiers_at_the_inclusive_bounds(string edge)
    {
        var json = Good
            .Replace("\"critChance\": 0.05", $"\"critChance\": {edge}")
            .Replace("\"blockChance\": 0.04", $"\"blockChance\": {edge}")
            .Replace("\"pierce\": 0.03", $"\"pierce\": {edge}")
            .Replace("\"powerPipChance\": 0.02", $"\"powerPipChance\": {edge}")
            .Replace("\"fire\": 0.1", $"\"fire\": {edge}");
        var g = ContentPackLoader.Load(json).GearById("gear.full");
        var v = double.Parse(edge);
        Assert.Equal(v, g.CritChance);
        Assert.Equal(v, g.BlockChance);
        Assert.Equal(v, g.Pierce);
        Assert.Equal(v, g.PowerPipChance);
        Assert.Equal(v, g.Resist["fire"]);
    }

    [Fact]
    public void Does_not_range_check_max_health_or_accuracy_bonus()
    {
        // maxHealth can be large; accuracyBonus is deliberately unclamped (aggregator pin).
        var json = Mutate("\"maxHealth\": 50, \"accuracyBonus\": 0.1", "\"maxHealth\": 100000, \"accuracyBonus\": 7.5");
        var g = ContentPackLoader.Load(json).GearById("gear.full");
        Assert.Equal(100000, g.MaxHealth);
        Assert.Equal(7.5, g.AccuracyBonus);
    }

    [Fact]
    public void Rejects_a_null_gear_entry()
    {
        var ex = Reject(Mutate("{ \"id\": \"gear.bare\", \"name\": \"Bare Hat\" }", "null"));
        Assert.Contains(ex.Errors, e => e.Contains("gear[1]") && e.Contains("null"));
    }

    // ---- deck failure modes ----

    [Fact]
    public void Rejects_an_unknown_deck_spell_naming_the_deck_and_the_spell()
    {
        var ex = Reject(Mutate("\"spell\": \"fire.surge\"", "\"spell\": \"fire.ghost\""));
        Assert.Contains(ex.Errors, e => e.Contains("deck.fire") && e.Contains("fire.ghost"));
    }

    [Fact]
    public void Rejects_an_unknown_deck_school_naming_the_deck_and_the_school()
    {
        var ex = Reject(Mutate("\"school\": \"fire\", \"cards\"", "\"school\": \"nowhere\", \"cards\""));
        Assert.Contains(ex.Errors, e => e.Contains("deck.fire") && e.Contains("school") && e.Contains("nowhere"));
    }

    [Fact]
    public void Rejects_duplicate_deck_ids()
    {
        var json = Mutate("\"decks\": [", "\"decks\": [ { \"id\": \"deck.fire\", \"name\": \"Dup\", \"school\": \"fire\", \"cards\": [] },");
        var ex = Reject(json);
        Assert.Contains(ex.Errors, e => e.Contains("duplicate") && e.Contains("deck") && e.Contains("deck.fire"));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-3")]
    public void Rejects_a_deck_card_with_copies_below_one(string bad)
    {
        var ex = Reject(Mutate("\"copies\": 2", $"\"copies\": {bad}"));
        Assert.Contains(ex.Errors, e => e.Contains("deck.fire") && e.Contains("fire.zap") && e.Contains("copies") && e.Contains(bad));
    }

    [Fact]
    public void Rejects_a_deck_card_missing_spell_or_copies()
    {
        var noSpell = Reject(Mutate("{ \"spell\": \"fire.zap\", \"copies\": 2 }", "{ \"copies\": 2 }"));
        Assert.Contains(noSpell.Errors, e => e.Contains("deck.fire") && e.Contains("spell") && e.Contains("missing"));
        var noCopies = Reject(Mutate("{ \"spell\": \"fire.zap\", \"copies\": 2 }", "{ \"spell\": \"fire.zap\" }"));
        Assert.Contains(noCopies.Errors, e => e.Contains("deck.fire") && e.Contains("copies") && e.Contains("missing"));
    }

    [Fact]
    public void Rejects_a_deck_missing_its_cards_array()
    {
        var ex = Reject(Mutate(", \"cards\": [ { \"spell\": \"fire.zap\", \"copies\": 2 }, { \"spell\": \"fire.surge\", \"copies\": 1 } ]", ""));
        Assert.Contains(ex.Errors, e => e.Contains("deck.fire") && e.Contains("cards") && e.Contains("missing"));
    }

    [Fact]
    public void Rejects_a_null_deck_entry()
    {
        var json = Good[..Good.IndexOf("\"decks\"", StringComparison.Ordinal)] + "\"decks\": [ null ] }";
        var ex = Reject(json);
        Assert.Contains(ex.Errors, e => e.Contains("decks[0]") && e.Contains("null"));
    }

    [Fact]
    public void Rejects_a_null_deck_card_entry()
    {
        var ex = Reject(Mutate("{ \"spell\": \"fire.surge\", \"copies\": 1 }", "null"));
        Assert.Contains(ex.Errors, e => e.Contains("deck.fire") && e.Contains("cards[1]") && e.Contains("null"));
    }

    // ---- Disallow: unknown JSON fields inside gear / deck are caught ----

    [Theory]
    [InlineData("\"name\": \"Bare Hat\"", "\"name\": \"Bare Hat\", \"rarity\": \"epic\"", "rarity")]                 // gear level
    [InlineData("\"maxHealth\": 50", "\"maxHealth\": 50, \"max_health\": 9", "max_health")]                          // modifiers level
    [InlineData("\"name\": \"Fire Deck\"", "\"name\": \"Fire Deck\", \"cardBack\": \"blue\"", "cardBack")]         // deck level
    [InlineData("\"copies\": 2", "\"copies\": 2, \"foil\": true", "foil")]                                           // deck card level
    public void Rejects_an_unknown_json_field_inside_gear_or_decks(string from, string to, string field)
    {
        var ex = Reject(Mutate(from, to));
        Assert.Contains(ex.Errors, e => e.Contains(field));
    }

    [Fact]
    public void A_resist_key_that_is_not_a_declared_school_is_rejected_by_the_validator_not_the_deserializer()
    {
        // Disallow does not reach dictionary contents; the validator's school check is what catches this.
        var ex = Reject(Mutate("\"ice\": -0.05", "\"ice\": -0.05, \"unlisted\": 0.1"));
        Assert.Contains(ex.Errors, e => e.Contains("gear.full") && e.Contains("unlisted"));
    }

    // ---- the shipped starter pack ----

    [Fact]
    public void Starter_pack_ships_original_gear_and_exactly_one_deck_per_starter_school()
    {
        var pack = SampleContent.StarterPack;
        Assert.NotEmpty(pack.Gear);
        Assert.Equal(3, pack.Decks.Count(d => d.Id.EndsWith("-starter")));   // the seven level 50 wizard decks follow (Cards50DeckTests)
        // W1: the pack now declares 11 schools, but only the three ORIGINAL starter schools have a starter deck.
        var starterSchools = new HashSet<string> { "fire", "ice", "storm" };
        foreach (var school in pack.Schools.Where(s => starterSchools.Contains(s.Id)))
        {
            var deck = Assert.Single(pack.Decks, d => d.School == school.Id && d.Id.EndsWith("-starter"));
            Assert.NotEmpty(deck.Cards);
            // W3: each starter deck also holds one Reshuffle (a Balance card); every other card is from the deck's own school.
            Assert.Equal(1, deck.Cards.Where(c => pack.Spell(c.SpellId).IsReshuffle).Sum(c => c.Copies));
            Assert.All(deck.Cards.Where(c => !pack.Spell(c.SpellId).IsReshuffle), c =>
            {
                var spell = pack.Spell(c.SpellId);          // throws if the card references a missing spell
                Assert.Equal(school.Id, spell.SchoolId);    // starter decks are mono-school
                Assert.True(c.Copies >= 1);
            });
        }
    }

    [Fact]
    public void Starter_pack_gear_ids_and_deck_ids_are_unique_and_resist_keys_are_declared_schools()
    {
        var pack = SampleContent.StarterPack;
        Assert.Equal(pack.Gear.Count, pack.Gear.Select(g => g.Id).Distinct().Count());
        Assert.Equal(pack.Decks.Count, pack.Decks.Select(d => d.Id).Distinct().Count());
        var schoolIds = pack.Schools.Select(s => s.Id).ToHashSet();
        Assert.All(pack.Gear, g => Assert.All(g.Resist.Keys, k => Assert.Contains(k, schoolIds)));
    }
}
