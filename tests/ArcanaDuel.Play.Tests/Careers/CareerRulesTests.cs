using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Careers;
using ArcanaDuel.Play.Roguelike;
using Xunit;

namespace ArcanaDuel.Play.Tests.Careers;

public class CareerRulesTests
{
    private static readonly ContentPack Pack = SampleContent.StarterPack;

    private static Career New(string school = "fire", int seed = 7) => Career.New(new Guid(1, 2, 3, new byte[8]), seed, school, Pack);
    private static Career Cleared(params string[] places) => places.Aggregate(New(), (c, p) => c.With(p, PlaceState.New with { Level = 1, Cleared = true, Visit = 1 }));
    private static Career AtLevel(Career c, int level) => c with { Wizard = c.Wizard with { Level = level, Xp = 0, Health = WizardLevels.Exact(c.School, level).Health } };
    private static CoopPlayer Me(Career c, string name = "") => new(c.Wizard, name);
    private static CareerFight Fight(Career world, string place, CareerFightKind kind, int number, params Career[] friends) =>
        CareerDuels.Fight(world, friends.Prepend(world).Select((c, i) => Me(c, $"p{i}")).ToArray(), place, kind, number, Pack);

    /// <summary>Every fight of a place won, in order, at full health.</summary>
    private static Career Clear(Career c, string place)
    {
        c = CareerRules.Enter(c, place);
        var steps = Enumerable.Range(0, CareerLevels.SpotsOf(CareerMap.For(place).Kind)).Select(i => (CareerFightKind.Path, i))
            .Concat(Enumerable.Range(0, CareerLevels.DungeonRooms).Select(i => (CareerFightKind.Room, i))).Append((CareerFightKind.Boss, 0));
        foreach (var (kind, number) in steps)
        {
            Assert.Null(CareerRules.WhyNotFight(c, c.Level, place, kind, number));
            var fight = Fight(c, place, kind, number);
            c = CareerRules.After(CareerRules.Beat(CareerRules.Started(c), fight), fight, true, null, null, Pack).Career;
        }
        return CareerRules.ToSquare(c);
    }

    [Theory]
    [InlineData("toaster-peak"), InlineData("freezer-fjord")]
    [InlineData("arc-1", "toaster-peak", "freezer-fjord")]
    [InlineData("bathtub-bay", "arc-1"), InlineData("prop-attic", "arc-1")]
    [InlineData("rusty-fairground", "freezer-fjord", "prop-attic")]
    [InlineData("arc-2", "bathtub-bay", "prop-attic", "arc-1")]
    [InlineData("salad-garden", "arc-2"), InlineData("snoozing-hollow", "arc-2")]
    [InlineData("teapot-terrace", "bathtub-bay", "salad-garden")]
    [InlineData("arc-3", "salad-garden", "snoozing-hollow", "arc-2")]
    [InlineData("sandbox-desert", "arc-3")]
    [InlineData("crooked-fence-farm", "sandbox-desert", "snoozing-hollow")]
    [InlineData("hand-me-down-market", "sandbox-desert", "toaster-peak")]
    [InlineData("arc-4", "sandbox-desert", "crooked-fence-farm", "arc-3")]
    [InlineData("penny-wish-fountain", "arc-4")]
    [InlineData("arc-5", "penny-wish-fountain", "arc-4")]
    public void A_place_opens_when_all_it_needs_is_cleared_and_not_before(string place, params string[] needs)
    {
        Assert.True(CareerMap.IsOpen(Cleared(needs), place));
        foreach (var missing in needs)
        {
            var c = Cleared(CareerMap.All.Select(p => p.Id).Where(p => p != missing && p != place).ToArray());
            Assert.Equal(new[] { missing }, CareerMap.Missing(c, place).Select(p => p.Id));
            Assert.Equal($"Clear {CareerMap.For(missing).Name} first.", CareerRules.WhyNotEnter(c, place));
        }
    }

    [Fact]
    public void The_map_has_the_users_eighteen_places_and_every_boss_is_there()
    {
        Assert.Equal(18, CareerMap.All.Count);
        Assert.All(CareerMap.All.Where(p => p.Boss is not null), p => Assert.NotNull(Pack.CharacterById(p.Boss!).Build.Deck));
        Assert.Equal(7, CareerMap.All.Where(p => p.Kind == PlaceKind.School).Select(p => p.School).Distinct().Count());
    }

    [Fact]
    public void Two_islands_and_an_arc_bring_the_wizard_to_the_levels_of_the_plan()
    {
        var c = New();
        Assert.Equal(1, c.Level);
        c = Clear(c, "toaster-peak");
        Assert.Equal(23, c.Level);
        c = Clear(c, "freezer-fjord");
        Assert.Equal(45, c.Level);
        c = Clear(c, "arc-1");
        Assert.Equal(50, c.Level);
        Assert.Equal(2, c.Wizard.Bottles);
    }

    [Theory]
    [InlineData(false, 45, 97, 125, 165, 178)]
    [InlineData(true, 45, 105, 134, 174, 180)]
    public void Nobody_is_far_above_an_arc_and_every_arc_ends_at_its_level_with_one_more_bottle(bool optional, params int[] expected)
    {
        var c = New("storm");
        var levels = new List<int>();
        var bottles = new List<int> { c.Wizard.Bottles };
        foreach (var place in CareerMap.All.Where(p => p.Kind != PlaceKind.Square && (optional || !p.Optional)).OrderBy(p => p.Stretch).ThenBy(p => p.Kind == PlaceKind.Arc).ThenBy(p => p.Optional))
        {
            if (CareerMap.For(place.Id).Kind == PlaceKind.Arc) levels.Add(c.Level);
            c = Clear(c, place.Id);
            if (place.Kind != PlaceKind.Arc) continue;
            bottles.Add(c.Wizard.Bottles);
            Assert.InRange(c.Level, CareerLevels.EndLevel(place.Stretch), CareerLevels.EndLevel(place.Stretch) + 8);      // the optional islands before it bring a few levels more
        }
        Assert.Equal(expected, levels);
        Assert.Equal(new[] { 1, 2, 3, 4, 4, 4 }, bottles);
        Assert.True(CareerMap.IsComplete(c));
    }

    [Fact]
    public void The_limit_holds_a_raised_island_down_until_the_next_arc_is_cleared()
    {
        var c = AtLevel(Cleared("toaster-peak"), 61) with { Found = new[] { 1 } };
        c = CareerRules.Enter(CareerRules.Raise(c with { Wizard = c.Wizard with { Gold = 1000 } }, "toaster-peak"), "toaster-peak");
        Assert.Equal(45, c.StateOf("toaster-peak").Level);
        Assert.Equal(45, CareerDuels.LevelOf(c, "toaster-peak", CareerFightKind.Boss, 0));
    }

    [Fact]
    public void An_island_has_its_set_level_whoever_comes()          // user, 2026-12-27: "if I choose an island, this should just be a set level instead"
    {
        foreach (int wizard in new[] { 1, 5, 40 })
        {
            var c = CareerRules.Enter(AtLevel(New(), wizard), "freezer-fjord");
            Assert.Equal((23, 23, 44), (c.StateOf("freezer-fjord").Level, CareerDuels.LevelOf(c, "freezer-fjord", CareerFightKind.Path, 0), CareerDuels.LevelOf(c, "freezer-fjord", CareerFightKind.Boss, 0)));
        }
        // A career from before, where the island had taken the level of its wizard: the set one from the next visit on.
        var old = New().With("freezer-fjord", PlaceState.New with { Level = 7, Visit = 1 });
        old = CareerRules.Enter(old, "freezer-fjord");
        Assert.Equal((23, 2), (old.StateOf("freezer-fjord").Level, old.StateOf("freezer-fjord").Visit));
    }

    [Fact]
    public void The_set_levels_climb_with_the_way_through_the_map()
    {
        Assert.Equal(new[] { 1, 23, 45, 50, 74, 97, 97, 100, 112, 125, 125, 130, 147, 165, 165, 170, 178 }, CareerMap.All.Where(p => p.Kind != PlaceKind.Square).Select(p => p.Level));
        Assert.All(CareerMap.All, p => Assert.True(p.Kind == PlaceKind.Square || p.Level <= CareerLevels.BossLevel(p.Stretch)));
        Assert.Equal("Level 1 to 22.", CareerWords.About(New(), "toaster-peak"));
        Assert.Equal("Level 23 to 44.", CareerWords.About(New(), "freezer-fjord"));
    }

    [Fact]
    public void Below_the_level_of_an_island_it_is_asked_first()
    {
        Assert.Null(CareerRules.Warning(New(), "toaster-peak"));
        Assert.Equal("Freezer Fjord is made for level 23 and you are level 1. Go in anyway?", CareerRules.Warning(New(), "freezer-fjord"));
        Assert.NotNull(CareerRules.Warning(AtLevel(New(), 19), "freezer-fjord"));
        Assert.Null(CareerRules.Warning(AtLevel(New(), 20), "freezer-fjord"));
        Assert.Null(CareerRules.Warning(New(), CareerMap.Square));
    }

    [Theory]
    [InlineData(20, 10), InlineData(21, 9), InlineData(25, 5), InlineData(29, 1), InlineData(30, 0), InlineData(60, 0)]
    public void An_enemy_below_the_wizard_pays_a_tenth_less_for_each_level(int wizard, int tenths) =>
        Assert.Equal((long)Math.Round(1.16 * RunLevels.XpFor(20) * tenths / 10, MidpointRounding.AwayFromZero), CareerLevels.Xp(1, 20, wizard, false));

    [Theory]
    [InlineData(39, false), InlineData(40, true)]
    public void From_twenty_levels_above_an_enemy_the_wizard_walks_past(int wizard, bool past) => Assert.Equal(past, CareerLevels.WalksPast(wizard, 20));

    [Fact]
    public void Beaten_enemies_come_back_when_the_wizard_leaves_and_returns_and_a_cleared_place_stays_cleared()
    {
        var c = CareerRules.Enter(New(), "toaster-peak");
        var fight = Fight(c, "toaster-peak", CareerFightKind.Path, 0);
        c = CareerRules.Beat(c, fight);
        Assert.Equal("They are beaten already.", CareerRules.WhyNotFight(c, 1, "toaster-peak", CareerFightKind.Path, 0));
        Assert.Equal("Still in front of the dungeon: somebody, somebody and somebody.", CareerRules.WhyNotFight(c, 1, "toaster-peak", CareerFightKind.Room, 0));
        Assert.Equal("Still in front of the dungeon: E7, E8 and E10.", CareerRules.WhyNotFight(c, 1, "toaster-peak", CareerFightKind.Room, 0, s => $"E{s}"));
        Assert.Equal("Clear the dungeon first.", CareerRules.WhyNotFight(c, 1, "toaster-peak", CareerFightKind.Boss, 0));
        c = CareerRules.Enter(CareerRules.ToSquare(c), "toaster-peak");
        Assert.Null(CareerRules.WhyNotFight(c, 1, "toaster-peak", CareerFightKind.Path, 0));
        c = CareerRules.Enter(Clear(c, "toaster-peak"), "toaster-peak");
        Assert.True(c.IsCleared("toaster-peak"));
        Assert.Equal(0, c.StateOf("toaster-peak").Rooms);
    }

    [Fact]
    public void A_lost_fight_ends_in_the_square_at_full_health_and_with_all_the_gold()
    {
        var c = CareerRules.Enter(New() with { Wizard = New().Wizard with { Gold = 90, Health = 5, Mana = 1 } }, "toaster-peak");
        var after = CareerRules.After(c, Fight(c, "toaster-peak", CareerFightKind.Path, 0), false, 0, 0, Pack);
        Assert.Equal((CareerMap.Square, 90, RunGear.MaxHealth(c.Wizard), (int?)null), (after.Career.At, after.Career.Wizard.Gold, after.Career.Wizard.Health, after.Career.Wizard.Mana));
        Assert.Equal(0, after.Xp);
    }

    // ---- friends ----

    [Fact]
    public void Somebody_further_behind_keeps_xp_and_gold_but_the_place_stays_uncleared_at_home()
    {
        var world = AtLevel(CareerRules.Enter(AtLevel(Cleared("toaster-peak", "freezer-fjord", "arc-1"), 50), "bathtub-bay"), 50);
        var behind = AtLevel(New("ice"), 20);
        Assert.Equal("This world is further along than yours. You keep the XP, gold and items you earn, but Bathtub Bay won't be cleared in your own world. You still have to clear The Slightly Dead Manor there.",
            CareerRules.JoinWarning(behind, world, "bathtub-bay"));
        var boss = Fight(world, "bathtub-bay", CareerFightKind.Boss, 0, behind);
        var result = CareerRules.After(behind, boss, true, 10, null, Pack);
        Assert.False(result.Counts);
        Assert.False(result.Career.IsCleared("bathtub-bay"));
        Assert.True(result.Xp > 0 && result.Gold > 0 && result.GearPicks.Count == 1);
    }

    [Fact]
    public void A_friend_on_the_same_arc_clears_it_too_and_one_with_an_island_missing_does_not()
    {
        var world = CareerRules.Enter(AtLevel(Cleared("toaster-peak", "freezer-fjord"), 45), "arc-1");
        var same = AtLevel(Cleared("toaster-peak", "freezer-fjord"), 40);
        var missing = AtLevel(Cleared("toaster-peak"), 45);
        var boss = Fight(world, "arc-1", CareerFightKind.Boss, 0, same, missing);
        Assert.Null(CareerRules.JoinWarning(same, world, "arc-1"));
        var yes = CareerRules.After(same, boss, true, null, null, Pack).Career;
        var no = CareerRules.After(missing, boss, true, null, null, Pack).Career;
        Assert.True(yes.IsCleared("arc-1"));
        Assert.Equal((50, 2), (yes.Level, yes.Wizard.Bottles));
        Assert.False(no.IsCleared("arc-1"));
        Assert.Equal(1, no.Wizard.Bottles);
    }

    [Fact]
    public void Entering_an_arc_below_its_level_warns_and_is_allowed()
    {
        var c = AtLevel(Cleared("toaster-peak", "freezer-fjord"), 30);
        Assert.Equal("The Slightly Dead Manor is made for level 45 and you are level 30. Go in anyway?", CareerRules.Warning(c, "arc-1"));
        Assert.Null(CareerRules.Warning(AtLevel(c, 45), "arc-1"));
        Assert.Equal("arc-1", CareerRules.Enter(c, "arc-1").At);
    }

    // ---- spells ----

    [Fact]
    public void Own_spells_cost_no_points_and_every_shelf_is_learned_in_order()
    {
        var c = AtLevel(New(), 10);
        Assert.Equal(2, CareerSpells.PointsLeft(c));
        c = CareerSpells.LearnAllOwn(c, Pack);
        Assert.Equal(2, CareerSpells.PointsLeft(c));
        Assert.All(CareerSpells.Shelf(Pack, "fire").Where(s => s.Level <= 10), s => Assert.True(CareerSpells.IsTrained(c, s.Id)));
        Assert.Matches("^You can learn this at level \\d+\\.$", CareerSpells.Next(c, Pack, "fire")!.WhyNot!);
        var first = CareerSpells.Shelf(Pack, "ice").Where(s => !CareerSpells.IsTrained(c, s.Id) && !CareerSpells.AnyTime(c, Pack, s)).Take(2).Select(s => s.Id).ToArray();
        c = CareerSpells.Learn(CareerSpells.Learn(c, Pack, "ice"), Pack, "ice");
        Assert.Equal(first, c.Trained.TakeLast(2));
        Assert.Equal(0, CareerSpells.PointsLeft(c));
        Assert.Same(c, CareerSpells.Learn(c, Pack, "ice"));
    }

    [Fact]
    public void A_trained_spell_goes_in_as_often_as_the_deck_allows()
    {
        var c = CareerSpells.Learn(AtLevel(New(), 10), Pack, "ice");
        var deck = DeckRules.New("d", "d", "fire");
        var limits = RunGear.Limits(c.Wizard, Pack);
        var pool = CareerSpells.Pool(c, Pack, deck);
        var spell = Pack.Spell(c.Trained[^1]);
        for (int i = 0; i < 20; i++) deck = DeckRules.Add(deck, spell, false, limits);
        Assert.Equal(DeckRules.CopyLimit(deck, spell, limits), DeckRules.Copies(deck, spell.Id, false));
        Assert.True(pool[spell.Id] >= DeckRules.Copies(deck, spell.Id, false));
    }

    private static readonly ContentPack Pooled = CareerGear.Packed(WithPools());
    private static ContentPack WithPools()
    {
        var pools = RunPools.Parse(System.Text.Encoding.UTF8.GetString(SampleContent.DefaultRoguePoolBytes))!;
        return RunPools.Apply(SampleContent.PackWithLanes(pools.CardLanes()), pools);
    }
    private static Career Pooling(string school) => Career.New(new Guid(1, 2, 3, new byte[8]), 7, school, Pooled);

    [Fact]
    public void Spells_of_no_school_and_of_every_school_take_a_point_and_their_level_in_any_order()
    {
        // User, 2026-12-27: "if I wanted to, I could train just the accuracy or just the damage boosts", "Universal spells should be learnable at any time ... they could just use a spell point".
        // User, 2026-12-30, about the library: "i'm not level 110 i'm only level 54 ... i shouldn't be able to learn these they're not my level".
        string last = CareerSpells.Shelf(Pooled, "sun")[^1].Id;
        int level = Pooled.Spell(last).Level!.Value;
        var early = AtLevel(Pooling("fire"), level - 1);
        Assert.Equal($"You can learn this at level {level}.", CareerSpells.LessonOf(early, Pooled, Pooled.Spell(last))!.WhyNot);
        Assert.Equal($"From level {level}", CareerWords.OnCard(early, Pooled, "sun", Pooled.Spell(last)));
        Assert.Same(early, CareerSpells.LearnThis(early, Pooled, Pooled.Spell(last)));
        var c = AtLevel(Pooling("fire"), level) with { PointsSpent = CareerSpells.PointsAt(level) - 2 };
        foreach (string id in new[] { last, "life.pocket-nurse" })
        {
            var spell = Pooled.Spell(id);
            Assert.True(CareerSpells.AnyTime(c, Pooled, spell));
            Assert.Equal((1, null), (CareerSpells.LessonOf(c, Pooled, spell)!.Points, CareerSpells.LessonOf(c, Pooled, spell)!.WhyNot));
            c = CareerSpells.LearnThis(c, Pooled, spell);
            Assert.True(CareerSpells.IsTrained(c, id));
        }
        Assert.Equal(0, CareerSpells.PointsLeft(c));
        var next = CareerSpells.Shelf(Pooled, "sun")[0];
        Assert.Contains("spell point", CareerSpells.LessonOf(c, Pooled, next)!.WhyNot);
        Assert.Same(c, CareerSpells.LearnThis(c, Pooled, next));
    }

    [Fact]
    public void The_spells_of_a_school_still_come_in_their_order()
    {
        var c = AtLevel(Pooling("fire"), 40);
        var ice = CareerSpells.Shelf(Pooled, "ice").Where(s => !CareerSpells.IsTrained(c, s.Id) && !CareerSpells.AnyTime(c, Pooled, s)).ToArray();
        Assert.Equal($"{ice[0].Name} comes first.", CareerSpells.LessonOf(c, Pooled, ice[1])!.WhyNot);
        Assert.Same(c, CareerSpells.LearnThis(c, Pooled, ice[1]));
        // The own school costs nothing, so its own spells keep their levels, also those every school may use.
        var own = CareerSpells.Shelf(Pooled, "life").First(s => s.Id == "life.pocket-nurse");
        Assert.False(CareerSpells.AnyTime(Pooling("life"), Pooled, own));
    }

    [Fact]
    public void Only_the_last_enemies_of_the_road_keep_the_dungeon()
    {
        var c = CareerRules.Enter(New(), "toaster-peak");
        Assert.Equal(CareerRules.Guards, CareerRules.StillThere(c, 1, "toaster-peak"));
        c = c.With("toaster-peak", c.StateOf("toaster-peak") with { Beaten = new[] { 7, 8 } });
        Assert.Equal(new[] { 10 }, CareerRules.StillThere(c, 1, "toaster-peak"));
        Assert.NotNull(CareerRules.WhyNotFight(c, 1, "toaster-peak", CareerFightKind.Room, 0));
        c = c.With("toaster-peak", c.StateOf("toaster-peak") with { Beaten = new[] { 7, 8, 10 } });
        Assert.Null(CareerRules.WhyNotFight(c, 1, "toaster-peak", CareerFightKind.Room, 0));
        // They stand in the last part that gets its colours before the dungeon, or right at its beginning.
        foreach (var p in CareerMap.All.Where(p => p.Kind is PlaceKind.School or PlaceKind.Universal))
        {
            var laid = PlaceLayout.Of(p.Id);
            double door = laid.Spots.Single(s => s.Kind == SpotKind.Door).X;
            var road = laid.Spots.Where(s => s.Kind == SpotKind.Enemy && !CareerDuels.Branches.Contains(s.Number) && s.X < door).OrderBy(s => s.X).Select(s => s.Number).ToArray();
            Assert.Equal(CareerRules.Guards, road[^3..]);
        }
    }

    [Fact]
    public void The_street_of_an_arc_has_enemies_nobody_has_to_beat()
    {
        for (int arc = 1; arc <= 5; arc++)
        {
            var c = AtLevel(New() with { }, CareerLevels.BossLevel(arc));
            string place = CareerMap.ArcId(arc);
            c = c with { At = place };
            c = c.With(place, PlaceState.New with { Level = CareerLevels.BossLevel(arc), Visit = 1 });
            var spots = PlaceLayout.Of(place).Spots.Where(s => s.Kind == SpotKind.Enemy).OrderBy(s => s.Number).ToArray();
            Assert.Equal(Enumerable.Range(0, CareerLevels.ArcSpots), spots.Select(s => s.Number));
            Assert.Null(CareerRules.WhyNotFight(c, c.Level, place, CareerFightKind.Room, 0));
            int before = 0;
            foreach (var spot in spots)
            {
                var (kind, number) = CareerWalk.FightOf(c, spot)!.Value;
                Assert.Null(CareerRules.WhyNotFight(c, c.Level, place, kind, number));
                Assert.True(CareerWalk.Blocks(c, c, spot));
                var fight = Fight(c, place, kind, number);
                Assert.Equal(CareerDuels.Lead(c, place, number, Pack).CharacterId, fight.Duel.Plan.SideB[0].Character);
                Assert.InRange(fight.Level, Math.Max(before, CareerLevels.BossLevel(arc) - 10), CareerLevels.BossLevel(arc) - 1);
                before = fight.Level;
                var won = CareerRules.After(CareerRules.Beat(c, fight), fight, true, null, null, Pack);
                Assert.True(won.Xp > 0 && won.Gold > 0 && !won.Cleared);
                Assert.Equal("They are beaten already.", CareerRules.WhyNotFight(won.Career, c.Level, place, kind, number));
            }
            Assert.Equal("Nobody is there.", CareerRules.WhyNotFight(c, c.Level, place, CareerFightKind.Path, CareerLevels.ArcSpots));
        }
    }

    // ---- enemies ----

    [Fact]
    public void Every_school_has_a_playable_enemy_of_every_kind_at_every_level()
    {
        var wrong = new List<string>();
        foreach (var school in DuelSetup.Schools)
            foreach (var kind in new[] { RoguelikeKind.Regular, RoguelikeKind.Elite, RoguelikeKind.Miniboss })
                for (int level = 1; level <= 178; level++)
                {
                    string id = CareerFoes.At(Pack, school, kind, level, 0.5);
                    var def = CareerFoes.Seated(Pack, new SeatPlan(null) { Character = id, FoeLevel = CareerFoes.LevelFor(Pack, id, level) });
                    var spells = def.Build.Deck!.Cards.Select(c => (Spell: Pack.AnySpell(c.SpellId)!, c.Copies)).ToArray();
                    if (Math.Abs(def.Build.Level - level) > 5 || !spells.Any(s => s.Spell.IsDamaging) || spells.Sum(s => s.Copies) < 5 || def.Build.BaseMaxHealth < 55) wrong.Add($"{id} at {level}");
                }
        Assert.True(wrong.Count == 0, string.Join("; ", wrong.Take(10)));
    }

    [Fact]
    public void The_boss_of_every_island_is_far_stronger_than_an_elite_and_is_met_nowhere_else()
    {
        foreach (var place in CareerMap.All.Where(p => p.Kind is PlaceKind.School or PlaceKind.Universal))
        {
            int level = CareerLevels.BossLevel(place.Stretch) - 5;
            var boss = CareerFoes.Seated(Pack, new SeatPlan(null) { Character = place.Boss, FoeLevel = CareerFoes.LevelFor(Pack, place.Boss!, level) }).Build;
            string other = CareerFoes.At(Pack, boss.SchoolId, RoguelikeKind.Elite, level, 0);
            var elite = CareerFoes.Seated(Pack, new SeatPlan(null) { Character = other, FoeLevel = CareerFoes.LevelFor(Pack, other, level) }).Build;
            Assert.True(boss.BaseMaxHealth > 1.9 * elite.BaseMaxHealth, $"{place.Name}: {boss.BaseMaxHealth} and {elite.BaseMaxHealth}");
            foreach (var kind in new[] { RoguelikeKind.Regular, RoguelikeKind.Elite, RoguelikeKind.Miniboss })
                for (int i = 0; i < 4; i++) Assert.NotEqual(place.Boss, CareerFoes.At(Pack, boss.SchoolId, kind, level, i / 4.0));
        }
    }

    [Fact]
    public void The_same_visit_has_the_same_enemies_and_the_next_visit_others()
    {
        var c = CareerRules.Enter(New(), "toaster-peak");
        string Who(Career w) => string.Join(",", Enumerable.Range(0, CareerLevels.PathSpots).Select(i => CareerDuels.Lead(w, "toaster-peak", i, Pack).CharacterId));
        Assert.Equal(Who(c), Who(c));
        Assert.NotEqual(Who(c), Who(CareerRules.Enter(CareerRules.ToSquare(c), "toaster-peak")));
        for (int i = 0; i < CareerLevels.PathSpots; i++) Assert.Equal(CareerDuels.Lead(c, "toaster-peak", i, Pack).CharacterId, Fight(c, "toaster-peak", CareerFightKind.Path, i).Duel.Plan.SideB[0].Character);
    }

    [Fact]
    public void Most_enemies_of_a_school_island_are_of_its_school_and_elites_are_rare()
    {
        int fire = 0, elite = 0, all = 0;
        for (int seed = 0; seed < 100; seed++)
        {
            var c = CareerRules.Enter(AtLevel(New(seed: seed), 20), "toaster-peak");
            for (int i = 0; i < CareerLevels.PathSpots; i++)
            {
                var lead = CareerDuels.Lead(c, "toaster-peak", i, Pack);
                (all, fire, elite) = (all + 1, fire + (lead.School == "fire" ? 1 : 0), elite + (lead.Elite ? 1 : 0));
            }
        }
        Assert.InRange(fire / (double)all, 0.68, 0.82);
        Assert.InRange(elite / (double)all, 0.015, 0.05);
    }

    [Fact]
    public void Friends_bring_one_more_enemy_each_and_a_broken_off_fight_has_new_dice()
    {
        var c = CareerRules.Enter(New(), "toaster-peak");
        Assert.Single(Fight(c, "toaster-peak", CareerFightKind.Path, 0).Duel.Plan.SideB);
        Assert.Equal(4, Fight(c, "toaster-peak", CareerFightKind.Path, 0, New("ice"), New("life"), New("storm")).Duel.Plan.SideB.Count);
        Assert.NotEqual(Fight(c, "toaster-peak", CareerFightKind.Path, 0).Duel.Plan.Seed, Fight(CareerRules.Started(c), "toaster-peak", CareerFightKind.Path, 0).Duel.Plan.Seed);
    }

    // ---- gold ----

    [Fact]
    public void A_bet_is_won_or_lost_and_never_more_than_allowed()
    {
        var c = AtLevel(New(), 10) with { Wizard = AtLevel(New(), 10).Wizard with { Gold = 500 } };
        Assert.Equal(100, CareerDuels.MostBet(c));
        Assert.Throws<ArgumentOutOfRangeException>(() => CareerDuels.BetFight(c, 101, false, Pack));
        for (int i = 0; i < 30; i++)
        {
            var fight = CareerDuels.BetFight(c with { Fights = i }, 100, i % 2 == 0, Pack);
            Assert.InRange(fight.Level, 7, 13);
            Assert.Equal(i % 2 == 0 ? Difficulty.Hard : Difficulty.Medium, fight.Duel.Plan.SideB.Single().Difficulty);
        }
        var bet = CareerDuels.BetFight(c, 100, true, Pack);
        Assert.Equal(600, CareerRules.After(c, bet, true, 1, null, Pack).Career.Wizard.Gold);
        Assert.Equal(400, CareerRules.After(c, bet, false, 0, null, Pack).Career.Wizard.Gold);
    }

    [Fact]
    public void Only_a_found_character_raises_a_cleared_island_for_gold()
    {
        var c = AtLevel(Cleared("toaster-peak", "freezer-fjord", "arc-1"), 60) with { Found = new[] { 1 } };
        c = c with { Wizard = c.Wizard with { Gold = 1000 } };
        Assert.NotNull(CareerRules.WhyNotRaise(c with { Found = Array.Empty<int>() }, "toaster-peak"));
        var up = CareerRules.Raise(c, "toaster-peak");
        Assert.Equal((60, 600, true), (up.StateOf("toaster-peak").Level, up.Wizard.Gold, up.IsCleared("toaster-peak")));
        Assert.Equal("It is as high as you are.", CareerRules.WhyNotRaise(up, "toaster-peak"));
    }

    [Fact]
    public void A_chest_opens_once_and_only_when_its_guard_is_gone()
    {
        var c = CareerRules.Enter(AtLevel(New(), 12), "toaster-peak");
        Assert.Equal("Somebody guards this chest.", CareerRules.WhyNotChest(c, c, "toaster-peak", 3));
        c = CareerRules.Beat(c, Fight(c, "toaster-peak", CareerFightKind.Path, 3));
        var pieces = CareerRules.ChestPieces(c, c, "toaster-peak", 3, Pack);
        Assert.NotEmpty(pieces);
        c = CareerRules.TakeChest(c, "toaster-peak", 3, pieces[0], Pack);
        Assert.Contains(pieces[0], c.Wizard.GearBag.Concat(c.Wizard.GearWorn));
        Assert.Equal("This chest is empty.", CareerRules.WhyNotChest(c, c, "toaster-peak", 3));
    }

    [Fact]
    public void The_bazaar_sells_gear_and_no_cards()
    {
        var stock = CareerRules.Stock(AtLevel(New(), 20), Pack);
        Assert.NotEmpty(stock.Gear.Concat(stock.GearRow1));
        Assert.Empty(stock.Spells.Concat(stock.SchoolSpells).Concat(stock.UniversalSpells).Concat(stock.OtherSpells));
    }
}

public sealed class CareerStoreTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "career-" + Guid.NewGuid().ToString("N"));
    private readonly CareerStore _store;
    private static Career New(int gold = 0) => Career.New(Guid.NewGuid(), 3, "life", SampleContent.StarterPack) is var c ? c with { Wizard = c.Wizard with { Gold = gold } } : null!;

    public CareerStoreTests() => _store = new CareerStore(_folder);
    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, true); }

    private string FileOf(int slot) => Path.Combine(_folder, $"career-rooster-{slot}.json");

    [Fact]
    public void Seven_slots_keep_seven_careers_also_of_one_school()
    {
        for (int i = 1; i <= 7; i++) Assert.True(_store.Save("Rooster", i, CareerRules.Enter(New(i), "toaster-peak")));
        var all = _store.All("rooster");
        Assert.Equal(new[] { 1, 2, 3, 4, 5, 6, 7 }, all.Select(s => s.Career!.Wizard.Gold));
        Assert.All(all, s => Assert.Equal(1, s.Career!.StateOf("toaster-peak").Visit));
        Assert.True(_store.Delete("Rooster", 3));
        Assert.True(_store.Load("Rooster", 3).IsEmpty);
        Assert.Equal(4, _store.Load("Rooster", 4).Career!.Wizard.Gold);
    }

    [Fact]
    public void A_broken_save_goes_back_to_its_last_copy_and_blocks_no_other_slot()
    {
        _store.Save("Rooster", 1, New(1));
        _store.Save("Rooster", 1, New(2));
        _store.Save("Rooster", 2, New(9));
        File.WriteAllText(FileOf(1), "{ \"version\": 1, ");
        var slot = _store.Load("Rooster", 1);
        Assert.True(slot.FromCopy);
        Assert.Equal(1, slot.Career!.Wizard.Gold);
        Assert.True(_store.Save("Rooster", 1, slot.Career with { Trips = 5 }));
        Assert.Equal(5, _store.Load("Rooster", 1).Career!.Trips);
        Assert.Equal(9, _store.Load("Rooster", 2).Career!.Wizard.Gold);
        File.WriteAllText(FileOf(3), "rubbish");
        Assert.Equal("This career is damaged (it cannot be read).", _store.Load("Rooster", 3).Problem);
    }

    [Fact]
    public void Two_windows_can_not_play_one_career()
    {
        using (var mine = _store.Hold("Rooster", 1))
        {
            Assert.NotNull(mine);
            Assert.Null(new CareerStore(_folder).Hold("Rooster", 1));
            using var other = _store.Hold("Rooster", 2);
            Assert.NotNull(other);
        }
        using var again = _store.Hold("Rooster", 1);
        Assert.NotNull(again);
    }
}
