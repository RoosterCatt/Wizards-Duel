using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// N-q49 (user 2026-12-20, "Fix all five"): the five differences of docs/v0845-handoffs/phase3-cards-check.md brought in line for the normal cards, as the item
/// cards already were. (a) Sticky-Fingered Walrus B takes the aura before its hit; (b) Rockjaw Brute B spends your shield only when there is damage over time left
/// to set off; (c) Group Hug B turns each friend's own traps into that friend's blades; (d) eight B cards have their lower number against a Balance wizard;
/// (e) against a Balance wizard a shield or weakness of the target's school that has such a number counts for every hit (mechanics.md section 21).
/// Expected numbers are written by hand from the check's table, not read from the item cards.
/// </summary>
public class OlderCardsFixTests
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private static Spell Card(string id) => Pack.Spell(id) with { PipCost = 0, SchoolPips = [] };
    private static Combatant Wizard(string name, string school) => new(name, school, 1000);
    private static Spell Hit(string school) => new("hit." + school, "hit", school, 0, 1.0, TargetMode.SingleEnemy, [new DamageEffect(100)]);
    private static Spell Own(params SpellEffect[] effects) => new("own", "own", "life", 0, 1.0, TargetMode.SelfOrAlly, effects);
    private static Spell At(params SpellEffect[] effects) => new("at", "at", "death", 0, 1.0, TargetMode.SingleEnemy, effects);

    private static CastResult Cast(DuelState duel, Combatant caster, Spell spell, params Combatant[] targets) =>
        new TurnResolver(ScriptedRandom.AlwaysHit).CastAt(duel, caster, spell, targets);

    private static int Taken(DuelState duel, Combatant from, Spell spell, Combatant on) => Cast(duel, from, spell, on).Targets[0].DamageDealt;

    private static string[] On(Combatant c) =>
        c.Effects.Select(e => FormattableString.Invariant($"{e.Kind.ToString().ToLowerInvariant()} {e.Percent} {string.Join('/', e.Schools)}").TrimEnd()).ToArray();

    // ---- (e) the rule in the engine ----

    [Fact]
    public void Against_a_balance_wizard_a_shield_of_their_school_with_a_balance_number_counts_for_every_hit()
    {
        // A shield of the target's school, -45% (-35% against Balance), put on the caster when it casts at a Balance wizard. The Balance wizard then hits with Fire.
        var shield = new ShieldEffect(0.45, [Spell.TargetSchool]) { OnBalance = 0.35 };
        var (me, foe) = (Wizard("me", "ice"), Wizard("foe", "balance"));
        var duel = new DuelState([me], [foe]);
        Cast(duel, me, At(new DamageEffect(0)) with { CasterEffects = [shield] }, foe);
        Assert.Equal(65, Taken(duel, foe, Hit("fire"), me));

        // Control: without a Balance number the shield stays one for Balance hits, as before.
        (me, foe) = (Wizard("me", "ice"), Wizard("foe", "balance"));
        duel = new DuelState([me], [foe]);
        Cast(duel, me, At(new DamageEffect(0)) with { CasterEffects = [shield with { OnBalance = null }] }, foe);
        Assert.Equal(100, Taken(duel, foe, Hit("fire"), me));
        Assert.Equal(55, Taken(duel, foe, Hit("balance"), me));

        // Control: against a Fire wizard it is a Fire shield of 45%.
        (me, foe) = (Wizard("me", "ice"), Wizard("foe", "fire"));
        duel = new DuelState([me], [foe]);
        Cast(duel, me, At(new DamageEffect(0)) with { CasterEffects = [shield] }, foe);
        Assert.Equal(100, Taken(duel, foe, Hit("storm"), me));
        Assert.Equal(55, Taken(duel, foe, Hit("fire"), me));
    }

    [Fact]
    public void Against_a_balance_wizard_a_weakness_of_their_school_with_a_balance_number_counts_for_every_hit()
    {
        var weak = new WeaknessEffect(0.25, [Spell.TargetSchool]) { OnBalance = 0.2 };
        var (me, foe) = (Wizard("me", "death"), Wizard("foe", "balance"));
        var duel = new DuelState([me], [foe]);
        Cast(duel, me, At(weak), foe);
        Assert.Equal(["weakness -0.2"], On(foe));
        Assert.Equal(80, Taken(duel, foe, Hit("storm"), me));

        (me, foe) = (Wizard("me", "death"), Wizard("foe", "storm"));      // control: a Storm wizard gets a Storm weakness of 25%
        duel = new DuelState([me], [foe]);
        Cast(duel, me, At(weak), foe);
        Assert.Equal(["weakness -0.25 storm"], On(foe));
        Assert.Equal(100, Taken(duel, foe, Hit("fire"), me));
    }

    // ---- (d) the numbers ----

    [Theory]
    [InlineData("death.gravestone-sentinel.b", 0.25, 0.20, 2)]
    [InlineData("death.lost-his-head.b", 0.35, 0.30, 2)]
    [InlineData("ice.rimeball-lob.b", 0.60, 0.50, 1)]
    [InlineData("ice.creeping-chill.b", 0.55, 0.45, 1)]
    [InlineData("ice.hoarbank-sentinel.b", 0.45, 0.35, 2)]
    [InlineData("ice.sticky-fingered-walrus.b", 0.80, 0.70, 1)]
    [InlineData("death.moth-eaten-regent.b", 0.50, 0.45, 1)]
    [InlineData("death.midnight-usher.b", 0.55, 0.50, 1)]
    public void Eight_older_cards_have_their_lower_number_against_balance(string id, double percent, double onBalance, int count)
    {
        var spell = Pack.Spell(id);
        var found = spell.Effects.Concat(spell.CasterEffects).SelectMany(e => e is TradeEffect t ? t.Then : [e])
            .Select(e => e switch { ShieldEffect s => (s.Percent, s.OnBalance, s.Schools), WeaknessEffect w => (w.Percent, w.OnBalance, w.Schools), _ => default })
            .Where(x => x.Schools is not null).ToArray();
        Assert.Equal(count, found.Length);
        Assert.All(found, x => Assert.Equal((percent, (double?)onBalance, Spell.TargetSchool), (x.Percent, x.OnBalance, Assert.Single(x.Schools!))));
    }

    // ---- (a), (b), (c) ----

    [Fact]
    public void Sticky_fingered_walrus_b_takes_the_aura_before_its_hit()
    {
        // The enemy wears an aura of -25% damage taken. Taken first, the hit is the whole 310 (it was 310 x 0.75 = 233, then the aura went).
        var (me, foe) = (Wizard("me", "ice"), Wizard("foe", "fire"));
        var duel = new DuelState([me], [foe]);
        Cast(duel, foe, Own(new AuraEffect(0.0, -0.25, 4)), foe);
        Assert.Equal(310, Taken(duel, me, Card("ice.sticky-fingered-walrus.b"), foe));
        Assert.Equal(["shield -0.8 fire"], On(me));
        Assert.Empty(On(foe));
    }

    [Fact]
    public void Rockjaw_brute_b_keeps_your_shield_when_there_is_nothing_left_to_set_off()
    {
        // No damage over time on the enemy: the shield stays (it was spent for nothing).
        var (me, foe) = (Wizard("me", "myth"), Wizard("foe", "fire"));
        var duel = new DuelState([me], [foe]);
        Cast(duel, me, Own(new ShieldEffect(0.3)), me);
        Cast(duel, me, Card("myth.rockjaw-brute.b"), foe);
        Assert.Equal(["shield -0.3"], On(me));

        // Control: two burns on the enemy; the first is set off by the card, the second by the shield, which is spent.
        (me, foe) = (Wizard("me", "myth"), Wizard("foe", "fire"));
        duel = new DuelState([me], [foe]);
        Cast(duel, me, Own(new ShieldEffect(0.3)), me);
        var burn = At(new DotEffect(50, 3));
        Cast(duel, me, burn, foe);
        Cast(duel, me, burn, foe);
        Cast(duel, me, Card("myth.rockjaw-brute.b"), foe);
        Assert.Empty(On(me));
        Assert.Equal(1000 - 145 - 150 - 150, foe.Health);
    }

    [Fact]
    public void Group_hug_b_turns_each_friends_own_traps_into_that_friends_blades()
    {
        // On a friend with two traps: that friend gets two blades of +20%. The caster's own trap stays where it is.
        var (me, friend, foe) = (Wizard("me", "life"), Wizard("friend", "fire"), Wizard("foe", "ice"));
        var duel = new DuelState([me, friend], [foe]);
        var trap = At(new TrapEffect(0.3));
        Cast(duel, foe, trap, friend);
        Cast(duel, foe, new Spell("trap2", "trap2", "death", 0, 1.0, TargetMode.SingleEnemy, [new TrapEffect(0.3)]), friend);
        Cast(duel, foe, trap, me);
        Cast(duel, me, Card("life.group-hug.b"), friend);
        Assert.Equal(["blade 0.2", "blade 0.2"], On(friend).Where(s => !s.StartsWith("healovertime", StringComparison.Ordinal)));
        Assert.Equal(["trap 0.3"], On(me));

        // Every share (2, 3 and 4 friends) carries the same trade on each friend, and the caster has none of its own.
        var card = Pack.Spell("life.group-hug.b");
        Assert.Empty(card.CasterEffects);
        Assert.All(card.Shares.Prepend(new Share(card.Effects)), share => Assert.Contains(share.Effects, e => e is TradeEffect { Times: 7, ToCaster: false }));
        Assert.All(card.Shares, share => Assert.True(share.CasterEffects is null or { Count: 0 }));
    }
}
