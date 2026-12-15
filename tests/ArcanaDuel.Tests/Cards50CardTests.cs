using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// The 53 cards of the cards50 spec, section 4. The expected values below were typed by hand from the spec table (and
/// re-read on the user's sheets by the worker; every place the sheet disagreed is listed in <c>docs/card-sources.md</c>), not
/// generated from the pack, so a wrong number in <c>content/starter-pack.json</c> fails here.
/// Notation: <c>d275-375</c> damage range, <c>d540</c> fixed damage, <c>~0.5</c> drain share (half of the damage dealt), <c>o95x5</c> damage over time,
/// <c>s70[ice]</c> ward, <c>t30[]</c> trap (empty brackets = any school), <c>b35[fire]</c> blade, <c>w20</c> weakness,
/// <c>h120</c> heal, <c>stun</c>, <c>dispel-ward</c>; <c>| </c> starts the effects on the caster.
/// </summary>
public class Cards50CardTests
{
    // E7/U24: the website-lane overlay changes runtime Level/PvPLevel; this golden verifies the authored card file / card-levels research, so it loads the pre-overlay pack. The overlay is pinned by CardLaneTests.
    private static readonly ContentPack Pack = SampleContent.StarterPackNoLanes;

    /// <summary>The cards up to this batch; the 226 of version 0.6 after them have their own table (Cards226Tests).</summary>
    private static readonly Spell[] Older = Pack.Spells.Take(113).ToArray();

    // id, name, pips, accuracy, target, pvp ("any" | "no" | level), effects
    private static readonly (string Id, string Name, int Pips, double Acc, TargetMode Mode, string Pvp, string Fx)[] Cards =
    {
        ("fire.slakeplate", "Slakeplate", 0, 1.00, TargetMode.SelfOrAlly, "any", "s70[ice] s70[storm]"),
        ("fire.kiln-sentinel", "Kiln Sentinel", 4, 0.75, TargetMode.SingleEnemy, "no", "d275-375 | s70[storm] s70[ice]"),
        ("fire.kilnback-rhino", "Kilnback Rhino", 6, 0.75, TargetMode.SingleEnemy, "50", "d625-705"),
        ("fire.wickwyrm", "Wickwyrm", 6, 0.75, TargetMode.SingleEnemy, "50", "o95x5 o95x5"),
        ("fire.caldera-tortoise", "Caldera Tortoise", 7, 0.75, TargetMode.AllEnemies, "no", "d540 o145x3"),
        ("ice.sleet-mite", "Sleet Mite", 1, 0.80, TargetMode.SingleEnemy, "any", "d65-105"),
        ("ice.icicle-eel", "Icicle Eel", 2, 0.80, TargetMode.SingleEnemy, "any", "d155-195"),
        ("ice.bastion-pane", "Bastion Pane", 0, 1.00, TargetMode.SelfOrAlly, "20", "s50[]"),
        ("ice.glacier-ram", "Glacier Ram", 4, 0.80, TargetMode.SingleEnemy, "30", "d335-395"),
        ("ice.hoarbank-sentinel", "Hoarbank Sentinel", 4, 0.80, TargetMode.SingleEnemy, "no", "d255-285 | s70[storm] s70[fire]"),
        ("ice.rimefang-boar", "Rimefang Boar", 5, 0.80, TargetMode.SingleEnemy, "40", "d420-500"),
        ("ice.creeping-chill", "Creeping Chill", 5, 0.80, TargetMode.SingleEnemy, "no", "d80 o165x3"),
        ("ice.frostplow-ox", "Frostplow Ox", 6, 0.80, TargetMode.SingleEnemy, "50", "d515-595"),
        ("ice.boreal-stag", "Boreal Stag", 7, 0.80, TargetMode.AllEnemies, "no", "d570 stun"),
        ("storm.static-newt", "Static Newt", 1, 0.70, TargetMode.SingleEnemy, "any", "d105-145"),
        ("storm.groundwire-plate", "Groundwire Plate", 0, 1.00, TargetMode.SelfOrAlly, "any", "s70[ice] s70[fire]"),
        ("storm.squall-ray", "Squall Ray", 3, 0.70, TargetMode.SingleEnemy, "any", "d375-435"),
        ("storm.tempest-crab", "Tempest Crab", 4, 0.70, TargetMode.SingleEnemy, "30", "d520-580"),
        ("storm.lodestone-sentinel", "Lodestone Sentinel", 4, 0.70, TargetMode.SingleEnemy, "no", "d325-485 | s70[ice] s70[fire]"),
        ("storm.volt-heron", "Volt Heron", 5, 0.70, TargetMode.SingleEnemy, "40", "d650-730"),
        ("storm.stormlight-keeper", "Stormlight Keeper", 6, 0.70, TargetMode.SingleEnemy, "50", "d795-875"),
        ("myth.fablewall", "Fablewall", 0, 1.00, TargetMode.SelfOrAlly, "20", "s70[life] s70[death]"),
        ("myth.ward-breach", "Ward Breach", 0, 1.00, TargetMode.SingleEnemy, "20", "dispel-ward"),
        ("myth.dumbstruck", "Dumbstruck", 0, 0.70, TargetMode.SingleEnemy, "no", "stun"),
        ("myth.inkstone-sentinel", "Inkstone Sentinel", 4, 0.80, TargetMode.SingleEnemy, "no", "d250-340 | s70[life] s70[death]"),
        ("myth.twice-told-knight", "Twice-Told Knight", 5, 0.80, TargetMode.SingleEnemy, "40", "d50 d445"),
        ("life.kind-word", "Kind Word", 0, 0.90, TargetMode.SelfOrAlly, "any", "h120"),
        ("life.thistle-kit", "Thistle Kit", 1, 0.90, TargetMode.SingleEnemy, "any", "d65-105"),
        ("life.acorn-squire", "Acorn Squire", 2, 0.90, TargetMode.SingleEnemy, "any", "d155-195"),
        ("life.honeydew-draught", "Honeydew Draught", 2, 1.00, TargetMode.SelfOrAlly, "no", "h420"),
        ("life.gentle-rain", "Gentle Rain", 3, 0.90, TargetMode.AllAllies, "no", "h465"),
        ("life.springwell", "Springwell", 4, 0.90, TargetMode.SelfOrAlly, "no", "h860"),
        ("life.topiary-sentinel", "Topiary Sentinel", 4, 0.90, TargetMode.SingleEnemy, "no", "d255-285 | s70[death] s70[myth]"),
        ("life.mossback-bear", "Mossback Bear", 5, 0.90, TargetMode.SingleEnemy, "40", "d420-500"),
        ("life.orchard-warden", "Orchard Warden", 6, 0.90, TargetMode.SingleEnemy, "40", "d515-595"),
        ("death.restless-plate", "Restless Plate", 0, 1.00, TargetMode.SelfOrAlly, "any", "s70[life] s70[myth]"),
        ("death.ill-omen", "Ill Omen", 0, 1.00, TargetMode.SingleEnemy, "20", "t30[]"),
        ("death.false-epitaph", "False Epitaph", 1, 1.00, TargetMode.SingleEnemy, "no", "t70[] | t30[]"),
        ("death.marrow-leech", "Marrow Leech", 2, 0.85, TargetMode.SingleEnemy, "any", "d160~0.5"),
        ("death.moth-eaten-regent", "Moth-Eaten Regent", 4, 0.85, TargetMode.SingleEnemy, "30", "d335~0.5"),
        ("death.gravestone-sentinel", "Gravestone Sentinel", 4, 0.85, TargetMode.SingleEnemy, "no", "d245-305 | s70[life] s70[myth]"),
        ("death.midnight-usher", "Midnight Usher", 6, 0.85, TargetMode.SingleEnemy, "50", "d500~0.5"),
        ("death.raven-parliament", "Raven Parliament", 7, 0.85, TargetMode.AllEnemies, "no", "d590~0.5"),
        ("balance.audit-mark", "Audit Mark", 0, 1.00, TargetMode.SingleEnemy, "20", "t30[]"),
        ("balance.threefold-ward", "Threefold Ward", 0, 1.00, TargetMode.SelfOrAlly, "1", "s50[death] s50[myth] s50[life]"),
        ("balance.triune-edge", "Triune Edge", 1, 1.00, TargetMode.SelfOrAlly, "30", "b35[fire] b35[ice] b35[storm]"),
        ("balance.threefold-edge", "Threefold Edge", 1, 1.00, TargetMode.SelfOrAlly, "30", "b35[death] b35[myth] b35[life]"),
        ("balance.threefold-snare", "Threefold Snare", 1, 1.00, TargetMode.SingleEnemy, "20", "t30[death] t30[myth] t30[life]"),
        ("balance.abacus-beetle", "Abacus Beetle", 1, 0.85, TargetMode.SingleEnemy, "any", "d65-105"),
        ("balance.dune-skipper", "Dune Skipper", 3, 0.85, TargetMode.SingleEnemy, "any", "d245-305"),
        ("balance.clockwork-arbiter", "Clockwork Arbiter", 4, 0.85, TargetMode.SingleEnemy, "30", "d345-405"),
        ("balance.scalebearer-titan", "Scalebearer Titan", 6, 0.85, TargetMode.SingleEnemy, "50", "d445 w20[] w20[]"),
        ("balance.equinox-flare", "Equinox Flare", 7, 0.85, TargetMode.AllEnemies, "no", "d665"),
    };

    private static string Schools(IReadOnlyList<string>? s) => "[" + string.Join("/", s ?? Array.Empty<string>()) + "]";

    private static string Show(SpellEffect e) => e switch
    {
        DamageEffect d => (d.IsRange ? $"d{d.Min}-{d.Max}" : $"d{d.Min}") + (d.DrainPercent > 0 ? $"~{d.DrainPercent:0.##}" : ""),
        DotEffect o => $"o{o.PerTick}x{o.Ticks}",
        ShieldEffect s => $"s{Math.Round(s.Percent * 100)}{Schools(s.Schools)}",
        TrapEffect t => $"t{Math.Round(t.Percent * 100)}{Schools(t.Schools)}",
        BladeEffect b => $"b{Math.Round(b.Percent * 100)}{Schools(b.Schools)}",
        WeaknessEffect w => $"w{Math.Round(w.Percent * 100)}{Schools(w.Schools)}",
        HealEffect h => $"h{h.Amount}",
        StunEffect => "stun",
        DispelEffect x => $"dispel-{x.Kind.ToString().ToLowerInvariant()}",
        _ => throw new InvalidOperationException(e.GetType().Name),
    };

    private static string Show(Spell s) =>
        string.Join(" ", s.Effects.Select(Show)) + (s.CasterEffects.Count > 0 ? " | " + string.Join(" ", s.CasterEffects.Select(Show)) : "");

    [Fact]
    public void There_are_53_new_cards_each_in_the_pack_once_with_its_own_school_in_the_id()
    {
        Assert.Equal(53, Cards.Length);
        Assert.Equal(Cards.Length, Cards.Select(c => c.Id).Distinct().Count());
        Assert.Equal(Cards.Length, Cards.Select(c => c.Name).Distinct().Count());
        foreach (var c in Cards)
        {
            var s = Pack.Spell(c.Id);
            Assert.Equal(c.Id.Split('.')[0], s.SchoolId);
            Assert.Equal(c.Name, s.Name);
        }
        // Per school, as the spec's tables list them (Fire 5, Ice 9, Storm 7, Myth 5, Life 9, Death 8, Balance 10).
        var bySchool = Cards.GroupBy(c => c.Id.Split('.')[0]).ToDictionary(g => g.Key, g => g.Count());
        Assert.Equal(new[] { 5, 9, 7, 5, 9, 8, 10 }, new[] { "fire", "ice", "storm", "myth", "life", "death", "balance" }.Select(k => bySchool[k]).ToArray());
    }

    [Fact]
    public void Every_new_card_has_the_pips_accuracy_target_permission_and_effects_of_the_spec()
    {
        foreach (var c in Cards)
        {
            var s = Pack.Spell(c.Id);
            Assert.True(c.Pips == s.PipCost, $"{c.Id} pips");
            Assert.True(Math.Abs(c.Acc - s.Accuracy) < 1e-9, $"{c.Id} accuracy {s.Accuracy}");
            Assert.True(c.Mode == s.Mode, $"{c.Id} target {s.Mode}");
            Assert.True(s.AllowedInPvE, $"{c.Id} pve");
            switch (c.Pvp)
            {
                case "any": Assert.True(s.AllowedInPvP && s.PvPLevel is null, $"{c.Id} pvp any"); break;
                case "no" when !PvpHouseRuleTests.HitsEveryEnemy(s): Assert.True(s.AllowedInPvP && s.PvPLevel is null, $"{c.Id} pvp by the house rule"); break;
                case "no": Assert.False(s.AllowedInPvP, $"{c.Id} pvp no"); Assert.Null(s.PvPLevel); break;
                default: Assert.True(s.AllowedInPvP && s.PvPLevel == int.Parse(c.Pvp), $"{c.Id} pvp level {s.PvPLevel}"); break;
            }
            Assert.Equal(c.Fx, Show(s));
            Assert.Null(s.MaxCopies);
        }
    }

    [Fact]
    public void The_new_cards_survive_save_and_load_including_drains_and_caster_effects()
    {
        var again = ContentPackLoader.Load(ContentPackWriter.Serialize(Pack));
        ContentPackStructuralAssert.AssertEqual(Pack, again);
        foreach (var c in Cards) Assert.Equal(c.Fx, Show(again.Spell(c.Id)));
    }

    [Fact]
    public void Drains_and_caster_effects_are_on_exactly_the_cards_the_spec_gives_them()
    {
        Assert.Equal(
            new[] { "death.marrow-leech", "death.moth-eaten-regent", "death.midnight-usher", "death.raven-parliament" },
            Older.Where(s => s.Effects.OfType<DamageEffect>().Any(d => d.DrainPercent > 0)).Select(s => s.Id));
        Assert.Equal(
            new[] { "fire.kiln-sentinel", "ice.hoarbank-sentinel", "storm.lodestone-sentinel", "myth.inkstone-sentinel", "life.topiary-sentinel",
                    "death.false-epitaph", "death.gravestone-sentinel" },
            Older.Where(s => s.CasterEffects.Count > 0).Select(s => s.Id));
        // Only the Reshuffle is one per deck.
        Assert.Equal(new[] { "balance.tally-reset" }, Older.Where(s => s.MaxCopies is not null).Select(s => s.Id));
    }

    [Fact]
    public void No_new_name_is_a_wizard101_spell_name_or_a_whole_word_of_one()
    {
        // Real W101 spells seen on the user's sheets that sit close to a name we first picked: "Quench" (Fire) and "Snow Drift" (Ice).
        // Plus every name in the older guard (FoundationSampleCardTests). A pack name may not equal one, contain one as a word,
        // or be one run together ("Snowdrift" for "Snow Drift", "Quenchplate" for "Quench").
        var wiki = new[] { "Quench", "Snow Drift", "Threefold Fever", "Shadow Sentinel", "Dark Sentinel", "Glacial Shield", "Glacial Golem", "Volcanic Golem",
                           "Thermic Golem", "Ether Golem", "Legend Golem", "Dream Golem", "Helephant", "Colossus", "Kraken", "Stormzilla", "Triton",
                           "Minotaur", "Unicorn", "Satyr", "Centaur", "Wraith", "Vampire", "Ghoul", "Scarecrow", "Power Nova", "Spirit Shield",
                           "Spirit Blade", "Spirit Trap", "Elemental Blade", "Pierce", "Stun" };
        foreach (var c in Cards)
        {
            var squashed = c.Name.Replace(" ", "").Replace("-", "");
            foreach (var w in wiki)
            {
                var wSquashed = w.Replace(" ", "");
                Assert.False(string.Equals(c.Name, w, StringComparison.OrdinalIgnoreCase), $"{c.Name} equals the W101 spell {w}");
                Assert.False(squashed.Contains(wSquashed, StringComparison.OrdinalIgnoreCase) && wSquashed.Length >= 5,
                    $"{c.Name} contains the W101 spell name {w}");
            }
        }
    }

    [Fact]
    public void The_four_level_fixes_and_the_borrowed_names_are_free_for_the_new_cards()
    {
        // Worker 1's swap freed the display names "Triune Edge" and "Ward Breach"; each name is on exactly one card now.
        Assert.Single(Pack.Spells, s => s.Name == "Triune Edge" && s.VersionOf is null);
        Assert.Single(Pack.Spells, s => s.Name == "Ward Breach" && s.VersionOf is null);
        Assert.Equal("balance", Pack.Spell("balance.triune-edge").SchoolId);
        Assert.Equal("myth", Pack.Spell("myth.ward-breach").SchoolId);
        Assert.Equal(Pack.Spells.Count(s => s.VersionOf is null && !s.ItemOnly), Pack.Spells.Where(s => !s.ItemOnly).Select(s => s.Name).Distinct().Count());       // C7: an item card has the name of its card
    }

    // ---- the drain, as behaviour: the four pack cards heal the caster for EXACTLY half of the damage dealt ----------------------

    private static Combatant HurtDeathWizard()
    {
        // 1000 health, 7 plain pips (enough for the 6-pip card), hit for 500 first so a heal has room.
        var c = new Combatant("caster", "death", 1000, startingPips: 7);
        new TurnResolver(new ScriptedRandom(0.0)).CastAt(new DuelState(new[] { c }, new[] { new Combatant("x", "fire", 1) }),
            c, new Spell("hit", "hit", "fire", 0, 1.0, new DamageEffect(500)), new[] { c });
        Assert.Equal(500, c.Health);
        return c;
    }

    private static Combatant Warded(string name, double resistDeath = 0.0)
    {
        var foe = new Combatant(name, "life", 5000, resist: resistDeath > 0 ? new Dictionary<string, double> { ["death"] = resistDeath } : null);
        new TurnResolver(new ScriptedRandom(0.0)).CastAt(new DuelState(new[] { foe }, new[] { foe }), foe,
            new Spell("ward", "ward", "life", 0, 1.0, new ShieldEffect(0.5, new[] { "death" })), new[] { foe });
        return foe;
    }

    // card, damage printed, the foe's death ward is -50% (hand-worked): dealt, healed (half of dealt, rounded away from zero)
    [Theory]
    [InlineData("death.marrow-leech", 160, 80, 40)]          // 160 x 0.5 = 80; half = 40
    [InlineData("death.moth-eaten-regent", 335, 168, 84)]    // 335 x 0.5 = 167.5 -> 168 (away from zero); half = 84
    [InlineData("death.midnight-usher", 500, 250, 125)]      // 500 x 0.5 = 250; half = 125
    public void A_drain_card_heals_the_caster_for_exactly_half_of_the_damage_dealt_after_a_ward(string id, int printed, int dealt, int healed)
    {
        var spell = Pack.Spell(id);
        Assert.Equal(printed, spell.Effects.OfType<DamageEffect>().Single().Min);
        var caster = HurtDeathWizard();
        var foe = Warded("foe");
        var result = new TurnResolver(new ScriptedRandom(0.0)).CastAt(new DuelState(new[] { caster }, new[] { foe }), caster, spell, new[] { foe });
        Assert.Equal(dealt, result.TotalDamage);
        Assert.Equal(5000 - dealt, foe.Health);
        Assert.Equal(healed, result.CasterHealing);
        Assert.Equal(500 + healed, caster.Health);
        Assert.NotEqual(dealt, result.CasterHealing);                         // not the whole damage
        Assert.Equal((int)Math.Round(dealt / 2.0, MidpointRounding.AwayFromZero), result.CasterHealing);

        // Control: the same card with a drain of 1.0 (the old, wrong value) heals the whole damage, so this test would catch it.
        var wrong = new Spell(spell.Id, spell.Name, spell.SchoolId, spell.PipCost, spell.Accuracy, spell.Mode, new SpellEffect[] { new DamageEffect(printed) { DrainPercent = 1.0 } });
        var caster2 = HurtDeathWizard();
        var foe2 = Warded("foe2");
        var result2 = new TurnResolver(new ScriptedRandom(0.0)).CastAt(new DuelState(new[] { caster2 }, new[] { foe2 }), caster2, wrong, new[] { foe2 });
        Assert.Equal(dealt, result2.CasterHealing);
        Assert.NotEqual(healed, result2.CasterHealing);
    }

    [Fact]
    public void A_drain_counts_the_resist_a_miss_heals_nothing_and_the_crowd_drain_heals_half_of_each_hit()
    {
        // Resist 20% on top of the -50% ward: 160 x 0.5 x 0.8 = 64 dealt, 32 healed.
        var caster = HurtDeathWizard();
        var foe = Warded("foe", resistDeath: 0.2);
        var hit = new TurnResolver(new ScriptedRandom(0.0)).CastAt(new DuelState(new[] { caster }, new[] { foe }), caster, Pack.Spell("death.marrow-leech"), new[] { foe });
        Assert.Equal(64, hit.TotalDamage);
        Assert.Equal(32, hit.CasterHealing);
        Assert.Equal(532, caster.Health);

        // A miss (roll 0.9 against 0.85): no damage, no heal.
        var caster2 = HurtDeathWizard();
        var foe2 = Warded("foe2");
        var miss = new TurnResolver(new ScriptedRandom(0.9)).CastAt(new DuelState(new[] { caster2 }, new[] { foe2 }), caster2, Pack.Spell("death.marrow-leech"), new[] { foe2 });
        Assert.Equal(0, miss.TotalDamage);
        Assert.Equal(0, miss.CasterHealing);
        Assert.Equal(500, caster2.Health);

        // Raven Parliament (590, every enemy) against two warded foes: 295 each, 147.5 -> 148 healed per foe = 296.
        var caster3 = HurtDeathWizard();
        var a = Warded("a"); var b = Warded("b");
        var crowd = new TurnResolver(new ScriptedRandom(0.0)).CastAt(new DuelState(new[] { caster3 }, new[] { a, b }), caster3, Pack.Spell("death.raven-parliament"), new[] { a, b });
        Assert.Equal(new[] { 295, 295 }, crowd.Targets.Select(t => t.DamageDealt));
        Assert.Equal(new[] { 148, 148 }, crowd.Targets.Select(t => t.Drained));
        Assert.Equal(296, crowd.CasterHealing);
        Assert.Equal(796, caster3.Health);
    }
}
