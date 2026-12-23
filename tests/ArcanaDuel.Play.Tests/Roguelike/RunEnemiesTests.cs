using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// C6, deliverable 1: the 17 enemies of Arc 1 in the card file, the boss node, who an enemy seat is, and the XP. Every expected number is written out by hand from
/// docs/w101-reference/roguelike-enemies.md (R3, R4 "Picked candidates") and the XP chart (RunXpTable), not read back from the code under test; each rule has a control.
/// </summary>
public class RunEnemiesTests
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private static ContentPack Plain => Fx.NoEnemyContent;

    private static Run RunAt(int level, int seed = 77, int arc = 1, int health = 400) => Fx.RunOf("fire", level, health: health, seed: seed, arc: arc);

    /// <summary>id, name, school, placement level, health, kind, resist (own school; below 0 the "boost" of R4: it takes that much more, since 0.8.4.4), starting pips, band.</summary>
    private static readonly (string Id, string Name, string School, int Level, int Health, RoguelikeKind Kind, (string, double)[] Resist, int Pips, int From, int To)[] Roster =
    {
        ("rogue.wandering-dust-bunny", "Wandering Dust Bunny", "death", 2, 55, RoguelikeKind.Regular, Array.Empty<(string, double)>(), 0, 1, 3),
        ("rogue.candlewick-scout", "Candlewick Scout", "fire", 6, 150, RoguelikeKind.Regular, new[] { ("fire", 0.1), ("ice", -0.1) }, 0, 4, 8),
        ("rogue.one-eyed-hall-monitor", "One-Eyed Hall Monitor", "myth", 8, 235, RoguelikeKind.Regular, new[] { ("myth", 0.1) }, 0, 6, 9),
        ("rogue.gravel-sphinx-intern", "Gravel Sphinx Intern", "ice", 13, 310, RoguelikeKind.Regular, new[] { ("ice", 0.2), ("fire", -0.2) }, 0, 11, 15),
        ("rogue.thundercloud-doorman", "Thundercloud Doorman", "storm", 20, 525, RoguelikeKind.Regular, new[] { ("storm", 0.2), ("myth", -0.2) }, 0, 17, 22),
        ("rogue.sleepy-pickpocket", "Sleepy Pickpocket", "balance", 25, 525, RoguelikeKind.Regular, new[] { ("balance", 0.3), ("myth", -0.3), ("life", -0.3), ("death", -0.3) }, 0, 22, 27),
        ("rogue.flaming-courier", "Flaming Courier", "fire", 34, 625, RoguelikeKind.Regular, new[] { ("fire", 0.4), ("ice", -0.4) }, 0, 31, 36),
        ("rogue.pebble-pirate", "Pebble Pirate", "life", 41, 785, RoguelikeKind.Regular, Array.Empty<(string, double)>(), 0, 38, 44),
        ("rogue.tin-foil-knight", "Tin-Foil Knight", "ice", 48, 845, RoguelikeKind.Regular, new[] { ("ice", 0.4), ("fire", -0.4) }, 0, 45, 50),
        ("rogue.honking-bugle", "Honking Bugle", "myth", 8, 285, RoguelikeKind.Elite, new[] { ("myth", 0.1), ("storm", -0.1) }, 0, 6, 10),
        ("rogue.tea-kettle-tyrant", "Tea-Kettle Tyrant", "balance", 29, 675, RoguelikeKind.Elite, Array.Empty<(string, double)>(), 0, 26, 32),
        ("rogue.rented-spook", "Rented Spook", "death", 45, 890, RoguelikeKind.Elite, new[] { ("death", 0.4), ("life", -0.4) }, 1, 40, 50),
        ("rogue.the-late-missus-drudge", "The Late Missus Drudge", "life", 45, 2400, RoguelikeKind.Elite, new[] { ("life", 0.8) }, 1, 45, 45),
        ("rogue.lord-deadly-berry", "Lord Deadly Berry", "death", 12, 690, RoguelikeKind.Miniboss, new[] { ("death", 0.5), ("life", -0.2) }, 0, 10, 14),
        ("rogue.dr-von-sparkenstein", "Dr. Von Sparkenstein", "storm", 31, 1600, RoguelikeKind.Miniboss, new[] { ("storm", 0.8), ("myth", -0.5) }, 0, 28, 34),
        ("rogue.scales-of-justice-sphinx", "Scales-of-Justice Sphinx", "balance", 43, 2800, RoguelikeKind.Miniboss, Array.Empty<(string, double)>(), 0, 40, 46),
        ("rogue.grimble-drudge", "Grimble Drudge, Master of Slightly Dead Things", "death", 45, 8000, RoguelikeKind.Boss, new[] { ("death", 0.8) }, 1, 45, 45),
    };

    private static CharacterDef Def(string id) => Pack.CharacterById(id);

    private static IEnumerable<CharacterDef> Rogue => Pack.Characters.Where(c => c.Roguelike is { Arc: 1 });       // arcs 2 to 5: HighRosterTests

    // ---- the roster ----

    [Fact]
    public void Arc1_Roster_IsTheSeventeenOfTheResearch()
    {
        Assert.Equal(17, Rogue.Count());
        Assert.Equal(Roster.Select(r => r.Id), Rogue.Select(c => c.Id));        // the order of the card file is the table's
        foreach (var r in Roster)
        {
            var def = Def(r.Id);
            var b = def.Build;
            Assert.Equal((r.Name, r.School, r.Level, r.Health, 0), (b.Name, b.SchoolId, b.Level, b.BaseMaxHealth, b.HealthPerLevel));
            Assert.Equal((r.Kind, 1, r.From, r.To), (def.Roguelike!.Kind, def.Roguelike.Arc, def.Roguelike.BandFrom, def.Roguelike.BandTo));
            Assert.Equal(r.Pips, b.BaseStartingPips);
            Assert.Equal(r.Resist.OrderBy(x => x.Item1), b.BaseResist.Select(p => (p.Key, p.Value)).OrderBy(x => x.Key));
            // As a combatant it has exactly the sourced health, wherever on the map it stands (no level scaling), and no gear.
            Assert.Equal(r.Health, b.Build().MaxHealth);
            Assert.Empty(b.Gear);
            Assert.True(r.Level >= r.From && r.Level <= r.To, $"{r.Id}: the placement level is in its own band");
        }
        // The shape of the roster: 9 regular, 3 elite and the ghost wife, 3 miniboss, 1 boss; seven schools among the regulars (R4).
        Assert.Equal((9, 4, 3, 1), (Rogue.Count(c => c.Roguelike!.Kind == RoguelikeKind.Regular), Rogue.Count(c => c.Roguelike!.Kind == RoguelikeKind.Elite),
            Rogue.Count(c => c.Roguelike!.Kind == RoguelikeKind.Miniboss), Rogue.Count(c => c.Roguelike!.Kind == RoguelikeKind.Boss)));
        Assert.Equal(7, Rogue.Where(c => c.Roguelike!.Kind == RoguelikeKind.Regular).Select(c => c.Build.SchoolId).Distinct().Count());   // death fire myth ice storm balance life
        // The boss stands at the boss level (Arc.BossMinLevel 45) and, like Malistaire, cannot be stunned or beguiled (R3, S2); the ghost wife can.
        Assert.Equal(Arcs.For(1).BossMinLevel, Def("rogue.grimble-drudge").Build.Level);
        Assert.True(Def("rogue.grimble-drudge").Build.StunImmune && Def("rogue.grimble-drudge").Build.Unbeguilable);
        Assert.False(Def("rogue.the-late-missus-drudge").Build.StunImmune);
        // CONTROL: the check sees a wrong number (the Hall Monitor is not the Bunny).
        Assert.NotEqual(Roster[0].Health, Def("rogue.one-eyed-hall-monitor").Build.BaseMaxHealth);
    }

    [Fact]
    public void Arc1_Names_HaveDifferentFirstNames_SoNoEnemyIsRenamedByTheSeatMap()
    {
        // The plates show the first name only, and a second wizard with the same first name is given a spare human one. 17 distinct first names, none in the pack twice.
        // (Arcs 2 to 5 use the approved names of 0.8.4.4, some alike in their first word, "The ..."; HighRosterTests checks them within the fights they share.)
        var firsts = Pack.Characters.Where(c => c.Roguelike is not { Arc: >= 2 }).Select(c => c.Build.Name).Distinct().Select(n => n.Split(' ')[0]).ToList();   // the challenge bosses share the name of the standard ones
        Assert.Equal(firsts.Count, firsts.Distinct().Count());
        Assert.DoesNotContain(Rogue.Select(c => c.Build.Name.Split(' ')[0]), f => SeatMap.SpareNames.Select(n => n.Split(' ')[0]).Contains(f));
        // CONTROL: the same check on a list with a repeat does find it.
        var repeated = firsts.Append("Grimble").ToList();
        Assert.NotEqual(repeated.Count, repeated.Distinct().Count());
    }

    // ---- no cheats ----

    [Fact]
    public void Boss_NoCheats()
    {
        Assert.All(Rogue, c => Assert.Empty(c.Build.Cheats));
        foreach (var id in new[] { "rogue.grimble-drudge", "rogue.the-late-missus-drudge" })
        {
            Assert.Empty(Def(id).Build.Cheats);
            Assert.Empty(Def(id).Build.Build().Cheats);                       // nor does the combatant it makes
        }
        // CONTROL: the check can see cheats where there are some (the challenge bosses of 0.8.3).
        Assert.NotEmpty(Pack.CharacterById("boss.death.challenge").Build.Cheats);
        Assert.NotEmpty(Pack.CharacterById("boss.death.challenge").Build.Build().Cheats);
        Assert.Contains(Pack.Characters, c => c.Build.Cheats.Count > 0 && c.Roguelike is null);
    }

    // ---- the decks ----

    /// <summary>What is wrong with this deck as the enemy deck of this character: ours (research U), so these are our own rules: its school's cards at or below its placement
    /// level, none that need shadow, school or fusion pips, no versions, no treasure, copies within the limits, and a deck the duel rules can play.</summary>
    private static List<string> DeckProblems(ContentPack pack, string charId, Deck deck)
    {
        var def = pack.CharacterById(charId);
        var bad = new List<string>();
        if (deck.School != def.Build.SchoolId) bad.Add("school");
        if (deck.SideCards.Count != 0) bad.Add("treasure");
        foreach (var c in deck.Cards)
        {
            var s = pack.Spell(c.SpellId);
            if (s.SchoolId != def.Build.SchoolId) bad.Add($"{s.Id}: other school");
            if (s.Level is not int lv || lv > def.Build.Level) bad.Add($"{s.Id}: level {s.Level} above {def.Build.Level}");
            if (!s.GoesInDecks || s.Version is not null || s.ShadowPips > 0 || s.SchoolPips.Count > 0) bad.Add($"{s.Id}: not a plain card");
            if (!s.AllowedInPvE || !s.AllowedInPvP) bad.Add($"{s.Id}: not allowed in both formats");
            if (c.Copies > DeckRules.CopyLimit(deck, s) || s.MaxCopies == 1 && c.Copies != 1) bad.Add($"{s.Id}: {c.Copies} copies");
        }
        if (deck.Cards.Select(c => c.SpellId).Distinct().Count() != deck.Cards.Count) bad.Add("a card listed twice");
        if (DeckRules.Count(deck, false) is < 10 or > DeckRules.MaxCards) bad.Add("size");
        foreach (var format in new[] { DuelFormat.PvE, DuelFormat.PvPAlternating })
        {
            if (!DeckRules.CanBePlayed(pack, deck, format, def.Build.Level)) bad.Add($"{format}: cannot be played");
            if (DeckRules.NotAllowed(pack, deck, format, def.Build.Level).Count > 0) bad.Add($"{format}: cards left out");
        }
        return bad;
    }

    [Fact]
    public void Arc1_Decks_AreOurCardsOfTheSchoolAtOrBelowThePlacementLevel()
    {
        foreach (var def in Rogue)
        {
            string slug = def.Id["rogue.".Length..];
            Assert.NotNull(def.Build.Deck);
            Assert.Equal($"deck.rogue.{slug}", def.Build.Deck!.Id);
            Assert.Same(Pack.DeckById($"deck.rogue.{slug}"), def.Build.Deck);
            Assert.Empty(DeckProblems(Pack, def.Id, def.Build.Deck!));
            Assert.Contains(def.Build.Deck!.Cards, c => Pack.Spell(c.SpellId).IsDamaging);      // it can hurt somebody
        }
        // CONTROL 1: the rules see a card above the level (Dust Bunny, level 2, given a level 10 death card).
        var bunny = Def("rogue.wandering-dust-bunny");
        var high = Pack.Spells.First(s => s.SchoolId == "death" && s.Level == 10 && s.GoesInDecks && s.Version is null);
        var tampered = bunny.Build.Deck! with { Cards = bunny.Build.Deck!.Cards.Append(new DeckCard(high.Id, 1)).ToArray() };
        Assert.Contains(DeckProblems(Pack, bunny.Id, tampered), p => p.Contains("above 2"));
        // CONTROL 2: ... another school's card, treasure cards, and too many copies.
        var other = Pack.Spells.First(s => s.SchoolId == "fire" && s.Level == 1 && s.GoesInDecks && s.Version is null);
        Assert.Contains(DeckProblems(Pack, bunny.Id, bunny.Build.Deck! with { Cards = bunny.Build.Deck!.Cards.Append(new DeckCard(other.Id, 1)).ToArray() }), p => p.Contains("other school"));
        Assert.Contains(DeckProblems(Pack, bunny.Id, bunny.Build.Deck! with { SideCards = new[] { new DeckCard(bunny.Build.Deck!.Cards[0].SpellId, 1) } }), p => p == "treasure");
        Assert.Contains(DeckProblems(Pack, bunny.Id, bunny.Build.Deck! with { Cards = new[] { new DeckCard(bunny.Build.Deck!.Cards[0].SpellId, 9) } }), p => p.Contains("9 copies"));
    }

    // ---- XP ----

    [Fact]
    public void Arc1_Xp_IsTheFormulaAtThePlacementLevel_AndKindsAreInOrder()
    {
        // Hand-worked: FightFactor 3.8 x kind factor x XpFor(level) / seats, to the nearest 5. XpFor is the chart's (RunXpTable): level 2 115, level 8 1160, level 45 34510.
        Assert.Equal(435L, Runs.FormulaXp(RoguelikeKind.Regular, 2));             // 3.8 x 115 / 1 = 437
        Assert.Equal(6610L, Runs.FormulaXp(RoguelikeKind.Elite, 8));              // 3.8 x 1.5 x 1160 / 1 = 6612
        Assert.Equal(10945L, Runs.FormulaXp(RoguelikeKind.Regular, 20));          // 3.8 x 5760 / 2 = 10944
        Assert.Equal(524550L, Runs.FormulaXp(RoguelikeKind.Boss, 45));            // 3.8 x 4 x 34510 / 1 = 524552
        Assert.Equal(170L, Runs.FormulaXp(RoguelikeKind.Regular, 1));             // 3.8 x 45 = 171
        foreach (var def in Rogue)
            Assert.Equal(Runs.FormulaXp(def.Roguelike!.Kind, def.Build.Level), def.Roguelike.Xp);
        // CONTROL: a character one level off its placement does not match, so the equality above is not vacuous.
        Assert.All(Rogue, def => Assert.NotEqual(def.Roguelike!.Xp, Runs.FormulaXp(def.Roguelike.Kind, def.Build.Level + 1)));

        // Regular < elite < miniboss < boss: each kind pays more than the next lower kind met at the nearest level, and the boss pays the most of all.
        bool InOrder(IReadOnlyList<(RoguelikeKind Kind, int Level, long Xp)> list) =>
            list.Where(c => c.Kind != RoguelikeKind.Regular).All(c =>
            {
                var lower = list.Where(o => o.Kind == c.Kind - 1).OrderBy(o => Math.Abs(o.Level - c.Level)).ThenBy(o => o.Level).First();
                return c.Xp > lower.Xp;
            }) && list.Where(c => c.Kind != RoguelikeKind.Boss).All(c => c.Xp < list.Single(o => o.Kind == RoguelikeKind.Boss).Xp);
        var real = Rogue.Select(c => (c.Roguelike!.Kind, c.Build.Level, c.Roguelike.Xp)).ToList();
        Assert.True(InOrder(real));
        // CONTROL: the same check fails when two kinds are swapped (the elite pays as little as a regular).
        var swapped = real.Select(c => c.Kind == RoguelikeKind.Elite ? (RoguelikeKind.Regular, c.Level, c.Xp) : c.Kind == RoguelikeKind.Regular ? (RoguelikeKind.Elite, c.Level, c.Xp) : c).ToList();
        Assert.False(InOrder(swapped));
    }

    [Fact]
    public void EventXp_IsFlatByTheKindOfNode_AndEliteXpIsTheEliteFormula()
    {
        foreach (int level in new[] { 1, 45, 120 })
        {
            Assert.Equal(new long[] { 10, 15, 10, 25, 100, 0, 0, 0 },
                new[] { EventKind.Duel, EventKind.PvPDuel, EventKind.Mystery, EventKind.Dungeon, EventKind.Boss, EventKind.Bazaar, EventKind.Campfire, EventKind.Treasure }
                    .Select(k => Runs.EventXp(Fx.Node(level, k))));
        }
        // An elite at level 8 pays what Honking Bugle (an elite placed at 8) is authored with; two of them is what a campfire gives.
        Assert.Equal(6610L, Runs.EliteXp(8));
        Assert.Equal(Def("rogue.honking-bugle").Roguelike!.Xp, Runs.EliteXp(8));
        Assert.Equal(16415L, Runs.EliteXp(20));                                    // 3.8 x 1.5 x 5760 / 2 = 16416
        // CONTROL: it is not the regular's number.
        Assert.NotEqual(Runs.FormulaXp(RoguelikeKind.Regular, 8), Runs.EliteXp(8));
        // Strengthen: two elites at level 8 = 13220 XP for a level 8 wizard, which passes levels 9 to 13 (1160 + 1400 + 1665 + 1950 + 2255 + 2580 = 11010) and keeps 2210.
        var strong = RunEvents.Strengthen(RunAt(8, health: 400), Fx.Node(8, EventKind.Campfire), Runs.EliteXp(8));
        Assert.Equal((14, 2210L), (strong.Run.Level, strong.Run.Xp));
        Assert.Equal(new[] { 9, 10, 11, 12, 13, 14 }, strong.LevelsReached);
    }

    [Fact]
    public void EnemyXp_ResolvesACharacterSeat_AndAPlainSeatByTheFormula()
    {
        // The boss node: Grimble 524550 and his ghost wife 98355 (an elite at 45: 3.8 x 1.5 x 34510 / 2 = 98353.5, to the nearest 5).
        var boss = RunDuels.Duel(RunAt(45), Fx.Node(45, EventKind.Boss, 99), Pack);
        Assert.Equal(new long[] { 524550, 98355 }, Runs.EnemyXp(Pack, boss));
        // A level 1 duel is one Wandering Dust Bunny: 435.
        var low = RunDuels.Duel(RunAt(1), Fx.Node(1), Pack, 0.0);
        Assert.Equal("rogue.wandering-dust-bunny", Assert.Single(low.Plan.SideB).Character);
        Assert.Equal(new long[] { 435 }, Runs.EnemyXp(Pack, low));
        // A plain wizard seat (a floor without content, here the pack without its enemies): the formula at its level, an elite pays more. The per-enemy XP divides the level's XP
        // by the LEVEL seat rule (E1/U12 keeps that divisor, so these numbers are byte-identical): 3.8 x XpFor(20) 5760 / 2 = 10944 -> 10945, elite x1.5 -> 16415. The ACTUAL seat
        // count at level 20 is now the seeded 50/50, so we assert per-seat value (not a fixed count).
        var plain = RunDuels.Duel(RunAt(20), Fx.Node(20), Plain, 0.0);
        Assert.All(plain.Plan.SideB, s => Assert.Null(s.Character));
        Assert.All(Runs.EnemyXp(Plain, plain), xp => Assert.Equal(10945L, xp));     // 3.8 x 5760 / 2 = 10944
        var eliteSeats = RunDuels.Duel(RunAt(20), Fx.Node(20), Plain, 1.0);
        Assert.All(Runs.EnemyXp(Plain, eliteSeats), xp => Assert.Equal(16415L, xp)); // 3.8 x 1.5 x 5760 / 2 = 16416
        // The count is what gold is paid by: one number for each enemy seated.
        var reg20 = RunDuels.Duel(RunAt(20), Fx.Node(20), Pack);
        Assert.Equal(reg20.Plan.SideB.Count, Runs.EnemyXp(Pack, reg20).Count);
        // A character with no roguelike block (a 4v8 boss) is worth a regular of its level.
        var seat = new RunDuelPlan(boss.Plan with { SideB = new[] { new SeatPlan("death") { Character = "boss.death" } } }, new[] { false });
        Assert.Equal(new[] { Runs.FormulaXp(RoguelikeKind.Regular, 150) }, Runs.EnemyXp(Pack, seat));
    }

    [Fact]
    public void AWin_GivesTheEventXpAndEachEnemysXp_AFleeGivesNone()
    {
        var run = RunAt(1, health: 415);
        var node = Fx.Node(1);
        var duel = RunDuels.Duel(run, node, Pack, 0.0);                                  // one Wandering Dust Bunny
        var xp = Runs.EnemyXp(Pack, duel);
        var won = RunEvents.AfterDuel(run, node, RunLevelsTests.Over(0, false), Runs.EventXp(node), xp);
        // 10 for the duel + 435 for the bunny = 445: level 1 needs 45, 2 needs 115, 3 needs 205 (365 together), so level 4 with 80 over (level 4 needs 340). Gold round((10 + 1) x 1 enemy x 1.2) = 13.
        Assert.Equal((4, 80L, 13), (won.Run.Level, won.Run.Xp, won.Run.Gold));
        Assert.Equal(new[] { 2, 3, 4 }, won.LevelsReached);
        // CONTROL: the same duel fled gives none of it, and a loss ends the run.
        var fled = RunEvents.AfterDuel(run, node, RunLevelsTests.Over(1, true, 2), Runs.EventXp(node), xp);
        Assert.Equal((1, 0L, 0), (fled.Run.Level, fled.Run.Xp, fled.Run.Gold));
        Assert.True(RunEvents.AfterDuel(run, node, RunLevelsTests.Over(1, false), Runs.EventXp(node), xp).RunOver);
        // The elite is worth more than the regular at the same node: both through the same seams.
        var elite = RunDuels.Duel(run, node, Pack, 1.0);
        Assert.True(Runs.EnemyXp(Pack, elite).Sum() > xp.Sum());
    }

    [Fact]
    public void FirstPassPacing_FourteenWonDuelsReachAboutTheBossLevel()
    {
        // [ours] the first pass the balance stop (C8) will measure again: the map's rows 1 to 14 are duels, every one won, no flee, the real 8% elites. A run is then about
        // level 45 at the boss (Arc.BossMinLevel). This is the target of the first numbers, not a rule: C8 and the user may move it.
        var arc = Arcs.For(1);
        var finals = new List<int>();
        for (int seed = 1; seed <= 40; seed++)
        {
            var run = Runs.New(seed, "fire", 1);
            for (int row = 1; row <= 14; row++)
            {
                var node = Fx.Node(MapMaker.LevelOf(arc, row), EventKind.Duel, row);
                var duel = RunDuels.Duel(run, node, Pack);
                run = RunEvents.AfterDuel(run, node, RunLevelsTests.Over(0, false), Runs.EventXp(node), Runs.EnemyXp(Pack, duel)).Run;
            }
            finals.Add(run.Level);
        }
        Assert.InRange(finals.Min(), 42, 50);
        Assert.InRange(finals.Max(), 42, 50);
        Assert.InRange(finals.Average(), 44.0, 47.0);
        // CONTROL: with no XP at all (what C5 had) the same path stays at level 1, so the levels above are the XP's.
        var none = Runs.New(1, "fire", 1);
        for (int row = 1; row <= 14; row++) none = RunEvents.AfterDuel(none, Fx.Node(MapMaker.LevelOf(arc, row), EventKind.Duel, row), RunLevelsTests.Over(0, false), 0, new long[] { 0, 0 }).Run;
        Assert.Equal(1, none.Level);
    }

    // ---- the boss node ----

    [Fact]
    public void Arc1Boss_ResolvesToGrimbleAndHisGhostWife()
    {
        Assert.Equal("arc1-boss", Arcs.For(1).BossEncounter);
        Assert.All(new[] { 1, 2, 3, 4 }, n => Assert.Equal(new[] { "rogue.grimble-drudge", "rogue.the-late-missus-drudge" }, RunEnemies.BossSeats(Arcs.For(1), n)));
        Assert.Equal(new[] { "rogue.grimble-drudge", "rogue.the-late-missus-drudge" }, RunEnemies.BossSeats(Pack, Arcs.For(1), 1));
        // CONTROL: the other floors seat their own bosses (task 5.4, ArcBossTests); a pack without the characters resolves nothing.
        Assert.All(new[] { 2, 3, 4, 5 }, n => Assert.DoesNotContain("rogue.grimble-drudge", RunEnemies.BossSeats(Arcs.For(n), 1)));
        Assert.Null(RunEnemies.BossSeats(Plain, Arcs.For(1), 1));

        var node = Fx.Node(45, EventKind.Boss, 99);
        var duel = RunDuels.Duel(RunAt(45, health: 1300), node, Pack);
        var plan = duel.Plan;
        Assert.Equal(DuelFormat.PvE, plan.Format);
        Assert.Equal(new[] { "rogue.grimble-drudge", "rogue.the-late-missus-drudge" }, plan.SideB.Select(s => s.Character));     // exactly the two seats
        Assert.Equal(new[] { false, true }, duel.EnemyElite);                               // the boss, and the elite beside it
        Assert.Equal(("fire", 45, 1300), (plan.SideA[0].School, plan.SideA[0].Level, plan.SideA[0].StartHealth));
        Assert.Equal(RunSeeds.For(77, 1, 99, "duel"), plan.Seed);
        Assert.True(DuelSetup.HasCharacters(Pack, plan));

        var built = DuelSetup.Build(Pack, plan, new Seat(0, 0), _ => new GreedyAiController(Array.Empty<Spell>()));
        // 8,000 and 2,400 of the card file, 47% less for one wizard of level 45 (user 2026-12-22, SmallPartyHelpTests).
        var (grimble, wife) = (built.State.TeamB[0], built.State.TeamB[1]);
        Assert.Equal(("Grimble Drudge, Master of Slightly Dead Things", "death", 4240, 45), (grimble.Name, grimble.SchoolId, grimble.MaxHealth, built.Seats.LevelOf(grimble)));
        Assert.Equal(("The Late Missus Drudge", "life", 1272), (wife.Name, wife.SchoolId, wife.MaxHealth));
        Assert.Equal(0.8, grimble.ResistFor("death"), 9);
        Assert.Equal(0.8, wife.ResistFor("life"), 9);
        Assert.True(grimble.StunImmune && !wife.StunImmune);
        Assert.Equal(Def("rogue.grimble-drudge").Build.Deck!.Cards.Sum(c => c.Copies), grimble.Cards!.MainCount);
        // The same node twice gives the same duel.
        Assert.Equal(plan.SideB.Select(s => s.Character), RunDuels.Duel(RunAt(45, health: 1300), node, Pack).Plan.SideB.Select(s => s.Character));

        // CONTROL: a floor whose boss is not in the pack (Arc 2 on the pack without enemies) plays its boss node as an ordinary duel, and an ordinary duel node
        // of Arc 1 at level 45 is no boss fight.
        var arc2 = RunDuels.Duel(RunAt(97, arc: 2), Fx.Node(97, EventKind.Boss, 99), Fx.NoEnemyContent);
        Assert.All(arc2.Plan.SideB, s => Assert.Null(s.Character));
        var ordinary = RunDuels.Duel(RunAt(45), Fx.Node(45, EventKind.Duel, 98), Pack, 0.0);
        Assert.DoesNotContain(ordinary.Plan.SideB, s => s.Character is "rogue.grimble-drudge" or "rogue.the-late-missus-drudge");
    }

    // ---- who sits where ----

    private static IReadOnlyList<string> Ids(RunDuelPlan duel) => duel.Plan.SideB.Select(s => s.Character ?? "").ToArray();

    [Theory]
    [InlineData(1, "rogue.wandering-dust-bunny")]
    [InlineData(3, "rogue.wandering-dust-bunny")]
    [InlineData(5, "rogue.candlewick-scout")]
    [InlineData(7, "rogue.candlewick-scout,rogue.one-eyed-hall-monitor")]          // the bands 4-8 and 6-9 both hold 7
    [InlineData(9, "rogue.one-eyed-hall-monitor")]
    public void ARegularSeatBelowLevel10_IsARegularWhoseBandHoldsTheLevel(int level, string allowed)
    {
        var seen = new HashSet<string>();
        for (int seed = 1; seed <= 60; seed++)
        {
            var duel = RunDuels.Duel(RunAt(level, seed), Fx.Node(level), Pack, 0.0);
            string id = Assert.Single(Ids(duel));
            seen.Add(id);
            Assert.Equal(RoguelikeKind.Regular, Def(id).Roguelike!.Kind);
            Assert.Null(duel.Plan.SideB[0].Level);                                    // a character seat has its own level
            Assert.Equal(Def(id).Build.SchoolId, duel.Plan.SideB[0].School);
        }
        Assert.Equal(allowed.Split(',').OrderBy(x => x), seen.OrderBy(x => x));       // exactly these, and all of them turn up (the roll is not stuck)
    }

    [Fact]
    public void ARegularSeatFromTwoEnemies_TakesTheNearestBand_TwoDifferentOnes()
    {
        // A level in no regular band, at or above the two-enemy threshold (20), seats the two nearest bands. Level 30 lies between the Sleepy Pickpocket (22-27, three away) and the
        // Flaming Courier (31-36, one away). Level 45: only the Tin-Foil Knight (45-50) holds it, so the second seat is the next nearest, the Pebble Pirate (38-44, one away).
        var at30 = new HashSet<string>();
        var at45 = new HashSet<string>();
        int two30 = 0;
        for (int seed = 1; seed <= 120; seed++)
        {
            // Level 30 is the mid band (E1/U12): only the seeds that seated TWO enemies exercise the two-nearest-band rule.
            var d30 = RunDuels.Duel(RunAt(30, seed), Fx.Node(30), Pack, 0.0);
            if (d30.Plan.SideB.Count == 2)
            {
                two30++;
                Assert.Equal(2, Ids(d30).Distinct().Count());                          // never the same character twice while another is as near
                at30.UnionWith(Ids(d30));
            }
            var d45 = RunDuels.Duel(RunAt(45, seed), Fx.Node(45), Pack, 0.0);          // level 45 (> 30): always two
            Assert.Equal(new[] { "rogue.tin-foil-knight", "rogue.pebble-pirate" }, Ids(d45));
            at45.UnionWith(Ids(d45));
        }
        Assert.True(two30 > 20);                                                       // the mid band really seated two often enough to cover both bands
        Assert.Equal(new[] { "rogue.flaming-courier", "rogue.sleepy-pickpocket" }, at30.OrderBy(x => x));
        Assert.Equal(2, at45.Count);
    }

    [Fact]
    public void AnEliteSeat_IsAnEliteCharacter_NeverTheGhostWifeOutsideTheBossNode()
    {
        // Level 8: one seat, the Honking Bugle (6-10). Level 20: the Tea-Kettle Tyrant (26-32, six away) then the Honking Bugle. Level 45: the Rented Spook (40-50) holds it;
        // the ghost wife (45-45) would too, but she is the boss node's.
        for (int seed = 1; seed <= 40; seed++)
        {
            Assert.Equal(new[] { "rogue.honking-bugle" }, Ids(RunDuels.Duel(RunAt(8, seed), Fx.Node(8), Pack, 1.0)));
            Assert.Equal(new[] { true }, RunDuels.Duel(RunAt(8, seed), Fx.Node(8), Pack, 1.0).EnemyElite);
            // Level 20 is the mid band (E1/U12): check the two-elite pair only on the seeds that seated two.
            var e20 = RunDuels.Duel(RunAt(20, seed), Fx.Node(20), Pack, 1.0);
            if (e20.Plan.SideB.Count == 2) Assert.Equal(new[] { "rogue.tea-kettle-tyrant", "rogue.honking-bugle" }, Ids(e20));
            Assert.Equal(new[] { "rogue.rented-spook", "rogue.tea-kettle-tyrant" }, Ids(RunDuels.Duel(RunAt(45, seed), Fx.Node(45), Pack, 1.0)));
        }
        // CONTROL: at chance 0 the same nodes seat regulars, so the elites above are the flag's doing.
        Assert.All(Ids(RunDuels.Duel(RunAt(20), Fx.Node(20), Pack, 0.0)), id => Assert.Equal(RoguelikeKind.Regular, Def(id).Roguelike!.Kind));
        Assert.True(RunEnemies.IsBossSeat("rogue.the-late-missus-drudge") && RunEnemies.IsBossSeat("rogue.grimble-drudge") && !RunEnemies.IsBossSeat("rogue.rented-spook"));
    }

    [Theory]
    [InlineData(12, "rogue.lord-deadly-berry")]
    [InlineData(31, "rogue.dr-von-sparkenstein")]
    [InlineData(43, "rogue.scales-of-justice-sphinx")]
    public void ADungeonsMiniboss_AndAMysteryMiniboss_AreTheMinibossOfTheBand(int level, string miniboss)
    {
        var fights = RunEvents.DungeonFights(RunAt(level), Fx.Node(level, EventKind.Dungeon, 11), Pack);
        Assert.Equal(new[] { miniboss }, Ids(fights[2].Duel));
        Assert.Equal(new[] { false }, fights[2].Duel.EnemyElite);
        Assert.All(Ids(fights[0].Duel), id => Assert.Equal(RoguelikeKind.Regular, Def(id).Roguelike!.Kind));
        Assert.All(Ids(fights[1].Duel), id => Assert.Equal(RoguelikeKind.Elite, Def(id).Roguelike!.Kind));
        Assert.Equal(new[] { miniboss }, Ids(RunDuels.ForMystery(RunAt(level), Fx.Node(level, EventKind.Mystery, 7), Pack, new MysteryOutcome(MysteryKind.Miniboss))));
        // CONTROL: the miniboss comes from the kind of the fight, not the level: a plain ambush at the same node has regulars only.
        Assert.All(Ids(RunDuels.ForMystery(RunAt(level), Fx.Node(level, EventKind.Mystery, 7), Pack, new MysteryOutcome(MysteryKind.Ambush) { Enemies = 3 }, 0.0)),
            id => Assert.Equal(RoguelikeKind.Regular, Def(id).Roguelike!.Kind));
    }

    [Fact]
    public void MysteryTeamAndAmbushEnemies_AreCharacters_ButTeammatesAndThePvPOpponentStayPlainWizards()
    {
        var run = RunAt(30, health: 600);
        var qm = Fx.Node(30, EventKind.Mystery, 7);
        var team = RunDuels.ForMystery(run, qm, Pack, new MysteryOutcome(MysteryKind.Team) { TeamSize = 3 }, 0.0);
        Assert.Equal(3, team.Plan.SideB.Count);
        Assert.All(team.Plan.SideB, s => Assert.NotNull(s.Character));
        Assert.Equal(3, Ids(team).Distinct().Count());
        Assert.All(team.Plan.SideA.Skip(1), t => { Assert.Null(t.Character); Assert.Equal(30, t.Level); });     // the teammates: plain wizards of the player's level (ruling CV)
        var ambush = RunDuels.ForMystery(run, qm, Pack, new MysteryOutcome(MysteryKind.Ambush) { Enemies = 4 }, 0.0);
        Assert.Equal(4, ambush.Plan.SideB.Count);
        Assert.All(ambush.Plan.SideB, s => Assert.NotNull(s.Character));
        // The PvP opponent of a question mark, and the PvP duel node: plain wizards at their levels (ruling CV).
        var pvp = RunDuels.ForMystery(run, qm, Pack, new MysteryOutcome(MysteryKind.PvP) { WizardLevel = 33 });
        Assert.Equal((null, 33), (pvp.Plan.SideB[0].Character, pvp.Plan.SideB[0].Level));
        Assert.Equal(DuelFormat.PvPAlternating, pvp.Plan.Format);
        var node = RunDuels.Duel(run, Fx.Node(30, EventKind.PvPDuel, 8), Pack);
        Assert.All(node.Plan.SideB, s => { Assert.Null(s.Character); Assert.Equal(30, s.Level); });
        // CONTROL: the same node as an ordinary duel does seat characters.
        Assert.All(RunDuels.Duel(run, Fx.Node(30, EventKind.Duel, 8), Pack).Plan.SideB, s => Assert.NotNull(s.Character));
    }

    [Fact]
    public void AFloorWithoutEnemiesInTheCardFile_SeatsPlainWizardsAsBefore()
    {
        // A floor with no characters in the card file (here Arc 2 of the pack without its enemies; every floor has them since 0.8.4.4): its duels, elites and dungeon are the
        // plain wizards of C4/C5, at the node's level.
        var run = RunAt(60, arc: 2);
        Assert.All(RunDuels.Duel(run, Fx.Node(60), Plain, 1.0).Plan.SideB, s => { Assert.Null(s.Character); Assert.Equal(60, s.Level); });
        Assert.All(RunEvents.DungeonFights(run, Fx.Node(60, EventKind.Dungeon, 11), Plain).SelectMany(f => f.Duel.Plan.SideB), s => { Assert.Null(s.Character); Assert.Equal(60, s.Level); });
        // CONTROL: the same calls in Arc 1 seat characters.
        Assert.All(RunDuels.Duel(RunAt(30), Fx.Node(30), Pack, 1.0).Plan.SideB, s => Assert.NotNull(s.Character));
    }

    [Fact]
    public void EveryOtherRollOfADuelIsAsBefore_OnlyTheEnemySeatsAreCharacters()
    {
        // The pack with and without the 17 enemies give the same seed, elite flags, player seat, teammates and seat count for every node, kind and seed:
        // the character pick has its own seed purpose ("rogue{i}{stage}") and moves no other roll. (The exact C4 values are pinned in MysteryDuelsTests.ExistingDuels_RollExactlyAsBefore.)
        int compared = 0, replaced = 0;
        foreach (int seed in Enumerable.Range(1, 25))
            foreach (int level in new[] { 1, 6, 12, 33, 47 })
            {
                var run = RunAt(level, seed);
                var qm = Fx.Node(level, EventKind.Mystery, 7);
                var pairs = new List<(RunDuelPlan A, RunDuelPlan B)>
                {
                    (RunDuels.Duel(run, Fx.Node(level), Pack), RunDuels.Duel(run, Fx.Node(level), Plain)),
                    (RunDuels.Duel(run, Fx.Node(level), Pack, 1.0), RunDuels.Duel(run, Fx.Node(level), Plain, 1.0)),
                    (RunDuels.ForMystery(run, qm, Pack, new MysteryOutcome(MysteryKind.Team) { TeamSize = 3 }), RunDuels.ForMystery(run, qm, Plain, new MysteryOutcome(MysteryKind.Team) { TeamSize = 3 })),
                    (RunDuels.ForMystery(run, qm, Pack, new MysteryOutcome(MysteryKind.Ambush) { Enemies = 3 }), RunDuels.ForMystery(run, qm, Plain, new MysteryOutcome(MysteryKind.Ambush) { Enemies = 3 })),
                    (RunDuels.ForMystery(run, qm, Pack, new MysteryOutcome(MysteryKind.Miniboss)), RunDuels.ForMystery(run, qm, Plain, new MysteryOutcome(MysteryKind.Miniboss))),
                };
                pairs.AddRange(RunEvents.DungeonFights(run, Fx.Node(level, EventKind.Dungeon, 9), Pack).Zip(RunEvents.DungeonFights(run, Fx.Node(level, EventKind.Dungeon, 9), Plain), (a, b) => (a.Duel, b.Duel)));
                foreach (var (a, b) in pairs)
                {
                    Assert.Equal(b.Plan.Seed, a.Plan.Seed);
                    Assert.Equal(b.EnemyElite, a.EnemyElite);
                    Assert.Equal(b.Plan.SideA, a.Plan.SideA);                               // the player's seat and every teammate, deck and all
                    Assert.Equal(b.Plan.SideB.Count, a.Plan.SideB.Count);
                    Assert.Equal((b.Plan.Format, b.Plan.Level), (a.Plan.Format, a.Plan.Level));
                    compared++;
                    replaced += a.Plan.SideB.Count(s => s.Character is not null);
                }
            }
        Assert.Equal(25 * 5 * 8, compared);
        Assert.True(replaced > 600);        // CONTROL: the characters really are in the plans being compared
    }

    [Fact]
    public void ARunsFightWithACharacterBuildsAndPlaysToTheEnd()
    {
        var run = RunAt(1, health: 415);
        var duel = RunDuels.Duel(run, Fx.Node(1), Pack, 0.0);
        var built = DuelSetup.Build(Pack, duel.Plan, new Seat(0, 0), _ => new GreedyAiController(Array.Empty<Spell>()));
        var bunny = Assert.Single(built.State.TeamB);
        Assert.Equal(("Wandering Dust Bunny", "death", 55, 55, 2), (bunny.Name, bunny.SchoolId, bunny.MaxHealth, bunny.Health, built.Seats.LevelOf(bunny)));
        Assert.Equal(12, bunny.Cards!.MainCount);                                       // its whole deck. E7 (U24): was 10; the dust-bunny deck was regenerated to 12 cards under the lane rule (E7-q4)
        // The Candlewick Scout resists fire by 10% and takes 10% more from ice (the "boost" of R4, since 0.8.4.4).
        var scout = DuelSetup.Build(Pack, RunDuels.Duel(RunAt(5), Fx.Node(5), Pack, 0.0).Plan, new Seat(0, 0), _ => new GreedyAiController(Array.Empty<Spell>())).State.TeamB[0];
        Assert.Equal((0.1, -0.1, 0.0), (scout.ResistFor("fire"), scout.ResistFor("ice"), scout.ResistFor("storm")));

        using var session = DuelSession.Start(Pack, duel);
        var steps = new List<DuelStep>();
        new AutoPlayer(session, AutoPlayer.Policy.Sensible, 5).Run(TimeSpan.FromSeconds(60), steps.Add);
        Assert.IsType<DuelStep.DuelOver>(steps[^1]);
        Assert.Contains(session.View.Wizards, w => w.Name == "Wandering Dust Bunny");
    }


    // ---- [user 2026-12-20] "make them fit in even if they are above level": the four picks above their arc's last map rows ----

    [Theory]
    [InlineData(1, "rogue.tin-foil-knight")]          // N-q51 item 6 (user 2026-12-20): the same fix for arc 1
    [InlineData(3, "rogue.ink-stained-clerk")]
    [InlineData(4, "rogue.living-room-rug-shark")]
    [InlineData(4, "rogue.museum-night-guard")]
    [InlineData(5, "rogue.gutter-gargoyle")]
    public void APickAboveTheLastRows_IsSeatedOnThemInSomeSeed_AtItsOwnLevelWithItsWholeDeck(int arc, string id)
    {
        var def = Def(id);
        int last = MapMaker.LevelOf(Arcs.For(arc), MapMaker.Rows - 1);  // row 14: the last with fights (row 15 is a campfire)
        Assert.True(def.Roguelike!.LastRows);
        Assert.True(def.Roguelike.BandFrom > MapMaker.LevelOf(Arcs.For(arc), MapMaker.Rows));      // its band lies above the rows
        for (int seed = 1; seed <= 400; seed++)
        {
            var run = Fx.RunOf("fire", last, health: 5000, seed: seed, arc: arc);
            foreach (var node in run.Map.Nodes.Where(n => n.Level == last && n.Kind == EventKind.Duel))
            {
                var seat = RunDuels.Duel(run, node, Pack).Plan.SideB.FirstOrDefault(s => s.Character == id);
                if (seat is null) continue;
                Assert.Equal(def.Build.Level, seat.CardLevelCap);           // its own level: no card of its deck is taken away
                return;
            }
        }
        Assert.Fail($"{id} is never seated on the last rows of arc {arc} in 400 seeds");
    }

    [Fact]
    public void OnlyTheLastRowsOfEachArc_SeatTheFive_AndEverybodyElseSitsWhereTheySatBefore()
    {
        // The rule taken away: the card file as before the ruling.
        var before = Pack with { Characters = Pack.Characters.Select(c => c.Roguelike is { LastRows: true } r ? c with { Roguelike = r with { LastRows = false } } : c).ToList() };
        Assert.Equal(5, Pack.Characters.Count(c => c.Roguelike is { LastRows: true }));     // the four of arcs 2 to 5 and Tin-Foil Knight of arc 1
        var rolls = Enumerable.Range(0, 64).Select(i => i / 64.0).ToArray();
        foreach (var arc in Arcs.All)
            foreach (var kind in new[] { RoguelikeKind.Regular, RoguelikeKind.Elite, RoguelikeKind.Miniboss })
                for (int row = 1; row <= MapMaker.Rows + 1; row++)
                {
                    int level = row <= MapMaker.Rows ? MapMaker.LevelOf(arc, row) : arc.BossMinLevel;
                    var now = rolls.Select(r => RunEnemies.Pick(Pack, arc.Number, level, kind, r, Array.Empty<string>())).ToArray();
                    var old = rolls.Select(r => RunEnemies.Pick(before, arc.Number, level, kind, r, Array.Empty<string>())).ToArray();
                    if (RunEnemies.OnTheLastRows(arc.Number, level) && kind == RoguelikeKind.Regular)
                    {
                        var marked = Pack.Characters.Where(c => c.Roguelike is { LastRows: true } r && r.Arc == arc.Number).Select(c => c.Id);
                        Assert.Equal(old.Distinct().Concat(marked).Order(), now.Distinct().Order());       // the same ones as before, and the marked ones beside them
                    }
                    else Assert.Equal(old, now);                                                            // every roll seats the same one as before
                }
        // Control: the rule sees only the last rows' levels (arc 1: rows 14 and 15 are levels 39 to 42, where Tin-Foil Knight, 45 to 50, now sits too).
        Assert.True(RunEnemies.OnTheLastRows(1, 39));
        Assert.True(RunEnemies.OnTheLastRows(1, 42));
        Assert.False(RunEnemies.OnTheLastRows(1, 38));
        Assert.False(RunEnemies.OnTheLastRows(1, 45));                   // the boss node
        Assert.False(RunEnemies.OnTheLastRows(3, 121));
        Assert.True(RunEnemies.OnTheLastRows(3, 122));
        Assert.True(RunEnemies.OnTheLastRows(3, 123));
        Assert.False(RunEnemies.OnTheLastRows(3, 125));                  // the boss node
    }
}
