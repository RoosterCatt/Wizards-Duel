using ArcanaDuel.Core;
using Kind = ArcanaDuel.Core.CombatantEffectKind;

namespace ArcanaDuel.Tests;

/// <summary>Cards that land on the enemies their caster picks and do less to each the more there are.
/// The sources are in docs/w101-reference/mechanics.md, section 19. Every number is worked out by hand.</summary>
public class SplitTests
{
    private static Spell Split(string id, SpellEffect[] one, params Share[] more) =>
        new Spell(id, id, "fire", 0, 1.0, TargetMode.SelectedEnemies, one) { Shares = more };

    private static Share For(params SpellEffect[] effects) => new(effects);

    private static Spell Hit() => Split("hit", [new DamageEffect(100)], For(new DamageEffect(80)), For(new DamageEffect(60)), For(new DamageEffect(40)));

    private static Spell Own(string id, params SpellEffect[] effects) => new(id, id, "fire", 0, 1.0, TargetMode.SelfOrAlly, effects);
    private static Spell At(string id, params SpellEffect[] effects) => new(id, id, "fire", 0, 1.0, TargetMode.SingleEnemy, effects);

    private static Combatant Me(int pips = 0) => new("me", "fire", 1000, startingPips: pips);
    private static Combatant[] Foes(int count = 4, int health = 1000) =>
        Enumerable.Range(0, count).Select(i => new Combatant($"{(char)('a' + i)}", "life", health)).ToArray();

    private static CastResult Cast(DuelState duel, Combatant caster, Spell spell, params Combatant[] targets)
    {
        var rng = new ScriptedRandom(0.0);
        var result = new TurnResolver(rng).CastAt(duel, caster, spell, targets);
        Assert.Equal(0, rng.Remaining);
        return result;
    }

    private static int[] Lost(Combatant[] foes) => foes.Select(f => f.MaxHealth - f.Health).ToArray();

    /// <summary>One round in which only me acts.</summary>
    private static List<DuelEvent> Turn(Combatant me, Combatant[] foes, params DuelAction[] actions) => Turns(me, foes, 1, 0.0, actions);

    private static List<DuelEvent> Turns(Combatant me, Combatant[] foes, int rounds, double roll, params DuelAction[] actions)
    {
        var how = foes.ToDictionary(f => f, _ => (IDuelController)new W3Kit.Old());
        how[me] = new W3Kit.Old(actions);
        return W3Kit.Go(new DuelState([me], foes), how, rounds, DuelFormat.PvE, 0, Enumerable.Repeat(roll, actions.Count(a => !a.IsPass)).ToArray());
    }

    [Theory]
    [InlineData(1, 100)]
    [InlineData(2, 80)]
    [InlineData(3, 60)]
    [InlineData(4, 40)]
    public void The_more_enemies_the_less_for_each(int picked, int each)
    {
        var (me, foes) = (Me(), Foes());
        var result = Cast(new DuelState([me], foes), me, Hit(), foes.Take(picked).ToArray());
        Assert.Equal(foes.Select((_, i) => i < picked ? each : 0), Lost(foes));
        Assert.Equal(picked, result.Targets.Count);
        Assert.All(result.Targets, t => Assert.Equal(each, t.DamageDealt));
    }

    [Fact]
    public void Five_enemies_get_what_four_get()
    {
        var (me, foes) = (Me(), Foes(5));
        Cast(new DuelState([me], foes), me, Hit(), foes);
        Assert.All(foes, f => Assert.Equal(960, f.Health));
    }

    [Fact]
    public void They_are_hit_in_the_order_of_their_places()
    {
        var (me, foes) = (Me(), Foes());
        var cast = Assert.Single(Turn(me, foes, DuelAction.CastOn(Hit(), [foes[3], foes[0], foes[3]])).OfType<DuelEvent.SpellCast>());
        Assert.Equal([foes[0], foes[3]], cast.Result.Targets.Select(t => t.Target));
        Assert.Equal([80, 0, 0, 80], Lost(foes));                    // picked twice is still one enemy
    }

    [Fact]
    public void One_target_named_in_the_old_way_is_one_enemy()
    {
        var (me, foes) = (Me(), Foes());
        Turn(me, foes, DuelAction.Cast(Hit(), foes[2]));
        Assert.Equal([0, 0, 100, 0], Lost(foes));
    }

    [Fact]
    public void Who_picks_nobody_or_a_friend_passes_and_keeps_the_pips()
    {
        var (me, foes) = (Me(3), Foes(2));
        var hit = Hit() with { PipCost = 2 };
        foreach (var picked in new Combatant[][] { [], [me] })
        {
            var events = W3Kit.Go(new DuelState([me], foes), new Dictionary<Combatant, IDuelController>
                { [me] = new W3Kit.Old(DuelAction.CastOn(hit, picked)), [foes[0]] = new W3Kit.Old(), [foes[1]] = new W3Kit.Old() }, 1, DuelFormat.PvE, 0, []);
            Assert.Contains(PassReason.TargetUnavailable, W3Kit.Passes(events, me));
        }
        Assert.Equal([0, 0], Lost(foes));
        Assert.Equal(5, me.Pips.Count);
    }

    [Fact]
    public void It_is_shared_among_those_who_still_stand_when_it_lands()
    {
        var (me, foes) = (Me(5), Foes(3));
        var late = new EnchantEffect { Delay = Delay.After, MorePips = 1 }.On(Hit())!;
        Turns(me, foes, 2, 0.0, DuelAction.CastOn(late, foes), DuelAction.Cast(At("kill", new DamageEffect(5000)), foes[1]));
        Assert.Equal([80, 1000, 80], Lost(foes));                    // three were picked, two are left
    }

    [Fact]
    public void Blades_count_for_all_of_them_and_traps_for_their_own()
    {
        var (me, foes) = (Me(), Foes());
        var duel = new DuelState([me], foes);
        Cast(duel, me, Own("blade", new BladeEffect(0.5)), me);
        Cast(duel, me, At("trap", new TrapEffect(0.5)), foes[0]);
        Cast(duel, me, At("trap", new TrapEffect(0.5)), foes[1]);
        Cast(duel, me, Hit(), foes[0], foes[2]);
        Assert.Equal([180, 0, 120, 0], Lost(foes));                  // 80 x 1.5 x 1.5, and 80 x 1.5
        Assert.Empty(me.Effects);
        Assert.Equal([Kind.Trap], foes[1].Effects.Select(e => e.Kind));
    }

    [Fact]
    public void What_the_caster_gets_follows_the_number_too()
    {
        var (me, foes) = (Me(), Foes());
        var sword = Split("sword", [new DamageEffect(220)], For(new DamageEffect(165)) with { CasterEffects = [new ShieldEffect(0.2)] })
            with { CasterEffects = [new ShieldEffect(0.3)] };
        var duel = new DuelState([me], foes);
        Cast(duel, me, sword, foes[0]);
        Cast(duel, me, sword, foes[0], foes[1]);
        Assert.Equal([-0.3, -0.2], me.Effects.Select(e => e.Percent));

        // Nothing said: the same for any number.
        var same = Split("same", [new DamageEffect(220)], For(new DamageEffect(165))) with { CasterEffects = [new ShieldEffect(0.3)] };
        Assert.Equal(same.CasterEffects, same.ForEnemies(2).CasterEffects);
    }

    // --- things that are counted or removed ------------------------------------------------------------------------------------------------------

    [Fact]
    public void What_is_counted_on_an_enemy_counts_for_that_enemy()
    {
        var (me, foes) = (Me(), Foes());
        var duel = new DuelState([me], foes);
        foreach (string id in new[] { "s1", "s2" }) Cast(duel, foes[0], Own(id, new ShieldEffect(0.0001)), foes[0]);
        Cast(duel, foes[1], Own("s1", new ShieldEffect(0.0001)), foes[1]);
        TradeEffect Trap() => new([new Need(Thing.HelpfulWard) { Taking = Taking.Nothing }], 5, [new TrapEffect(0.3)]);
        Cast(duel, me, Split("mind", [new WeaknessEffect(0.1), Trap()], For(Trap())), foes[0], foes[1]);
        Assert.Equal([2, 1, 0, 0], foes.Select(f => f.Effects.Count(e => e.Kind == Kind.Trap)));
    }

    [Fact]
    public void What_an_enemy_has_can_give_the_caster_something_for_each_enemy()
    {
        var (me, foes) = (Me(), Foes());
        var duel = new DuelState([me], foes);
        foreach (string id in new[] { "b1", "b2" }) Cast(duel, foes[0], Own(id, new BladeEffect(0.1)), foes[0]);
        Cast(duel, foes[1], Own("b1", new BladeEffect(0.1)), foes[1]);
        TradeEffect Shield() => new([new Need(Thing.HelpfulCharm) { Taking = Taking.Nothing }], 5, [new ShieldEffect(0.55)]) { ToCaster = true };
        Cast(duel, me, Split("cold", [new DamageEffect(1), Shield()], For(new DamageEffect(1), Shield())), foes[0], foes[1]);
        Assert.Equal(3, me.Effects.Count(e => e.Kind == Kind.Shield));
    }

    [Fact]
    public void What_the_caster_gives_up_is_paid_to_the_caster_once()
    {
        var (me, foes) = (Me(), Foes());
        var duel = new DuelState([me], foes);
        Cast(duel, foes[0], At("w1", new WeaknessEffect(0.5)), me);
        Cast(duel, foes[0], At("w2", new WeaknessEffect(0.5)), me);
        TradeEffect Blades() => new([new Need(Thing.HarmfulCharm, OnCaster: true)], 5, [new BladeEffect(0.3)]) { ToCaster = true };
        Cast(duel, me, Split("maids", [Blades(), new DamageEffect(100)], For(Blades(), new DamageEffect(100))), foes[0], foes[1]);
        Assert.Equal([130, 130, 0, 0], Lost(foes));                  // both weaknesses gone; of two equal blades one counts
        Assert.Equal([Kind.Blade], me.Effects.Select(e => e.Kind));
    }

    [Fact]
    public void What_the_caster_gives_up_is_paid_on_every_enemy()
    {
        var (me, foes) = (Me(), Foes());
        var duel = new DuelState([me], foes);
        Cast(duel, me, Own("b1", new BladeEffect(0.1, ["ice"])), me);
        Cast(duel, me, Own("b2", new BladeEffect(0.1, ["ice"])), me);
        TradeEffect Weak() => new([new Need(Thing.HelpfulCharm, OnCaster: true)], 3, [new WeaknessEffect(0.25)]);
        Cast(duel, me, Split("lord", [new DamageEffect(10), Weak()], For(new DamageEffect(10), Weak())), foes[0], foes[2]);
        Assert.Equal([2, 0, 2, 0], foes.Select(f => f.Effects.Count(e => e.Kind == Kind.Weakness)));
        Assert.Empty(me.Effects);
    }

    [Theory]
    [InlineData(true, new[] { 1140, 445 })]
    [InlineData(false, new[] { 445, 445 })]           // control: the caster has nothing to give up
    public void Each_enemy_gets_the_stronger_version_or_the_plain_one(bool heals, int[] expected)
    {
        var (me, foes) = (Me(), Foes(3, 2000));
        var duel = new DuelState([me], foes);
        var burn = At("burn", DotEffect.Over(90, 3));
        if (heals) Cast(duel, me, Own("hot", HotEffect.Over(300, 3)), me);
        Cast(duel, me, burn, foes[0]);
        Better Best(int damage) => new([new Need(Thing.DamageOverTime), new Need(Thing.HealOverTime, OnCaster: true)], [new DamageEffect(damage)]);
        var leaves = Split("leaves", [new DamageEffect(595)], For(new DamageEffect(445)) with { Better = Best(1140) }) with { Better = Best(1385) };
        Cast(duel, me, leaves, foes[0], foes[1]);
        Assert.Equal(expected, Lost(foes).Take(2));
        Assert.Empty(me.Effects);
        Assert.Equal(heals ? 0 : 1, foes[0].Effects.Count);
    }

    [Fact]
    public void One_thing_of_the_caster_is_enough_for_all_enemies()
    {
        var (me, foes) = (Me(), Foes(2, 2000));
        var duel = new DuelState([me], foes);
        Cast(duel, me, Own("hot1", HotEffect.Over(300, 3)), me);
        Cast(duel, me, Own("hot2", HotEffect.Over(300, 3)), me);
        foreach (var f in foes) Cast(duel, me, At("burn", DotEffect.Over(90, 3)), f);
        var needs = new[] { new Need(Thing.DamageOverTime), new Need(Thing.HealOverTime, OnCaster: true) };
        Cast(duel, me, Split("leaves", [new DamageEffect(595)], For(new DamageEffect(445)) with { Better = new(needs, [new DamageEffect(1140)]) }), foes);
        Assert.Equal([1140, 1140], Lost(foes));
        Assert.Single(me.Effects);
        Assert.All(foes, f => Assert.Empty(f.Effects));
    }

    // --- enchants ----------------------------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(1, 100 + 250)]
    [InlineData(2, 80 + 125)]
    [InlineData(3, 60 + 83)]
    [InlineData(4, 40 + 62)]
    public void More_damage_is_shared_like_the_rest(int picked, int each)
    {
        var (me, foes) = (Me(1), Foes());
        var strong = new EnchantEffect { Damage = 250 }.On(Hit() with { PipCost = 1 })!;
        Cast(new DuelState([me], foes), me, strong, foes.Take(picked).ToArray());
        Assert.Equal(foes.Select((_, i) => i < picked ? each : 0), Lost(foes));
    }

    // --- computer wizards ----------------------------------------------------------------------------------------------------------------------------

    private static DuelAction Choose(bool hard, Combatant me, Combatant[] foes, params Spell[] spells)
    {
        var duel = new DuelState([me], foes);
        return hard ? new DuelistAiController(spells).SelectAction(duel, me) : new GreedyAiController(spells).SelectAction(duel, me);
    }

    private static Combatant[] Healths(params int[] healths) => healths.Select((h, i) => new Combatant($"{(char)('a' + i)}", "life", h)).ToArray();

    [Fact]
    public void The_simple_one_aims_at_the_weakest_alone()
    {
        var foes = Healths(500, 300, 400);
        Assert.Equal([foes[1]], Choose(false, Me(5), foes, Hit() with { PipCost = 2 }).Targets);
    }

    [Theory]
    [InlineData(new[] { 90, 500, 90, 500 }, new[] { 0 })]             // two cannot fall, one can: 100 for one, 80 for two
    [InlineData(new[] { 75, 500, 80, 500 }, new[] { 0, 2 })]
    [InlineData(new[] { 40, 60, 30, 500 }, new[] { 0, 1, 2 })]
    public void The_good_one_defeats_as_many_as_it_can(int[] healths, int[] picked)
    {
        var foes = Healths(healths);
        Assert.Equal(picked.Select(i => foes[i]), Choose(true, Me(5), foes, Hit() with { PipCost = 2 }).Targets);
    }

    [Fact]
    public void The_good_one_hits_everybody_when_that_is_more_in_all()
    {
        var foes = Healths(800, 800, 800, 800);
        var cheap = Split("wave", [new DamageEffect(400)], For(new DamageEffect(390)), For(new DamageEffect(380)), For(new DamageEffect(370))) with { PipCost = 2 };
        Assert.Equal(foes, Choose(true, Me(5), foes, cheap).Targets);
    }
}
