using ArcanaDuel.App.Logic.Career;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Lanes;
using ArcanaDuel.Play.Sound;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>Monster Lanes on the screen (user, 2026-12-29): the deck page, the board, and the way there and back. Settings are saved in a folder of its own.</summary>
[Collection("GlSounds")]
public sealed class LaneGlTests : IDisposable
{
    private static readonly ContentPack Pack = LanePack.Make(SampleContent.StarterPack);
    private readonly string _at = Path.Combine(Path.GetTempPath(), "wd-lanes-" + Guid.NewGuid().ToString("N"));
    private readonly List<AppRouter> _routers = new();

    public void Dispose()
    {
        foreach (var r in _routers) r.SaveAndClose();
        GameModes.WithLanes = false;
        try { if (Directory.Exists(_at)) Directory.Delete(_at, true); } catch (IOException) { }
    }

    private static void Draw(CareerPage page) => ChromeSheet.Render(new CareerView(page), 1280, 720);
    private static bool Orange(byte[] shot, int x, int y, int wide) { int i = (y * wide + x) * 4; return shot[i] > 215 && shot[i + 1] is > 135 and < 190 && shot[i + 2] < 80; }
    private static LanePage New(int seed = 3) => new(Pack, LaneDeck.Starter(), LaneDeck.Random(Pack, seed), Difficulty.Medium, seed);

    /// <summary>Lets the match go on for so many steps.</summary>
    private static void Run(LanePage page, int steps)
    {
        for (int to = page.Match.Now + steps, tries = 0; page.Match.Now < to && page.Match.Result is null && tries < 200_000; tries++)
        {
            int now = page.Match.Now;
            page.Tick(.1);
            if (page.Match.Now == now) Thread.Sleep(1);
        }
    }

    // ---- the deck page

    [Fact]
    public void The_deck_page_adds_takes_out_and_says_why_not()
    {
        var page = new LaneSetup(Pack, null, Difficulty.Medium);
        int kept = 0, fights = 0;
        page.Changed += () => kept++;
        page.FightWanted += () => fights++;
        Draw(page);
        Assert.Null(page.Deck.WhyNot(Pack));                       // the starter set can be played at once
        string first = page.Deck.Monsters[0];
        Assert.True(page.Click("LaneMine_0"));
        Assert.DoesNotContain(first, page.Deck.Monsters);
        Assert.Equal(1, kept);
        Draw(page);
        page.Click("LaneFight");
        Assert.Equal(0, fights);                                   // seven monsters are no deck
        page.Toggle(first);
        page.Toggle(LaneCards.All.First(c => !page.Deck.Monsters.Contains(c.Id)).Id);       // a ninth one: refused
        Assert.Equal(LaneCards.DeckSize, page.Deck.Monsters.Count);
        Draw(page);
        page.Click("LaneFight");
        Assert.Equal(1, fights);
    }

    [Fact]
    public void Guards_never_cost_more_than_ten_points()
    {
        var page = new LaneSetup(Pack, null, Difficulty.Medium);
        page.Show(LaneSetup.Shelf.Guards);
        Draw(page);
        Assert.True(page.Click("LaneMyGuard_2"));
        Draw(page);
        foreach (var dear in Pack.Minions.Where(m => LaneCards.GuardCost(m) > 2)) page.Toggle(dear.Id);        // 2 points are left; the ones that are in come out
        Assert.Null(page.Deck.WhyNot(Pack));
        Assert.True(page.Deck.Guards.Sum(g => LaneCards.GuardCost(Pack.Minions.First(m => m.Id == g))) <= LaneCards.GuardPoints);
    }

    [Fact]
    public void A_kept_deck_with_things_that_are_gone_still_opens()
    {
        var page = new LaneSetup(Pack, new LaneDeck("nonsense", ["minion.gone", "minion.fairy"], ["rogue.gone", LaneCards.All[0].Id, LaneCards.All[0].Id]), Difficulty.Hard);
        Draw(page);
        Assert.Equal("fire", page.Deck.School);
        Assert.Equal(["minion.fairy"], page.Deck.Guards);
        Assert.Equal([LaneCards.All[0].Id], page.Deck.Monsters);
    }

    [Fact]
    public void Every_page_of_all_shelves_can_be_drawn()
    {
        foreach (var shelf in Enum.GetValues<LaneSetup.Shelf>())
        {
            var page = new LaneSetup(Pack, null, Difficulty.Medium);
            page.Show(shelf);
            var seen = new HashSet<string>();
            for (int i = 0; i < 8; i++)
            {
                Draw(page);
                seen.UnionWith(page.Kit.Hots.Select(h => h.Id).Where(id => id.StartsWith(shelf switch { LaneSetup.Shelf.Guards => "LaneGuard_", LaneSetup.Shelf.Spells => "LaneSpell_", _ => "LaneCard_" }, StringComparison.Ordinal)));
                page.Wheel(-1);
            }
            Assert.Equal(shelf switch { LaneSetup.Shelf.Guards => Pack.Minions.Count, LaneSetup.Shelf.Spells => LaneSpells.All.Count, _ => LaneCards.All.Count }, seen.Count);
        }
    }

    [Fact]
    public void Deck_and_difficulty_are_kept_in_the_settings()
    {
        var deck = LaneDeck.Random(Pack, 8);
        Assert.NotEqual(LaneSpells.Starter, deck.Spells);
        Assert.True(new Settings { LaneDeck = deck, LaneDifficulty = Difficulty.Hard }.Save(_at));
        var back = Settings.Load(_at);
        Assert.Equal((deck.School, Difficulty.Hard), (back.LaneDeck!.School, back.LaneDifficulty));
        Assert.Equal(deck.Guards, back.LaneDeck.Guards);
        Assert.Equal(deck.Monsters, back.LaneDeck.Monsters);
        Assert.Equal(deck.Spells, back.LaneDeck.Spells);
        Assert.Equal(LaneSpells.Starter, Settings.Parse("{\"lanes\": {\"school\": \"ice\", \"guards\": [], \"monsters\": []}}").LaneDeck!.Spells);       // from before there were any
        var old = Settings.Parse("{\"lanes\": 5, \"laneDifficulty\": \"7\"}");
        Assert.Equal((null, Difficulty.Medium), (old.LaneDeck, old.LaneDifficulty));
        Assert.Null(Settings.Parse("{}").LaneDeck);
    }

    [Fact]
    public void Only_the_monsters_of_one_type_are_shown_when_it_is_picked_and_each_says_what_it_does()
    {
        var page = new LaneSetup(Pack, null, Difficulty.Medium);
        Draw(page);
        Assert.True(page.Click("LaneKind_Heal"));
        var seen = new HashSet<string>();
        for (int i = 0; i < 4; i++) { Draw(page); seen.UnionWith(page.Kit.Hots.Select(h => h.Id).Where(id => id.StartsWith("LaneCard_", StringComparison.Ordinal)).Select(id => id["LaneCard_".Length..])); page.Wheel(-1); }
        Assert.Equal(LaneCards.All.Where(c => c.Kind == LaneKind.Heal).Select(c => c.Id).Order(), seen.Order());
        foreach (var card in LaneCards.All)
        {
            var moves = LaneWords.Of(Pack, card);
            Assert.NotEmpty(moves);
            Assert.All(moves, m => Assert.False(string.IsNullOrWhiteSpace(m.Does), $"{card.Id} {m.Spell.Id}"));
            // Each does the work of its type, but no longer all with the same spell (user, 2026-12-30: "some level of variety").
            if (card.Kind == LaneKind.Heal) Assert.Contains(moves, m => m.Spell.Mode is TargetMode.AllAllies or TargetMode.SelfOrAlly && m.Does.StartsWith("Heals", StringComparison.Ordinal));
            if (card.Kind == LaneKind.Defend) Assert.Contains(moves, m => m.Spell.Effects.Any(e => e is ShieldEffect or AbsorbEffect or WeaknessEffect));
        }
    }

    [Fact]
    public void The_minions_come_by_cost_with_every_type_on_the_first_page_and_one_type_can_be_picked()
    {
        var page = new LaneSetup(Pack, null, Difficulty.Medium);
        page.Show(LaneSetup.Shelf.Guards);
        string[] Shown() => [.. page.Kit.Hots.Select(h => h.Id).Where(id => id.StartsWith("LaneGuard_", StringComparison.Ordinal)).Select(id => id["LaneGuard_".Length..]).Distinct()];
        Draw(page);
        Assert.Equal([LaneKind.Attack, LaneKind.Defend, LaneKind.Heal, LaneKind.Support], Shown().Select(id => LaneMinions.Of(id).Kind).Distinct().Order());
        Assert.True(page.Click("LaneSaved"));       // the switch still has its place
        foreach (var kind in new[] { LaneKind.Attack, LaneKind.Defend, LaneKind.Heal, LaneKind.Support })
        {
            Assert.True(page.Click($"LaneGuardKind_{kind}"));
            var seen = new HashSet<string>();
            for (int i = 0; i < 4; i++) { Draw(page); seen.UnionWith(Shown()); page.Wheel(-1); }
            Assert.Equal(LaneMinions.All.Where(m => m.Kind == kind).Select(m => m.Id).Order(), seen.Order());
        }
        Assert.DoesNotContain(page.Kit.Hots, h => h.Id is "LaneGuardKind_Boss" or "LaneGuardKind_Miniboss");
        Assert.True(page.Click("LaneGuardKind_all"));
    }

    [Fact]
    public void Every_wizard_opens_the_deck_it_was_left_with()
    {
        var ice = LaneDeck.Random(Pack, 8) with { School = "ice" };
        var page = new LaneSetup(Pack, null, Difficulty.Medium) { Kept = new Dictionary<string, LaneDeck> { ["ice"] = ice } };
        Draw(page);
        page.Click("LaneMine_0");
        var fire = page.Deck.Monsters;
        Draw(page);
        Assert.True(page.Click("LaneSchool_ice"));
        Assert.Equal(("ice", 8), (page.Deck.School, page.Deck.Monsters.Count));
        Assert.Equal(ice.Monsters, page.Deck.Monsters);
        Draw(page);
        page.Click("LaneSchool_storm");                             // a new one begins with what is there
        Assert.Equal(ice.Monsters, page.Deck.Monsters);
        Draw(page);
        page.Click("LaneSchool_fire");
        Assert.Equal(fire, page.Deck.Monsters);
        // A deck that was swapped by mistake comes back.
        Draw(page);
        page.Click("LaneSurprise");
        Assert.Equal("fire", page.Deck.School);                     // the wizard stays, or another one would lose its deck
        Assert.NotEqual(fire, page.Deck.Monsters);
        Draw(page);
        Assert.True(page.Click("LaneUndo"));
        Assert.Equal(fire, page.Deck.Monsters);
    }

    [Fact]
    public void The_mouse_on_a_minion_or_a_wizard_shows_what_they_cast()
    {
        var page = new LaneSetup(Pack, null, Difficulty.Medium);
        page.Show(LaneSetup.Shelf.Guards);
        foreach (string spot in new[] { "LaneGuard_", "LaneMyGuard_1", "LaneSchool_ice", "LaneMine_0", "LaneFight" })
        {
            Draw(page);
            var hot = page.Kit.Hots.Last(h => h.Id.StartsWith(spot, StringComparison.Ordinal));
            (page.Kit.MouseX, page.Kit.MouseY) = (hot.X + hot.W / 2, hot.Y + 8);
            Draw(page);
            page.Tick(.5);
            Draw(page);
            page.Tick(.5);
            Draw(page);
            Assert.Equal(spot == "LaneFight" ? null : hot.Id, page.Told);
        }
    }

    /// <summary>Everything about a card, a minion or a wizard is large enough to read and fits on the smallest page.</summary>
    [Fact]
    public void What_a_card_tells_fits_on_the_page()
    {
        var page = new LaneSetup(Pack, null, Difficulty.Medium);
        Draw(page);
        var look = new LaneLook(page.Kit, LanePack.Make(Pack));
        foreach (var told in ArcanaDuel.Core.Spell.SevenSchools.Select(look.OfWizard).Concat(LaneCards.All.Select(look.Of)).Concat(Pack.Minions.Select(look.Of)))
        {
            Assert.True(told.H <= 1060, $"{told.Name}: {told.H}");
            Assert.Equal(told.Moves.Count, told.Lines.Count);
            foreach (string line in told.Lines.SelectMany(l => l)) Assert.True(page.Kit.SignsWide(line, 19) < (LaneLook.AboutW - 146) * 1.4, $"{told.Name}: {line}");
        }
    }

    /// <summary>Monsters of one side that walk close together are beside each other, not one pile (video of 2026-12-30, 23:10).</summary>
    [Fact]
    public void Who_walks_together_is_seen_one_by_one()
    {
        var page = new LanePage(Pack, LaneDeck.Starter(), LaneDeck.Starter(), Difficulty.Easy, 3);
        page.Tick(.2);
        for (int i = 0; i < 3; i++)
        {
            page.Match.Side(0).Pips = 10 * LaneRules.Pip;
            page.Pick(i % LaneRules.Hand);
            Assert.True(page.PlayInto(1));
            for (int t = 0; t < 3; t++) page.Tick(.1);
        }
        var mine = page.Match.Monsters.Where(m => m.Side == 0 && m.State != LaneState.Fighting).ToArray();
        Assert.True(mine.Length >= 2);
        foreach (var a in mine)
            foreach (var b in mine.Where(b => b.Id != a.Id))
                Assert.True(Math.Abs(page.SpotOf(a).X - page.SpotOf(b).X) > 35 || Math.Abs(page.SpotOf(a).Y - page.SpotOf(b).Y) > 40);
    }

    /// <summary>User, 2026-12-30: "it should indicate when a spot is taken out with like a clear x or something".</summary>
    [Fact]
    public void Who_is_beaten_leaves_a_cross_on_the_place()
    {
        var page = LaneShots.Played(Pack, 2, 20);
        var me = new LaneComputer(0, Difficulty.Medium, 11);
        LaneFight? seen = null;
        for (int guard = 0; seen is null && page.Match.Result is null && guard < 200_000; guard++)
        {
            int now = page.Match.Now;
            page.Tick(.05);
            if (page.Match.Now == now) Thread.Sleep(1);
            else me.Think(page.Match);
            seen = page.Match.Fights.FirstOrDefault(f => page.OutOf(f).Count > 0);
        }
        Assert.NotNull(seen);
        Draw(page);
        Assert.All(page.OutOf(seen), o => Assert.DoesNotContain(seen.Places, p => p.Side == o.Side && p.Place == o.Place && page.Match.Monster(p.Id) is not null));
    }

    [Fact]
    public void A_monster_that_is_not_mine_yet_stays_out_and_what_was_opened_closes_again()
    {
        var starter = LaneDeck.Starter();
        string theirs = LaneCards.All.First(c => !starter.Monsters.Contains(c.Id)).Id;
        var page = new LaneSetup(Pack, null, Difficulty.Medium) { Owns = starter.Monsters.Contains };
        Draw(page);
        page.Click("LaneMine_0");
        page.Toggle(theirs);
        Assert.DoesNotContain(theirs, page.Deck.Monsters);
        page.Toggle(starter.Monsters[0]);
        Assert.Null(page.Deck.WhyNot(Pack));
        page.Click("LaneSurprise");
        Assert.All(page.Deck.Monsters, m => Assert.Contains(m, starter.Monsters));
        Assert.Null(page.Deck.WhyNot(Pack));
        var opened = starter with { Monsters = [theirs, .. starter.Monsters.Skip(1)] };
        var closed = opened.With(starter.Monsters.Contains);
        Assert.Null(closed.WhyNot(Pack));
        Assert.DoesNotContain(theirs, closed.Monsters);
        Assert.Same(opened, opened.With(_ => true));                                     // CONTROL
    }

    [Fact]
    public void Two_against_two_has_one_guard_of_its_own_and_its_points_are_pips()
    {
        var page = new LaneSetup(Pack, null, Difficulty.Medium);
        page.Show(LaneSetup.Shelf.Guards);
        Draw(page);
        var three = page.Deck.Guards;
        Assert.True(page.Click("LaneSaved"));
        Assert.False(page.Saved);
        Assert.True(page.Click("LaneTwo"));
        Draw(page);
        Assert.DoesNotContain(page.Kit.Hots, h => h.Id == "LaneSaved");                  // in a team it is always so
        var dear = Pack.Minions.First(m => LaneCards.GuardCost(m) == 8);
        page.Toggle(dear.Id);                                                            // takes the place of the one before
        Assert.Equal((dear.Id, three.Count), (page.Deck.TeamGuard, page.Deck.Guards.Count));
        Assert.Equal(2 * LaneRules.Pip, page.Deck.ForTeam().FirstPips(Pack, team: true, saved: false));
        page.Toggle(dear.Id);
        Assert.Equal(10 * LaneRules.Pip, page.Deck.ForTeam().FirstPips(Pack, team: true, saved: false));
        Assert.True(page.Click("LaneOne"));
        Assert.Equal(three, page.Deck.Guards);
        Assert.True(new Settings { LaneDeck = page.Deck with { TeamGuard = dear.Id }, LaneTeams = true, LaneSaved = false, LaneSpeed = PlaySpeed.Fast }.Save(_at));
        var back = Settings.Load(_at);
        Assert.Equal((dear.Id, true, false, PlaySpeed.Fast), (back.LaneDeck!.TeamGuard, back.LaneTeams, back.LaneSaved, back.LaneSpeed));
        Assert.Equal((null, false, true, PlaySpeed.Normal), (Settings.Parse("{\"lanes\": {\"school\": \"ice\", \"guards\": [], \"monsters\": []}, \"laneSpeed\": \"2\"}") is var old ? (old.LaneDeck!.TeamGuard, old.LaneTeams, old.LaneSaved, old.LaneSpeed) : default));
    }

    // ---- four players, ghosts, overtime and speeds

    [Fact]
    public void A_team_of_mine_and_the_computers_is_drawn_and_can_be_won()
    {
        var page = new LanePage(Pack, LaneDeck.RandomTeams(Pack, 3), Difficulty.Medium, 3);
        Draw(page);
        Run(page, 300);
        Draw(page);
        Assert.Equal(4, page.Kit.Hots.Count(h => h.Id.StartsWith("Who_", StringComparison.Ordinal) && page.Match.Defenders(0).Any(d => h.Id == $"Who_{d.Id}")));
        Assert.Contains(page.Match.Monsters, m => m.Player == 2);                        // my partner plays
        page.Match.GiveUp(1);
        Draw(page);
        Assert.Contains("gave up", page.EndWords());
    }

    [Fact]
    public void Whoever_finds_no_place_walks_straight_through_and_is_seen_through()
    {
        for (int seed = 1; seed < 12; seed++)
        {
            var page = new LanePage(Pack, LaneDeck.Random(Pack, seed), LaneDeck.Random(Pack, seed + 100), Difficulty.Hard, seed) { Speed = PlaySpeed.Instant };
            var me = new LaneComputer(0, Difficulty.Hard, seed);
            Draw(page);
            for (int i = 0; i < 4000 && page.Match.Result is null && page.Match.Now < 2400; i++)
            {
                int now = page.Match.Now;
                page.Tick(.05);
                if (page.Match.Now == now) { Thread.Sleep(1); continue; }
                me.Think(page.Match);
                foreach (var m in page.Match.Monsters.Where(m => m.State == LaneState.Fighting)) Assert.Equal(0, page.Ghost(m));       // whoever is in a duel is solid
                if (page.Match.Monsters.FirstOrDefault(m => page.Ghost(m) > .9) is not { } ghost) continue;
                Assert.NotEqual(LaneState.Fighting, ghost.State);
                Draw(page);
                return;
            }
        }
        Assert.Fail("nobody ever walked through a duel");
    }

    [Fact]
    public void Overtime_is_said_and_counts_up()
    {
        var page = New();
        Draw(page);
        int began = 0;
        page.Sound += (sound, _) => { if (sound == Sfx.Overtime) began++; };
        // Nobody plays: the computer is not asked, only the clock goes on.
        while (page.Match.Now < LaneRules.MatchSteps - 1) page.Match.Step();
        Assert.False(page.Match.IsOvertime);
        Run(page, 3);
        Assert.True(page.Match.IsOvertime);
        Assert.Equal(1, began);
        Assert.Contains("Overtime", page.Said);
        Draw(page);
    }

    [Theory, InlineData(PlaySpeed.Normal, 1), InlineData(PlaySpeed.Fast, 2), InlineData(PlaySpeed.Instant, 4)]
    public void The_speed_buttons_make_the_match_go_faster(PlaySpeed speed, int rate)
    {
        var page = New();
        PlaySpeed? kept = null;
        page.SpeedPicked += s => kept = s;
        Draw(page);
        Assert.True(page.Click($"LanesSpeed_{speed}"));
        Assert.Equal(speed, kept);
        for (int i = 0; i < 20; i++) page.Tick(.1);                                     // two seconds, nothing is on the board yet
        Assert.InRange(page.Match.Now, 20 * rate - 2, 20 * rate + 1);
    }

    // ---- the board

    [Fact]
    public void A_card_goes_into_the_lane_that_is_clicked()
    {
        var page = New();
        Run(page, 250);
        Draw(page);
        Assert.False(page.PlayInto(1));                            // nothing picked yet
        page.Pick(0);
        string card = page.Match.Side(0).Hand[0].Id;
        Draw(page);
        Assert.True(page.Click("Lane_2"));
        Assert.Contains(page.Match.Monsters, m => m.Side == 0 && m.Lane == 2 && m.Card.Id == card);
        Assert.Null(page.Picked);
    }

    [Fact]
    public void A_card_can_be_dragged_into_a_lane()
    {
        var page = New();
        Run(page, 250);
        Draw(page);
        var hand = page.Kit.Hots.Last(h => h.Id == "Hand_1");
        double s = page.Kit.Scale;
        page.Move((hand.X + 40) * s, (hand.Y + 60) * s);
        Draw(page);
        page.Press((hand.X + 40) * s, (hand.Y + 60) * s);
        Draw(page);
        var lane = page.Kit.W / 2;
        page.Move(lane * s, 500 * s);
        Draw(page);
        page.Release(lane * s, 500 * s);
        Draw(page);
        Assert.Contains(page.Match.Monsters, m => m.Side == 0 && m.Lane == 1);
        Assert.Null(page.Picked);
    }

    [Fact]
    public void Too_few_pips_is_said_and_plays_nothing()
    {
        var page = New();
        LaneSide me = page.Match.Side(0);
        int Dearest() => Array.IndexOf(me.Hand, me.Hand.MaxBy(c => c.Cost)!);
        while (page.Match.WhyNot(0, Dearest(), 0) is null) Assert.True(page.Match.Play(0, Dearest(), 0));
        int dear = Dearest(), before = page.Match.Monsters.Count;
        page.Pick(dear);
        Assert.False(page.PlayInto(0));
        Assert.Contains("pip", page.Said, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(before, page.Match.Monsters.Count);
    }

    [Fact]
    public void The_match_stands_still_under_the_menu_and_the_settings()
    {
        var page = New();
        Run(page, 20);
        int now = page.Match.Now;
        page.Key(CareerKey.Back, true);
        for (int i = 0; i < 50; i++) page.Tick(.1);
        Assert.Equal(now, page.Match.Now);
        Draw(page);
        Assert.True(page.Click("LanesGoOn"));
        page.Covered = true;
        for (int i = 0; i < 50; i++) page.Tick(.1);
        Assert.Equal(now, page.Match.Now);
        page.Covered = false;
        Run(page, 5);
        Assert.True(page.Match.Now > now);
    }

    [Fact]
    public void A_long_wait_never_makes_the_match_jump()
    {
        var page = New();
        page.Tick(60);                                             // the window was dragged for a minute
        Assert.InRange(page.Match.Now, 0, 4);
    }

    [Fact]
    public void Health_is_shown_only_when_its_spell_has_landed()
    {
        var page = LaneShots.Played(Pack, 2, 60);
        for (int i = 0; i < 600 && page.Match.Result is null; i++)
        {
            foreach (var f in page.Match.Fights.Where(f => f.Now is { Casts.Count: > 0 } && page.Match.Now == f.Since))
                foreach (var m in page.Match.Monsters.Where(m => m.Fight == f && m.State == LaneState.Fighting))
                    if (!f.Now!.Casts[^1].Health.TryGetValue(m.Id, out int end) || end != m.Health)
                        Assert.Equal(m.Health, page.ShownHealth(f, m.Id));       // the round has just begun: what it brings is not told
            page.Tick(.1);
            Thread.Sleep(1);
        }
    }

    /// <summary>A match in which a duel in a lane is in its rounds.</summary>
    private static (LanePage Page, LaneFight Fight) InADuel()
    {
        var page = LaneShots.Played(Pack, 2, 45);
        for (int i = 0; i < 4000 && !page.Match.Fights.Any(Goes); i++) { page.Tick(.05); if (i % 20 == 0) Thread.Sleep(1); }
        return (page, page.Match.Fights.First(Goes));
        static bool Goes(LaneFight f) => f.Wizard is null && f.Now is { Casts.Count: > 1 };
    }

    [Fact]
    public void A_click_on_a_duel_shows_it_close_up_while_the_match_goes_on()
    {
        var (page, fight) = InADuel();
        Draw(page);
        Assert.Null(page.Zoomed);
        Assert.True(page.Click($"Duel_{fight.Id}"));
        Assert.Equal(fight.Id, page.Zoomed);
        int now = page.Match.Now;
        Run(page, 3);
        Assert.True(page.Match.Now >= now + 3);                    // it does not stand still for it
        Draw(page);
        var who = page.Match.Monsters.Where(m => m.Fight == fight && m.State == LaneState.Fighting).ToArray();
        Assert.All(who, m => Assert.True(page.CloseUp(fight).Any(c => c.Id == m.Id), $"{m.Card.Id} is missing"));
        // Mine stand below, theirs above.
        Assert.All(page.CloseUp(fight), c => Assert.Equal(c.Side == 0, c.Y > 500));

        page.Key(CareerKey.Back, true);                             // Escape goes back to the board, not to the menu
        Assert.Null(page.Zoomed);
        Run(page, 2);
        Draw(page);
        Assert.False(page.Click("LanesGoOn"));
    }

    [Fact]
    public void The_close_up_makes_room_for_the_lanes_when_a_card_is_picked_and_ends_with_its_duel()
    {
        var (page, fight) = InADuel();
        Draw(page);
        Assert.True(page.Click(page.Match.Monsters.Where(m => m.Fight == fight && m.State == LaneState.Fighting).Select(m => $"Monster_{m.Id}").First()));
        Assert.Equal(fight.Id, page.Zoomed);
        Draw(page);
        Assert.False(page.Click("Lane_0"));                         // nothing is played by a click beside it
        Assert.True(page.Click("Hand_0"));
        Draw(page);
        Assert.True(page.Click("Lane_0"));
        if (page.Picked is { } still) page.Pick(still);               // too dear just now
        for (int i = 0; i < 6000 && page.Match.Fights.Contains(fight) && page.Match.Result is null; i++) { page.Tick(.1); if (i % 10 == 0) Thread.Sleep(1); }
        Draw(page);
        Assert.Null(page.Zoomed);
    }

    // ---- side spells

    /// <summary>A match with a duel at which a side spell of mine can be thrown now.</summary>
    private static (LanePage Page, LaneFight Fight, int Hand) Throwing()
    {
        var page = LaneShots.Played(Pack, 2, 45);
        for (int i = 0; i < 6000 && page.Match.Result is null; i++)
        {
            if (page.Match.Fights.FirstOrDefault(f => f.Wizard is null && f.Waiting.All(w => w.Side != 0) && f.Round > 0 && f.Ends - page.Match.Now > 8) is { } f)
                foreach (int hand in new[] { 4, 5 })
                    if (page.Match.WhyNot(0, hand, f.Id) is null) return (page, f, hand);
            page.Tick(.05);
            if (i % 20 == 0) Thread.Sleep(1);
        }
        throw new InvalidOperationException("never");
    }

    [Fact]
    public void A_side_spell_is_thrown_by_a_click_on_a_duel_and_hangs_over_it()
    {
        var (page, f, hand) = Throwing();
        Draw(page);
        Assert.True(page.Click($"Hand_{hand}"));
        string spell = page.Match.Side(0).Spells[hand - 4].Id;
        Draw(page);
        Assert.DoesNotContain(page.Kit.Hots, h => h.Id.StartsWith("Lane_", StringComparison.Ordinal));     // it goes into no lane
        Assert.True(page.Click($"Duel_{f.Id}"));
        Assert.Contains(f.Waiting, w => w == (0, spell, 0));
        Assert.Null(page.Picked);
        Draw(page);
    }

    [Fact]
    public void A_side_spell_can_be_dragged_onto_a_duel_and_beside_one_nothing_happens()
    {
        var (page, f, hand) = Throwing();
        void Drag(double x, double y) => DragSpell(page, hand, x, y);
        Drag(20, 300);
        Assert.DoesNotContain(f.Waiting, w => w.Side == 0);
        Assert.Contains("duel", page.Said);
        var (fx, fy, _) = page.Middle(f);
        Assert.Equal(f.Id, page.DuelAt(fx, fy));
        Drag(fx, fy);
        Assert.Single(f.Waiting, w => w.Side == 0);
    }

    private static void DragSpell(LanePage page, int hand, double x, double y)
    {
        Draw(page);
        var card = page.Kit.Hots.Last(h => h.Id == $"Hand_{hand}");
        double s = page.Kit.Scale;
        page.Move((card.X + 40) * s, (card.Y + 60) * s); Draw(page);
        page.Press((card.X + 40) * s, (card.Y + 60) * s); Draw(page);
        page.Move(x * s, y * s); Draw(page);
        page.Release(x * s, y * s); Draw(page);
    }

    [Fact]
    public void Dropped_on_the_close_up_it_goes_to_the_figure_there_and_never_to_what_lies_behind()
    {
        var (page, f, hand) = Throwing();
        page.ZoomTo(f);
        Draw(page);
        DragSpell(page, hand, 20, 600);                              // beside the sheet
        Assert.All(page.Match.Fights, d => Assert.DoesNotContain(d.Waiting, w => w.Side == 0));
        Assert.Equal(f.Id, page.Zoomed);
        var who = page.CloseUp(f).Last(c => page.ShownHealth(f, c.Id) > 0);
        DragSpell(page, hand, who.X, who.Y - 60);
        Assert.Single(f.Waiting, w => w.Side == 0 && w.Who == who.Id);
    }

    [Theory, InlineData(CareerKey.Left), InlineData(CareerKey.Up), InlineData(CareerKey.Right), InlineData(CareerKey.Down)]
    public void Close_up_every_arrow_throws_at_the_duel_that_is_seen(CareerKey key)
    {
        var (page, f, hand) = Throwing();
        page.ZoomTo(f);
        page.Pick(hand);
        page.Key(key, true);
        Assert.Single(f.Waiting, w => w.Side == 0);
    }

    [Fact]
    public void On_the_board_a_drop_on_a_figure_picks_it_as_a_click_does()
    {
        var (page, f, hand) = Throwing();
        Draw(page);
        page.Pick(hand);
        Draw(page);
        foreach (var m in page.Match.Monsters.Where(m => m.Fight == f && m.State == LaneState.Fighting && m.Health > 0))
        {
            var (x, y) = page.SeenAt(m);
            var at = page.TargetAt(x, y - 30);
            Assert.Equal(f.Id, at.Fight);
            Assert.NotEqual(0, at.Who);
        }
    }

    [Fact]
    public void In_the_close_up_a_click_on_a_figure_picks_it()
    {
        var (page, f, hand) = Throwing();
        page.ZoomTo(f);
        page.Pick(hand);
        Draw(page);
        Assert.Equal(f.Id, page.Zoomed);                            // it stays: there is no lane to click
        var who = page.CloseUp(f).First(c => page.ShownHealth(f, c.Id) > 0);
        Assert.True(page.Click($"Near_{who.Id}"));
        Assert.Single(f.Waiting, w => w.Side == 0 && w.Who == who.Id);
        for (int i = 0; i < 400 && f.Waiting.Any(); i++) { page.Tick(.05); Thread.Sleep(1); Draw(page); }
    }

    [Fact]
    public void The_side_deck_is_put_together_on_its_own_shelf()
    {
        var page = new LaneSetup(Pack, LaneDeck.Starter() with { Spells = [.. LaneSpells.Starter.Take(5)] }, Difficulty.Easy);
        Draw(page);
        Assert.NotNull(page.Deck.WhyNot(Pack));
        Assert.True(page.Click("LaneNoSpell_5"));                    // the empty place opens the shelf
        Draw(page);
        Assert.Equal(LaneSetup.Shelf.Spells, page.Open);
        Assert.Equal(LaneSpells.All.Count, page.Kit.Hots.Select(h => h.Id).Where(id => id.StartsWith("LaneSpell_", StringComparison.Ordinal)).Distinct().Count());
        string more = LaneSpells.All.First(s => !page.Deck.Spells.Contains(s.Id)).Id, one = LaneSpells.All.Last(s => !page.Deck.Spells.Contains(s.Id)).Id;
        Assert.True(page.Click($"LaneSpell_{more}"));
        Assert.Null(page.Deck.WhyNot(Pack));
        page.Toggle(one);                                             // a seventh does not go in
        Assert.Equal(6, page.Deck.Spells.Count);
        Assert.True(page.Click("LaneMySpell_0"));
        Assert.Equal(5, page.Deck.Spells.Count);
    }

    [Fact]
    public void A_whole_match_is_drawn_to_its_end()
    {
        var page = LaneShots.Played(Pack, 4, 600);           // a short one: 277 seconds
        Assert.NotNull(page.Match.Result);
        Draw(page);
        int again = 0, left = 0;
        page.AgainWanted += () => again++;
        page.Left += () => left++;
        Assert.True(page.Click("LanesAgain"));
        Assert.True(page.Click("LanesLeave"));
        Assert.Equal((1, 1), (again, left));
        Assert.NotEmpty(page.EndWords());
    }

    [Fact]
    public void Giving_up_is_a_loss_and_says_so()
    {
        var page = New();
        Run(page, 10);
        page.Key(CareerKey.Back, true);
        Draw(page);
        Assert.True(page.Click("LanesGiveUp"));
        Assert.Equal(1, page.Match.Result);
        Assert.Equal("You gave up.", page.EndWords());
        Draw(page);
        Assert.True(page.Click("LanesDeck"));
    }

    // ---- the way there and back

    private AppRouter Router()
    {
        Directory.CreateDirectory(_at);
        var router = new AppRouter(_at, title: true) { HostPort = 0, NewRunSeed = () => 11 };
        _routers.Add(router);
        return router;
    }

    private static ScreenPage Now(AppRouter router)
    {
        router.Host.Layout(1280, 720);
        return Assert.IsAssignableFrom<ScreenPage>(router.Current);
    }

    [Fact]
    public void The_mode_is_off_where_it_has_no_pages()
    {
        Assert.DoesNotContain(GameModes.All, m => m.Id == GameModes.Lanes);
        Assert.Equal("WizardsDuel lanes test", GlAppPaths.TestFolderOf(@"D:\x\WizardsDuel lanes test.exe"));
        Assert.Equal("WizardsDuel 3D test", GlAppPaths.TestFolderOf(@"D:\x\WizardsDuel 3D test.exe"));
        Assert.Null(GlAppPaths.TestFolderOf(@"D:\WizardsDuel lanes test\WizardsDuel-0.8.5.3.exe"));
    }

    [Fact]
    public void From_the_modes_into_a_match_and_back()
    {
        GameModes.WithLanes = true;
        var router = Router();
        router.ShowModes();
        var modes = Assert.IsType<ModesPage>(Now(router));
        Assert.Contains(modes.ModeButtons, m => m.Mode.Id == GameModes.Lanes);
        router.ShowLanes();
        var setup = Assert.IsType<LaneSetupPage>(Now(router)).Setup;
        Draw(setup);
        Assert.True(setup.Click("LaneLevel_Hard"));
        // One sees which one is picked: only that one is orange, as with "1 v 1".
        var (shot, wide) = (ChromeSheet.Render(new CareerView(setup), 1280, 720), 1280);
        Assert.Equal([false, false, true], new[] { 72, 176, 280 }.Select(x => Orange(shot, (int)(x * 2 / 3.0), (int)(1030 * 2 / 3.0), wide)));
        Assert.True(setup.Click("LaneFight"));
        var match = Assert.IsType<LaneMatchPage>(Now(router));
        for (int i = 0; i < 6; i++) Draw2DSurface.RenderRgba(1280, 720, c => router.Render(c));       // the page takes the keys when it is first drawn
        Assert.True(PaintedArt.Moving);
        router.Host.Dispatch(new WindowEvent(WindowEventKind.KeyDown, Key: Key.D2));
        Assert.Equal(1, match.Lanes.Picked);
        router.Host.Dispatch(new WindowEvent(WindowEventKind.KeyDown, Key: Key.D2));                   // a key that is held down comes again and again
        Assert.Equal(1, match.Lanes.Picked);
        router.Host.Dispatch(new WindowEvent(WindowEventKind.KeyUp, Key: Key.D2));
        router.Host.Dispatch(new WindowEvent(WindowEventKind.KeyDown, Key: Key.D2));
        Assert.Null(match.Lanes.Picked);
        router.OpenSettings(ArcanaDuel.App.Logic.Pages.OptionPages.GameTab);
        Assert.True(match.Lanes.Covered);
        match.Lanes.Covered = false;
        match.Lanes.Match.GiveUp(0);
        Draw(match.Lanes);
        Assert.True(match.Lanes.Click("LanesDeck"));
        Assert.False(PaintedArt.Moving);
        Assert.Equal(Difficulty.Hard, Assert.IsType<LaneSetupPage>(Now(router)).Setup.Difficulty);
        Assert.Equal(Difficulty.Hard, Settings.Load(_at).LaneDifficulty);
    }
}
