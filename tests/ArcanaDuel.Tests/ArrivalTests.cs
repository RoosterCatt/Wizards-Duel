using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>Somebody comes into a running duel (career mode, user 2026-12-23): <see cref="DuelEngine.Arrivals"/>. They start as everybody does in round 1, and act in the round they come.</summary>
public class ArrivalTests
{
    private static Spell Bonk(int damage) => new("bonk", "bonk", "fire", 0, 1.0, TargetMode.SingleEnemy, [new DamageEffect(damage)]);
    /// <summary>With a chance of one half every pip takes exactly one roll: below it is a power pip.</summary>
    private static Combatant Wizard(string name, double power = 0.5, string school = "fire") => new(name, school, 5000, powerPipChance: power) { Level = 50 };

    private static (List<DuelEvent> Events, ScriptedRandom Dice, DuelState Duel) Run(Combatant[] a, Combatant[] b, Dictionary<Combatant, IDuelController> plays, int rounds, double[] rolls,
        Func<int, IReadOnlyList<DuelEngine.Arrival>>? arrivals, DuelFormat format = DuelFormat.PvE)
    {
        var (dice, duel, events) = (new ScriptedRandom(rolls), new DuelState(a, b), new List<DuelEvent>());
        foreach (var c in a.Concat(b)) plays.TryAdd(c, new W3Kit.Old());
        new DuelEngine(dice) { Arrivals = arrivals }.Run(duel, plays, rounds, format, 0, events.Add);
        return (events, dice, duel);
    }

    [Fact]
    public void Who_comes_in_round_3_gets_a_first_pip_and_acts_with_everybody()
    {
        var (me, foe, friend, more) = (Wizard("me"), Wizard("foe"), Wizard("friend"), Wizard("more"));
        var plays = new Dictionary<Combatant, IDuelController> { [friend] = new W3Kit.Old(DuelAction.Cast(Bonk(100), foe)), [more] = new W3Kit.Old(DuelAction.Cast(Bonk(70), friend)) };
        // Rounds 1 and 2: a pip each for me and foe. Round 3: me, friend (0.1 = power), foe, more, then the two casts.
        var (events, dice, duel) = Run([me], [foe], plays, 3, [.9, .9, .9, .9, .9, .1, .9, .9, 0, 0],
            round => round == 3 ? [new(friend, 0, 1), new(more, 1, 1)] : []);

        Assert.Equal(0, dice.Remaining);
        Assert.Equal([me, friend, foe, more], duel.TurnOrder);
        Assert.Equal((3, 0), (me.Pips.PlainPips, me.Pips.PowerPips));
        Assert.Equal((0, 1), (friend.Pips.PlainPips, friend.Pips.PowerPips));
        Assert.Equal((5000 - 70, 5000 - 100), (friend.Health, foe.Health));
        var came = events.OfType<DuelEvent.Arrived>().ToArray();
        Assert.Equal([friend, more], came.Select(c => c.Who));
        Assert.Equal([me, friend, foe], came[0].TurnOrder);
        Assert.True(events.IndexOf(came[1]) < events.FindIndex(e => e is DuelEvent.RoundStarted { Round: 3 }));
        Assert.True(events.IndexOf(came[0]) > events.FindIndex(e => e is DuelEvent.RoundStarted { Round: 2 }));
    }

    [Fact]
    public void CONTROL_nobody_comes_and_the_rolls_are_as_ever()
    {
        // The hook alone takes no roll: six pips for two wizards in three rounds, with and without it.
        foreach (var hook in new Func<int, IReadOnlyList<DuelEngine.Arrival>>?[] { null, _ => [] })
        {
            var (events, dice, _) = Run([Wizard("me")], [Wizard("foe")], [], 3, [.9, .1, .9, .1, .9, .1], hook);
            Assert.Equal(0, dice.Remaining);
            Assert.DoesNotContain(events, e => e is DuelEvent.Arrived);
        }
    }

    [Theory, InlineData(false), InlineData(true)]
    public void A_minion_on_that_place_steps_aside_or_leaves(bool full)
    {
        var (me, foe, friend) = (Wizard("me", 0, "myth"), Wizard("foe", 0), Wizard("friend", 0));
        var kind = new MinionKind("pal", "Pal", "myth", 2, [[new([]), new([]), new([]), new([])]]);
        var summon = new Spell("summon", "summon", "myth", 0, 1.0, TargetMode.Self, [new SummonEffect([kind])]);
        Combatant[] side = full ? [me, Wizard("a", 0), Wizard("b", 0)] : [me];
        int place = side.Length;
        var (events, dice, duel) = Run(side, [foe], new() { [me] = new W3Kit.Old(DuelAction.Cast(summon)), [friend] = new W3Kit.Old() }, 2, [0], round => round == 2 ? [new(friend, 0, place)] : []);

        Assert.Equal(0, dice.Remaining);
        var pal = Assert.Single(events.OfType<DuelEvent.MinionCame>()).Minion;
        Assert.Equal(place, friend.Place);
        if (full)
        {
            Assert.Equal(MinionExit.Replaced, Assert.Single(events.OfType<DuelEvent.MinionLeft>()).Reason);
            Assert.Null(me.Minion);
            Assert.DoesNotContain(pal, duel.TeamA);
        }
        else
        {
            Assert.Empty(events.OfType<DuelEvent.MinionLeft>());
            Assert.Equal((2, pal), (pal.Place, me.Minion));
            Assert.Equal([me, friend, pal, foe], duel.TurnOrder);
        }
    }

    [Fact]
    public void A_wizard_never_comes_on_the_place_of_another()
    {
        var (me, foe) = (Wizard("me", 0), Wizard("foe", 0));
        Assert.Throws<InvalidOperationException>(() => Run([me], [foe], [], 2, [], round => round == 2 ? [new(Wizard("x", 0), 0, 0)] : []));
    }
}
