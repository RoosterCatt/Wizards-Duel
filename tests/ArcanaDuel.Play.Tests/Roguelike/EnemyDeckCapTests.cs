using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>P1 note 3 (user 2026-12-09): a PvE enemy CHARACTER's authored deck is capped to cards at or below the node/event level, like the player's deck, its own BOSS spells excepted.
/// Row-1 nodes are EXEMPT (Row1PinTests pins that). The expected values are worked out here from the card file's levels and <see cref="DeckRules.CapCharacterDeck"/>'s own rule, not read
/// back from the enemy-seating code.</summary>
public class EnemyDeckCapTests
{
    private static ContentPack Pack => SampleContent.StarterPack;     // the real Arc 1 enemies (characters), not the plain-wizard fixture

    private static int? LevelOf(ContentPack pack, string spellId) => pack.AnySpell(spellId)?.Level;

    private static DuelSetup.Built Build(RunDuelPlan rd) => DuelSetup.Build(Pack, rd.Plan, new Seat(0, 0), _ => new GreedyAiController(Array.Empty<Spell>()));

    private static Run RunAt(int level, int seed = 7) => Fx.RunOf("fire", level, health: 500, seed: seed);

    // ---- the unit: DeckRules.CapCharacterDeck ----

    [Fact]
    public void CapCharacterDeck_KeepsLowAndNoLevelAndBossSpells_DropsHigh_AndRefills()
    {
        var boss = Fx.S("death.doom", "death", 60);                   // a boss-only spell (level 60): kept whatever the cap
        var pack = new ContentPack("t", "t", ContentPack.OriginalAuthored, Array.Empty<School>(), new[]
        {
            Fx.S("death.low", "death", 2), Fx.S("death.mid", "death", 8), Fx.S("death.high", "death", 40), Fx.S("death.none", "death", null),
        }) { BossSpells = new[] { boss } };
        var deck = new Deck("deck.rogue.x", "X", "death", new[]
        {
            new DeckCard("death.low", 2), new DeckCard("death.mid", 2), new DeckCard("death.high", 2), new DeckCard("death.none", 1), new DeckCard("death.doom", 2),
        }) { MaxCards = 60, MaxCopies = 4, MaxSchoolCopies = 6, MaxTreasure = 25 };

        var capped = DeckRules.CapCharacterDeck(pack, deck, 10);
        var ids = capped.Cards.Select(c => c.SpellId).ToHashSet();
        Assert.Contains("death.low", ids);
        Assert.Contains("death.mid", ids);           // level 8 <= 10
        Assert.Contains("death.none", ids);          // no level box number: kept
        Assert.Contains("death.doom", ids);          // a boss spell: kept though it is level 60
        Assert.DoesNotContain("death.high", ids);    // level 40 > 10: dropped
        Assert.All(capped.Cards, c => Assert.True(LevelOf(pack, c.SpellId) is null || LevelOf(pack, c.SpellId) <= 10 || pack.BossSpells.Any(b => b.Id == c.SpellId)));
        // Refilled like the player's cap: the deck is not left tiny (at least FullEnough counting all surviving cards).
        Assert.True(DeckRules.Count(capped, false) >= DeckRules.FullEnough);

        // CONTROL 1: a cap at or above every card leaves the deck exactly as authored (same object).
        Assert.Same(deck, DeckRules.CapCharacterDeck(pack, deck, 40));
        // CONTROL 2: a cap that would leave no non-boss card still returns a whole deck (never an empty one): here cap 1 drops low/mid/high, keeps none/doom only -> not empty, kept.
        Assert.NotEmpty(DeckRules.CapCharacterDeck(pack, deck, 1).Cards);
    }

    [Fact]
    public void CapCharacterDeck_WhenNothingAtOrBelowTheCap_ReturnsTheDeckWhole()
    {
        var pack = new ContentPack("t", "t", ContentPack.OriginalAuthored, Array.Empty<School>(), new[] { Fx.S("death.big", "death", 50) });
        var deck = new Deck("deck.rogue.y", "Y", "death", new[] { new DeckCard("death.big", 3) }) { MaxCards = 60, MaxCopies = 4, MaxSchoolCopies = 6, MaxTreasure = 25 };
        Assert.Same(deck, DeckRules.CapCharacterDeck(pack, deck, 5));   // nothing at or below 5: the whole deck, not an empty one
    }

    // ---- the integration: real enemies in a run ----

    [Fact]
    public void PveEnemyDecks_HoldNoCardAboveTheNodeLevel_AndTheCapActuallyBit()
    {
        var arc = Arcs.For(1);
        int enemiesChecked = 0, authoredAboveSeen = 0;
        // Every node level the map uses above row 1 (rows 2..15): rising from 4 to the boss-min.
        foreach (int row in Enumerable.Range(2, 14))
        {
            int level = MapMaker.LevelOf(arc, row);
            for (int seed = 1; seed <= 40; seed++)
            {
                var rd = RunDuels.Duel(RunAt(level, seed), Fx.Node(level, EventKind.Duel, row), Pack);
                var built = Build(rd);
                for (int i = 0; i < rd.Plan.SideB.Count; i++)
                {
                    string charId = rd.Plan.SideB[i].Character!;
                    var enemy = built.State.TeamB[i];
                    enemiesChecked++;
                    // Built deck: no card above the node level (a card with no level box, and the boss's own spells, are allowed through). A pick marked lastRows on the
                    // last rows keeps its own level (Tin-Foil Knight, 45 to 50, on arc 1's rows of levels 39 to 42; ruling item 6 of 2026-12-20): no card above THAT.
                    int cap = Pack.CharacterById(charId).Roguelike is { LastRows: true } && RunEnemies.OnTheLastRows(1, level) ? Pack.CharacterById(charId).Build.Level : level;
                    foreach (var card in enemy.Deck!.Cards)
                    {
                        int? lv = LevelOf(Pack, card.SpellId);
                        bool bossSpell = Pack.BossSpells.Any(b => b.Id == card.SpellId);
                        Assert.True(lv is null || lv <= cap || bossSpell, $"{charId} at node {level} holds {card.SpellId} (level {lv})");
                    }
                    // Did the cap bite for this character? Its authored deck had at least one card above the node level.
                    if (Pack.CharacterById(charId).Build.Deck!.Cards.Any(c => LevelOf(Pack, c.SpellId) is int l && l > level)) authoredAboveSeen++;
                }
            }
        }
        Assert.True(enemiesChecked > 500);
        Assert.True(authoredAboveSeen > 0, "the cap never had anything to remove: the test is vacuous");
    }

    [Fact]
    public void Row1Enemy_IsExempt_ItsBuiltDeckEqualsTheAuthoredDeck()
    {
        for (int seed = 1; seed <= 20; seed++)
        {
            var run = Runs.New(seed, "fire", 1, Pack);
            var node = run.Map.Nodes.First(n => n.Row == 1);
            var rd = RunDuels.Duel(run, node, Pack);
            var enemy = Build(rd).State.TeamB[0];
            string charId = rd.Plan.SideB[0].Character!;
            // No cap asked for on a row-1 seat.
            Assert.Null(rd.Plan.SideB[0].CardLevelCap);
            // The built main deck is exactly the authored deck (every card and its copies), uncapped.
            var authored = Pack.CharacterById(charId).Build.Deck!.Cards.OrderBy(c => c.SpellId).Select(c => $"{c.SpellId}x{c.Copies}");
            var builtCards = enemy.Deck!.Cards.OrderBy(c => c.SpellId).Select(c => $"{c.SpellId}x{c.Copies}");
            Assert.Equal(authored, builtCards);
        }
    }

    [Fact]
    public void TheBoss_KeepsItsDeck_CapAtItsOwnLevelDropsNothing()
    {
        var rd = RunDuels.Duel(RunAt(45), Fx.Node(45, EventKind.Boss, 99), Pack);
        Assert.Equal(45, rd.Plan.SideB[0].CardLevelCap);            // the cap is the node level
        var built = Build(rd);
        var grimble = built.State.TeamB[0];
        // Grimble is level 45 and its authored deck is all at or below 45, so nothing is dropped: the built deck matches the authored one card for card.
        var authored = Pack.CharacterById("rogue.grimble-drudge").Build.Deck!.Cards.OrderBy(c => c.SpellId).Select(c => $"{c.SpellId}x{c.Copies}");
        Assert.Equal(authored, grimble.Deck!.Cards.OrderBy(c => c.SpellId).Select(c => $"{c.SpellId}x{c.Copies}"));
    }
}
