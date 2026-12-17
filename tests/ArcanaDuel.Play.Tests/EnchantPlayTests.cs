using System.Diagnostics;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using static ArcanaDuel.Play.Tests.Kit;

namespace ArcanaDuel.Play.Tests;

/// <summary>Enchants in a duel as the screens see it: choosing, the steps, the log, what the other side does not see.</summary>
public sealed class EnchantPlayTests
{
    private static readonly Seat Me = new(0, 0), Rival = new(1, 0);
    private static Spell Enchant(string id, string name, EnchantEffect what) => Make(id, name, "sun", 0, 1.0, TargetMode.Self, what);
    private static readonly Spell Sauce = Enchant("sun.sauce", "Extra Sauce", new EnchantEffect { Damage = 100 });
    private static readonly Spell Later = Enchant("sun.later", "Back in Five", new EnchantEffect { Delay = Delay.Before, MorePips = 4 });
    private static readonly Spell Hit = Make("fire.poke", "Poke", "fire", 1, 1.0, TargetMode.SingleEnemy, new DamageEffect(50));
    private static readonly Spell Heal = Make("life.sip", "Sip", "life", 0, 1.0, TargetMode.Self, new HealEffect(50));

    private static ContentPack Pack { get; } = SampleContent.StarterPack with { Spells = SampleContent.StarterPack.Spells.Concat([Sauce, Later, Hit, Heal]).ToArray() };

    private static Deck DeckOf(params (Spell Spell, int Copies)[] cards) => DeckRules.New("mine", "Mine", "fire") with { Cards = cards.Select(c => new DeckCard(c.Spell.Id, c.Copies)).ToArray() };

    private static DuelPlan Plan(Deck deck, int seed = 1, int size = 1) => new(DuelFormat.PvPAlternating, seed,
        Enumerable.Range(0, size).Select(i => new SeatPlan("fire", i == 0 ? "You" : null) { Deck = deck }).ToArray(),
        Enumerable.Range(0, size).Select(_ => new SeatPlan("ice", Difficulty: Difficulty.Easy)).ToArray());

    private static List<DuelStep> ToChoice(DuelSession s)
    {
        var seen = new List<DuelStep>();
        var clock = Stopwatch.StartNew();
        while (!s.IsChoosing)
        {
            Assert.Null(s.Error);
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), "no turn");
            if (s.TryTake() is { } step) { seen.Add(step); s.Finished(step); } else s.WaitForWork(25);
        }
        return seen;
    }

    private static CardView Of(DuelSession s, Spell spell) => s.View.Hand.First(c => c.Spell.Id == spell.Id);

    // ---- the cards ----

    [Fact]
    public void An_enchant_card_says_what_it_goes_on_and_what_it_does()
    {
        var fern = Make("life.fern", "Furious Fern", "life", 3, 0.85, TargetMode.SingleEnemy, new DamageEffect(375), new TrapEffect(0.3));
        foreach (var (what, signs, words) in new (EnchantEffect, string[], string[])[]
                 {
                     (new() { Damage = 300 }, ["{card}: +300 {damage}"], ["Put it on an attack: +300 damage, shared by all its hits"]),
                     (new() { Healing = 150 }, ["{card}: +150 {heal}"], ["Put it on a heal: +150 healing, shared by all its heals"]),
                     (new() { Accuracy = 0.1 }, ["{card}: +10% {accuracy}"], ["Put it on a card that can fizzle: +10% accuracy"]),
                     (new() { Accuracy = 0.25, Pierce = 0.1 }, ["{card}: +25% {accuracy}, +10% {pierce}"], ["Put it on a card that can fizzle: +25% accuracy and +10% pierce"]),
                     (new() { Blade = 0.1 }, ["{card}: +10% {blade}"], ["Put it on a blade: +10% for each blade"]),
                     (new() { Trap = 0.1 }, ["{card}: +10% {trap}"], ["Put it on a trap: +10% for each trap"]),
                     (new() { Protects = Protection.Helpful }, ["{card}: Protect {charm}{ward}"], ["Put it on a card that gives a blade, a shield or the like: the first removal only takes its protection"]),
                     (new() { Protects = Protection.Harmful }, ["{card}: Protect {hex}{crack}"], ["Put it on a card that leaves a trap, a weakness or the like: the first removal only takes its protection"]),
                     (new() { Cloaks = true }, ["{card}: Hide from {enemies}"], ["Put it on a blade, a trap or the like: the other side cannot see what it is"]),
                     (new() { Delay = Delay.Before, MorePips = 4 }, ["{card}: next turn, before your card", "+4 {pip} to cast"], ["Put it on any card: it costs 4 more pips now and comes next turn, before your card of that turn"]),
                     (new() { Delay = Delay.After, MorePips = 4 }, ["{card}: next turn, after your card", "+4 {pip} to cast"], ["Put it on any card: it costs 4 more pips now and comes next turn, after your card of that turn"]),
                     (new() { From = "death.hum", FromName = "Sad Hum", Into = fern }, ["Turn Sad Hum to {life}:", "375 {life}{damage}", "+30% {trap}"],
                         ["Put it on Sad Hum: it becomes Furious Fern, a Life card", "375 damage", "+30% to the next hit they take"]),
                 })
        {
            var card = Enchant("sun.x", "X", what);
            Assert.Equal(signs, CardSigns.Lines(card).Select(l => l.Replace(' ', ' ')));
            Assert.Equal(words, CardText.LineTexts(card));
            Assert.Equal("Enchant for a card in your hand", CardText.For(card).Kind);
            Assert.Equal(CardGroup.Enchant, CardFilter.GroupOf(card));
        }
    }

    [Fact]
    public void A_card_tells_what_its_enchant_added()
    {
        static Spell With(Spell card, EnchantEffect what) => what.On(card)!;
        var blade = Make("b", "B", "fire", 0, 1, TargetMode.SelfOrAlly, new BladeEffect(0.35));
        foreach (var (card, signs, words) in new (Spell, string, string)[]
                 {
                     (With(Hit, new() { Damage = 100 }), "150 {fire}{damage}", "150 damage"),
                     (With(Hit with { Accuracy = 0.75 }, new() { Accuracy = 0.25, Pierce = 0.1 }), "50 {fire}{damage}|+10% {pierce}", "50 damage|Goes through 10% more of shields and resist"),
                     (With(Hit with { IsX = true }, new() { Damage = 300 }), "50 {fire}{damage} per {pip}|+300 {damage}", "50 damage for each pip|+300 damage, once"),
                     (With(blade, new() { Protects = Protection.Helpful }), "+35% {blade}|Protect {charm}{ward}", "+35% to the next hit|The first removal only takes its protection"),
                     (With(blade, new() { Cloaks = true }), "+35% {blade}|Hide from {enemies}", "+35% to the next hit|The other side cannot see what it is"),
                     (With(Hit, new() { Delay = Delay.After, MorePips = 4 }), "50 {fire}{damage}|next turn, after your card", "50 damage|Comes next turn, after your card of that turn"),
                 })
        {
            Assert.Equal(signs, string.Join('|', CardSigns.Lines(card)).Replace(' ', ' '));
            Assert.Equal(words, string.Join('|', CardText.LineTexts(card)));
        }
    }

    // ---- choosing ----

    [Fact]
    public void An_enchant_goes_on_a_card_and_the_hand_shows_what_it_became()
    {
        using var s = DuelSession.Start(Pack, Plan(DeckOf((Sauce, 2), (Hit, 3), (Heal, 2))), Me, null);
        ToChoice(s);
        Assert.Equal(7, s.View.Hand.Count);
        int enchant = Of(s, Sauce).Id, on = Of(s, Hit).Id;

        Assert.Equal("It does not fit on that card.", s.Enchant(enchant, Of(s, Heal).Id).Reason);
        Assert.Equal("That card is not in your hand.", s.Enchant(enchant, 99).Reason);
        Assert.Equal("It goes on another card in your hand.", s.Cast(enchant, null).Reason);
        Assert.Equal(7, s.View.Hand.Count);

        Assert.True(s.Enchant(enchant, on).Accepted);
        var step = Assert.IsType<DuelStep.CardEnchanted>(s.TryTake());
        s.Finished(step);
        Assert.Equal((Me, enchant, on), (step.Seat, step.EnchantId, step.OnId));
        Assert.Equal("You puts Extra Sauce on Poke.", Texts(step.Log).Single());
        Assert.Equal(6, s.View.Hand.Count);
        var made = s.View.Hand.Single(c => c.Id == on);
        Assert.Equal(150, ((DamageEffect)made.Spell.Effects[0]).Min);
        Assert.Equal("Extra Sauce", made.EnchantName);
        Assert.Null(Of(s, Heal).EnchantName);
        // One for each card, and it did not use the turn.
        Assert.False(s.Enchant(Of(s, Sauce).Id, on).Accepted);
        Assert.True(s.IsChoosing);
        s.Flee();
    }

    [Fact]
    public void Where_an_enchant_fits_and_why_it_cannot_be_cast()
    {
        var hand = new[] { Card(1, Sauce), Card(2, Hit), Card(3, Heal), Card(4, Hit, treasure: true), Card(5, Sauce.Effects[0] is EnchantEffect e ? e.On(Hit)! : Hit) };
        var v = OneVsOne(hand);
        Assert.Equal(new[] { 2 }, Enchanting.Fits(v, 1));
        Assert.Empty(Enchanting.Fits(v, 2));      // not an enchant
        Assert.Empty(Enchanting.Fits(v, 9));
        Assert.Null(WhyNot.Cast(v, 1));
        Assert.Equal(WhyNot.NoCardForIt, WhyNot.Cast(OneVsOne(hand.Where(c => c.Id != 2).ToArray()), 1));
        Assert.Null(WhyNot.Enchant(v, 1, 2));
        Assert.Equal(WhyNot.DoesNotFit, WhyNot.Enchant(v, 1, 3));
        Assert.Equal(WhyNot.DoesNotFit, WhyNot.Enchant(v, 1, 4));
        Assert.Equal(WhyNot.NotInHand, WhyNot.Enchant(v, 1, 9));
        Assert.Equal(WhyNot.NotYourTurn, WhyNot.Enchant(v, 1, 2, isChoosing: false));
    }

    // ---- a delayed spell ----

    [Fact]
    public void A_delayed_spell_is_shown_waiting_and_then_arrives()
    {
        Deck deck = DeckOf((Later, 3), (Hit, 4));
        using var s = DuelSession.Start(Pack, Plan(deck), Me, null);
        ToChoice(s);
        while (!s.View.Player.Pips.CanAfford(Hit with { PipCost = 5 }) && !s.View.Player.IsDefeated) { s.Pass(); ToChoice(s); }
        int on = Of(s, Hit).Id;
        Assert.True(s.Enchant(Of(s, Later).Id, on).Accepted);
        s.Finished(s.TryTake()!);
        Assert.True(s.Cast(on, Rival).Accepted);
        var steps = ToChoice(s);
        var cast = steps.OfType<DuelStep.Cast>().First(c => c.Caster == Me);
        Assert.Equal(CastOutcome.Delayed, cast.Outcome);
        Assert.False(cast.Arrives);
        Assert.Equal(new[] { "You casts Poke. It comes next turn." }, Texts(cast.Log));
        Assert.Equal("fire.poke", Assert.Single(cast.After.Player.Waiting).Id);

        // It arrives at the start of the own turn, before the next choice.
        var late = steps.OfType<DuelStep.Cast>().Last(c => c.Caster == Me);
        Assert.Equal(CastOutcome.Resolved, late.Outcome);
        Assert.True(late.Arrives);
        Assert.Equal("You's Poke arrives.", Texts(late.Log)[0]);
        Assert.DoesNotContain(Texts(late.Log), l => l.Contains("pip"));
        Assert.True(late.Hits.Single().Damage > 0);
        Assert.Empty(late.After.Player.Waiting);
        s.Flee();
    }

    // ---- the log ----

    [Fact]
    public void Nobody_learns_which_cards_the_others_enchant()
    {
        var v = OneVsOne();
        Assert.Equal(new[] { "Rival puts an enchant on a card." }, Texts(LogText.For(new DuelStep.CardEnchanted(Rival, null, null) { Before = v, After = v })));
    }

    // ---- what is hidden ----

    [Fact]
    public void The_other_side_does_not_see_what_a_cloaked_one_is()
    {
        var blade = Blade(0.35, "a", "fire") with { Cloaked = true };
        var trap = Trap(0.25, "b", "fire") with { Cloaked = true };
        // On the other side: their own blade is hidden from us, the trap we put there is not.
        Assert.Equal(CombatantEffectKind.Hidden, Hiding.Seen(blade, onOwnSide: false).Kind);
        Assert.Same(trap, Hiding.Seen(trap, onOwnSide: false));
        // On our side the other way round.
        Assert.Same(blade, Hiding.Seen(blade, onOwnSide: true));
        var hidden = Hiding.Seen(trap, onOwnSide: true);
        Assert.Equal(CombatantEffectKind.Hidden, hidden.Kind);
        Assert.Equal((0.0, 0, (string?)null), (hidden.Percent, hidden.Schools.Count, hidden.SpellId));
        // Nothing to hide.
        var open = Trap(0.25, "b", "fire");
        Assert.Same(open, Hiding.Seen(open, onOwnSide: true));

        Assert.Equal("Hidden", EffectText.Label(hidden));
        Assert.Contains("cannot see", EffectText.For(hidden).Sentence);
        // It cannot be worked out from the preview of an attack either.
        Assert.Empty(AttackPreview.For(OneVsOne(theirs: new[] { Hiding.Seen(Shield(-0.5, "s", "fire") with { Cloaked = true }, onOwnSide: false) }), Hit, Rival)!.TargetShields);
    }

    [Fact]
    public void A_protected_one_says_so()
    {
        Assert.EndsWith(" The first removal only takes its protection.", EffectText.For(Blade(0.35, "a", "fire") with { Protected = true }).Sentence);
        Assert.DoesNotContain("protection", EffectText.For(Blade(0.35, "a", "fire")).Sentence);
    }

    [Fact]
    public void The_preview_names_the_pierce_of_the_card()
    {
        Assert.Contains("This card: +15% pierce", AttackPreview.For(OneVsOne(), Hit with { Pierce = 0.15 }, Rival)!.Lines);
        Assert.DoesNotContain(AttackPreview.For(OneVsOne(), Hit, Rival)!.Lines, l => l.Contains("pierce"));
    }

    // ---- everybody's computer ----

    [Fact]
    public void Several_people_with_enchants_stay_in_step()
    {
        var deck = DeckOf((Sauce, 4), (Later, 2), (Hit, 6), (Heal, 3));
        for (int seed = 1; seed <= 12; seed++)
        {
            SeatPlan One(string name, string school) => new(school, name) { Deck = deck with { School = school } };
            using var table = new SharedDuelTests.Table(new DuelPlan(DuelFormat.PvPAlternating, seed, [One("Ann", "fire")], [One("Bob", "ice")]), Pack);
            int enchants = 0;
            var lines = SharedDuelTests.PlayOut(table, seed, seed % 2 == 0 ? AutoPlayer.Policy.Random : AutoPlayer.Policy.Sensible, step => { if (step is DuelStep.CardEnchanted) Interlocked.Increment(ref enchants); });
            Assert.Equal(lines[Me], lines[Rival]);
            Assert.Contains("Fought", lines[Me][^1]);
            Assert.True(enchants >= 2, "nobody used an enchant");
            foreach (var round in table.Prints.Keys.Select(k => k.Round).Distinct())
                Assert.Single(table.Prints.Where(p => p.Key.Round == round).Select(p => p.Value).Distinct());
        }
    }
}
