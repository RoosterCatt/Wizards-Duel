using ArcanaDuel.Core;
using static ArcanaDuel.Play.Tests.Kit;

namespace ArcanaDuel.Play.Tests;

public class HandSlotsTests
{
    private static readonly Spell Hit = Attack("a", "Hit", "fire", 1, 10, 20);

    private static CardView[] Cards(params int[] ids) => ids.Select(i => Card(i, Hit)).ToArray();

    private static string Show(IReadOnlyList<CardView?> slots) => string.Join(",", slots.Select(c => c is null ? "_" : c.Id.ToString()));
    private static string Show(IReadOnlyList<int?> slots) => string.Join(",", slots.Select(c => c is null ? "_" : c.ToString()));

    [Fact]
    public void An_opening_hand_fills_from_the_left_in_hand_order()
    {
        var slots = HandSlots.Next(HandSlots.Empty(), Cards(5, 3, 9));
        Assert.Equal(7, slots.Count);
        Assert.Equal("5,3,9,_,_,_,_", Show(slots));
    }

    [Fact]
    public void A_card_does_not_jump_slots_when_a_neighbour_leaves()
    {
        var first = HandSlots.Next(HandSlots.Empty(), Cards(1, 2, 3, 4, 5, 6, 7));
        Assert.Equal("1,2,3,4,5,6,7", Show(first));

        // Card 3 is cast. Cards 4 to 7 stay where they were: the gap stays a gap.
        var second = HandSlots.Next(first, Cards(1, 2, 4, 5, 6, 7));
        Assert.Equal("1,2,_,4,5,6,7", Show(second));
        Assert.Equal(4, second[3]!.Id);
    }

    [Fact]
    public void Control_a_naive_pack_to_the_left_would_fail_this()
    {
        var first = HandSlots.Next(HandSlots.Empty(), Cards(1, 2, 3));
        var second = HandSlots.Next(first, Cards(2, 3));   // card 1 left
        Assert.Equal("_,2,3,_,_,_,_", Show(second));
        Assert.NotEqual("2,3,_,_,_,_,_", Show(second));
    }

    [Fact]
    public void New_cards_fill_the_empty_slots_from_the_left()
    {
        var first = HandSlots.Next(HandSlots.Empty(), Cards(1, 2, 3, 4, 5, 6, 7));
        var gaps = HandSlots.Next(first, Cards(1, 4, 6, 7));            // 2, 3 and 5 left
        Assert.Equal("1,_,_,4,_,6,7", Show(gaps));

        var refill = HandSlots.Next(gaps, Cards(1, 4, 6, 7, 20, 21, 22));   // three new cards arrive, in hand order
        Assert.Equal("1,20,21,4,22,6,7", Show(refill));
    }

    [Fact]
    public void A_treasure_card_takes_the_leftmost_gap()
    {
        var first = HandSlots.Next(HandSlots.Empty(), Cards(1, 2, 3));
        var gap = HandSlots.Next(first, Cards(1, 3));
        var drawn = HandSlots.Next(gap, new[] { Card(1, Hit), Card(3, Hit), Card(30, Hit, treasure: true) });
        Assert.Equal("1,30,3,_,_,_,_", Show(drawn));
        Assert.True(drawn[1]!.IsTreasure);
    }

    [Fact]
    public void A_card_that_stays_gets_its_new_view_in_its_old_slot()
    {
        var first = HandSlots.Next(HandSlots.Empty(), new[] { Card(1, Hit, canPay: true), Card(2, Hit, canPay: true) });
        var second = HandSlots.Next(first, new[] { Card(2, Hit, canPay: false), Card(1, Hit, canPay: false) });   // listed in another order
        Assert.Equal("1,2,_,_,_,_,_", Show(second));
        Assert.False(second[0]!.CanPay);   // the fresh CardView, not the old one
        Assert.False(second[1]!.CanPay);
    }

    [Fact]
    public void An_empty_hand_gives_seven_empty_slots_and_the_input_is_not_changed()
    {
        var first = HandSlots.Next(HandSlots.Empty(), Cards(1, 2));
        var before = Show(first);
        var empty = HandSlots.Next(first, Array.Empty<CardView>());
        Assert.Equal("_,_,_,_,_,_,_", Show(empty));
        Assert.Equal(before, Show(first));
        Assert.Equal("_,_,_,_,_,_,_", Show(HandSlots.Next(null, Array.Empty<CardView>())));
    }

    [Fact]
    public void Same_input_same_output_and_the_id_form_agrees()
    {
        var prev = HandSlots.Next(HandSlots.Empty(), Cards(1, 2, 3, 4));
        var a = HandSlots.Next(prev, Cards(2, 4, 8));
        var b = HandSlots.Next(prev, Cards(2, 4, 8));
        Assert.Equal(Show(a), Show(b));

        IReadOnlyList<int?> ids = new int?[] { 1, 2, 3, 4, null, null, null };
        Assert.Equal(Show(a), Show(HandSlots.Next(ids, new[] { 2, 4, 8 })));
        Assert.Equal("8,2,_,4,_,_,_", Show(a));
    }

    [Fact]
    public void More_than_seven_cards_or_a_repeated_id_is_refused()
    {
        Assert.Throws<ArgumentException>(() => HandSlots.Next(HandSlots.Empty(), Cards(1, 2, 3, 4, 5, 6, 7, 8)));
        Assert.Throws<ArgumentException>(() => HandSlots.Next(HandSlots.Empty(), Cards(1, 1)));
    }

    [Fact]
    public void A_whole_duel_of_hands_never_moves_a_card()
    {
        // Control over a longer run: draw, cast, draw again; every card keeps one slot for as long as it is held.
        var rng = new Random(11);
        var slots = HandSlots.Empty();
        var hand = new List<int>();
        var home = new Dictionary<int, int>();
        int next = 1;
        for (int turn = 0; turn < 300; turn++)
        {
            if (hand.Count > 0 && rng.Next(3) > 0) hand.RemoveAt(rng.Next(hand.Count));
            while (hand.Count < 7 && rng.Next(4) > 0) hand.Add(next++);
            slots = HandSlots.Next(slots, hand.Select(i => Card(i, Hit)).ToArray());

            Assert.Equal(7, slots.Count);
            Assert.Equal(hand.OrderBy(i => i), slots.Where(c => c is not null).Select(c => c!.Id).OrderBy(i => i));
            for (int s = 0; s < 7; s++)
                if (slots[s] is { } c)
                {
                    if (home.TryGetValue(c.Id, out int was)) Assert.Equal(was, s);
                    else home[c.Id] = s;
                }
            foreach (var gone in home.Keys.Where(k => !hand.Contains(k)).ToArray()) home.Remove(gone);
        }
    }
}
