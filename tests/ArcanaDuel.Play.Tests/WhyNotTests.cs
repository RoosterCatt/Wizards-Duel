using ArcanaDuel.Core;
using static ArcanaDuel.Play.Tests.Kit;

namespace ArcanaDuel.Play.Tests;

public class WhyNotTests
{
    private static readonly Spell Hit = Attack("a", "Hit", "fire", 2, 10, 20);
    private static readonly Spell Heal = Make("h", "Heal", "life", 1, 0.9, TargetMode.SelfOrAlly, new HealEffect(100));
    private static readonly Seat Me = new(0, 0), Foe = new(1, 0);

    private static CardView[] Hand(int count) =>
        Enumerable.Range(1, count).Select(i => Card(i, Hit)).ToArray();

    [Fact]
    public void A_card_that_can_be_cast_has_no_reason()
    {
        var view = OneVsOne(hand: new[] { Card(1, Hit) });
        Assert.Null(WhyNot.Cast(view, 1));
    }

    [Fact]
    public void Not_your_turn_blocks_everything_but_flee()
    {
        var view = OneVsOne(hand: new[] { Card(1, Hit) }, acting: Foe);
        Assert.Equal("Not your turn", WhyNot.Cast(view, 1));
        Assert.Equal("Not your turn", WhyNot.Discard(view, 1));
        Assert.Equal("Not your turn", WhyNot.DrawTreasure(view));
        Assert.Equal("Not your turn", WhyNot.Pass(view));
        Assert.Null(WhyNot.Flee(view));   // fleeing works at any moment
    }

    [Fact]
    public void The_session_flag_wins_over_the_acting_seat_when_given()
    {
        var mine = OneVsOne(hand: new[] { Card(1, Hit) }, acting: Me);
        Assert.Equal("Not your turn", WhyNot.Pass(mine, isChoosing: false));   // control: acting says yes, flag says no
        var theirs = OneVsOne(hand: new[] { Card(1, Hit) }, acting: Foe);
        Assert.Null(WhyNot.Pass(theirs, isChoosing: true));
        Assert.Null(WhyNot.Pass(mine));
    }

    [Fact]
    public void Not_enough_pips_comes_from_the_card_view()
    {
        var view = OneVsOne(hand: new[] { Card(1, Hit, canPay: false), Card(2, Hit, canPay: true) });
        Assert.Equal("Not enough pips", WhyNot.Cast(view, 1));
        Assert.Null(WhyNot.Cast(view, 2));   // control: the affordable twin is fine
        Assert.Null(WhyNot.Discard(view, 1)); // an unaffordable card can still be discarded
    }

    [Fact]
    public void A_card_that_is_not_in_the_hand()
    {
        var view = OneVsOne(hand: new[] { Card(1, Hit) });
        Assert.Equal("That card is not in your hand", WhyNot.Cast(view, 99));
        Assert.Equal("That card is not in your hand", WhyNot.Discard(view, 99));
    }

    [Fact]
    public void No_one_to_aim_at()
    {
        var view = View(new[] { Wiz(0, 0, "You", player: true), Wiz(1, 0, "Rival", down: true) },
            hand: new[] { Card(1, Hit), Card(2, Heal) }, acting: Me);
        Assert.Equal("No one to aim at", WhyNot.Cast(view, 1));
        Assert.Null(WhyNot.Cast(view, 2));   // a heal can always go on yourself
    }

    [Fact]
    public void A_defeated_player_cannot_act()
    {
        var view = View(new[] { Wiz(0, 0, "You", down: true, player: true), Wiz(0, 1, "Friend"), Wiz(1, 0, "Rival") },
            hand: new[] { Card(1, Hit) }, acting: Me);
        Assert.Equal("You are down", WhyNot.Cast(view, 1));
        Assert.Equal("You are down", WhyNot.Pass(view));
    }

    [Fact]
    public void Treasure_draw_needs_an_empty_slot_and_a_treasure_card_left()
    {
        Assert.Null(WhyNot.DrawTreasure(OneVsOne(hand: Hand(6), sideCount: 3)));
        Assert.Equal("No empty slot", WhyNot.DrawTreasure(OneVsOne(hand: Hand(7), sideCount: 3)));
        Assert.Equal("No treasure cards left", WhyNot.DrawTreasure(OneVsOne(hand: Hand(3), sideCount: 0)));
        // Both at once: a full hand is the first thing the player sees, as in Core's check order.
        Assert.Equal("No empty slot", WhyNot.DrawTreasure(OneVsOne(hand: Hand(7), sideCount: 0)));
    }

    [Fact]
    public void A_treasure_card_cannot_be_discarded_the_turn_it_was_drawn()
    {
        var view = OneVsOne(hand: new[] { Card(1, Hit), Card(2, Hit, treasure: true) });
        Assert.Equal("Not on the turn it was drawn", WhyNot.Discard(view, 2, new[] { 2 }));
        Assert.Null(WhyNot.Discard(view, 2, new[] { 5 }));   // control: drawn earlier
        Assert.Null(WhyNot.Discard(view, 1, new[] { 1 }));   // an ordinary card has no such rule
    }

    [Fact]
    public void Pass_has_no_reason_on_your_turn()
    {
        Assert.Null(WhyNot.Pass(OneVsOne()));
    }
}
