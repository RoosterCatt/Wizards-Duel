using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// The three card fields added for the level 50 cards (docs/cards50-spec.md section 1): <c>drain</c> on a damage effect,
/// <c>casterEffects</c> on a spell and <c>maxCopies</c> on a spell. One negative test per validator rule (each mutates the
/// known-good tiny pack and names the offending record), the mapping, and a lossless round trip.
/// </summary>
public class ContentPackCardFieldTests
{
    private static readonly string Good = ContentPackLoaderTests.TinyPack;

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

    private const string ZapDamage = "{ \"type\": \"damage\", \"amount\": 42 }";

    // A shield on the caster after the hit: the shape every golem card uses.
    private const string CasterShield = "{ \"type\": \"shield\", \"percent\": 0.7, \"schools\": [\"fire\"] }";

    private static string ZapWith(string effectsExtra = "", string spellExtra = "") =>
        Mutate("\"targetMode\": \"singleEnemy\", \"effects\": [ " + ZapDamage + " ]",
               "\"targetMode\": \"singleEnemy\", " + spellExtra + "\"effects\": [ " + ZapDamage.Replace(" }", effectsExtra + " }") + " ]");

    // ---- control: the same templates, with the new fields valid, load ----

    [Fact]
    public void Control_the_new_fields_in_range_load_and_map()
    {
        var json = Mutate("\"targetMode\": \"singleEnemy\", \"effects\": [ " + ZapDamage + " ]",
            "\"targetMode\": \"singleEnemy\", \"maxCopies\": 1, \"casterEffects\": [ " + CasterShield
            + " ], \"effects\": [ { \"type\": \"damage\", \"amount\": 42, \"drain\": 0.5 } ]");
        var zap = ContentPackLoader.Load(json).Spell("fire.zap");

        Assert.Equal(0.5, Assert.IsType<DamageEffect>(Assert.Single(zap.Effects)).DrainPercent);
        Assert.Equal(1, zap.MaxCopies);
        var shield = Assert.IsType<ShieldEffect>(Assert.Single(zap.CasterEffects));
        Assert.Equal(0.7, shield.Percent);
        Assert.Equal(new[] { "fire" }, shield.Schools);

        // The other spell has none of the three: defaults.
        var surge = ContentPackLoader.Load(json).Spell("fire.surge");
        Assert.Equal(0.0, Assert.IsType<DamageEffect>(surge.Effects[0]).DrainPercent);
        Assert.Null(surge.MaxCopies);
        Assert.Empty(surge.CasterEffects);
    }

    [Fact]
    public void A_drain_of_exactly_one_loads_and_a_ranged_damage_can_drain()
    {
        var one = ContentPackLoader.Load(ZapWith(", \"drain\": 1")).Spell("fire.zap");
        Assert.Equal(1.0, Assert.IsType<DamageEffect>(one.Effects[0]).DrainPercent);

        var ranged = ContentPackLoader.Load(Mutate(ZapDamage, "{ \"type\": \"damage\", \"min\": 100, \"max\": 140, \"drain\": 0.5 }"))
            .Spell("fire.zap");
        var d = Assert.IsType<DamageEffect>(ranged.Effects[0]);
        Assert.True(d.IsRange);
        Assert.Equal(0.5, d.DrainPercent);
    }

    // ---- drain ----

    [Theory]
    [InlineData("0")]
    [InlineData("-0.5")]
    [InlineData("1.5")]
    public void Rejects_a_drain_that_is_not_above_zero_and_at_most_one_naming_the_spell(string drain)
    {
        var ex = Reject(ZapWith($", \"drain\": {drain}"));
        Assert.Contains(ex.Errors, e => e.Contains("fire.zap") && e.Contains("effects[0]") && e.Contains("drain")
                                        && e.Contains("above 0") && e.Contains(drain));
    }

    [Fact]
    public void Rejects_a_drain_on_an_effect_that_is_not_damage_naming_the_spell()
    {
        var ex = Reject(Mutate(ZapDamage, "{ \"type\": \"heal\", \"amount\": 42, \"drain\": 0.5 }"));
        Assert.Contains(ex.Errors, e => e.Contains("fire.zap") && e.Contains("drain") && e.Contains("not valid for effect type 'heal'"));
    }

    // ---- casterEffects ----

    [Fact]
    public void Rejects_an_empty_casterEffects_naming_the_spell()
    {
        var ex = Reject(ZapWith(spellExtra: "\"casterEffects\": [], "));
        Assert.Contains(ex.Errors, e => e.Contains("fire.zap") && e.Contains("casterEffects") && e.Contains("at least one effect"));
    }

    [Theory]
    [InlineData("{ \"type\": \"damage\", \"amount\": 5 }", "damage")]
    [InlineData("{ \"type\": \"dot\", \"perTick\": 5, \"ticks\": 2 }", "dot")]
    [InlineData("{ \"type\": \"reshuffle\" }", "reshuffle")]
    public void Rejects_damage_dot_and_reshuffle_in_casterEffects_naming_the_spell_and_the_effect(string effect, string type)
    {
        var ex = Reject(ZapWith(spellExtra: $"\"casterEffects\": [ {effect} ], "));
        Assert.Contains(ex.Errors, e => e.Contains("fire.zap") && e.Contains("casterEffects[0]")
                                        && e.Contains($"'{type}'") && e.Contains("not allowed"));
    }

    [Fact]
    public void Validates_casterEffects_like_effects_a_missing_field_and_an_unknown_school_name_the_spell_and_the_index()
    {
        var ex = Reject(ZapWith(spellExtra: "\"casterEffects\": [ { \"type\": \"shield\" }, { \"type\": \"shield\", \"percent\": 0.5, \"schools\": [\"nowhere\"] } ], "));
        Assert.Contains(ex.Errors, e => e.Contains("'fire.zap' casterEffects[0]") && e.Contains("missing required field 'percent'"));
        Assert.Contains(ex.Errors, e => e.Contains("'fire.zap' casterEffects[1]") && e.Contains("unknown school 'nowhere'"));
    }

    // ---- maxCopies ----

    [Theory]
    [InlineData("0")]
    [InlineData("-2")]
    public void Rejects_a_maxCopies_below_one_naming_the_spell(string value)
    {
        var ex = Reject(ZapWith(spellExtra: $"\"maxCopies\": {value}, "));
        Assert.Contains(ex.Errors, e => e.Contains("fire.zap") && e.Contains("maxCopies") && e.Contains(">= 1") && e.Contains(value));
    }

    private static string DeckPack(string mainCopies, string sideCopies) => """
        {
          "id": "deckpack", "name": "Deck Pack", "provenance": "original-authored",
          "schools": [ { "id": "fire", "name": "Fire" } ],
          "spells": [
            { "id": "fire.solo", "name": "Solo", "school": "fire", "pipCost": 1, "accuracy": 1, "targetMode": "singleEnemy", "maxCopies": 1, "effects": [ { "type": "damage", "amount": 1 } ] },
            { "id": "fire.plain", "name": "Plain", "school": "fire", "pipCost": 1, "accuracy": 1, "targetMode": "singleEnemy", "effects": [ { "type": "damage", "amount": 1 } ] }
          ],
          "decks": [
            { "id": "deck.a", "name": "A", "school": "fire",
              "cards": [ { "spell": "fire.solo", "copies": __MAIN__ }, { "spell": "fire.plain", "copies": 3 } ],
              "sideDeck": [ { "spell": "fire.solo", "copies": __SIDE__ } ] }
          ]
        }
        """.Replace("__MAIN__", mainCopies).Replace("__SIDE__", sideCopies);

    [Fact]
    public void Rejects_a_main_deck_with_more_copies_of_a_card_than_the_cards_own_maxCopies_naming_the_deck_and_the_spell()
    {
        var ex = Reject(DeckPack("2", "1"));
        Assert.Contains(ex.Errors, e => e.Contains("deck 'deck.a'") && e.Contains("fire.solo") && e.Contains("2 copies") && e.Contains("maxCopies is 1"));
    }

    [Fact]
    public void The_cards_maxCopies_binds_across_split_entries_and_beats_a_roomier_deck_limit_but_not_the_side_deck()
    {
        // Control: one copy in the main deck passes, and a side deck with three of the same card is not checked (limit 5 total).
        var ok = ContentPackLoader.Load(DeckPack("1", "3"));
        Assert.Equal(1, ok.Spell("fire.solo").MaxCopies);
        Assert.Equal(3, Assert.Single(ok.DeckById("deck.a").SideCards).Copies);

        // Two entries of one card add up, even with a deck limit of 3.
        var split = DeckPack("1", "1").Replace("{ \"spell\": \"fire.plain\", \"copies\": 3 }",
            "{ \"spell\": \"fire.solo\", \"copies\": 1 }");
        var ex = Reject(split);
        Assert.Contains(ex.Errors, e => e.Contains("deck 'deck.a'") && e.Contains("fire.solo") && e.Contains("2 copies") && e.Contains("maxCopies is 1"));
    }

    // ---- lossless round trip ----

    private static ContentPack CardFieldPack() => ContentPackLoader.Load(Mutate(
        "\"effects\": [ " + ZapDamage + " ]",
        "\"maxCopies\": 1, \"casterEffects\": [ " + CasterShield + ", { \"type\": \"blade\", \"percent\": 0.2 } ], "
        + "\"effects\": [ { \"type\": \"damage\", \"min\": 100, \"max\": 140, \"drain\": 0.5 }, { \"type\": \"damage\", \"amount\": 7 } ]"));

    [Fact]
    public void The_new_fields_survive_pack_to_json_to_pack_structurally_identical()
    {
        var original = CardFieldPack();
        var json = ContentPackWriter.Serialize(original);
        var again = ContentPackLoader.Load(json);
        ContentPackStructuralAssert.AssertEqual(original, again);

        // Independent of the comparer.
        var zap = again.Spell("fire.zap");
        Assert.Equal(1, zap.MaxCopies);
        Assert.Equal(2, zap.CasterEffects.Count);
        Assert.Equal(new[] { "fire" }, Assert.IsType<ShieldEffect>(zap.CasterEffects[0]).Schools);
        Assert.IsType<BladeEffect>(zap.CasterEffects[1]);
        var ranged = Assert.IsType<DamageEffect>(zap.Effects[0]);
        Assert.Equal((100, 140, 0.5), (ranged.Min, ranged.Max, ranged.DrainPercent));
        Assert.Equal(0.0, Assert.IsType<DamageEffect>(zap.Effects[1]).DrainPercent);
    }

    [Fact]
    public void The_writer_emits_each_new_field_only_when_it_is_meaningful()
    {
        // A pack with none of them writes none of them (the tiny pack, spells and all).
        var plain = ContentPackWriter.Serialize(ContentPackLoader.Load(Good));
        Assert.DoesNotContain("drain", plain);
        Assert.DoesNotContain("casterEffects", plain);
        Assert.DoesNotContain("maxCopies", plain);

        // A pack with all three writes each, and drain only on the effect that has one (1 of 2 damage effects).
        var json = ContentPackWriter.Serialize(CardFieldPack());
        Assert.Contains("\"drain\": 0.5", json);
        Assert.Equal(1, CountOf(json, "\"drain\""));
        Assert.Equal(1, CountOf(json, "\"casterEffects\""));
        Assert.Equal(1, CountOf(json, "\"maxCopies\""));
        Assert.Contains("\"maxCopies\": 1", json);
    }

    [Fact]
    public void Serializing_the_reloaded_card_field_pack_gives_the_same_text()
    {
        var first = ContentPackWriter.Serialize(CardFieldPack());
        Assert.Equal(first, ContentPackWriter.Serialize(ContentPackLoader.Load(first)));
    }

    [Fact]
    public void The_structural_comparer_detects_a_changed_drain_casterEffect_or_maxCopies()
    {
        var original = CardFieldPack();
        void Differs(string from, string to)
        {
            var json = ContentPackWriter.Serialize(original);
            Assert.Contains(from, json);
            Assert.ThrowsAny<Exception>(() => ContentPackStructuralAssert.AssertEqual(original, ContentPackLoader.Load(json.Replace(from, to))));
        }

        Differs("\"drain\": 0.5", "\"drain\": 0.4");
        Differs("\"maxCopies\": 1", "\"maxCopies\": 2");
        Differs("\"percent\": 0.7", "\"percent\": 0.6");   // a caster effect's value
        var dropped = System.Text.RegularExpressions.Regex.Replace(ContentPackWriter.Serialize(original), @",\s*""maxCopies"": 1", "");
        Assert.DoesNotContain("maxCopies", dropped);
        Assert.ThrowsAny<Exception>(() => ContentPackStructuralAssert.AssertEqual(original, ContentPackLoader.Load(dropped)));   // dropped maxCopies
    }

    private static int CountOf(string text, string needle)
    {
        var n = 0;
        for (var i = text.IndexOf(needle, StringComparison.Ordinal); i >= 0; i = text.IndexOf(needle, i + needle.Length, StringComparison.Ordinal)) n++;
        return n;
    }
}
