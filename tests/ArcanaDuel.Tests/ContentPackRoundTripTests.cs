using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// Save/load of the pack DEFINITION (incl. characters and encounters): <c>pack -> Serialize -> Load</c>
/// must reproduce the pack structurally. Live mid-duel state is out of scope (Q13). Equality is
/// <see cref="ContentPackStructuralAssert"/>, never record <c>.Equals</c>.
/// </summary>
public class ContentPackRoundTripTests
{
    private static ContentPack RoundTrip(ContentPack pack) => ContentPackLoader.Load(ContentPackWriter.Serialize(pack));

    // ---- the comparer must be able to FAIL (non-vacuous), one perturbation per kind ----

    [Theory]
    [InlineData("\"controller\": \"ai\"", "\"controller\": \"player\"")]            // encounter slot controller
    [InlineData("\"character\": \"char.full\", \"controller\": \"player\"", "\"character\": \"char.min\", \"controller\": \"player\"")] // slot character ref
    [InlineData("\"gear\": [\"gear.full\", \"gear.bare\"]", "\"gear\": [\"gear.bare\", \"gear.full\"]")]  // gear order on a character
    [InlineData("\"maxHealth\": 999", "\"maxHealth\": 998")]                                                  // override value
    [InlineData("\"resist\": { \"fire\": 0.9 }", "\"resist\": { \"fire\": 0.8 }")]                          // override resist
    [InlineData("\"resist\": { \"ice\": 0.2 }", "\"resist\": { \"ice\": 0.25 }")]                           // base resist
    [InlineData("\"copies\": 2", "\"copies\": 3")]                                                            // deck card copies
    [InlineData("\"critChance\": 0.05 }", "\"critChance\": 0.06 }")]                                          // gear modifier
    [InlineData("\"critRating\": 61", "\"critRating\": 62")]                                                // a rating of the base
    [InlineData("\"blockRating\": 72", "\"blockRating\": 73")]
    [InlineData("\"name\": \"Duel\"", "\"name\": \"Duel II\"")]                                               // encounter name
    public void The_structural_comparer_detects_a_single_perturbed_value(string from, string to)
    {
        var original = ContentPackLoader.Load(ContentPackCharacterEncounterTests.Good);
        Assert.Contains(from, ContentPackCharacterEncounterTests.Good);
        var perturbed = ContentPackLoader.Load(ContentPackCharacterEncounterTests.Good.Replace(from, to));
        Assert.ThrowsAny<Exception>(() => ContentPackStructuralAssert.AssertEqual(original, perturbed));
    }

    [Fact]
    public void The_structural_comparer_detects_a_team_order_swap_and_a_changed_level_and_dropped_overrides()
    {
        const string twoSlots =
            "\"teamA\": [ { \"character\": \"char.min\", \"controller\": \"ai\" }, { \"character\": \"char.full\", \"controller\": \"player\" } ]";
        const string swapped =
            "\"teamA\": [ { \"character\": \"char.full\", \"controller\": \"player\" }, { \"character\": \"char.min\", \"controller\": \"ai\" } ]";
        var good = ContentPackCharacterEncounterTests.Good;
        var oneSlot = "\"teamA\": [ { \"character\": \"char.full\", \"controller\": \"player\" } ]";
        var ab = ContentPackLoader.Load(good.Replace(oneSlot, twoSlots));
        var ba = ContentPackLoader.Load(good.Replace(oneSlot, swapped));
        ContentPackStructuralAssert.AssertEqual(ab, ab);   // satisfiable
        Assert.ThrowsAny<Exception>(() => ContentPackStructuralAssert.AssertEqual(ab, ba));

        var original = ContentPackLoader.Load(good);
        var level = ContentPackLoader.Load(good.Replace("\"level\": 3", "\"level\": 4"));
        Assert.ThrowsAny<Exception>(() => ContentPackStructuralAssert.AssertEqual(original, level));

        // override present vs absent (null vs empty is a real difference too)
        var noOverrideResist = ContentPackLoader.Load(good.Replace(", \"resist\": { \"fire\": 0.9 }", ""));
        Assert.ThrowsAny<Exception>(() => ContentPackStructuralAssert.AssertEqual(original, noOverrideResist));
    }

    // ---- round trips ----

    [Fact]
    public void A_pack_with_every_kind_round_trips_identically()
    {
        var original = ContentPackLoader.Load(ContentPackCharacterEncounterTests.Good);
        var again = RoundTrip(original);
        ContentPackStructuralAssert.AssertEqual(original, again);

        // spot-check the pieces most likely to be dropped, independent of the comparer
        var enc = again.EncounterById("enc.duel");
        Assert.Equal(new EncounterSlot("char.full", ControllerKind.Player), Assert.Single(enc.TeamA));
        Assert.Equal(new EncounterSlot("char.min", ControllerKind.Ai), Assert.Single(enc.TeamB));
        var full = again.CharacterById("char.full").Build;
        Assert.Equal(new[] { "gear.full", "gear.bare" }, full.Gear.Select(g => g.Id));
        Assert.Equal("deck.fire", full.Deck!.Id);
        Assert.Equal(999, full.MaxHealthOverride);
        Assert.Equal(-3.0, full.BlockChanceOverride);        // unclamped overrides survive
        Assert.Null(again.CharacterById("char.min").Build.ResistOverride);
        Assert.Null(again.CharacterById("char.min").Build.Deck);
    }

    [Fact]
    public void The_shipped_starter_pack_round_trips_identically()
    {
        var original = SampleContent.StarterPack;
        ContentPackStructuralAssert.AssertEqual(original, RoundTrip(original));
    }

    [Fact]
    public void The_starter_pack_covers_every_effect_type_and_target_mode_so_the_effect_reversal_is_fully_exercised()
    {
        // Guard: if a future effect type is added to the starter pack's spells, this still holds; if the pack
        // ever stops using one of these, the round trip above would silently stop covering that arm.
        var effects = SampleContent.StarterPack.Spells.SelectMany(s => s.Effects).Select(e => e.GetType()).ToHashSet();
        foreach (var t in new[]
        {
            typeof(DamageEffect), typeof(HealEffect), typeof(BladeEffect), typeof(WeaknessEffect), typeof(ShieldEffect),
            typeof(TrapEffect), typeof(DotEffect), typeof(HotEffect), typeof(AuraEffect), typeof(DispelEffect), typeof(StunEffect),
            typeof(SummonEffect), typeof(SacrificeEffect), typeof(RestartMinionEffect), typeof(BorrowEffect), typeof(SwapAllEffect),
            typeof(PactEffect), typeof(ThreatEffect), typeof(BeguileEffect), typeof(ConfuseEffect), typeof(GuardianEffect), typeof(ShapeEffect),
            typeof(SwapEffect), typeof(TradeEffect),
        })
            Assert.Contains(t, effects);
        Assert.Equal(10, SampleContent.StarterPack.Spells.Select(s => s.Mode).Distinct().Count());   // singleEnemy, allEnemies, selfOrAlly, self, allAllies, ownMinion, enemyMinion, selectedEnemies, otherAlly, selectedAllies
        Assert.Contains(SampleContent.StarterPack.Spells.SelectMany(s => s.CasterEffects), e => e is AbsorbToBladeEffect);
        Assert.Contains(SampleContent.StarterPack.Spells.SelectMany(s => s.CasterEffects), e => e is ActivateEffect);
        Assert.Contains(SampleContent.StarterPack.Spells.SelectMany(s => s.Effects).OfType<DamageEffect>(), d => d.IsRange);
        Assert.Contains(SampleContent.StarterPack.Spells.SelectMany(s => s.Effects).OfType<BladeEffect>(), b => b.Schools is { Count: > 0 });
        Assert.Contains(SampleContent.StarterPack.Spells.SelectMany(s => s.Effects).OfType<BladeEffect>(), b => b.Schools is null);
        Assert.Contains(SampleContent.StarterPack.Spells.SelectMany(s => s.Effects).OfType<DispelEffect>(), d => d.Kind == DispelKind.Charm);

        // The shipped pack has no ward dispel since the borrowed-number swap (Loosened Grip removes a charm), so the Ward arm of the
        // reversal is round-tripped on a pack built here.
        var wardPack = ContentPackLoader.Load(ContentPackLoaderTests.TinyPack.Replace(
            "{ \"type\": \"damage\", \"amount\": 42 }", "{ \"type\": \"dispel\", \"kind\": \"ward\" }"));
        var wardAgain = RoundTrip(wardPack);
        Assert.Equal(DispelKind.Ward, Assert.IsType<DispelEffect>(Assert.Single(wardAgain.Spell("fire.zap").Effects)).Kind);
        ContentPackStructuralAssert.AssertEqual(wardPack, wardAgain);
    }

    [Fact]
    public void A_pack_with_no_gear_decks_characters_or_encounters_round_trips()
    {
        var original = ContentPackLoader.Load(ContentPackLoaderTests.TinyPack);
        var again = RoundTrip(original);
        ContentPackStructuralAssert.AssertEqual(original, again);
        Assert.Empty(again.Characters);
        Assert.Empty(again.Encounters);
    }

    [Fact]
    public void A_multi_per_side_encounter_pack_round_trips_with_slot_order_and_repeated_characters()
    {
        var original = ContentPackLoader.Load(EncounterBuilderTests.PackJson);
        var again = RoundTrip(original);
        ContentPackStructuralAssert.AssertEqual(original, again);
        Assert.Equal(
            new[] { new EncounterSlot("char.hero", ControllerKind.Player), new EncounterSlot("char.hero", ControllerKind.Player) },
            again.EncounterById("enc.twins").TeamA);
        Assert.Equal(
            new[] { new EncounterSlot("char.third", ControllerKind.Ai), new EncounterSlot("char.dummy", ControllerKind.Ai) },
            again.EncounterById("enc.2v2").TeamB);
    }

    [Fact]
    public void Serialization_is_stable_serializing_the_reloaded_pack_gives_the_same_text()
    {
        var first = ContentPackWriter.Serialize(ContentPackLoader.Load(ContentPackCharacterEncounterTests.Good));
        var second = ContentPackWriter.Serialize(ContentPackLoader.Load(first));
        Assert.Equal(first, second);
    }

    [Fact]
    public void Serialized_output_reloads_with_zero_validation_errors_for_both_packs()
    {
        foreach (var pack in new[] { SampleContent.StarterPack, ContentPackLoader.Load(ContentPackCharacterEncounterTests.Good) })
        {
            var json = ContentPackWriter.Serialize(pack);
            var ex = Record.Exception(() => ContentPackLoader.Load(json));   // would be a ContentValidationException listing every error
            Assert.Null(ex);
        }
    }

    [Fact]
    public void Output_is_camelCase_indented_and_omits_nulls()
    {
        var json = ContentPackWriter.Serialize(ContentPackLoader.Load(ContentPackCharacterEncounterTests.Good));
        Assert.Contains("\"pipCost\": 2", json);
        Assert.Contains("\"healthPerLevel\": 50", json);
        Assert.Contains("\"teamA\"", json);
        Assert.Contains("\"controller\": \"player\"", json);
        Assert.Contains("\"targetMode\": \"singleEnemy\"", json);
        Assert.Contains("\n", json);                      // indented
        Assert.DoesNotContain("null", json);              // WhenWritingNull
        Assert.DoesNotContain("\"Id\"", json);            // no PascalCase leaked
        Assert.Contains("\"fire\": 0.9", json);          // resist keys (school ids) are data, not renamed
    }

    [Fact]
    public void The_resolved_pack_drives_the_same_duel_before_and_after_a_round_trip()
    {
        // Behavioural equivalence: not just equal-looking data, but an identical engine result.
        (int Rounds, string Winner, int HeroHealth, int DeckedHealth) Play(ContentPack pack)
        {
            var (state, controllers) = EncounterBuilder.Build(pack, pack.EncounterById("enc.bots"));
            var outcome = new DuelEngine(ScriptedRandom.AlwaysHit).Run(state, controllers);
            return (outcome.Rounds, ReferenceEquals(outcome.Winner, state.TeamA) ? "A" : "B", state.TeamA[0].Health, state.TeamB[0].Health);
        }

        var original = ContentPackLoader.Load(EncounterBuilderTests.PackJson);
        Assert.Equal(Play(original), Play(RoundTrip(original)));
        Assert.Equal("B", Play(original).Winner);   // and the scenario is a real decision, not a draw
    }

    [Fact]
    public void SaveFile_and_LoadFile_round_trip_through_disk_as_BOM_free_utf8()
    {
        var path = Path.Combine(Path.GetTempPath(), $"arcanaduel-roundtrip-{Guid.NewGuid():N}.json");
        try
        {
            var original = ContentPackLoader.Load(ContentPackCharacterEncounterTests.Good);
            ContentPackWriter.SaveFile(original, path);
            var bytes = File.ReadAllBytes(path);
            Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF, "unexpected UTF-8 BOM");
            ContentPackStructuralAssert.AssertEqual(original, ContentPackLoader.LoadFile(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Serialize_rejects_a_null_pack()
    {
        Assert.Throws<ArgumentNullException>(() => ContentPackWriter.Serialize(null!));
    }

    // ---- W2 (Phase C): the new fields survive serialize -> load, and the writer omits what is default --------

    private const string W2Pack = """
        {
          "id": "w2", "name": "W2 Pack", "provenance": "original-authored",
          "schools": [ { "id": "fire", "name": "Fire" }, { "id": "ice", "name": "Ice" } ],
          "spells": [
            { "id": "fire.range", "name": "Range", "school": "fire", "pipCost": 1, "accuracy": 0.8, "targetMode": "singleEnemy",
              "effects": [ { "type": "damage", "min": 40, "max": 60 } ] },
            { "id": "fire.fixed", "name": "Fixed", "school": "fire", "pipCost": 1, "accuracy": 0.8, "targetMode": "allEnemies",
              "effects": [ { "type": "damage", "amount": 50 } ] },
            { "id": "fire.blade-s", "name": "Blade S", "school": "fire", "pipCost": 0, "accuracy": 1, "targetMode": "allAllies",
              "effects": [ { "type": "blade", "percent": 0.35, "schools": [ "fire", "ice" ] } ] },
            { "id": "fire.blade-u", "name": "Blade U", "school": "fire", "pipCost": 0, "accuracy": 1, "targetMode": "self",
              "effects": [ { "type": "blade", "percent": 0.25 } ] },
            { "id": "ice.weak", "name": "Weak", "school": "ice", "pipCost": 0, "accuracy": 1, "targetMode": "singleEnemy",
              "effects": [ { "type": "weakness", "percent": 0.3, "schools": [ "ice" ] } ] },
            { "id": "ice.shield", "name": "Shield", "school": "ice", "pipCost": 0, "accuracy": 1, "targetMode": "selfOrAlly",
              "effects": [ { "type": "shield", "percent": 0.5, "schools": [ "fire" ] } ] },
            { "id": "ice.trap", "name": "Trap", "school": "ice", "pipCost": 0, "accuracy": 1, "targetMode": "singleEnemy",
              "effects": [ { "type": "trap", "percent": 0.4, "schools": [ "ice", "fire" ] } ] }
          ]
        }
        """;

    [Fact]
    public void The_new_fields_load_round_trip_losslessly_and_keep_universal_distinct_from_school_listed()
    {
        var original = ContentPackLoader.Load(W2Pack);
        var d = Assert.IsType<DamageEffect>(Assert.Single(original.Spell("fire.range").Effects));
        Assert.Equal((40, 60, true), (d.Min, d.Max, d.IsRange));
        Assert.False(Assert.IsType<DamageEffect>(Assert.Single(original.Spell("fire.fixed").Effects)).IsRange);
        Assert.Equal(TargetMode.AllAllies, original.Spell("fire.blade-s").Mode);
        Assert.Equal(TargetMode.Self, original.Spell("fire.blade-u").Mode);

        var again = RoundTrip(original);
        ContentPackStructuralAssert.AssertEqual(original, again);
        Assert.Equal(new[] { "fire", "ice" }, Assert.IsType<BladeEffect>(Assert.Single(again.Spell("fire.blade-s").Effects)).Schools);
        Assert.Null(Assert.IsType<BladeEffect>(Assert.Single(again.Spell("fire.blade-u").Effects)).Schools);   // universal stays null
        Assert.Equal(new[] { "ice" }, Assert.IsType<WeaknessEffect>(Assert.Single(again.Spell("ice.weak").Effects)).Schools);
        Assert.Equal(new[] { "fire" }, Assert.IsType<ShieldEffect>(Assert.Single(again.Spell("ice.shield").Effects)).Schools);
        Assert.Equal(new[] { "ice", "fire" }, Assert.IsType<TrapEffect>(Assert.Single(again.Spell("ice.trap").Effects)).Schools);   // order kept
        Assert.Equal(TargetMode.AllAllies, again.Spell("fire.blade-s").Mode);
        Assert.Equal(TargetMode.Self, again.Spell("fire.blade-u").Mode);
    }

    [Fact]
    public void The_writer_emits_min_max_only_for_a_range_and_schools_only_when_present()
    {
        using var doc = System.Text.Json.JsonDocument.Parse(ContentPackWriter.Serialize(ContentPackLoader.Load(W2Pack)));
        System.Text.Json.JsonElement Effect(string id) =>
            doc.RootElement.GetProperty("spells").EnumerateArray().First(s => s.GetProperty("id").GetString() == id)
               .GetProperty("effects")[0];

        var range = Effect("fire.range");
        Assert.Equal(40, range.GetProperty("min").GetInt32());
        Assert.Equal(60, range.GetProperty("max").GetInt32());
        Assert.False(range.TryGetProperty("amount", out _));

        var fixedFx = Effect("fire.fixed");
        Assert.Equal(50, fixedFx.GetProperty("amount").GetInt32());
        Assert.False(fixedFx.TryGetProperty("min", out _) || fixedFx.TryGetProperty("max", out _));

        Assert.Equal(2, Effect("fire.blade-s").GetProperty("schools").GetArrayLength());
        Assert.False(Effect("fire.blade-u").TryGetProperty("schools", out _));   // universal: no key

        var modes = doc.RootElement.GetProperty("spells").EnumerateArray()
            .ToDictionary(s => s.GetProperty("id").GetString()!, s => s.GetProperty("targetMode").GetString());
        Assert.Equal("allAllies", modes["fire.blade-s"]);
        Assert.Equal("self", modes["fire.blade-u"]);
    }

    [Fact]
    public void An_old_pack_without_the_new_fields_still_loads_unchanged_and_an_empty_schools_list_means_universal()
    {
        // Back-compat: no min/max/schools anywhere (the tiny pack) loads; `"schools": []` is read as universal.
        var tiny = ContentPackLoader.Load(ContentPackLoaderTests.TinyPack);
        Assert.Equal(new DamageEffect(42), Assert.Single(tiny.Spell("fire.zap").Effects));
        var empty = ContentPackLoader.Load(W2Pack.Replace("\"schools\": [ \"ice\" ] }", "\"schools\": [] }"));
        Assert.Null(Assert.IsType<WeaknessEffect>(Assert.Single(empty.Spell("ice.weak").Effects)).Schools);
    }
}
