using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// W1 sample cards: pins the stored values (pip cost, accuracy, target mode, effects) of every NEW spell against
/// the values logged in <c>docs/card-sources.md</c>, and guards the W1 content rules (allowed effect types only,
/// original ids, no cards for sun/moon/shadow). W2 stores each damage range as its real min-max (the W1 midpoint approximation is resolved).
/// </summary>
public class FoundationSampleCardTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    private static readonly string[] LegacyIds =
    {
        "fire.cinder-strike", "fire.triple-tinder", "fire.spark", "ice.tidewall", "ice.rimeball-lob", "storm.cutting-wind",
        "fire.smolder", "fire.wildfire-sweep", "fire.scorch-lance", "fire.ember-plume", "ice.whiteout-squall",
        "ice.restoring-veil", "ice.sapping-mist", "storm.snare-gust", "storm.sever-charm", "storm.loosened-grip",
        "storm.thunderhead-verdict", "storm.charged-front",
    };

    /// <summary>(id, name, school, pips, accuracy, mode, effects)</summary>
    public static IEnumerable<object[]> NewCards()
    {
        static object[] C(string id, string name, string school, int pips, double acc, TargetMode mode, params SpellEffect[] fx)
            => new object[] { id, name, school, pips, acc, mode, fx };

        // Myth (80%)
        yield return C("myth.dusk-flutter", "Dusk Flutter", "myth", 1, 0.80, TargetMode.SingleEnemy, new DamageEffect(70, 110));
        yield return C("myth.rockjaw-brute", "Rockjaw Brute", "myth", 2, 0.80, TargetMode.SingleEnemy, new DamageEffect(170, 210));
        yield return C("myth.fabled-hammerfall", "Fabled Hammerfall", "myth", 3, 0.80, TargetMode.SingleEnemy, new DamageEffect(265, 325));
        yield return C("myth.epic-stampede", "Epic Stampede", "myth", 4, 0.80, TargetMode.AllEnemies, new DamageEffect(275, 315));
        yield return C("myth.cairn-crush", "Cairn Crush", "myth", 6, 0.80, TargetMode.SingleEnemy, new DamageEffect(560, 640));
        // Life (90%)
        yield return C("life.morning-dew", "Morning Dew", "life", 1, 0.90, TargetMode.SelfOrAlly, new HealEffect(30), new HotEffect(70, 4));
        yield return C("life.bramble-lash", "Bramble Lash", "life", 3, 0.90, TargetMode.SingleEnemy, new DamageEffect(240, 300));
        yield return C("life.heartwood-surge", "Heartwood Surge", "life", 4, 0.90, TargetMode.SingleEnemy, new DamageEffect(335, 395));
        yield return C("life.evergreen-mantle", "Evergreen Mantle", "life", 5, 0.90, TargetMode.SelfOrAlly, new HealEffect(420), new HotEffect(230, 5));
        yield return C("life.wildbloom-burst", "Wildbloom Burst", "life", 7, 0.90, TargetMode.AllEnemies, new DamageEffect(620, 680));
        // Death (85%)
        yield return C("death.gloom-prick", "Gloom Prick", "death", 1, 0.85, TargetMode.SingleEnemy, new DamageEffect(65, 105));
        yield return C("death.hollow-dirge", "Hollow Dirge", "death", 3, 0.85, TargetMode.SingleEnemy, new DamageEffect(245, 305));
        yield return C("death.creeping-rot", "Creeping Rot", "death", 4, 0.85, TargetMode.SingleEnemy, new DamageEffect(35), new DotEffect(145, 3));
        yield return C("death.ossuary-blow", "Ossuary Blow", "death", 5, 0.85, TargetMode.SingleEnemy, new DamageEffect(430, 510));
        // Balance
        yield return C("balance.muted-resolve", "Muted Resolve", "balance", 0, 1.00, TargetMode.SingleEnemy, new WeaknessEffect(0.25));
        yield return C("balance.lopsided-ledger", "Lopsided Ledger", "balance", 2, 0.85, TargetMode.SingleEnemy, new DamageEffect(160, 200));
        yield return C("balance.shifting-dunes", "Shifting Dunes", "balance", 4, 0.85, TargetMode.AllEnemies, new DamageEffect(255, 295));
        yield return C("balance.rust-bloom", "Rust Bloom", "balance", 4, 0.85, TargetMode.AllEnemies, new DamageEffect(55), new DotEffect(100, 3));
        // Star (100%, self auras only)
        yield return C("star.bulwark-gleam", "Bulwark Gleam", "star", 0, 1.00, TargetMode.Self, new AuraEffect(0.0, -0.15, 4));
        yield return C("star.steady-constellation", "Steady Constellation", "star", 0, 1.00, TargetMode.Self, new AuraEffect(0.0, -0.25, 4));
    }

    /// <summary>The W2 school-specific charms/wards: 13 from Phase C plus 8 content-revision-1 cards (original names; numbers from the W101 pages in card-sources).</summary>
    public static IEnumerable<object[]> W2SchoolCards()
    {
        static object[] C(string id, string name, string school, int pips, double acc, TargetMode mode, params SpellEffect[] fx)
            => new object[] { id, name, school, pips, acc, mode, fx };

        yield return C("fire.kindled-snare", "Kindled Snare", "fire", 0, 1.0, TargetMode.SingleEnemy, new TrapEffect(0.40, new[] { "fire" }));
        yield return C("ice.hoarfrost-snare", "Hoarfrost Snare", "ice", 0, 1.0, TargetMode.SingleEnemy, new TrapEffect(0.40, new[] { "ice" }));
        yield return C("myth.hollow-snare", "Hollow Snare", "myth", 0, 1.0, TargetMode.SingleEnemy, new TrapEffect(0.40, new[] { "myth" }));
        yield return C("life.bramble-snare", "Bramble Snare", "life", 0, 1.0, TargetMode.SingleEnemy, new TrapEffect(0.40, new[] { "life" }));
        yield return C("death.mortal-snare", "Mortal Snare", "death", 0, 1.0, TargetMode.SingleEnemy, new TrapEffect(0.40, new[] { "death" }));
        yield return C("balance.triad-snare", "Triad Snare", "balance", 1, 1.0, TargetMode.SingleEnemy, new TrapEffect(0.30, new[] { "fire" }), new TrapEffect(0.30, new[] { "ice" }), new TrapEffect(0.30, new[] { "storm" }));
        yield return C("ice.rime-edge", "Rime Edge", "ice", 0, 1.0, TargetMode.SelfOrAlly, new BladeEffect(0.35, new[] { "ice" }));
        yield return C("myth.mosaic-edge", "Mosaic Edge", "myth", 0, 1.0, TargetMode.SelfOrAlly, new BladeEffect(0.35, new[] { "myth" }));
        yield return C("life.thorn-edge", "Thorn Edge", "life", 0, 1.0, TargetMode.SelfOrAlly, new BladeEffect(0.35, new[] { "life" }));
        yield return C("balance.even-edge", "Even Edge", "balance", 0, 1.0, TargetMode.SelfOrAlly, new BladeEffect(0.25));
        yield return C("myth.stonewrap", "Stonewrap", "myth", 0, 1.0, TargetMode.SelfOrAlly, new ShieldEffect(0.80, new[] { "myth" }));
        yield return C("death.shroud-veil", "Shroud Veil", "death", 0, 1.0, TargetMode.SelfOrAlly, new ShieldEffect(0.80, new[] { "death" }));
        yield return C("life.thornwall", "Thornwall", "life", 0, 1.0, TargetMode.SelfOrAlly, new ShieldEffect(0.70, new[] { "death" }), new ShieldEffect(0.70, new[] { "myth" }));

        // W2 content revision 1 (2026-12-03): the gaps that were 403 on Wizard101 Central, filled from other wikis.
        yield return C("balance.warband-edge", "Warband Edge", "balance", 1, 1.0, TargetMode.AllAllies, new BladeEffect(0.20));   // universal, like even-edge
        yield return C("fire.flare-edge", "Flare Edge", "fire", 0, 1.0, TargetMode.SelfOrAlly, new BladeEffect(0.35, new[] { "fire" }));
        yield return C("storm.arc-edge", "Arc Edge", "storm", 0, 1.0, TargetMode.SelfOrAlly, new BladeEffect(0.35, new[] { "storm" }));
        yield return C("death.grave-edge", "Grave Edge", "death", 0, 1.0, TargetMode.SelfOrAlly, new BladeEffect(0.35, new[] { "death" }));
        yield return C("fire.hearthguard", "Hearthguard", "fire", 0, 1.0, TargetMode.SelfOrAlly, new ShieldEffect(0.80, new[] { "fire" }));
        yield return C("ice.hailcloak", "Hailcloak", "ice", 0, 1.0, TargetMode.SelfOrAlly, new ShieldEffect(0.80, new[] { "ice" }));
        yield return C("storm.bolt-buckler", "Bolt Buckler", "storm", 0, 1.0, TargetMode.SelfOrAlly, new ShieldEffect(0.80, new[] { "storm" }));
        yield return C("balance.triad-ward", "Triad Ward", "balance", 0, 1.0, TargetMode.SelfOrAlly, new ShieldEffect(0.50, new[] { "fire" }), new ShieldEffect(0.50, new[] { "ice" }), new ShieldEffect(0.50, new[] { "storm" }));
    }

    [Theory]
    [MemberData(nameof(NewCards))]
    [MemberData(nameof(W2SchoolCards))]
    public void Each_new_card_stores_exactly_the_logged_values(
        string id, string name, string school, int pips, double accuracy, TargetMode mode, SpellEffect[] effects)
    {
        var spell = Pack.Spell(id);
        Assert.Equal(name, spell.Name);
        Assert.Equal(school, spell.SchoolId);
        Assert.Equal(pips, spell.PipCost);
        Assert.Equal(accuracy, spell.Accuracy);
        Assert.Equal(mode, spell.Mode);
        Assert.Equal(effects.Length, spell.Effects.Count);
        for (var i = 0; i < effects.Length; i++)
            ContentPackParityTests.AssertEffectEqual(effects[i], spell.Effects[i]);   // value-equal records, incl. concrete type + school list
    }

    [Fact]
    public void The_pack_holds_the_18_legacy_spells_plus_exactly_the_new_cards_per_school()
    {
        var newIds = NewCards().Select(c => (string)c[0]).ToList();
        Assert.Equal(20, newIds.Count);
        Assert.Equal(18 + 20 + 21 + 1 + 53 + 226 + 83 + 128 + 27 + 56 + 36 + 18 + 101 + 339 + ItemCardTests.ItemOnlySpells, Pack.Spells.Count);   // C7: + the item-only spells (only gear grants them), at the end; 18 pinned legacy + 20 W1 + 21 W2 school charms/wards (13 Phase C + 8 revision 1) + the W3 Reshuffle card + the 53 cards50 cards (section 4)
        Assert.Equal(newIds.Count, newIds.Distinct().Count());

        var bySchool = newIds.GroupBy(id => id.Split('.')[0]).ToDictionary(g => g.Key, g => g.Count());
        Assert.Equal(5, bySchool["myth"]);
        Assert.Equal(5, bySchool["life"]);
        Assert.Equal(4, bySchool["death"]);
        Assert.Equal(4, bySchool["balance"]);
        Assert.Equal(2, bySchool["star"]);
        Assert.Equal(5, bySchool.Count);
    }

    [Fact]
    public void The_W2_school_cards_follow_the_20_W1_cards_and_every_primary_school_has_a_blade_a_trap_and_a_shield()
    {
        var w2 = W2SchoolCards().Select(c => (string)c[0]).ToList();
        Assert.Equal(21, w2.Count);
        Assert.Equal(Pack.Spells.Skip(38).Take(21).Select(s => s.Id).ToArray(), w2.ToArray());   // appended after 18 + 20, never interleaved (the W3 Reshuffle card follows them)
        // Every one of the seven primary schools has a school-specific trap OR blade in the pack
        // (fire/ice/storm/myth/life/death/balance); storm's trap is the legacy snare-gust, fire's blade the legacy ignite.
        var charmSchools = Pack.Spells
            .Where(s => s.Effects.Any(e => e is TrapEffect or BladeEffect))
            .Select(s => s.SchoolId).ToHashSet();
        foreach (var school in new[] { "fire", "ice", "storm", "myth", "life", "death", "balance" })
            Assert.Contains(school, charmSchools);
        // And at least one of each effect shape the engine supports is school-filtered or universal as intended.
        Assert.Contains(Pack.Spells.SelectMany(s => s.Effects).OfType<TrapEffect>(), t => t.Schools is { Count: 1 });
        Assert.Contains(Pack.Spells.SelectMany(s => s.Effects).OfType<ShieldEffect>(), t => t.Schools is { Count: 1 });
        Assert.Contains(Pack.Spells.SelectMany(s => s.Effects).OfType<BladeEffect>(), b => b.Schools is null);   // the universal blades
    }

    [Fact]
    public void Every_primary_school_has_a_blade_a_trap_and_a_shield_and_only_three_cards_give_others_a_universal_blade()
    {
        // ONE school-specific blade per primary school except Balance, whose blade is universal in W101.
        var blades = new Dictionary<string, string>
        {
            ["fire"] = "fire.flare-edge", ["ice"] = "ice.rime-edge", ["storm"] = "storm.arc-edge", ["myth"] = "myth.mosaic-edge",
            ["life"] = "life.thorn-edge", ["death"] = "death.grave-edge",
        };
        foreach (var (school, id) in blades)
        {
            var blade = Assert.IsType<BladeEffect>(Assert.Single(Pack.Spell(id).Effects));
            Assert.Equal(school, Pack.Spell(id).SchoolId);
            Assert.Equal(new[] { school }, blade.Schools);   // NOT universal, NOT a multi-school card
        }

        // A trap per school (schools list non-empty and includes the school, except Balance's Elemental Trap which names fire/ice/storm).
        var traps = new Dictionary<string, string>
        {
            ["fire"] = "fire.kindled-snare", ["ice"] = "ice.hoarfrost-snare", ["storm"] = "storm.snare-gust", ["myth"] = "myth.hollow-snare",
            ["life"] = "life.bramble-snare", ["death"] = "death.mortal-snare", ["balance"] = "balance.triad-snare",
        };
        foreach (var (school, id) in traps)
        {
            Assert.Equal(school, Pack.Spell(id).SchoolId);
            Assert.Equal(school == "balance" ? new[] { "fire", "ice", "storm" } : new[] { school }, OnePerSchool(id));
        }

        // A shield per school (fire/ice/storm/myth/death one own-school ward each; life's and balance's are the multi-school ones).
        foreach (var (school, id) in new[] { ("fire", "fire.hearthguard"), ("ice", "ice.hailcloak"), ("storm", "storm.bolt-buckler"),
                                             ("myth", "myth.stonewrap"), ("death", "death.shroud-veil") })
            Assert.Equal(new[] { school }, Assert.IsType<ShieldEffect>(Assert.Single(Pack.Spell(id).Effects)).Schools);
        Assert.Equal(new[] { "death", "myth" }, OnePerSchool("life.thornwall"));
        Assert.Equal(new[] { "fire", "ice", "storm" }, OnePerSchool("balance.triad-ward"));
        Assert.Equal(new[] { "fire", "storm" }, OnePerSchool("ice.restoring-veil"));

        // A multi-school card gives one charm or ward per school (Triad Snare and Triad Ward above). Triple Tinder gives three identical
        // fire traps, which do not multiply on one hit (borrowed-card-swap.md note).
        Assert.Equal(new[] { "fire", "fire", "fire" }, OnePerSchool("fire.triple-tinder"));

        // Only the two Balance blades and the one that costs health work for every school.
        var universalBlades = Pack.Spells.Where(s => !s.ItemOnly && s.Mode != TargetMode.OwnMinion && s.Effects.OfType<BladeEffect>().Any(b => b.Schools is null or { Count: 0 })).Select(s => s.Id).ToArray();
        Assert.Equal(new[] { "balance.even-edge", "balance.warband-edge", "death.cursed-discount" }, universalBlades.Order(StringComparer.Ordinal));
        Assert.Equal(TargetMode.AllAllies, Pack.Spell("balance.warband-edge").Mode);
    }

    /// <summary>The school of each charm/ward on a card, asserting every one is tied to exactly one school.</summary>
    private static string[] OnePerSchool(string id) => Pack.Spell(id).Effects.Select(e => Assert.Single(e switch
    {
        BladeEffect b => b.Schools!,
        TrapEffect t => t.Schools!,
        ShieldEffect s => s.Schools!,
        _ => throw new InvalidOperationException($"{id}: unexpected {e.GetType().Name}"),
    })).ToArray();

    [Fact]
    public void New_cards_follow_the_pack_order_after_the_18_legacy_spells()
    {
        // Appended, never interleaved: the legacy 18 keep their original positions.
        Assert.Equal(LegacyIds, Pack.Spells.Take(18).Select(s => s.Id).ToArray());
    }

    [Fact]
    public void New_cards_use_only_the_effect_types_W1_allows_and_none_of_the_forbidden_shapes()
    {
        var allowed = new HashSet<Type>
        {
            typeof(DamageEffect), typeof(HealEffect), typeof(DotEffect), typeof(HotEffect), typeof(AuraEffect),
            typeof(WeaknessEffect), typeof(StunEffect), typeof(DispelEffect), typeof(BladeEffect), typeof(ShieldEffect), typeof(TrapEffect),
        };
        foreach (var id in NewCards().Select(c => (string)c[0]))
            foreach (var e in Pack.Spell(id).Effects)
                Assert.Contains(e.GetType(), allowed);
    }

    [Fact]
    public void New_cards_use_original_names_that_are_not_the_wiki_spell_names()
    {
        // The W101 names these cards were measured against (card-sources.md lists the source pages). None may appear.
        var wiki = new[]
        {
            "Blood Bat", "Troll", "Cyclops", "Humongofrog", "Stone Colossus", "Sprite", "Nature's Wrath", "Seraph",
            "Regenerate", "Forest Lord", "Dark Sprite", "Banshee", "Poison", "Skeletal Pirate", "Weakness",
            "Scorpion", "Sandstorm", "Iron Curse", "Fortify", "Stabilize",
            // W2 (Phase C): every W101 card whose page was opened or listed while building the 18 + 13 cards.
            "Sunbird", "Fire Cat", "Fire Elf", "Fire Trap", "Fire Shield", "Fireblade", "Meteor Strike", "Frost Beetle",
            "Blizzard", "Frostbite", "Legion Shield", "Tower Shield", "Ice Trap", "Iceblade", "Ice Weakness", "Volcanic Shield",
            "Snow Shield", "Thunder Snake", "Lightning Bats", "Storm Trap", "Stormblade", "Storm Shield", "Leviathan", "Stormwing",
            "Pierce", "Stun", "Shatter", "Mythblade", "Myth Trap", "Myth Shield", "Mark of Meowiarty", "Sprite Swarm",
            "Tranquility", "Sacrifice", "Rebirth", "Lifeblade", "Life Trap", "Life Shield", "Legend Shield", "Death Trap",
            "Death Shield", "Deathblade", "Balanceblade", "Elemental Trap", "Elemental Blade", "Elemental Shield", "Bladestorm",
            "Attenuate", "Brace", "Amplify", "Mend", "Disarm", "Scald", "Healing Current", "Fairy", "Unicorn", "Pixie",
            // W2 content revision 1: the name audit (wizspells.com spell database + wizard101central / fandom, 2026-12-03). The first
            // three were REAL W101 spells that the pack had used, so those cards were renamed (ids kept); the rest are exact-name
            // checks of names the audit looked up and found NOT to be W101 spells (we do not use them, the guard keeps it that way).
            "Rejuvenate", "Ignite", "Spark", "Bladestorm", "Elemental Shield", "Spirit Blade", "Spirit Shield", "Spirit Trap",
            "Elemental Weakness", "Elemental Spear", "Smoldering Cat", "Smoldering Maul", "Tide Control", "Wyldfire",
            "Divine Spark", "Major Spark", "Minor Spark", "Super Spark", "Creative Spark!", "Circle of Thorns", "Gusty Winds",
            "Engineer Snare", "Scholomari Snare", "Tritonic Shift", "Precision", "Sabertooth", "Lightning Strike", "Storm Prism",
            "Death Prism", "Dark Pact", "Deathspear",
            // W3: the Reshuffle trained card (wizard101.fandom.com/wiki/Reshuffle) that the Balance Reshuffle card stands in for.
            "Reshuffle",
        };
        // Every spell in the pack (60), not just the W1 20, must be an original name.
        var names = Pack.Spells.Select(s => s.Name).ToList();
        foreach (var w in wiki)
            Assert.DoesNotContain(names, n => string.Equals(n, w, StringComparison.OrdinalIgnoreCase));
        // Near-copy check: no pack name contains a W101 name of 6+ letters as a whole word (e.g. "Shatter Ward").
        foreach (var w in wiki.Where(w => w.Length >= 6))
            Assert.DoesNotContain(names, n => System.Text.RegularExpressions.Regex.IsMatch(
                n, @"\b" + System.Text.RegularExpressions.Regex.Escape(w) + @"\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase));
    }

    [Fact]
    public void New_card_ids_follow_school_dot_name_and_name_their_own_school()
    {
        foreach (var c in NewCards().Concat(W2SchoolCards()))
        {
            var id = (string)c[0];
            var school = (string)c[2];
            Assert.StartsWith(school + ".", id);
            Assert.Equal(school, Pack.Spell(id).SchoolId);
        }
    }

    [Fact]
    public void No_new_card_costs_more_than_the_pip_cap_so_every_card_is_castable()
    {
        foreach (var id in NewCards().Select(c => (string)c[0]))
            Assert.InRange(Pack.Spell(id).PipCost, 0, 7);
    }

    [Fact]
    public void The_20_W1_cards_carry_no_blade_trap_or_shield_those_arrive_in_W2_as_school_specific_cards()
    {
        foreach (var id in NewCards().Select(c => (string)c[0]))
            foreach (var e in Pack.Spell(id).Effects)
                Assert.False(e is BladeEffect or TrapEffect or ShieldEffect, $"{id} is a W1 card and must not carry a blade/trap/shield");
    }

    [Fact]
    public void Star_cards_are_self_auras_only_one_of_the_two_readable_incoming_reduction_auras_each()
    {
        var star = Pack.Spells.Take(113).Where(s => s.SchoolId == "star").ToList();   // the older cards
        Assert.Equal(new[] { "star.bulwark-gleam", "star.steady-constellation" }, star.Select(s => s.Id).ToArray());
        foreach (var s in star)
        {
            var aura = Assert.IsType<AuraEffect>(Assert.Single(s.Effects));
            Assert.Equal(0.0, aura.OutgoingPercent);
            Assert.True(aura.IncomingPercent < 0);   // incoming-damage reduction on the caster, never an enemy debuff
            Assert.Equal(TargetMode.Self, s.Mode);   // W2: beneficial auras are self-only (resolves gap S2)
        }
    }

    [Fact]
    public void Starter_pack_provenance_is_still_original_authored()
    {
        Assert.Equal(ContentPack.OriginalAuthored, Pack.Provenance);
    }

    [Fact]
    public void The_pack_with_all_new_cards_round_trips_through_serialize_load()
    {
        ContentPackStructuralAssert.AssertEqual(Pack, ContentPackLoader.Load(ContentPackWriter.Serialize(Pack)));
    }
}
