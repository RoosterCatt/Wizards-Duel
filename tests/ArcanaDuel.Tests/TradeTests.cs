using ArcanaDuel.Core;
using Kind = ArcanaDuel.Core.CombatantEffectKind;

namespace ArcanaDuel.Tests;

/// <summary>Cards that remove or count something and give something for each, cards that are stronger when something is there, and the
/// small effects that came with them. The sources are in docs/w101-reference/mechanics.md, section 16. Every number is worked out by hand.</summary>
public class TradeTests
{
    private static Spell At(string id, params SpellEffect[] effects) => new(id, id, "fire", 0, 1.0, TargetMode.SingleEnemy, effects);
    private static Spell Own(string id, params SpellEffect[] effects) => new(id, id, "fire", 0, 1.0, TargetMode.SelfOrAlly, effects);

    private static Combatant Fire(int health = 1000) => new("caster", "fire", health);
    private static Combatant Foe(int health = 5000) => new("foe", "life", health);

    private static CastResult Cast(DuelState duel, Combatant caster, Spell spell, Combatant target, params double[] rolls)
    {
        var rng = new ScriptedRandom(rolls.Length == 0 ? [0.0] : rolls);
        var result = new TurnResolver(rng).CastAt(duel, caster, spell, [target]);
        Assert.Equal(0, rng.Remaining);
        return result;
    }

    private static void Hurt(Combatant who, int amount)
    {
        var other = new Combatant("other", "storm", 10);
        Cast(new DuelState([other], [who]), other, At("hurt", new DamageEffect(amount)), who);
    }

    private static Kind[] Kinds(Combatant c) => c.Effects.Select(e => e.Kind).ToArray();

    private static TradeEffect For(Thing what, int times, params SpellEffect[] then) => new([new Need(what)], times, then);

    [Fact]
    public void It_removes_up_to_so_many_and_pays_once_for_each()
    {
        var (me, foe) = (Fire(), Foe());
        var duel = new DuelState([me], [foe]);
        var melt = At("melt", For(Thing.HelpfulWard, 2, DotEffect.Over(105, 3)));
        Cast(duel, me, melt, foe);
        Assert.Empty(foe.Effects);                                   // nothing to remove, nothing paid

        Cast(duel, foe, Own("s1", new ShieldEffect(0.5)), foe);
        Cast(duel, me, melt, foe);
        Assert.Equal([Kind.DamageOverTime], Kinds(foe));             // one removed, one paid

        foreach (string id in new[] { "s1", "s2", "s3" }) Cast(duel, foe, Own(id, new ShieldEffect(0.5)), foe);
        Cast(duel, me, melt, foe);
        Assert.Equal([Kind.Shield, Kind.DamageOverTime, Kind.DamageOverTime, Kind.DamageOverTime], Kinds(foe));
        Assert.Equal("s1", foe.Effects[0].SpellId);                  // the newest go first
        Assert.All(foe.Effects.Skip(1), d => Assert.Equal((35, 3), (d.Amount, d.Remaining)));
    }

    [Fact]
    public void Everything_is_removed_before_anything_is_paid()
    {
        var (me, foe) = (Fire(), Foe());
        var duel = new DuelState([me], [foe]);
        Cast(duel, foe, Own("b1", new BladeEffect(0.4)), foe);
        Cast(duel, foe, Own("b2", new BladeEffect(0.4)), foe);
        Cast(duel, me, At("dilute", For(Thing.HelpfulCharm, 4, new BladeEffect(0.15))), foe);
        Assert.Equal([0.15, 0.15], foe.Effects.Select(e => e.Percent));
    }

    [Fact]
    public void It_can_take_from_the_caster_and_give_to_the_caster_or_the_target()
    {
        var (me, foe) = (Fire(), Foe());
        var duel = new DuelState([me], [foe]);
        Cast(duel, foe, At("t1", new TrapEffect(0.3)), me);
        Cast(duel, foe, At("t2", new TrapEffect(0.3)), me);
        Cast(duel, me, At("back", new TradeEffect([new Need(Thing.HarmfulWard, OnCaster: true)], 2, [new TrapEffect(0.7) { OverTimeOnly = true }])), foe);
        Assert.Empty(me.Effects);
        Assert.Equal([Kind.Trap, Kind.Trap], Kinds(foe));

        Cast(duel, me, At("loot", For(Thing.HarmfulWard, 2, new BladeEffect(0.5, ["fire"])) with { ToCaster = true }), foe);
        Assert.Empty(foe.Effects);
        Assert.Equal([Kind.Blade, Kind.Blade], Kinds(me));
    }

    [Fact]
    public void A_trade_for_nothing_only_removes_and_comes_before_the_hit()
    {
        var (me, foe) = (Fire(), Foe());
        var duel = new DuelState([me], [foe]);
        Cast(duel, foe, At("w1", new WeaknessEffect(0.5)), me);
        Cast(duel, foe, At("w2", new WeaknessEffect(0.2)), me);
        int before = foe.Health;
        Cast(duel, me, At("thor", new TradeEffect([new Need(Thing.HarmfulCharm, OnCaster: true)], 1, []), new DamageEffect(100)), foe);
        Assert.Equal(50, before - foe.Health);                       // the newer one is gone, the older one still holds
        Assert.Empty(me.Effects);
    }

    [Fact]
    public void Counting_only_leaves_everything_where_it_is()
    {
        var (me, foe) = (Fire(), Foe());
        var duel = new DuelState([me], [foe]);
        foreach (string id in new[] { "b1", "b2", "b3" }) Cast(duel, foe, Own(id, new BladeEffect(0.4)), foe);
        var count = new TradeEffect([new Need(Thing.HelpfulCharm) { Taking = Taking.Nothing }], 2, [new TrapEffect(0.4)]);
        Cast(duel, me, At("count", count), foe);
        Assert.Equal([Kind.Blade, Kind.Blade, Kind.Blade, Kind.Trap, Kind.Trap], Kinds(foe));       // three there, two at most
    }

    [Fact]
    public void Two_prices_have_to_be_there_both()
    {
        var (me, foe) = (Fire(), Foe());
        var duel = new DuelState([me], [foe]);
        var both = At("both", new TradeEffect([new Need(Thing.HelpfulWard, OnCaster: true), new Need(Thing.HarmfulWard)], 1,
            [new PipsEffect(2) { Power = true }]) { ToCaster = true });
        Cast(duel, me, Own("s", new ShieldEffect(0.5)), me);
        Cast(duel, me, both, foe);
        Assert.Equal((1, 0), (me.Effects.Count, me.Pips.Count));     // half the price: nothing is taken
        Cast(duel, me, At("t", new TrapEffect(0.5)), foe);
        Cast(duel, me, both, foe);
        Assert.Equal((0, 0, 2), (me.Effects.Count, foe.Effects.Count, me.Pips.PowerPips));
    }

    public static TheoryData<Thing, int> Counts => new()
    {
        { Thing.HelpfulCharm, 2 }, { Thing.HarmfulCharm, 2 }, { Thing.AnyCharm, 4 },      // blade, pierce; weakness, stopped spell
        { Thing.HelpfulWard, 2 }, { Thing.HarmfulWard, 2 }, { Thing.AnyWard, 4 },         // shield, absorb; trap, prism
        { Thing.HealOverTime, 1 }, { Thing.DamageOverTime, 1 }, { Thing.HelpfulAura, 1 }, { Thing.HarmfulAura, 0 }, { Thing.AnyAura, 1 },
    };

    [Theory]
    [MemberData(nameof(Counts))]
    public void Every_kind_of_thing_is_found_and_taken(Thing what, int there)
    {
        var (me, foe) = (Fire(), Foe());
        var duel = new DuelState([me], [foe]);
        Cast(duel, foe, Own("good", new BladeEffect(0.4), new CharmEffect(Stat.Pierce, 0.1), new ShieldEffect(0.5), new AbsorbEffect(100),
            HotEffect.Over(90, 3), new AuraEffect(0.25, 0, 4)), foe);
        Cast(duel, me, At("bad", new WeaknessEffect(0.2), new CounterEffect("life"), new TrapEffect(0.3), new PrismEffect("fire", "ice"), DotEffect.Over(90, 3)), foe);
        int all = foe.Effects.Count;
        Cast(duel, me, At("trade", For(what, 9, new PipsEffect(1)) with { ToCaster = true }), foe);
        Assert.Equal((there, all - there), (me.Pips.Count, foe.Effects.Count));
    }

    [Fact]
    public void An_aura_that_hurts_its_holder_is_harmful()
    {
        var (me, foe) = (Fire(), Foe());
        var duel = new DuelState([me], [foe]);
        Cast(duel, me, At("aura", new AuraEffect(0, 0.2, 4)), foe);
        Cast(duel, me, At("a", For(Thing.HelpfulAura, 1, new StunBlockEffect())), foe);
        Assert.Equal([Kind.Aura], Kinds(foe));
        Cast(duel, me, At("b", For(Thing.HarmfulAura, 1, new StunBlockEffect())), foe);
        Assert.Equal([Kind.StunBlock], Kinds(foe));
    }

    // ---- with a hit ----

    [Fact]
    public void Damage_it_pays_goes_into_the_hit_with_its_blades()
    {
        var (me, foe) = (Fire(), Foe());
        var duel = new DuelState([me], [foe]);
        Cast(duel, me, Own("blade", new BladeEffect(0.5)), me);
        Cast(duel, me, At("w1", new WeaknessEffect(0.2)), foe);
        Cast(duel, me, At("w2", new WeaknessEffect(0.2)), foe);
        var result = Cast(duel, me, At("mash", new DamageEffect(400), For(Thing.HarmfulCharm, 3, new DamageEffect(100))), foe);
        Assert.Equal([900], result.Targets[0].Strikes);         // (400 + 2 x 100) x 1.5 as one hit (user, 2026-12-05; was 600, 150, 150)
        Assert.Empty(foe.Effects);
    }

    [Fact]
    public void A_trade_before_the_hit_clears_the_casters_own_weakness_first_and_one_after_it_is_too_late()
    {
        foreach (bool first in new[] { true, false })
        {
            var (me, foe) = (Fire(), Foe());
            var duel = new DuelState([me], [foe]);
            Cast(duel, foe, At("w", new WeaknessEffect(0.5)), me);
            var clear = new TradeEffect([new Need(Thing.HarmfulCharm, OnCaster: true)], 3, [new TrapEffect(0.5)]);
            var hit = new DamageEffect(100);
            // Before: no weakness, and the trap is there for the hit. After: half the damage, and nothing left to trade.
            Assert.Equal(first ? 150 : 50, Cast(duel, me, At("x", first ? [clear, hit] : [hit, clear]), foe).TotalDamage);
            Assert.Equal(0, foe.Effects.Count + me.Effects.Count);
        }
    }

    [Fact]
    public void A_weakness_pushed_away_before_the_hit_does_not_weaken_it()
    {
        var (me, foe) = (Fire(), Foe());
        var duel = new DuelState([me], [foe]);
        Cast(duel, foe, At("w", new WeaknessEffect(0.5)), me);
        Assert.Equal(100, Cast(duel, me, At("x", new PushEffect(Hanging.Charm), new DamageEffect(100)), foe).TotalDamage);
        Assert.Equal([Kind.Weakness], Kinds(foe));
    }

    [Fact]
    public void What_goes_to_the_caster_comes_even_when_the_hit_defeats_the_target()
    {
        var (me, foe) = (Fire(), Foe(100));
        var duel = new DuelState([me], [foe]);
        Cast(duel, me, Own("s", new ShieldEffect(0.5)), me);
        Cast(duel, me, At("x", new DamageEffect(500), new TradeEffect([new Need(Thing.HelpfulWard, OnCaster: true)], 2, [new BladeEffect(0.4)]) { ToCaster = true },
            For(Thing.HealOverTime, 1, new TrapEffect(0.1))), foe);
        Assert.Equal([Kind.Blade], Kinds(me));
        Assert.Empty(foe.Effects);
    }

    [Fact]
    public void Something_taken_from_the_caster_is_taken_once_for_all_targets()
    {
        var (me, foe, other) = (Fire(), Foe(), new Combatant("other", "ice", 5000));
        var duel = new DuelState([me], [foe, other]);
        Cast(duel, me, Own("s1", new ShieldEffect(0.5)), me);
        Cast(duel, me, Own("s2", new ShieldEffect(0.5)), me);
        var trade = new TradeEffect([new Need(Thing.HelpfulWard, OnCaster: true)], 1, [new TrapEffect(0.1)]);
        new TurnResolver(new ScriptedRandom(0.0)).CastAt(duel, me, new Spell("x", "x", "fire", 0, 1.0, TargetMode.AllEnemies, [trade]), [foe, other]);
        Assert.Equal([Kind.Shield], Kinds(me));
        Assert.Equal((1, 1), (foe.Effects.Count, other.Effects.Count));
    }

    // ---- stronger when ----

    private static Spell Jinn(params Need[] needs) => At("jinn", new DamageEffect(700)) with { Better = new Better(needs, [new DamageEffect(1500)]) };

    [Fact]
    public void A_card_that_is_stronger_for_a_price_takes_the_whole_price_or_nothing()
    {
        var (me, foe) = (Fire(), Foe());
        var duel = new DuelState([me], [foe]);
        var jinn = Jinn(new Need(Thing.HarmfulWard, 2));
        Cast(duel, me, At("t1", new TrapEffect(0.1, ["ice"])), foe);
        Assert.Equal(700, Cast(duel, me, jinn, foe).TotalDamage);
        Assert.Single(foe.Effects);
        Cast(duel, me, At("t2", new TrapEffect(0.1, ["ice"])), foe);
        Assert.Equal(1500, Cast(duel, me, jinn, foe).TotalDamage);
        Assert.Empty(foe.Effects);
    }

    [Fact]
    public void The_price_is_gone_before_the_hit_counts_its_traps_and_blades()
    {
        var (me, foe) = (Fire(), Foe());
        var duel = new DuelState([me], [foe]);
        foreach (string id in new[] { "t1", "t2", "t3" }) Cast(duel, me, At(id, new TrapEffect(0.5)), foe);
        Assert.Equal(2250, Cast(duel, me, Jinn(new Need(Thing.HarmfulWard, 2)), foe).TotalDamage);      // only the oldest trap is left

        foreach (string id in new[] { "b1", "b2" }) Cast(duel, me, Own(id, new BladeEffect(0.5)), me);
        Assert.Equal(1500, Cast(duel, me, Jinn(new Need(Thing.HelpfulCharm, 2, OnCaster: true)), foe).TotalDamage);
    }

    [Fact]
    public void Conditions_on_health_on_nothing_being_there_and_on_one_of_two()
    {
        var (me, foe) = (Fire(), Foe());
        var duel = new DuelState([me], [foe]);
        var healthy = Jinn(new Need(Thing.Health, 90, OnCaster: true) { Taking = Taking.Nothing });
        Assert.Equal(1500, Cast(duel, me, healthy, foe).TotalDamage);
        Hurt(me, 100);
        Assert.Equal(1500, Cast(duel, me, healthy, foe).TotalDamage);       // exactly 90%
        Hurt(me, 1);
        Assert.Equal(700, Cast(duel, me, healthy, foe).TotalDamage);

        (me, foe) = (Fire(), Foe(50000));
        duel = new DuelState([me], [foe]);
        var bare = Jinn(new Need(Thing.HelpfulCharm, 0) { AtMost = true, Taking = Taking.Nothing });
        Assert.Equal(1500, Cast(duel, me, bare, foe).TotalDamage);
        Cast(duel, foe, Own("b", new BladeEffect(0.5)), foe);
        Assert.Equal(700, Cast(duel, me, bare, foe).TotalDamage);

        var low = Jinn(new Need(Thing.Health, 33, OnCaster: true) { AtMost = true, Taking = Taking.Nothing },
            new Need(Thing.Health, 33) { AtMost = true, Taking = Taking.Nothing });
        low = low with { Better = low.Better! with { One = true } };
        Assert.Equal(700, Cast(duel, me, low, foe).TotalDamage);
        Hurt(me, 700);
        Assert.Equal(1500, Cast(duel, me, low, foe).TotalDamage);
    }

    [Fact]
    public void Taking_all_means_more_than_were_needed()
    {
        var (me, foe) = (Fire(), Foe());
        var duel = new DuelState([me], [foe]);
        foreach (string id in new[] { "b1", "b2", "b3" }) Cast(duel, me, Own(id, new BladeEffect(0.5, ["ice"])), me);
        Assert.Equal(1500, Cast(duel, me, Jinn(new Need(Thing.HelpfulCharm, 2, OnCaster: true) { Taking = Taking.All }), foe).TotalDamage);
        Assert.Empty(me.Effects);
    }

    [Fact]
    public void A_stronger_heal_can_have_further_parts_too()
    {
        var (me, mate) = (Fire(), new Combatant("mate", "ice", 1000));
        var duel = new DuelState([me, mate], [Foe()]);
        var scion = Own("scion", new HealEffect(100)) with
        {
            Also = [new SpellPart(TargetMode.AllAllies, [HotEffect.Over(30, 3)])],
            Better = new Better([new Need(Thing.Health, 25) { AtMost = true, Taking = Taking.Nothing }], [new HealEffect(200)])
            {
                Also = [new SpellPart(TargetMode.AllAllies, [HotEffect.Over(60, 3)])],
            },
        };
        Hurt(mate, 740);
        Assert.Equal(100, Cast(duel, me, scion, mate).TotalHealing);
        Hurt(mate, 200);
        Assert.Equal(200, Cast(duel, me, scion, mate).TotalHealing);
        Assert.Equal([10, 20], me.Effects.Select(e => e.Amount));
    }

    // ---- what came with them ----

    [Fact]
    public void A_charm_or_ward_can_be_for_the_targets_school()
    {
        var (me, foe) = (Fire(), Foe());
        var duel = new DuelState([me], [foe]);
        Cast(duel, me, At("w", new WeaknessEffect(0.3, [Spell.TargetSchool])) with { CasterEffects = [new ShieldEffect(0.6, [Spell.TargetSchool])] }, foe);
        Assert.Equal(["life"], foe.Effects[0].Schools);
        Assert.Equal(["life"], me.Effects[0].Schools);
        Cast(duel, me, At("w", For(Thing.HarmfulCharm, 1, new ShieldEffect(0.6, [Spell.TargetSchool])) with { ToCaster = true }), foe);
        Assert.Equal(["life"], me.Effects[1].Schools);
    }

    [Theory]
    [InlineData("life", 0.45, 0.65)]
    [InlineData("balance", 0.5, 0.55)]
    public void Such_a_charm_or_ward_can_have_another_number_for_balance(string school, double weakness, double shield)
    {
        var me = Fire();
        var foe = new Combatant("foe", school, 1000);
        var duel = new DuelState([me], [foe]);
        Cast(duel, me, At("w", new WeaknessEffect(0.45, [Spell.TargetSchool]) { OnBalance = 0.5 })
            with { CasterEffects = [new ShieldEffect(0.65, [Spell.TargetSchool]) { OnBalance = 0.55 }] }, foe);
        // N-q49 (e): against Balance it counts for every hit, so it has no school (it had "balance").
        string schools = school == "balance" ? "" : school;
        Assert.Equal((-weakness, schools), (foe.Effects[0].Percent, string.Join('/', foe.Effects[0].Schools ?? [])));
        Assert.Equal((-shield, schools), (me.Effects[0].Percent, string.Join('/', me.Effects[0].Schools ?? [])));
    }

    [Theory]
    [InlineData(0.0, 0.15)]
    [InlineData(0.34, 0.45)]
    [InlineData(0.99, 0.60)]
    public void One_of_several_effects_is_rolled_when_the_spell_lands(double roll, double percent)
    {
        var (me, foe) = (Fire(), Foe());
        var spell = At("x", new DamageEffect(100)) with { CasterEffects = [new OneOfEffect([new BladeEffect(0.15), new BladeEffect(0.45), new BladeEffect(0.60)])] };
        Cast(new DuelState([me], [foe]), me, spell, foe, 0.0, roll);
        Assert.Equal(percent, me.Effects.Single().Percent);
    }

    [Fact]
    public void A_share_of_the_health_is_lost_past_every_shield()
    {
        var (me, foe) = (Fire(1010), Foe());
        var duel = new DuelState([me], [foe]);
        Cast(duel, me, Own("s", new ShieldEffect(0.5)), me);
        Cast(duel, me, Own("tribute", new BladeEffect(0.35)) with { CasterEffects = [new LoseHealthEffect(0.05)] }, me);
        Assert.Equal(1010 - 51, me.Health);                          // 50.5 rounds up
        Assert.Equal(2, me.Effects.Count);
    }

    [Fact]
    public void Over_time_effects_can_be_made_longer_the_newest_first()
    {
        var (me, foe) = (Fire(), Foe());
        var duel = new DuelState([me], [foe]);
        foreach (int n in new[] { 30, 60, 90 }) Cast(duel, me, Own("h" + n, HotEffect.Over(n, 3)), me);
        Cast(duel, me, Own("more", new LengthenEffect(Heal: true, Count: 2, Rounds: 3)), me);
        Assert.Equal([(10, 3), (20, 6), (30, 6)], me.Effects.Select(e => (e.Amount, e.Remaining)));

        Cast(duel, me, At("d", DotEffect.Over(90, 3), DotEffect.After(200, 2)), foe);
        Cast(duel, me, At("more", new LengthenEffect(Heal: false)), foe);
        Assert.Equal([3, 3], foe.Effects.Select(e => e.Remaining));
        Cast(duel, me, At("more", new LengthenEffect(Heal: false, Count: 2)), foe);
        Assert.Equal([4, 4], foe.Effects.Select(e => e.Remaining));
    }

    [Fact]
    public void School_blades_become_blades_for_every_school()
    {
        var (me, foe) = (Fire(), Foe());
        var duel = new DuelState([me], [foe]);
        Cast(duel, me, Own("any", new BladeEffect(0.1)), me);
        Cast(duel, me, Own("f", new BladeEffect(0.2, ["fire"]), new BladeEffect(0.3, ["ice"])), me);
        Cast(duel, foe, At("w", new WeaknessEffect(0.4, ["fire"])), me);
        Cast(duel, me, Own("turn", new OpenBladesEffect(3)), me);
        Assert.Equal([(0.1, 0, "any"), (-0.4, 1, "w"), (0.3, 0, "turn"), (0.2, 0, "turn")],
            me.Effects.Select(e => (e.Percent, e.Schools.Count, e.SpellId!)));
    }

    [Fact]
    public void A_pushed_trap_can_change_its_school()
    {
        var (me, foe) = (Fire(), Foe());
        var duel = new DuelState([me], [foe]);
        Cast(duel, foe, At("t", new TrapEffect(0.35, ["fire"])), me);
        Cast(duel, me, At("push", new PushEffect(Hanging.Ward) { School = "life" }), foe);
        Assert.Empty(me.Effects);
        Assert.Equal((0.35, "life", "push"), (foe.Effects[0].Percent, foe.Effects[0].Schools.Single(), foe.Effects[0].SpellId));
    }

    [Fact]
    public void A_shield_can_be_for_heals()
    {
        var (me, mate) = (Fire(), new Combatant("mate", "ice", 1000));
        var duel = new DuelState([me, mate], [Foe()]);
        Hurt(mate, 900);
        Cast(duel, me, Own("block", new HealWardEffect(-0.6)), mate);
        Assert.Equal(40, Cast(duel, me, Own("heal", new HealEffect(100)), mate).TotalHealing);
        Assert.Empty(mate.Effects);
        Assert.Equal(100, Cast(duel, me, Own("heal", new HealEffect(100)), mate).TotalHealing);
        Cast(duel, me, Own("block", new HealWardEffect(-0.6)), mate);
        Cast(duel, me, Own("hot", HotEffect.Over(300, 3)), mate);       // a heal over time meets it with its first tick
        Assert.Contains(mate.Effects, e => e.Kind == Kind.HealWard);
    }

    // ---- looking ahead ----

    [Fact]
    public void The_foreseen_spell_is_what_the_cast_would_do_now()
    {
        var (me, foe) = (Fire(), Foe());
        var duel = new DuelState([me], [foe]);
        var jinn = Jinn(new Need(Thing.HarmfulWard, 2));
        Assert.Equal(700, ((DamageEffect)jinn.Foreseen(me.Standing, foe.Standing).Spell!.Effects[0]).Amount);
        Cast(duel, me, At("t1", new TrapEffect(0.1)), foe);
        Cast(duel, me, At("t2", new TrapEffect(0.1)), foe);
        Cast(duel, me, At("t3", new TrapEffect(0.1)), foe);
        var seen = jinn.Foreseen(me.Standing, foe.Standing);
        Assert.Equal(1500, ((DamageEffect)seen.Spell!.Effects[0]).Amount);
        Assert.Equal("t1", seen.OnTarget.Single().SpellId);          // what the hit would still meet

        var trade = At("x", For(Thing.HarmfulWard, 2, DotEffect.Over(90, 3)), For(Thing.HarmfulWard, 2, new BladeEffect(0.3)) with { ToCaster = true });
        var after = trade.Foreseen(me.Standing, foe.Standing).Spell!;
        Assert.Equal((2, 1), (after.Effects.Count, after.CasterEffects.Count));      // the second one finds a single trap
        Assert.Null(At("y", For(Thing.HealOverTime, 1, new TrapEffect(0.3))).Foreseen(me.Standing, foe.Standing).Spell);      // it would do nothing
    }

    // ---- computer wizards ----

    private static string? Picks(Combatant me, Combatant foe, params Spell[] spells) =>
        new DuelistAiController(spells).SelectAction(new DuelState([me], [foe]), me).Spell?.Id;

    [Fact]
    public void The_computer_does_not_cast_a_trade_that_would_do_nothing()
    {
        var (me, foe) = (Fire(), Foe());
        var melt = At("melt", For(Thing.HelpfulWard, 1, new DamageEffect(400)));
        Assert.Null(Picks(me, foe, melt));
        Assert.True(new GreedyAiController([melt]).SelectAction(new DuelState([me], [foe]), me).IsPass);

        Cast(new DuelState([me], [foe]), foe, Own("s1", new ShieldEffect(0.5)), foe);
        Assert.Equal("melt", Picks(me, foe, melt));
        Assert.Same(melt, new DuelistAiController([melt]).SelectAction(new DuelState([me], [foe]), me).Spell);   // the card itself, not what it foresaw
        Assert.Same(melt, new GreedyAiController([melt]).SelectAction(new DuelState([me], [foe]), me).Spell);
    }

    [Fact]
    public void The_computer_sees_a_kill_that_only_the_better_version_makes()
    {
        var (me, foe) = (Fire(), Foe(700));
        var sure = At("sure", new DamageEffect(300));
        var jinn = At("jinn", new DamageEffect(100)) with { Better = new Better([new Need(Thing.HarmfulWard, 2)], [new DamageEffect(700)]) };
        Assert.Equal("sure", Picks(me, Foe(300), jinn, sure));
        foreach (string id in new[] { "t1", "t2" }) Cast(new DuelState([me], [foe]), me, At(id, new TrapEffect(0.01)), foe);
        Assert.Equal("jinn", Picks(me, foe, sure, jinn));
    }

    [Fact]
    public void The_computer_does_not_count_the_traps_that_the_card_takes_away()
    {
        // 700 with the traps gone does not finish 800; 600 that meets them (600 x 1.2 x 1.2 = 864) does.
        var (me, foe) = (Fire(), Foe(800));
        foreach (string id in new[] { "t1", "t2" }) Cast(new DuelState([me], [foe]), me, At(id, new TrapEffect(0.2)), foe);
        var jinn = At("jinn", new DamageEffect(100)) with { Better = new Better([new Need(Thing.HarmfulWard, 2)], [new DamageEffect(700)]) };
        Assert.Equal("plain", Picks(me, foe, jinn, At("plain", new DamageEffect(600))));
    }
}
