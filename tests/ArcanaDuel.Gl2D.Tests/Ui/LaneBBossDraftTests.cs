using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>Phase D, lane B: the boss fights page, the draft page and the pack art with its pack rip, of the Linux version, used through their own boards and cards.
/// <c>WD_LANEB_DIR</c> names a folder to write a picture of each into.</summary>
public sealed class LaneBBossDraftTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), "wizardsduel-gl-laneb-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }

    private static readonly UiFonts Fonts = UiFonts.Lato();
    private static ContentPack Pack => SampleContent.StarterPack;
    private DeckBook Book() => new(Pack, folder, "RoosterCat");

    // ---------------------------------------------------------------- helpers

    private static UiHost Open(Element page, int w = 1280, int h = 720)
    {
        var host = new UiHost(Fonts) { Root = page };
        Draw(host, w, h);
        return host;
    }

    private static void Draw(UiHost host, int w = 1280, int h = 720) => Draw2DSurface.RenderRgba(w, h, c => { host.Layout(w, h); host.Render(c); });

    private static IEnumerable<Element> Walk(Element e)
    {
        yield return e;
        foreach (var c in e.VisualChildren)
            foreach (var d in Walk(c)) yield return d;
    }

    private static List<string> Texts(Element page) => Seen.Words(page).ToList();

    private static void Click(UiHost host, Element e, int w = 1280, int h = 720)
    {
        host.Layout(w, h);
        var p = Seen.Middle(e);
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, (int)p.X, (int)p.Y));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseDown, (int)p.X, (int)p.Y, Button: MouseButton.Left));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseUp, (int)p.X, (int)p.Y, Button: MouseButton.Left));
    }

    private static void Press(UiHost host, Key key) => host.Dispatch(new WindowEvent(WindowEventKind.KeyDown, Key: key));

    private static string? Picture(string name)
    {
        string? dir = Environment.GetEnvironmentVariable("WD_LANEB_DIR");
        if (string.IsNullOrEmpty(dir)) return null;
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, name);
    }

    private static void Shot(string name, UiHost host, int w = 1280, int h = 720)
    {
        if (Picture(name) is { } path) Draw2DSurface.RenderPng(path, w, h, c => { host.Layout(w, h); host.Render(c); });
    }

    private static int Lit(byte[] img, int w, int x0, int y0, int x1, int y1)
    {
        int n = 0;
        for (int y = y0; y < y1; y++)
            for (int x = x0; x < x1; x++)
                if (img[(y * w + x) * 4 + 3] > 8) n++;
        return n;
    }

    // ================================================================ the boss page

    [Fact]
    public void The_boss_page_builds_with_its_two_modes_seven_schools_and_eight_bosses()
    {
        var page = new BossPage(Pack, new BossChoices());
        var host = Open(page);

        Assert.Equal(new[] { BossMode.Standard, BossMode.Challenge }, page.ModePicks.Select(m => m.Mode));
        Assert.Equal(Palette.SchoolOrder, page.SchoolTiles.Select(t => t.School));
        if (Seen.New)
        {
            // Each boss with its name, its school and when its team casts: the first four in odd rounds, the others in even ones.
            var said = Texts(page);
            for (int i = 0; i < BossFights.Schools.Count; i++)
            {
                string s = BossFights.Schools[i], name = Pack.Characters.First(c => c.Id == $"boss.{s}").Build.Name;
                Assert.Contains(said, t => t.Replace("\n", " ") == name);
                Assert.Single(said, $"{Palette.SchoolName(s)} boss, {(i < DuelState.SplitSize ? "odd" : "even")} rounds");
            }
            Assert.Empty(Seen.NameProblems(page, BossFights.Schools.Select(s => $"{Palette.SchoolName(s)} boss")));
            Assert.Equal(8, page.Ring.Seats.Count(s => s.Seat.Team == 1));               // and they stand in the ring
            Seen.EverythingHasItsRoom(page, 1280, 720, "the boss page");
        }
        else
        {
        Assert.Equal(BossFights.Schools, page.BossTiles.Select(b => b.School));          // the first team of four, then the second
        Assert.Equal(8, page.BossTiles.Count);
        Assert.Equal(8, page.BossTiles.SelectMany(b => Walk(b.Tile).OfType<WizardFigure>()).Count());      // one figure under each boss (the ring of the helpers has its own)
        // Each boss is under its own name (the character of the card file), every line of it in the middle of the tile.
        foreach (var (school, tile) in page.BossTiles)
        {
            var words = Walk(tile).OfType<BossPage.Centred>().ToList();
            Assert.Equal(2, words.Count);
            Assert.Equal(Pack.Characters.First(c => c.Id == $"boss.{school}").Build.Name, words[0].Text);
            Assert.Equal($"{Palette.SchoolName(school)} boss", words[1].Text);
            Assert.NotEmpty(words[0].Lines);
        }
        Assert.Contains("First team, casts in odd rounds", Texts(page));
        Assert.Contains("Second team, casts in even rounds", Texts(page));
        }
        Assert.Contains(Texts(page), t => t.StartsWith("Standard: the bosses have ordinary numbers"));
        Assert.True(BossFights.IsReady(Pack, BossMode.Standard));
        Assert.True(page.FightButton.IsEnabled);
        Assert.Equal(BossMode.Standard, page.Mode);
        Assert.Equal(Palette.SchoolOrder[0], page.School);
        Assert.Single(page.ModePicks, m => m.Pick.On());
        Assert.Single(page.SchoolTiles, t => t.Tile.On());
        Shot("laneB-boss.png", host);
    }

    [Fact]
    public void A_bad_last_choice_falls_back_to_the_first_school_and_standard()
    {
        var page = new BossPage(Pack, new BossChoices { School = "nonsense", Mode = (BossMode)99 });
        Assert.Equal(Palette.SchoolOrder[0], page.School);
        Assert.Equal(BossMode.Standard, page.Mode);
        var kept = new BossPage(Pack, new BossChoices { School = "storm", Mode = BossMode.Challenge });
        Assert.Equal("storm", kept.School);
        Assert.Equal(BossMode.Challenge, kept.Mode);
    }

    [Fact]
    public void A_mode_pick_and_a_school_pick_set_the_choices_and_Fight_hands_them_up()
    {
        var page = new BossPage(Pack, new BossChoices { School = "fire" });
        var host = Open(page);
        var started = new List<BossChoices>();
        page.Started += started.Add;

        var before = page.Choices();
        Assert.Equal(("fire", BossMode.Standard), (before.School, before.Mode));

        Click(host, page.ModePicks.Single(m => m.Mode == BossMode.Challenge).Pick);
        Click(host, page.SchoolTiles.Single(t => t.School == "ice").Tile);
        var after = page.Choices();
        Assert.Equal(("ice", BossMode.Challenge), (after.School, after.Mode));
        Assert.NotEqual(before, after);                                                  // the control: a pick that set nothing would leave this equal
        Assert.Equal(BossMode.Challenge, page.ModePicks.Single(m => m.Pick.On()).Mode);
        Assert.Equal("ice", page.SchoolTiles.Single(t => t.Tile.On()).School);
        Assert.Contains(Texts(page), t => t.StartsWith("Challenge: the bosses have much more health"));

        Click(host, page.FightButton);
        var one = Assert.Single(started);
        Assert.Equal(("ice", BossMode.Challenge), (one.School, one.Mode));

        Click(host, page.ModePicks.Single(m => m.Mode == BossMode.Standard).Pick);       // and back
        Assert.Equal(BossMode.Standard, page.Choices().Mode);
        Assert.Contains(Texts(page), t => t.StartsWith("Standard: the bosses have ordinary numbers"));
    }

    [Fact]
    public void The_deck_board_shows_the_chosen_deck_of_the_school_and_a_click_asks_for_the_decks()
    {
        var book = Book();
        var page = new BossPage(Pack, new BossChoices { School = "fire" }, book);
        var host = Open(page);
        var wanted = new List<string>();
        page.DecksWanted += wanted.Add;

        Assert.Equal(book.Chosen("fire").Name, page.Choices().Deck!.Name);
        string name = book.Chosen("fire").Name;
        if (Seen.New) Assert.Equal(name, Seen.Said(page.DeckPick));
        else Assert.Equal(name.Length > 18 ? name[..17] + "…" : name, ((DeckButton)page.DeckPick).Shown);         // a long name is cut short with dots

        Click(host, page.SchoolTiles.Single(t => t.School == "ice").Tile);
        Assert.Equal(book.Chosen("ice").Id, page.Choices().Deck!.Id);                    // the deck follows the school
        Click(host, page.DeckPick);
        Assert.Equal(new[] { "ice" }, wanted);

        // Another deck chosen elsewhere is the one that is handed up.
        var other = book.Ready("ice").First(d => d.Id != book.Chosen("ice").Id);
        book.Choose(other);
        Assert.Equal(other.Id, page.Choices().Deck!.Id);
    }

    [Fact]
    public void Back_and_Esc_close_the_page_and_Esc_goes_to_the_menu_when_the_router_listens()
    {
        var page = new BossPage(Pack, new BossChoices());
        var host = Open(page);
        int closed = 0, menu = 0;
        page.Closed += () => closed++;
        Click(host, page.BackButton);
        Assert.Equal(1, closed);
        Press(host, Key.Escape);
        Assert.Equal(2, closed);
        page.MenuWanted += () => menu++;
        Press(host, Key.Escape);
        Assert.Equal((2, 1), (closed, menu));
    }

    [Fact]
    public void The_fight_is_off_when_the_card_file_has_no_bosses_of_the_mode()
    {
        var none = Pack with { Characters = Pack.Characters.Where(c => !c.Id.EndsWith(".challenge", StringComparison.Ordinal)).ToArray() };
        var page = new BossPage(none, new BossChoices());
        var host = Open(page);
        Assert.True(page.FightButton.IsEnabled);
        Click(host, page.ModePicks.Single(m => m.Mode == BossMode.Challenge).Pick);
        Assert.False(page.FightButton.IsEnabled);
        Assert.Equal("The card file does not have these bosses.", page.FightButton.ToolTip);
        var started = new List<BossChoices>();
        page.Started += started.Add;
        Click(host, page.FightButton);
        Assert.Empty(started);                                                           // a disabled board hands nothing up
        Click(host, page.ModePicks.Single(m => m.Mode == BossMode.Standard).Pick);
        Assert.True(page.FightButton.IsEnabled);
    }

    // ================================================================ the pack art

    private static readonly PackKind[] Kinds =
    {
        new(PackTheme.Shadow), new(PackTheme.Fusion), new(PackTheme.Minion), new(PackTheme.Enchant),
        new(PackTheme.AllCards), new(PackTheme.Basic), new(PackTheme.Support), new(PackTheme.School, "ice", 50),
    };

    [Fact]
    public void Every_kind_of_pack_has_words_a_colour_and_draws()
    {
        Assert.Equal("Shadow", PackArt.Short(Kinds[0]));
        Assert.Equal("All cards", PackArt.Short(Kinds[4]));
        Assert.Equal("Ice 50", PackArt.Short(Kinds[7]));
        Assert.Equal(Kinds.Length, Kinds.Select(PackArt.Colour).Distinct().Count());     // each kind has a colour of its own (the school's is the school's)

        var sheet = new StackPanel { Orientation = Orientation.Horizontal, Background = Sketch.Felt };
        foreach (var kind in Kinds) sheet.Children.Add(new PackArt(kind, 1.2) { Margin = new Thickness(6) });
        var host = Open(sheet, 1280, 260);
        var packs = sheet.Children.OfType<PackArt>().ToList();
        Assert.Equal(Kinds.Length, packs.Count);
        Assert.All(packs, p => Assert.Equal((PackArt.PackWidth * 1.2, PackArt.PackHeight * 1.2), (p.RenderBounds.Width, p.RenderBounds.Height)));
        Assert.NotNull(packs[7].Mark);                                                   // only a school pack has its school's mark
        Assert.All(packs.Take(7), p => Assert.Null(p.Mark));
        Assert.Equal(PackArt.Short(Kinds[7]), packs[7].Words);

        // Every pack puts ink on the screen over its whole height, and no two kinds draw the same picture.
        var img = Draw2DSurface.RenderRgba(1280, 260, c => { host.Layout(1280, 260); host.Render(c); });
        var looks = new List<string>();
        foreach (var p in packs)
        {
            int x0 = (int)p.RenderBounds.X, y0 = (int)p.RenderBounds.Y, w = (int)p.RenderBounds.Width, h = (int)p.RenderBounds.Height;
            Assert.True(Lit(img, 1280, x0, y0, x0 + w, y0 + h) > w * h * 0.6, $"{p.Kind.Name} is drawn");
            looks.Add(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Pixels(img, 1280, x0, y0, w, h))));
        }
        Assert.Equal(Kinds.Length, looks.Distinct().Count());
        Shot("laneB-packart.png", host, 1280, 260);
    }

    private static byte[] Pixels(byte[] img, int stride, int x0, int y0, int w, int h)
    {
        var part = new byte[w * h * 4];
        for (int y = 0; y < h; y++) Array.Copy(img, ((y0 + y) * stride + x0) * 4, part, y * w * 4, w * 4);
        return part;
    }

    [Fact]
    public void The_torn_off_top_is_the_top_of_the_pack_in_the_same_colours()
    {
        // The top that flies off is drawn as a shape of its own. Drawn where it started, over the same pack, it must make the same picture as the pack's own top:
        // a gradient that ran the wrong way over the smaller box would show here.
        foreach (var kind in new[] { Kinds[0], Kinds[7], Kinds[3] })
        {
            var whole = new PackArt(kind, 1.6) { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
            var top = new PackArt(kind, 1.6) { Cut = PackCut.Top, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
            byte[] a = Render(whole), b = Render(top);
            int tear = (int)(PackArt.PackHeight * 1.6 * PackArt.TearShare);
            int worst = 0, seen = 0, off = 0;
            // [new look] The torn edge has a line of its own, and a pale one round it.
            for (int y = 4; y < tear - (Seen.New ? 7 : 3); y++)
                for (int x = 6; x < (int)(PackArt.PackWidth * 1.6) - 6; x++)
                {
                    int i = (y * 300 + x) * 4;
                    if (a[i + 3] < 250 || b[i + 3] < 250) continue;
                    seen++;
                    int d = Math.Max(Math.Abs(a[i] - b[i]), Math.Max(Math.Abs(a[i + 1] - b[i + 1]), Math.Abs(a[i + 2] - b[i + 2])));
                    worst = Math.Max(worst, d);
                    if (d > 2) off++;
                }
            Assert.True(seen > 3000, $"{kind.Name}: the top has body to compare ({seen})");
            // The body is the same to a shade or two; what is left is the soft edge of the pale disc, drawn as an arc here and a circle there.
            Assert.True(off < seen / 100, $"{kind.Name}: {off} of {seen} pixels of the top differ from the pack's top");
            Assert.True(worst <= 14, $"{kind.Name}: the top differs from the pack's top by {worst}");
            // Nothing of the top is below the tear.
            Assert.Equal(0, Lit(b, 300, 0, tear + (Seen.New ? 10 : 3), 300, 300));
        }

        static byte[] Render(Element e)
        {
            var host = new UiHost(Fonts) { Root = new Border { Child = e } };
            return Draw2DSurface.RenderRgba(300, 300, c => { host.Layout(300, 300); host.Render(c); });
        }
    }

    [Fact]
    public void A_pack_tells_five_cards_it_can_hold_under_the_mouse()
    {
        var kind = Kinds[1];
        var art = new PackArt(kind, 1.2).WithPreview(Pack, 50);
        var tip = Assert.IsType<HoverTip>(art.ToolTip);
        var shown = Draft.Preview(Pack, kind, 50);
        Assert.Equal(5, shown.Count);

        long now = 0;
        HoverTip.TestClock = () => now;
        try
        {
            var host = Open(new StackPanel { Children = { art } });
            Assert.Null(tip.Content);                                                    // nothing is made until it is wanted
            for (int i = 0; i < 3; i++) { tip.Measure(new Size(1280, 720)); now += 300; }
            var board = Assert.IsType<Border>(tip.Content);
            Assert.Equal(shown.Select(s => s.Id), Walk(board).OfType<ScaledCard>().Select(c => c.Spell.Id));
            Assert.Contains(kind.Name, Texts(board));
            Assert.Contains("It can hold cards like these:", Texts(board));
        }
        finally { HoverTip.TestClock = null; }
    }

    // ================================================================ the pack rip

    [Fact]
    public void The_pack_rip_tears_the_tops_off_drops_the_rest_and_fans_the_cards_by_the_time()
    {
        var rip = new PackRip(Kinds.Take(4).ToArray());
        var page = new Grid();
        page.Children.Add(rip);
        var host = Open(page);

        Assert.Equal(4, rip.Tops.Count);
        Assert.Equal(9, rip.BackCount);                                                  // four packs of seven cards: nine backs at most
        Assert.All(rip.Tops, t => Assert.Equal(PackCut.Top, t.Cut));
        Assert.All(rip.Rests, t => Assert.Equal(PackCut.Rest, t.Cut));
        Assert.Contains("Opening 4 packs...", Texts(rip));

        // At the start the packs are whole and the cards are not there; later the tops are gone and the cards are up.
        Assert.All(rip.Tops, t => Assert.Equal(1, t.Opacity));
        Assert.All(rip.Rests, t => Assert.Equal(1, t.Opacity));
        Assert.All(Walk(rip).OfType<Border>().Where(b => b.Width == 64), b => Assert.Equal(0, b.Opacity));
        rip.Seek(0.4);
        Assert.All(rip.Tops, t => Assert.InRange(t.Opacity, 0.01, 0.99));                // the tops are tearing off
        rip.Seek(1.3);
        Assert.All(rip.Tops, t => Assert.Equal(0, t.Opacity));
        Assert.All(Walk(rip).OfType<Border>().Where(b => b.Width == 64), b => Assert.Equal(1, b.Opacity));
        Assert.All(rip.Rests, t => Assert.InRange(t.Opacity, 0.01, 0.99));               // the rest is dropping away
        rip.Seek(1.8);
        Assert.All(rip.Rests, t => Assert.Equal(0, t.Opacity));
        Assert.InRange(rip.Opacity, 0.01, 0.99);                                          // and the whole thing fades out at the end
        rip.Seek(PackRip.Seconds);
        Assert.Equal(0, rip.Opacity);
    }

    [Fact]
    public void The_pack_rip_ends_by_itself_after_its_time_and_on_a_click_and_says_so_once()
    {
        var kinds = Kinds.Take(2).ToArray();
        var byTime = new Grid();
        var rip = new PackRip(kinds);
        byTime.Children.Add(rip);
        var host = Open(byTime);                                                          // drawn: the host runs it
        int done = 0;
        rip.Done += () => done++;
        host.Tick(1.0);
        Assert.False(rip.Ended);
        Assert.InRange(rip.Time, 0.9, 1.1);
        host.Tick(1.3);                                                                   // past its 2.15 seconds
        Assert.True(rip.Ended);
        Assert.Equal(1, done);
        Assert.Empty(byTime.Children);                                                    // it took itself off the page
        host.Tick(1.0);
        Assert.Equal(1, done);

        var byClick = new Grid();
        var again = new PackRip(kinds);
        byClick.Children.Add(again);
        var host2 = Open(byClick);
        int clicked = 0;
        again.Done += () => clicked++;
        Click(host2, again);
        Assert.True(again.Ended);
        Assert.Equal(1, clicked);
        Assert.Empty(byClick.Children);
    }

    [Fact]
    public void The_pack_rip_is_the_same_picture_every_time_and_a_small_window_shrinks_the_stage()
    {
        byte[] Frame(double t, int w, int h)
        {
            var rip = new PackRip(Kinds.Take(5).ToArray());
            var page = new Grid { Children = { rip } };
            var host = new UiHost(Fonts) { Root = page };
            return Draw2DSurface.RenderRgba(w, h, c => { host.Layout(w, h); rip.Seek(t); host.Render(c); });
        }
        Assert.True(Frame(0.6, 800, 500).SequenceEqual(Frame(0.6, 800, 500)));           // nothing is by chance
        Assert.False(Frame(0.6, 800, 500).SequenceEqual(Frame(1.0, 800, 500)));          // and the picture moves with the time

        // In a window of 300 by 210 the stage of 600 by 420 is half the size: a pack at the start is 1.6 x 92 by 1.6 x 132, halved.
        var small = new PackRip(Kinds.Take(1).ToArray());
        Open(new Grid { Children = { small } }, 300, 210);
        var pack = small.Rests[0].RenderBounds;
        Assert.InRange(pack.Width, 0.99 * 1.6 * PackArt.PackWidth, 1.01 * 1.6 * PackArt.PackWidth);      // laid out at its own size, drawn through the scale
        Assert.True(small.Rests[0].RenderTransform is { } m && Math.Abs(m.M11 - 0.5f) < 1e-3 && Math.Abs(m.M22 - 0.5f) < 1e-3);
    }

    // ================================================================ the draft page

    private static DraftRules Rules(int seed = 4242, int packs = 3, int minutes = 10) =>
        new(packs, minutes, new[] { new PackKind(PackTheme.School, "fire", 50), new PackKind(PackTheme.Fusion), new PackKind(PackTheme.Basic) }, seed);

    private static readonly DateTime Start = new(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);

    private static DraftWork Work(int seed = 4242, string who = "RoosterCat", int level = 50) => new(Pack, Rules(seed), who, level, Start);

    [Fact]
    public void The_same_draft_gives_the_same_packs_and_another_seed_or_name_other_ones()
    {
        string Ids(DraftWork w) => string.Join("|", w.Packs.Select(p => string.Join(",", p.Select(s => s.Id))));
        var one = Work();
        Assert.Equal(Ids(one), Ids(Work()));                                              // MEASURED, twice made: the pool does not depend on the clock or a hash
        Assert.Equal(one.Pool.OrderBy(p => p.Key, StringComparer.Ordinal), Work().Pool.OrderBy(p => p.Key, StringComparer.Ordinal));
        Assert.Equal(Ids(one), Ids(new DraftWork(Pack, Rules(), "RoosterCat", 50, Start.AddHours(5))));      // the start time is for the clock only
        Assert.Equal(Ids(one), Ids(new DraftWork(Pack, Rules(), "roostercat", 50, Start)));                  // and a name is the same in any case
        Assert.NotEqual(Ids(one), Ids(Work(seed: 4243)));                                 // the control: if the seed did not reach the packs these would be equal
        Assert.NotEqual(Ids(one), Ids(Work(who: "Somebody")));
        Assert.Equal(3, one.Packs.Count);
        Assert.All(one.Packs, p => Assert.Equal(Draft.CardsInPack, p.Count));
        Assert.Equal(3 * Draft.CardsInPack, one.Pool.Values.Sum());
    }

    /// <summary>The cards of the packs on the page, by name.</summary>
    private static string[] CardsOn(DraftPage page) => (Seen.New ? page.Editor is null ? Walk(page).OfType<CardControl>().Select(c => c.Title) : [] : page.Cards.Select(c => c.Spell.Name)).ToArray();

    [Fact]
    public void The_draft_page_shows_every_pack_with_all_its_cards_and_tears_them_open_once()
    {
        var work = Work();
        var page = new DraftPage(Pack, work, 50, DuelFormat.PvPAlternating) { Now = () => Start.AddMinutes(4) };
        Assert.True(work.Ripped);
        Assert.NotNull(page.Rip);
        Assert.Equal(work.Kinds.Select(k => k.Name), page.PackArts.Select(p => p.Kind.Name));
        // The cards on the page are the cards of the packs, in order: the pool the player builds from.
        Assert.Equal(work.Packs.SelectMany(p => p).Select(s => s.Name), CardsOn(page));
        Assert.Equal(work.Pool.Values.Sum(), CardsOn(page).Length);

        var host = Open(page);
        Assert.Contains("3 packs of 7 cards, all yours.", string.Join(" ", Texts(page)).Replace("\n", " ").Substring(string.Join(" ", Texts(page)).IndexOf("3 packs", StringComparison.Ordinal), 30));
        Assert.Contains("6:00 left", page.ClockWords);                                    // four of ten minutes gone
        Assert.Equal(Palette.SchoolOrder, page.SchoolPicks.Select(s => s.School));
        foreach (var (school, pick) in page.SchoolPicks)
        {
            int own = work.Pool.Where(p => Pack.Spell(p.Key).SchoolId == school).Sum(p => p.Value);
            if (Seen.New) Assert.Contains($"{own}", Seen.Words(pick));
            else Assert.Contains($"({own})", Seen.Said(pick));
        }
        Assert.Equal("Create deck", page.DoneButton.Text);
        Assert.Null(page.EditButton);

        // A second page over the same work has no rip: it was shown once.
        var back = new DraftPage(Pack, work, 50, DuelFormat.PvPAlternating) { Now = () => Start.AddMinutes(4) };
        Assert.Null(back.Rip);

        // The rip ends by itself (the host runs it) and leaves the cards.
        host.Tick(2.5);
        Assert.Null(page.Rip);
        Assert.Equal(work.Pool.Values.Sum(), CardsOn(page).Length);
        Draw(host);
        Shot("laneB-draft.png", host);
    }

    [Fact]
    public void A_school_pick_builds_a_deck_of_that_school_in_the_editor_and_closing_it_comes_back_to_the_packs()
    {
        var work = Work();
        var page = new DraftPage(Pack, work, 50, DuelFormat.PvPAlternating) { Now = () => Start.AddMinutes(1) };
        var host = Open(page);
        host.Tick(2.5);
        Draw(host);

        Click(host, page.SchoolPicks.Single(s => s.School == "ice").Pick);
        Assert.Equal("ice", work.Deck!.School);
        var editor = Assert.IsType<DeckEditor>(page.Editor);
        Assert.Equal("ice", editor.Deck.School);
        Assert.Equal("9:00 left", editor.Clock);                                          // the editor shows the clock too
        Assert.DoesNotContain(Walk(page), e => e is ScaledCard);
        Assert.Null(Seen.Part(page, "DraftCard0_0"));                                     // the packs are not on the page now: the editor is

        // A card of the pool put in the deck is kept in the work.
        var spell = Pack.Spell(work.Pool.Keys.First(id => Pack.Spell(id).GoesInDecks));
        editor.Click(spell);
        Assert.Contains(work.Deck!.Cards, c => c.SpellId == spell.Id);

        Click(host, editor.DoneButton);
        Assert.Null(page.Editor);
        Draw(host);                                                                       // a board takes the mouse once it has been drawn
        Assert.Equal(work.Pool.Values.Sum(), CardsOn(page).Length);
        Assert.NotNull(page.EditButton);
        Assert.Equal("Done, enter with this deck", page.DoneButton.Text);
        Assert.StartsWith("Change your deck (Ice wizard, 1 cards)", page.EditButton!.Text);
        Assert.Single(page.SchoolPicks, s => s.Pick.On());
        Assert.Equal("ice", page.SchoolPicks.Single(s => s.Pick.On()).School);

        // Another school keeps the cards in the deck and changes who the wizard is.
        Click(host, page.SchoolPicks.Single(s => s.School == "storm").Pick);
        Assert.Equal("storm", work.Deck!.School);
        Assert.Contains(work.Deck.Cards, c => c.SpellId == spell.Id);
    }

    [Fact]
    public void Create_deck_opens_the_editor_over_the_players_own_cards_and_the_deck_built_there_is_the_one_entered_with()
    {
        var work = Work();
        var page = new DraftPage(Pack, work, 50, DuelFormat.PvPAlternating) { Now = () => Start.AddMinutes(1) };
        var host = Open(page);
        var finished = new List<Deck>();
        page.Finished += finished.Add;

        // While the packs are being torn open a click only ends that: the board under it is not pressed.
        Click(host, page.DoneButton);
        Assert.Null(page.Rip);
        Assert.Empty(finished);
        Assert.Null(page.Editor);

        // "Create deck" does not build one and leave (FIX 1): it opens the editor, for the school the player has most cards of.
        Assert.Equal("Create deck", page.DoneButton.Text);
        Click(host, page.DoneButton);
        Assert.Empty(finished);
        Assert.False(work.Done);
        var editor = Assert.IsType<DeckEditor>(page.Editor);
        Assert.Equal(Draft.BestSchool(Pack, work.Pool), editor.Deck.School);
        Assert.Empty(editor.Deck.Cards);                                                  // nothing is built for them

        // The player puts in a few cards of their own packs: fewer than the deck built for a player whose time ran out.
        FillUntilPlayable(editor, work);
        var mine = editor.Deck;
        Click(host, editor.DoneButton);
        Assert.Null(page.Editor);
        Draw(host);
        Assert.Equal("Done, enter with this deck", page.DoneButton.Text);
        Click(host, page.DoneButton);
        var deck = Assert.Single(finished);
        Assert.True(DeckRules.CanBePlayed(Pack, deck, DuelFormat.PvPAlternating, 50));
        Assert.True(Draft.Fits(deck, work.Pool));                                         // every card is one of the player's own
        Assert.True(work.Done);
        Assert.Same(deck, work.Deck);
        Assert.Equal(mine.Cards.Select(c => (c.SpellId, c.Copies)), deck.Cards.Select(c => (c.SpellId, c.Copies)));   // the one they built, as built

        // The control: the deck that is built for a player with no time left is another one, so this check can tell the two apart.
        var built = Draft.Build(Pack, work.Pool, deck.School, DuelFormat.PvPAlternating, 50, "My draft");
        Assert.NotEqual(built.Cards.Select(c => (c.SpellId, c.Copies)), deck.Cards.Select(c => (c.SpellId, c.Copies)));
        Assert.True(DeckRules.Count(deck, false) < DeckRules.Count(built, false));
    }

    [Fact]
    public void Create_deck_leaves_the_clock_alone_a_player_who_never_finishes_still_gets_a_legal_deck_when_the_time_is_up()
    {
        var work = Work();
        var now = Start.AddMinutes(1);
        var page = new DraftPage(Pack, work, 50, DuelFormat.PvPAlternating) { Now = () => now };
        var host = Open(page);
        host.Tick(2.5);
        var finished = new List<Deck>();
        page.Finished += finished.Add;

        Click(host, page.DoneButton);                                                     // Create deck: the editor, and nothing else
        Assert.IsType<DeckEditor>(page.Editor);
        Assert.Empty(work.Deck!.Cards);
        page.Tick();
        Assert.Empty(finished);                                                           // the control: with time left the page does not finish

        now = Start.AddMinutes(10).AddSeconds(1);
        page.Tick();                                                                      // the time is up, in the editor, with no card put in
        var deck = Assert.Single(finished);
        Assert.Equal("0:00 left", page.ClockWords);
        Assert.True(DeckRules.CanBePlayed(Pack, deck, DuelFormat.PvPAlternating, 50));
        Assert.True(Draft.Fits(deck, work.Pool));
        Assert.Equal(Draft.BestSchool(Pack, work.Pool), deck.School);
        Assert.True(work.Done);
    }

    /// <summary>Clicks cards of the pool, one copy each, round after round, until what is in the deck can be played.</summary>
    private static void FillUntilPlayable(DeckEditor editor, DraftWork work, DuelFormat format = DuelFormat.PvPAlternating, int level = 50)
    {
        var spells = work.Pool.Keys.OrderBy(k => k, StringComparer.Ordinal).Select(Pack.Spell).Where(s => s.GoesInDecks && DeckRules.IsAllowed(s, format, level)).ToArray();
        for (int round = 0; round < 3 && !DeckRules.CanBePlayed(Pack, editor.Deck, format, level); round++)
            foreach (var spell in spells)
            {
                if (DeckRules.CanBePlayed(Pack, editor.Deck, format, level)) break;
                if (DeckRules.Copies(editor.Deck, spell.Id, false) < work.Pool[spell.Id]) editor.Click(spell);
            }
        Assert.True(DeckRules.CanBePlayed(Pack, editor.Deck, format, level));
    }

    [Fact]
    public void When_the_time_is_up_the_deck_is_what_it_is_and_one_is_built_when_it_is_too_small()
    {
        // No deck started: one is built.
        var work = Work();
        var page = new DraftPage(Pack, work, 50, DuelFormat.PvPAlternating) { Now = () => Start.AddMinutes(9) };
        var host = Open(page);
        var finished = new List<Deck>();
        page.Finished += finished.Add;

        page.Tick();
        Assert.Empty(finished);                                                           // a minute left: nothing yet (the control for the time check)
        Assert.Equal("1:00 left", page.ClockWords);
        page.Now = () => Start.AddMinutes(10).AddSeconds(1);
        page.Tick();
        var deck = Assert.Single(finished);
        Assert.Equal("0:00 left", page.ClockWords);
        Assert.True(DeckRules.CanBePlayed(Pack, deck, DuelFormat.PvPAlternating, 50));
        Assert.True(Draft.Fits(deck, work.Pool));

        // A deck started and too small: it is built out of the pool with the school the player had.
        var work2 = Work();
        var now2 = Start.AddMinutes(1);
        var page2 = new DraftPage(Pack, work2, 50, DuelFormat.PvPAlternating) { Now = () => now2 };
        var host2 = Open(page2);
        host2.Tick(2.5);
        Click(host2, page2.SchoolPicks.Single(s => s.School == "death").Pick);
        Assert.Equal("death", work2.Deck!.School);
        Assert.Empty(work2.Deck.Cards);
        var done = new List<Deck>();
        page2.Finished += done.Add;
        now2 = Start.AddMinutes(11);
        page2.Tick();                                                                     // the time is up, in the editor
        var built = Assert.Single(done);
        Assert.Equal("death", built.School);
        Assert.True(DeckRules.CanBePlayed(Pack, built, DuelFormat.PvPAlternating, 50));
        Assert.True(Draft.Fits(built, work2.Pool));
    }

    [Fact]
    public void A_page_that_was_left_does_not_finish_the_draft_later()
    {
        var work = Work();
        var page = new DraftPage(Pack, work, 50, DuelFormat.PvPAlternating) { Now = () => Start.AddMinutes(30) };
        var root = new Grid { Children = { page } };
        var host = Open(root);
        var finished = new List<Deck>();
        page.Finished += finished.Add;

        root.Children.Remove(page);                                                       // the router shows another page
        page.Tick();
        Assert.Empty(finished);
        Assert.False(work.Done);

        // The control: the same page, still on the screen, finishes.
        var work2 = Work();
        var shown = new DraftPage(Pack, work2, 50, DuelFormat.PvPAlternating) { Now = () => Start.AddMinutes(30) };
        var root2 = new Grid { Children = { shown } };
        Open(root2);
        shown.Finished += finished.Add;
        shown.Tick();
        Assert.Single(finished);
    }

    [Fact]
    public void The_timer_of_the_page_runs_on_the_host_and_ends_the_draft_when_the_time_is_up()
    {
        var work = Work();
        var page = new DraftPage(Pack, work, 50, DuelFormat.PvPAlternating) { Now = () => Start.AddMinutes(10).AddSeconds(5) };
        var finished = new List<Deck>();
        page.Finished += finished.Add;
        var host = Open(page);                                                            // drawn: it runs
        Assert.Empty(finished);                                                           // it does not finish while it is drawn
        host.Tick(0.3);
        Assert.Single(finished);
    }

    [Fact]
    public void Back_and_Esc_leave_the_page_and_Esc_goes_to_the_menu_when_the_router_listens()
    {
        var page = new DraftPage(Pack, Work(), 50, DuelFormat.PvPAlternating) { Now = () => Start.AddMinutes(1) };
        var host = Open(page);
        host.Tick(2.5);
        int closed = 0, menu = 0;
        page.Closed += () => closed++;
        Click(host, page.BackButton);
        Press(host, Key.Escape);
        Assert.Equal(2, closed);
        page.MenuWanted += () => menu++;
        Press(host, Key.Escape);
        Assert.Equal((2, 1), (closed, menu));
    }

    [Fact]
    public void The_draft_page_draws_the_pack_rip_over_the_packs_at_first()
    {
        var page = new DraftPage(Pack, Work(), 50, DuelFormat.PvPAlternating) { Now = () => Start.AddMinutes(1) };
        var host = Open(page);
        page.Rip!.Seek(0.5);
        Shot("laneB-rip.png", host);
        page.Rip.Seek(1.1);
        Shot("laneB-rip2.png", host);
        page.Rip.Seek(0);
        Assert.NotNull(page.Rip);
        host.Tick(0.4);
        Assert.NotNull(page.Rip);
        host.Tick(2.0);
        Assert.Null(page.Rip);
    }
}
