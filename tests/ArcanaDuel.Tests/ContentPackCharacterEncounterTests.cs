using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// Phase 4 content pipeline extension: <c>characters[]</c> and <c>encounters[]</c>. Mirrors
/// <see cref="ContentPackGearDeckTests"/>: each negative test mutates a known-good pack (control: the
/// unmodified template loads) and asserts a <see cref="ContentValidationException"/> whose
/// <c>Errors</c> name the offending record. Characters/encounters absent is VALID.
/// </summary>
public class ContentPackCharacterEncounterTests
{
    // char.full uses base values DISTINCT from gear.full's modifiers so a Replace-all mutation of one
    // base field cannot also touch the gear. char.full's overrides are deliberately far out of range
    // (critChance 2.0, blockChance -3, ...) to prove overrides are NOT range-checked.
    internal const string Good = """
        {
          "id": "ce",
          "name": "Character Encounter Pack",
          "provenance": "original-authored",
          "schools": [ { "id": "fire", "name": "Fire" }, { "id": "ice", "name": "Ice" } ],
          "spells": [
            { "id": "fire.zap", "name": "Zap", "school": "fire", "pipCost": 2, "accuracy": 0.75, "targetMode": "singleEnemy", "effects": [ { "type": "damage", "amount": 42 } ] },
            { "id": "fire.surge", "name": "Surge", "school": "fire", "pipCost": 1, "accuracy": 1, "targetMode": "allEnemies", "effects": [ { "type": "damage", "amount": 10 } ] },
            { "id": "ice.mend", "name": "Mend", "school": "ice", "pipCost": 1, "accuracy": 1, "targetMode": "selfOrAlly", "effects": [ { "type": "heal", "amount": 50 } ] }
          ],
          "gear": [
            { "id": "gear.full", "name": "Full Robe", "modifiers": { "maxHealth": 50, "critChance": 0.05 } },
            { "id": "gear.bare", "name": "Bare Hat" }
          ],
          "decks": [
            { "id": "deck.fire", "name": "Fire Deck", "school": "fire", "cards": [ { "spell": "fire.zap", "copies": 2 }, { "spell": "fire.surge", "copies": 1 } ] }
          ],
          "characters": [
            { "id": "char.full", "name": "Full Mage", "school": "fire", "level": 3, "healthPerLevel": 50,
              "base": { "maxHealth": 200, "startingPips": 2, "startingPowerPips": 1, "accuracyBonus": 0.15, "critChance": 0.06, "blockChance": 0.07, "pierce": 0.08, "powerPipChance": 0.09, "resist": { "ice": 0.2 }, "critRating": 61, "blockRating": 72 },
              "gear": ["gear.full", "gear.bare"], "deck": "deck.fire",
              "overrides": { "maxHealth": 999, "startingPips": 7, "startingPowerPips": 2, "accuracyBonus": 9.5, "critChance": 2.0, "blockChance": -3, "pierce": 1.5, "powerPipChance": 4, "resist": { "fire": 0.9 } } },
            { "id": "char.min", "name": "Minimal Mage", "school": "ice", "base": { "maxHealth": 120 } }
          ],
          "encounters": [
            { "id": "enc.duel", "name": "Duel", "teamA": [ { "character": "char.full", "controller": "player" } ], "teamB": [ { "character": "char.min", "controller": "ai" } ] }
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
        Assert.Equal(2, pack.Characters.Count);
        Assert.Single(pack.Encounters);
    }

    [Fact]
    public void Maps_a_fully_specified_character_to_a_resolved_CharacterBuild_with_exact_values()
    {
        var pack = ContentPackLoader.Load(Good);
        var def = pack.CharacterById("char.full");
        Assert.Equal("char.full", def.Id);
        var b = def.Build;
        Assert.Equal("Full Mage", b.Name);
        Assert.Equal("fire", b.SchoolId);
        Assert.Equal(3, b.Level);
        Assert.Equal(50, b.HealthPerLevel);

        Assert.Equal(200, b.BaseMaxHealth);
        Assert.Equal(2, b.BaseStartingPips);
        Assert.Equal(1, b.BaseStartingPowerPips);
        Assert.Equal(0.15, b.BaseAccuracyBonus);
        Assert.Equal(0.06, b.BaseCritChance);
        Assert.Equal(0.07, b.BaseBlockChance);
        Assert.Equal(0.08, b.BasePierce);
        Assert.Equal(0.09, b.BasePowerPipChance);
        Assert.Equal(0.2, Assert.Single(b.BaseResist).Value);
        Assert.Equal("ice", Assert.Single(b.BaseResist).Key);

        // gear/deck are RESOLVED to the pack's own instances, in authored order
        Assert.Equal(2, b.Gear.Count);
        Assert.Same(pack.GearById("gear.full"), b.Gear[0]);
        Assert.Same(pack.GearById("gear.bare"), b.Gear[1]);
        Assert.Same(pack.DeckById("deck.fire"), b.Deck);

        // overrides map verbatim, including values far outside [-1,1]
        Assert.Equal(999, b.MaxHealthOverride);
        Assert.Equal(7, b.StartingPipsOverride);
        Assert.Equal(2, b.StartingPowerPipsOverride);
        Assert.Equal(9.5, b.AccuracyBonusOverride);
        Assert.Equal(2.0, b.CritChanceOverride);
        Assert.Equal(-3.0, b.BlockChanceOverride);
        Assert.Equal(1.5, b.PierceOverride);
        Assert.Equal(4.0, b.PowerPipChanceOverride);
        Assert.Equal(0.9, Assert.Single(b.ResistOverride!).Value);
        Assert.Equal("fire", Assert.Single(b.ResistOverride!).Key);
    }

    [Fact]
    public void A_minimal_character_maps_to_CharacterBuild_defaults_with_no_overrides()
    {
        var b = ContentPackLoader.Load(Good).CharacterById("char.min").Build;
        Assert.Equal("Minimal Mage", b.Name);
        Assert.Equal("ice", b.SchoolId);
        Assert.Equal(1, b.Level);              // CharacterBuild default
        Assert.Equal(0, b.HealthPerLevel);
        Assert.Equal(120, b.BaseMaxHealth);
        Assert.Equal(0, b.BaseStartingPips);
        Assert.Equal(0, b.BaseStartingPowerPips);
        Assert.Equal(0.0, b.BaseAccuracyBonus);
        Assert.Equal(0.0, b.BaseCritChance);
        Assert.Equal(0.0, b.BaseBlockChance);
        Assert.Equal(0.0, b.BasePierce);
        Assert.Equal(0.0, b.BasePowerPipChance);
        Assert.NotNull(b.BaseResist);
        Assert.Empty(b.BaseResist);
        Assert.Empty(b.Gear);
        Assert.Null(b.Deck);
        Assert.Null(b.MaxHealthOverride);
        Assert.Null(b.StartingPipsOverride);
        Assert.Null(b.StartingPowerPipsOverride);
        Assert.Null(b.AccuracyBonusOverride);
        Assert.Null(b.CritChanceOverride);
        Assert.Null(b.BlockChanceOverride);
        Assert.Null(b.PierceOverride);
        Assert.Null(b.PowerPipChanceOverride);
        Assert.Null(b.ResistOverride);
    }

    [Fact]
    public void Mapped_builds_assemble_real_combatants_through_the_Core_engine_of_record()
    {
        var pack = ContentPackLoader.Load(Good);

        // char.min: no gear, no level scaling, no overrides -> 120 straight from base.
        Assert.Equal(120, pack.CharacterById("char.min").Build.Build().MaxHealth);

        // char.full: overrides are authoritative (not clamped, not aggregated): 200 + (3-1)*50 + 50 = 350 aggregated,
        // but the override replaces it with 999; the 7 starting pips and 4.0 (unclamped) powerPipChance carry through.
        var full = pack.CharacterById("char.full").Build.Build();
        Assert.Equal(999, full.MaxHealth);
        Assert.Equal(2.0, full.CritChance);
        Assert.Equal(-3.0, full.BlockChance);
        Assert.Equal(0.9, full.ResistFor("fire"));
        Assert.Same(pack.DeckById("deck.fire"), full.Deck);
    }

    [Fact]
    public void Maps_encounters_preserving_slot_order_and_controller_kinds()
    {
        var enc = ContentPackLoader.Load(Good).EncounterById("enc.duel");
        Assert.Equal("Duel", enc.Name);
        Assert.Equal(new EncounterSlot("char.full", ControllerKind.Player), Assert.Single(enc.TeamA));
        Assert.Equal(new EncounterSlot("char.min", ControllerKind.Ai), Assert.Single(enc.TeamB));
    }

    [Fact]
    public void Slot_order_within_a_team_is_preserved_exactly()
    {
        var json = Mutate("\"teamA\": [ { \"character\": \"char.full\", \"controller\": \"player\" } ]",
            "\"teamA\": [ { \"character\": \"char.min\", \"controller\": \"ai\" }, { \"character\": \"char.full\", \"controller\": \"player\" }, { \"character\": \"char.min\", \"controller\": \"player\" } ]");
        var enc = ContentPackLoader.Load(json).EncounterById("enc.duel");
        Assert.Equal(
            new[]
            {
                new EncounterSlot("char.min", ControllerKind.Ai),
                new EncounterSlot("char.full", ControllerKind.Player),
                new EncounterSlot("char.min", ControllerKind.Player),
            },
            enc.TeamA);
    }

    [Fact]
    public void Controller_kind_is_read_case_insensitively()
    {
        var json = Mutate("\"controller\": \"player\"", "\"controller\": \"PLAYER\"")
            .Replace("\"controller\": \"ai\"", "\"controller\": \"Ai\"");
        var enc = ContentPackLoader.Load(json).EncounterById("enc.duel");
        Assert.Equal(ControllerKind.Player, enc.TeamA[0].Controller);
        Assert.Equal(ControllerKind.Ai, enc.TeamB[0].Controller);
    }

    [Fact]
    public void CharacterById_and_EncounterById_throw_KeyNotFound_naming_the_pack()
    {
        var pack = ContentPackLoader.Load(Good);
        var c = Assert.Throws<KeyNotFoundException>(() => pack.CharacterById("nope"));
        Assert.Contains("nope", c.Message);
        Assert.Contains("ce", c.Message);
        var e = Assert.Throws<KeyNotFoundException>(() => pack.EncounterById("nope"));
        Assert.Contains("nope", e.Message);
        Assert.Contains("ce", e.Message);
    }

    [Fact]
    public void The_five_arg_ctor_is_unchanged_and_defaults_characters_and_encounters_to_empty()
    {
        var pack = new ContentPack("p", "P", ContentPack.OriginalAuthored,
            new[] { new School("fire", "Fire") }, Array.Empty<Spell>());
        Assert.Empty(pack.Characters);
        Assert.Empty(pack.Encounters);
    }

    // ---- absent / null characters+encounters is VALID ----

    [Fact]
    public void Characters_and_encounters_absent_is_valid_and_maps_to_empty_lists()
    {
        var json = Good[..Good.IndexOf(",\n  \"characters\"", StringComparison.Ordinal)] + "\n}";
        Assert.DoesNotContain("\"characters\"", json);
        Assert.DoesNotContain("\"encounters\"", json);
        var pack = ContentPackLoader.Load(json);
        Assert.Empty(pack.Characters);
        Assert.Empty(pack.Encounters);
        Assert.Equal(3, pack.Spells.Count);
        Assert.Single(pack.Decks);
    }

    [Fact]
    public void Characters_and_encounters_explicit_null_is_valid_and_maps_to_empty_lists()
    {
        var json = Good[..Good.IndexOf(",\n  \"characters\"", StringComparison.Ordinal)] + ", \"characters\": null, \"encounters\": null }";
        var pack = ContentPackLoader.Load(json);
        Assert.Empty(pack.Characters);
        Assert.Empty(pack.Encounters);
    }

    [Fact]
    public void Characters_without_encounters_is_valid()
    {
        var json = Good[..Good.IndexOf(",\n  \"encounters\"", StringComparison.Ordinal)] + "\n}";
        var pack = ContentPackLoader.Load(json);
        Assert.Equal(2, pack.Characters.Count);
        Assert.Empty(pack.Encounters);
    }

    // ---- character failure modes ----

    [Fact]
    public void Rejects_a_character_missing_its_id()
    {
        var ex = Reject(Mutate("\"id\": \"char.min\", ", ""));
        Assert.Contains(ex.Errors, e => e.Contains("characters[1]") && e.Contains("id") && e.Contains("missing"));
    }

    [Fact]
    public void Rejects_a_character_missing_its_name()
    {
        var ex = Reject(Mutate("\"name\": \"Minimal Mage\", ", ""));
        Assert.Contains(ex.Errors, e => e.Contains("char.min") && e.Contains("name") && e.Contains("missing"));
    }

    [Fact]
    public void Rejects_a_character_missing_its_school()
    {
        var ex = Reject(Mutate("\"school\": \"ice\", \"base\"", "\"base\""));
        Assert.Contains(ex.Errors, e => e.Contains("char.min") && e.Contains("school") && e.Contains("missing"));
    }

    [Fact]
    public void Rejects_a_character_with_an_unknown_school_naming_the_character_and_the_school()
    {
        var ex = Reject(Mutate("\"school\": \"ice\", \"base\"", "\"school\": \"nowhere\", \"base\""));
        Assert.Contains(ex.Errors, e => e.Contains("char.min") && e.Contains("school") && e.Contains("nowhere"));
    }

    [Fact]
    public void Rejects_duplicate_character_ids()
    {
        var ex = Reject(Mutate("\"id\": \"char.min\"", "\"id\": \"char.full\""));
        Assert.Contains(ex.Errors, e => e.Contains("duplicate") && e.Contains("character") && e.Contains("char.full"));
    }

    [Fact]
    public void Rejects_a_null_character_entry()
    {
        var ex = Reject(Mutate("{ \"id\": \"char.min\", \"name\": \"Minimal Mage\", \"school\": \"ice\", \"base\": { \"maxHealth\": 120 } }", "null"));
        Assert.Contains(ex.Errors, e => e.Contains("characters[1]") && e.Contains("null"));
    }

    [Fact]
    public void Rejects_a_null_gear_id_entry_naming_the_character()
    {
        var ex = Reject(Mutate("\"gear\": [\"gear.full\", \"gear.bare\"]", "\"gear\": [\"gear.full\", null]"));
        Assert.Contains(ex.Errors, e => e.Contains("char.full") && e.Contains("gear[1]") && e.Contains("null"));
    }

    [Fact]
    public void Rejects_an_unknown_gear_id_naming_the_character_and_the_gear()
    {
        var ex = Reject(Mutate("\"gear\": [\"gear.full\", \"gear.bare\"]", "\"gear\": [\"gear.full\", \"gear.ghost\"]"));
        Assert.Contains(ex.Errors, e => e.Contains("char.full") && e.Contains("gear") && e.Contains("gear.ghost"));
    }

    [Fact]
    public void Rejects_an_unknown_deck_id_naming_the_character_and_the_deck()
    {
        var ex = Reject(Mutate("\"deck\": \"deck.fire\"", "\"deck\": \"deck.ghost\""));
        Assert.Contains(ex.Errors, e => e.Contains("char.full") && e.Contains("deck") && e.Contains("deck.ghost"));
    }

    [Fact]
    public void Rejects_a_character_missing_base()
    {
        var ex = Reject(Mutate(", \"base\": { \"maxHealth\": 120 }", ""));
        Assert.Contains(ex.Errors, e => e.Contains("char.min") && e.Contains("base") && e.Contains("missing"));
    }

    [Fact]
    public void Rejects_a_base_missing_maxHealth()
    {
        var ex = Reject(Mutate("\"base\": { \"maxHealth\": 120 }", "\"base\": { }"));
        Assert.Contains(ex.Errors, e => e.Contains("char.min") && e.Contains("base.maxHealth") && e.Contains("missing"));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-5")]
    public void Rejects_a_base_maxHealth_below_one_naming_the_character(string bad)
    {
        var ex = Reject(Mutate("\"maxHealth\": 120", $"\"maxHealth\": {bad}"));
        Assert.Contains(ex.Errors, e => e.Contains("char.min") && e.Contains("base.maxHealth") && e.Contains(bad));
    }

    [Theory]
    [InlineData("critChance", "0.06", "1.5")]
    [InlineData("critChance", "0.06", "-1.5")]
    [InlineData("blockChance", "0.07", "1.01")]
    [InlineData("blockChance", "0.07", "-2")]
    [InlineData("critRating", "61", "-1")]
    [InlineData("blockRating", "72", "-0.5")]
    [InlineData("pierce", "0.08", "1.5")]
    [InlineData("pierce", "0.08", "-1.5")]
    [InlineData("powerPipChance", "0.09", "3")]
    [InlineData("powerPipChance", "0.09", "-1.2")]
    public void Rejects_base_chance_and_pierce_magnitudes_outside_minus_one_to_one(string field, string good, string bad)
    {
        var ex = Reject(Mutate($"\"{field}\": {good}", $"\"{field}\": {bad}"));
        Assert.Contains(ex.Errors, e => e.Contains("char.full") && e.Contains($"base.{field}") && e.Contains(bad));
    }

    [Theory]
    [InlineData("1.5")]
    [InlineData("-1.5")]
    public void Rejects_a_base_resist_value_outside_minus_one_to_one_naming_the_school(string bad)
    {
        var ex = Reject(Mutate("\"resist\": { \"ice\": 0.2 }", $"\"resist\": {{ \"ice\": {bad} }}"));
        Assert.Contains(ex.Errors, e => e.Contains("char.full") && e.Contains("resist") && e.Contains("ice") && e.Contains(bad));
    }

    [Fact]
    public void Rejects_an_unknown_base_resist_school_by_name()
    {
        var ex = Reject(Mutate("\"resist\": { \"ice\": 0.2 }", "\"resist\": { \"void\": 0.2 }"));
        Assert.Contains(ex.Errors, e => e.Contains("char.full") && e.Contains("base") && e.Contains("resist") && e.Contains("void"));
    }

    [Fact]
    public void Rejects_an_unknown_override_resist_school_by_name_even_though_overrides_are_not_range_checked()
    {
        var ex = Reject(Mutate("\"resist\": { \"fire\": 0.9 }", "\"resist\": { \"void\": 0.9 }"));
        Assert.Contains(ex.Errors, e => e.Contains("char.full") && e.Contains("overrides") && e.Contains("resist") && e.Contains("void"));
    }

    [Theory]
    [InlineData("1")]
    [InlineData("-1")]
    public void Accepts_base_modifiers_at_the_inclusive_bounds(string edge)
    {
        var json = Good
            .Replace("\"critChance\": 0.06", $"\"critChance\": {edge}")
            .Replace("\"blockChance\": 0.07", $"\"blockChance\": {edge}")
            .Replace("\"pierce\": 0.08", $"\"pierce\": {edge}")
            .Replace("\"powerPipChance\": 0.09", $"\"powerPipChance\": {edge}")
            .Replace("\"resist\": { \"ice\": 0.2 }", $"\"resist\": {{ \"ice\": {edge} }}");
        var b = ContentPackLoader.Load(json).CharacterById("char.full").Build;
        var v = double.Parse(edge);
        Assert.Equal(v, b.BaseCritChance);
        Assert.Equal(v, b.BaseBlockChance);
        Assert.Equal(v, b.BasePierce);
        Assert.Equal(v, b.BasePowerPipChance);
        Assert.Equal(v, b.BaseResist["ice"]);
    }

    [Fact]
    public void Does_not_range_check_base_maxHealth_upper_bound_or_base_accuracy_bonus()
    {
        var json = Mutate("\"maxHealth\": 200", "\"maxHealth\": 5000000").Replace("\"accuracyBonus\": 0.15", "\"accuracyBonus\": 7.5");
        var b = ContentPackLoader.Load(json).CharacterById("char.full").Build;
        Assert.Equal(5000000, b.BaseMaxHealth);
        Assert.Equal(7.5, b.BaseAccuracyBonus);
    }

    // ---- load-time hard invariants (rulings Q10 + Q14): impossible values only, never tuning values ----

    [Theory]
    [InlineData("0")]
    [InlineData("-2")]
    public void Rejects_a_character_level_below_one_naming_the_character(string bad)
    {
        var ex = Reject(Mutate("\"level\": 3", $"\"level\": {bad}"));
        Assert.Contains(ex.Errors, e => e.Contains("char.full") && e.Contains("level") && e.Contains(bad));
    }

    [Fact]
    public void Accepts_level_one_and_an_absent_level()
    {
        Assert.Equal(1, ContentPackLoader.Load(Mutate("\"level\": 3", "\"level\": 1")).CharacterById("char.full").Build.Level);
        Assert.Equal(1, ContentPackLoader.Load(Good).CharacterById("char.min").Build.Level);   // char.min has no level
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-5")]
    public void Rejects_an_override_maxHealth_below_one_naming_the_character(string bad)
    {
        var ex = Reject(Mutate("\"maxHealth\": 999", $"\"maxHealth\": {bad}"));
        Assert.Contains(ex.Errors, e => e.Contains("char.full") && e.Contains("overrides.maxHealth") && e.Contains(bad));
    }

    [Fact]
    public void Rejects_a_negative_base_startingPips_naming_the_character()
    {
        var ex = Reject(Mutate("\"startingPips\": 2,", "\"startingPips\": -1,"));
        Assert.Contains(ex.Errors, e => e.Contains("char.full") && e.Contains("base.startingPips") && e.Contains("-1"));
    }

    [Fact]
    public void Rejects_a_negative_override_startingPips_naming_the_character()
    {
        var ex = Reject(Mutate("\"startingPips\": 7,", "\"startingPips\": -1,"));
        Assert.Contains(ex.Errors, e => e.Contains("char.full") && e.Contains("overrides.startingPips") && e.Contains("-1"));
    }

    [Fact]
    public void Rejects_a_negative_base_startingPowerPips_naming_the_character()
    {
        var ex = Reject(Mutate("\"startingPowerPips\": 1,", "\"startingPowerPips\": -1,"));
        Assert.Contains(ex.Errors, e => e.Contains("char.full") && e.Contains("base.startingPowerPips") && e.Contains("-1"));
    }

    [Fact]
    public void Rejects_a_negative_override_startingPowerPips_naming_the_character()
    {
        var ex = Reject(Mutate("\"startingPowerPips\": 2,", "\"startingPowerPips\": -1,"));
        Assert.Contains(ex.Errors, e => e.Contains("char.full") && e.Contains("overrides.startingPowerPips") && e.Contains("-1"));
    }

    [Fact]
    public void Accepts_zero_pips_and_one_max_health_at_the_inclusive_bounds()
    {
        var json = Good
            .Replace("\"startingPips\": 2,", "\"startingPips\": 0,")
            .Replace("\"startingPowerPips\": 1,", "\"startingPowerPips\": 0,")
            .Replace("\"maxHealth\": 999", "\"maxHealth\": 1")
            .Replace("\"startingPips\": 7,", "\"startingPips\": 0,")
            .Replace("\"startingPowerPips\": 2,", "\"startingPowerPips\": 0,");
        var b = ContentPackLoader.Load(json).CharacterById("char.full").Build;
        Assert.Equal(0, b.BaseStartingPips);
        Assert.Equal(0, b.BaseStartingPowerPips);
        Assert.Equal(1, b.MaxHealthOverride);
        Assert.Equal(0, b.StartingPipsOverride);
        Assert.Equal(0, b.StartingPowerPipsOverride);
    }

    [Fact]
    public void Other_override_tuning_values_stay_unchecked_the_escape_hatch_is_not_narrowed()
    {
        // Good already carries out-of-range override tuning (critChance 2.0, blockChance -3, accuracyBonus 9.5 ...)
        // and loads: only maxHealth >= 1 and pips >= 0 are enforced on overrides.
        var o = ContentPackLoader.Load(Good).CharacterById("char.full").Build;
        Assert.Equal(2.0, o.CritChanceOverride);
        Assert.Equal(-3.0, o.BlockChanceOverride);
        Assert.Equal(9.5, o.AccuracyBonusOverride);
    }

    // ---- encounter failure modes ----

    private const string EncounterLine =
        "{ \"id\": \"enc.duel\", \"name\": \"Duel\", \"teamA\": [ { \"character\": \"char.full\", \"controller\": \"player\" } ], \"teamB\": [ { \"character\": \"char.min\", \"controller\": \"ai\" } ] }";

    [Fact]
    public void Rejects_an_encounter_missing_its_id()
    {
        var ex = Reject(Mutate("\"id\": \"enc.duel\", ", ""));
        Assert.Contains(ex.Errors, e => e.Contains("encounters[0]") && e.Contains("id") && e.Contains("missing"));
    }

    [Fact]
    public void Rejects_an_encounter_missing_its_name()
    {
        var ex = Reject(Mutate("\"name\": \"Duel\", ", ""));
        Assert.Contains(ex.Errors, e => e.Contains("enc.duel") && e.Contains("name") && e.Contains("missing"));
    }

    [Fact]
    public void Rejects_duplicate_encounter_ids()
    {
        var json = Mutate("\"encounters\": [", "\"encounters\": [ " + EncounterLine + ",");
        var ex = Reject(json);
        Assert.Contains(ex.Errors, e => e.Contains("duplicate") && e.Contains("encounter") && e.Contains("enc.duel"));
    }

    [Fact]
    public void Rejects_a_null_encounter_entry()
    {
        var ex = Reject(Mutate(EncounterLine, "null"));
        Assert.Contains(ex.Errors, e => e.Contains("encounters[0]") && e.Contains("null"));
    }

    [Theory]
    [InlineData("teamA")]
    [InlineData("teamB")]
    public void Rejects_an_encounter_missing_a_team(string team)
    {
        var line = team == "teamA"
            ? "\"teamA\": [ { \"character\": \"char.full\", \"controller\": \"player\" } ], "
            : ", \"teamB\": [ { \"character\": \"char.min\", \"controller\": \"ai\" } ]";
        var ex = Reject(Mutate(line, ""));
        Assert.Contains(ex.Errors, e => e.Contains("enc.duel") && e.Contains(team) && e.Contains("missing"));
    }

    [Theory]
    [InlineData("teamA")]
    [InlineData("teamB")]
    public void Rejects_an_encounter_with_an_empty_team(string team)
    {
        var from = team == "teamA"
            ? "\"teamA\": [ { \"character\": \"char.full\", \"controller\": \"player\" } ]"
            : "\"teamB\": [ { \"character\": \"char.min\", \"controller\": \"ai\" } ]";
        var ex = Reject(Mutate(from, $"\"{team}\": [ ]"));
        Assert.Contains(ex.Errors, e => e.Contains("enc.duel") && e.Contains(team) && e.Contains("at least one"));
    }

    [Fact]
    public void Rejects_a_null_slot_entry()
    {
        var ex = Reject(Mutate("{ \"character\": \"char.min\", \"controller\": \"ai\" }", "null"));
        Assert.Contains(ex.Errors, e => e.Contains("enc.duel") && e.Contains("teamB[0]") && e.Contains("null"));
    }

    [Fact]
    public void Rejects_a_slot_missing_its_character()
    {
        var ex = Reject(Mutate("{ \"character\": \"char.min\", \"controller\": \"ai\" }", "{ \"controller\": \"ai\" }"));
        Assert.Contains(ex.Errors, e => e.Contains("enc.duel") && e.Contains("teamB[0]") && e.Contains("character") && e.Contains("missing"));
    }

    [Fact]
    public void Rejects_a_slot_with_an_unknown_character_naming_the_encounter_and_the_character()
    {
        var ex = Reject(Mutate("\"character\": \"char.min\"", "\"character\": \"char.ghost\""));
        Assert.Contains(ex.Errors, e => e.Contains("enc.duel") && e.Contains("teamB[0]") && e.Contains("char.ghost"));
    }

    [Fact]
    public void Rejects_a_slot_missing_its_controller()
    {
        var ex = Reject(Mutate("{ \"character\": \"char.min\", \"controller\": \"ai\" }", "{ \"character\": \"char.min\" }"));
        Assert.Contains(ex.Errors, e => e.Contains("enc.duel") && e.Contains("teamB[0]") && e.Contains("controller") && e.Contains("missing"));
    }

    [Fact]
    public void Rejects_an_unknown_controller_kind_naming_the_encounter_and_the_kind()
    {
        var ex = Reject(Mutate("\"controller\": \"ai\"", "\"controller\": \"spectator\""));
        Assert.Contains(ex.Errors, e => e.Contains("enc.duel") && e.Contains("teamB[0]") && e.Contains("controller") && e.Contains("spectator"));
    }

    [Fact]
    public void Collects_every_encounter_problem_in_one_pass()
    {
        var json = Mutate(EncounterLine,
            "{ \"id\": \"enc.duel\", \"name\": \"Duel\", \"teamA\": [ ], \"teamB\": [ { \"character\": \"char.ghost\", \"controller\": \"bot\" } ] }");
        var ex = Reject(json);
        Assert.Contains(ex.Errors, e => e.Contains("teamA") && e.Contains("at least one"));
        Assert.Contains(ex.Errors, e => e.Contains("char.ghost"));
        Assert.Contains(ex.Errors, e => e.Contains("bot"));
    }

    // ---- deliberately lenient (documented, banked) ----

    [Theory]
    [InlineData("player", "player")]
    [InlineData("ai", "ai")]
    [InlineData("ai", "player")]
    [InlineData("player", "ai")]
    public void Does_not_constrain_the_ai_player_mix(string a, string b)
    {
        Assert.Contains(EncounterLine, Good);   // (player, ai) reproduces the template, so no NotEqual guard here
        var json = Good.Replace(EncounterLine,
            $"{{ \"id\": \"enc.duel\", \"name\": \"Duel\", \"teamA\": [ {{ \"character\": \"char.full\", \"controller\": \"{a}\" }} ], \"teamB\": [ {{ \"character\": \"char.min\", \"controller\": \"{b}\" }} ] }}");
        var enc = ContentPackLoader.Load(json).EncounterById("enc.duel");
        Assert.Equal(a == "ai" ? ControllerKind.Ai : ControllerKind.Player, Assert.Single(enc.TeamA).Controller);
        Assert.Equal(b == "ai" ? ControllerKind.Ai : ControllerKind.Player, Assert.Single(enc.TeamB).Controller);
    }

    [Fact]
    public void Does_not_reject_a_character_id_repeated_across_slots_or_sides()
    {
        var json = Mutate("\"teamB\": [ { \"character\": \"char.min\", \"controller\": \"ai\" } ]",
            "\"teamB\": [ { \"character\": \"char.full\", \"controller\": \"ai\" }, { \"character\": \"char.full\", \"controller\": \"ai\" } ]");
        var enc = ContentPackLoader.Load(json).EncounterById("enc.duel");
        Assert.Equal(2, enc.TeamB.Count);
        Assert.All(enc.TeamB, s => Assert.Equal("char.full", s.CharacterId));
        Assert.Equal("char.full", enc.TeamA[0].CharacterId);   // and it also stands on the other side
    }

    // ---- Disallow / shape errors never leak a raw exception ----

    [Theory]
    [InlineData("\"name\": \"Minimal Mage\"", "\"name\": \"Minimal Mage\", \"rank\": 9", "rank")]                    // character level
    [InlineData("\"maxHealth\": 120", "\"maxHealth\": 120, \"max_health\": 9", "max_health")]                       // base level
    [InlineData("\"maxHealth\": 999", "\"maxHealth\": 999, \"mana\": 9", "mana")]                                   // overrides level
    [InlineData("\"name\": \"Duel\"", "\"name\": \"Duel\", \"difficulty\": 3", "difficulty")]                       // encounter level
    [InlineData("\"controller\": \"ai\"", "\"controller\": \"ai\", \"team\": 3", "team")]                           // slot level
    public void Rejects_an_unknown_json_field_inside_characters_or_encounters(string from, string to, string field)
    {
        var ex = Reject(Mutate(from, to));
        Assert.Contains(ex.Errors, e => e.Contains(field));
    }

    [Fact]
    public void A_wrongly_typed_team_is_reported_as_a_validation_error_not_a_raw_json_exception()
    {
        var ex = Reject(Mutate("\"teamA\": [ { \"character\": \"char.full\", \"controller\": \"player\" } ]", "\"teamA\": \"char.full\""));
        Assert.NotEmpty(ex.Errors);
    }

    // ---- the packs that predate Phase 4 still load exactly as before ----

    [Fact]
    public void A_pack_with_no_characters_or_encounters_keys_loads_as_in_phase_three()
    {
        var pack = ContentPackLoader.Load(ContentPackLoaderTests.TinyPack);
        Assert.Empty(pack.Characters);
        Assert.Empty(pack.Encounters);
    }
}
