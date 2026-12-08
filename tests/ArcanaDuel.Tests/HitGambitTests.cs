using ArcanaDuel.Core;
using Kind = ArcanaDuel.Core.CombatantEffectKind;

namespace ArcanaDuel.Tests;

/// <summary>"395 and 3x Gambit → +140": what a gambit gives in damage goes into the hit before it, and what it takes is gone before that
/// hit (user, 2026-12-05, from the card pictures; mechanics.md section 21). Every number is worked out by hand.</summary>
public class HitGambitTests
{
    private static Spell At(string id, params SpellEffect[] effects) => new(id, id, "fire", 0, 1.0, TargetMode.SingleEnemy, effects);
    private static Spell Own(string id, params SpellEffect[] effects) => new(id, id, "fire", 0, 1.0, TargetMode.SelfOrAlly, effects);

    private static CastResult Cast(DuelState duel, Combatant caster, Spell spell, params Combatant[] targets)
    {
        var rng = new ScriptedRandom(0.0);
        var result = new TurnResolver(rng).CastAt(duel, caster, spell, targets);
        Assert.Equal(0, rng.Remaining);
        return result;
    }

    private static void Put(DuelState duel, Combatant on, params SpellEffect[] effects)
    {
        foreach (var e in effects) Cast(duel, on, Own("put", e), on);
    }

    private static TradeEffect Gambit(Need need, int times, params SpellEffect[] then) => new([need], times, then);

    [Theory]
    [InlineData(0, 605, 395)]       // nothing to remove: only the hit
    [InlineData(2, 325, 675)]       // 395 + 2 x 140, one hit
    [InlineData(4, 185, 815)]       // at most 3: 395 + 3 x 140, one of the four weaknesses stays
    public void A_gambit_adds_its_damage_to_the_hit(int weaknesses, int health, int strike)
    {
        var (me, foe) = (new Combatant("me", "fire", 1000), new Combatant("foe", "life", 1000));
        var duel = new DuelState([me], [foe]);
        for (int i = 0; i < weaknesses; i++) Put(duel, foe, new WeaknessEffect(0.1 + i / 100.0));
        var result = Cast(duel, me, At("boar", new DamageEffect(395), Gambit(new Need(Thing.HarmfulCharm), 3, new DamageEffect(140))), foe);
        Assert.Equal(health, foe.Health);
        Assert.Equal([strike], result.Targets[0].Strikes);
        Assert.Equal(Math.Max(0, weaknesses - 3), foe.Effects.Count(e => e.Kind == Kind.Weakness));
    }

    [Fact]
    public void What_the_gambit_takes_is_gone_before_the_hit()
    {
        // The caster's blade goes before the hit, so it does not count: 425 + 150 = 575. Control: had the hit used the blade first,
        // it would be 425 x 1.5 = 638, and nothing would be left for the gambit.
        var (me, foe) = (new Combatant("me", "fire", 1000), new Combatant("foe", "life", 1000));
        var duel = new DuelState([me], [foe]);
        Put(duel, me, new BladeEffect(0.5));
        Cast(duel, me, At("usher", new DamageEffect(425), Gambit(new Need(Thing.HelpfulCharm, OnCaster: true), 3, new DamageEffect(150))), foe);
        Assert.Equal(425, foe.Health);
        Assert.DoesNotContain(me.Effects, e => e.Kind == Kind.Blade);
    }

    [Fact]
    public void A_gambit_that_also_gives_pips_counts_before_the_hit()
    {
        // 835 + 2 x 30 = 895, and a power pip for each of the two weaknesses that went.
        var (me, foe) = (new Combatant("me", "fire", 1000), new Combatant("foe", "life", 1000));
        var duel = new DuelState([me], [foe]);
        Put(duel, foe, new WeaknessEffect(0.1), new WeaknessEffect(0.2));
        int before = me.Pips.Count;
        var count = new TradeEffect([new Need(Thing.HarmfulCharm) { Taking = Taking.Nothing }], 4, [new PipsEffect(1) { Power = true }]) { ToCaster = true };
        Cast(duel, me, At("fossil", new DamageEffect(835), count, Gambit(new Need(Thing.HarmfulCharm), 4, new DamageEffect(30))), foe);
        Assert.Equal(105, foe.Health);
        Assert.Equal(before + 2, me.Pips.Count);
    }

    [Fact]
    public void The_preview_shows_one_hit()
    {
        var (me, foe) = (new Combatant("me", "fire", 1000), new Combatant("foe", "life", 1000));
        var duel = new DuelState([me], [foe]);
        Put(duel, foe, new WeaknessEffect(0.1), new WeaknessEffect(0.2));
        var spell = At("boar", new DamageEffect(395), Gambit(new Need(Thing.HarmfulCharm), 3, new DamageEffect(140)));
        var seen = spell.Foreseen(me.Standing, foe.Standing);
        Assert.Equal([675], seen.Spell!.Effects.OfType<DamageEffect>().Select(d => d.Min));
        Assert.DoesNotContain(seen.Spell.Effects, e => e is TradeEffect);
    }

    [Fact]
    public void A_gambit_with_another_school_stays_a_hit_of_its_own()
    {
        var (me, foe) = (new Combatant("me", "fire", 1000), new Combatant("foe", "life", 1000));
        var duel = new DuelState([me], [foe]);
        Put(duel, foe, new WeaknessEffect(0.1));
        var result = Cast(duel, me, At("two", new DamageEffect(100), Gambit(new Need(Thing.HarmfulCharm), 3, new DamageEffect(50) { School = "ice" })), foe);
        Assert.Equal([100, 50], result.Targets[0].Strikes);
    }
}
