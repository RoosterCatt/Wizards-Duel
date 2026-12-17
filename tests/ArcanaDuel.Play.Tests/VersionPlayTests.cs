using System.Diagnostics;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;
using static ArcanaDuel.Play.Tests.Kit;

namespace ArcanaDuel.Play.Tests;

/// <summary>Other versions of a card: in a deck, in the card list, when two cards are fused, and on friends that are picked.</summary>
public sealed class VersionPlayTests
{
    private static readonly Seat Me = new(0, 0), Friend = new(0, 1), Rival = new(1, 0);
    private static ContentPack Pack => SampleContent.StarterPack;
    private static Spell Wurm => Pack.Spell("balance.dune-skipper");
    private static Spell WurmB => Pack.Spell("balance.dune-skipper.b");
    private static Spell WurmC => Pack.Spell("balance.dune-skipper.c");

    private static void ToChoice(DuelSession s, List<DuelStep>? seen = null)
    {
        var clock = Stopwatch.StartNew();
        while (!s.IsChoosing)
        {
            Assert.Null(s.Error);
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), "no turn");
            if (s.TryTake() is { } step) { seen?.Add(step); s.Finished(step); } else s.WaitForWork(25);
        }
    }

    // ---- in a deck ----

    [Fact]
    public void All_versions_share_their_copies_and_can_be_mixed()
    {
        var deck = DeckRules.New("own.1", "Mix", "balance");
        foreach (var s in new[] { Wurm, WurmB, WurmC, WurmB, Wurm, WurmC }) deck = DeckRules.Add(deck, s, false);
        Assert.Equal((6, 2, 2, 2), (DeckRules.FamilyCopies(deck, Wurm.Id, false), DeckRules.Copies(deck, Wurm.Id, false), DeckRules.Copies(deck, WurmB.Id, false), DeckRules.Copies(deck, WurmC.Id, false)));
        foreach (var s in new[] { Wurm, WurmB, WurmC })
            Assert.Equal("A deck holds 6 of one card of its own school, all versions together.", DeckRules.WhyNotAdd(deck, s, false));
        Assert.Same(deck, DeckRules.Add(deck, WurmC, false));
        Assert.True(DeckRules.IsFine(Pack, deck));

        // One out makes room for another version.
        deck = DeckRules.Add(DeckRules.Remove(deck, Wurm.Id, false), WurmC, false);
        Assert.Equal((1, 3), (DeckRules.Copies(deck, Wurm.Id, false), DeckRules.Copies(deck, WurmC.Id, false)));

        // A deck from a file that has too many is cut to size.
        var tooMany = DeckRules.New("own.2", "Cheat", "balance") with { Cards = [new DeckCard(WurmB.Id, 6), new DeckCard(WurmC.Id, 6)] };
        Assert.False(DeckRules.IsFine(Pack, tooMany));
        Assert.Equal(6, DeckRules.Count(DeckRules.Tidy(Pack, tooMany)!, false));
    }

    [Fact]
    public void A_version_is_a_treasure_card_as_well()
    {
        var deck = DeckRules.New("own.1", "Treasure", "fire");
        for (int i = 0; i < 7; i++) deck = DeckRules.Add(deck, WurmB, true);
        Assert.Equal(7, DeckRules.Copies(deck, WurmB.Id, true));        // treasure has no limit for one card, as before
        Assert.True(DeckRules.IsFine(Pack, deck));
        Assert.Equal(0, DeckRules.FamilyCopies(deck, Wurm.Id, false));
    }

    [Fact]
    public void Every_version_goes_into_a_deck_and_into_the_treasure_like_its_card()
    {
        int seen = 0;
        foreach (var v in Pack.Spells.Where(s => s.Version is not null))
        {
            var card = Pack.Spell(v.Family);
            var deck = DeckRules.New("own.1", "One", "fire");
            Assert.Equal(card.GoesInDecks, v.GoesInDecks);
            foreach (bool treasure in new[] { false, true })
                Assert.Equal(DeckRules.WhyNotAdd(deck, card, treasure), DeckRules.WhyNotAdd(deck, v, treasure));
            Assert.Equal((card.Name, card.SchoolId, true), (v.Name, v.SchoolId, card.HasVersions));
            seen++;
        }
        Assert.Equal(339, seen);
    }

    // ---- in the card list ----

    [Fact]
    public void The_list_shows_one_card_for_all_versions_and_finds_it_by_the_words_of_each()
    {
        var stacked = new CardFilter(Pack.Spells, stacks: true);
        var flat = new CardFilter(Pack.Spells);
        Assert.Equal(flat.Total - 339, stacked.Total);
        Assert.Equal(stacked.Total, stacked.Apply(new CardQuery()).Count);
        Assert.All(stacked.Apply(new CardQuery()), s => Assert.Null(s.Version));
        Assert.Equal(["A", "B", "C"], stacked.Versions(WurmC).Select(s => s.Letter!));
        Assert.Equal(["fire.hot-wire-edge"], stacked.Versions(Pack.Spell("fire.hot-wire-edge")).Select(s => s.Id));

        // Only B and C of the bracelet help the next heal: looking for that finds B, the first of the two.
        var found = Assert.Single(stacked.Apply(new CardQuery { Text = "friendship bracelet next heal you cast" }));
        Assert.Equal("life.friendship-bracelet.b", found.Id);
    }

    [Fact]
    public void Versions_stand_beside_their_card()
    {
        var order = new CardFilter(Pack.Spells).Apply(new CardQuery()).Select(s => s.Family).ToList();
        for (int i = 1; i < order.Count; i++)
            if (order[i] != order[i - 1]) Assert.DoesNotContain(order[i], order.Take(i));
    }

    // ---- fusing ----

    private static readonly string[] Pair = [Pack.Spell("fire.meteor-at-midnight").Fusion!.A, Pack.Spell("fire.meteor-at-midnight").Fusion!.B];
    private static Deck Night(string school) => DeckRules.New("mine", "Night", school) with { Cards = [new DeckCard(Pair[0], 4), new DeckCard(Pair[1], 3)] };

    private static string FusionSchool => Pack.Spell("fire.meteor-at-midnight").Fusion!.School;

    [Theory]
    [InlineData(null, "fire.meteor-at-midnight")]
    [InlineData("B", "fire.meteor-at-midnight.b")]
    public void Whoever_fuses_says_which_version_it_becomes(string? version, string made)
    {
        using var s = DuelSession.Start(Pack, new DuelPlan(DuelFormat.PvE, 1, [new SeatPlan(FusionSchool, "You") { Deck = Night(FusionSchool) }], [new SeatPlan("ice", Difficulty: Difficulty.Easy)]) { Level = 100 }, Me, null);
        ToChoice(s);
        int a = s.View.Hand.First(c => c.Spell.Id == Pair[0]).Id, b = s.View.Hand.First(c => c.Spell.Id == Pair[1]).Id;
        Assert.Equal(["fire.meteor-at-midnight", "fire.meteor-at-midnight.b"], Fusing.Versions(s.View, a, b).Select(x => x.Id));
        Assert.Equal("fire.meteor-at-midnight", Fusing.Into(s.View, a, b)!.Id);
        Assert.False(s.Fuse(a, b, "fire.spark").Accepted);
        Assert.True(s.Fuse(a, b, version is null ? null : made).Accepted);
        var step = Assert.IsType<DuelStep.CardsFused>(s.TryTake());
        s.Finished(step);
        Assert.Equal(made, s.View.Hand.First(c => c.Id == step.MadeId).Spell.Id);
        Assert.EndsWith(version is null ? " into Meteor at Midnight." : " into Meteor at Midnight B.", Texts(step.Log).Single());
        s.Flee();
    }

    [Fact]
    public void The_version_goes_over_the_line()
    {
        var sent = new NetMessage.Choice(3, Me, new SeatChoice(ChoiceKind.Fuse, 12, OnId: 14, Version: "fire.meteor-at-midnight.b"));
        Assert.Equal(sent, Assert.IsType<NetMessage.Choice>(NetMessage.Parse(sent.ToLine())));
    }

    [Fact]
    public void Several_people_with_versions_stay_in_step()
    {
        // Everybody has every version of some cards of their school, in the deck and as treasure, and whatever can be fused.
        int versions = 0, fused = 0;
        for (int seed = 1; seed <= 14; seed++)
        {
            SeatPlan One(string name, string school)
            {
                var deck = DeckRules.New("mine", "Mine", school);
                var mine = Pack.Spells.Where(x => x.Version is not null && x.GoesInDecks && x.SchoolId == school && x.AllowedInPvP).ToArray();
                for (int i = 0; i < 14; i++) deck = DeckRules.Add(deck, mine[(seed * 5 + i * 3) % mine.Length], false);
                for (int i = 0; i < 5; i++) deck = DeckRules.Add(deck, mine[(seed * 7 + i * 11) % mine.Length], true);
                foreach (var made in Pack.Spells.Where(x => x.HasVersions && !x.GoesInDecks && x.Fusion!.School == school).Skip(seed % 3).Take(1))
                    for (int i = 0; i < 4; i++) deck = DeckRules.AddFusion(Pack, deck, made);
                return new SeatPlan(school, name) { Deck = deck };
            }
            string one = DuelSetup.Schools[seed % 7], two = DuelSetup.Schools[(seed * 3 + 2) % 7];
            using var table = new SharedDuelTests.Table(new DuelPlan(seed % 2 == 0 ? DuelFormat.PvE : DuelFormat.PvPAlternating, seed,
                [One("Ann", one), One("Cleo", two)], [One("Bob", two), One("Dan", one)]) { Level = 100 }, Pack);
            var lines = SharedDuelTests.PlayOut(table, seed, AutoPlayer.Policy.Random, step =>
            {
                if (step is DuelStep.Cast { Spell.Version: not null }) Interlocked.Increment(ref versions);
                if (step is DuelStep.CardsFused) Interlocked.Increment(ref fused);
            });
            Assert.Single(lines.Values.Select(l => l[^1]).Distinct());
            foreach (var round in table.Prints.Keys.Select(k => k.Round).Distinct())
                Assert.Single(table.Prints.Where(p => p.Key.Round == round).Select(p => p.Value).Distinct());
        }
        Assert.True(versions > 300 && fused > 10, $"{versions} versions cast, {fused} times fused");
    }

    // ---- friends that are picked ----

    private static Spell Hug => Pack.Spell("life.buffet-for-everyone.b");

    [Fact]
    public void Friends_may_be_picked_yourself_too()
    {
        var view = TwoVsTwo(hand: [Card(1, Hug)]);
        var o = Targeting.For(view, Hug);
        Assert.True(o is { NeedsChoice: true, Several: true });
        Assert.Equal([Me, Friend], o.Choices);
        Assert.True(Targeting.IsLegal(view, Hug, Friend));
        Assert.False(Targeting.IsLegal(view, Hug, Rival));
    }

    [Fact]
    public void Picked_friends_are_healed_and_nobody_else()
    {
        var deck = DeckRules.New("mine", "Mine", "life") with { Cards = [new DeckCard(Hug.Id, 4), new DeckCard("life.friendship-bracelet", 4)] };
        using var s = DuelSession.Start(Pack, new DuelPlan(DuelFormat.PvPAlternating, 5, [new SeatPlan("life", "You") { Deck = deck }, new SeatPlan("fire", Difficulty: Difficulty.Easy), new SeatPlan("ice", Difficulty: Difficulty.Easy)],
            [new SeatPlan("ice", Difficulty: Difficulty.Easy)]) { Level = 100 }, Me, null);
        ToChoice(s);
        for (int i = 0; i < 40; i++)
        {
            if (s.View.Hand.FirstOrDefault(c => c.Spell.Id == Hug.Id && c.CanPay) is not { } card) { Assert.True(s.Pass().Accepted); ToChoice(s); continue; }
            foreach (var wrong in new Seat[][] { [], [Rival], [Friend, Friend], [Friend, Rival], [new(0, 3)] }) Assert.False(s.CastOn(card.Id, wrong).Accepted);
            Assert.True(s.CastOn(card.Id, [Friend, Me]).Accepted);
            var seen = new List<DuelStep>();
            ToChoice(s, seen);
            if (seen.OfType<DuelStep.Cast>().First(c => c.Caster == Me) is not { Outcome: CastOutcome.Resolved } cast) continue;
            Assert.Equal([Me, Friend], cast.Hits.Select(h => h.Target).Order(Comparer<Seat>.Create((a, b) => a.Position.CompareTo(b.Position))));
            Assert.All(new[] { Me, Friend }, seat => Assert.Contains(cast.After[seat].Effects, e => e is { Kind: CombatantEffectKind.HealOverTime, Amount: 225, Remaining: 4 }));
            Assert.DoesNotContain(cast.After[new Seat(0, 2)].Effects, e => e.Kind == CombatantEffectKind.HealOverTime);
            s.Flee();
            return;
        }
        throw new InvalidOperationException("always fizzled");
    }

    // ---- words ----

    [Fact]
    public void Every_card_with_versions_has_its_letter_and_only_B_and_C_say_so_in_the_log()
    {
        Assert.Equal(("A", "B", "C"), (CardText.For(Wurm).Version!, CardText.For(WurmB).Version!, CardText.For(WurmC).Version!));
        Assert.Null(CardText.For(Pack.Spell("fire.hot-wire-edge")).Version);
        var v = OneVsOne();
        string Says(Spell s) => Texts(LogText.For(new DuelStep.Cast(Me, s, false, CastOutcome.Fizzled, [], 0) { Before = v, After = v })).Single();
        Assert.Equal("You casts Dune Skipper and it fizzles.", Says(Wurm));
        Assert.Equal("You casts Dune Skipper B and it fizzles.", Says(WurmB));
    }

    [Fact]
    public void No_two_versions_say_the_same()
    {
        foreach (var family in Pack.Spells.Where(s => s.Letter is not null).GroupBy(s => s.Family))
        {
            string Words(Spell s) => $"{s.PipCost}|{string.Join('|', CardText.For(s).Lines.Select(l => l.Text))}";
            Assert.Equal(family.Count(), family.Select(Words).Distinct().Count());
            string Signs(Spell s) => string.Join('|', CardSigns.Lines(s));
            Assert.Equal(family.Count(), family.Select(Signs).Distinct().Count());
        }
    }
}
