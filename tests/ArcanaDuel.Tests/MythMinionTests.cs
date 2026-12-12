using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>0.8.4.1 items 8 and 8a (questions BB and BC): a Myth wizard has up to three minions on the free places of its side, by the
/// school of the wizard, whatever school the card is; and the Sandbox rule <see cref="DuelState.PetPlaces"/> gives every wizard one more
/// place just behind it. The minions here only rest, so the only rolls are the casts of the wizards (one each, accuracy 1.0 included).</summary>
public class MythMinionTests
{
    private static readonly MinionStep Rest = new([]);
    private static MinionKind Kind(string id = "pal") => new(id, id, "myth", 2, [[Rest, Rest, Rest, Rest, Rest, Rest, Rest, Rest]]);

    /// <summary>A card that brings a minion, of a school that is not Myth: the number goes by the wizard, not the card.</summary>
    private static Spell Summon(MinionKind? kind = null, bool upgrades = false, params MinionKind[] more) =>
        new("summon", "summon", "fire", 0, 1.0, TargetMode.Self, [new SummonEffect([kind ?? Kind(), .. more]) { Upgrades = upgrades }]);

    private static readonly Spell Sacrifice = new("give", "give", "myth", 0, 1.0, TargetMode.OwnMinion, [new SacrificeEffect()]);

    private static Combatant Wizard(string name, string school = "fire") => new(name, school, 5000) { Level = 50 };
    private static Combatant[] Side(string n, int size, string school = "fire") => Enumerable.Range(0, size).Select(i => Wizard(n + i, school)).ToArray();

    private static List<DuelEvent> Go(DuelState state, IDuelController mine, int rounds, int rolls, IDuelController? theirs = null)
    {
        var who = state.TeamA.Concat(state.TeamB).ToDictionary(c => c, _ => (IDuelController)new W3Kit.Old());
        who[state.TeamA[0]] = mine;
        if (theirs is not null) who[state.TeamB[0]] = theirs;
        return W3Kit.Go(state, who, rounds, DuelFormat.PvPAlternating, 0, new double[rolls]);
    }

    private static DuelAction Cast(Spell s, Combatant? at = null) => DuelAction.Cast(s, at);

    [Fact]
    public void A_Myth_wizard_brings_three_on_the_free_places_and_the_fourth_sends_the_oldest_away()
    {
        var (me, foe) = (Wizard("me", "myth"), Wizard("foe"));
        var summon = Cast(Summon());
        var events = Go(new DuelState([me], [foe]), new W3Kit.Old(summon, summon, summon, summon), 4, 4);

        var came = events.OfType<DuelEvent.MinionCame>().Select(c => c.Minion).ToArray();
        Assert.Equal([1, 2, 3, 1], came.Select(m => m.Place));
        var left = Assert.Single(events.OfType<DuelEvent.MinionLeft>());
        Assert.Equal((came[0], MinionExit.Replaced), (left.Minion, left.Reason));
        Assert.Equal([came[1], came[2], came[3]], me.Minions);
        Assert.Same(came[3], me.Minion);
    }

    [Fact]
    public void Any_other_wizard_still_has_one_whatever_school_the_card_is()
    {
        var (me, foe) = (Wizard("me", "storm"), Wizard("foe"));
        var mythCard = new Spell("summon", "summon", "myth", 0, 1.0, TargetMode.Self, [new SummonEffect([Kind()])]);
        var events = Go(new DuelState([me], [foe]), new W3Kit.Old(Cast(mythCard), Cast(mythCard)), 2, 2);
        Assert.Equal([1, 1], events.OfType<DuelEvent.MinionCame>().Select(c => c.Minion.Place));
        Assert.Single(me.Minions);
    }

    [Fact]
    public void Only_where_there_is_a_free_place_two_in_two_against_two_none_in_four_against_four()
    {
        var two = Side("a", 2, "myth");
        var summon = Cast(Summon());
        var events = Go(new DuelState(two, Side("b", 2)), new W3Kit.Old(summon, summon, summon), 3, 3);
        Assert.Equal([2, 3, 2], events.OfType<DuelEvent.MinionCame>().Select(c => c.Minion.Place));
        Assert.Equal(2, two[0].Minions.Count);

        var four = Side("c", 4, "myth");
        var full = Go(new DuelState(four, Side("d", 4)), new W3Kit.Old(summon), 1, 0);
        Assert.Equal([PassReason.NoPlace], W3Kit.Passes(full, four[0]));
    }

    [Fact]
    public void It_goes_by_the_school_the_wizard_is_not_its_shape()
    {
        // OwnSchoolId: a Myth wizard is counted as Myth; the state answers before and without a shape.
        var (me, foe) = (Wizard("me", "myth"), Wizard("foe"));
        Assert.Equal(DuelState.MythMinions, DuelState.MostMinions(me));
        Assert.Equal(1, DuelState.MostMinions(foe));
    }

    [Fact]
    public void A_character_of_the_card_file_has_one_minion_a_myth_one_too_and_a_wizard_keeps_three()
    {
        // GN: IsCharacter (a roguelike enemy, a boss, a creature) caps at one; a plain wizard or a player is as before.
        Combatant Of(string school, bool character) => new("x", school, 5000) { Level = 50, IsCharacter = character };
        Assert.Equal((DuelState.MythMinions, 1), (DuelState.MostMinions(Of("myth", false)), DuelState.MostMinions(Of("myth", true))));
        Assert.Equal((1, 1), (DuelState.MostMinions(Of("storm", false)), DuelState.MostMinions(Of("storm", true))));     // control: no other school ever had more
        Assert.False(Wizard("w", "myth").IsCharacter);                                                                   // and it is off unless a build sets it
    }

    [Fact]
    public void A_myth_character_that_summons_four_times_keeps_one_and_the_fourth_replaces_nothing_beside_it()
    {
        // The same four casts as the Myth wizard above, now by a Myth character: every minion comes on the first free place and sends the one there away.
        var (me, foe) = (new Combatant("me", "myth", 5000) { Level = 50, IsCharacter = true }, Wizard("foe"));
        var summon = Cast(Summon());
        var events = Go(new DuelState([me], [foe]), new W3Kit.Old(summon, summon, summon, summon), 4, 4);

        var came = events.OfType<DuelEvent.MinionCame>().Select(c => c.Minion).ToArray();
        Assert.Equal([1, 1, 1, 1], came.Select(m => m.Place));
        Assert.Equal([MinionExit.Replaced, MinionExit.Replaced, MinionExit.Replaced], events.OfType<DuelEvent.MinionLeft>().Select(l => l.Reason));
        Assert.Equal([came[3]], me.Minions);
    }

    [Fact]
    public void A_card_on_the_own_minion_finds_the_one_picked_else_the_newest()
    {
        var (me, foe) = (Wizard("me", "myth"), Wizard("foe"));
        var state = new DuelState([me], [foe]);
        var summon = Cast(Summon());
        Combatant? first = null;
        var how = new W3Kit.Play((_, _) => summon, (_, _) => summon, (_, _) => summon, (w, _) => Cast(Sacrifice, first = w.Minions[0]), (_, _) => Cast(Sacrifice));
        var events = W3Kit.Go(state, new Dictionary<Combatant, IDuelController> { [me] = how, [foe] = new W3Kit.Old() }, 5, DuelFormat.PvPAlternating, 0, new double[5]);

        var came = events.OfType<DuelEvent.MinionCame>().Select(c => c.Minion).ToArray();
        var gone = events.OfType<DuelEvent.MinionLeft>().Select(l => (l.Minion, l.Reason)).ToArray();
        Assert.Equal([(came[0], MinionExit.Sacrificed), (came[2], MinionExit.Sacrificed)], gone);       // the one picked, then the newest
        Assert.Same(first, came[0]);
        Assert.Equal([came[1]], me.Minions);
    }

    [Fact]
    public void A_stronger_one_comes_instead_of_the_one_there_not_beside_it()
    {
        var (me, foe) = (Wizard("me", "myth"), Wizard("foe"));
        var story = Cast(Summon(Kind("story"), upgrades: true, Kind("director")));
        var events = Go(new DuelState([me], [foe]), new W3Kit.Old(story, story), 2, 2);
        Assert.Equal(["story", "director"], events.OfType<DuelEvent.MinionCame>().Select(c => c.Minion.AsMinion!.Kind.Id));
        Assert.Equal(MinionExit.Replaced, Assert.Single(events.OfType<DuelEvent.MinionLeft>()).Reason);
        Assert.Equal(["director"], me.Minions.Select(m => m.AsMinion!.Kind.Id));
    }

    [Fact]
    public void A_Myth_computer_brings_more_while_there_is_room_and_never_sends_its_own_away()
    {
        var (me, foe) = (Wizard("me", "myth"), Wizard("foe"));
        var state = new DuelState([me], [foe]);
        Assert.False(state.WouldReplace(me));
        var events = Go(state, new W3Kit.Old(Cast(Summon()), Cast(Summon()), Cast(Summon())), 3, 3);
        Assert.Equal(3, me.Minions.Count);
        Assert.True(state.WouldReplace(me));
        Assert.Empty(events.OfType<DuelEvent.MinionLeft>());
    }

    // ---- 8a: pet places (Sandbox) ----

    [Fact]
    public void With_pet_places_four_against_four_each_wizard_brings_one_just_behind_it_and_it_casts_right_after_it()
    {
        var (a, b) = (Side("a", 4), Side("b", 4));
        var state = new DuelState(a, b) { PetPlaces = true };
        var events = Go(state, new W3Kit.Old(Cast(Summon()), Cast(Summon())), 2, 2);

        var came = events.OfType<DuelEvent.MinionCame>().ToArray();
        Assert.Equal([DuelState.PetPlace(0), DuelState.PetPlace(0)], came.Select(c => c.Minion.Place));
        Assert.Equal(-1, DuelState.PetPlace(0));
        Assert.Equal(MinionExit.Replaced, Assert.Single(events.OfType<DuelEvent.MinionLeft>()).Reason);   // one for each wizard who is not Myth
        Assert.Equal([a[0], came[1].Minion, b[0], a[1], b[1], a[2], b[2], a[3], b[3]], came[1].TurnOrder);
        Assert.Equal(4, a.Count(c => state.TeamA.Contains(c)));
        Assert.Equal(5, state.TeamA.Count);
        Assert.Same(came[1].Minion, state.TeamA[1]);       // right behind its wizard
    }

    [Fact]
    public void Without_pet_places_a_full_side_still_has_no_place()
    {
        var (a, b) = (Side("a", 4), Side("b", 4));
        var events = Go(new DuelState(a, b), new W3Kit.Old(Cast(Summon())), 1, 0);
        Assert.Equal([PassReason.NoPlace], W3Kit.Passes(events, a[0]));
    }

    [Fact]
    public void With_pet_places_a_wizard_who_is_not_Myth_uses_only_its_pet_place_even_with_free_places()
    {
        var (me, foe) = (Wizard("me"), Wizard("foe"));
        var state = new DuelState([me], [foe]) { PetPlaces = true };
        var events = Go(state, new W3Kit.Old(Cast(Summon()), Cast(Summon())), 2, 2);
        Assert.Equal([-1, -1], events.OfType<DuelEvent.MinionCame>().Select(c => c.Minion.Place));
        Assert.Single(me.Minions);
    }

    [Fact]
    public void With_pet_places_a_Myth_wizard_has_its_pet_and_its_three_on_the_free_places()
    {
        var (me, foe) = (Wizard("me", "myth"), Wizard("foe"));
        var summon = Cast(Summon());
        var events = Go(new DuelState([me], [foe]) { PetPlaces = true }, new W3Kit.Old(summon, summon, summon, summon, summon), 5, 5);
        Assert.Equal([-1, 1, 2, 3, -1], events.OfType<DuelEvent.MinionCame>().Select(c => c.Minion.Place));
        Assert.Equal(4, me.Minions.Count);
    }

    [Fact]
    public void A_pet_of_a_split_side_belongs_to_the_team_of_its_wizard()
    {
        var (four, eight) = (Side("a", 4), Side("b", 8));
        var state = new DuelState(four, eight) { PetPlaces = true, SplitTeam = 1 };
        var summon = Cast(Summon());
        var who = state.TeamA.Concat(state.TeamB).ToDictionary(c => c, _ => (IDuelController)new W3Kit.Old());
        who[eight[5]] = new W3Kit.Old(summon);
        W3Kit.Go(state, who, 2, DuelFormat.PvPAlternating, 0, new double[1]);
        var pet = Assert.Single(eight[5].Minions);
        Assert.Equal((DuelState.PetPlace(5), 1), (pet.Place, state.GroupOf(pet)));
    }
}
