using System.Security.Cryptography;
using System.Text;
using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// C7 W1: gear carries every stat of the gear data, <see cref="StatAggregator"/> sums them, and the effectful ones change a duel.
/// Every expected number is worked by hand from the inputs in the test (never read back from the code); each rule has a control that
/// fails when the rule breaks. The load-bearing control is <see cref="NoGear_RollsExactlyAsBefore"/>: duels without gear roll as they did
/// on C6 (ea16bca).
/// </summary>
public class GearStatTests
{
    private const string Fire = "fire";
    private const string Ice = "ice";

    private static Gear Piece(string id = "g") => new(id, id);

    private static Combatant Wizard(string school, params Gear[] gear) =>
        new CharacterBuild("W", school) { BaseMaxHealth = 1000, BaseStartingPips = 7, Gear = gear }.Build();

    private static Combatant Foe(params Gear[] gear) => Wizard(Ice, gear);

    private static Spell Strike(string school = Fire, double accuracy = 1.0) =>
        new($"{school}.strike", "Strike", school, 1, accuracy, new DamageEffect(100));

    private static (DuelState Duel, TurnResolver Resolver) Arena(Combatant a, Combatant b, params double[] rolls) =>
        (new DuelState(new[] { a }, new[] { b }), new TurnResolver(new ScriptedRandom(rolls)));

    private static int Hit(Combatant caster, Combatant target, Spell spell, params double[] rolls)
    {
        var (duel, resolver) = Arena(caster, target, rolls);
        return resolver.Cast(duel, caster, spell, target).DamageDealt;
    }

    private static EffectiveStats Base() => new(
        MaxHealth: 500, StartingPips: 2, StartingPowerPips: 1,
        AccuracyBonus: 0.0, CritChance: 0.10, BlockChance: 0.10, Pierce: 0.05, PowerPipChance: 0.20,
        Resist: new Dictionary<string, double> { ["fire"] = 0.25 }, DamageBoost: 0.05, HealingOut: 0.10, HealingIn: 0.0);

    // ---- the record ------------------------------------------------------------------------

    [Fact]
    public void Gear_new_fields_default_to_neutral()
    {
        var g = Piece();
        Assert.Equal(0.0, g.DamageBoost);
        Assert.Equal(0.0, g.HealingOut);
        Assert.Equal(0.0, g.HealingIn);
        Assert.Equal(0, g.StartingPips);
        Assert.Equal(0, g.StartingPowerPips);
        Assert.Empty(g.DamageBySchool);
        Assert.Empty(g.AccuracyBySchool);
        Assert.Empty(g.CritBySchool);
        Assert.Empty(g.BlockBySchool);
        Assert.Empty(g.PierceBySchool);
        Assert.Equal(0, g.MaxMana);
        Assert.Null(g.DeckSize);
        Assert.Null(g.MaxCopies);
        Assert.Null(g.MaxSchoolCopies);
        Assert.Null(g.Sideboard);
        Assert.Empty(g.ItemCards);
        Assert.Equal("", g.Slot);
        Assert.Equal("", g.School);
        Assert.False(g.SchoolOnly);
        Assert.Equal(0, g.Level);
        Assert.Equal("", g.Look);
    }

    // ---- aggregation -----------------------------------------------------------------------

    [Fact]
    public void Two_pieces_sum_the_new_flat_stats_additively()
    {
        var a = Piece("a") with { DamageBoost = 0.10, HealingOut = 0.20, HealingIn = 0.30, StartingPips = 1, StartingPowerPips = 1 };
        var b = Piece("b") with { DamageBoost = 0.15, HealingOut = 0.05, StartingPips = 2 };
        var r = StatAggregator.Aggregate(Base(), 1, 0, new[] { a, b });
        Assert.Equal(0.30, r.DamageBoost, 10);      // 0.05 + 0.10 + 0.15
        Assert.Equal(0.35, r.HealingOut, 10);       // 0.10 + 0.20 + 0.05
        Assert.Equal(0.30, r.HealingIn, 10);        // 0.00 + 0.30 + 0.00
        Assert.Equal(5, r.StartingPips);            // 2 + 1 + 2
        Assert.Equal(2, r.StartingPowerPips);       // 1 + 1 + 0
    }

    [Fact]
    public void Damage_and_healing_boosts_are_not_clamped()
    {
        var r = StatAggregator.Aggregate(Base(), 1, 0, new[] { Piece() with { DamageBoost = 3.0, HealingOut = -2.0, HealingIn = 5.0 } });
        Assert.Equal(3.05, r.DamageBoost, 10);
        Assert.Equal(-1.90, r.HealingOut, 10);
        Assert.Equal(5.0, r.HealingIn, 10);
    }

    [Fact]
    public void Per_school_stats_sum_per_school_and_clamp_only_crit_block_pierce()
    {
        var a = Piece("a") with
        {
            DamageBySchool = new Dictionary<string, double> { [Fire] = 0.80, [Ice] = 0.10 },
            AccuracyBySchool = new Dictionary<string, double> { [Fire] = 2.0 },
            CritBySchool = new Dictionary<string, double> { [Fire] = 0.70, [Ice] = 0.20 },
            BlockBySchool = new Dictionary<string, double> { [Fire] = -0.30 },
            PierceBySchool = new Dictionary<string, double> { [Ice] = 0.40 },
        };
        var b = Piece("b") with
        {
            DamageBySchool = new Dictionary<string, double> { [Fire] = 0.90 },
            AccuracyBySchool = new Dictionary<string, double> { [Fire] = 1.0 },
            CritBySchool = new Dictionary<string, double> { [Fire] = 0.60 },
            BlockBySchool = new Dictionary<string, double> { [Fire] = 0.10 },
            PierceBySchool = new Dictionary<string, double> { [Ice] = 0.70 },
        };
        var r = StatAggregator.Aggregate(Base(), 1, 0, new[] { a, b });
        Assert.Equal(1.70, r.DamageBySchool[Fire], 10);     // 0.80 + 0.90, unclamped
        Assert.Equal(0.10, r.DamageBySchool[Ice], 10);
        Assert.Equal(3.0, r.AccuracyBySchool[Fire], 10);    // 2.0 + 1.0, unclamped like AccuracyBonus
        Assert.Equal(1.0, r.CritBySchool[Fire], 10);        // 0.70 + 0.60 = 1.30 -> 1.0
        Assert.Equal(0.20, r.CritBySchool[Ice], 10);
        Assert.Equal(0.0, r.BlockBySchool[Fire], 10);       // -0.30 + 0.10 = -0.20 -> 0.0
        Assert.Equal(1.0, r.PierceBySchool[Ice], 10);       // 0.40 + 0.70 = 1.10 -> 1.0
        Assert.False(r.DamageBySchool.ContainsKey("storm"));
    }

    [Fact]
    public void Stored_fields_are_not_aggregated()
    {
        var stored = Piece() with
        {
            MaxMana = 150, DeckSize = 64, MaxCopies = 4, MaxSchoolCopies = 3, Sideboard = 20,
            ItemCards = new[] { ("fire.meteor", 2) }, Slot = "wand", School = Fire, SchoolOnly = true, Level = 50, Look = "wand.fire",
        };
        var with = StatAggregator.Aggregate(Base(), 1, 0, new[] { stored });
        var without = StatAggregator.Aggregate(Base(), 1, 0, Array.Empty<Gear>());
        Assert.Equal(without.MaxHealth, with.MaxHealth);
        Assert.Equal(without.StartingPips, with.StartingPips);
        Assert.Equal(without.StartingPowerPips, with.StartingPowerPips);
        Assert.Equal(without.AccuracyBonus, with.AccuracyBonus);
        Assert.Equal(without.CritChance, with.CritChance);
        Assert.Equal(without.BlockChance, with.BlockChance);
        Assert.Equal(without.Pierce, with.Pierce);
        Assert.Equal(without.PowerPipChance, with.PowerPipChance);
        Assert.Equal(without.DamageBoost, with.DamageBoost);
        Assert.Equal(without.HealingOut, with.HealingOut);
        Assert.Equal(without.HealingIn, with.HealingIn);
        Assert.Equal(without.Resist.OrderBy(x => x.Key), with.Resist.OrderBy(x => x.Key));
        Assert.Empty(with.DamageBySchool);
        Assert.Empty(with.AccuracyBySchool);
        Assert.Empty(with.CritBySchool);
        Assert.Empty(with.BlockBySchool);
        Assert.Empty(with.PierceBySchool);
    }

    [Fact]
    public void Clamps_still_apply_after_the_flat_sum_and_accuracy_stays_unclamped()
    {
        var hi = Piece("hi") with { CritChance = 2.0, BlockChance = 2.0, Pierce = 2.0, PowerPipChance = 2.0, AccuracyBonus = 2.5, Resist = new Dictionary<string, double> { [Fire] = 2.0 } };
        var r = StatAggregator.Aggregate(Base(), 1, 0, new[] { hi });
        Assert.Equal(1.0, r.CritChance);
        Assert.Equal(1.0, r.BlockChance);
        Assert.Equal(1.0, r.Pierce);
        Assert.Equal(1.0, r.PowerPipChance);
        Assert.Equal(1.0, r.Resist[Fire]);
        Assert.Equal(2.5, r.AccuracyBonus, 10);
    }

    // ---- what a duel does with it ----------------------------------------------------------

    [Fact]
    public void GearRollsAffectDuel()
    {
        // Damage: 100 x (1 + 0.10) = 110. CONTROL without the gear: 100.
        Assert.Equal(110, Hit(Wizard(Fire, Piece() with { DamageBoost = 0.10 }), Foe(), Strike(), 0.0));
        Assert.Equal(100, Hit(Wizard(Fire), Foe(), Strike(), 0.0));

        // Resist (already per school): the target's gear resist 0.25 against fire -> 100 x (1 - 0.25) = 75. CONTROL: 100.
        Assert.Equal(75, Hit(Wizard(Fire), Foe(Piece() with { Resist = new Dictionary<string, double> { [Fire] = 0.25 } }), Strike(), 0.0));

        // Heals on a wizard that is down to 100 of 1000 with a heal of 100: out 0.50 -> 150, in 0.20 -> 120, both -> 100 x 1.5 x 1.2 = 180. CONTROL: 100.
        int Healed(params Gear[] gear)
        {
            var w = Wizard(Fire, gear);
            w.StartAt(100);
            var (duel, resolver) = Arena(w, Foe(), 0.0);
            return resolver.Cast(duel, w, new Spell("fire.mend", "Mend", Fire, 1, 1.0, new HealEffect(100)), w).HealingDone;
        }
        Assert.Equal(100, Healed());
        Assert.Equal(150, Healed(Piece() with { HealingOut = 0.50 }));
        Assert.Equal(120, Healed(Piece() with { HealingIn = 0.20 }));
        Assert.Equal(180, Healed(Piece() with { HealingOut = 0.50, HealingIn = 0.20 }));
    }

    [Fact]
    public void Gear_damage_is_added_to_the_base_boost_and_to_other_pieces()
    {
        // Base 0.15 + piece 0.10 + piece 0.05 = +30%: 100 x 1.30 = 130. CONTROL: base alone 115.
        var build = new CharacterBuild("W", Fire) { BaseMaxHealth = 1000, BaseStartingPips = 7, BaseDamageBoost = 0.15 };
        Assert.Equal(115, Hit(build.Build(), Foe(), Strike(), 0.0));
        var geared = build with { Gear = new[] { Piece("a") with { DamageBoost = 0.10 }, Piece("b") with { DamageBoost = 0.05 } } };
        Assert.Equal(130, Hit(geared.Build(), Foe(), Strike(), 0.0));
    }

    [Fact]
    public void School_gear_damage_affects_only_its_school_and_universal_gear_every_school()
    {
        var school = Piece() with { DamageBySchool = new Dictionary<string, double> { [Fire] = 0.20 } };
        var universal = Piece() with { DamageBoost = 0.20 };
        // Fire gear: a fire strike 100 x 1.20 = 120; an ice strike from the same wizard stays 100.
        Assert.Equal(120, Hit(Wizard(Fire, school), Foe(), Strike(Fire), 0.0));
        Assert.Equal(100, Hit(Wizard(Fire, school), Foe(), Strike(Ice), 0.0));
        // Universal gear: both are 120.
        Assert.Equal(120, Hit(Wizard(Fire, universal), Foe(), Strike(Fire), 0.0));
        Assert.Equal(120, Hit(Wizard(Fire, universal), Foe(), Strike(Ice), 0.0));
        // Both: fire 100 x (1 + 0.20 + 0.20) = 140, ice 100 x 1.20 = 120.
        Assert.Equal(140, Hit(Wizard(Fire, school, universal), Foe(), Strike(Fire), 0.0));
        Assert.Equal(120, Hit(Wizard(Fire, school, universal), Foe(), Strike(Ice), 0.0));
        // CONTROL: no gear, 100 and 100.
        Assert.Equal(100, Hit(Wizard(Fire), Foe(), Strike(Fire), 0.0));
        Assert.Equal(100, Hit(Wizard(Fire), Foe(), Strike(Ice), 0.0));
    }

    [Fact]
    public void Accuracy_gear_school_only_or_every_school()
    {
        // A card with accuracy 0.50 and a roll of 0.60 fizzles. Fire gear +0.20 makes the fire card 0.70 (lands), the ice card stays 0.50 (fizzles).
        var school = Piece() with { AccuracyBySchool = new Dictionary<string, double> { [Fire] = 0.20 } };
        var universal = Piece() with { AccuracyBonus = 0.20 };
        Assert.Equal(100, Hit(Wizard(Fire, school), Foe(), Strike(Fire, 0.50), 0.60));
        Assert.Equal(0, Hit(Wizard(Fire, school), Foe(), Strike(Ice, 0.50), 0.60));
        Assert.Equal(100, Hit(Wizard(Fire, universal), Foe(), Strike(Fire, 0.50), 0.60));
        Assert.Equal(100, Hit(Wizard(Fire, universal), Foe(), Strike(Ice, 0.50), 0.60));
        // CONTROL: without gear both fizzle.
        Assert.Equal(0, Hit(Wizard(Fire), Foe(), Strike(Fire, 0.50), 0.60));
        Assert.Equal(0, Hit(Wizard(Fire), Foe(), Strike(Ice, 0.50), 0.60));
    }

    [Fact]
    public void Crit_gear_school_only_or_every_school()
    {
        // Rolls: accuracy 0.0, then the crit roll 0.40. Fire gear 0.50: the fire strike crits (0.40 < 0.50) = 100 x 2 = 200 and uses both rolls.
        var school = Piece() with { CritBySchool = new Dictionary<string, double> { [Fire] = 0.50 } };
        var rolls = new ScriptedRandom(0.0, 0.40);
        var a = Wizard(Fire, school);
        var foe = Foe();
        var resolver = new TurnResolver(rolls);
        var duel = new DuelState(new[] { a }, new[] { foe });
        var first = resolver.Cast(duel, a, Strike(Fire), foe);
        Assert.Equal(200, first.DamageDealt);
        Assert.True(first.WasCrit);
        Assert.Equal(0, rolls.Remaining);
        // The ice strike of the same wizard has crit chance 0: it never asks for the crit roll (the 0.40 stays in the script).
        var rolls2 = new ScriptedRandom(0.0, 0.40);
        var a2 = Wizard(Fire, school);
        var foe2 = Foe();
        var second = new TurnResolver(rolls2).Cast(new DuelState(new[] { a2 }, new[] { foe2 }), a2, Strike(Ice), foe2);
        Assert.Equal(100, second.DamageDealt);
        Assert.False(second.WasCrit);
        Assert.Equal(1, rolls2.Remaining);
        // Universal crit 0.50: the ice strike crits too (200).
        Assert.Equal(200, Hit(Wizard(Fire, Piece() with { CritChance = 0.50 }), Foe(), Strike(Ice), 0.0, 0.40));
        // CONTROL: no gear, 100, and the crit roll is not asked for.
        var rolls3 = new ScriptedRandom(0.0, 0.40);
        var plain = Wizard(Fire);
        var foe3 = Foe();
        Assert.Equal(100, new TurnResolver(rolls3).Cast(new DuelState(new[] { plain }, new[] { foe3 }), plain, Strike(Fire), foe3).DamageDealt);
        Assert.Equal(1, rolls3.Remaining);
    }

    [Fact]
    public void Block_gear_school_only_or_every_school()
    {
        // The attacker always crits (chance 1.0, roll 0.0). The target blocks a FIRE crit with chance 0.50: block roll 0.30 blocks (100), 0.70 does not (200).
        var attacker = new CharacterBuild("W", Fire) { BaseMaxHealth = 1000, BaseStartingPips = 7, BaseCritChance = 1.0 };
        var school = Piece() with { BlockBySchool = new Dictionary<string, double> { [Fire] = 0.50 } };
        Assert.Equal(100, Hit(attacker.Build(), Foe(school), Strike(Fire), 0.0, 0.0, 0.30));
        Assert.Equal(200, Hit(attacker.Build(), Foe(school), Strike(Fire), 0.0, 0.0, 0.70));
        // An ice crit meets block 0: no block roll asked for (two rolls only) and the crit stands: 200.
        Assert.Equal(200, Hit(attacker.Build(), Foe(school), Strike(Ice), 0.0, 0.0));
        // Universal block 0.50 blocks an ice crit as well (roll 0.30 -> 100).
        Assert.Equal(100, Hit(attacker.Build(), Foe(Piece() with { BlockChance = 0.50 }), Strike(Ice), 0.0, 0.0, 0.30));
        // CONTROL: no gear on the target, the crit stands whatever the third roll would be: 200, and only two rolls are used.
        Assert.Equal(200, Hit(attacker.Build(), Foe(), Strike(Fire), 0.0, 0.0));
    }

    [Fact]
    public void Pierce_gear_school_only_or_every_school()
    {
        // The target resists fire and ice by 0.50. Fire pierce 0.20 leaves 0.30: fire strike 100 x 0.70 = 70; ice strike 100 x 0.50 = 50.
        var resist = new Dictionary<string, double> { [Fire] = 0.50, [Ice] = 0.50 };
        var foe = new CharacterBuild("F", Ice) { BaseMaxHealth = 1000, BaseResist = resist };
        var school = Piece() with { PierceBySchool = new Dictionary<string, double> { [Fire] = 0.20 } };
        Assert.Equal(70, Hit(Wizard(Fire, school), foe.Build(), Strike(Fire), 0.0));
        Assert.Equal(50, Hit(Wizard(Fire, school), foe.Build(), Strike(Ice), 0.0));
        // Universal pierce 0.20: both 70.
        var universal = Piece() with { Pierce = 0.20 };
        Assert.Equal(70, Hit(Wizard(Fire, universal), foe.Build(), Strike(Fire), 0.0));
        Assert.Equal(70, Hit(Wizard(Fire, universal), foe.Build(), Strike(Ice), 0.0));
        // CONTROL: no gear, 50 and 50.
        Assert.Equal(50, Hit(Wizard(Fire), foe.Build(), Strike(Fire), 0.0));
        Assert.Equal(50, Hit(Wizard(Fire), foe.Build(), Strike(Ice), 0.0));
    }

    [Fact]
    public void Gear_pips_are_what_the_wizard_starts_with()
    {
        var build = new CharacterBuild("W", Fire) { BaseMaxHealth = 1000, BaseStartingPips = 1, BaseStartingPowerPips = 0 };
        var w = (build with { Gear = new[] { Piece("a") with { StartingPips = 2, StartingPowerPips = 1 }, Piece("b") with { StartingPips = 1 } } }).Build();
        Assert.Equal(4, w.Pips.PlainPips);      // 1 + 2 + 1
        Assert.Equal(1, w.Pips.PowerPips);      // 0 + 1 + 0
        // CONTROL: without the gear 1 and 0.
        var plain = build.Build();
        Assert.Equal(1, plain.Pips.PlainPips);
        Assert.Equal(0, plain.Pips.PowerPips);
    }

    [Fact]
    public void Mana_StoredNoEffect()
    {
        var stored = Piece() with
        {
            MaxMana = 150, DeckSize = 64, MaxCopies = 4, MaxSchoolCopies = 3, Sideboard = 20,
            ItemCards = new[] { ("fire.meteor", 2) }, Slot = "wand", School = Fire, SchoolOnly = true, Level = 50, Look = "wand.fire",
        };
        var a = Wizard(Fire, stored);
        var b = Wizard(Fire);
        Assert.Equal(b.MaxHealth, a.MaxHealth);
        Assert.Equal(b.Pips.PlainPips, a.Pips.PlainPips);
        Assert.Equal(b.Pips.PowerPips, a.Pips.PowerPips);
        Assert.Equal(b.AccuracyBonus, a.AccuracyBonus);
        Assert.Equal(b.CritChance, a.CritChance);
        Assert.Equal(b.BlockChance, a.BlockChance);
        Assert.Equal(b.Pierce, a.Pierce);
        Assert.Equal(b.PowerPipChance, a.PowerPipChance);
        Assert.Equal(b.DamageBoost, a.DamageBoost);
        Assert.Equal(b.HealingOut, a.HealingOut);
        Assert.Equal(b.HealingIn, a.HealingIn);
        Assert.Empty(a.DamageBySchool);
        // The same scripted cast does the same: 100 damage, one roll used.
        var rolls = new ScriptedRandom(0.0);
        var foe = Foe();
        Assert.Equal(100, new TurnResolver(rolls).Cast(new DuelState(new[] { a }, new[] { foe }), a, Strike(), foe).DamageDealt);
        Assert.Equal(0, rolls.Remaining);
        // CONTROL that the harness sees a real stat: the same piece with a damage boost does change it (110).
        Assert.Equal(110, Hit(Wizard(Fire, stored with { DamageBoost = 0.10 }), Foe(), Strike(), 0.0));
    }

    [Fact]
    public void Overrides_replace_the_flat_aggregate_and_leave_the_per_school_parts()
    {
        var gear = Piece() with { CritChance = 0.50, CritBySchool = new Dictionary<string, double> { [Fire] = 0.20 } };
        var w = (new CharacterBuild("W", Fire) { BaseMaxHealth = 1000, Gear = new[] { gear }, CritChanceOverride = 0.10 }).Build();
        Assert.Equal(0.10, w.CritChance, 10);                   // the override is authoritative for the flat number
        Assert.Equal(0.30, w.CritChanceFor(Fire), 10);          // the school part still adds: 0.10 + 0.20
        Assert.Equal(0.10, w.CritChanceFor(Ice), 10);
    }

    // ---- no gear: nothing moves ------------------------------------------------------------

    [Fact]
    public void NoGear_base_numbers_pass_through_exactly()
    {
        var w = new CharacterBuild("W", Fire)
        {
            BaseMaxHealth = 1000, BaseAccuracyBonus = 0.07, BaseCritChance = 0.13, BaseBlockChance = 0.11, BasePierce = 0.09,
            BaseDamageBoost = 0.15, BaseHealingOut = 0.42, BaseHealingIn = 0.21,
        }.Build();
        foreach (var school in new[] { Fire, Ice, "storm" })
        {
            Assert.Equal(0.15, w.DamageBoostFor(school));
            Assert.Equal(0.07, w.AccuracyBonusFor(school));
            Assert.Equal(0.13, w.CritChanceFor(school));
            Assert.Equal(0.11, w.BlockChanceFor(school));
            Assert.Equal(0.09, w.PierceFor(school));
        }
        Assert.Equal(0.42, w.HealingOut);
        Assert.Equal(0.21, w.HealingIn);
        Assert.Empty(w.DamageBySchool);
        Assert.Empty(w.AccuracyBySchool);
        Assert.Empty(w.CritBySchool);
        Assert.Empty(w.BlockBySchool);
        Assert.Empty(w.PierceBySchool);
    }

    // Digest of every event of a duel from the starter pack: its type, what a cast did, and every wizard's health after it, with the final line.
    private static (string Summary, string Hash) Digest(string a, string b, DuelFormat format, int seed)
    {
        var sb = new StringBuilder();
        string summary = "";
        DuelistDuelLog.Play(a, b, format, seed, state => e =>
        {
            sb.Append(e.GetType().Name);
            if (e is DuelEvent.SpellCast c)
                sb.Append($" {c.Result.Caster.Name} {c.Card?.Spell.Id} {c.Result.Outcome} d{c.Result.TotalDamage} h{c.Result.TotalHealing}+{c.Result.CasterHealing}");
            sb.Append(" |").Append(string.Join(",", state.TeamA.Concat(state.TeamB).Select(x => x.Health))).Append('\n');
            if (e is DuelEvent.DuelOver o)
                summary = $"{(o.Outcome.Winner is null ? "draw" : o.Outcome.Winner == state.TeamA ? "A" : "B")} r{o.Outcome.Rounds} A{state.TeamA[0].Health} B{state.TeamB[0].Health}";
        });
        return (summary, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())))[..16]);
    }

    [Fact]
    public void NoGear_RollsExactlyAsBefore()
    {
        // Values MEASURED on the C6 commit (ea16bca), BEFORE gear stats existed: eight full starter-pack duels (the duelist against the duelist or the
        // greedy opponent, PvE and PvP), as a summary line and a hash of every event with the health of everybody after it.
        var pinned = new (string A, string B, DuelFormat Format, int Seed, string Summary, string Hash)[]
        {
            ("fire", "ice", DuelFormat.PvPAlternating, 3, "A r12 A304 B0", "F7DDC63A77CB8820"),
            ("myth", "greedy", DuelFormat.PvE, 7, "A r4 A1318 B0", "262CADD8B36AB0F6"),
            ("storm", "death", DuelFormat.PvPAlternating, 11, "A r4 A1200 B0", "05C19905DADBAC75"),
            ("balance", "life", DuelFormat.PvE, 5, "B r19 A0 B1104", "718B2A77478CF679"),
            ("life", "myth", DuelFormat.PvPAlternating, 2, "B r11 A0 B363", "A9F489C30141A691"),
            ("death", "fire", DuelFormat.PvPAlternating, 9, "A r7 A575 B0", "B597AA8802D5F678"),
            ("ice", "storm", DuelFormat.PvE, 4, "A r8 A808 B0", "5F009F7751BB80F0"),
            ("fire", "balance", DuelFormat.PvPAlternating, 21, "B r11 A0 B258", "69B1BD4D47926851"),
        };
        foreach (var p in pinned)
        {
            var (summary, hash) = Digest(p.A, p.B, p.Format, p.Seed);
            Assert.Equal(p.Summary, summary);
            Assert.Equal(p.Hash, hash);
        }
        // CONTROL: the digest sees a duel change (another seed of the same pair gives another hash).
        Assert.NotEqual(pinned[0].Hash, Digest("fire", "ice", DuelFormat.PvPAlternating, 4).Hash);
    }
}
