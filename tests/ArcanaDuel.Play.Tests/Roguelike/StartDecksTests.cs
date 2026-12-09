using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// C6, deliverable 2: the start deck of every school at level 1 (R5) and at the four floor-start levels 50, 100, 130, 170 (R6 ladder, ruling CH), and the run that starts with it.
/// Expected numbers are written out by hand from docs/w101-reference/roguelike-progression.md (R5 level-1 spells, R6 family ladder) and from the card file's own levels
/// (fire.kilnback-rhino is level 50, fire.grill-crocodile level 170); each rule has a control that must fail when the rule is broken.
/// </summary>
public class StartDecksTests
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private static readonly string[] Schools = { "fire", "ice", "storm", "myth", "life", "death", "balance" };
    private static readonly int[] Levels = { 1, 50, 100, 130, 170 };

    public static IEnumerable<object[]> EveryDeck() => Schools.SelectMany(s => Levels.Select(l => new object[] { s, l }));

    /// <summary>R6 family ladder, by hand: (size, copies, school copies, treasure) by start level. Level 1 is the Starter Deck (R6 shows no school-copy limit, set to the copy limit).</summary>
    private static (int Size, int Copies, int Own, int Treasure) Ladder(int level) => level switch
    {
        1 => (14, 3, 3, 5),
        50 => (60, 4, 6, 30),
        _ => (64, 4, 6, 36),
    };

    // ---- the two rules, as helpers the controls also call ----

    /// <summary>The cards of both piles whose level is unknown or above the level: what must be empty for a start deck.</summary>
    private static IReadOnlyList<string> OverLevel(ContentPack pack, Deck deck, int level) =>
        deck.Cards.Concat(deck.SideCards).Select(c => pack.Spell(c.SpellId)).Where(s => s.Level is not { } l || l > level).Select(s => s.Id).Distinct().ToArray();

    /// <summary>Every limit a deck breaks, against its OWN declared limits: size, copies of a card (own school: school copies; a card's own maxCopies; all versions together), treasure.</summary>
    private static IReadOnlyList<string> BreaksLimits(ContentPack pack, Deck deck)
    {
        var broken = new List<string>();
        if (DeckRules.Count(deck, false) > deck.MaxCards) broken.Add($"size {DeckRules.Count(deck, false)} > {deck.MaxCards}");
        if (DeckRules.Count(deck, true) > deck.MaxTreasure) broken.Add($"treasure {DeckRules.Count(deck, true)} > {deck.MaxTreasure}");
        foreach (var family in deck.Cards.Select(c => pack.Spell(c.SpellId)).GroupBy(s => s.Family))
        {
            var spell = family.First();
            int own = deck.MaxSchoolCopies ?? deck.MaxCopies;
            int most = Math.Min(spell.MaxCopies ?? int.MaxValue, string.Equals(spell.SchoolId, deck.School, StringComparison.OrdinalIgnoreCase) ? own : deck.MaxCopies);
            int have = DeckRules.FamilyCopies(deck, family.Key, false);
            if (have > most) broken.Add($"{family.Key} {have} > {most}");
        }
        return broken;
    }

    // ---- level filter ----

    [Theory, MemberData(nameof(EveryDeck))]
    public void StartDeck_OnlyCardsAtOrBelowLevel(string school, int level)
    {
        var deck = Runs.StartDeck(Pack, school, level);
        Assert.NotNull(deck);
        Assert.Equal(school, deck!.School);
        Assert.Empty(OverLevel(Pack, deck, level));
        Assert.NotEmpty(deck.Cards);
        // No card is a version, a fusion, a card with no level, or one that PvP bans: the PvP mystery fight must not drop one.
        Assert.All(deck.Cards.Concat(deck.SideCards), c =>
        {
            var spell = Pack.Spell(c.SpellId);
            Assert.True(spell.AllowedInPvP && spell.Version is null && spell.Fusion is null && spell.Level is not null, c.SpellId);
        });
    }

    [Fact]
    public void StartDeck_LevelFilter_Boundary_AndControls()
    {
        // Hand-worked: fire.kilnback-rhino is a level 50 card (card file), fire.grill-crocodile a level 170 one, fire.spark level 1.
        Assert.Equal(50, Pack.Spell("fire.kilnback-rhino").Level);
        Assert.Equal(170, Pack.Spell("fire.grill-crocodile").Level);
        Assert.Equal(1, Pack.Spell("fire.spark").Level);

        var fire50 = Runs.StartDeck(Pack, "fire", 50)!;
        Assert.Contains(fire50.Cards, c => c.SpellId == "fire.kilnback-rhino");       // the level 50 deck holds a level 50 card: the limit is "at or below"
        Assert.Empty(OverLevel(Pack, fire50, 50));
        // CONTROL 1: the same deck judged at level 49 is flagged for exactly the cards of level 50 (the boundary is <=, not <).
        var at49 = OverLevel(Pack, fire50, 49);
        Assert.Contains("fire.kilnback-rhino", at49);
        Assert.All(at49, id => Assert.Equal(50, Pack.Spell(id).Level));
        // CONTROL 2: an over-level card put into a deck is found: a level 170 card in the level 130 deck, in the main pile and in the treasure pile.
        var fire130 = Runs.StartDeck(Pack, "fire", 130)!;
        Assert.Empty(OverLevel(Pack, fire130, 130));
        Assert.Equal(new[] { "fire.grill-crocodile" }, OverLevel(Pack, fire130 with { Cards = fire130.Cards.Append(new DeckCard("fire.grill-crocodile", 1)).ToArray() }, 130));
        Assert.Equal(new[] { "fire.grill-crocodile" }, OverLevel(Pack, fire130 with { SideCards = fire130.SideCards.Append(new DeckCard("fire.grill-crocodile", 1)).ToArray() }, 130));
        // CONTROL 3: the level 1 deck of a school holds nothing of the level 50 deck's higher cards (the filter really changes the deck by level).
        var fire1 = Runs.StartDeck(Pack, "fire", 1)!;
        Assert.DoesNotContain(fire1.Cards, c => c.SpellId == "fire.kilnback-rhino");
        Assert.NotEmpty(OverLevel(Pack, fire50, 1));
    }

    [Fact]
    public void StartDeck_Level1_IsTheTutorialStarter_ThreeOfOwnFirstSpellOneOfEachOther()
    {
        // R5 (tag X): 3 x the school's level-1 spell, and the wand's 1 x the level-1 spell of each other school. The seven level-1 spells, as our cards (the plain level-1
        // attack of each school): Fire Cat, Frost Beetle, Thunder Snake, Blood Bat, Imp, Dark Sprite, Scarab.
        var first = new Dictionary<string, string>
        {
            ["fire"] = "fire.spark", ["ice"] = "ice.sleet-mite", ["storm"] = "storm.static-newt", ["myth"] = "myth.dusk-flutter",
            ["life"] = "life.thistle-kit", ["death"] = "death.gloom-prick", ["balance"] = "balance.abacus-beetle",
        };
        foreach (var school in Schools)
        {
            var deck = Runs.StartDeck(Pack, school, 1)!;
            var expected = first.ToDictionary(p => p.Value, p => p.Key == school ? 3 : 1);
            Assert.Equal(expected.OrderBy(p => p.Key), deck.Cards.ToDictionary(c => c.SpellId, c => c.Copies).OrderBy(p => p.Key));
            Assert.Equal(9, DeckRules.Count(deck, false));                  // 3 + 6, under the 14 limit: the limit is a ceiling
            Assert.Equal(first[school], deck.Cards.First(c => c.Copies == 3).SpellId);
        }
        // Treasure: a school with 5 or more other level-1 cards (ice has 7) keeps 5 of its own; a thin school (storm: only static-newt) is padded to 5 with the other schools'
        // level-1 shields, blades and traps, cheapest first. Every wizard deck has treasure cards (W3ContentTests).
        var iceSide = Runs.StartDeck(Pack, "ice", 1)!.SideCards;
        Assert.Equal(5, iceSide.Count);
        Assert.All(iceSide, c => Assert.Equal("ice", Pack.Spell(c.SpellId).SchoolId));
        Assert.Equal(new[] { "balance.threefold-ward", "fire.flare-edge", "ice.hailcloak", "ice.hoarfrost-snare", "ice.restoring-veil" },
            Runs.StartDeck(Pack, "storm", 1)!.SideCards.Select(c => c.SpellId).Order().ToArray());
        Assert.All(Schools, s => Assert.Equal(5, Runs.StartDeck(Pack, s, 1)!.SideCards.Count));
    }

    // ---- R6 limits ----

    [Theory, MemberData(nameof(EveryDeck))]
    public void StartDeck_FollowsDeckLimits(string school, int level)
    {
        var deck = Runs.StartDeck(Pack, school, level)!;
        var (size, copies, own, treasure) = Ladder(level);
        Assert.Equal((size, copies, own, treasure), (deck.MaxCards, deck.MaxCopies, deck.MaxSchoolCopies, deck.MaxTreasure));   // the ladder row of its level band
        Assert.Empty(BreaksLimits(Pack, deck));
        Assert.True(DeckRules.Count(deck, true) <= treasure);
        // A level 50 or higher start deck is a FULL deck ([ours], the Advanced / Array decks of R6 are full); the level 1 one is the 9-card tutorial deck.
        Assert.Equal(level == 1 ? 9 : size, DeckRules.Count(deck, false));
        Assert.True(DeckRules.CanBePlayed(Pack, deck, DuelFormat.PvE, level));
        // The 60 / 4 / 6 / 25 rules of DeckRules (the PvP cap) hold for the decks of level 1 and 50 as well; the 64-card ladder rows are above that cap by R6's design.
        if (level <= 50) Assert.True(DeckRules.IsFine(Pack, deck));
    }

    [Fact]
    public void StartDeck_Limits_Controls_AFailingDeckIsFound()
    {
        var deck = Runs.StartDeck(Pack, "fire", 50)!;                                       // 60 / 4 / 6 / 30
        Assert.Empty(BreaksLimits(Pack, deck));
        // One more card than the size.
        var over = deck with { Cards = deck.Cards.Append(new DeckCard("fire.spark", 1)).ToArray() };
        Assert.Contains(BreaksLimits(Pack, over), m => m.StartsWith("size 61 > 60"));
        // A fifth... a seventh copy of an own-school card (own limit 6), at the right size.
        var seven = deck with { Cards = new[] { new DeckCard("fire.spark", 7) } };
        Assert.Contains(BreaksLimits(Pack, seven), m => m == "fire.spark 7 > 6");
        // A foreign card at five copies (copy limit 4; level 1 deck: 3).
        var foreign = Runs.StartDeck(Pack, "fire", 1)! with { Cards = new[] { new DeckCard("ice.sleet-mite", 4) } };
        Assert.Contains(BreaksLimits(Pack, foreign), m => m == "ice.sleet-mite 4 > 3");
        // Too many treasure cards: 31 where 30 fit.
        var treasure = deck with { SideCards = new[] { new DeckCard("fire.flare-edge", 31) } };
        Assert.Contains(BreaksLimits(Pack, treasure), m => m.StartsWith("treasure 31 > 30"));
        // A card's own copy limit (a one-copy card) binds whatever the deck says.
        var one = Pack.Spell("balance.spare-hands");
        Assert.Equal(1, one.MaxCopies);
        var balance = Runs.StartDeck(Pack, "balance", 50)!;
        Assert.Empty(BreaksLimits(Pack, balance));
        Assert.Contains(BreaksLimits(Pack, balance with { Cards = new[] { new DeckCard(one.Id, 2) } }), m => m == $"{one.Family} 2 > 1");
        // CONTROL of the control: the ladder differs by level, so a level 50 deck is not a level 1 deck (the level 1 limits would flag it).
        Assert.Contains(BreaksLimits(Pack, deck with { MaxCards = 14, MaxCopies = 3, MaxSchoolCopies = 3, MaxTreasure = 5 }), m => m.StartsWith("size 60 > 14"));
    }

    // ---- the run ----

    private static string ExpectedId(string school, int floor) => floor switch
    {
        1 => $"deck.rogue-start-{school}",
        2 => $"deck.rogue-start-{school}-50",
        3 => $"deck.rogue-start-{school}-100",
        4 => $"deck.rogue-start-{school}-130",
        _ => $"deck.rogue-start-{school}-170",
    };

    [Theory]
    [InlineData("fire", 1, 1, "deck.rogue-start-fire")]
    [InlineData("ice", 2, 50, "deck.rogue-start-ice-50")]
    [InlineData("balance", 3, 100, "deck.rogue-start-balance-100")]
    [InlineData("life", 4, 130, "deck.rogue-start-life-130")]
    [InlineData("storm", 5, 170, "deck.rogue-start-storm-170")]
    public void NewRun_WithAPack_GetsTheSchoolsStartDeck_OfTheFloorsLevel(string school, int floor, int level, string id)
    {
        var run = Runs.New(7, school, floor, Pack);
        Assert.Equal(level, run.Level);
        Assert.NotNull(run.Deck);
        Assert.Equal(id, run.Deck!.Id);
        Assert.Equal(school, run.Deck.School);
        Assert.Empty(OverLevel(Pack, run.Deck, run.Level));
        Assert.Empty(BreaksLimits(Pack, run.Deck));
        // The deck is the pack's deck, nothing else of the run changed against a run without a pack.
        var bare = Runs.New(7, school, floor);
        Assert.Null(bare.Deck);                                                         // CONTROL: no pack, no deck: the screens' fallback (a ready-made deck is dealt)
        // (C7: a floor 2 start also wears the plain level 50 set, whose cleaver and washer give 260 + 260 health: the run starts with that much more of it.)
        Assert.Equal((bare.Seed, bare.School, bare.Arc, bare.Level, bare.Xp, bare.Health + run.GearHealth, bare.Gold), (run.Seed, run.School, run.Arc, run.Level, run.Xp, run.Health, run.Gold));
        Assert.Equal(floor == 2 ? 520 : 0, run.GearHealth);
        Assert.Equal(bare.Map.Nodes.Select(n => (n.Id, n.Row, n.Kind, n.Level)), run.Map.Nodes.Select(n => (n.Id, n.Row, n.Kind, n.Level)));
        Assert.Empty(run.Collection);
        // The school-match rule of WithDeck still holds: the own deck goes in, another school's does not.
        Assert.Equal(run.Deck, Runs.WithDeck(bare, run.Deck).Deck);
        var other = Runs.StartDeck(Pack, school == "fire" ? "ice" : "fire", level)!;
        Assert.Throws<ArgumentException>(() => Runs.WithDeck(run, other));
    }

    [Fact]
    public void NewRun_EverySchoolAndFloor_HasADeck_NoCardAboveTheFloorsLevel()
    {
        foreach (var school in Schools)
            for (int floor = 1; floor <= 5; floor++)
            {
                var run = Runs.New(floor * 3, school, floor, Pack);
                Assert.Equal(ExpectedId(school, floor), run.Deck?.Id);
                Assert.Equal(Arcs.All[floor - 1].StartLevel, run.Level);
                Assert.Empty(OverLevel(Pack, run.Deck!, run.Level));
                // The deck is also in the pack's deck list exactly once, and is no ready-made / enemy deck (so no random-deck pool and no enemy pick takes it).
                Assert.Single(Pack.Decks, d => d.Id == run.Deck!.Id);
                Assert.False(DeckRules.IsReadyMade(run.Deck!));
            }
        // CONTROL: a pack with no decks gives a run with no deck rather than a wrong one; the id is by school and level, case-insensitive on the school.
        Assert.Null(Runs.New(1, "fire", 1, Pack with { Decks = Array.Empty<Deck>() }).Deck);
        Assert.Equal("deck.rogue-start-fire-50", Runs.StartDeckId("FIRE", 50));
        Assert.Equal("deck.rogue-start-fire", Runs.StartDeckId("fire", 1));
        Assert.Null(Runs.StartDeck(Pack, "fire", 75));                                  // a level that is no floor start has no start deck
    }

    [Fact]
    public void NewRun_StartDecks_PlayARealDuel_WithTheirCardsInThePiles()
    {
        // Every school at every floor start plays one fight of its floor against the node's enemy, computer on both sides; the player's piles are the deck's cards.
        foreach (var school in Schools)
            for (int floor = 1; floor <= 5; floor++)
            {
                var run = Runs.New(100 + floor, school, floor, Pack);
                var node = Fx.Node(run.Level, EventKind.Duel, 3);
                var plan = RunDuels.Duel(run, node, Pack).Plan;
                Assert.Same(run.Deck, plan.SideA[0].Deck);
                var built = DuelSetup.Build(Pack, plan, new Seat(0, 0), _ => new GreedyAiController(Array.Empty<Spell>()));
                var me = built.State.TeamA[0];
                // (C7: the plain set of a floor 2 start brings 7 item cards beside the deck's own: the wand's 5 and the amulet's 2.)
                int items = floor == 2 ? 7 : 0;
                Assert.Equal((DeckRules.Count(run.Deck!, false) + items, DeckRules.Count(run.Deck!, true)), (me.Cards!.MainCount + me.Cards.Hand.Count, me.Cards.SideCount));
                var end = new DuelEngine(new SeededRandom(5)).Run(built.State, built.Controllers, DuelSession.MaxRounds, plan.Format, built.StartingTeam);
                Assert.True(end.Rounds > 0, $"{school} floor {floor}");
            }
    }
}
