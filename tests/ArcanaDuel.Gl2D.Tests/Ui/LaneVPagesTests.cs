using System.Globalization;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Png;
using ArcanaDuel.Render.Windowing;
using Xunit.Abstractions;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>Phase D, lane V: the stats page, the badges page and the seven-schools page, built and laid out from real data (a player with a long record, the real card list, every level),
/// their events, and what they say. <c>WD_LANEV_DIR</c> names a folder to write a picture of each into.</summary>
public class LaneVPagesTests
{
    private static readonly UiFonts Fonts = UiFonts.Lato();
    private static readonly (int W, int H)[] Sizes = { (1280, 720), (1920, 1080), (2560, 1040) };
    private static readonly IReadOnlyList<Spell> Spells = SampleContent.StarterPack.Spells;
    private readonly ITestOutputHelper output;

    public LaneVPagesTests(ITestOutputHelper output) => this.output = output;

    // ---------------------------------------------------------------- helpers

    private static string N(long n) => n.ToString("N0", CultureInfo.InvariantCulture);

    /// <summary>A host with the page laid out and drawn once (a board takes the mouse only once it has been drawn: it sets its look as it is drawn).</summary>
    private static UiHost Host(Element page, int w = 1280, int h = 720)
    {
        var host = new UiHost(Fonts) { Root = page };
        Show(host, w, h);
        return host;
    }

    private static void Show(UiHost host, int w = 1280, int h = 720) => Draw2DSurface.RenderRgba(w, h, c => { host.Layout(w, h); host.Render(c); });

    private static IEnumerable<Element> Walk(Element e)
    {
        yield return e;
        foreach (var c in e.VisualChildren)
            foreach (var d in Walk(c)) yield return d;
    }

    private static List<string> Texts(Element page) => Seen.Words(page).ToList();

    private static void Click(UiHost host, Element e)
    {
        var p = Seen.Middle(e);
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, (int)p.X, (int)p.Y));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseDown, (int)p.X, (int)p.Y, Button: MouseButton.Left));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseUp, (int)p.X, (int)p.Y, Button: MouseButton.Left));
    }

    private static void Esc(UiHost host) => host.Dispatch(new WindowEvent(WindowEventKind.KeyDown, Key: Key.Escape));

    /// <summary>Draws the page at a size (felt behind it) and counts the pixels that are not the felt's.</summary>
    private static int Drawn(ScreenPage page, int w, int h, string? file = null)
    {
        var img = ChromeSheet.Render(page, w, h);
        Assert.Equal(w * h * 4, img.Length);
        if (file is not null) PngWriter.WriteFile(file, img, w, h);
        int marks = 0;
        for (int i = 0; i < img.Length; i += 4)
            if (Math.Abs(img[i] - 0x1f) + Math.Abs(img[i + 1] - 0x4a) + Math.Abs(img[i + 2] - 0x4c) > 60) marks++;
        return marks;
    }

    private static string? Picture(string name)
    {
        string? folder = Environment.GetEnvironmentVariable("WD_LANEV_DIR");
        if (string.IsNullOrEmpty(folder)) return null;
        Directory.CreateDirectory(folder);
        return Path.Combine(folder, name);
    }

    /// <summary>A player with a long record: 30 fire wins in a row, then a mix; two tournaments; one long deck name; a badge on and a trim.</summary>
    private static Player Veteran()
    {
        var rng = new Random(11);
        string[] schools = { "fire", "ice", "storm", "myth", "life", "death", "balance" };
        var fire = Spells.Where(s => s.SchoolId == "fire").ToArray();
        DuelRecord Duel(int i, string school, DuelResult result, bool people) => new()
        {
            WhenUtc = new DateTime(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc).AddHours(i - 40),
            Result = result, Format = (DuelFormat)(i % 2), SideSize = 1 + i % 4, Opponent = people ? OpponentKind.People : (OpponentKind)(i % 2), School = school,
            Deck = i % 3 == 0 ? "The Extremely Long Named Deck Of Many Burning Embers" : "Embers",
            Against = Enumerable.Range(0, 1 + i % 4).Select(k => schools[(i + k) % 7]).ToArray(),
            PeopleAgainst = people ? new[] { "Ben" } : Array.Empty<string>(), Rounds = 3 + i % 12,
            DamageDealt = 1000 + 37 * i, DamageTaken = i % 6 == 0 ? 0 : 400 + 11 * i, Healing = 5 * i, BiggestHit = 300 + 40 * i, BiggestHitSpell = fire[i % fire.Length].Id,
            Knockouts = i % 3, Casts = 5 + i % 7, Fizzles = i % 3, Criticals = i % 4,
            Spells = fire.Skip(i % 5).Take(3).ToDictionary(s => s.Id, s => 1 + rng.Next(3)),
        };
        var duels = new List<DuelRecord>();
        for (int i = 0; i < 30; i++) duels.Add(Duel(i, "fire", DuelResult.Won, i % 5 == 4));
        for (int i = 30; i < 40; i++) duels.Add(Duel(i, schools[i % 7], new[] { DuelResult.Lost, DuelResult.Won, DuelResult.Drawn, DuelResult.Fled }[i % 4], i % 5 == 4));
        return new Player("RoosterCat", duels[0].WhenUtc, duels)
        {
            Tournaments = new[]
            {
                new TournamentRecord { WhenUtc = duels[5].WhenUtc, Place = 1, Entrants = 4, Lives = 2, RandomWizards = true },
                new TournamentRecord { WhenUtc = duels[9].WhenUtc, Place = 3, Entrants = 4, Lives = 2 },
            },
            Badge = "streak.fire.5",
            Looks = new Dictionary<string, string> { ["fire"] = "look.silver" },
        };
    }

    private static Player Newcomer() => new("Ben", new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc), Array.Empty<DuelRecord>());

    // ================================================================ the stats page

    [Fact]
    public void Stats_page_lays_out_and_draws_at_every_size()
    {
        var player = Veteran();
        foreach (var (w, h) in Sizes)
        {
            var page = new StatsPage(player, Spells);
            var host = Host(page, w, h);
            Assert.True(page.RenderBounds.Width == w && page.RenderBounds.Height == h);
            int marks = Drawn(page, w, h);
            output.WriteLine($"stats {w}x{h}: {marks} pixels drawn");
            Assert.True(marks > w * h / 40, $"{w}x{h}: only {marks} pixels drawn");
            host.Dispatch(new WindowEvent(WindowEventKind.MouseWheel, w / 2, h / 2, Wheel: -3));   // the scroll bar takes the wheel without trouble
            Show(host, w, h);
        }
    }

    [Fact]
    public void Stats_page_shows_the_numbers_worked_out_from_the_duels()
    {
        var player = Veteran();
        var s = player.Stats;
        if (Seen.New) { TheNewStatsSayAll(player, s); return; }
        var texts = Texts(new StatsPage(player, Spells));

        Assert.Contains("RoosterCat", texts);
        Assert.Contains("Hot Hand", texts);                                    // the badge worn, in the heading
        Assert.Contains(N(s.All.Duels), texts);
        Assert.Contains(N(s.All.Won), texts);
        Assert.Contains($"{s.All.WinPercent}%", texts);
        Assert.Contains(N(s.BestStreak), texts);
        Assert.Equal(30, s.BestStreak);
        Assert.Contains("1 of 2", texts);                                      // tournaments won
        Assert.Contains("tournaments won", texts);
        foreach (var heading in new[] { "Your schools", "Your decks", "Against schools", "Last duels", "Against other players", "Kinds of duels", "Records and totals", "Favourite spells" })
            Assert.Contains(heading, texts);
        Assert.Contains("All schools", texts);
        Assert.Equal(s.Casts.ToString("N0", CultureInfo.InvariantCulture), texts.First(t => t == N(s.Casts)));
        Assert.Contains(texts, t => t.StartsWith(N(s.BiggestHit!.BiggestHit) + " with ", StringComparison.Ordinal));
        Assert.Contains(PageParts.Count(s.FastestWin!.Rounds, "round"), texts);
    }

    /// <summary>The second leaf of the new page: every number.</summary>
    private static StatsPage EveryNumber(Player player)
    {
        var page = new StatsPage(player, Spells);
        var host = Host(page);
        Click(host, Seen.The(page, "StatsAll"));
        Show(host);
        return page;
    }

    /// <summary>The page of the new look has two leaves: what matters most, and every number. Together they say what the old page says.</summary>
    private static void TheNewStatsSayAll(Player player, PlayerStats s)
    {
        var first = new StatsPage(player, Spells);
        Host(first);
        var all = Texts(first).Concat(Texts(EveryNumber(player))).ToList();
        Assert.Contains("RoosterCat", all);
        Assert.Contains(all, t => t.StartsWith("Hot Hand", StringComparison.Ordinal));
        foreach (string number in new[] { N(s.All.Duels), N(s.All.Won), $"{s.All.WinPercent}%", N(s.BestStreak) }) Assert.Contains(all, t => t == number || t.StartsWith(number + " ", StringComparison.Ordinal));
        Assert.Contains("1 of 2 tournaments won", all);
        foreach (string heading in new[] { "Your schools", "Your decks", "Against schools", "Last duels", "Against players", "Kinds of duels" }) Assert.Contains(heading, all);
        Assert.Contains("All schools", all);
        Assert.Contains(all, t => t.StartsWith(N(s.BiggestHit!.BiggestHit), StringComparison.Ordinal));
        Assert.Contains(all, t => t.Contains(PageParts.Count(s.FastestWin!.Rounds, "round"), StringComparison.Ordinal));
    }

    [Fact]
    public void Stats_page_lists_every_school_in_the_school_panels()
    {
        var texts = Texts(Seen.New ? EveryNumber(Veteran()) : new StatsPage(Veteran(), Spells));
        foreach (var id in Palette.SchoolOrder)
            Assert.True(texts.Count(t => t == Palette.SchoolName(id)) >= 2, $"{id}: in 'Your schools' and in 'Against schools'");
    }

    [Fact]
    public void Stats_page_cuts_a_long_deck_name_with_dots_inside_its_panel()
    {
        using var look = Seen.OldLook();          // the new page makes long words narrower where they are drawn (Paper.Line)
        var page = new StatsPage(Veteran(), Spells);
        Host(page);
        var cut = Walk(page).OfType<TextBlock>().Where(t => t.Text.StartsWith("The Extremely", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(cut);
        foreach (var t in cut)
        {
            Assert.EndsWith("…", t.Text);
            Assert.True(t.Text.Length < "The Extremely Long Named Deck Of Many Burning Embers".Length);
            var panel = Walk(page).OfType<StickerBorder>().First(b => Walk(b).Contains(t));
            Assert.True(t.RenderBounds.Right <= panel.RenderBounds.Right, $"{t.RenderBounds.Right} past the panel at {panel.RenderBounds.Right}");
        }
    }

    [Fact]
    public void Stats_page_tiles_and_lines_carry_their_tips()
    {
        var page = Seen.New ? EveryNumber(Veteran()) : new StatsPage(Veteran(), Spells);
        var tips = Walk(page).Concat(Walk(new StatsPage(Veteran(), Spells))).Select(e => e.ToolTip).OfType<string>().ToList();
        Assert.Contains(tips, t => t.EndsWith("of them by fleeing", StringComparison.Ordinal));
        Assert.Contains(tips, t => t.StartsWith("With random wizards: 1 of 1 won", StringComparison.Ordinal));
        Assert.Contains(tips, t => t.StartsWith("All schools: 40 duels", StringComparison.Ordinal));
    }

    [Fact]
    public void Stats_page_with_no_duels_says_so()
    {
        var page = new StatsPage(Newcomer(), Spells);
        Host(page);
        var texts = Texts(page);
        Assert.Contains("No duels yet. Your first one shows up here as soon as it is over.", texts);
        Assert.DoesNotContain("Your schools", texts);
        Assert.True(Drawn(page, 1280, 720) > 5000);
    }

    [Fact]
    public void Stats_page_closes_on_the_back_board_and_on_escape_and_leaves_to_the_menu_when_it_is_listened_to()
    {
        var page = new StatsPage(Veteran(), Spells);
        var host = Host(page);
        int closed = 0, menu = 0;
        page.Closed += () => closed++;
        Assert.Equal("Back", page.BackButton.Text);
        Click(host, page.BackButton);
        Assert.Equal(1, closed);
        Esc(host);
        Assert.Equal(2, closed);                       // shown alone: Esc closes it
        page.MenuWanted += () => menu++;
        Esc(host);
        Assert.Equal((2, 1), (closed, menu));          // with the router listening: Esc goes to the menu
    }

    // ================================================================ the badges page

    private static Player Dressed(Player p, string? badge, IReadOnlyDictionary<string, string>? looks) => p with { Badge = badge, Looks = looks };

    [Fact]
    public void Badges_page_lays_out_and_draws_at_every_size()
    {
        foreach (var (w, h) in Sizes)
        {
            var page = new BadgesPage(Veteran(), Dressed);
            Host(page, w, h);
            int marks = Drawn(page, w, h);
            output.WriteLine($"badges {w}x{h}: {marks} pixels drawn");
            Assert.True(marks > w * h / 40, $"{w}x{h}: only {marks} pixels drawn");
        }
    }

    /// <summary>How many badges the player has, as the page tells it.</summary>
    private static void SaysHave(int n, List<string> texts)
    {
        Assert.Contains(Seen.New ? $"{n} of {Badges.All.Count} badges" : $"You have {n} of {Badges.All.Count}. The one you wear shows under your name in every duel, for everybody.", texts);
        Assert.Contains(texts, t => t.EndsWith("The one you wear shows under your name in every duel, for everybody.", StringComparison.Ordinal));
    }

    /// <summary>The board of the badge that is worn says so.</summary>
    private static bool Worn(BadgesPage page, string badge) => Seen.New ? Seen.Said(page.Picks[$"Wear.{badge}"]) == "Worn" : page.Picks[$"Wear.{badge}"].On();

    private static bool NoEdge(BadgesPage page, string school) => Seen.New ? Seen.Said(page.Picks[$"Trim.{school}.plain"]) == "No edge" : page.Picks[$"Trim.{school}.plain"].On();

    /// <summary>The edges have a leaf of their own in the new look.</summary>
    private static void OpenEdges(UiHost host, BadgesPage page)
    {
        if (!Seen.New) return;
        Click(host, page.Boards["BadgesEdges"]);
        Show(host);
    }

    [Fact]
    public void Badges_page_has_a_tile_for_every_badge_and_a_wear_board_for_each_one_the_player_has()
    {
        var player = Veteran();
        var page = new BadgesPage(player, Dressed);
        Host(page);
        var texts = Texts(page);
        var earned = Badges.EarnedBy(player);
        // [new look] The other modes have tabs of their own (BadgeSectionsGlTests), and the long words are under the mouse.
        var here = Seen.New ? App.Logic.Pages.BookPages.BadgesIn(0) : Badges.All;
        var tips = Seen.New ? here.Select(b => (string)Seen.The(page, "Badge." + b.Id).ToolTip!).SelectMany(t => t.Split('\n')).ToList() : texts;
        foreach (var badge in here) Assert.Contains(badge.Name, texts);
        SaysHave(earned.Count, texts);
        Assert.Equal("You wear: Hot Hand", page.Wearing);
        Assert.True(earned.Count > 3);
        Assert.Equal(earned.Where(here.Contains).Select(b => $"Wear.{b.Id}").OrderBy(x => x), page.Picks.Keys.Where(k => k.StartsWith("Wear.", StringComparison.Ordinal)).OrderBy(x => x));
        Assert.True(Worn(page, "streak.fire.5"));
        Assert.Equal(Seen.New ? "Worn" : "Wearing", Seen.Said(page.Picks["Wear.streak.fire.5"]));
        Assert.False(Worn(page, "rank.1"));
        Assert.Equal("Wear", Seen.Said(page.Picks["Wear.rank.1"]));
        Assert.DoesNotContain("Wear.streak.ice.5", page.Picks.Keys);            // not earned
        foreach (var school in Palette.SchoolOrder) Assert.Contains(texts, t => Seen.New ? t == Palette.SchoolName(school) : t.StartsWith($"{Palette.SchoolName(school)} streaks (best so far: ", StringComparison.Ordinal));
        Assert.Contains("Unlocks the silver edge for every school.", tips);
        // Update 0.8.4.1, items 4 and 4a: which duels count, the damage and healing ladders, and how rare their trims are.
        if (Seen.New) Assert.Equal(BadgesPage.BadgeRulesText, Seen.The(page, "BadgeRules").ToolTip); else Assert.Contains(BadgesPage.BadgeRulesText, texts);
        Assert.Contains(texts, t => t.StartsWith(Seen.New ? "biggest hit: " : "Damage (biggest hit: ", StringComparison.Ordinal));
        Assert.Contains(texts, t => t.StartsWith(Seen.New ? "biggest heal: " : "Healing (biggest heal: ", StringComparison.Ordinal));
        Assert.Contains("Unlocks the ember edge, a common trim, for every school.", tips);
        Assert.Contains("Unlocks the radiant edge, a rare trim, for every school.", tips);
        Assert.Contains("Unlocks the bloom edge, an uncommon trim, for every school.", tips);
    }

    [Fact]
    public void Badges_page_wear_takes_a_badge_on_and_off_through_the_dress_callback_and_draws_again()
    {
        var calls = new List<string?>();
        var page = new BadgesPage(Veteran() with { Badge = null, Looks = null }, (p, badge, looks) => { calls.Add(badge); return Dressed(p, badge, looks); });
        var host = Host(page);
        Assert.Equal("You wear no badge. Pick one you have.", page.Wearing);

        Click(host, page.Picks["Wear.rank.10"]);
        Show(host);
        Assert.Equal(new string?[] { "rank.10" }, calls);
        Assert.Equal("rank.10", page.Player.Badge);
        Assert.Equal("You wear: Ring Regular", page.Wearing);
        Assert.True(Worn(page, "rank.10"));
        Assert.Equal(Seen.New ? "Worn" : "Wearing", Seen.Said(page.Picks["Wear.rank.10"]));

        Click(host, page.Picks["Wear.rank.10"]);                              // the same board again takes it off
        Show(host);
        Assert.Equal(new string?[] { "rank.10", null }, calls);
        Assert.Equal("You wear no badge. Pick one you have.", page.Wearing);
        Assert.False(Worn(page, "rank.10"));
    }

    [Fact]
    public void Badges_page_trims_are_offered_for_the_unlocked_looks_and_picked_per_school()
    {
        IReadOnlyDictionary<string, string>? last = null;
        var page = new BadgesPage(Veteran() with { Looks = null }, (p, badge, looks) => { last = looks; return Dressed(p, badge, looks); });
        var host = Host(page);
        OpenEdges(host, page);
        var texts = Texts(page);
        Assert.Contains(Seen.New ? "Edges for your name plate" : "Plate trims", texts);
        if (Seen.New) Assert.Single(texts, t => t == Badges.FindLook("look.silver")!.Name);          // among all the edges; the school that wears it says it a second time
        Assert.True(NoEdge(page, "fire"));
        Assert.Contains("Trim.fire.look.silver", page.Picks.Keys);              // the rank that gives the silver edge is reached (30 wins)
        Assert.DoesNotContain("Trim.fire.look.gold", page.Picks.Keys);          // 100 wins are not
        Assert.DoesNotContain("No trims yet.", texts);                            // the silver edge is for every school

        Click(host, page.Picks["Trim.ice.look.silver"]);
        Show(host);
        Assert.Equal("look.silver", last!["ice"]);
        Assert.True(Seen.New ? Texts(page).Count(t => t == Badges.FindLook("look.silver")!.Name) == 2 : page.Picks["Trim.ice.look.silver"].On());
        Assert.False(NoEdge(page, "ice"));
        Assert.True(NoEdge(page, "fire"));                            // the other schools are as they were

        Click(host, page.Picks["Trim.ice.plain"]);
        Show(host);
        Assert.False(last!.ContainsKey("ice"));
    }

    [Fact]
    public void Badges_page_of_a_newcomer_has_nothing_to_wear()
    {
        var page = new BadgesPage(Newcomer(), Dressed);
        var host = Host(page);
        var texts = Texts(page);
        SaysHave(0, texts);
        Assert.DoesNotContain(page.Picks.Keys, k => k.StartsWith("Wear.", StringComparison.Ordinal));
        OpenEdges(host, page);
        if (Seen.New) foreach (var school in Palette.SchoolOrder) Assert.StartsWith("No edges yet for this school.", Assert.IsType<string>(page.Picks[$"Trim.{school}.plain"].ToolTip));
        else Assert.Equal(Palette.SchoolOrder.Count, texts.Count(t => t == "No trims yet."));
        Assert.Equal(Palette.SchoolOrder.Count, page.Picks.Keys.Count(k => k.EndsWith(".plain", StringComparison.Ordinal)));
        Assert.True(Drawn(page, 1280, 720) > 5000);
    }

    [Fact]
    public void Badges_page_closes_on_the_back_board_and_on_escape_and_leaves_to_the_menu_when_it_is_listened_to()
    {
        var page = new BadgesPage(Veteran(), Dressed);
        var host = Host(page);
        int closed = 0, menu = 0;
        page.Closed += () => closed++;
        Click(host, page.BackButton);
        Esc(host);
        Assert.Equal(2, closed);
        page.MenuWanted += () => menu++;
        Esc(host);
        Assert.Equal((2, 1), (closed, menu));
    }

    // ================================================================ the seven schools

    [Fact]
    public void Schools_page_lays_out_and_draws_at_every_size_and_level()
    {
        foreach (var (w, h) in Sizes)
            foreach (int level in new[] { WizardLevels.Lowest, WizardLevels.Default, WizardLevels.Highest })
            {
                var page = new SchoolsPage(level);
                Host(page, w, h);
                int marks = Drawn(page, w, h);
                Assert.True(marks > w * h / 40, $"{w}x{h} level {level}: only {marks} pixels drawn");
            }
    }

    [Fact]
    public void Schools_page_shows_every_school_with_its_words_health_and_accuracy()
    {
        int level = WizardLevels.Default;
        var page = new SchoolsPage(level);
        Host(page);
        var texts = Texts(page);
        var pack = SampleContent.StarterPack;
        foreach (var id in Palette.SchoolOrder)
        {
            Assert.Contains(Palette.SchoolName(id), texts);
            Assert.Contains(SchoolsPage.Identity[id], texts);
            Assert.Contains((Seen.New ? "Health " : "") + N(WizardLevels.Health(id, level)), texts);
            Assert.Contains((Seen.New ? "Hits land " : "") + $"{Math.Round(SchoolsPage.Accuracy(pack, id) * 100)} in 100", texts);
        }
        Assert.Equal(Palette.SchoolOrder.Count, texts.Count(t => t == "Health" || t.StartsWith("Health ", StringComparison.Ordinal)));
        Assert.Equal(Palette.SchoolOrder.Count, texts.Count(t => t == "Hits land" || t.StartsWith("Hits land ", StringComparison.Ordinal)));
        Assert.Equal(pack.Schools.Count(s => s.Opposes is not null && Palette.SchoolOrder.Contains(s.Id)), texts.Count(t => t.StartsWith("Opposite school: ", StringComparison.Ordinal)));
        Assert.Contains("The seven schools", texts);
        Assert.Contains("at level", texts);
        Assert.Contains(level.ToString(CultureInfo.InvariantCulture), texts);
        Assert.Contains($"At level {level} it is a power pip {(int)Math.Round(WizardLevels.PowerPipChance(level) * 100)} times in 100", Pips(page));
    }

    private static string Pips(SchoolsPage page) => Seen.New ? string.Join(" ", Texts(page)) : page.PipsText;

    [Fact]
    public void Schools_page_follows_the_level_picked_with_the_buttons_and_the_wheel_changes_nothing()
    {
        var page = new SchoolsPage(WizardLevels.Default);
        var host = Host(page);
        int before = WizardLevels.Default;
        int up = WizardLevels.Fit(before + WizardLevels.Step);
        Assert.NotEqual(before, up);

        Click(host, Seen.New ? page.Boards["LevelHigher"] : page.LevelPicker.Higher);
        Show(host);
        Assert.Equal(up, Level());
        Assert.Contains($"At level {up} it is a power pip", Pips(page));
        var texts = Texts(page);
        foreach (var id in Palette.SchoolOrder) Assert.Contains((Seen.New ? "Health " : "") + N(WizardLevels.Health(id, up)), texts);
        int Level() => Seen.New ? new[] { before, up }.Single(l => Texts(page).Contains(l.ToString(CultureInfo.InvariantCulture))) : page.LevelPicker.Level;

        // The wheel only scrolls (user, 0.8.4.1, item 13): it never changes the level. CONTROL: put LevelPick.OnMouseWheel back and the level falls to `before` here.
        var over = Seen.New ? Seen.Middle(page.Boards["LevelHigher"]) : new Point(page.LevelPicker.RenderBounds.X + 5, page.LevelPicker.RenderBounds.Y + 5);
        host.Dispatch(new WindowEvent(WindowEventKind.MouseWheel, (int)over.X, (int)over.Y, Wheel: -1));
        Show(host);
        Assert.Equal(up, Level());
        Assert.Contains($"At level {up} it is a power pip", Pips(page));
        Click(host, Seen.New ? page.Boards["LevelLower"] : page.LevelPicker.Lower);                         // the round board still steps it
        Show(host);
        Assert.Equal(before, Level());
        Assert.Contains($"At level {before} it is a power pip", Pips(page));
    }

    [Fact]
    public void Schools_page_starts_at_a_level_that_is_fitted_into_the_range()
    {
        Assert.Equal(WizardLevels.Highest, new SchoolsPage(WizardLevels.Highest + 500).LevelPicker.Level);
        Assert.Equal(WizardLevels.Lowest, new SchoolsPage(-7).LevelPicker.Level);
    }

    [Fact]
    public void Schools_page_closes_on_the_back_board_and_on_escape_and_leaves_to_the_menu_when_it_is_listened_to()
    {
        var page = new SchoolsPage(WizardLevels.Default);
        var host = Host(page);
        int closed = 0, menu = 0;
        page.Closed += () => closed++;
        Click(host, page.BackButton);
        Esc(host);
        Assert.Equal(2, closed);
        page.MenuWanted += () => menu++;
        Esc(host);
        Assert.Equal((2, 1), (closed, menu));
    }

    // ================================================================ every page: nothing about the other game, and the proof pictures

    [Fact]
    public void No_page_names_another_game()
    {
        var all = Texts(new StatsPage(Veteran(), Spells)).Concat(Texts(new BadgesPage(Veteran(), Dressed))).Concat(Texts(new SchoolsPage(WizardLevels.Default)))
            .Concat(Walk(new StatsPage(Veteran(), Spells)).Select(e => e.ToolTip).OfType<string>());
        Assert.DoesNotContain(all, t => t.Contains("wizard" + "101", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Writes_the_proof_pictures_when_asked()
    {
        if (Picture("laneV-stats.png") is not { } stats) return;
        Drawn(new StatsPage(Veteran(), Spells), 1920, 1080, stats);
        Drawn(new StatsPage(Veteran(), Spells), 1280, 1700, Picture("laneV-stats-tall.png"));
        Drawn(new StatsPage(Newcomer(), Spells), 1280, 720, Picture("laneV-stats-empty.png"));
        Drawn(new BadgesPage(Veteran(), Dressed), 1920, 1080, Picture("laneV-badges.png"));
        Drawn(new BadgesPage(Veteran(), Dressed), 1920, 2700, Picture("laneV-badges-tall.png"));
        Drawn(new SchoolsPage(WizardLevels.Default), 1920, 1080, Picture("laneV-schools.png"));
        Drawn(new SchoolsPage(WizardLevels.Highest), 1280, 1100, Picture("laneV-schools-narrow.png"));
        output.WriteLine("pictures written");
    }
}
