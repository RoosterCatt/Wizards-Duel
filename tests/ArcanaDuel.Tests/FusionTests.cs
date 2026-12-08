using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>Two cards of the hand that become a third one. The sources are in docs/w101-reference/mechanics.md, section 18.</summary>
public class FusionTests
{
    private static Spell At(string id, int pips, int damage, string school = "fire", double accuracy = 1.0) =>
        new(id, id, school, pips, accuracy, TargetMode.SingleEnemy, [new DamageEffect(damage)]);

    private static Spell Made(string id, string a, string b, int pips = 2, int damage = 300, string school = "ice") =>
        At(id, pips, damage, school) with { Fusion = new Fusion(a, b, "fire") };

    private static readonly Spell Cat = At("cat", 1, 100), Wyvern = At("wyvern", 4, 365, "ice"), Cryo = Made("cryo", "cat", "wyvern");

    private static CardPiles Piles(IReadOnlyList<Spell> main, params Spell[] known) => new(main, [], 50, known);
    private static Card Find(CardSelection c, string id) => c.Hand.First(x => x.Spell.Id == id);

    [Fact]
    public void Two_cards_become_the_third_in_either_order_and_it_costs_no_turn()
    {
        foreach (bool turned in new[] { false, true })
        {
            var cards = Piles([Cat, Wyvern, W3Kit.Again], Cryo);
            var me = W3Kit.Wizard(cards, pips: 3);
            var foe = W3Kit.Wizard(null, "foe");
            var events = W3Kit.Run(me, new W3Kit.Play(
                (who, c) =>
                {
                    var (cat, wyvern) = (Find(c, "cat"), Find(c, "wyvern"));
                    Assert.Equal(CardRequestResult.DoesNotFit, c.Fuse(cat, Find(c, "again"), out Card? _));
                    Assert.Equal(CardRequestResult.DoesNotFit, c.Fuse(cat, cat, out Card? _));
                    Assert.Equal(CardRequestResult.Done, turned ? c.Fuse(wyvern, cat, out var made) : c.Fuse(cat, wyvern, out made));
                    Assert.Equal(("cryo", 4, false), (made!.Spell.Id, made.Id, made.IsTreasure));          // a card of its own, with an id of its own
                    Assert.Equal(CardRequestResult.NotInHand, c.Fuse(cat, wyvern, out Card? _));
                    Assert.Equal("again cryo", W3Kit.Ids(c.Hand.OrderBy(x => x.Id)));
                    Assert.Empty(cards.DiscardPile);                                                        // the two are not in the discard pile
                    return DuelAction.Cast(made, foe);
                },
                (who, c) =>
                {
                    Assert.Equal("cryo", W3Kit.Ids(cards.DiscardPile));
                    return DuelAction.Cast(Find(c, "again"));
                },
                (who, c) =>
                {
                    Assert.Equal("cryo", W3Kit.Ids(c.Hand));                                                // back as what it became
                    return DuelAction.Pass;
                }), foe, new W3Kit.Old(), rounds: 3, format: DuelFormat.PvE, rolls: [0.0, 0.0]);
            Assert.Equal(700, foe.Health);
            var told = Assert.Single(events.OfType<DuelEvent.CardsFused>());
            Assert.Equal("cryo", told.Made.Spell.Id);
            Assert.Equal(["cat", "wyvern"], new[] { told.A.Spell.Id, told.B.Spell.Id }.Order());
        }
    }

    [Fact]
    public void Only_a_wizard_who_knows_the_formula_can_do_it()
    {
        var me = W3Kit.Wizard(Piles([Cat, Wyvern]), pips: 3);
        W3Kit.Solo(me, new W3Kit.Play((who, c) =>
        {
            Assert.Equal(CardRequestResult.DoesNotFit, c.Fuse(c.Hand[0], c.Hand[1], out var made));
            Assert.Null(made);
            return DuelAction.Pass;
        }));
        Assert.Equal(2, me.Cards!.Hand.Count);
    }

    [Fact]
    public void Treasure_cards_and_enchanted_cards_cannot_be_used_but_the_new_card_can_be_enchanted()
    {
        var strong = new Spell("strong", "strong", "sun", 0, 1.0, TargetMode.Self, [new EnchantEffect { Damage = 100 }]);
        var cards = new CardPiles([Cat, Wyvern, Wyvern, strong, strong], [Cat], 50, [Cryo]);
        var me = W3Kit.Wizard(cards, pips: 3);
        W3Kit.Solo(me, new W3Kit.Play((who, c) =>
        {
            c.DrawTreasure(out var gold);
            var (first, second) = (c.Hand.First(x => x.Spell.Id == "wyvern"), c.Hand.Last(x => x.Spell.Id == "wyvern"));
            Assert.Equal(CardRequestResult.DoesNotFit, c.Fuse(gold!, first, out Card? _));
            c.Enchant(Find(c, "strong"), first);
            var cat = c.Hand.First(x => x.Spell.Id == "cat" && !x.IsTreasure);
            Assert.Equal(CardRequestResult.DoesNotFit, c.Fuse(cat, first, out Card? _));
            Assert.Equal(CardRequestResult.Done, c.Fuse(cat, second, out var made));
            Assert.Equal(CardRequestResult.Done, c.Enchant(Find(c, "strong"), made!));
            Assert.Equal(400, ((DamageEffect)made!.Spell.Effects[0]).Min);
            return DuelAction.Pass;
        }));
    }

    [Fact]
    public void What_was_made_can_be_fused_again()
    {
        var all = Made("all", "cryo", "cat");
        var me = W3Kit.Wizard(Piles([Cat, Cat, Wyvern], Cryo, all), pips: 3);
        W3Kit.Solo(me, new W3Kit.Play((who, c) =>
        {
            c.Fuse(Find(c, "cat"), Find(c, "wyvern"), out var cryo);
            Assert.Equal(CardRequestResult.Done, c.Fuse(Find(c, "cat"), cryo!, out var made));
            Assert.Equal(("all", 5), (made!.Spell.Id, made.Id));
            Assert.Equal([made], c.Hand);
            return DuelAction.Pass;
        }));
    }

    [Fact]
    public void A_fizzled_one_goes_back_into_the_deck_as_it_is()
    {
        var shaky = Cryo with { Accuracy = 0.5 };
        var me = W3Kit.Wizard(Piles([Cat, Wyvern], shaky), pips: 3);
        var foe = W3Kit.Wizard(null, "foe");
        W3Kit.Run(me, new W3Kit.Play(
            (who, c) => { c.Fuse(c.Hand[0], c.Hand[1], out var made); return DuelAction.Cast(made!, foe); },
            (who, c) => { Assert.Equal("cryo", W3Kit.Ids(c.Hand)); return DuelAction.Pass; }),
            foe, new W3Kit.Old(), rounds: 2, format: DuelFormat.PvE, rolls: [0.9]);
        Assert.Equal(1000, foe.Health);
    }

    [Theory]
    [InlineData(DuelFormat.PvE, 70, true)]
    [InlineData(DuelFormat.PvPAlternating, 50, true)]
    [InlineData(DuelFormat.PvPAlternating, 70, false)]       // the wizard is level 50
    [InlineData(DuelFormat.PvPAlternating, null, false)]     // not in PvP at all
    public void A_card_that_is_not_allowed_in_this_duel_cannot_be_made(DuelFormat format, int? level, bool can)
    {
        var made = Cryo with { PvPLevel = level, AllowedInPvP = level is not null };
        var me = W3Kit.Wizard(Piles([Cat, Wyvern], made), pips: 3);
        W3Kit.Run(me, new W3Kit.Play((who, c) =>
        {
            Assert.Equal(can ? CardRequestResult.Done : CardRequestResult.DoesNotFit, c.Fuse(c.Hand[0], c.Hand[1], out Card? _));
            return DuelAction.Pass;
        }), W3Kit.Wizard(null, "foe"), new W3Kit.Old(), rounds: 1, format: format);
    }

    // --- "just for fusing, if they don't do an AOE as the fuse spell" ------------------------------------------------------------------

    private static readonly Spell Flood = Wyvern with { AllowedInPvP = false };

    private static CardPiles Started(DuelFormat format, Spell[] main, Spell[] known, Spell[]? side = null)
    {
        var cards = new CardPiles(main, side ?? [], 50, known);
        W3Kit.Run(W3Kit.Wizard(cards), new W3Kit.Play(), W3Kit.Wizard(null, "foe"), new W3Kit.Old(), rounds: 1, format: format);
        return cards;
    }

    [Fact]
    public void A_card_that_PvP_bans_stays_in_the_main_deck_when_it_can_still_be_fused()
    {
        string Out(params Spell[] main) => string.Join(" ", Started(DuelFormat.PvPAlternating, main, [Cryo]).OutOfDuel.Select(c => c.Spell.Id));
        Assert.Equal("", Out(Cat, Flood));
        Assert.Equal("wyvern", Out(Flood));                                                                   // (controls) nothing to fuse it with
        Assert.Equal("wyvern", Out(Cat with { PvPLevel = 60 }, Flood).Replace("cat ", ""));                   // the other one is too high
        Assert.Equal("wyvern", string.Join(" ", Started(DuelFormat.PvPAlternating, [Cat, Flood], []).OutOfDuel.Select(c => c.Spell.Id)));      // nobody knows how
        Assert.Equal("", Out(Cat with { AllowedInPvP = false }, Flood));                                      // both banned: they still go together
        Assert.Equal("wyvern", Out(Cat, Flood with { PvPLevel = 60 }));
    }

    [Fact]
    public void Not_when_what_they_become_is_banned_or_hits_everybody_and_not_as_a_treasure_card()
    {
        string Out(Spell made) => string.Join(" ", Started(DuelFormat.PvPAlternating, [Cat, Flood], [made]).OutOfDuel.Select(c => c.Spell.Id));
        Assert.Equal("", Out(Cryo));
        Assert.Equal("wyvern", Out(Cryo with { AllowedInPvP = false }));
        Assert.Equal("wyvern", Out(Cryo with { Mode = TargetMode.AllEnemies }));
        Assert.Equal("wyvern", Out(Cryo with { Also = [new SpellPart(TargetMode.AllEnemies, [DotEffect.Over(90, 3)])] }));
        Assert.Equal("", Out(Cryo with { Also = [new SpellPart(TargetMode.AllEnemies, [new WeaknessEffect(0.2)])] }));      // it only weakens them
        Assert.Equal("wyvern", Out(Cryo with { PvPLevel = 60 }));
        Assert.Single(Started(DuelFormat.PvPAlternating, [Cat, Flood], [Cryo], [Flood]).OutOfDuel);
        Assert.Empty(Started(DuelFormat.PvE, [Cat, Flood], [Cryo], [Flood]).OutOfDuel);
    }

    [Fact]
    public void Such_a_card_cannot_be_cast_or_enchanted_only_fused_and_the_new_card_can_be_cast()
    {
        var strong = new Spell("strong", "strong", "sun", 0, 1.0, TargetMode.Self, [new EnchantEffect { Damage = 100 }]);
        var cards = new CardPiles([Cat, Flood, strong], [], 50, [Cryo]);
        var me = W3Kit.Wizard(cards, pips: 6);
        var foe = W3Kit.Wizard(null, "foe");
        var events = W3Kit.Run(me, new W3Kit.Play(
            (who, c) =>
            {
                var flood = Find(c, "wyvern");
                Assert.True(flood.OnlyForFusing && !flood.IsCastable && Find(c, "cat").IsCastable);
                Assert.Equal(CardRequestResult.DoesNotFit, c.Enchant(Find(c, "strong"), flood));
                return DuelAction.Cast(flood, foe);
            },
            (who, c) =>
            {
                Assert.Equal(CardRequestResult.Done, c.Fuse(Find(c, "cat"), Find(c, "wyvern"), out var made));
                return DuelAction.Cast(made!, foe);
            }), foe, new W3Kit.Old(), rounds: 2, format: DuelFormat.PvPAlternating, rolls: [0.0]);
        Assert.Equal(PassReason.OnlyForFusing, Assert.Single(W3Kit.Passes(events, me)));
        Assert.Equal(700, foe.Health);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Computer_wizards_fuse_it_whatever_it_would_do_alone_and_never_cast_it(bool clever)
    {
        var big = At("wyvern", 1, 900, "ice") with { AllowedInPvP = false };        // alone 900 for a pip: far more than the 150 of what it becomes
        foreach (var main in new Spell[][] { [At("cat", 2, 200), big], [big] })
        {
            var me = W3Kit.Wizard(Piles(main, Cryo), pips: 6);
            var foe = W3Kit.Wizard(null, "foe");
            IDuelController it = clever ? new DuelistAiController(main) : new GreedyAiController(main);
            W3Kit.Run(me, it, foe, new W3Kit.Old(), rounds: 1, format: DuelFormat.PvPAlternating, rolls: main.Length > 1 ? [0.0] : []);
            Assert.Equal(main.Length > 1 ? 700 : 1000, foe.Health);
        }
    }

    [Fact]
    public void A_card_says_what_it_can_become_and_whether_the_other_one_is_here_or_still_in_the_deck()
    {
        // Eight cards, so one stays in the deck: with the rolls 0.0 the first seven are drawn.
        var other = Made("other", "cat", "late");
        var third = Made("third", "cat", "nowhere");
        var late = At("late", 2, 10);
        var cards = Piles([Cat, Wyvern, .. Enumerable.Repeat(At("filler", 1, 10), 5), late], Cryo, other, third);
        var me = W3Kit.Wizard(cards, pips: 3);
        W3Kit.Run(me, new W3Kit.Play((who, c) =>
        {
            var found = cards.FusionsOf(Find(c, "cat"));
            Assert.Equal([("cryo", "wyvern"), ("other", null)], found.Select(f => (f.Into.Id, f.Partner?.Spell.Id)));
            Assert.Equal([("cryo", "cat")], cards.FusionsOf(Find(c, "wyvern")).Select(f => (f.Into.Id, f.Partner?.Spell.Id)));
            Assert.Empty(cards.FusionsOf(Find(c, "filler")));
            return DuelAction.Pass;
        }), W3Kit.Wizard(null, "foe"), new W3Kit.Old(), rounds: 1, format: DuelFormat.PvE, rolls: Enumerable.Repeat(0.0, 7).ToArray());
    }

    // --- the computer wizards ----------------------------------------------------------------------------------------------------------

    private static Combatant Played(bool clever, params Spell[] main)
    {
        var me = W3Kit.Wizard(Piles(main, Cryo), pips: 0);
        IDuelController it = clever ? new DuelistAiController(main) : new GreedyAiController(main);
        W3Kit.Run(me, it, W3Kit.Wizard(null, "foe"), new W3Kit.Old(), rounds: 1, format: DuelFormat.PvE);
        return me;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Computer_wizards_make_a_card_that_hits_at_least_as_hard_for_its_pips(bool clever)
    {
        Assert.Equal("cryo", W3Kit.Ids(Played(clever, At("cat", 2, 200), Wyvern).Cards!.Hand));                                           // 150 a pip for 100 and 91
        Assert.Equal("cat wyvern", W3Kit.Ids(Played(clever, At("cat", 2, 400), Wyvern).Cards!.Hand.OrderBy(c => c.Id)));                  // (control) 200 a pip is more
    }
}
