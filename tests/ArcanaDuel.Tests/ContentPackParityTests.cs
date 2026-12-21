using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// Proves the embedded-JSON <see cref="SampleContent.StarterPack"/> still contains the 18 old hand-built
/// spells (<see cref="LegacyStarterPack"/>) EXACTLY (PINNED 18-CARD GUARD on the W2 W101-sourced values, matched by id). Since W1 the pack
/// also holds 11 schools and new sample cards, so the whole pack is no longer equal to the frozen legacy pack:
/// only the 18 legacy spells stay frozen. The whole-pack comparer <see cref="AssertPacksEqual"/> remains for
/// round-trip tests, where both sides are the same pack. Comparison is structural on purpose: record
/// <c>.Equals</c> on <see cref="ContentPack"/>/<see cref="Spell"/> compares their
/// <c>IReadOnlyList</c> members by reference, so <c>Assert.Equal(oldPack, newPack)</c> would fail
/// on identical data. Individual <see cref="SpellEffect"/> and <see cref="School"/> records ARE
/// value-equal, so they are compared with <c>Assert.Equal</c>.
/// </summary>
public class ContentPackParityTests
{
    /// <summary>
    /// Effect equality that also compares the W2 <c>Schools</c> list element by element (record <c>.Equals</c>
    /// compares the list by reference). Null and empty both mean "universal" and compare equal. Ranged damage is
    /// compared by its Min/Max (the record's own value members).
    /// </summary>
    internal static void AssertEffectEqual(SpellEffect expected, SpellEffect actual)
    {
        Assert.Equal(expected.GetType(), actual.GetType());
        static IReadOnlyList<string>? Sch(SpellEffect e) => e switch
        {
            BladeEffect b => b.Schools, WeaknessEffect w => w.Schools, ShieldEffect s => s.Schools, TrapEffect t => t.Schools, CharmEffect c => c.Schools, SpikeEffect k => k.Schools, _ => null,
        };
        if (expected is DamageEffect { Or.Count: > 0 } one && actual is DamageEffect other)
        {
            Assert.Equal(one.Or, other.Or);
            actual = other with { Or = one.Or };
        }
        if (expected is TradeEffect t1 && actual is TradeEffect t2)
        {
            Assert.Equal(t1.Needs, t2.Needs);
            Assert.Equal((t1.Times, t1.ToCaster, t1.Then.Count), (t2.Times, t2.ToCaster, t2.Then.Count));
            for (var i = 0; i < t1.Then.Count; i++) AssertEffectEqual(t1.Then[i], t2.Then[i]);
            return;
        }
        if (expected is EnchantEffect { Into: { } made } n1 && actual is EnchantEffect { Into: { } read } n2)
        {
            AssertSpellEqual(made, read);
            (expected, actual) = (n1 with { Into = null }, n2 with { Into = null });
        }
        if (expected is SummonEffect s1 && actual is SummonEffect s2)
        {
            Assert.Equal(s1.Kinds, s2.Kinds);
            return;
        }
        if (expected is OneOfEffect o1 && actual is OneOfEffect o2)
        {
            Assert.Equal(o1.Of.Count, o2.Of.Count);
            for (var i = 0; i < o1.Of.Count; i++) AssertEffectEqual(o1.Of[i], o2.Of[i]);
            return;
        }
        if (expected is CasterSchoolEffect c1 && actual is CasterSchoolEffect c2)
        {
            Assert.Equal(c1.BySchool.Keys.Order(), c2.BySchool.Keys.Order());
            foreach (var (school, effects) in c1.BySchool)
            {
                Assert.Equal(effects.Count, c2.BySchool[school].Count);
                for (var i = 0; i < effects.Count; i++) AssertEffectEqual(effects[i], c2.BySchool[school][i]);
            }
            return;
        }
        static SpellEffect Strip(SpellEffect e) => e switch
        {
            BladeEffect b => b with { Schools = null }, WeaknessEffect w => w with { Schools = null },
            ShieldEffect s => s with { Schools = null }, TrapEffect t => t with { Schools = null },
            CharmEffect c => c with { Schools = null }, SpikeEffect k => k with { Schools = null }, _ => e,
        };
        static IReadOnlyList<Modifier> Mods(SpellEffect e) => e switch { AuraEffect a => a.Modifiers, GlobalEffect g => g.Modifiers, _ => [] };
        if (expected is AuraEffect x && actual is AuraEffect y) Assert.Equal(x.Rounds, y.Rounds);
        else if (expected is GlobalEffect g1 && actual is GlobalEffect g2) Assert.Equal(g1.HitCap, g2.HitCap);
        else Assert.Equal(Strip(expected), Strip(actual));
        Assert.Equal(Mods(expected), Mods(actual));
        Assert.Equal(Sch(expected) ?? Array.Empty<string>(), Sch(actual) ?? Array.Empty<string>());
    }

    internal static void AssertSpellEqual(Spell e, Spell a)
    {
        Assert.Equal(e.Id, a.Id);
        Assert.Equal(e.Name, a.Name);
        Assert.Equal(e.SchoolId, a.SchoolId);
        Assert.Equal(e.PipCost, a.PipCost);
        Assert.Equal(e.Accuracy, a.Accuracy);
        Assert.Equal(e.Mode, a.Mode);
        Assert.Equal(e.AllowedInPvE, a.AllowedInPvE);
        Assert.Equal(e.AllowedInPvP, a.AllowedInPvP);
        Assert.Equal(e.PvPLevel, a.PvPLevel);
        Assert.Equal(e.MaxCopies, a.MaxCopies);
        Assert.Equal((e.ItemOnly, e.LooksLike), (a.ItemOnly, a.LooksLike));        // C7 item cards

        Assert.Equal(e.Effects.Count, a.Effects.Count);
        for (var k = 0; k < e.Effects.Count; k++)
            AssertEffectEqual(e.Effects[k], a.Effects[k]);   // value-equal records, incl. concrete type + school list

        Assert.Equal(e.CasterEffects.Count, a.CasterEffects.Count);
        for (var k = 0; k < e.CasterEffects.Count; k++)
            AssertEffectEqual(e.CasterEffects[k], a.CasterEffects[k]);

        Assert.Equal((e.IsX, e.SelfHits.Count), (a.IsX, a.SelfHits.Count));
        for (var k = 0; k < e.SelfHits.Count; k++)
            AssertEffectEqual(e.SelfHits[k], a.SelfHits[k]);

        Assert.Equal(e.Fusion, a.Fusion);
        Assert.Equal(e.SchoolPips, a.SchoolPips);
        AssertBetter(e.Better, a.Better);
        Assert.Equal(e.Shares.Count, a.Shares.Count);
        foreach (var (es, shared) in e.Shares.Zip(a.Shares))
        {
            Assert.Equal((es.Effects.Count, es.CasterEffects?.Count), (shared.Effects.Count, shared.CasterEffects?.Count));
            for (var k = 0; k < es.Effects.Count; k++) AssertEffectEqual(es.Effects[k], shared.Effects[k]);
            for (var k = 0; k < (es.CasterEffects?.Count ?? 0); k++) AssertEffectEqual(es.CasterEffects![k], shared.CasterEffects![k]);
            AssertBetter(es.Better, shared.Better);
        }

        Assert.Equal(e.Also.Count, a.Also.Count);
        for (var p = 0; p < e.Also.Count; p++)
        {
            Assert.Equal((e.Also[p].Mode, e.Also[p].First), (a.Also[p].Mode, a.Also[p].First));
            Assert.Equal(e.Also[p].Effects.Count, a.Also[p].Effects.Count);
            for (var k = 0; k < e.Also[p].Effects.Count; k++)
                AssertEffectEqual(e.Also[p].Effects[k], a.Also[p].Effects[k]);
        }
    }

    internal static void AssertPacksEqual(ContentPack expected, ContentPack actual)
    {
        Assert.Equal(expected.Id, actual.Id);
        Assert.Equal(expected.Name, actual.Name);
        Assert.Equal(expected.Provenance, actual.Provenance);

        Assert.Equal(expected.Schools.Count, actual.Schools.Count);
        for (var i = 0; i < expected.Schools.Count; i++)
            Assert.Equal(expected.Schools[i], actual.Schools[i]);

        Assert.Equal(expected.Spells.Count, actual.Spells.Count);
        for (var i = 0; i < expected.Spells.Count; i++)
        {
            AssertSpellEqual(expected.Spells[i], actual.Spells[i]);
        }

        Assert.Equal(expected.MinionSpells.Count, actual.MinionSpells.Count);
        for (var i = 0; i < expected.MinionSpells.Count; i++)
            AssertSpellEqual(expected.MinionSpells[i], actual.MinionSpells[i]);

        static string Show(MinionKind m) => $"{m.Id}|{m.Name}|{m.SchoolId}|{m.Rank}|"
            + string.Join(" / ", m.Ways.Select(w => string.Join(", ", w.Select(s => $"{s.Pick} {s.Aim} {string.Join('+', s.Spells.Select(x => x.Id))}"))));
        Assert.Equal(expected.Minions.Select(Show), actual.Minions.Select(Show));
    }

    /// <summary>
    /// FROZEN 18-CARD GUARD. Every spell of <paramref name="legacy"/> must exist in <paramref name="actual"/> (matched by
    /// id, exactly once) with identical name, school, pip cost, accuracy, target mode and effects. The pack may hold
    /// additional spells and schools; the legacy school ids/names must still be present unchanged.
    /// </summary>
    internal static void AssertLegacySpellsFrozen(ContentPack legacy, ContentPack actual)
    {
        foreach (var e in legacy.Spells)
        {
            var a = Assert.Single(actual.Spells, s => s.Id == e.Id);
            Assert.Equal(e.Name, a.Name);
            Assert.Equal(e.SchoolId, a.SchoolId);
            Assert.Equal(e.PipCost, a.PipCost);
            Assert.Equal(e.Accuracy, a.Accuracy);
            Assert.Equal(e.Mode, a.Mode);

            Assert.Equal(e.Effects.Count, a.Effects.Count);
            for (var k = 0; k < e.Effects.Count; k++)
                AssertEffectEqual(e.Effects[k], a.Effects[k]);   // value-equal records, incl. concrete type + school list
        }

        foreach (var e in legacy.Schools)
        {
            var a = Assert.Single(actual.Schools, s => s.Id == e.Id);
            Assert.Equal(e.Name, a.Name);
        }
    }

    [Fact]
    public void Embedded_json_starter_pack_reproduces_the_old_hand_built_pack_exactly()
    {
        var legacy = LegacyStarterPack.Build();
        Assert.Equal(18, legacy.Spells.Count);
        AssertLegacySpellsFrozen(legacy, SampleContent.StarterPack);
        Assert.Equal(legacy.Id, SampleContent.StarterPack.Id);
        Assert.Equal(legacy.Name, SampleContent.StarterPack.Name);
        Assert.Equal(legacy.Provenance, SampleContent.StarterPack.Provenance);
    }

    [Fact]
    public void Starter_pack_has_the_expected_shape()
    {
        var pack = SampleContent.StarterPack;
        Assert.Equal("starter", pack.Id);
        Assert.Equal("Starter Pack", pack.Name);
        Assert.Equal(ContentPack.OriginalAuthored, pack.Provenance);
        Assert.Equal(11, pack.Schools.Count);          // W1: all eleven schools
        Assert.Equal(18 + 20 + 21 + 1 + 53 + 226 + 83 + 128 + 27 + 56 + 36 + 18 + 101 + 339 + ItemCardTests.ItemOnlySpells, pack.Spells.Count); // C7: + the item-only spells (only gear grants them), at the end; the 226 cards of version 0.6 (Cards226Tests) after the 18 pinned legacy spells + 20 W1 sample cards + 21 W2 school charms/wards (13 Phase C + 8 revision 1) + the W3 Reshuffle card + the 53 cards of the cards50 spec (section 4)
    }

    [Fact]
    public void Frozen_guard_is_not_vacuous_it_detects_a_changed_missing_or_retyped_legacy_spell()
    {
        var legacy = LegacyStarterPack.Build();
        var real = SampleContent.StarterPack;

        // Control: the real pack passes (the guard is satisfiable), and a pack with extras still passes.
        AssertLegacySpellsFrozen(legacy, real);

        ContentPack WithSpells(IEnumerable<Spell> spells) =>
            new(real.Id, real.Name, real.Provenance, real.Schools.ToList(), spells.ToList());

        // One number changed on a legacy card.
        Assert.ThrowsAny<Exception>(() => AssertLegacySpellsFrozen(legacy, WithSpells(real.Spells.Select(s =>
            s.Id == "fire.spark" ? new Spell(s.Id, s.Name, s.SchoolId, s.PipCost, 0.91, s.Mode, s.Effects) : s))));

        // A legacy card removed.
        Assert.ThrowsAny<Exception>(() => AssertLegacySpellsFrozen(legacy, WithSpells(real.Spells.Where(s => s.Id != "ice.rimeball-lob"))));

        // A legacy card renamed.
        Assert.ThrowsAny<Exception>(() => AssertLegacySpellsFrozen(legacy, WithSpells(real.Spells.Select(s =>
            s.Id == "storm.thunderhead-verdict" ? new Spell(s.Id, "Thunderhead Verdict Two", s.SchoolId, s.PipCost, s.Accuracy, s.Mode, s.Effects) : s))));

        // Same-shaped but different concrete effect type (Damage 100 vs Heal 100).
        Assert.ThrowsAny<Exception>(() => AssertLegacySpellsFrozen(legacy, WithSpells(real.Spells.Select(s =>
            s.Id == "fire.cinder-strike"
                ? new Spell(s.Id, s.Name, s.SchoolId, s.PipCost, s.Accuracy, s.Mode, new SpellEffect[] { new HealEffect(100) })
                : s))));

        // W2 pins: a school list changed (ice.sapping-mist [ice] -> [fire]), a damage range edge changed
        // (cinder-strike 295-355 -> 295-356), and a target mode changed (ember-plume singleEnemy -> selfOrAlly).
        Assert.ThrowsAny<Exception>(() => AssertLegacySpellsFrozen(legacy, WithSpells(real.Spells.Select(s =>
            s.Id == "ice.sapping-mist"
                ? new Spell(s.Id, s.Name, s.SchoolId, s.PipCost, s.Accuracy, s.Mode, new SpellEffect[] { new WeaknessEffect(0.35, new[] { "fire" }) })
                : s))));
        Assert.ThrowsAny<Exception>(() => AssertLegacySpellsFrozen(legacy, WithSpells(real.Spells.Select(s =>
            s.Id == "fire.cinder-strike"
                ? new Spell(s.Id, s.Name, s.SchoolId, s.PipCost, s.Accuracy, s.Mode, new SpellEffect[] { new DamageEffect(295, 356) })
                : s))));
        Assert.ThrowsAny<Exception>(() => AssertLegacySpellsFrozen(legacy, WithSpells(real.Spells.Select(s =>
            s.Id == "fire.ember-plume" ? new Spell(s.Id, s.Name, s.SchoolId, s.PipCost, s.Accuracy, TargetMode.SelfOrAlly, s.Effects) : s))));

        // A legacy id duplicated (Assert.Single must reject it).
        Assert.ThrowsAny<Exception>(() => AssertLegacySpellsFrozen(legacy,
            WithSpells(real.Spells.Concat(new[] { real.Spell("fire.spark") }))));
    }

    [Fact]
    public void Parity_comparer_is_not_vacuous_it_detects_a_single_changed_value()
    {
        // Control run: perturb exactly one field at a time in a copy of the legacy pack and
        // confirm the comparer rejects each. Guards against a comparer that always passes.
        var legacy = LegacyStarterPack.Build();

        Assert.ThrowsAny<Exception>(() => AssertPacksEqual(legacy, Mutate(legacy, s =>
            s.Id == "fire.spark" ? new Spell(s.Id, s.Name, s.SchoolId, s.PipCost, 0.91, s.Mode, s.Effects) : s)));

        Assert.ThrowsAny<Exception>(() => AssertPacksEqual(legacy, Mutate(legacy, s =>
            s.Id == "fire.wildfire-sweep" ? new Spell(s.Id, s.Name, s.SchoolId, s.PipCost, s.Accuracy, TargetMode.SingleEnemy, s.Effects) : s)));

        Assert.ThrowsAny<Exception>(() => AssertPacksEqual(legacy, Mutate(legacy, s =>
            s.Id == "storm.charged-front"
                ? new Spell(s.Id, s.Name, s.SchoolId, s.PipCost, s.Accuracy, s.Mode,
                    new SpellEffect[] { new TrapEffect(0.26, new[] { "storm" }) })
                : s)));

        // Same-shaped but different concrete effect type (Damage 100 vs Heal 100) must differ too.
        Assert.ThrowsAny<Exception>(() => AssertPacksEqual(legacy, Mutate(legacy, s =>
            s.Id == "fire.cinder-strike"
                ? new Spell(s.Id, s.Name, s.SchoolId, s.PipCost, s.Accuracy, s.Mode,
                    new SpellEffect[] { new HealEffect(100) })
                : s)));

        // And an unmodified copy passes (the comparer is satisfiable).
        AssertPacksEqual(legacy, Mutate(legacy, s => s));
    }

    private static ContentPack Mutate(ContentPack pack, Func<Spell, Spell> map) =>
        new(pack.Id, pack.Name, pack.Provenance, pack.Schools.ToList(), pack.Spells.Select(map).ToList());

    private static void AssertBetter(Better? e, Better? a)
    {
        Assert.Equal(e is null, a is null);
        if (e is null || a is null) return;
        Assert.Equal((e.One, e.Also.Count, e.Effects.Count), (a.One, a.Also.Count, a.Effects.Count));
        Assert.Equal(e.Needs, a.Needs);
        for (var k = 0; k < e.Effects.Count; k++) AssertEffectEqual(e.Effects[k], a.Effects[k]);
        for (var p = 0; p < e.Also.Count; p++)
            for (var k = 0; k < e.Also[p].Effects.Count; k++) AssertEffectEqual(e.Also[p].Effects[k], a.Also[p].Effects[k]);
    }
}
