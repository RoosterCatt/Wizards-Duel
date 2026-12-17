using System.Diagnostics;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using static ArcanaDuel.Play.Tests.Kit;

namespace ArcanaDuel.Play.Tests;

/// <summary>Two cards of the hand that become a third: in a deck, in the hand, in the log and at everybody's computer.</summary>
public sealed class FusionPlayTests
{
    private static readonly Seat Me = new(0, 0), Rival = new(1, 0);
    private static readonly Spell Cat = Make("fire.cat", "Cat", "fire", 1, 1.0, TargetMode.SingleEnemy, new DamageEffect(50));
    private static readonly Spell Pond = Make("ice.pond", "Pond", "ice", 0, 1.0, TargetMode.SingleEnemy, new DamageEffect(40));
    private static readonly Spell Wet = Make("ice.wet-cat", "Wet Cat", "ice", 1, 1.0, TargetMode.SingleEnemy, new DamageEffect(300))
        with { Fusion = new Fusion("fire.cat", "ice.pond", "fire") { NameA = "Cat", NameB = "Pond" } };
    private static readonly Spell Dry = Wet with { Fusion = new Fusion("fire.cat", "ice.pond", "ice") { NameA = "Cat", NameB = "Pond" } };

    private static ContentPack Pack { get; } = SampleContent.StarterPack with { Spells = SampleContent.StarterPack.Spells.Concat([Cat, Pond, Wet]).ToArray() };

    private static Deck DeckOf(params (Spell Spell, int Copies)[] cards) => DeckRules.New("mine", "Mine", "fire") with { Cards = cards.Select(c => new DeckCard(c.Spell.Id, c.Copies)).ToArray() };

    private static DuelSession Start(Deck deck) => DuelSession.Start(Pack, new DuelPlan(DuelFormat.PvPAlternating, 1,
        [new SeatPlan("fire", "You") { Deck = deck }], [new SeatPlan("ice", Difficulty: Difficulty.Easy)]), Me, null);

    private static void ToChoice(DuelSession s)
    {
        var clock = Stopwatch.StartNew();
        while (!s.IsChoosing)
        {
            Assert.Null(s.Error);
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), "no turn");
            if (s.TryTake() is { } step) s.Finished(step); else s.WaitForWork(25);
        }
    }

    private static CardView Of(DuelSession s, Spell spell) => s.View.Hand.First(c => c.Spell.Id == spell.Id);

    // ---- in the hand ----

    [Fact]
    public void Two_cards_become_one_and_the_turn_goes_on()
    {
        using var s = Start(DeckOf((Cat, 4), (Pond, 3)));
        ToChoice(s);
        int cat = Of(s, Cat).Id, pond = Of(s, Pond).Id;
        Assert.Equal("These two cards do not go together.", s.Fuse(cat, s.View.Hand.First(c => c.Spell.Id == Cat.Id && c.Id != cat).Id).Reason);
        Assert.Equal("That card is not in your hand.", s.Fuse(cat, 99).Reason);

        Assert.True(s.Fuse(pond, cat).Accepted);
        var step = Assert.IsType<DuelStep.CardsFused>(s.TryTake());
        s.Finished(step);
        var made = Of(s, Wet);
        Assert.Equal((Me, pond, cat, made.Id), (step.Seat, step.AId, step.BId, step.MadeId));
        Assert.Equal("You fuses Pond and Cat into Wet Cat.", Texts(step.Log).Single());
        Assert.Equal(6, s.View.Hand.Count);
        Assert.DoesNotContain(s.View.Hand, c => c.Id == cat || c.Id == pond);
        Assert.True(s.IsChoosing);
        s.Flee();
    }

    [Fact]
    public void The_hand_says_which_cards_go_together_and_which_still_wait_for_the_other_one()
    {
        // Eight cards: the one that is not in the hand is a Pond or a Cat, so one of the kinds may have a partner in the deck only.
        using var s = Start(DeckOf((Cat, 7), (Pond, 1)));
        ToChoice(s);
        var v = s.View;
        foreach (var f in v.Fusions)
        {
            Assert.Equal("ice.wet-cat", f.Into.Id);
            Assert.Equal(v.Hand.FirstOrDefault(c => c.Spell.Id == f.Into.Fusion!.Other(v.Hand.First(h => h.Id == f.CardId).Spell.Id))?.Id, f.PartnerId);
        }
        Assert.Equal(v.Hand.Select(c => c.Id), v.Fusions.Select(f => f.CardId));      // every card has a partner somewhere
        s.Flee();

        using var other = Start(DeckOf((Cat, 6), (Blow, 2)));
        ToChoice(other);
        Assert.Empty(other.View.Fusions);
        other.Flee();
    }

    private static readonly Spell Blow = SampleContent.StarterPack.Spell("fire.spark");

    [Fact]
    public void What_goes_with_a_card_that_is_picked()
    {
        var hand = new[] { Card(1, Cat), Card(2, Pond), Card(3, Pond), Card(4, Pond, treasure: true), Card(5, Pond) with { EnchantName = "Sauce" }, Card(6, Blow), Card(7, Cat) };
        var v = OneVsOne(hand) with { Fusions = [new(1, 2, Wet), new(2, 1, Wet), new(3, 1, Wet), new(7, 2, Wet)] };
        Assert.Equal([2, 3], Fusing.Partners(v, 1));
        Assert.Equal([1, 7], Fusing.Partners(v, 3));
        Assert.Empty(Fusing.Partners(v, 4));
        Assert.Empty(Fusing.Partners(v, 6));
        Assert.Equal("ice.wet-cat", Fusing.Into(v, 1, 3)!.Id);
        Assert.Null(Fusing.Into(v, 1, 7));
        Assert.Null(WhyNot.Fuse(v, 1, 2));
        Assert.Equal(WhyNot.DoNotGoTogether, WhyNot.Fuse(v, 1, 6));
        Assert.Equal(WhyNot.NotInHand, WhyNot.Fuse(v, 1, 9));
        Assert.Equal(WhyNot.NotYourTurn, WhyNot.Fuse(v, 1, 2, isChoosing: false));
    }

    [Fact]
    public void Nobody_learns_what_the_others_make()
    {
        var v = OneVsOne();
        Assert.Equal(new[] { "Rival fuses two cards." }, Texts(LogText.For(new DuelStep.CardsFused(Rival, null, null, null) { Before = v, After = v })));
    }

    [Fact]
    public void Several_people_who_fuse_stay_in_step()
    {
        for (int seed = 1; seed <= 12; seed++)
        {
            SeatPlan One(string name, string school) => new(school, name) { Deck = DeckOf((Cat, 6), (Pond, 4), (Blow, 4)) with { School = school } };
            using var table = new SharedDuelTests.Table(new DuelPlan(DuelFormat.PvPAlternating, seed, [One("Ann", "fire")], [One("Bob", "fire")]), Pack);
            int fused = 0;
            var lines = SharedDuelTests.PlayOut(table, seed, seed % 2 == 0 ? AutoPlayer.Policy.Random : AutoPlayer.Policy.Sensible, step => { if (step is DuelStep.CardsFused) Interlocked.Increment(ref fused); });
            Assert.Equal(lines[Me], lines[Rival]);
            Assert.Contains("Fought", lines[Me][^1]);
            Assert.True(fused >= 2, "nobody fused anything");
            foreach (var round in table.Prints.Keys.Select(k => k.Round).Distinct())
                Assert.Single(table.Prints.Where(p => p.Key.Round == round).Select(p => p.Value).Distinct());
        }
    }

    // ---- a card that PvP bans and that is still good for fusing ----

    [Fact]
    public void A_banned_card_comes_into_a_PvP_duel_only_to_be_fused()
    {
        var pond = Pond with { AllowedInPvP = false };
        var pack = Pack with { Spells = Pack.Spells.Select(s => s.Id == pond.Id ? pond : s).ToArray() };
        var deck = DeckOf((Cat, 4), (Pond, 3));
        using var s = DuelSession.Start(pack, new DuelPlan(DuelFormat.PvPAlternating, 1, [new SeatPlan("fire", "You") { Deck = deck }], [new SeatPlan("ice", Difficulty: Difficulty.Easy)]), Me, null);
        ToChoice(s);
        Assert.Equal(7, s.View.Hand.Count);
        var here = Of(s, Pond);
        Assert.True(here.OnlyForFusing);
        Assert.False(Of(s, Cat).OnlyForFusing);
        Assert.Equal(WhyNot.OnlyForFusing, WhyNot.Cast(s.View, here.Id));
        Assert.Null(WhyNot.Fuse(s.View, here.Id, Of(s, Cat).Id));
        Assert.Null(Enchanting.With(Pack.Spell("sun.pinch-of-salt"), here));
        Assert.Equal("In PvP this card is only for fusing.", s.Cast(here.Id, Rival).Reason);
        Assert.True(s.Fuse(here.Id, Of(s, Cat).Id).Accepted);
        s.Finished(Assert.IsType<DuelStep.CardsFused>(s.TryTake()));
        Assert.True(s.Cast(Of(s, Wet).Id, Rival).Accepted);
        s.Flee();

        Assert.Equal("Only for fusing in PvP: Pond.", DeckRules.LeftOutInPvP(pack, deck, 50));
        Assert.Equal("Not allowed in PvP: Pond. A PvP duel leaves them out.", DeckRules.LeftOutInPvP(pack, DeckOf((Pond, 3)), 50));      // (control) nothing to fuse it with
        Assert.Equal("Not allowed in PvP: Pond. A PvP duel leaves them out. Only for fusing in PvP: Pond.",
            DeckRules.LeftOutInPvP(pack, deck with { SideCards = [new DeckCard(Pond.Id, 1)] }, 50));                                        // a treasure card cannot be fused
        Assert.False(DeckRules.CanBePlayed(pack, deck, DuelFormat.PvPAlternating, 50));                                                     // four cards that can be cast are too few
        Assert.True(DeckRules.CanBePlayed(Pack, deck, DuelFormat.PvPAlternating, 50));
    }

    [Fact]
    public void Every_banned_card_that_becomes_an_allowed_one_can_be_used_for_it()
    {
        // The rule counts for real cards: all of them hit everybody alone and do not any more together.
        var real = SampleContent.StarterPack;
        int found = 0;
        foreach (var made in real.Spells.Where(s => s is { Fusion: not null, AllowedInPvP: true, HurtsAllEnemies: false }))
        {
            var two = new[] { real.Spell(made.Fusion!.A), real.Spell(made.Fusion.B) };
            if (two.All(s => s.AllowedInPvP)) continue;
            found++;
            var deck = DeckRules.New("mine", "Mine", made.Fusion.School) with { Cards = two.Select(s => new DeckCard(s.Id, 1)).ToArray() };
            Assert.Equal(two.Where(s => !s.AllowedInPvP).Select(s => s.Id), DeckRules.OnlyForFusing(real, deck, 200).Select(s => s.Id));
        }
        Assert.True(found >= 14, $"{found}");
    }

    // ---- on the card and among the cards ----

    [Fact]
    public void A_card_says_what_it_is_made_out_of()
    {
        Assert.Equal("Fire wizards make it out of Cat and Pond", CardText.For(Wet).MadeOf);
        Assert.Null(CardText.For(Cat).MadeOf);
        Assert.Equal(CardGroup.Fusion, CardFilter.GroupOf(Wet));
        Assert.Equal(CardGroup.Attack, CardFilter.GroupOf(Cat));
        Assert.Equal(CardGroup.Attack, CardFilter.GroupOf(Wet with { Fusion = Wet.Fusion! with { InDecks = true } }));      // a deck card like any other
        var filter = new CardFilter([Cat, Pond, Wet]);
        string[] Ids(CardQuery q) => filter.Apply(q).Select(s => s.Id).ToArray();
        Assert.Equal(["fire.cat", "ice.wet-cat"], Ids(new CardQuery { Schools = ["fire"] }));      // the fire wizards make it
        Assert.Equal(["ice.pond", "ice.wet-cat"], Ids(new CardQuery { Schools = ["ice"] }));       // and it is an ice card
        Assert.Equal(["ice.wet-cat"], Ids(new CardQuery { Text = "make out pond" }));

        // The cards of the picked school stand before the ones its wizards make in other schools.
        var all = new CardFilter(SampleContent.StarterPack.Spells).Apply(new CardQuery { Schools = ["balance"] }).Select(s => s.SchoolId == "balance").ToArray();
        Assert.True(all[0] && !all[^1]);
        Assert.Equal(all.OrderByDescending(own => own), all);
    }

    // ---- in a deck ----

    [Fact]
    public void A_deck_holds_the_two_cards_and_never_the_one_they_become()
    {
        var deck = DeckOf((Cat, 2), (Pond, 1));
        foreach (bool treasure in new[] { false, true })
        {
            Assert.Equal("It is made in a duel, out of Cat and Pond.", DeckRules.WhyNotAdd(deck, Wet, treasure));
            Assert.Same(deck, DeckRules.Add(deck, Wet, treasure));
        }
        Assert.True(DeckRules.IsFine(Pack, deck));
        var bad = deck with { Cards = deck.Cards.Append(new DeckCard(Wet.Id, 1)).ToArray() };
        Assert.False(DeckRules.IsFine(Pack, bad));
        Assert.Equal(3, DeckRules.Count(DeckRules.Tidy(Pack, bad)!, false));
        Assert.Null(DeckRules.WhyNotAdd(deck, Wet with { Fusion = Wet.Fusion! with { InDecks = true } }, false));
    }

    [Fact]
    public void One_click_puts_both_cards_in_and_takes_both_out()
    {
        Assert.Equal(1, DeckRules.Fusions(DeckOf((Cat, 2), (Pond, 1)), Wet));
        Assert.Equal(0, DeckRules.Fusions(DeckOf((Cat, 2)), Wet));
        Assert.Equal(0, DeckRules.Fusions(DeckOf((Cat, 2), (Pond, 1)), Cat));
        Assert.Equal(0, DeckRules.Fusions(DeckOf((Cat, 2), (Pond, 1)), Dry));                      // nobody of this school makes it

        var deck = DeckRules.AddFusion(Pack, DeckOf(), Wet);
        Assert.Equal([(Cat.Id, 1), (Pond.Id, 1)], deck.Cards.Select(c => (c.SpellId, c.Copies)));
        deck = DeckRules.AddFusion(Pack, deck, Wet);
        Assert.Equal(2, DeckRules.Fusions(deck, Wet));
        Assert.Equal([(Cat.Id, 1), (Pond.Id, 1)], DeckRules.RemoveFusion(deck, Wet).Cards.Select(c => (c.SpellId, c.Copies)));

        // Both or none: four of another school's card is the most, and a deck with one free place has no room for two.
        var most = DeckOf((Cat, 5), (Pond, 4));
        Assert.Equal("Pond: A deck holds 4 of one card of another school.", DeckRules.WhyNotAddFusion(Pack, most, Wet));
        Assert.Same(most, DeckRules.AddFusion(Pack, most, Wet));
        var fillers = SampleContent.StarterPack.Spells.Where(x => x.SchoolId == "fire" && x.MaxCopies is null && x.GoesInDecks).Take(10).Select((x, i) => (x, i < 9 ? 6 : 5)).ToArray();
        var full = DeckOf(fillers);
        Assert.Equal(59, DeckRules.Count(full, false));
        Assert.Equal("The deck is full with 60 cards.", DeckRules.WhyNotAddFusion(Pack, full, Wet));
        Assert.Same(full, DeckRules.AddFusion(Pack, full, Wet));
        Assert.Equal("Only Ice wizards can make it.", DeckRules.WhyNotAddFusion(Pack, DeckOf(), Dry));
    }

    [Fact]
    public void No_wizard_gets_a_finished_fusion_into_its_deck()
    {
        // A school without a wizard of its own in the pack gets a deck that is put together from the first cards there are.
        var pack = Pack with { Characters = [], Spells = Pack.Spells.OrderBy(s => s.GoesInDecks).ToArray() };
        foreach (string school in new[] { "fire", "ice", "storm", "myth", "life", "death", "balance" })
        {
            using var s = DuelSession.Start(pack, new DuelPlan(DuelFormat.PvE, 3, [new SeatPlan(school, "You")], [new SeatPlan(school)]), Me, null);
            ToChoice(s);
            Assert.Equal(7, s.View.Hand.Count);
            Assert.DoesNotContain(s.View.Hand, c => !c.Spell.GoesInDecks);
            s.Flee();
        }
    }
}
