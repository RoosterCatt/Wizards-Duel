using System.IO;
using System.Collections.Generic;
using System;
using System.Linq;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// [E7c/U43] Live card levels in SOLO play: the game re-levels pooled cards from the LIVE roguelike pool file's lanes (<see cref="RunPools.CardLanes"/> fed into
/// <see cref="SampleContent.PackWithLanes"/>), while ONLINE play keeps the built-in <see cref="SampleContent.StarterPack"/> (the embedded card-lanes.json) so every computer agrees and the
/// GameStamp does not move. Each rule has a control that fails if the rule breaks. These are the pure Content/Play halves of the E7c test plan (items 1, 2, 3 and 5); the per-game getter
/// and stamp machinery (items 4 and 6) are the game-screen tests.
/// </summary>
public class LiveSoloLevelsTests
{
    // A pool fixture that MOVES three real cards off their shipped lanes: death.three-day-flu (shipped 33) -> 7, death.mortal-snare (shipped 0) -> 2, and the
    // universal-only sun.reading-glasses (shipped 5) -> 9 via the universal pool. Built with RunPools.Parse (no disk).
    private const string MoveFixture = """
        {"format":"wizardsduel-roguelike-pools","version":1,
         "spells":{"universal":{"9":["sun.reading-glasses"]},
                   "pools":{"death":{"7":["death.three-day-flu"],"2":["death.mortal-snare"]}}},
         "bazaar":{"universal":{},"pools":{},"prices":{}},
         "gear":{"pools":{}}}
        """;

    // ============================================================ item 1: the solo pack re-levels, the built-in pack does not ============================================================

    [Fact]
    public void Item1_SoloPack_shows_the_moved_lane_as_Level_and_PvPLevel_while_the_built_in_pack_is_unchanged()
    {
        var pools = RunPools.Parse(MoveFixture)!;
        var solo = SampleContent.PackWithLanes(pools.CardLanes());
        var builtIn = SampleContent.StarterPack;

        // A PvP card moved to lane 7: both the level box and the PvP level become 7 in the SOLO pack.
        Assert.Equal(7, solo.Spell("death.three-day-flu").Level);
        Assert.Equal(7, solo.Spell("death.three-day-flu").PvPLevel);

        // A card moved to lane 2: the box shows 2 in the SOLO pack (shipped lane was 0).
        Assert.Equal(2, solo.Spell("death.mortal-snare").Level);

        // A universal-only card moved to lane 9: the box shows 9 in the SOLO pack.
        Assert.Equal(9, solo.Spell("sun.reading-glasses").Level);

        // CONTROL: the BUILT-IN (online) pack is untouched by the fixture — three-day-flu keeps its shipped lane 33 on both fields; mortal-snare its shipped lane 0.
        Assert.Equal(33, builtIn.Spell("death.three-day-flu").Level);
        Assert.Equal(33, builtIn.Spell("death.three-day-flu").PvPLevel);
        Assert.Equal(0, builtIn.Spell("death.mortal-snare").Level);
        Assert.Equal(5, builtIn.Spell("sun.reading-glasses").Level);

        // CONTROL (not vacuous): the same assertion the solo pack passes FAILS on the built-in pack — the box did NOT move to 7 there.
        Assert.NotEqual(7, builtIn.Spell("death.three-day-flu").Level);
    }

    // ============================================================ item 3: the online path keeps the built-in levels ============================================================

    [Fact]
    public void Item3_OnlinePath_uses_the_built_in_pack_so_a_moved_fixture_does_not_change_it()
    {
        var pools = RunPools.Parse(MoveFixture)!;
        var solo = SampleContent.PackWithLanes(pools.CardLanes());

        // The pack the ONLINE consumers hold (HostLobby.Open / GuestLobby.Join / the lobby modes page are all wired to SampleContent.StarterPack).
        var online = SampleContent.StarterPack;

        Assert.Equal(33, online.Spell("death.three-day-flu").Level);       // online: the embedded lane, even though a moved fixture is present
        Assert.Equal(7, solo.Spell("death.three-day-flu").Level);          // CONTROL: the solo path with the same fixture shows the moved lane
    }

    // ============================================================ item 2: CardLanes() reproduces the SpellLane rule ============================================================

    // death.alpha is in the death pool at lanes 8 AND 5 (lowest wins -> 5) and in universal at 3 (school wins over universal); death.beta only in death pool lane 8; fire.gamma only in the
    // fire pool lane 3; fire.delta only in universal lane 4 (universal fallback). storm.zeta is in NO pool.
    private const string RuleFixture = """
        {"format":"wizardsduel-roguelike-pools","version":1,
         "spells":{"universal":{"3":["death.alpha"],"4":["fire.delta"]},
                   "pools":{"death":{"8":["death.alpha","death.beta"],"5":["death.alpha"]},"fire":{"3":["fire.gamma"]}}},
         "bazaar":{"universal":{},"pools":{},"prices":{}},
         "gear":{"pools":{}}}
        """;

    [Fact]
    public void Item2_CardLanes_resolves_school_over_universal_lowest_on_dup_universal_fallback_and_omits_unpooled()
    {
        var lanes = RunPools.Parse(RuleFixture)!.CardLanes();

        Assert.Equal(5, lanes["death.alpha"]);     // school pool wins over universal (3), lowest death lane (5 over 8) on the dup
        Assert.Equal(8, lanes["death.beta"]);       // its only death-pool lane
        Assert.Equal(3, lanes["fire.gamma"]);       // its only fire-pool lane
        Assert.Equal(4, lanes["fire.delta"]);       // universal fallback (no fire pool entry)

        // CONTROL: a card the fixture does not pool is absent from the map, and the map holds exactly the four pooled ids.
        Assert.False(lanes.ContainsKey("storm.zeta"));
        Assert.Equal(4, lanes.Count);
    }

    // ============================================================ item 5: a solo-built deck is refused gracefully by the online (built-in) check ============================================================

    [Fact]
    public void Item5_A_deck_legal_under_live_solo_levels_is_refused_with_a_message_not_an_exception_under_the_built_in_check()
    {
        var builtIn = SampleContent.StarterPack;

        // A school with two PvP cards whose BUILT-IN PvP level is above the test level (10), at least one an attack.
        var group = builtIn.Spells
            .Where(s => s.GoesInDecks && !s.ItemOnly && s.AllowedInPvP && s.PvPLevel is >= 20)
            .GroupBy(s => s.SchoolId)
            .First(g => g.Any(s => s.IsDamaging) && g.Count() >= 2);
        string school = group.Key;
        var highAttack = group.First(s => s.IsDamaging);
        var highOther = group.First(s => s.Id != highAttack.Id);

        // The SOLO pack puts both of those cards at lane 1 (legal from level 1), as the website placement would.
        var solo = SampleContent.PackWithLanes(new Dictionary<string, int> { [highAttack.Id] = 1, [highOther.Id] = 1 });

        // A home-made deck of only those cards (built in the solo editor): copies up to the per-card limit.
        var deck = DeckRules.New("own.solo", "Solo built", school);
        for (int i = 0; i < DeckRules.MaxSchoolCopies; i++) deck = DeckRules.Add(deck, highAttack, treasure: false);
        for (int i = 0; i < DeckRules.MaxSchoolCopies; i++) deck = DeckRules.Add(deck, highOther, treasure: false);

        const int level = 10;

        // CONTROL — under the LIVE solo levels the deck is perfectly fine: nothing left out, and it can be played.
        Assert.Null(DeckRules.LeftOutInPvP(solo, deck, level));
        Assert.True(DeckRules.IsAllowed(solo.Spell(highAttack.Id), DuelFormat.PvPAlternating, level));
        Assert.True(DeckRules.CanBePlayed(solo, deck, DuelFormat.PvPAlternating, level));

        // Taken ONLINE (the net lobby checks with the built-in pack): the over-level cards are REFUSED, with a readable message that names the card — never an exception.
        string? message = DeckRules.LeftOutInPvP(builtIn, deck, level);
        Assert.NotNull(message);
        Assert.Contains(highAttack.FullName, message);
        Assert.False(DeckRules.IsAllowed(builtIn.Spell(highAttack.Id), DuelFormat.PvPAlternating, level));
        Assert.False(DeckRules.CanBePlayed(builtIn, deck, DuelFormat.PvPAlternating, level));   // the whole deck is over level -> cannot be played at all

        // And starting a duel from that deck on the built-in pack does NOT throw: the engine leaves the over-level cards out, it never crashes.
        using var session = DuelSession.Start(builtIn, new DuelChoices
        {
            PlayerSchool = school,
            OpponentSchool = school,
            Format = DuelFormat.PvPAlternating,
            Level = level,
            PlayerName = "Tester",
            Decks = new Dictionary<string, Deck> { [school] = deck },
        });
        Assert.NotNull(session);
    }

    // ============================================================ E7c-q2: the deck-problem HINT reads the cards the duel is played with ============================================================

    [Fact]
    public void E7cq2_DeckBook_Problem_judges_the_deck_by_the_cards_it_is_given_so_an_online_hint_uses_built_in_levels_not_the_live_solo_ones()
    {
        var builtIn = SampleContent.StarterPack;
        var group = builtIn.Spells
            .Where(s => s.GoesInDecks && !s.ItemOnly && s.AllowedInPvP && s.PvPLevel is >= 20)
            .GroupBy(s => s.SchoolId)
            .First(g => g.Any(s => s.IsDamaging) && g.Count() >= 2);
        string school = group.Key;
        var highAttack = group.First(s => s.IsDamaging);
        var highOther = group.First(s => s.Id != highAttack.Id);
        var solo = SampleContent.PackWithLanes(new Dictionary<string, int> { [highAttack.Id] = 1, [highOther.Id] = 1 });
        const int level = 10;

        string folder = Path.Combine(Path.GetTempPath(), "wd-e7cq2-" + Guid.NewGuid().ToString("N"));
        try
        {
            // The player's book is made with the LIVE solo pack (as OpenDecks does), and the chosen deck is the over-level pair of cards.
            var book = new DeckBook(solo, folder, "Tester");
            var deck = book.Create(school, "Solo built");
            for (int i = 0; i < DeckRules.MaxSchoolCopies; i++) deck = DeckRules.Add(deck, highAttack, treasure: false);
            for (int i = 0; i < DeckRules.MaxSchoolCopies; i++) deck = DeckRules.Add(deck, highOther, treasure: false);
            book.Update(deck);
            book.Choose(deck);

            // CONTROL: judged by its own (live solo) cards, and when no cards are given, the deck is fine -> no problem. The old hint behaved exactly like this online.
            Assert.Null(book.Problem(school, DuelFormat.PvPAlternating, level));
            Assert.Null(book.Problem(school, DuelFormat.PvPAlternating, level, solo));

            // THE FIX: judged by the built-in cards the online lobby really plays with, the same deck warns BEFORE ready-up.
            Assert.NotNull(book.Problem(school, DuelFormat.PvPAlternating, level, builtIn));
            Assert.False(DeckRules.CanBePlayed(builtIn, deck, DuelFormat.PvPAlternating, level));   // the real enforcement agrees with the hint

            // CONTROL: PvE ignores the PvP level, so the built-in cards raise no problem there; and a random school is never a problem.
            Assert.Null(book.Problem(school, DuelFormat.PvE, level, builtIn));
            Assert.Null(book.Problem(null, DuelFormat.PvPAlternating, level, builtIn));
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }
    }
}
