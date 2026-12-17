using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Tests;

/// <summary>What a deck may hold, the ready-made decks, a player's own decks and their file, and that a duel is played with the right cards.</summary>
public sealed class DeckTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "wizardsduel-decks-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true); }

    private static ContentPack Pack => SampleContent.StarterPack;
    private DeckBook Book(string player = "RoosterCat") => new(Pack, _folder, player);
    private static Spell Card(string id) => Pack.Spell(id);
    private static Spell[] Plain(string school) => Pack.Spells.Where(s => s.SchoolId == school && s.MaxCopies is null).ToArray();
    private static Deck Filled(string school, int cards, int treasure = 0)
    {
        var deck = DeckRules.New("own.1", "Test", school);
        foreach (var s in Plain(school))
        {
            while (DeckRules.Count(deck, false) < cards && DeckRules.WhyNotAdd(deck, s, false) is null) deck = DeckRules.Add(deck, s, false);
            while (DeckRules.Count(deck, true) < treasure) deck = DeckRules.Add(deck, s, true);
        }
        return deck;
    }

    // ---- the limits ----

    [Fact]
    public void Six_of_a_card_of_the_own_school_four_of_another_and_one_where_the_card_says_so()
    {
        var (own, other, single) = (Card("fire.ember-plume"), Card("ice.rimeball-lob"), Card("balance.tally-reset"));
        foreach (var (spell, most) in new[] { (own, 6), (other, 4), (single, 1) })
        {
            var deck = DeckRules.New("own.1", "Test", "fire");
            for (int i = 0; i < most; i++)
            {
                Assert.Null(DeckRules.WhyNotAdd(deck, spell, false));
                deck = DeckRules.Add(deck, spell, false);
            }
            Assert.NotNull(DeckRules.WhyNotAdd(deck, spell, false));
            Assert.Same(deck, DeckRules.Add(deck, spell, false));
            Assert.Equal(most, DeckRules.Copies(deck, spell.Id, false));
            Assert.Equal(most, DeckRules.CopyLimit(deck, spell));
            Assert.Null(DeckRules.WhyNotAdd(deck, spell, true));       // the treasure cards have no such limit
        }
    }

    [Fact]
    public void Sixty_cards_and_twenty_five_treasure_cards()
    {
        var deck = Filled("fire", 60, 25);
        Assert.Equal((60, 25), (DeckRules.Count(deck, false), DeckRules.Count(deck, true)));
        Assert.True(DeckRules.IsFine(Pack, deck));
        var one = Card("storm.squall-ray");
        Assert.Contains("60", DeckRules.WhyNotAdd(deck, one, false));
        Assert.Contains("25", DeckRules.WhyNotAdd(deck, one, true));
        deck = DeckRules.Remove(deck, deck.Cards[0].SpellId, false);
        Assert.Null(DeckRules.WhyNotAdd(deck, one, false));
        Assert.NotNull(DeckRules.WhyNotAdd(deck, one, true));
    }

    [Fact]
    public void Taking_the_last_copy_out_takes_the_card_out()
    {
        var deck = DeckRules.New("own.1", "Test", "fire");
        var card = Card("fire.ember-plume");
        Assert.Same(deck, DeckRules.Remove(deck, card.Id, false));
        deck = DeckRules.Add(DeckRules.Add(deck, card, false), card, true);
        deck = DeckRules.Remove(deck, card.Id, false);
        Assert.Empty(deck.Cards);
        Assert.Equal(1, DeckRules.Copies(deck, card.Id, true));
    }

    [Theory]
    [InlineData("  Big \t red  deck ", "Big red deck")]
    [InlineData("12345678901234567890123 5678", "12345678901234567890123")]
    [InlineData(" \n ", null)]
    [InlineData(null, null)]
    public void Names(string? typed, string? kept) => Assert.Equal(kept, DeckRules.CleanName(typed));

    [Fact]
    public void Tidy_takes_out_what_is_not_allowed_and_IsFine_says_no()
    {
        var bad = DeckRules.New("own.1", " Mine ", "fire") with
        {
            Cards = new[]
            {
                new DeckCard("fire.ember-plume", 9), new DeckCard("ice.rimeball-lob", 9), new DeckCard("no.such-card", 2),
                new DeckCard("balance.tally-reset", 3), new DeckCard("fire.spark", -4), new DeckCard("fire.ember-plume", 1),
            },
            SideCards = new[] { new DeckCard("fire.spark", 999999999) },
        };
        Assert.False(DeckRules.IsFine(Pack, bad));
        var tidy = DeckRules.Tidy(Pack, bad)!;
        Assert.Equal(new[] { ("fire.ember-plume", 6), ("ice.rimeball-lob", 4), ("balance.tally-reset", 1) }, tidy.Cards.Select(c => (c.SpellId, c.Copies)));
        Assert.Equal(25, DeckRules.Count(tidy, true));
        Assert.Equal("Mine", tidy.Name);
        Assert.True(DeckRules.IsFine(Pack, tidy));

        Assert.False(DeckRules.IsFine(Pack, null));
        Assert.Null(DeckRules.Tidy(Pack, tidy with { School = "cheese" }));
        Assert.Null(DeckRules.Tidy(Pack, tidy with { Name = "  " }));
        Assert.Null(DeckRules.Tidy(Pack, tidy with { Cards = null! }));
        Assert.False(DeckRules.IsFine(Pack, tidy with { Cards = new DeckCard[] { null! } }));
    }

    // ---- the ready-made decks ----

    [Fact]
    public void Every_school_has_ten_ready_made_decks_that_keep_to_the_rules()
    {
        foreach (string school in DuelSetup.Schools)
        {
            var decks = DeckRules.Ready(Pack, school);
            Assert.Equal(10, decks.Count);
            Assert.Equal(10, decks.Select(d => d.Name).Distinct().Count());
            foreach (var d in decks)
            {
                Assert.True(DeckRules.IsFine(Pack, d), d.Name);
                Assert.True(d.Cards.Where(c => Pack.Spell(c.SpellId).IsDamaging).Sum(c => c.Copies) >= 8, $"{d.Name} has attacks");
            }
            Assert.All(decks.Skip(1), d => Assert.False(string.IsNullOrWhiteSpace(d.About)));
            Assert.True(DeckRules.Ready(Pack, school, DuelFormat.PvPAlternating, 50).Count >= 1, $"{school} in PvP");
            Assert.Equal(1, decks.Count(d => DeckRules.HitsEverybody(Pack, d)));

            // The last one is made for versions: most of its attacks are a B or C, every card may be used in PvP at level 50, and it brings no minion.
            var versions = decks[^1].Cards.Where(c => Pack.Spell(c.SpellId).Version is not null).ToArray();
            Assert.True(versions.Length >= 5, $"{decks[^1].Name}: {versions.Length} versions");
            Assert.DoesNotContain(decks.SkipLast(1), d => d.Cards.Any(c => Pack.Spell(c.SpellId).Version is not null));
            Assert.Null(DeckRules.LeftOutInPvP(Pack, decks[^1], 50));
            Assert.False(DeckRules.BringsMinions(Pack, decks[^1]));
            decks = decks.Take(9).ToArray();

            // The one before it is made for shadow pips: every fusion it can make needs one, and a computer wizard gets it from level 140 on in PvP.
            Assert.Contains(Pack.FusionsOf(school), f => f.ShadowPips > 0 && DeckRules.Fusions(decks[^1], f) >= 3);
            Assert.Equal(new[] { decks[^1].Id }, decks.Where(d => d.Cards.Any(c => Pack.Spell(c.SpellId).SchoolId == "shadow")).Select(d => d.Id));
            Assert.Contains(decks[^1], DeckRules.Ready(Pack, school, DuelFormat.PvPAlternating, 140));
            Assert.DoesNotContain(decks[^1], DeckRules.Ready(Pack, school, DuelFormat.PvPAlternating, 90));
            Assert.Contains(decks[^1], DeckRules.Ready(Pack, school, DuelFormat.PvE, 50));
            decks = decks.Take(8).ToArray();

            // The one before it is made for picking several enemies. Those cards start at PvP level 118 or 120, so no computer wizard gets it below that.
            Assert.Contains(decks[^1].Cards, c => c.Copies == 6 && Pack.Spell(c.SpellId).Mode == TargetMode.SelectedEnemies);
            Assert.Contains(decks[^1], DeckRules.Ready(Pack, school, DuelFormat.PvPAlternating, 120));
            Assert.DoesNotContain(decks[^1], DeckRules.Ready(Pack, school, DuelFormat.PvPAlternating, 110));
            Assert.Contains(decks[^1], DeckRules.Ready(Pack, school, DuelFormat.PvE, 50));

            // The one before it is made for minions, and is the only one with them.
            Assert.Equal(new[] { decks[^2].Id }, decks.Where(d => DeckRules.BringsMinions(Pack, d)).Select(d => d.Id));
            Assert.Null(DeckRules.LeftOutInPvP(Pack, decks[^2], 50));

            // The third from the end is made for fusing: with at least three of two cards that go together, and every card may be used in PvP at level 50.
            var fusing = decks[^3];
            Assert.Null(DeckRules.LeftOutInPvP(Pack, fusing, 50));
            Assert.Contains(Pack.FusionsOf(school), f => DeckRules.Fusions(fusing, f) >= 3 && DeckRules.IsAllowed(f, DuelFormat.PvPAlternating, 50));

            // One of them shows what enchants are for, and every one in it has at least two cards it fits on.
            var sunny = Assert.Single(decks, d => d.Cards.Any(c => Pack.Spell(c.SpellId).IsEnchant));
            foreach (var enchant in sunny.Cards.Select(c => Pack.Spell(c.SpellId)).Where(s => s.IsEnchant))
                Assert.True(sunny.Cards.Where(c => ((EnchantEffect)enchant.Effects[0]).On(Pack.Spell(c.SpellId)) is not null).Sum(c => c.Copies) >= 2, $"{sunny.Name}: {enchant.Name}");
        }
    }

    [Fact]
    public void Cards_above_level_50_are_left_out_in_PvP_only()
    {
        foreach (var (level, ok) in new[] { (51, false), (50, true), (0, true) })
        {
            var s = Kit.Attack("x", "X", "fire", 1, 1, 2) with { PvPLevel = level == 0 ? null : level };
            Assert.Equal(ok, DeckRules.IsAllowed(s, DuelFormat.PvPAlternating, 50));
            Assert.True(DeckRules.IsAllowed(s, DuelFormat.PvE, 50));
        }
    }

    // ---- a player's decks ----

    [Fact]
    public void Own_decks_are_there_again_and_belong_to_the_player_in_any_case()
    {
        var book = Book();
        Assert.Equal(Pack.Decks.First(d => d.Id.StartsWith("deck.wizard-fire")).Id, book.Chosen("fire").Id);
        var deck = book.Create("fire", "Hot stuff");
        book.Update(DeckRules.Add(DeckRules.Add(deck, Card("fire.ember-plume"), false), Card("ice.rimeball-lob"), true));
        book.Choose(deck);
        Assert.True(book.IsSaved);

        var again = Book("ROOSTERCAT");
        var back = Assert.Single(again.Own("fire"));
        Assert.Equal("Hot stuff", back.Name);
        Assert.Equal(("fire.ember-plume", "ice.rimeball-lob"), (back.Cards.Single().SpellId, back.SideCards.Single().SpellId));
        Assert.Equal(back.Id, again.Chosen("fire").Id);
        Assert.Equal(back.Id, again.ChosenDecks["fire"].Id);
        Assert.Equal(7, again.ChosenDecks.Count);
        Assert.Empty(again.Own("ice"));
        Assert.Empty(Book("Ben").Own("fire"));                 // control: somebody else has none
    }

    [Fact]
    public void A_copy_is_a_deck_of_its_own_with_a_free_name()
    {
        var book = Book();
        var ready = book.Ready("ice")[1];
        var one = book.Copy(ready);
        var two = book.Copy(one);
        Assert.Equal(($"{ready.Name} 2", $"{ready.Name} 2 2"), (one.Name, two.Name));
        Assert.Equal(ready.Cards, one.Cards);
        Assert.True(book.IsOwn(one));
        Assert.False(book.IsOwn(ready));
        Assert.Equal(3, new[] { ready.Id, one.Id, two.Id }.Distinct().Count());
        book.Update(DeckRules.Remove(one, one.Cards[0].SpellId, false));
        Assert.Equal(ready.Cards, book.Own("ice").Single(d => d.Id == two.Id).Cards);
        Assert.Throws<ArgumentException>(() => book.Update(ready));

        string longName = new('x', DeckRules.MaxNameLength);
        Assert.Equal(longName, book.Create("ice", longName).Name);
        Assert.Equal(longName[..^2] + " 2", book.Create("ice", longName).Name);
    }

    [Fact]
    public void After_deleting_the_picked_deck_the_first_ready_made_one_is_played_again()
    {
        var book = Book();
        var deck = book.Create("myth", "Gone soon");
        book.Choose(deck);
        book.Delete(deck);
        Assert.Empty(Book().Own("myth"));
        var next = book.Create("myth", "New");
        Assert.Equal(deck.Id, next.Id);                        // the id is free again, but nobody picked the new one
        Assert.Equal(book.Ready("myth")[0].Id, book.Chosen("myth").Id);
    }

    [Theory]
    [InlineData("not json at all")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("{\"decks\":5}")]
    public void A_broken_file_is_put_aside_and_kept(string text)
    {
        Directory.CreateDirectory(_folder);
        string path = Path.Combine(_folder, "decks-roostercat.json");
        File.WriteAllText(path, text);
        var book = Book();
        Assert.Empty(book.Own("fire"));
        book.Create("fire", "New");
        Assert.Single(Book().Own("fire"));
        Assert.Equal(text, File.ReadAllText(Assert.Single(Directory.GetFiles(_folder, "*.broken-*"))));
    }

    [Fact]
    public void A_file_that_is_in_use_is_never_written_over()
    {
        Book().Create("fire", "Precious");
        string path = Path.Combine(_folder, "decks-roostercat.json");
        DeckBook book;
        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None)) book = Book();
        Assert.False(book.IsSaved);
        book.Create("fire", "Other");
        Assert.False(book.IsSaved);
        Assert.Equal("Precious", Assert.Single(Book().Own("fire")).Name);
    }

    [Fact]
    public void A_file_with_a_card_that_is_gone_loses_only_that_card()
    {
        Directory.CreateDirectory(_folder);
        var book = Book();
        book.Update(DeckRules.Add(DeckRules.Add(book.Create("fire", "Old"), Card("fire.ember-plume"), false), Card("fire.spark"), false));
        string path = Path.Combine(_folder, "decks-roostercat.json");
        File.WriteAllText(path, File.ReadAllText(path).Replace("fire.spark", "fire.was-removed"));
        Assert.Equal("fire.ember-plume", Assert.Single(Book().Own("fire").Single().Cards).SpellId);
    }

    [Fact]
    public void An_older_game_keeps_what_a_newer_one_saved_in_decks_it_does_not_change()
    {
        // Every version of the game uses the same files, so this file can come from a later version: a card, a school and a field this one lacks.
        Directory.CreateDirectory(_folder);
        string path = Path.Combine(_folder, "decks-roostercat.json");
        File.WriteAllText(path, """
            {"decks":[
              {"id":"own.1","name":"Newer","school":"fire","cards":[{"spellId":"fire.from-later","copies":2},{"spellId":"fire.spark","copies":1}],"sideCards":[],"later":7},
              {"id":"own.2","name":"Stars","school":"school-from-later","cards":[],"sideCards":[]},
              {"id":"own.3","name":"Changed","school":"fire","cards":[{"spellId":"fire.from-later","copies":2},{"spellId":"fire.spark","copies":1}],"sideCards":[]}
            ],"chosen":{}}
            """);
        var book = Book();
        Assert.Equal(new[] { "Newer", "Changed" }, book.Own("fire").Select(d => d.Name));
        Assert.Equal("fire.spark", Assert.Single(book.Own("fire")[0].Cards).SpellId);          // this version cannot play the other card
        book.Choose(book.Own("fire")[0]);
        book.Update(DeckRules.Add(book.Own("fire")[1], Card("fire.spark"), false));
        Assert.Equal("own.4", book.Create("ice", "Own id").Id);                                // own.2 is taken, though it is not shown

        using var file = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
        var decks = file.RootElement.GetProperty("decks").EnumerateArray().ToDictionary(d => d.GetProperty("id").GetString()!);
        Assert.Equal(new[] { "own.1", "own.2", "own.3", "own.4" }, decks.Keys.Order());
        Assert.Equal(7, decks["own.1"].GetProperty("later").GetInt32());
        Assert.Equal(2, decks["own.1"].GetProperty("cards").GetArrayLength());
        Assert.Equal("school-from-later", decks["own.2"].GetProperty("school").GetString());
        Assert.Equal(1, decks["own.3"].GetProperty("cards").GetArrayLength());                 // control: a changed deck is written as it is now
        Assert.Equal(2, Book().Own("fire").Single(d => d.Name == "Changed").Cards.Single().Copies);
    }

    [Fact]
    public void A_deck_says_which_cards_PvP_leaves_out_and_why()
    {
        var deck = DeckRules.New("own.1", "Mine", "balance") with
        {
            Cards = new[] { new DeckCard("balance.equinox-flare", 1), new DeckCard("balance.three-headed-argument", 1), new DeckCard("star.bubble-wrap", 1), new DeckCard("star.bigger-loudspeaker", 1), new DeckCard("fire.spark", 1) },
        };
        Assert.Equal("Not allowed in PvP: Equinox Flare. Too high for level 50: Bubble Wrap (level 110), Bigger Loudspeaker (level 110). A PvP duel leaves them out.",
            DeckRules.LeftOutInPvP(Pack, deck, 50));
        Assert.Equal("Not allowed in PvP: Equinox Flare. A PvP duel leaves them out.", DeckRules.LeftOutInPvP(Pack, deck, 110));
        Assert.Null(DeckRules.LeftOutInPvP(Pack, deck with { Cards = new[] { new DeckCard("fire.spark", 1) } }, 50));
    }

    // ---- in a duel ----

    private static DuelSetup.Built Build(DuelPlan plan) => DuelSetup.Build(Pack, plan, new Seat(0, 0), _ => new GreedyAiController(Array.Empty<Spell>()));

    [Fact]
    public void A_person_plays_the_deck_they_picked()
    {
        var deck = DeckRules.New("own.1", "Only plumes", "fire") with { Cards = new[] { new DeckCard("fire.ember-plume", 6) } };
        var choices = new DuelChoices { Format = DuelFormat.PvE, PlayerSchool = "fire", Seed = 4, Decks = new Dictionary<string, Deck> { ["fire"] = deck } };
        var me = Build(DuelSetup.PlanFor(Pack, choices)).State.TeamA[0];
        Assert.Equal((6, 0), (me.Cards!.MainCount + me.Cards.Hand.Count, me.Cards.SideCount));
    }

    private static Deck Home(string id, string school, int copies = 6, string? second = null)
    {
        var attack = Pack.Spells.First(s => s.SchoolId == school && s is { IsDamaging: true, MaxCopies: null } && s.AllowedInPvE && DeckRules.IsAllowed(s, DuelFormat.PvPAlternating, 50));
        var other = Pack.Spells.First(s => s.SchoolId == school && s is { IsDamaging: false, MaxCopies: null } && s.AllowedInPvE && DeckRules.IsAllowed(s, DuelFormat.PvPAlternating, 50));
        return DeckRules.New(id, id, school) with { Cards = new[] { new DeckCard(second ?? attack.Id, copies), new DeckCard(other.Id, 1) } };
    }

    [Fact]
    public void A_random_wizard_gets_any_deck_ready_made_or_home_made()
    {
        var home = DuelSetup.Schools.SelectMany(s => new[] { Home($"own.{s}", s), Home($"own.{s}-begun", s, copies: 5) })
            .Append(DeckRules.New("own.empty", "Empty", "fire")).ToArray();
        var chosen = DuelSetup.Schools.ToDictionary(s => s, s => DeckRules.Ready(Pack, s)[0]);
        var drawn = new Dictionary<string, HashSet<string>> { ["me"] = new(), ["mate"] = new(), ["enemy"] = new() };
        for (int seed = 0; seed < 900; seed++)
        {
            var choices = new DuelChoices { Seed = seed, SideSize = 2, Decks = chosen, HomeMade = home };
            var plan = DuelSetup.PlanFor(Pack, choices);
            Assert.All(plan.SideA.Concat(plan.SideB), s => Assert.Equal(s.School, s.Deck!.School));
            drawn["me"].Add(plan.SideA[0].Deck!.Id);
            drawn["mate"].Add(plan.SideA[1].Deck!.Id);
            drawn["enemy"].Add(plan.SideB[0].Deck!.Id);
            Assert.Equal(plan.SideB.Select(s => s.Deck!.Id), DuelSetup.PlanFor(Pack, choices).SideB.Select(s => s.Deck!.Id));
        }
        // Everything that can be played comes up for each of them; a deck with 6 cards and an empty one never do.
        var all = DuelSetup.Schools.SelectMany(s => DeckRules.Ready(Pack, s, DuelFormat.PvE, 50).Select(d => d.Id).Append($"own.{s}")).Order().ToArray();
        Assert.All(drawn.Values, ids => Assert.Equal(all, ids.Order()));
    }

    [Fact]
    public void A_picked_school_keeps_the_picked_deck_and_the_enemy_school_that_was_picked_gets_a_random_one()
    {
        var home = new[] { Home("own.1", "fire"), Home("own.2", "ice") };
        var picked = DeckRules.Ready(Pack, "fire")[1];
        var enemy = new HashSet<string>();
        for (int seed = 0; seed < 200; seed++)
        {
            var plan = DuelSetup.PlanFor(Pack, new DuelChoices
            {
                Seed = seed, PlayerSchool = "fire", OpponentSchool = "ice", HomeMade = home, Decks = new Dictionary<string, Deck> { ["fire"] = picked },
            });
            Assert.Equal(picked.Id, plan.SideA[0].Deck!.Id);
            enemy.Add(plan.SideB[0].Deck!.Id);
        }
        Assert.Equal(DeckRules.RandomPool(Pack, "ice", DuelFormat.PvE, 50, 1, 1, home).Select(d => d.Id).Order(), enemy.Order());
        Assert.Contains("own.2", enemy);
    }

    [Fact]
    public void A_computer_wizard_set_before_the_duel_gets_its_school_deck_and_play_and_the_others_stay_as_the_seed_gives()
    {
        // User, 2026-12-05, item 7. Control: the same seed without the picks.
        var deck = DeckRules.Ready(Pack, "death")[0];
        var plain = new DuelChoices { Seed = 41, SideSize = 3, Difficulty = Difficulty.Easy };
        var set = plain with
        {
            Computers = new[]
            {
                new ComputerPick(new Seat(0, 1), School: "life"),
                new ComputerPick(new Seat(1, 2), School: "death", Deck: deck, Difficulty: Difficulty.Medium),
                new ComputerPick(new Seat(1, 1), School: "fire", Deck: deck),        // a deck of another school is not used
                new ComputerPick(new Seat(0, 0), School: "storm"),                   // the player's own place is not the computer's
            },
        };
        var (before, after) = (DuelSetup.PlanFor(Pack, plain), DuelSetup.PlanFor(Pack, set));
        Assert.Equal("life", after.SideA[1].School);
        Assert.Equal(before.SideA[0].School, after.SideA[0].School);
        Assert.Equal(before.SideA[2], after.SideA[2]);
        Assert.Equal(before.SideB[0], after.SideB[0]);
        Assert.Equal(("death", deck.Id, Difficulty.Medium), (after.SideB[2].School, after.SideB[2].Deck!.Id, after.SideB[2].Difficulty));
        Assert.Equal("fire", after.SideB[1].School);
        Assert.Equal("fire", after.SideB[1].Deck!.School);
        Assert.Equal(Difficulty.Easy, after.SideB[1].Difficulty);
    }

    [Fact]
    public void A_home_made_deck_counts_only_with_cards_for_this_kind_of_duel()
    {
        string pveOnly = Pack.Spells.First(s => s is { SchoolId: "fire", IsDamaging: true, AllowedInPvE: true, MaxCopies: null } && !DeckRules.IsAllowed(s, DuelFormat.PvPAlternating, 50)).Id;
        var deck = Home("own.1", "fire", second: pveOnly);
        Assert.Contains(deck, DeckRules.RandomPool(Pack, "fire", DuelFormat.PvE, 50, 1, 1, new[] { deck }));
        Assert.DoesNotContain(deck, DeckRules.RandomPool(Pack, "fire", DuelFormat.PvPAlternating, 50, 1, 1, new[] { deck }));
    }

    [Fact]
    public void Computer_wizards_draw_every_fitting_ready_made_deck_and_the_same_seed_the_same_one()
    {
        HashSet<int> Sizes(DuelFormat format, int side)
        {
            var found = new HashSet<int>();
            for (int seed = 0; seed < 60; seed++)
            {
                var seats = Enumerable.Range(0, side).Select(_ => new SeatPlan("storm")).ToArray();
                var plan = new DuelPlan(format, seed, seats, seats);
                int Size() => Build(plan).State.TeamB[0].Cards is var c ? c!.MainCount + c.Hand.Count : 0;
                Assert.Equal(Size(), Size());
                found.Add(Size());
            }
            return found;
        }
        var decks = DeckRules.Ready(Pack, "storm");
        int[] Of(IEnumerable<Deck> d) => d.Select(x => DeckRules.Count(x, false)).Distinct().Order().ToArray();
        Assert.Equal(Of(decks), Sizes(DuelFormat.PvE, 2).Order());
        Assert.Equal(Of(decks.Where(d => !DeckRules.HitsEverybody(Pack, d))), Sizes(DuelFormat.PvE, 1).Order());
        Assert.Equal(Of(DeckRules.Ready(Pack, "storm", DuelFormat.PvPAlternating, 50)), Sizes(DuelFormat.PvPAlternating, 3).Order());
    }

    /// <summary>Four wizards leave no place for a minion, so a deck that counts on them would be full of cards that do nothing.</summary>
    [Fact]
    public void Nobody_is_dealt_a_deck_for_minions_where_there_is_no_place_for_one()
    {
        foreach (string school in DuelSetup.Schools)
        {
            var with = DeckRules.RandomPool(Pack, school, DuelFormat.PvPAlternating, 50, 3, 4, Array.Empty<Deck>());
            var without = DeckRules.RandomPool(Pack, school, DuelFormat.PvPAlternating, 50, 4, 4, Array.Empty<Deck>());
            Assert.Equal(with.Where(d => !DeckRules.BringsMinions(Pack, d)).Select(d => d.Id), without.Select(d => d.Id));
            Assert.Single(with, d => DeckRules.BringsMinions(Pack, d));
            for (int seed = 0; seed < 25; seed++)
            {
                var seats = Enumerable.Range(0, 4).Select(_ => new SeatPlan(school)).ToArray();
                var plan = DuelSetup.DealRandomDecks(Pack, new DuelPlan(DuelFormat.PvPAlternating, seed, seats, seats), Array.Empty<Deck>(), _ => false);
                Assert.All(plan.SideA.Concat(plan.SideB), s => Assert.False(DeckRules.BringsMinions(Pack, s.Deck!)));
            }
        }
    }

    [Fact]
    public void Whole_duels_with_every_ready_made_deck_on_both_sides()
    {
        foreach (string school in DuelSetup.Schools)
            foreach (var deck in DeckRules.Ready(Pack, school))
                foreach (var format in new[] { DuelFormat.PvE, DuelFormat.PvPAlternating })
                {
                    var seat = new SeatPlan(school) { Deck = deck };
                    var built = Build(new DuelPlan(format, 11, new[] { seat, seat }, new[] { seat, seat }));
                    var end = new DuelEngine(new SeededRandom(11)).Run(built.State, built.Controllers, 80, format, 0);
                    Assert.True(end.Rounds > 1, $"{deck.Name} {format}");
                }
    }

    // ---- item 15 (BH): the deck's starting pip school ----

    [Fact]
    public void The_deck_s_chosen_first_pip_school_is_where_the_wizard_starts()
    {
        var fire = DeckRules.New("own.1", "Plumes", "fire") with { Cards = new[] { new DeckCard("fire.ember-plume", 6) } };
        Combatant Built(Deck d) => Build(new DuelPlan(DuelFormat.PvE, 3, new[] { new SeatPlan("fire") { Deck = d } }, new[] { new SeatPlan("ice") })).State.TeamA[0];
        Assert.Equal("fire", Built(fire).PipSchool);                                     // no choice: the auto rule keeps the own school
        Assert.Equal("ice", Built(fire with { FirstPipSchool = "ice" }).PipSchool);      // the player's choice is honoured
        Assert.Equal("fire", Built(fire with { FirstPipSchool = "notaschool" }).PipSchool);   // a bogus value falls back to the auto rule
    }

    [Fact]
    public void A_deck_keeps_its_first_pip_school_across_a_save_and_old_decks_read_without_it()
    {
        var book = Book();
        var made = book.Create("fire", "Mine");
        book.Update(made with { Cards = new[] { new DeckCard("fire.ember-plume", 6) }, FirstPipSchool = "ice" });
        Assert.Equal("ice", new DeckBook(Pack, _folder, "RoosterCat").Own("fire").Single().FirstPipSchool);
        // An older deck file with no field reads as null (System.Text.Json tolerates the missing property).
        Assert.Null(System.Text.Json.JsonSerializer.Deserialize<Deck>("""{"id":"x","name":"Old","school":"fire","cards":[]}""")!.FirstPipSchool);
    }
}
