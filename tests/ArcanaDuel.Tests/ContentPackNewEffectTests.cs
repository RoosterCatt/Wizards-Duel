using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>The card fields of version 0.6: what loads, how it maps, and that each wrong use is refused with the card's name.</summary>
public class ContentPackNewEffectTests
{
    /// <summary>One card with these effects (and what else the card says) in a pack of two schools.</summary>
    private static string Pack(string effects, string extra = "", string mode = "singleEnemy") => $$"""
        {
          "id": "p", "name": "P", "provenance": "original-authored",
          "schools": [ { "id": "fire", "name": "Fire" }, { "id": "ice", "name": "Ice" } ],
          "spells": [ { "id": "fire.x", "name": "X", "school": "fire", "pipCost": 1, "accuracy": 1, {{extra}} "targetMode": "{{mode}}", "effects": [ {{effects}} ] } ]
        }
        """;

    private static Spell Load(string effects, string extra = "", string mode = "singleEnemy")
    {
        var pack = ContentPackLoader.Load(Pack(effects, extra, mode));
        ContentPackStructuralAssert.AssertEqual(pack, ContentPackLoader.Load(ContentPackWriter.Serialize(pack)));   // and it survives saving
        return pack.Spells[0];
    }

    private static void Refused(string effects, string because, string extra = "")
    {
        var ex = Assert.Throws<ContentValidationException>(() => ContentPackLoader.Load(Pack(effects, extra)));
        Assert.Contains(ex.Errors, e => e.Contains("fire.x") && e.Contains(because));
    }

    [Fact]
    public void A_hit_can_have_a_school_of_its_own()
    {
        var s = Load("""{ "type": "damage", "amount": 290, "school": "ice" }, { "type": "dot", "perTick": 10, "ticks": 2, "school": "ice" }, { "type": "damage", "amount": 1 }""");
        Assert.Equal(["ice", "ice", "fire"], s.Effects.Select(s.DamageSchool));
        Refused("""{ "type": "damage", "amount": 1, "school": "moss" }""", "unknown school 'moss'");
        Refused("""{ "type": "heal", "amount": 1, "school": "ice" }""", "'school' is not valid");
    }

    [Fact]
    public void Over_time_takes_the_total_when_it_does_not_divide()
    {
        var s = Load("""{ "type": "dot", "total": 375, "ticks": 4 }, { "type": "hot", "total": 100, "ticks": 3 }""");
        Assert.Equal((375, 4, 94), s.Effects[0] is DotEffect d ? (d.Total, d.Ticks, d.PerTick) : default);      // 93.75
        Assert.Equal((100, 3, 33), s.Effects[1] is HotEffect h ? (h.Total, h.Ticks, h.PerTick) : default);      // 33.33
        Refused("""{ "type": "dot", "total": 375, "perTick": 94, "ticks": 4 }""", "'total' is not valid");
        Refused("""{ "type": "dot", "ticks": 4 }""", "missing required field 'perTick'");
        Refused("""{ "type": "dot", "total": -1, "ticks": 4 }""", "total must be >= 0");
    }

    [Fact]
    public void Charms_auras_and_globals()
    {
        var s = Load("""{ "type": "charm", "stat": "accuracy", "percent": -0.45 }, { "type": "charm", "stat": "pierce", "percent": 0.3, "schools": ["fire"] }""");
        Assert.Equal((Stat.Accuracy, -0.45), s.Effects[0] is CharmEffect a ? (a.Stat, a.Percent) : default);
        Assert.Equal(["fire"], Assert.IsType<CharmEffect>(s.Effects[1]).Schools!);
        Refused("""{ "type": "charm", "stat": "damage", "percent": 0.1 }""", "unknown stat 'damage'");      // that is a blade
        Refused("""{ "type": "charm", "percent": 0.1 }""", "missing required field 'stat'");

        s = Load("""{ "type": "aura", "modifiers": [ { "stat": "damage", "percent": 0.25, "school": "ice" }, { "stat": "healing", "percent": -0.5, "incoming": true } ], "rounds": 4 }""");
        Assert.Equal([new(Stat.Damage, 0.25, "ice"), new(Stat.Healing, -0.5, null, true)], Assert.IsType<AuraEffect>(s.Effects[0]).Modifiers);
        s = Load("""{ "type": "global", "modifiers": [ { "stat": "critical", "percent": 0.2, "school": "fire" } ] }""", mode: "self");
        Assert.Equal([new(Stat.Critical, 0.2, "fire")], Assert.IsType<GlobalEffect>(s.Effects[0]).Modifiers);

        Refused("""{ "type": "global", "modifiers": [] }""", "at least one entry");
        Refused("""{ "type": "global", "modifiers": [ { "stat": "luck", "percent": 1 } ] }""", "unknown stat 'luck'");
        Refused("""{ "type": "global", "modifiers": [ { "stat": "damage" } ] }""", "needs 'stat' and 'percent'");
        Refused("""{ "type": "global", "modifiers": [ { "stat": "pierce", "percent": 1, "incoming": true } ] }""", "only damage, healing and turn can be incoming");
        Refused("""{ "type": "global", "modifiers": [ { "stat": "damage", "percent": 1, "school": "moss" } ] }""", "unknown school 'moss'");
        Refused("""{ "type": "aura", "modifiers": [ { "stat": "damage", "percent": 1 } ] }""", "missing required field 'rounds'");
    }

    [Fact]
    public void Traps_stuns_stun_blocks_and_removals()
    {
        var s = Load("""
            { "type": "trap", "percent": 0.3, "overTimeOnly": true }, { "type": "trap", "percent": 0.3 }, { "type": "stun", "rounds": 2 }, { "type": "stun" },
            { "type": "stunBlock", "count": 2 }, { "type": "stunBlock" }, { "type": "dispel", "kind": "ward", "reach": "allHelpful" }, { "type": "dispel", "kind": "charm" }
            """);
        Assert.Equal([new TrapEffect(0.3) { OverTimeOnly = true }, new TrapEffect(0.3), new StunEffect(2), new StunEffect(), new StunBlockEffect(2), new StunBlockEffect(),
            new DispelEffect(DispelKind.Ward, DispelReach.AllHelpful), new DispelEffect(DispelKind.Charm)], s.Effects);
        Refused("""{ "type": "stun", "rounds": 0 }""", "rounds must be >= 1");
        Refused("""{ "type": "stunBlock", "count": 0 }""", "count must be >= 1");
        Refused("""{ "type": "dispel", "kind": "ward", "reach": "some" }""", "unknown reach 'some'");
        Refused("""{ "type": "shield", "percent": 0.3, "overTimeOnly": true }""", "'overTimeOnly' is not valid");
    }

    [Fact]
    public void Prisms_absorbs_dispels_of_a_school_and_what_is_handed_on()
    {
        var s = Load("""
            { "type": "prism", "from": "fire", "to": "ice" }, { "type": "prism", "from": "ice", "to": "random", "charm": true }, { "type": "absorb", "amount": 400 },
            { "type": "counter", "school": "ice" }, { "type": "detonate" }, { "type": "detonate", "count": 2, "percent": 0.5 }, { "type": "steal", "kind": "pip", "count": 2 },
            { "type": "push", "kind": "overTime" }, { "type": "cleanse", "kind": "charm" }, { "type": "shorten" }, { "type": "pips", "count": -2 }, { "type": "dot", "total": 300, "ticks": 5, "atEnd": true }
            """);
        Assert.Equal([new PrismEffect("fire", "ice"), new PrismEffect("ice", "random", IsCharm: true), new AbsorbEffect(400), new CounterEffect("ice"), new DetonateEffect(),
            new DetonateEffect(2, 0.5), new StealEffect(Hanging.Pip, 2), new PushEffect(Hanging.OverTime), new CleanseEffect(Hanging.Charm), new ShortenEffect(), new PipsEffect(-2),
            DotEffect.After(300, 5)], s.Effects);
        Refused("""{ "type": "prism", "from": "fire" }""", "missing required field 'to'");
        Refused("""{ "type": "prism", "from": "moss", "to": "ice" }""", "unknown school 'moss'");
        Refused("""{ "type": "counter", "school": "random" }""", "unknown school 'random'");
        Refused("""{ "type": "push", "kind": "pip" }""", "unknown kind 'pip'");
        Refused("""{ "type": "steal", "kind": "hat" }""", "unknown kind 'hat'");
        Refused("""{ "type": "steal", "kind": "ward", "count": 0 }""", "count must be >= 1");
        Refused("""{ "type": "pips", "count": 0 }""", "count must not be 0");
        Refused("""{ "type": "absorb", "amount": 4, "percent": 1 }""", "'percent' is not valid");
    }

    [Fact]
    public void X_cards_damage_to_oneself_and_hits_by_chance()
    {
        const string hit = """{ "type": "damage", "amount": 5 }""";
        var s = Load(hit, """ "x": true, "selfHits": [ { "type": "damage", "amount": 250 } ], """);
        Assert.Equal((true, 250), (s.IsX, Assert.Single(s.SelfHits).Amount));
        s = Load("""{ "type": "damage", "amount": 5, "school": "random" }, { "type": "damage", "amount": 1, "or": [ { "type": "damage", "min": 2, "max": 3, "school": "ice" } ] }""");
        Assert.Equal("random", ((DamageEffect)s.Effects[0]).School);
        Assert.Equal((2, 3, "ice"), ((DamageEffect)s.Effects[1]).Or.Select(o => (o.Min, o.Max, o.School)).Single());

        Refused(hit, "selfHits can only be of the type 'damage'", """ "selfHits": [ { "type": "heal", "amount": 250 } ], """);
        Refused(hit, "selfHits must have at least one effect", """ "selfHits": [], """);
        Refused("""{ "type": "damage", "amount": 1, "or": [ { "type": "heal", "amount": 5 } ] }""", "or must list further effects");
        Refused("""{ "type": "damage", "amount": 1, "or": [ { "type": "damage", "amount": 5, "school": "moss" } ] }""", "unknown school 'moss'");
    }

    [Fact]
    public void School_pips()
    {
        const string hit = """{ "type": "damage", "amount": 5 }""";
        Assert.Equal(["ice", "fire"], Load(hit, """ "schoolPips": ["ice", "fire"], """).SchoolPips);
        Assert.Empty(Load(hit).SchoolPips);
        Refused(hit, "unknown school 'moss' in schoolPips", """ "schoolPips": ["moss"], """);
        Refused(hit, "schoolPips must have at least one entry", """ "schoolPips": [], """);
        Refused(hit, "an x card has no schoolPips", """ "x": true, "schoolPips": ["ice"], """);
    }

    [Fact]
    public void Trades_and_cards_that_are_stronger_when_something_is_there()
    {
        var s = Load("""
            { "type": "trade", "needs": [ { "what": "harmfulWard" }, { "what": "healOverTime", "count": 2, "on": "caster", "take": "nothing" } ], "times": 3,
              "then": [ { "type": "hot", "total": 100, "ticks": 3 } ], "toCaster": true }
            """);
        Assert.Equal(new TradeEffect([new Need(Thing.HarmfulWard), new Need(Thing.HealOverTime, 2, OnCaster: true) { Taking = Taking.Nothing }], 3, [HotEffect.Over(100, 3)])
            { ToCaster = true }, s.Effects[0]);
        Assert.Equal(1, ((TradeEffect)Load("""{ "type": "trade", "needs": [ { "what": "anyAura" } ], "then": [ { "type": "stunBlock" } ] }""").Effects[0]).Times);

        const string hit = """{ "type": "heal", "amount": 5 }""";
        var b = Load(hit, """
             "better": { "needs": [ { "what": "health", "count": 25, "atMost": true, "take": "nothing" }, { "what": "stunBlock", "take": "all" } ], "one": true,
               "effects": [ { "type": "heal", "amount": 9 } ], "also": [ { "targetMode": "allAllies", "effects": [ { "type": "heal", "amount": 7 } ] } ] },
            """).Better!;
        Assert.Equal([new Need(Thing.Health, 25) { AtMost = true, Taking = Taking.Nothing }, new Need(Thing.StunBlock) { Taking = Taking.All }], b.Needs);
        Assert.Equal((true, 9, 7), (b.One, ((HealEffect)b.Effects[0]).Amount, ((HealEffect)b.Also[0].Effects[0]).Amount));

        Refused("""{ "type": "trade", "then": [ { "type": "stunBlock" } ] }""", "missing required field 'needs'");
        Refused("""{ "type": "trade", "needs": [], "then": [ { "type": "stunBlock" } ] }""", "needs must have at least one entry");
        Refused("""{ "type": "trade", "needs": [ { "what": "hat" } ], "then": [ { "type": "stunBlock" } ] }""", "unknown what 'hat'");
        Refused("""{ "type": "trade", "needs": [ { "what": "anyWard", "on": "moon" } ], "then": [ { "type": "stunBlock" } ] }""", "unknown on 'moon'");
        Refused("""{ "type": "trade", "needs": [ { "what": "anyWard", "take": "some" } ], "then": [ { "type": "stunBlock" } ] }""", "unknown take 'some'");
        Refused("""{ "type": "trade", "needs": [ { "what": "health", "count": 25 } ], "then": [ { "type": "stunBlock" } ] }""", "cannot be taken");
        Refused("""{ "type": "trade", "needs": [ { "what": "anyWard", "take": "nothing" } ], "then": [] }""", "then must have at least one effect");
        Refused("""{ "type": "trade", "needs": [ { "what": "anyWard" } ], "then": [ { "type": "hug" } ] }""", "unknown effect type 'hug'");
        Refused("""{ "type": "trade", "needs": [ { "what": "anyWard" } ], "toCaster": true, "then": [ { "type": "damage", "amount": 3 } ] }""", "cannot damage the caster");
        Refused(hit, "better must have at least one effect", """ "better": { "needs": [ { "what": "anyWard" } ], "effects": [] }, """);
        Refused(hit, "unknown what 'hat'", """ "better": { "needs": [ { "what": "hat" } ], "effects": [ { "type": "heal", "amount": 9 } ] }, """);
    }

    [Fact]
    public void Small_effects_of_the_trade_cards()
    {
        var s = Load("""
            { "type": "healWard", "percent": -0.6 }, { "type": "lengthen", "kind": "heal", "count": 2, "rounds": 3 }, { "type": "lengthen", "kind": "damage" },
            { "type": "openBlades", "count": 3 }, { "type": "loseHealth", "percent": 0.05 }, { "type": "push", "kind": "ward", "school": "ice" },
            { "type": "pips", "count": 2, "power": true }, { "type": "oneOf", "of": [ { "type": "trap", "percent": 0.15 }, { "type": "trap", "percent": 0.3 } ] },
            { "type": "weakness", "percent": 0.3, "schools": ["target"] }
            """);
        Assert.Equal([new HealWardEffect(-0.6), new LengthenEffect(true, 2, 3), new LengthenEffect(false), new OpenBladesEffect(3), new LoseHealthEffect(0.05),
            new PushEffect(Hanging.Ward) { School = "ice" }, new PipsEffect(2) { Power = true }, new OneOfEffect([new TrapEffect(0.15), new TrapEffect(0.3)])], s.Effects.Take(8));
        Assert.Equal(["target"], ((WeaknessEffect)s.Effects[8]).Schools!);
        Refused("""{ "type": "lengthen", "kind": "hat" }""", "unknown kind 'hat'");
        Refused("""{ "type": "push", "kind": "charm", "school": "ice" }""", "only a pushed ward can change its school");
        Refused("""{ "type": "oneOf", "of": [ { "type": "damage", "amount": 3 }, { "type": "trap", "percent": 0.3 } ] }""", "direct hits belong in 'or'");
        Refused("""{ "type": "oneOf", "of": [ { "type": "trap", "percent": 0.3 } ] }""", "of must have at least two effects");
        Refused("""{ "type": "loseHealth", "percent": 5 }""", "percent must be above 0 and at most 1");
    }

    [Fact]
    public void A_weakness_or_shield_for_the_targets_school_can_have_another_number_for_balance()
    {
        var s = Load("""{ "type": "weakness", "percent": 0.45, "schools": ["target"], "onBalance": 0.5 }, { "type": "shield", "percent": 0.4, "schools": ["target"], "onBalance": 0.3 }""");
        Assert.Equal((0.5, 0.3), (((WeaknessEffect)s.Effects[0]).OnBalance, ((ShieldEffect)s.Effects[1]).OnBalance));
        Refused("""{ "type": "weakness", "percent": 0.45, "onBalance": 0.5 }""", "onBalance needs the schools ['target']");
        Refused("""{ "type": "shield", "percent": 0.45, "schools": ["target"], "onBalance": 1.5 }""", "onBalance must be between 0 and 1");
        Refused("""{ "type": "trap", "percent": 0.45, "schools": ["target"], "onBalance": 0.5 }""", "'onBalance' is not valid");
    }

    [Fact]
    public void Enchants()
    {
        EnchantEffect One(string what) => Assert.IsType<EnchantEffect>(Assert.Single(Load($$"""{ "type": "enchant", "enchant": { {{what}} } }""", mode: "self").Effects));
        Assert.Equal(new EnchantEffect { Damage = 275 }, One(""" "damage": 275 """));
        Assert.Equal(new EnchantEffect { Healing = 150 }, One(""" "healing": 150 """));
        Assert.Equal(new EnchantEffect { Accuracy = 0.25, Pierce = 0.1 }, One(""" "accuracy": 0.25, "pierce": 0.1 """));
        Assert.Equal(new EnchantEffect { Blade = 0.1 }, One(""" "blade": 0.1 """));
        Assert.Equal(new EnchantEffect { Trap = 0.1 }, One(""" "trap": 0.1 """));
        Assert.Equal(new EnchantEffect { Protects = Protection.Harmful }, One(""" "protects": "harmful" """));
        Assert.Equal(new EnchantEffect { Cloaks = true }, One(""" "cloaks": true """));
        Assert.Equal(new EnchantEffect { Delay = Delay.After, MorePips = 4 }, One(""" "delay": "after", "morePips": 4 """));

        const string into = """ "into": { "id": "fire.y", "name": "Y", "school": "fire", "pipCost": 4, "accuracy": 0.75, "targetMode": "singleEnemy", "effects": [ { "type": "damage", "amount": 400 } ] } """;
        var mutate = One(""" "from": "fire.x", """ + into);
        Assert.Equal(("fire.x", "fire.y", 400), (mutate.From, mutate.Into!.Id, ((DamageEffect)mutate.Into.Effects[0]).Min));

        void No(string what, string because, string more = "")
        {
            var ex = Assert.Throws<ContentValidationException>(() => ContentPackLoader.Load(Pack($$"""{ "type": "enchant", "enchant": { {{what}} } }{{more}}""", mode: "self")));
            Assert.Contains(ex.Errors, e => e.Contains("fire.x") && e.Contains(because));
        }
        No("", "does nothing");
        No(""" "damage": 5, "healing": 5 """, "does one thing");
        No(""" "protects": "nobody" """, "unknown protects 'nobody'");
        No(""" "delay": "never" """, "unknown delay 'never'");
        No(""" "from": "fire.hat", """ + into, "unknown spell 'fire.hat'");
        No(""" "from": "fire.x" """, "'from' and 'into' go together");
        No(""" "from": "fire.x", """ + into.Replace("fire.y", "fire.x"), "duplicate spell id 'fire.x'");
        No(""" "from": "fire.x", """ + into.Replace("400", "-4"), "amount must be >= 0");
        No(""" "damage": 5 """, "an enchant stands alone", """, { "type": "heal", "amount": 5 }""");
        Refused("""{ "type": "enchant", "enchant": { "damage": 5 } }""", "needs targetMode 'self'");
        Refused("""{ "type": "enchant" }""", "missing required field 'enchant'");
    }

    [Fact]
    public void A_card_can_do_more_to_a_whole_team()
    {
        const string hit = """{ "type": "damage", "amount": 5 }""";
        var s = Load(hit, """ "also": [ { "targetMode": "allAllies", "effects": [ { "type": "heal", "amount": 7 } ] } ], """);
        var part = Assert.Single(s.Also);
        Assert.Equal(TargetMode.AllAllies, part.Mode);
        Assert.Equal([new HealEffect(7)], part.Effects);
        Assert.False(part.First);
        Assert.True(Load(hit, """ "also": [ { "targetMode": "allEnemies", "first": true, "effects": [ { "type": "trap", "percent": 0.3 } ] } ], """).Also[0].First);

        Refused(hit, "targetMode must be 'allEnemies' or 'allAllies'", """ "also": [ { "targetMode": "singleEnemy", "effects": [ { "type": "heal", "amount": 7 } ] } ], """);
        Refused(hit, "must have at least one effect", """ "also": [ { "targetMode": "allAllies", "effects": [] } ], """);
        Refused(hit, "unknown effect type 'hug'", """ "also": [ { "targetMode": "allAllies", "effects": [ { "type": "hug" } ] } ], """);
    }

    [Fact]
    public void Shadow_pips_pacts_and_forms()
    {
        var s = Load("""{ "type": "damage", "amount": 75 }, { "type": "pips", "count": 1, "school": "ice" }, { "type": "pips", "count": 1, "shadow": true }""",
            """ "shadowPips": 1, "casterEffects": [ { "type": "aura", "modifiers": [ { "stat": "intercept", "percent": 0.5 } ], "rounds": 3, "form": true }, { "type": "pact", "what": "helpfulWard", "percent": 0.1, "on": "caster" } ], """);
        Assert.Equal((1, "ice", true), (s.ShadowPips, ((PipsEffect)s.Effects[1]).School, ((PipsEffect)s.Effects[2]).Shadow));
        Assert.True(s.CasterEffects[0] is AuraEffect { IsForm: true, Rounds: 3 });
        Assert.Equal(new PactEffect(Thing.HelpfulWard, 0.1, OnCaster: true), s.CasterEffects[1]);

        Refused("""{ "type": "heal", "amount": 1 }""", "shadowPips must be 1 or 2 (was 3)", """ "shadowPips": 3, """);
        Refused("""{ "type": "pips", "count": 1, "school": "ice", "shadow": true }""", "pips are power pips, of a school or shadow pips");
        Refused("""{ "type": "pips", "count": -1, "shadow": true }""", "only when it gives them");
        Refused("""{ "type": "pips", "count": 1, "school": "moss" }""", "unknown school 'moss'");
        Refused("""{ "type": "pact", "what": "health", "percent": 0.05 }""", "a pact cannot ask for 'health'");
        Refused("""{ "type": "pact", "what": "helpfulWard", "percent": 0.05, "on": "everybody" }""", "unknown on 'everybody'");
        Refused("""{ "type": "pact", "what": "helpfulWard", "percent": 2 }""", "percent must be above 0 and at most 1");
        Refused("""{ "type": "aura", "rounds": 3, "form": true }""", "a form needs modifiers");
    }

    [Fact]
    public void Taunts_choices_and_the_single_ones()
    {
        var s = Load("""{ "type": "taunt", "rounds": 2 }, { "type": "pacify", "rounds": 1 }, { "type": "beguile" }, { "type": "confuse", "percent": 0.5 }, { "type": "guardian", "percent": 0.15 }, { "type": "absorbToBlade", "percent": 0.1, "school": "ice" }, { "type": "damage", "amount": 50, "perTargetPip": true }, { "type": "damage", "amount": 145, "backfires": 0.2 }""");
        Assert.Equal([new ThreatEffect(2), new ThreatEffect(-1), new BeguileEffect(), new ConfuseEffect(0.5), new GuardianEffect(0.15), new AbsorbToBladeEffect(0.1, "ice")], s.Effects.Take(6));
        Assert.True(s.Effects[6] is DamageEffect { PerTargetPip: true, Backfires: 0 } && s.Effects[7] is DamageEffect { PerTargetPip: false, Backfires: 0.2 });
        Assert.Equal(TargetMode.OtherAlly, Load("""{ "type": "pacify", "rounds": 1 }""", mode: "otherAlly").Mode);
        var aura = (AuraEffect)Load("""{ "type": "aura", "pipFromRank": 6, "power": true, "rounds": 4 }""").Effects[0];
        Assert.Equal((6, true, 4), (aura.PipFromRank, aura.PowerFromRank, aura.Rounds));
        Assert.Equal("ice", ((AuraEffect)Load("""{ "type": "aura", "modifiers": [ { "stat": "turn", "percent": 0, "school": "fire", "to": "ice" } ], "rounds": 4 }""").Effects[0]).Modifiers[0].To);

        Refused("""{ "type": "taunt" }""", "missing required field 'rounds'");
        Refused("""{ "type": "damage", "amount": 1, "backfires": 1 }""", "backfires must be between 0 and 1");
        Refused("""{ "type": "heal", "amount": 1, "backfires": 0.2 }""", "'backfires' is not valid");
        Refused("""{ "type": "aura", "modifiers": [ { "stat": "turn", "percent": 0, "school": "fire" } ], "rounds": 4 }""", "'turn' needs a 'school' and the school 'to'");
        Refused("""{ "type": "aura", "modifiers": [ { "stat": "damage", "percent": 0.1, "to": "ice" } ], "rounds": 4 }""", "nothing else has a 'to'");
        Refused("""{ "type": "aura", "pipFromRank": 0, "rounds": 4 }""", "pipFromRank must be >= 1");
        Refused("""{ "type": "polymorph", "shape": "shape.x", "rounds": 6 }""", "a polymorph stands alone on a card for 'self'");
    }

    [Fact]
    public void Shapes_have_cards_of_their_own()
    {
        static string With(string shape) => Pack("""{ "type": "polymorph", "shape": "shape.cat", "rounds": 6 }""", mode: "self").TrimEnd()[..^1] + $$""", "shapes": [ {{shape}} ] }""";
        static void No(string shape, string because) => Assert.Contains(Assert.Throws<ContentValidationException>(() => ContentPackLoader.Load(With(shape))).Errors, e => e.Contains(because));
        const string more = """, "minionSpells": [ { "id": "minion.lick", "name": "Lick", "school": "ice", "pipCost": 0, "accuracy": 1, "targetMode": "singleEnemy", "effects": [ { "type": "damage", "amount": 9 } ] } ] }""";
        string good = With("""{ "id": "shape.cat", "name": "Cat", "school": "ice", "maxHealth": 900, "resist": { "fire": 0.3 }, "critChance": 0.1, "modifiers": [ { "stat": "damage", "percent": 0.2, "school": "ice", "incoming": true } ], "cards": [ { "spell": "minion.lick", "copies": 3 } ] }""").TrimEnd()[..^1] + more;
        foreach (var pack in new[] { ContentPackLoader.Load(good), ContentPackLoader.Load(ContentPackWriter.Serialize(ContentPackLoader.Load(good))) })
        {
            var cat = Assert.Single(pack.Shapes);
            Assert.Equal(("shape.cat", "Cat", "ice", 900, 0.3, 0.1, 0.0, 3), (cat.Id, cat.Name, cat.SchoolId, cat.MaxHealth, cat.Resist["fire"], cat.CritChance, cat.PowerPipChance, cat.Cards.Count));
            Assert.All(cat.Cards, c => Assert.Equal("minion.lick", c.Id));
            Assert.Equal(new Modifier(Stat.Damage, 0.2, "ice", Incoming: true), Assert.Single(cat.Modifiers));
            Assert.Equal((cat, 6), pack.Spells[0].Effects[0] is ShapeEffect e ? (e.Kind, e.Rounds) : default);
        }

        No("""{ "id": "shape.dog", "name": "Dog", "school": "ice", "maxHealth": 900, "cards": [ { "spell": "fire.x", "copies": 1 } ] }""", "unknown shape 'shape.cat'");
        No("""{ "id": "shape.cat", "name": "Cat", "school": "ice", "maxHealth": 900, "cards": [ { "spell": "fire.x", "copies": 1 } ] }""", "'fire.x' brings a minion or another shape");
        No("""{ "id": "shape.cat", "name": "Cat", "school": "moss", "maxHealth": 0, "cards": [] }""", "needs cards");
        No("""{ "id": "shape.cat", "name": "Cat", "school": "ice", "maxHealth": 0, "cards": [ { "spell": "fire.y", "copies": 1 } ] }""", "maxHealth must be >= 1");
        No("""{ "id": "shape.cat", "name": "Cat", "school": "ice", "maxHealth": 9, "cards": [ { "spell": "fire.y", "copies": 1 } ] }""", "unknown spell 'fire.y'");
    }
}
