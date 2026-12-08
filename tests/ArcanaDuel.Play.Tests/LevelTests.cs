using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Tests;

/// <summary>Duels at the level the player picked: what the wizards have, which cards they may use, and that every level can be played.</summary>
public sealed class LevelTests
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private static IEnumerable<int> All => Enumerable.Range(1, 18).Select(n => n * 10);

    private static DuelSetup.Built Build(DuelPlan plan) => DuelSetup.Build(Pack, plan, new Seat(0, 0), _ => new GreedyAiController(Array.Empty<Spell>()));

    private static int Cards(Combatant c) => c.Cards!.MainCount + c.Cards.Hand.Count;

    [Theory]
    [InlineData(-5, 10)]
    [InlineData(14, 10)]
    [InlineData(15, 20)]
    [InlineData(50, 50)]
    [InlineData(176, 180)]
    [InlineData(int.MaxValue, 180)]
    public void Any_number_becomes_the_nearest_level(int asked, int level) => Assert.Equal(level, WizardLevels.Fit(asked));

    [Fact]
    public void Health_and_power_pips_are_those_of_the_level_chart_and_never_fall()
    {
        // Rows of the wiki's chart: Fire, Ice, Storm, Myth, Life, Death, Balance.
        int[] Row(int level) => new[] { "fire", "ice", "storm", "myth", "life", "death", "balance" }.Select(s => WizardLevels.Health(s, level)).ToArray();
        Assert.Equal(new[] { 613, 779, 553, 631, 738, 692, 731 }, Row(10));
        Assert.Equal(new[] { 2720, 3581, 2133, 2597, 3167, 3124, 3203 }, Row(100));
        Assert.Equal(new[] { 4557, 5982, 3625, 4404, 5697, 5257, 5407 }, Row(180));
        Assert.Equal(new[] { 0.10, 0.18, 0.25, 0.33, 0.40, 0.40, 0.40 }, new[] { 10, 20, 30, 40, 50, 60, 180 }.Select(WizardLevels.PowerPipChance));
        foreach (var (low, high) in All.Zip(All.Skip(1)))
            Assert.All(Row(low).Zip(Row(high)), p => Assert.True(p.First < p.Second, $"{low} to {high}"));

        // Level 50 is what every duel had before: the wizards of the card file.
        foreach (var c in Pack.Characters.Where(c => c.Build.Level == 50))
            Assert.Equal((c.Build.BaseMaxHealth, c.Build.BasePowerPipChance), (WizardLevels.Health(c.Build.SchoolId, 50), WizardLevels.PowerPipChance(50)));
    }

    [Fact]
    public void Every_wizard_in_the_duel_has_the_level_that_was_picked()
    {
        foreach (int level in new[] { 10, 50, 120 })
        {
            var built = Build(DuelSetup.PlanFor(Pack, new DuelChoices { Seed = 3, SideSize = 4, Level = level }));
            foreach (var c in built.State.TeamA.Concat(built.State.TeamB))
            {
                Assert.Equal(level, built.Seats.LevelOf(c));
                Assert.Equal(WizardLevels.Health(c.SchoolId, level), c.MaxHealth);
                Assert.Equal(WizardLevels.PowerPipChance(level), c.PowerPipChance);
            }
        }
    }

    [Fact]
    public void A_card_comes_into_PvP_with_its_level_and_is_always_there_in_PvE()
    {
        var deck = DeckRules.New("own.1", "Two", "fire") with
        {
            Cards = new[] { new DeckCard("fire.spark", 4), new DeckCard("star.bubble-wrap", 4) },       // Bubble Wrap: level 110
        };
        int Left(DuelFormat format, int level)
        {
            var seat = new SeatPlan("fire") { Deck = deck };
            var built = Build(new DuelPlan(format, 1, new[] { seat }, new[] { seat }) { Level = level });
            new DuelEngine(new SeededRandom(1)).Run(built.State, built.Controllers, 1, format, 0);
            var me = built.State.TeamA[0].Cards!;
            return me.MainCount + me.Hand.Count + me.DiscardPile.Count;
        }
        Assert.Equal((4, 8, 8), (Left(DuelFormat.PvPAlternating, 100), Left(DuelFormat.PvPAlternating, 110), Left(DuelFormat.PvE, 10)));
    }

    [Fact]
    public void At_every_level_every_school_has_random_decks_that_can_be_played()
    {
        foreach (int level in All)
            foreach (string school in DuelSetup.Schools)
                foreach (var format in new[] { DuelFormat.PvE, DuelFormat.PvPAlternating })
                    foreach (var (side, enemies) in new[] { (1, 1), (1, 4), (4, 1), (4, 4) })
                    {
                        var pool = DeckRules.RandomPool(Pack, school, format, level, side, enemies, Array.Empty<Deck>());
                        Assert.True(pool.Count > 0, $"{school} {format} {level}");
                        foreach (var deck in pool.Select(d => DeckRules.FillUp(Pack, d, format, level)))
                        {
                            int cards = deck.Cards.Where(c => DeckRules.IsAllowed(Pack.Spell(c.SpellId), format, level)).Sum(c => c.Copies);
                            Assert.True(cards >= DeckRules.FullEnough - 1, $"{deck.Name} {format} {level}: {cards} cards");
                            Assert.True(DeckRules.IsFine(Pack, deck), deck.Name);
                        }
                    }
    }

    [Fact]
    public void Only_ready_made_decks_are_filled_up()
    {
        var ready = DeckRules.Ready(Pack, "ice")[0];
        Assert.Same(ready, DeckRules.FillUp(Pack, ready, DuelFormat.PvE, 10));
        var full = DeckRules.FillUp(Pack, ready, DuelFormat.PvPAlternating, 10);
        Assert.InRange(DeckRules.Count(full, false), DeckRules.FullEnough, DeckRules.MaxCards);
        Assert.All(full.Cards, c => Assert.Contains(ready.Cards, r => r.SpellId == c.SpellId));
        var own = ready with { Id = "own.1" };
        Assert.Same(own, DeckRules.FillUp(Pack, own, DuelFormat.PvPAlternating, 10));
        Assert.Same(own, DeckRules.FillUp(Pack, own, DuelFormat.PvE, 180));
    }

    [Fact]
    public void Ready_made_decks_grow_with_the_health_above_level_50()
    {
        int Attacks(Deck d) => d.Cards.Where(c => Pack.Spell(c.SpellId).IsDamaging).Sum(c => c.Copies);
        foreach (string school in DuelSetup.Schools)
            foreach (var deck in DeckRules.Ready(Pack, school))
            {
                Assert.Same(deck, DeckRules.FillUp(Pack, deck, DuelFormat.PvE, 50));
                var (mid, high) = (DeckRules.FillUp(Pack, deck, DuelFormat.PvE, 100), DeckRules.FillUp(Pack, deck, DuelFormat.PvE, 180));
                Assert.True(Attacks(deck) < Attacks(mid) && Attacks(mid) <= Attacks(high), deck.Name);
                Assert.True(DeckRules.Count(deck, false) < DeckRules.Count(mid, false), deck.Name);
                Assert.True(DeckRules.IsFine(Pack, high), deck.Name);
            }
    }

    [Theory]
    [InlineData(10)]
    [InlineData(30)]
    [InlineData(100)]
    [InlineData(180)]
    public void Whole_duels_at_other_levels_come_to_an_end(int level)
    {
        int duels = 0, endless = 0;
        foreach (var format in new[] { DuelFormat.PvE, DuelFormat.PvPAlternating })
            for (int seed = 0; seed < 12; seed++)
            {
                var built = DuelSetup.Build(Pack, DuelSetup.PlanFor(Pack, new DuelChoices { Seed = seed, SideSize = 1 + seed % 4, Format = format, Level = level }),
                    new Seat(0, 0), _ => new DuelistAiController(Array.Empty<Spell>()));
                var end = new DuelEngine(new SeededRandom(seed)).Run(built.State, built.Controllers, 200, format, built.StartingTeam);
                Assert.True(end.Rounds > 1, $"{format} seed {seed}");
                duels++;
                if (end.Rounds >= 200) endless++;
            }
        // Now and then two healers cannot finish each other, at level 50 too. The game calls that a draw.
        Assert.True(endless * 12 <= duels, $"{endless} of {duels} duels never ended");
    }

    [Fact]
    public void A_deck_with_too_few_cards_for_the_level_says_so()
    {
        string folder = Path.Combine(Path.GetTempPath(), "wizardsduel-level-" + Guid.NewGuid().ToString("N"));
        try
        {
            var book = new DeckBook(Pack, folder, "Tester");
            Assert.All(DuelSetup.Schools, s => Assert.Null(book.Problem(s, DuelFormat.PvPAlternating, 10)));       // a new player has a good deck everywhere
            var deck = book.Create("fire", "High");
            foreach (var (id, n) in new[] { ("star.bubble-wrap", 4), ("star.bigger-loudspeaker", 4), ("fire.spark", 2) })
                for (int i = 0; i < n; i++) deck = DeckRules.Add(deck, Pack.Spell(id), false);
            book.Update(deck);
            book.Choose(deck);
            Assert.Contains("level 100", book.Problem("fire", DuelFormat.PvPAlternating, 100));
            Assert.Null(book.Problem("fire", DuelFormat.PvPAlternating, 110));
            Assert.Null(book.Problem("fire", DuelFormat.PvE, 10));
            Assert.Null(book.Problem(null, DuelFormat.PvPAlternating, 10));
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }
    }
}
