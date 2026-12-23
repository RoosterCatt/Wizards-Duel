using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>Minions: wizards bring them into the duel, they cast their own list of spells and leave. The sources are in
/// docs/w101-reference/mechanics.md, section 17. Accuracy 1.0 still takes one roll for each cast.</summary>
public class MinionTests
{
    private static Spell Bonk(int damage = 45, int pips = 0, double accuracy = 1.0) =>
        new("bonk", "bonk", "myth", pips, accuracy, TargetMode.SingleEnemy, [new DamageEffect(damage)]);

    private static MinionStep Step(params Spell[] spells) => new(spells);
    private static readonly MinionStep Rest = new([]);

    private static MinionKind Kind(params MinionStep[] way) => new("pal", "Pal", "myth", 2, [way]);

    private static Spell Summon(params MinionKind[] kinds) =>
        new("summon", "summon", "myth", 0, 1.0, TargetMode.Self, [new SummonEffect(kinds)]);

    private static Combatant Wizard(string name, int pips = 0, int level = 50, int health = 5000) => new(name, "fire", health, startingPips: pips) { Level = level };

    private static List<DuelEvent> Go(Combatant[] a, Combatant[] b, IDuelController mine, int rounds, double[] rolls, IDuelController? theirs = null,
        DuelFormat format = DuelFormat.PvPAlternating, int start = 0, Action<DuelEvent>? watch = null)
    {
        var who = a.Skip(1).Concat(b.Skip(1)).ToDictionary(c => c, _ => (IDuelController)new W3Kit.Old());
        who[a[0]] = mine;
        who[b[0]] = theirs ?? new W3Kit.Old();
        return W3Kit.Go(new DuelState(a, b), who, rounds, format, start, rolls, watch);
    }

    /// <summary>Something that is on a wizard when the duel begins.</summary>
    private static void Put(Combatant on, params SpellEffect[] effects) =>
        new TurnResolver(ScriptedRandom.AlwaysHit).Cast(new DuelState([on], [Wizard("nobody")]), on, new Spell("put", "put", "fire", 0, 1.0, TargetMode.SelfOrAlly, effects), on);

    private static double[] Rolls(int count) => new double[count];
    private static DuelAction Cast(Spell s, Combatant? at = null) => DuelAction.Cast(s, at);

    [Fact]
    public void It_comes_after_the_cast_rests_for_the_round_then_casts_in_order_and_leaves()
    {
        var (me, foe) = (Wizard("me"), Wizard("foe"));
        var events = Go([me], [foe], new W3Kit.Old(Cast(Summon(Kind(Step(Bonk(45)), Rest, Step(Bonk(50)))))), 5, Rolls(3));

        var came = Assert.Single(events.OfType<DuelEvent.MinionCame>());
        var pal = came.Minion;
        Assert.Equal((me, "Pal", "myth", 282, 1), (came.Owner, pal.Name, pal.SchoolId, pal.MaxHealth, pal.Place));     // 2.82 x rank 2 x level 50
        Assert.Equal([me, foe, pal], came.TurnOrder);
        var mine = events.Where(e => e is DuelEvent.SpellCast c && c.Result.Caster == pal || e is DuelEvent.Passed p && p.Combatant == pal
            || e is DuelEvent.MinionLeft || e is DuelEvent.RoundStarted).Select(e => e switch
            {
                DuelEvent.SpellCast c => "hits for " + c.Result.TotalDamage,
                DuelEvent.Passed => "rests",
                DuelEvent.MinionLeft l => "leaves: " + l.Reason,
                DuelEvent.RoundStarted r => "round " + r.Round,
                _ => "",
            });
        Assert.Equal(["round 1", "round 2", "hits for 45", "round 3", "rests", "round 4", "hits for 50", "round 5", "leaves: Done"], mine);
        Assert.Equal(5000 - 95, foe.Health);
        Assert.Null(me.Minion);
    }

    [Theory]
    [InlineData(3, 127, 1074)]     // the video: 1,076 at about level 127
    [InlineData(3, 23, 194)]       // and 194 at level 23
    [InlineData(4, 180, 2030)]
    public void Its_health_goes_by_its_rank_and_the_level_of_its_wizard(int rank, int level, int health)
    {
        var (me, foe) = (Wizard("me", level: level), Wizard("foe"));
        var kind = new MinionKind("pal", "Pal", "myth", rank, [[Step(Bonk())]]);
        Assert.Equal(health, kind.HealthAt(level));
        Go([me], [foe], new W3Kit.Old(Cast(Summon(kind))), 1, Rolls(1));
        Assert.Equal(health, me.Minion!.Health);
    }

    [Fact]
    public void It_takes_one_of_the_four_places_so_four_wizards_have_none()
    {
        Combatant[] Side(string n, int size) => Enumerable.Range(0, size).Select(i => Wizard(n + i)).ToArray();
        var (three, four) = (Side("a", 3), Side("b", 4));
        var summon = Cast(Summon(Kind(Step(Bonk()))));
        var events = Go(three, four, new W3Kit.Old(summon), 1, Rolls(1), new W3Kit.Old(summon));
        Assert.Equal(3, Assert.Single(events.OfType<DuelEvent.MinionCame>()).Minion.Place);
        Assert.Equal([PassReason.NoPlace], W3Kit.Passes(events, four[0]));
        Assert.Null(four[0].Minion);
    }

    [Fact]
    public void The_round_it_comes_in_nobody_can_aim_at_it_and_hits_on_everybody_miss_it()
    {
        var (me, foe) = (Wizard("me"), Wizard("foe"));
        var storm = new Spell("storm", "storm", "fire", 0, 1.0, TargetMode.AllEnemies, [new DamageEffect(100)]);
        var events = Go([me], [foe], new W3Kit.Old(Cast(Summon(Kind(Rest, Rest, Rest, Step(Bonk()))))), 2, Rolls(3), new W3Kit.Old(Cast(storm), Cast(storm)));
        var casts = events.OfType<DuelEvent.SpellCast>().Where(c => c.Result.Caster == foe).Select(c => c.Result.Targets.Count);
        Assert.Equal([1, 2], casts);
        Assert.Equal(182, me.Minion!.Health);
    }

    [Fact]
    public void A_new_one_takes_the_place_of_the_old_one()
    {
        var (me, foe) = (Wizard("me"), Wizard("foe"));
        var summon = Cast(Summon(Kind(Rest, Rest, Rest, Step(Bonk()))));
        var events = Go([me], [foe], new W3Kit.Old(summon, summon), 2, Rolls(2));
        var left = Assert.Single(events.OfType<DuelEvent.MinionLeft>());
        var came = events.OfType<DuelEvent.MinionCame>().ToArray();
        Assert.Equal((came[0].Minion, MinionExit.Replaced), (left.Minion, left.Reason));
        Assert.Equal((came[1].Minion, 1), (me.Minion, me.Minion!.Place));
        Assert.Equal(2, came.Length);
    }

    [Fact]
    public void A_defeated_one_is_gone_and_nobody_mourns()
    {
        var (me, foe) = (Wizard("me"), Wizard("foe"));
        DuelEvent.MinionLeft? left = null;
        var events = Go([me], [foe], new W3Kit.Old(Cast(Summon(Kind(Rest, Rest, Step(Bonk()))))), 2, Rolls(2),
            new W3Kit.Play((_, _) => DuelAction.Pass, (_, _) => Cast(W3Kit.Kill, me.Minion)), watch: e => left = e as DuelEvent.MinionLeft ?? left);
        Assert.Equal(MinionExit.Defeated, left!.Reason);
        Assert.Equal([me, foe], left.TurnOrder);
        Assert.Empty(events.OfType<DuelEvent.Defeated>());
        Assert.Null(me.Minion);
        Assert.Null(events.OfType<DuelEvent.DuelOver>().Single().Outcome.Winner);
    }

    [Fact]
    public void A_side_is_beaten_when_its_wizards_are_down()
    {
        var (me, foe) = (Wizard("me"), Wizard("foe"));
        var state = new DuelState([me], [foe]);
        var who = new Dictionary<Combatant, IDuelController>
        {
            [me] = new W3Kit.Old(Cast(Summon(Kind(Rest, Rest, Rest, Step(Bonk()))))), [foe] = new W3Kit.Old(DuelAction.Pass, Cast(W3Kit.Kill, me)),
        };
        var events = W3Kit.Go(state, who, 5, DuelFormat.PvPAlternating, 0, Rolls(2));
        Assert.Equal((true, 2), (ReferenceEquals(state.TeamB, state.Winner), state.TeamA.Count));
        Assert.Equal(2, events.OfType<DuelEvent.DuelOver>().Single().Outcome.Rounds);
    }

    [Fact]
    public void It_waits_for_its_pips_and_casts_again_what_fizzled()
    {
        var (me, foe) = (Wizard("me"), Wizard("foe"));
        // It starts with 1 pip and has 2 on its first turn. A spell for 3 comes on its second turn.
        var events = Go([me], [foe], new W3Kit.Old(Cast(Summon(Kind(Step(Bonk(300, 3, 0.5)))))), 4, [0.0, 0.9, 0.1]);
        var pal = events.OfType<DuelEvent.MinionCame>().Single().Minion;
        Assert.Equal([CastOutcome.Fizzled, CastOutcome.Resolved], events.OfType<DuelEvent.SpellCast>().Where(c => c.Result.Caster == pal).Select(c => c.Result.Outcome));
        Assert.Equal([PassReason.ChoseTo], W3Kit.Passes(events, pal));
        Assert.Equal((0, 4700), (pal.AsMinion!.CastsLeft, foe.Health));
    }

    [Fact]
    public void It_plays_in_PvE_after_its_side_and_gets_a_pip_each_round()
    {
        var (me, foe) = (Wizard("me"), Wizard("foe"));
        var events = Go([me], [foe], new W3Kit.Old(Cast(Summon(Kind(Step(Bonk(10, 2)), Step(Bonk(20, 1)))))), 3, Rolls(3), format: DuelFormat.PvE);
        Assert.Equal([me, events.OfType<DuelEvent.MinionCame>().Single().Minion, foe], events.OfType<DuelEvent.MinionCame>().Single().TurnOrder);
        Assert.Equal(4970, foe.Health);
    }

    [Fact]
    public void It_picks_one_of_several_by_a_roll_and_never_the_same_one_twice_when_each_comes_once()
    {
        Spell S(string id) => new(id, id, "myth", 0, 1.0, TargetMode.SingleEnemy, [new TrapEffect(0.1)]);
        var all = new[] { S("a"), S("b"), S("c") };
        var any = Step(all);
        var each = any with { Pick = MinionPick.New };
        string Casts(MinionStep step, double[] rolls)
        {
            var (me, foe) = (Wizard("me"), Wizard("foe"));
            var events = Go([me], [foe], new W3Kit.Old(Cast(Summon(Kind(step, step, step)))), 4, rolls);
            return string.Concat(events.OfType<DuelEvent.SpellCast>().Select(c => c.Result.Spell.Id).Skip(1));
        }
        // Each turn: one roll which, one for accuracy. The last one of "each once" is certain and takes no roll.
        Assert.Equal("ccc", Casts(any, [0, 0.99, 0, 0.99, 0, 0.99, 0]));
        Assert.Equal("cba", Casts(each, [0, 0.99, 0, 0.99, 0, 0]));
    }

    [Fact]
    public void One_of_several_lists_is_rolled_on_its_first_turn()
    {
        Spell S(string id) => new(id, id, "myth", 0, 1.0, TargetMode.SingleEnemy, [new TrapEffect(0.1)]);
        var kind = new MinionKind("pal", "Pal", "myth", 2, [[Step(S("a")), Step(S("b"))], [Step(S("b")), Step(S("a"))]]);
        foreach (var (roll, want) in new[] { (0.0, "ab"), (0.6, "ba") })
        {
            var (me, foe) = (Wizard("me"), Wizard("foe"));
            var events = Go([me], [foe], new W3Kit.Old(Cast(Summon(kind))), 3, [0, roll, 0, 0]);
            Assert.Equal(want, string.Concat(events.OfType<DuelEvent.SpellCast>().Select(c => c.Result.Spell.Id).Skip(1)));
        }
    }

    [Fact]
    public void The_first_that_can_be_done_goes_by_what_is_there()
    {
        var shatter = new Spell("shatter", "shatter", "myth", 0, 1.0, TargetMode.SingleEnemy, [new DispelEffect(DispelKind.Ward, DispelReach.AllHelpful)]);
        var pierce = new Spell("pierce", "pierce", "myth", 0, 1.0, TargetMode.SingleEnemy, [new DispelEffect(DispelKind.Ward)]);
        var step = Step(shatter, pierce) with { Pick = MinionPick.First };
        foreach (var (shields, want) in new[] { (0, "-"), (1, "pierce"), (2, "shatter") })
        {
            var (me, foe) = (Wizard("me"), Wizard("foe"));
            for (int i = 0; i < shields; i++) Put(foe, new ShieldEffect(0.1 + 0.1 * i));
            var events = Go([me], [foe], new W3Kit.Old(Cast(Summon(Kind(step)))), 2, Rolls(want == "-" ? 1 : 2));
            Assert.Equal(want, events.OfType<DuelEvent.SpellCast>().Select(c => c.Result.Spell.Id).Skip(1).FirstOrDefault() ?? "-");
        }
    }

    [Fact]
    public void Good_spells_go_to_its_wizard_or_itself_and_heals_to_who_needs_them_more()
    {
        var blade = new Spell("blade", "blade", "myth", 0, 1.0, TargetMode.SelfOrAlly, [new BladeEffect(0.2)]);
        var heal = new Spell("heal", "heal", "life", 0, 1.0, TargetMode.SelfOrAlly, [new HealEffect(100)]);
        string To(MinionStep step, double[] rolls, int hurt = 0)
        {
            var (me, foe) = (Wizard("me"), Wizard("foe"));
            if (hurt > 0) Put(me, new LoseHealthEffect(0.2));
            var events = Go([me], [foe], new W3Kit.Old(Cast(Summon(Kind(step)))), 2, rolls);
            return events.OfType<DuelEvent.SpellCast>().Last().Result.Targets.Single().Target.Name;
        }
        Assert.Equal("me", To(Step(blade), [0, 0]));
        Assert.Equal("Pal", To(Step(blade) with { Aim = MinionAim.Self }, [0, 0]));
        Assert.Equal("me", To(Step(blade) with { Aim = MinionAim.Either }, [0, 0.1, 0]));
        Assert.Equal("Pal", To(Step(blade) with { Aim = MinionAim.Either }, [0, 0.9, 0]));
        Assert.Equal("me", To(Step(heal), [0, 0], hurt: 1000));
    }

    [Fact]
    public void It_goes_for_the_one_across_and_else_for_the_first_wizard()
    {
        var kind = Kind(Step(Bonk()));
        string Hits(int theirs)
        {
            var me = Wizard("me");
            var them = Enumerable.Range(0, theirs).Select(i => Wizard("foe" + i)).ToArray();
            var events = Go([me], them, new W3Kit.Old(Cast(Summon(kind))), 2, Rolls(2));
            return events.OfType<DuelEvent.SpellCast>().Last().Result.Targets.Single().Target.Name;
        }
        Assert.Equal("foe0", Hits(1));
        Assert.Equal("foe1", Hits(3));
    }

    [Fact]
    public void A_sacrifice_gives_what_the_card_says_and_the_minion_is_gone()
    {
        var (me, foe) = (Wizard("me"), Wizard("foe"));
        Put(me, new LoseHealthEffect(0.2));
        var offer = new Spell("offer", "offer", "myth", 0, 1.0, TargetMode.OwnMinion, [new SacrificeEffect()]) { CasterEffects = [new HealEffect(400)] };
        // The first try comes before there is a minion and is a pass.
        var events = Go([me], [foe], new W3Kit.Old(Cast(offer), Cast(Summon(Kind(Rest, Rest, Rest, Step(Bonk())))), Cast(offer)), 3, Rolls(2));
        Assert.Equal([PassReason.NoMinion], W3Kit.Passes(events, me));
        Assert.Equal((4400, MinionExit.Sacrificed), (me.Health, events.OfType<DuelEvent.MinionLeft>().Single().Reason));
        Assert.Null(me.Minion);
    }

    [Fact]
    public void Sap_takes_a_rank_of_health_for_good_and_pays_once_for_it()
    {
        var (me, foe) = (Wizard("me"), Wizard("foe"));
        var sap = new Spell("sap", "sap", "life", 0, 1.0, TargetMode.EnemyMinion,
            [new TradeEffect([new Need(Thing.MinionRank)], 1, [new BladeEffect(0.35, ["life"]), new BladeEffect(0.35, ["life"])]) { ToCaster = true }]);
        var healths = new List<(int, int, int)>();
        var events = Go([me], [foe], new W3Kit.Old(Cast(Summon(Kind(Rest, Rest, Rest, Step(Bonk()))))), 3, Rolls(3),
            new W3Kit.Play((_, _) => DuelAction.Pass, (_, _) => Cast(sap, me.Minion), (_, _) => Cast(sap, me.Minion)),
            watch: e => { if (e is DuelEvent.SpellCast c && c.Result.Caster == foe) { var m = c.Result.Targets[0].Target; healths.Add((m.Health, m.MaxHealth, m.AsMinion!.RanksLeft)); } });
        Assert.Equal([(141, 141, 1), (0, 1, 0)], healths);        // a maximum of 0 does not exist
        Assert.Equal(4, foe.ActiveCharms.Count);
        Assert.Equal(MinionExit.Defeated, events.OfType<DuelEvent.MinionLeft>().Single().Reason);
    }

    [Fact]
    public void A_borrowed_one_fights_for_the_other_side_for_two_of_its_turns()
    {
        var (me, foe) = (Wizard("me"), Wizard("foe"));
        var borrow = new Spell("borrow", "borrow", "fire", 0, 1.0, TargetMode.EnemyMinion, [new BorrowEffect(2)]);
        var bonk = Step(Bonk());
        var events = Go([me], [foe], new W3Kit.Old(Cast(Summon(Kind(bonk, bonk, bonk, bonk)))), 5, Rolls(6),
            new W3Kit.Play((_, _) => DuelAction.Pass, (_, _) => Cast(borrow, me.Minion)));
        var pal = events.OfType<DuelEvent.MinionCame>().Single().Minion;
        // Order: me, foe, Pal. Borrowed before its first turn: two hits on its own wizard, then two on the other side.
        Assert.Equal(["me", "me", "foe", "foe"], events.OfType<DuelEvent.SpellCast>().Where(c => c.Result.Caster == pal).Select(c => c.Result.Targets.Single().Target.Name));
    }

    [Fact]
    public void Cards_for_minions_shield_heal_and_swap_and_one_lets_it_start_again()
    {
        var (me, foe) = (Wizard("me"), Wizard("foe"));
        Put(me, new WeaknessEffect(0.25), new DotEffect(10, 9));
        var shield = new Spell("shield", "shield", "myth", 0, 1.0, TargetMode.OwnMinion, [new ShieldEffect(0.7)]);
        var swap = new Spell("swap", "swap", "myth", 0, 1.0, TargetMode.OwnMinion, [new SwapAllEffect()]);
        var again = new Spell("again2", "again2", "myth", 0, 1.0, TargetMode.OwnMinion, [new RestartMinionEffect()]);
        var bonk = Step(Bonk());
        var events = Go([me], [foe], new W3Kit.Old(Cast(Summon(Kind(bonk, bonk))), Cast(shield), Cast(swap), Cast(again)), 4, Rolls(7));
        var pal = me.Minion!;
        Assert.Equal((1, 1), (me.ActiveWards.Count, pal.ActiveOverTimeCount));     // the shield is with its wizard, the fire with the minion
        Assert.Equal((0, 0, 0), (me.ActiveCharms.Count, me.ActiveOverTimeCount, pal.ActiveWards.Count));
        Assert.Equal(1, pal.AsMinion!.CastsLeft);                                  // cast two, started again, cast one
    }

    [Fact]
    public void A_drain_from_the_own_minion_heals_its_wizard()
    {
        var (me, foe) = (Wizard("me"), Wizard("foe"));
        Put(me, new LoseHealthEffect(0.2));
        var steal = new Spell("steal", "steal", "death", 0, 1.0, TargetMode.OwnMinion, [new DamageEffect(300) { DrainPercent = 1.0 }]);
        Go([me], [foe], new W3Kit.Old(Cast(Summon(Kind(Rest, Rest, Rest, Step(Bonk())))), Cast(steal)), 2, Rolls(2));
        Assert.Equal((4300, null), (me.Health, me.Minion));        // like every drain: the whole hit counts
    }

    [Fact]
    public void An_X_card_brings_the_one_for_its_pips_and_takes_no_more_than_it_has_kinds()
    {
        MinionKind K(int rank) => new("k" + rank, "K" + rank, "myth", rank, [[Rest, Rest, Rest, Step(Bonk())]]);
        var card = Summon(K(2), K(3), K(4)) with { PipCost = 1, IsX = true, MostPips = 3 };
        foreach (var (pips, kind, left) in new[] { (0, "K2", 0), (1, "K3", 0), (5, "K4", 3) })
        {
            var (me, foe) = (Wizard("me", pips), Wizard("foe"));      // and one for the round
            var after = -1;
            Go([me], [foe], new W3Kit.Old(Cast(card)), 1, Rolls(1), watch: e => { if (e is DuelEvent.SpellCast) after = me.Pips.PlainPips; });
            Assert.Equal((kind, left), (me.Minion!.Name, after));
        }
    }

    [Fact]
    public void A_card_can_bring_one_of_several_by_a_roll()
    {
        MinionKind K(string n) => new(n, n, "myth", 2, [[Step(Bonk())]]);
        var card = new Spell("any", "any", "balance", 0, 1.0, TargetMode.Self, [new OneOfEffect([new SummonEffect([K("a")]), new SummonEffect([K("b")]), new SummonEffect([K("c")])])]);
        Assert.True(card.OnlySummons);
        var (me, foe) = (Wizard("me"), Wizard("foe"));
        Go([me], [foe], new W3Kit.Old(Cast(card)), 1, [0, 0.5]);
        Assert.Equal("b", me.Minion!.Name);
    }

    [Fact]
    public void A_hit_that_also_brings_one_hits_even_without_a_place()
    {
        var card = Bonk(500) with { CasterEffects = [new SummonEffect([Kind(Step(Bonk()))])] };
        foreach (int size in new[] { 1, 4 })
        {
            var mine = Enumerable.Range(0, size).Select(i => Wizard("me" + i)).ToArray();
            var foe = Wizard("foe");
            Go(mine, [foe], new W3Kit.Old(Cast(card, foe)), 1, Rolls(1));
            Assert.Equal((4500, size == 1), (foe.Health, mine[0].Minion is not null));
        }
    }

    [Fact]
    public void One_more_minion_comes_only_if_its_condition_holds_on_the_caster()
    {
        var card = new Spell("swarm", "swarm", "life", 0, 1.0, TargetMode.AllAllies, [new HealEffect(55)])
        {
            CasterEffects = [new TradeEffect([new Need(Thing.DamageOverTime, OnCaster: true) { Taking = Taking.Nothing }], 1, [new SummonEffect([Kind(Step(Bonk()))])])],
        };
        foreach (bool burns in new[] { false, true })
        {
            var (me, foe) = (Wizard("me"), Wizard("foe"));
            if (burns) Put(me, new DotEffect(10, 5));
            Go([me], [foe], new W3Kit.Old(Cast(card)), 1, Rolls(1));
            Assert.Equal(burns, me.Minion is not null);
        }
    }

    [Fact]
    public void It_does_not_count_as_a_wizard_for_stun_blocks()
    {
        var (me, foe) = (Wizard("me"), Wizard("foe"));
        Go([me], [foe], new W3Kit.Old(Cast(Summon(Kind(Rest, Rest, Rest, Step(Bonk())))), Cast(W3Kit.Daze, foe)), 2, Rolls(2));
        Assert.Equal(1, foe.StunBlocks);
    }

    [Fact]
    public void A_stun_on_it_costs_it_a_turn_but_no_cast()
    {
        var (me, foe) = (Wizard("me"), Wizard("foe"));
        var events = Go([me], [foe], new W3Kit.Old(Cast(Summon(Kind(Step(Bonk()))))), 3, Rolls(3),
            new W3Kit.Play((_, _) => DuelAction.Pass, (_, _) => Cast(W3Kit.Daze, me.Minion)));
        var pal = events.OfType<DuelEvent.MinionCame>().Single().Minion;
        Assert.Equal([PassReason.Stunned], W3Kit.Passes(events, pal));
        Assert.Equal(4955, foe.Health);
    }

    [Fact]
    public void It_dies_of_damage_over_time_on_its_own_turn()
    {
        var (me, foe) = (Wizard("me"), Wizard("foe"));
        var burn = new Spell("burn", "burn", "fire", 0, 1.0, TargetMode.SingleEnemy, [new DotEffect(300, 3)]);
        var events = Go([me], [foe], new W3Kit.Old(Cast(Summon(Kind(Step(Bonk()))))), 3, Rolls(2),
            new W3Kit.Play((_, _) => DuelAction.Pass, (_, _) => Cast(burn, me.Minion)));
        Assert.Equal(MinionExit.Defeated, events.OfType<DuelEvent.MinionLeft>().Single().Reason);
        Assert.Equal(5000, foe.Health);
        Assert.Empty(events.OfType<DuelEvent.Defeated>());
    }

    [Fact]
    public void A_spike_lets_the_next_hit_of_its_school_through_the_armor()
    {
        var me = Wizard("me");
        var foe = new Combatant("foe", "fire", 5000, resist: new Dictionary<string, double> { ["myth"] = 0.6 });
        Put(foe, new ShieldEffect(0.2));
        var spike = new Spell("spike", "spike", "myth", 0, 1.0, TargetMode.SingleEnemy, [new SpikeEffect(0.45, ["myth"])]);
        // The fire hit takes the shield and leaves the spike. Then 1000 myth against 60% resist with 45% pierced, and once more without.
        Go([me], [foe], new W3Kit.Old(Cast(spike, foe), Cast(W3Kit.Hit, foe), Cast(Bonk(1000), foe), Cast(Bonk(1000), foe)), 4, Rolls(4));
        Assert.Equal(5000 - 80 - 850 - 400, foe.Health);
    }

    [Fact]
    public void Computer_wizards_summon_once_when_there_is_room_and_go_for_wizards()
    {
        var summon = Summon(Kind(Step(Bonk()), Step(Bonk()), Step(Bonk()))) with { PipCost = 1 };
        var hit = new Spell("hit2", "hit2", "fire", 1, 1.0, TargetMode.SingleEnemy, [new DamageEffect(90)]);
        foreach (bool clever in new[] { true, false })
        {
            var (me, foe) = (Wizard("me", pips: 2, health: 1000), Wizard("foe", health: 1000));
            IDuelController ai = clever ? new DuelistAiController([summon, hit]) : new GreedyAiController([summon, hit]);
            var events = new List<DuelEvent>();
            var theirs = new W3Kit.Old(Cast(Summon(Kind(Rest, Rest, Rest, Rest, Step(Bonk())))));
            new DuelEngine(ScriptedRandom.AlwaysHit).Run(new DuelState([me], [foe]), new Dictionary<Combatant, IDuelController> { [me] = ai, [foe] = theirs },
                3, DuelFormat.PvPAlternating, 0, events.Add);
            Assert.Single(events.OfType<DuelEvent.MinionCame>(), e => e.Owner == me);
            Assert.Contains(events.OfType<DuelEvent.SpellCast>(), c => c.Result.Caster == me && c.Result.Spell.Id == "hit2");
            Assert.All(events.OfType<DuelEvent.SpellCast>().Where(c => c.Result.Caster == me && c.Result.Spell.Id == "hit2"), c => Assert.Equal(foe, c.Result.Targets[0].Target));
        }
    }

    // ---- the minions of people help whoever is hurt most (user, 2026-12-22) ----

    private static readonly Spell Mend = new("mend", "mend", "life", 0, 1.0, TargetMode.SelfOrAlly, [new HealEffect(100)]);
    private static readonly Spell Pane = new("pane", "pane", "ice", 0, 1.0, TargetMode.SelfOrAlly, [new ShieldEffect(0.5)]);
    private static readonly Spell Bubble = new("bubble", "bubble", "ice", 0, 1.0, TargetMode.SelfOrAlly, [new AbsorbEffect(100)]);
    private static readonly Spell Knife = new("knife", "knife", "myth", 0, 1.0, TargetMode.SelfOrAlly, [new BladeEffect(0.2)]);

    /// <summary>Who the minion of "me" casts on in round 2. <paramref name="lost"/>: the share of health me, ann and bob have lost. <paramref name="poke"/>: what the foe does to the minion
    /// first. Every roll is used up, the same ones with and without a person on the side.</summary>
    private static string Helped(MinionStep step, double[] lost, bool people = true, double[]? rolls = null, Func<Combatant, DuelAction>? poke = null, int peopleTeam = 0)
    {
        var side = new[] { Wizard("me"), Wizard("ann"), Wizard("bob") };
        for (int i = 0; i < side.Length; i++) if (lost[i] > 0) Put(side[i], new LoseHealthEffect(lost[i]));
        var foe = Wizard("foe");
        var who = side.Skip(1).ToDictionary(c => c, _ => (IDuelController)new W3Kit.Old());
        who[side[0]] = new W3Kit.Old(Cast(Summon(Kind(step))));
        who[foe] = poke is null ? new W3Kit.Old() : new W3Kit.Play((_, _) => DuelAction.Pass, (_, _) => poke(side[0].Minion!));
        var state = new DuelState(side, [foe]) { PeopleTeams = people ? [peopleTeam] : [] };
        var events = W3Kit.Go(state, who, 2, DuelFormat.PvPAlternating, 0, rolls ?? [0, 0]);
        return events.OfType<DuelEvent.SpellCast>().Last(c => c.Result.Caster.AsMinion is not null).Result.Targets.Single().Target.Name;
    }

    [Fact]
    public void A_minion_of_people_heals_and_shields_the_teammate_who_is_hurt_most()
    {
        foreach (var spell in new[] { Mend, Pane, Bubble })
        {
            Assert.Equal("ann", Helped(Step(spell), [0.1, 0.5, 0.2]));
            Assert.Equal("bob", Helped(Step(spell), [0.0, 0.0, 0.2]));
            Assert.Equal("ann", Helped(Step(spell), [0.0, 0.3, 0.3]));                    // a tie: the first by place
            Assert.Equal("bob", Helped(Step(spell), [0.0, 1.0, 0.2]));                    // ann is down: the living only
            Assert.Equal("me", Helped(Step(spell), [0.0, 0.0, 0.0]));                     // nobody is hurt: its wizard, as ever
        }
    }

    [Fact]
    public void CONTROL_without_people_on_its_side_a_minion_looks_at_its_wizard_and_itself_only()
    {
        foreach (var spell in new[] { Mend, Pane, Bubble })
        {
            Assert.Equal("me", Helped(Step(spell), [0.1, 0.5, 0.2], people: false));
            Assert.Equal("me", Helped(Step(spell), [0.1, 0.5, 0.2], peopleTeam: 1));      // the person is on the other side
        }
        Assert.Equal("me", Helped(Step(Knife), [0.1, 0.5, 0.2]));                         // no heal and no shield: its wizard, person or not
    }

    [Fact]
    public void The_dice_stay_as_they_were_for_a_step_on_either_of_the_two()
    {
        // Summon's accuracy, one of the two (shield on its wizard only), the shield's accuracy.
        var either = Step(Pane) with { Aim = MinionAim.Either };
        Assert.Equal("Pal", Helped(either, [0.1, 0.5, 0.2], people: false, rolls: [0, 0.9, 0]));
        Assert.Equal("ann", Helped(either, [0.1, 0.5, 0.2], rolls: [0, 0.9, 0]));
        Assert.Equal("ann", Helped(either, [0.1, 0.5, 0.2], rolls: [0, 0.1, 0]));
        Assert.Equal("Pal", Helped(either, [0.0, 0.0, 0.0], rolls: [0, 0.9, 0]));
    }

    [Fact]
    public void A_hurt_wizard_goes_before_a_hurt_minion_and_a_lent_minion_plays_as_before()
    {
        DuelAction Poke(Combatant pal) => Cast(Bonk(200), pal);                            // Pal has 282: 82 left
        Assert.Equal("bob", Helped(Step(Mend), [0.0, 0.0, 0.1], rolls: [0, 0, 0], poke: Poke));
        Assert.Equal("Pal", Helped(Step(Mend), [0.0, 0.0, 0.1], people: false, rolls: [0, 0, 0], poke: Poke));
        Assert.Equal("Pal", Helped(Step(Pane), [0.0, 0.0, 0.0], rolls: [0, 0, 0], poke: Poke));      // no wizard is hurt: the minion

        var borrow = new Spell("borrow", "borrow", "fire", 0, 1.0, TargetMode.EnemyMinion, [new BorrowEffect(2)]);
        Assert.Equal("foe", Helped(Step(Pane), [0.1, 0.5, 0.2], rolls: [0, 0, 0], poke: pal => Cast(borrow, pal)));
    }

    // ---- against the computer a minion chooses with everybody else (user, 2026-12-22: "They should pick each round like anyone else does (similar to a computer)") ----

    private static readonly Spell Thunk = new("thunk", "thunk", "myth", 0, 1.0, TargetMode.SingleEnemy, [new DamageEffect(50)]);

    /// <summary>What the minion of the first wizard did, turn by turn: "name -120", "name +100" or why it passed.</summary>
    private static string[] Did(List<DuelEvent> events)
    {
        var pal = events.OfType<DuelEvent.MinionCame>().First().Minion;
        return events.Select(e => e switch
        {
            DuelEvent.SpellCast c when c.Result.Caster == pal => c.Result.Targets.Count == 0 ? c.Result.Outcome.ToString() : c.Result.Spell.Id + " on " + c.Result.Targets.Single().Target.Name,
            DuelEvent.Passed p when p.Combatant == pal => p.Reason.ToString(),
            DuelEvent.MinionLeft l when l.Minion == pal => "leaves: " + l.Reason,
            _ => "",
        }).Where(t => t.Length > 0).ToArray();
    }

    [Fact]
    public void In_PvE_it_chooses_before_anybody_casts()
    {
        // Ann is hurt most when the round begins. Me heals her before the minion's turn: it chose her already, as a computer wizard would have.
        var (me, ann, foe) = (Wizard("me"), Wizard("ann"), Wizard("foe"));
        Put(me, new LoseHealthEffect(0.1));
        Put(ann, new LoseHealthEffect(0.5));
        var cure = new Spell("cure", "cure", "life", 0, 1.0, TargetMode.SelfOrAlly, [new HealEffect(5000)]);
        var who = new Dictionary<Combatant, IDuelController> { [me] = new W3Kit.Old(Cast(Summon(Kind(Step(Mend)))), Cast(cure, ann)), [ann] = new W3Kit.Old(), [foe] = new W3Kit.Old() };
        var events = W3Kit.Go(new DuelState([me, ann], [foe]) { PeopleTeams = [0] }, who, 2, DuelFormat.PvE, 0, Rolls(3));
        Assert.Equal(["mend on ann"], Did(events));
    }

    [Fact]
    public void In_PvE_a_target_that_fell_before_its_turn_costs_it_the_turn_and_nothing_else()
    {
        // Across from it (the second place) stands bob. Me defeats him first: no other enemy is hit in his place (Q26, as for a wizard), the pips stay and the spell comes next round.
        var (me, foe, bob) = (Wizard("me"), Wizard("foe"), Wizard("bob", health: 100));
        var events = Go([me], [foe, bob], new W3Kit.Old(Cast(Summon(Kind(Step(Bonk(45, 2))))), Cast(Bonk(500), bob)), 3, Rolls(3), format: DuelFormat.PvE);
        Assert.Equal(["TargetUnavailable", "bonk on foe"], Did(events));
        Assert.Equal(4955, foe.Health);
        Assert.Equal(1, me.Minion?.Pips.Count ?? -1);          // 1 as it comes, 1 for each of its two rounds, 2 paid
    }

    [Fact]
    public void In_PvE_its_dice_are_the_first_of_the_round()
    {
        // Round 1: the summoning. Round 2: which spell (0.9 = the second), then my cast (0, it hits), then its cast.
        var (me, foe) = (Wizard("me"), Wizard("foe"));
        var two = Step(Bonk(45), Thunk);
        var events = Go([me], [foe], new W3Kit.Old(Cast(Summon(Kind(two))), Cast(Bonk(500, accuracy: 0.5), foe)), 2, [0, 0.9, 0, 0], format: DuelFormat.PvE);
        Assert.Equal(["thunk on foe"], Did(events));
        Assert.Equal(5000 - 500 - 50, foe.Health);
    }

    [Fact]
    public void In_PvE_one_that_is_borrowed_or_starts_again_chooses_anew_on_its_turn()
    {
        // The other side goes first. Borrowed in round 2 before its turn: it hits its own wizard at once, as before.
        var borrow = new Spell("borrow", "borrow", "fire", 0, 1.0, TargetMode.EnemyMinion, [new BorrowEffect(2)]);
        var bonk = Step(Bonk());
        var (me, foe) = (Wizard("me"), Wizard("foe"));
        var events = Go([me], [foe], new W3Kit.Old(Cast(Summon(Kind(bonk, bonk, bonk, bonk)))), 4, Rolls(5),
            new W3Kit.Play((_, _) => DuelAction.Pass, (_, _) => Cast(borrow, me.Minion)), DuelFormat.PvE, start: 1);
        Assert.Equal(["bonk on me", "bonk on me", "bonk on foe"], Did(events));

        // Its list begins again: round 3 brings the first spell and not the second one it had chosen.
        var again = new Spell("again2", "again2", "myth", 0, 1.0, TargetMode.OwnMinion, [new RestartMinionEffect()]);
        (me, foe) = (Wizard("me"), Wizard("foe"));
        events = Go([me], [foe], new W3Kit.Old(Cast(Summon(Kind(bonk, Step(Thunk)))), DuelAction.Pass, Cast(again)), 3, Rolls(4), format: DuelFormat.PvE);
        Assert.Equal(["bonk on foe", "bonk on foe"], Did(events));
    }

    [Fact]
    public void In_PvE_it_rests_and_leaves_in_the_same_rounds_and_a_stun_takes_no_rest_away()
    {
        var (me, foe) = (Wizard("me"), Wizard("foe"));
        var events = Go([me], [foe], new W3Kit.Old(Cast(Summon(Kind(Step(Bonk()), Rest)))), 4, Rolls(2), format: DuelFormat.PvE);
        Assert.Equal(["bonk on foe", "ChoseTo", "leaves: Done"], Did(events));

        (me, foe) = (Wizard("me"), Wizard("foe"));
        events = Go([me], [foe], new W3Kit.Old(Cast(Summon(Kind(Rest, Step(Bonk()))))), 4, Rolls(3),
            new W3Kit.Play((_, _) => DuelAction.Pass, (_, _) => Cast(W3Kit.Daze, me.Minion)), DuelFormat.PvE, start: 1);
        Assert.Equal(["Stunned", "ChoseTo", "bonk on foe"], Did(events));
    }

    [Fact]
    public void In_PvE_everybody_can_see_what_it_has_chosen_until_its_turn_is_over()
    {
        // The screens show it on the plate of the own side (user, 2026-12-23). Asked when my cast lands, before its own turn, and again when its turn is over.
        var (me, foe) = (Wizard("me"), Wizard("foe"));
        var seen = new List<string>();
        void Look(DuelEvent e)
        {
            if (me.Minion?.AsMinion is not { } pal || e is not (DuelEvent.SpellCast or DuelEvent.Passed)) return;
            seen.Add(pal.Chosen is { } c ? $"{c.Spell.Id} on {c.Target?.Name}" : "nothing");
        }
        Go([me], [foe], new W3Kit.Old(Cast(Summon(Kind(Step(Bonk()), Step(Bonk()))))), 3, Rolls(3),
            new W3Kit.Play((_, _) => DuelAction.Pass, (_, _) => DuelAction.Pass, (_, _) => Cast(W3Kit.Daze, me.Minion)), DuelFormat.PvE, start: 1, watch: Look);
        // Round 1 it comes. Round 2: the foe passes, I pass, it casts. Round 3: the foe stuns it, I pass, and its lost turn (the last line) has taken the choice away.
        Assert.Equal(["bonk on foe", "bonk on foe", "nothing", "bonk on foe", "bonk on foe", "nothing"], seen);
        Assert.Null(me.Minion!.AsMinion!.Chosen);
    }
}
