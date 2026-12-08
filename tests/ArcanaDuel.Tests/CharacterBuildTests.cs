using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>Phase 3 deck + character-build tests: Deck.Allows, the engine pass-guard, override
/// authority, and the zero-regression guarantee for gearless/deckless builds.</summary>
public class CharacterBuildTests
{
    private const string Fire = "fire";

    private static Spell Strike(string id = "fire.strike", int amount = 100, int cost = 1) =>
        new(id, "Strike", Fire, cost, 1.0, new DamageEffect(amount));

    // ---- Deck ------------------------------------------------------------------------------

    [Fact]
    public void Deck_Allows_is_set_membership_on_spell_id()
    {
        var deck = new Deck("d", "Deck", Fire, new[]
        {
            new DeckCard("fire.strike", 2),
            new DeckCard("fire.bolt", 1),
        });
        Assert.True(deck.Allows("fire.strike"));
        Assert.True(deck.Allows("fire.bolt"));
        Assert.False(deck.Allows("ice.shard"));
        Assert.False(deck.Allows(""));
        Assert.False(new Deck("e", "Empty", Fire, Array.Empty<DeckCard>()).Allows("fire.strike"));
    }

    // ---- Engine pass-guard -----------------------------------------------------------------

    [Fact]
    public void Disallowed_cast_is_treated_as_a_pass_no_pips_spent_no_roll_no_damage()
    {
        var strike = Strike();
        var deck = new Deck("d", "Deck", Fire, new[] { new DeckCard("fire.other", 1) }); // excludes strike
        var actor = new Combatant("Pyra", Fire, 500, startingPips: 0, deck: deck);
        var foe = new Combatant("Vexa", "ice", 500);
        var duel = new DuelState(new[] { actor }, new[] { foe });

        // Empty script: any RNG draw (accuracy roll) would throw -> proves NO roll consumed.
        var rng = new ScriptedRandom();
        var engine = new DuelEngine(rng);
        engine.Run(duel, new Dictionary<Combatant, IDuelController>
        {
            [actor] = new FixedController(DuelAction.Cast(strike, foe)),
            [foe] = new FixedController(DuelAction.Pass),
        }, maxRounds: 1, startingTeam: 0);

        Assert.Equal(500, foe.Health);              // no damage
        Assert.Equal(1, actor.Pips.Count);          // round pip generated (step 1) and NOT spent
        Assert.Equal(1, actor.Pips.PlainPips);
        Assert.Equal(0, rng.Remaining);
    }

    [Fact]
    public void Allowed_cast_resolves_normally_with_a_deck()
    {
        var strike = Strike();
        var deck = new Deck("d", "Deck", Fire, new[] { new DeckCard("fire.strike", 1) });
        var actor = new Combatant("Pyra", Fire, 500, startingPips: 0, deck: deck);
        var foe = new Combatant("Vexa", "ice", 500);
        var duel = new DuelState(new[] { actor }, new[] { foe });

        var rng = new ScriptedRandom(0.0); // one accuracy roll (hit)
        new DuelEngine(rng).Run(duel, new Dictionary<Combatant, IDuelController>
        {
            [actor] = new FixedController(DuelAction.Cast(strike, foe)),
            [foe] = new FixedController(DuelAction.Pass),
        }, maxRounds: 1, startingTeam: 0);

        Assert.Equal(400, foe.Health);
        Assert.Equal(0, actor.Pips.Count);          // 1 pip generated, 1 spent
        Assert.Equal(0, rng.Remaining);
    }

    // ---- CharacterBuild --------------------------------------------------------------------

    private static CharacterBuild BuildWith(
        int level = 1, int healthPerLevel = 0, IReadOnlyList<Gear>? gear = null, Deck? deck = null,
        int? maxHealthOverride = null, double? critChanceOverride = null,
        IReadOnlyDictionary<string, double>? resistOverride = null) =>
        new("Pyra", Fire)
        {
            Level = level,
            HealthPerLevel = healthPerLevel,
            BaseMaxHealth = 500,
            BaseStartingPips = 2,
            BaseStartingPowerPips = 1,
            BaseAccuracyBonus = 0.05,
            BaseCritChance = 0.10,
            BaseBlockChance = 0.10,
            BasePierce = 0.05,
            BasePowerPipChance = 0.20,
            BaseResist = new Dictionary<string, double> { [Fire] = 0.25 },
            Gear = gear ?? Array.Empty<Gear>(),
            Deck = deck,
            MaxHealthOverride = maxHealthOverride,
            CritChanceOverride = critChanceOverride,
            ResistOverride = resistOverride,
        };

    [Fact]
    public void Override_is_authoritative_and_not_reclamped()
    {
        var c = BuildWith(critChanceOverride: 1.5).Build();
        Assert.Equal(1.5, c.CritChance); // bypasses the [0,1] clamp
    }

    [Fact]
    public void MaxHealth_override_replaces_not_adds_to_the_aggregated_value()
    {
        var gear = new[] { new Gear("g", "G") { MaxHealth = 50 } };
        // aggregated would be 500 + (5-1)*20 + 50 = 630; override replaces it outright.
        var withoutOverride = BuildWith(level: 5, healthPerLevel: 20, gear: gear).Build();
        Assert.Equal(630, withoutOverride.MaxHealth);
        var overridden = BuildWith(level: 5, healthPerLevel: 20, gear: gear, maxHealthOverride: 77).Build();
        Assert.Equal(77, overridden.MaxHealth);
        Assert.Equal(77, overridden.Health);
    }

    [Fact]
    public void Resist_override_replaces_the_whole_aggregated_map()
    {
        var c = BuildWith(resistOverride: new Dictionary<string, double> { ["ice"] = 1.4 }).Build();
        Assert.Equal(1.4, c.ResistFor("ice"));   // not clamped
        Assert.Equal(0.0, c.ResistFor(Fire));    // base fire 0.25 replaced, not merged
    }

    [Fact]
    public void Build_flows_base_level_gear_clamp_into_the_combatant()
    {
        var gear = new[] { new Gear("g", "G") { MaxHealth = 50, CritChance = 2.0, AccuracyBonus = 1.5 } };
        var deck = new Deck("d", "D", Fire, new[] { new DeckCard("fire.strike", 1) });
        var c = BuildWith(level: 3, healthPerLevel: 10, gear: gear, deck: deck).Build();
        Assert.Equal("Pyra", c.Name);
        Assert.Equal(Fire, c.SchoolId);
        Assert.Equal(570, c.MaxHealth);              // 500 + 2*10 + 50
        Assert.Equal(2, c.Pips.PlainPips);
        Assert.Equal(1, c.Pips.PowerPips);
        Assert.Equal(1.0, c.CritChance);             // 0.10+2.0 clamped
        Assert.Equal(1.55, c.AccuracyBonus, 10);     // unclamped
        Assert.Equal(0.25, c.ResistFor(Fire));
        Assert.Same(deck, c.Deck);
    }

    // ---- Zero regression -------------------------------------------------------------------

    [Fact]
    public void Gearless_deckless_build_equals_a_directly_constructed_combatant_and_behaves_identically()
    {
        var resist = new Dictionary<string, double> { [Fire] = 0.25 };
        var direct = new Combatant("Pyra", Fire, 500, 2, 1, resist, 0.05, 0.10, 0.10, 0.05, 0.20);
        var built = BuildWith().Build();

        Assert.Equal(direct.Name, built.Name);
        Assert.Equal(direct.SchoolId, built.SchoolId);
        Assert.Equal(direct.MaxHealth, built.MaxHealth);
        Assert.Equal(direct.Pips.PlainPips, built.Pips.PlainPips);
        Assert.Equal(direct.Pips.PowerPips, built.Pips.PowerPips);
        Assert.Equal(direct.AccuracyBonus, built.AccuracyBonus, 12);
        Assert.Equal(direct.CritChance, built.CritChance, 12);
        Assert.Equal(direct.BlockChance, built.BlockChance, 12);
        Assert.Equal(direct.Pierce, built.Pierce, 12);
        Assert.Equal(direct.PowerPipChance, built.PowerPipChance, 12);
        Assert.Equal(direct.ResistFor(Fire), built.ResistFor(Fire), 12);
        Assert.Null(built.Deck);
        Assert.Null(direct.Deck);

        // Same scripted duel on both -> identical end state (no deck guard interference).
        static (int foeHealth, int actorPips, int rem) Fight(Combatant actor)
        {
            var foe = new Combatant("Vexa", "ice", 500);
            var duel = new DuelState(new[] { actor }, new[] { foe });
            var strike = new Spell("fire.strike", "Strike", Fire, 1, 1.0, new DamageEffect(100));
            // actor: powerPipChance 0.20 -> 1 roll; accuracy 1 roll; crit 0.10 -> 1 roll (0.99 no crit)
            var rng = new ScriptedRandom(0.5, 0.0, 0.99);
            new DuelEngine(rng).Run(duel, new Dictionary<Combatant, IDuelController>
            {
                [actor] = new FixedController(DuelAction.Cast(strike, foe)),
                [foe] = new FixedController(DuelAction.Pass),
            }, maxRounds: 1, startingTeam: 0);
            return (foe.Health, actor.Pips.Count, rng.Remaining);
        }

        var a = Fight(direct);
        var b = Fight(built);
        Assert.Equal(a, b);
        Assert.Equal(0, a.rem);
        Assert.True(a.foeHealth < 500); // the cast actually landed
    }

    private sealed class FixedController(DuelAction action) : IDuelController
    {
        public DuelAction SelectAction(DuelState duel, Combatant actor) => action;
    }
}
