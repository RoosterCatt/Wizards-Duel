using ArcanaDuel.Content;

namespace ArcanaDuel.Tests;

/// <summary>
/// One negative test per validator failure mode. Each mutates a known-good pack (the control: the
/// unmodified template loads cleanly) and asserts BOTH that <see cref="ContentValidationException"/>
/// is thrown (never a raw System.Text.Json / ArgumentException) AND that an entry in
/// <see cref="ContentValidationException.Errors"/> names the offending record.
/// </summary>
public class ContentPackValidationTests
{
    private static readonly string Good = ContentPackLoaderTests.TinyPack;

    /// <summary>Applies a textual mutation, asserting it actually changed the template (no vacuous tests).</summary>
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
        Assert.Equal(2, ContentPackLoader.Load(Good).Spells.Count);
    }

    [Fact]
    public void Rejects_provenance_other_than_original_authored()
    {
        var ex = Reject(Mutate("\"provenance\": \"original-authored\"", "\"provenance\": \"extracted-from-client\""));
        Assert.Contains(ex.Errors, e => e.Contains("provenance") && e.Contains("extracted-from-client") && e.Contains("tiny"));
    }

    [Fact]
    public void Rejects_missing_provenance()
    {
        var ex = Reject(Mutate("\"provenance\": \"original-authored\",", ""));
        Assert.Contains(ex.Errors, e => e.Contains("provenance") && e.Contains("missing"));
    }

    [Fact]
    public void Rejects_an_unknown_effect_type_naming_the_spell_and_the_type()
    {
        var ex = Reject(Mutate("\"type\": \"damage\", \"amount\": 42", "\"type\": \"explode\", \"amount\": 42"));
        Assert.Contains(ex.Errors, e => e.Contains("fire.zap") && e.Contains("explode"));
    }

    [Fact]
    public void Rejects_a_missing_effect_type_naming_the_spell()
    {
        var ex = Reject(Mutate("{ \"type\": \"damage\", \"amount\": 42 }", "{ \"amount\": 42 }"));
        Assert.Contains(ex.Errors, e => e.Contains("fire.zap") && e.Contains("type") && e.Contains("missing"));
    }

    [Fact]
    public void Rejects_a_spell_referencing_an_unknown_school()
    {
        var ex = Reject(Mutate("\"id\": \"fire.zap\", \"name\": \"Zap\", \"school\": \"fire\"",
                               "\"id\": \"fire.zap\", \"name\": \"Zap\", \"school\": \"nowhere\""));
        Assert.Contains(ex.Errors, e => e.Contains("fire.zap") && e.Contains("nowhere"));
    }

    [Fact]
    public void Rejects_a_duplicate_school_id()
    {
        var ex = Reject(Mutate("\"schools\": [ { \"id\": \"fire\", \"name\": \"Fire\" } ]",
                               "\"schools\": [ { \"id\": \"fire\", \"name\": \"Fire\" }, { \"id\": \"fire\", \"name\": \"Fire Again\" } ]"));
        Assert.Contains(ex.Errors, e => e.Contains("duplicate") && e.Contains("school") && e.Contains("fire"));
    }

    [Fact]
    public void Rejects_a_duplicate_spell_id()
    {
        var ex = Reject(Mutate("\"id\": \"fire.surge\"", "\"id\": \"fire.zap\""));
        Assert.Contains(ex.Errors, e => e.Contains("duplicate") && e.Contains("spell") && e.Contains("fire.zap"));
    }

    [Fact]
    public void Rejects_a_spell_missing_a_required_field()
    {
        var ex = Reject(Mutate("\"pipCost\": 2, ", ""));
        Assert.Contains(ex.Errors, e => e.Contains("fire.zap") && e.Contains("pipCost") && e.Contains("missing"));
    }

    [Fact]
    public void Rejects_a_spell_missing_target_mode()
    {
        var ex = Reject(Mutate(", \"targetMode\": \"singleEnemy\"", ""));
        Assert.Contains(ex.Errors, e => e.Contains("fire.zap") && e.Contains("targetMode") && e.Contains("missing"));
    }

    [Fact]
    public void Rejects_an_effect_missing_a_required_field()
    {
        var ex = Reject(Mutate("{ \"type\": \"damage\", \"amount\": 42 }", "{ \"type\": \"damage\" }"));
        Assert.Contains(ex.Errors, e => e.Contains("fire.zap") && e.Contains("amount") && e.Contains("missing"));
    }

    [Fact]
    public void Rejects_a_pack_missing_its_name()
    {
        var ex = Reject(Mutate("\"name\": \"Tiny Pack\",", ""));
        Assert.Contains(ex.Errors, e => e.Contains("tiny") && e.Contains("name") && e.Contains("missing"));
    }

    [Fact]
    public void Rejects_a_spell_with_no_effects_instead_of_leaking_the_core_argument_exception()
    {
        var ex = Reject(Mutate("\"effects\": [ { \"type\": \"damage\", \"amount\": 42 } ]", "\"effects\": []"));
        Assert.Contains(ex.Errors, e => e.Contains("fire.zap") && e.Contains("effect"));
    }

    [Fact]
    public void Rejects_a_spell_with_the_effects_array_absent()
    {
        var ex = Reject(Mutate(", \"effects\": [ { \"type\": \"damage\", \"amount\": 42 } ]", ""));
        Assert.Contains(ex.Errors, e => e.Contains("fire.zap") && e.Contains("effects") && e.Contains("missing"));
    }

    [Fact]
    public void Rejects_a_negative_pip_cost()
    {
        var ex = Reject(Mutate("\"pipCost\": 2", "\"pipCost\": -1"));
        Assert.Contains(ex.Errors, e => e.Contains("fire.zap") && e.Contains("pipCost") && e.Contains("-1"));
    }

    [Theory]
    [InlineData("1.5")]
    [InlineData("-0.1")]
    public void Rejects_accuracy_outside_zero_to_one(string bad)
    {
        var ex = Reject(Mutate("\"accuracy\": 0.75", $"\"accuracy\": {bad}"));
        Assert.Contains(ex.Errors, e => e.Contains("fire.zap") && e.Contains("accuracy") && e.Contains(bad));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("1")]
    public void Accepts_accuracy_at_the_inclusive_bounds(string edge)
    {
        var pack = ContentPackLoader.Load(Mutate("\"accuracy\": 0.75", $"\"accuracy\": {edge}"));
        Assert.Equal(double.Parse(edge), pack.Spell("fire.zap").Accuracy);
    }

    [Fact]
    public void Rejects_an_unknown_target_mode()
    {
        var ex = Reject(Mutate("\"targetMode\": \"singleEnemy\"", "\"targetMode\": \"everyone\""));
        Assert.Contains(ex.Errors, e => e.Contains("fire.zap") && e.Contains("everyone"));
    }

    [Fact]
    public void Rejects_an_unknown_dispel_kind()
    {
        var json = Mutate("{ \"type\": \"damage\", \"amount\": 42 }", "{ \"type\": \"dispel\", \"kind\": \"curse\" }");
        var ex = Reject(json);
        Assert.Contains(ex.Errors, e => e.Contains("fire.zap") && e.Contains("curse"));
    }

    [Fact]
    public void Rejects_an_effect_carrying_a_field_that_does_not_belong_to_its_type()
    {
        var ex = Reject(Mutate("{ \"type\": \"damage\", \"amount\": 42 }", "{ \"type\": \"damage\", \"amount\": 42, \"percent\": 0.5 }"));
        Assert.Contains(ex.Errors, e => e.Contains("fire.zap") && e.Contains("percent"));
    }

    [Fact]
    public void Rejects_a_misspelled_field_name_instead_of_silently_ignoring_it()
    {
        var ex = Reject(Mutate("\"pipCost\": 2", "\"pip_cost\": 2"));
        Assert.Contains(ex.Errors, e => e.Contains("pip_cost"));
    }

    [Fact]
    public void Rejects_a_non_positive_dot_tick_count()
    {
        var ex = Reject(Mutate("\"perTick\": 5, \"ticks\": 4", "\"perTick\": 5, \"ticks\": 0"));
        Assert.Contains(ex.Errors, e => e.Contains("fire.surge") && e.Contains("ticks"));
    }

    [Fact]
    public void Collects_every_error_rather_than_stopping_at_the_first()
    {
        var json = Mutate("\"provenance\": \"original-authored\"", "\"provenance\": \"bogus\"")
            .Replace("\"school\": \"fire\", \"pipCost\": 1,", "\"school\": \"ghost\", \"pipCost\": -5,")
            .Replace("\"amount\": 42", "\"amount\": 42, \"percent\": 1");

        var ex = Reject(json);

        Assert.Contains(ex.Errors, e => e.Contains("bogus"));
        Assert.Contains(ex.Errors, e => e.Contains("fire.surge") && e.Contains("ghost"));
        Assert.Contains(ex.Errors, e => e.Contains("fire.surge") && e.Contains("pipCost"));
        Assert.Contains(ex.Errors, e => e.Contains("fire.zap") && e.Contains("percent"));
        Assert.True(ex.Errors.Count >= 4);
        // The exception message lists them all too, so an unhandled failure is readable in a log.
        Assert.All(ex.Errors, e => Assert.Contains(e, ex.Message));
    }

    // ---- malformed JSON must surface as the structured exception, never a raw JsonException ----

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{ not json")]
    public void Rejects_unparseable_or_non_object_json_as_a_structured_error(string json)
    {
        Reject(json);
    }

    [Fact]
    public void Rejects_a_wrongly_typed_field_with_the_json_path_in_the_error()
    {
        var ex = Reject(Mutate("\"pipCost\": 2", "\"pipCost\": \"two\""));
        Assert.Contains(ex.Errors, e => e.Contains("spells[0]") && e.Contains("pipCost"));
    }

    [Fact]
    public void Rejects_a_fractional_pip_cost()
    {
        var ex = Reject(Mutate("\"pipCost\": 2", "\"pipCost\": 2.5"));
        Assert.Contains(ex.Errors, e => e.Contains("pipCost"));
    }

    [Fact]
    public void Rejects_a_null_effect_entry()
    {
        var ex = Reject(Mutate("{ \"type\": \"damage\", \"amount\": 42 }", "null"));
        Assert.Contains(ex.Errors, e => e.Contains("fire.zap") && e.Contains("effects[0]"));
    }

    [Fact]
    public void Rejects_effect_type_with_the_wrong_case()
    {
        // The vocabulary is exact-match lowercase; "Damage" is not "damage".
        var ex = Reject(Mutate("\"type\": \"damage\", \"amount\": 42", "\"type\": \"Damage\", \"amount\": 42"));
        Assert.Contains(ex.Errors, e => e.Contains("fire.zap") && e.Contains("Damage"));
    }

    // ---- W2 (Phase C): ranged damage, school lists, new target modes --------------------------------------

    private const string ZapDamage = "{ \"type\": \"damage\", \"amount\": 42 }";

    [Fact]
    public void Rejects_a_damage_range_with_min_but_no_max_naming_the_spell()
    {
        var ex = Reject(Mutate(ZapDamage, "{ \"type\": \"damage\", \"min\": 40 }"));
        Assert.Contains(ex.Errors, e => e.Contains("fire.zap") && e.Contains("min") && e.Contains("max") && e.Contains("both"));
    }

    [Fact]
    public void Rejects_a_damage_range_with_max_but_no_min_naming_the_spell()
    {
        var ex = Reject(Mutate(ZapDamage, "{ \"type\": \"damage\", \"max\": 44 }"));
        Assert.Contains(ex.Errors, e => e.Contains("fire.zap") && e.Contains("min") && e.Contains("max") && e.Contains("both"));
    }

    [Fact]
    public void Rejects_a_damage_range_whose_max_is_below_its_min_naming_the_spell()
    {
        var ex = Reject(Mutate(ZapDamage, "{ \"type\": \"damage\", \"min\": 50, \"max\": 40 }"));
        Assert.Contains(ex.Errors, e => e.Contains("fire.zap") && e.Contains("max must be >= min"));
    }

    [Fact]
    public void Rejects_a_damage_effect_with_both_amount_and_a_range_naming_the_spell()
    {
        var ex = Reject(Mutate(ZapDamage, "{ \"type\": \"damage\", \"amount\": 42, \"min\": 40, \"max\": 44 }"));
        Assert.Contains(ex.Errors, e => e.Contains("fire.zap") && e.Contains("amount") && e.Contains("not both"));
    }

    [Fact]
    public void Rejects_a_damage_effect_with_neither_amount_nor_range_naming_the_spell()
    {
        var ex = Reject(Mutate(ZapDamage, "{ \"type\": \"damage\" }"));
        Assert.Contains(ex.Errors, e => e.Contains("fire.zap") && e.Contains("amount") && e.Contains("min") && e.Contains("missing"));
    }

    [Fact]
    public void Accepts_a_valid_damage_range_and_an_equal_min_max_range()
    {
        var ranged = ContentPackLoader.Load(Mutate(ZapDamage, "{ \"type\": \"damage\", \"min\": 40, \"max\": 44 }"));
        var d = Assert.IsType<ArcanaDuel.Core.DamageEffect>(Assert.Single(ranged.Spell("fire.zap").Effects));
        Assert.Equal((40, 44, true), (d.Min, d.Max, d.IsRange));

        var degenerate = ContentPackLoader.Load(Mutate(ZapDamage, "{ \"type\": \"damage\", \"min\": 42, \"max\": 42 }"));
        var f = Assert.IsType<ArcanaDuel.Core.DamageEffect>(Assert.Single(degenerate.Spell("fire.zap").Effects));
        Assert.False(f.IsRange);   // max == min is a fixed amount
    }

    [Fact]
    public void Rejects_a_charm_school_list_naming_an_undeclared_school_naming_the_spell_and_the_school()
    {
        var ex = Reject(Mutate(ZapDamage, "{ \"type\": \"blade\", \"percent\": 0.3, \"schools\": [ \"fire\", \"plasma\" ] }"));
        Assert.Contains(ex.Errors, e => e.Contains("fire.zap") && e.Contains("plasma") && e.Contains("schools"));
        Assert.DoesNotContain(ex.Errors, e => e.Contains("'fire'"));   // the declared school is fine
    }

    [Theory]
    [InlineData("blade")]
    [InlineData("weakness")]
    [InlineData("shield")]
    [InlineData("trap")]
    public void Each_of_the_four_charm_ward_types_validates_its_schools_list_and_accepts_a_declared_one(string type)
    {
        var bad = Reject(Mutate(ZapDamage, $"{{ \"type\": \"{type}\", \"percent\": 0.3, \"schools\": [ \"nope\" ] }}"));
        Assert.Contains(bad.Errors, e => e.Contains("fire.zap") && e.Contains("nope"));

        var good = ContentPackLoader.Load(Mutate(ZapDamage, $"{{ \"type\": \"{type}\", \"percent\": 0.3, \"schools\": [ \"fire\" ] }}"));
        Assert.Single(good.Spells, sp => sp.Id == "fire.zap");
    }

    [Fact]
    public void Rejects_schools_on_an_effect_type_that_has_no_school_filter()
    {
        var ex = Reject(Mutate(ZapDamage, "{ \"type\": \"damage\", \"amount\": 42, \"schools\": [ \"fire\" ] }"));
        Assert.Contains(ex.Errors, e => e.Contains("fire.zap") && e.Contains("schools") && e.Contains("not valid"));
    }

    [Fact]
    public void Rejects_a_blank_entry_in_a_schools_list()
    {
        var ex = Reject(Mutate(ZapDamage, "{ \"type\": \"blade\", \"percent\": 0.3, \"schools\": [ \"\" ] }"));
        Assert.Contains(ex.Errors, e => e.Contains("fire.zap") && e.Contains("schools[0]"));
    }

    [Theory]
    [InlineData("self")]
    [InlineData("allAllies")]
    public void Accepts_the_two_new_target_modes(string mode)
    {
        var pack = ContentPackLoader.Load(Mutate("\"targetMode\": \"singleEnemy\"", $"\"targetMode\": \"{mode}\""));
        Assert.Equal(mode == "self" ? ArcanaDuel.Core.TargetMode.Self : ArcanaDuel.Core.TargetMode.AllAllies, pack.Spell("fire.zap").Mode);
    }

    [Fact]
    public void An_unknown_target_mode_is_still_rejected_and_the_error_lists_the_new_vocabulary()
    {
        var ex = Reject(Mutate("\"targetMode\": \"singleEnemy\"", "\"targetMode\": \"allAlly\""));   // near-miss spelling
        Assert.Contains(ex.Errors, e => e.Contains("fire.zap") && e.Contains("allAlly") && e.Contains("self") && e.Contains("allAllies"));
        var caseMiss = Reject(Mutate("\"targetMode\": \"singleEnemy\"", "\"targetMode\": \"Self\""));   // case-sensitive
        Assert.Contains(caseMiss.Errors, e => e.Contains("fire.zap") && e.Contains("'Self'"));
    }
}
