using ArcanaDuel.Core;
using Kind = ArcanaDuel.Core.CombatantEffectKind;

namespace ArcanaDuel.Tests;

/// <summary>Cards that are put on another card in the hand and change it. The sources are in docs/w101-reference/mechanics.md,
/// section 17. Every number is worked out by hand.</summary>
public class EnchantTests
{
    private static Spell Sun(string id, EnchantEffect what) => new(id, id, "sun", 0, 1.0, TargetMode.Self, [what]);
    private static Spell At(string id, int pips, params SpellEffect[] effects) => new(id, id, "fire", pips, 1.0, TargetMode.SingleEnemy, effects);
    private static Spell Own(string id, params SpellEffect[] effects) => new(id, id, "fire", 0, 1.0, TargetMode.SelfOrAlly, effects);
    private static EnchantEffect Damage(int amount) => new() { Damage = amount };
    private static EnchantEffect Guard(bool helpful) => new() { Protects = helpful ? Protection.Helpful : Protection.Harmful };

    private static int[] Hits(Spell s) => s.Effects.Select(e => e switch { DamageEffect d => d.Min, DotEffect d => d.Total, _ => -1 }).ToArray();

    // --- what it does to the card ------------------------------------------------------------------------------------------------------

    [Fact]
    public void Extra_damage_goes_on_a_hit_and_on_both_ends_of_a_range()
    {
        Assert.Equal([600], Hits(Damage(275).On(At("one", 4, new DamageEffect(325)))!));
        var range = Assert.IsType<DamageEffect>(Damage(100).On(At("range", 3, new DamageEffect(245, 305)))!.Effects[0]);
        Assert.Equal((345, 405), (range.Min, range.Max));
    }

    [Fact]
    public void Two_hits_share_it_and_the_half_point_is_lost()
    {
        Assert.Equal([462, 482], Hits(Damage(275).On(At("two", 6, new DamageEffect(325), new DamageEffect(345)))!));       // 137 each
        var burn = Damage(100).On(At("burn", 4, new DamageEffect(40), DotEffect.Over(435, 3)))!;
        Assert.Equal([90, 485], Hits(burn));
        Assert.Equal(485.0 / 3, ((DotEffect)burn.Effects[1]).Each, 6);
        Assert.Equal([100 + 435], Hits(Damage(100).On(At("only", 4, DotEffect.Over(435, 3)))!));
    }

    [Fact]
    public void A_further_part_counts_as_a_hit_and_other_effects_do_not()
    {
        var both = Damage(300).On(At("both", 5, new DamageEffect(500), new TrapEffect(0.3)) with { Also = [new(TargetMode.AllEnemies, [new DamageEffect(200)])] })!;
        Assert.Equal([650, -1], Hits(both));
        Assert.Equal(350, ((DamageEffect)both.Also[0].Effects[0]).Min);
    }

    [Fact]
    public void A_drain_gets_two_thirds()
    {
        var drain = Assert.IsType<DamageEffect>(Damage(100).On(At("drain", 5, new DamageEffect(400) { DrainPercent = 0.5 }))!.Effects[0]);
        Assert.Equal((467, 0.5), (drain.Min, drain.DrainPercent));
    }

    [Fact]
    public void An_X_card_gets_it_once_on_top_of_all_pips()
    {
        var x = Damage(300).On(At("x", 1, new DamageEffect(80)) with { IsX = true })!;
        Assert.Equal([80], Hits(x));
        Assert.Equal([620], Hits(x.ForPips(4)));
        Assert.Equal([380], Hits(x.ForPips(1)));
    }

    [Fact]
    public void The_stronger_version_of_a_card_gets_it_too()
    {
        var spell = At("ogre", 7, DotEffect.Over(475, 5), DotEffect.Over(475, 5)) with { Better = new([new Need(Thing.HealOverTime, 3, OnCaster: true)], [new DamageEffect(1855)]) };
        var strong = Damage(300).On(spell)!;
        Assert.Equal([625, 625], Hits(strong));
        Assert.Equal(2155, ((DamageEffect)strong.Better!.Effects[0]).Min);
    }

    [Fact]
    public void Extra_healing_goes_on_heals()
    {
        var one = new EnchantEffect { Healing = 100 };
        Assert.Equal(500, ((HealEffect)one.On(new("h", "h", "life", 3, 1.0, TargetMode.SelfOrAlly, [new HealEffect(400)]))!.Effects[0]).Amount);
        var two = one.On(new("h", "h", "life", 1, 1.0, TargetMode.SelfOrAlly, [new HealEffect(30), HotEffect.Over(270, 3)]))!;
        Assert.Equal((80, 320), (((HealEffect)two.Effects[0]).Amount, ((HotEffect)two.Effects[1]).Total));
        Assert.Null(one.On(At("hit", 4, new DamageEffect(325))));
    }

    [Fact]
    public void Accuracy_and_pierce_are_for_cards_that_can_fizzle()
    {
        var sure = new EnchantEffect { Accuracy = 0.25, Pierce = 0.15 };
        var hit = sure.On(new("hit", "hit", "storm", 4, 0.7, TargetMode.SingleEnemy, [new DamageEffect(500)]))!;
        Assert.Equal((0.95, 0.15), (Math.Round(hit.Accuracy, 6), hit.Pierce));
        Assert.Null(sure.On(At("certain", 4, new DamageEffect(500))));
    }

    [Fact]
    public void Blades_and_traps_get_ten_points_more()
    {
        var sharp = new EnchantEffect { Blade = 0.1 };
        Assert.Equal(0.45, ((BladeEffect)sharp.On(Own("blade", new BladeEffect(0.35)))!.Effects[0]).Percent, 6);
        Assert.Null(sharp.On(Own("shield", new ShieldEffect(0.35))));
        Assert.Null(sharp.On(At("weak", 0, new WeaknessEffect(0.35))));
        Assert.Null(sharp.On(At("hit and blade", 4, new DamageEffect(500)) with { CasterEffects = [new BladeEffect(0.35)] }));      // not a charm spell
        var potent = new EnchantEffect { Trap = 0.1 };
        Assert.Equal(0.4, ((TrapEffect)potent.On(At("trap", 0, new TrapEffect(0.3)))!.Effects[0]).Percent, 6);
    }

    [Fact]
    public void What_does_not_fit_is_refused()
    {
        Assert.Null(Damage(100).On(At("free", 0, new DamageEffect(100))));                             // rank 0
        Assert.Null(Damage(100).On(Own("blade", new BladeEffect(0.35))));
        Assert.Null(Damage(100).On(Sun("sun", Damage(50))));                                           // another enchant
        Assert.Null(Damage(100).On(Damage(50).On(At("hit", 4, new DamageEffect(325)))!));              // one for each card
        Assert.Null(Guard(helpful: true).On(At("prism", 0, new PrismEffect("fire", "ice"))));
        Assert.Null(Guard(helpful: true).On(At("trap", 0, new TrapEffect(0.3))));
        Assert.NotNull(Guard(helpful: false).On(At("trap", 0, new TrapEffect(0.3))));
        Assert.Null(new EnchantEffect { Delay = Delay.Before, MorePips = 4 }.On(At("twelve", 12, new DamageEffect(325))));     // 16 pips
    }

    [Fact]
    public void A_mutation_turns_one_card_into_another()
    {
        var fire = new Spell("fire-squid", "Fire Squid", "fire", 4, 0.75, TargetMode.SingleEnemy, [new DamageEffect(400)]);
        var mutate = new EnchantEffect { From = "squid", Into = fire };
        var made = mutate.On(new("squid", "Squid", "storm", 4, 0.7, TargetMode.SingleEnemy, [new DamageEffect(500)]))!;
        Assert.Equal(("fire-squid", "fire", 0.75), (made.Id, made.SchoolId, made.Accuracy));
        Assert.Equal([400], Hits(made));
        Assert.Null(Damage(100).On(made));
        Assert.Null(mutate.On(At("other", 4, new DamageEffect(325))));
    }

    // --- in the hand ---------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Putting_it_on_a_card_costs_no_turn_and_both_cards_come_back_as_they_were()
    {
        var hit = At("hit", 1, new DamageEffect(100));
        var cards = W3Kit.Piles([hit, Sun("strong", Damage(100)), W3Kit.Again]);
        var me = W3Kit.Wizard(cards, pips: 3);
        var foe = W3Kit.Wizard(null, "foe");
        var events = W3Kit.Run(me, new W3Kit.Play(
            (_, c) =>
            {
                Card Find(string id) => c.Hand.Single(x => x.Spell.Id == id);
                var (enchant, on) = (Find("strong"), Find("hit"));
                Assert.Equal(CardRequestResult.DoesNotFit, c.Enchant(enchant, Find("again")));
                Assert.Equal(CardRequestResult.DoesNotFit, c.Enchant(on, enchant));
                Assert.Equal(CardRequestResult.Done, c.Enchant(enchant, on));
                Assert.Equal(CardRequestResult.NotInHand, c.Enchant(enchant, on));
                Assert.Equal([on.Id, Find("again").Id], c.Hand.Select(x => x.Id));      // the enchant left the hand
                return DuelAction.Cast(on, foe);
            },
            (_, c) =>
            {
                Assert.Equal("again", W3Kit.Ids(c.Hand));
                Assert.Equal("hit strong", W3Kit.Ids(c.Hand.Count == 1 ? cards.DiscardPile.OrderBy(x => x.Id) : []));
                return DuelAction.Cast(c.Hand[0]);
            }), foe, new W3Kit.Old(), rounds: 2, format: DuelFormat.PvE, rolls: [0.0, 0.0]);
        Assert.Equal(800, foe.Health);
        Assert.Single(events.OfType<DuelEvent.CardEnchanted>());
        Assert.Equal(2, cards.MainCount);                                               // both can be drawn again
    }

    [Fact]
    public void A_fizzled_card_keeps_it_and_a_discarded_one_lets_it_go()
    {
        var hit = new Spell("hit", "hit", "fire", 1, 0.5, TargetMode.SingleEnemy, [new DamageEffect(100)]);
        var cards = W3Kit.Piles([hit, Sun("strong", Damage(100))]);
        var me = W3Kit.Wizard(cards, pips: 3);
        var foe = W3Kit.Wizard(null, "foe");
        W3Kit.Run(me, new W3Kit.Play(
            (_, c) => { c.Enchant(c.Hand.Single(x => x.Spell.Id == "strong"), c.Hand.Single(x => x.Spell.Id == "hit")); return DuelAction.Cast(c.Hand[0], foe); },
            (_, c) =>
            {
                Assert.Equal([200], Hits(c.Hand.Single().Spell));                        // back from the deck, still with it
                c.Discard(c.Hand[0]);
                Assert.Equal(2, cards.DiscardPile.Count);
                Assert.Equal([100], Hits(cards.DiscardPile.Single(x => x.Spell.Id == "hit").Spell));
                return DuelAction.Pass;
            }), foe, new W3Kit.Old(), rounds: 2, format: DuelFormat.PvE, rolls: [0.9]);
        Assert.Equal(1000, foe.Health);
    }

    [Fact]
    public void Treasure_cards_take_none_and_an_enchant_is_not_cast()
    {
        var cards = W3Kit.Piles([Sun("strong", Damage(100))], [At("gold", 1, new DamageEffect(100))]);
        var me = W3Kit.Wizard(cards, pips: 3);
        var events = W3Kit.Solo(me, new W3Kit.Play((_, c) =>
        {
            c.DrawTreasure(out var gold);
            Assert.Equal(CardRequestResult.DoesNotFit, c.Enchant(c.Hand.Single(x => !x.IsTreasure), gold!));
            return DuelAction.Cast(c.Hand.Single(x => !x.IsTreasure));
        }));
        Assert.Contains(PassReason.NotInHand, W3Kit.Passes(events, me));
        Assert.Equal(2, cards.Hand.Count);
    }

    // --- in the duel -----------------------------------------------------------------------------------------------------------------------

    private static CastResult Cast(DuelState duel, Combatant caster, Spell spell, Combatant target) =>
        new TurnResolver(ScriptedRandom.AlwaysHit).CastAt(duel, caster, spell, [target]);

    private static (Combatant Me, Combatant Foe, DuelState Duel) Two()
    {
        var (me, foe) = (new Combatant("me", "fire", 1000), new Combatant("foe", "ice", 1000));
        return (me, foe, new DuelState([me], [foe]));
    }

    private static string[] On(Combatant c) => c.Effects.Select(e => e.SpellId + (e.Protected ? "!" : "")).ToArray();

    [Fact]
    public void The_pierce_of_the_card_goes_through_a_shield()
    {
        var (me, foe, duel) = Two();
        Cast(duel, foe, Own("shield", new ShieldEffect(0.5)), foe);
        Cast(duel, me, At("hit", 4, new DamageEffect(100)) with { PipCost = 0, Pierce = 0.2 }, foe);
        Assert.Equal(1000 - 70, foe.Health);                                             // the shield is worth 30 of its 50
    }

    [Fact]
    public void A_sharpened_blade_stacks_with_the_plain_one()
    {
        var (me, foe, duel) = Two();
        var blade = Own("blade", new BladeEffect(0.3));
        Cast(duel, me, blade, me);
        Cast(duel, me, new EnchantEffect { Blade = 0.1 }.On(blade)!, me);
        Cast(duel, me, At("hit", 0, new DamageEffect(100)), foe);
        Assert.Equal(1000 - 182, foe.Health);                                            // 100 x 1.3 x 1.4
    }

    [Fact]
    public void What_an_enchant_made_stronger_remembers_the_school_of_that_card_and_nothing_else_does()
    {
        var (me, foe, duel) = Two();
        static Spell With(Spell card, EnchantEffect what)      // out of a real hand: the card on the card is where the school comes in
        {
            var cards = W3Kit.Piles([card, Sun("on", what)], []);
            W3Kit.Run(W3Kit.Wizard(cards, pips: 0), new W3Kit.Old(), W3Kit.Wizard(null, "foe"), new W3Kit.Old(), 1);
            return cards.Hand.Single(c => !c.Spell.IsEnchant).With(cards.Hand.Single(c => c.Spell.IsEnchant))!;
        }
        var blade = Own("blade", new BladeEffect(0.3));
        Cast(duel, me, blade, me);
        Cast(duel, me, With(blade, new EnchantEffect { Blade = 0.1 }), me);
        Cast(duel, me, With(Own("shield", new ShieldEffect(0.5)), new EnchantEffect { Shield = 0.1 }), me);
        Cast(duel, me, With(Own("glued", new BladeEffect(0.2)), Guard(helpful: true)), me);          // protected, not stronger
        Cast(duel, me, With(At("trap", 0, new TrapEffect(0.3)), new EnchantEffect { Trap = 0.1 }), foe);
        Assert.Equal([("blade", 0.3, null), ("blade", 0.4, "sun"), ("glued", 0.2, null), ("shield", -0.6, "sun")], me.Effects.Select(e => (e.SpellId, Math.Round(e.Percent, 6), e.BoostedBy)));
        Assert.Equal("sun", Assert.Single(foe.Effects).BoostedBy);
    }

    [Fact]
    public void A_protected_one_outlives_one_removal_and_does_not_stack_with_the_plain_one()
    {
        var (me, foe, duel) = Two();
        var blade = Own("blade", new BladeEffect(0.3));
        Cast(duel, me, Guard(helpful: true).On(blade)!, me);
        Assert.Equal(["blade!"], On(me));
        Cast(duel, foe, At("sirens", 0, new StealEffect(Hanging.Charm, 2)), me);
        Assert.Equal(["blade"], On(me));                                                 // taking two only took the protection
        Assert.Empty(foe.Effects);
        Cast(duel, foe, At("steal", 0, new StealEffect(Hanging.Charm)), me);
        Assert.Equal([[], ["blade"]], new[] { On(me), On(foe) });

        Cast(duel, me, blade, me);
        Cast(duel, me, Guard(helpful: true).On(blade)!, me);
        Cast(duel, me, At("hit", 0, new DamageEffect(100)), foe);
        Assert.Equal((1000 - 130, 1), (foe.Health, me.Effects.Count));                   // the same blade twice: one counts
    }

    [Fact]
    public void Each_thing_is_asked_once_by_a_removal()
    {
        var (me, foe, duel) = Two();
        Cast(duel, me, Own("s1", new ShieldEffect(0.3)), me);
        Cast(duel, me, Own("s2", new ShieldEffect(0.3)), me);
        Cast(duel, me, Guard(helpful: true).On(Own("s3", new ShieldEffect(0.3)))!, me);
        Cast(duel, foe, At("two", 0, new StealEffect(Hanging.Ward, 2)), me);
        Assert.Equal(["s1", "s3"], On(me));
        Cast(duel, me, Guard(helpful: true).On(Own("s4", new ShieldEffect(0.3)))!, me);
        Cast(duel, foe, At("shatter", 0, new DispelEffect(DispelKind.Ward, DispelReach.AllHelpful)), me);
        Assert.Equal(["s4"], On(me));
        Cast(duel, foe, At("pierce", 0, new DispelEffect(DispelKind.Ward)), me);
        Assert.Empty(me.Effects);
    }

    [Fact]
    public void A_protected_trap_stays_through_a_cleanse_and_what_a_hit_leaves_is_protected_too()
    {
        var (me, foe, duel) = Two();
        Cast(duel, me, Guard(helpful: false).On(At("hit", 4, new DamageEffect(10), new TrapEffect(0.3), new WeaknessEffect(0.2)))! with { PipCost = 0 }, foe);
        Assert.Equal(["hit!", "hit!"], On(foe));
        Cast(duel, foe, Own("cleanse", new CleanseEffect(Hanging.Ward)), foe);
        Assert.Equal([(Kind.Weakness, true), (Kind.Trap, false)], foe.Effects.Select(e => (e.Kind, e.Protected)));
        Cast(duel, me, At("more", 0, new DamageEffect(100)), foe);
        Assert.Equal(1000 - 10 - 130, foe.Health);                                       // a hit still uses it up
    }

    [Fact]
    public void A_cloaked_one_says_so()
    {
        var (me, foe, duel) = Two();
        Cast(duel, me, new EnchantEffect { Cloaks = true }.On(At("trap", 0, new TrapEffect(0.3)))!, foe);
        Assert.True(Assert.Single(foe.Effects).Cloaked);
    }

    // --- delayed ------------------------------------------------------------------------------------------------------------------------------

    private static Spell Later(Delay when, Spell spell) => new EnchantEffect { Delay = when, MorePips = 2 }.On(spell)!;

    /// <summary>A wizard without a hand casts these in turn; after that it passes.</summary>
    private static List<DuelEvent> Turns(Combatant me, Combatant foe, DuelFormat format, int rounds, double[] rolls, params DuelAction[] actions) =>
        W3Kit.Run(me, new W3Kit.Old(actions), foe, new W3Kit.Old(), rounds, format, rolls);

    [Theory]
    [InlineData(DuelFormat.PvE)]
    [InlineData(DuelFormat.PvPAlternating)]
    public void Before_means_at_the_start_of_the_next_turn(DuelFormat format)
    {
        var (me, foe) = (new Combatant("me", "fire", 1000, startingPips: 3), new Combatant("foe", "ice", 1000));
        var blade = Later(Delay.Before, Own("blade", new BladeEffect(0.5)));
        Assert.Equal(2, blade.PipCost);
        var events = Turns(me, foe, format, 2, [0.0, 0.0], DuelAction.Cast(blade, me), DuelAction.Cast(At("hit", 0, new DamageEffect(100)), foe));
        Assert.Equal(1000 - 150, foe.Health);                                            // the blade came first
        Assert.Equal([CastOutcome.Delayed, CastOutcome.Resolved, CastOutcome.Resolved], events.OfType<DuelEvent.SpellCast>().Select(c => c.Result.Outcome));
        Assert.Equal(3 + 2 - 2, me.Pips.Count + (format == DuelFormat.PvPAlternating ? -1 : 0));
    }

    [Fact]
    public void After_means_behind_the_spell_of_the_next_turn()
    {
        var (me, foe) = (new Combatant("me", "fire", 1000, startingPips: 3), new Combatant("foe", "ice", 1000));
        Turns(me, foe, DuelFormat.PvE, 2, [0.0, 0.0], DuelAction.Cast(Later(Delay.After, At("hit", 1, new DamageEffect(100))), foe), DuelAction.Cast(Own("blade", new BladeEffect(0.5)), me));
        Assert.Equal(1000 - 150, foe.Health);
    }

    [Fact]
    public void It_also_comes_when_the_wizard_is_stunned()
    {
        var (me, foe) = (new Combatant("me", "fire", 1000, startingPips: 3), new Combatant("foe", "ice", 1000));
        var hit = Later(Delay.Before, At("hit", 1, new DamageEffect(100)));
        W3Kit.Run(me, new W3Kit.Old(DuelAction.Cast(hit, foe)), foe, new W3Kit.Old(DuelAction.Cast(At("stun", 0, new StunEffect()), me)), 2, DuelFormat.PvE, [0.0, 0.0]);
        Assert.Equal(900, foe.Health);
    }

    [Fact]
    public void A_fizzle_shows_at_once_and_nothing_comes_later()
    {
        var (me, foe) = (new Combatant("me", "fire", 1000, startingPips: 3), new Combatant("foe", "ice", 1000));
        var hit = Later(Delay.Before, new Spell("hit", "hit", "fire", 1, 0.5, TargetMode.SingleEnemy, [new DamageEffect(100)]));
        var events = Turns(me, foe, DuelFormat.PvE, 2, [0.9], DuelAction.Cast(hit, foe));
        Assert.Equal(CastOutcome.Fizzled, Assert.Single(events.OfType<DuelEvent.SpellCast>()).Result.Outcome);
        Assert.Equal((1000, 5), (foe.Health, me.Pips.Count));
    }

    [Fact]
    public void An_X_card_pays_the_extra_pips_out_of_its_own()
    {
        var (me, foe) = (new Combatant("me", "fire", 1000, startingPips: 5), new Combatant("foe", "ice", 1000));
        var x = Later(Delay.Before, At("x", 1, new DamageEffect(80)) with { IsX = true });
        Assert.Equal(3, x.PipCost);
        Turns(me, foe, DuelFormat.PvE, 2, [0.0], DuelAction.Cast(x, foe));
        Assert.Equal(1000 - 4 * 80, foe.Health);                                         // six pips, two of them for the delay
    }

    [Fact]
    public void Nothing_comes_when_the_caster_fell_or_the_target_is_gone()
    {
        var (me, foe) = (new Combatant("me", "fire", 1000, startingPips: 3), new Combatant("foe", "ice", 1000));
        var friend = new Combatant("friend", "ice", 1000);
        var hit = Later(Delay.Before, At("hit", 1, new DamageEffect(100)));
        var mine = new Combatant("mine", "fire", 5000);
        var events = W3Kit.Go(new DuelState([me, mine], [foe, friend]), new Dictionary<Combatant, IDuelController>
        {
            [me] = new W3Kit.Old(DuelAction.Cast(hit, foe)), [mine] = new W3Kit.Old(DuelAction.Cast(W3Kit.Kill, foe)),
            [foe] = new W3Kit.Old(), [friend] = new W3Kit.Old(),
        }, 2, DuelFormat.PvE, 0, [0.0, 0.0]);
        Assert.Contains(PassReason.TargetUnavailable, W3Kit.Passes(events, me));
        Assert.Equal(1000, friend.Health);
    }

    // --- computer wizards --------------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Computer_wizards_put_them_on_their_strongest_cards(bool hard)
    {
        var (small, big, blade) = (At("small", 1, new DamageEffect(100)), At("big", 2, new DamageEffect(300)), Own("blade", new BladeEffect(0.3)));
        var all = new[] { small, big, blade, Sun("strong", Damage(100)), Sun("sharp", new EnchantEffect { Blade = 0.1 }), Sun("late", new EnchantEffect { Delay = Delay.After, MorePips = 4 }) };
        var cards = W3Kit.Piles(all, [W3Kit.Skill("gold")]);
        var me = W3Kit.Wizard(cards, pips: 0);
        var events = W3Kit.Run(me, hard ? new DuelistAiController(all) : new GreedyAiController(all), W3Kit.Wizard(null, "foe"), new W3Kit.Old(), 1, DuelFormat.PvE, [0.0]);
        Assert.Equal(["sharp on blade", "strong on big"], events.OfType<DuelEvent.CardEnchanted>().Select(e => $"{e.Enchant.Spell.Id} on {e.On.Spell.Id}").Order());
        Assert.Contains(cards.DiscardPile, c => c.Spell.Id == "late");
    }
}
