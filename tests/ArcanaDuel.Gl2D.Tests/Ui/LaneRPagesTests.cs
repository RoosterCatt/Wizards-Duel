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

/// <summary>Phase D, lane R: the Sandbox Options page (the rules tab, the wizard stats tab with its drawn sliders), the page-level pip school picker and the replays page. Everything is driven
/// through the host's real events (mouse down, move, up, keys); <c>WD_LANER_DIR</c> names a folder to write a picture of each page into.</summary>
public class LaneRPagesTests
{
    private static readonly UiFonts Fonts = UiFonts.Lato();
    private readonly ITestOutputHelper output;

    public LaneRPagesTests(ITestOutputHelper output) => this.output = output;

    // ---------------------------------------------------------------- helpers

    private static UiHost Host(Element page, int w = 1920, int h = 1080)
    {
        var host = new UiHost(Fonts) { Root = page };
        Show(host, w, h);
        return host;
    }

    private static void Show(UiHost host, int w = 1920, int h = 1080) => Draw2DSurface.RenderRgba(w, h, c => { host.Layout(w, h); host.Render(c); });

    private static IEnumerable<Element> Walk(Element e)
    {
        yield return e;
        foreach (var c in e.VisualChildren)
            foreach (var d in Walk(c)) yield return d;
    }

    private static List<string> Texts(Element page) => Seen.Words(page).ToList();

    private static (int X, int Y) Centre(Element e)
    {
        var r = HoverTip.OnScreen(e);
        return ((int)(r.X + r.Width / 2), (int)(r.Y + r.Height / 2));
    }

    private static void Move(UiHost host, int x, int y) => host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, x, y));
    private static void Down(UiHost host, int x, int y) => host.Dispatch(new WindowEvent(WindowEventKind.MouseDown, x, y, Button: MouseButton.Left));
    private static void Up(UiHost host, int x, int y) => host.Dispatch(new WindowEvent(WindowEventKind.MouseUp, x, y, Button: MouseButton.Left));

    private static void Click(UiHost host, Element e, int w = 1920, int h = 1080)
    {
        var (x, y) = Centre(e);
        Move(host, x, y);
        Down(host, x, y);
        Up(host, x, y);
        Show(host, w, h);
    }

    private static void Press(UiHost host, Key key) => host.Dispatch(new WindowEvent(WindowEventKind.KeyDown, Key: key));

    /// <summary>The screen x of a place along a slider's track, as a fraction (0 = the knob at its least, 1 = at its most): the track is laid out in its own box and drawn through the page's scale.</summary>
    private static int TrackX(StatSlider s, double fraction)
    {
        var r = HoverTip.OnScreen(s.TrackElement);
        double k = r.Width / s.TrackElement.RenderBounds.Width;
        double beside = Seen.New ? ArcanaDuel.App.Logic.Pages.OptionPages.Beside : 10.5, left = beside * k, right = r.Width - left;
        return (int)Math.Round(r.X + left + (right - left) * fraction);
    }

    private static int TrackY(StatSlider s) => Centre(s.TrackElement).Y;

    private static string? Picture(string name)
    {
        string? folder = Environment.GetEnvironmentVariable("WD_LANER_DIR");
        if (string.IsNullOrEmpty(folder)) return null;
        Directory.CreateDirectory(folder);
        return Path.Combine(folder, name);
    }

    private static void Snap(Element page, int w, int h, string name)
    {
        if (Picture(name) is not { } file) return;
        PngWriter.WriteFile(file, ChromeSheet.Render(page, w, h), w, h);
    }

    /// <summary>What WPF's WizardStats starts with: pinned here by hand (a slider's Default is read from the same record, so a changed default must fail this).</summary>
    private static readonly (string Id, int Min, int Max, int Step, int Default, string Unit, string Shown)[] Sliders =
    {
        ("Health", 50, 300, 10, 100, "%", "100%"),
        ("StartingPips", 0, 7, 1, 0, "", "0"),
        ("PowerPips", -50, 60, 5, 0, "%", "0%"),
        ("Damage", 0, 200, 5, 0, "%", "0%"),
        ("Resist", 0, 80, 5, 0, "%", "0%"),
        ("Critical", 0, 100, 5, 0, "%", "0%"),
        ("Block", 0, 100, 5, 0, "%", "0%"),
        ("Pierce", 0, 50, 1, 0, "%", "0%"),
        ("Accuracy", 0, 30, 1, 0, "%", "0%"),
        ("HealingOut", 0, 100, 5, 0, "%", "0%"),
        ("HealingIn", 0, 100, 5, 0, "%", "0%"),
    };

    // ================================================================ the rules page

    private static string Word(Element tab) => tab is RulesPage.BackpackTab b ? b.Word : Seen.Said(tab);

    [Fact]
    public void The_rules_page_has_both_tabs_and_shows_one_at_a_time()
    {
        var page = new RulesPage(new GameRules());
        var host = Host(page);
        var texts = Texts(page);
        Assert.Contains(Seen.New ? "Sandbox options" : "Sandbox Options", texts);
        foreach (string t in Seen.New ? new[] { "Time to choose, in PvE", "Time to choose, in PvP" } : new[] { "Time to choose" }) Assert.Contains(t, texts);
        Assert.Contains("Fast PvP", texts);
        Assert.Contains("Wizard stats", texts);
        Assert.Equal("Rules", Word(page.RulesTab));
        Assert.Equal("Wizard stats", Word(page.StatsTab));

        // The rules are shown first; the stats are in the bag, hidden, and take no mouse.
        Assert.False(page.ShowingStats);
        var hiddenTrack = page.SliderFor("Health").TrackElement;
        var (hx, hy) = Centre(hiddenTrack);
        Assert.NotSame(hiddenTrack, host.HitAt(new Point(hx, hy)));
        var (px, py) = Centre(page.SecondsPick(true, 30));
        Assert.Same(page.SecondsPick(true, 30), host.HitAt(new Point(px, py)));

        Click(host, page.StatsTab);
        Assert.True(page.ShowingStats);
        Assert.True(page.StatsTab.On());
        Assert.False(page.RulesTab.On());
        var track = page.SliderFor("Health").TrackElement;
        var (tx, ty) = Centre(track);
        Assert.Same(track, host.HitAt(new Point(tx, ty)));

        Click(host, page.RulesTab);
        Assert.False(page.ShowingStats);
        Assert.NotSame(track, host.HitAt(new Point(tx, ty)));
    }

    [Fact]
    public void The_bag_is_one_size_on_both_tabs_and_the_chosen_tab_is_taller_and_joined_to_it()
    {
        var page = new RulesPage(new GameRules());
        var host = Host(page);
        Show(host);       // C3: a second pass, as every frame of the real window is one; the rules tab (now with the Battle report) is the taller of the two once its text has its width
        if (Seen.New)
        {
            var (on, off) = (HoverTip.OnScreen(page.RulesTab), HoverTip.OnScreen(page.StatsTab));
            Assert.True(on.Height > off.Height + 10 && on.Bottom > off.Bottom + 5, $"the open tab {on} is no taller than {off}");
            Seen.EverythingHasItsRoom(page, 1920, 1080, "the rules");
            Click(host, page.StatsTab);
            Seen.EverythingHasItsRoom(page, 1920, 1080, "the stats");
            var (rules, stats) = (HoverTip.OnScreen(page.RulesTab), HoverTip.OnScreen(page.StatsTab));
            Assert.Equal((on.X, off.X, on.Height, off.Height, on.Y, off.Y), (rules.X, stats.X, stats.Height, rules.Height, stats.Y, rules.Y));       // nothing jumps
            return;
        }
        var bag1 = page.Bag.RenderBounds;
        var rulesTabOn = page.RulesTab.RenderBounds;
        var statsTabOff = page.StatsTab.RenderBounds;
        Assert.Equal(80, rulesTabOn.Height);
        Assert.Equal(68, statsTabOff.Height);
        Assert.True(rulesTabOn.Bottom > bag1.Top, "the chosen tab reaches down into the bag's top line");
        Assert.True(statsTabOff.Bottom <= bag1.Top + 0.01, "a tab not chosen stands on the bag");

        Click(host, page.StatsTab);
        Assert.Equal(bag1, page.Bag.RenderBounds);        // nothing jumps
        Assert.Equal(80, page.StatsTab.RenderBounds.Height);
        Assert.Equal(68, page.RulesTab.RenderBounds.Height);
    }

    [Fact]
    public void The_time_to_choose_and_fast_pvp_picks_set_the_rule_and_tell_the_router()
    {
        var page = new RulesPage(new GameRules());
        var host = Host(page);
        var told = new List<GameRules>();
        page.Changed += told.Add;

        // The picked one of each row is bright: the defaults are 30 s and 20 s, Fast PvP off.
        Assert.True(page.SecondsPick(true, 30).On());
        Assert.True(page.SecondsPick(false, 20).On());
        Assert.True(page.FastPick(false).On());
        Assert.False(page.FastPick(true).On());

        Click(host, page.SecondsPick(false, 45));
        Click(host, page.SecondsPick(true, 0));
        Click(host, page.FastPick(true));

        Assert.Equal(new GameRules { PvPSeconds = 45, PvESeconds = 0, FastPvP = true }, page.Rules);
        Assert.Equal(3, told.Count);
        Assert.Equal(new GameRules { PvPSeconds = 45 }, told[0]);
        Assert.Equal(new GameRules { PvPSeconds = 45, PvESeconds = 0 }, told[1]);
        Assert.Equal(page.Rules, told[2]);
        Assert.True(page.SecondsPick(false, 45).On());
        Assert.False(page.SecondsPick(false, 20).On());
        Assert.True(page.SecondsPick(true, 0).On());
        Assert.False(page.SecondsPick(true, 30).On());
        Assert.True(page.FastPick(true).On());
        Assert.False(page.FastPick(false).On());

        // Every choice of the game is a board, in both rows.
        foreach (int s in GameRules.TurnChoices) { Assert.NotNull(page.SecondsPick(true, s)); Assert.NotNull(page.SecondsPick(false, s)); }

        // A page opened with other rules starts on them (control: nothing is pinned to the defaults).
        var other = new RulesPage(new GameRules { PvESeconds = 10, PvPSeconds = 60, FastPvP = true });
        Assert.True(other.SecondsPick(true, 10).On());
        Assert.True(other.SecondsPick(false, 60).On());
        Assert.True(other.FastPick(true).On());
        Assert.False(other.SecondsPick(true, 30).On());
    }

    [Fact]
    public void Every_slider_starts_where_the_stats_start_and_says_so()
    {
        var page = new RulesPage(new GameRules());
        Host(page);
        Assert.Equal(Sliders.Length, WizardStats.Sliders.Count);
        var fresh = new WizardStats();
        foreach (var (id, min, max, step, def, unit, shown) in Sliders)
        {
            var slider = page.SliderFor(id);
            Assert.Equal((min, max, step, def, unit), (slider.Stat.Min, slider.Stat.Max, slider.Stat.Step, slider.Stat.Default, slider.Stat.Unit));
            Assert.Equal(def, slider.Stat.Get(fresh));          // the record says the same as the slider
            Assert.Equal(def, slider.Value);
            Assert.Equal(shown, slider.Shown);
        }
        // The words of a value (control for the formats): a gain over a floor that goes under zero says "+", the rest do not.
        Assert.Equal("+5%", StatSlider.Words(WizardStats.Sliders.Single(s => s.Id == "PowerPips"), 5));
        Assert.Equal("-20%", StatSlider.Words(WizardStats.Sliders.Single(s => s.Id == "PowerPips"), -20));
        Assert.Equal("0%", StatSlider.Words(WizardStats.Sliders.Single(s => s.Id == "PowerPips"), 0));
        Assert.Equal("120%", StatSlider.Words(WizardStats.Sliders.Single(s => s.Id == "Health"), 120));
        Assert.Equal("3", StatSlider.Words(WizardStats.Sliders.Single(s => s.Id == "StartingPips"), 3));
    }

    [Fact]
    public void A_slider_opened_with_stats_shows_them_and_a_value_out_of_range_is_snapped_in()
    {
        var page = new RulesPage(new GameRules { Stats = new WizardStats { Health = 150, StartingPips = 2, PowerPips = -20, Damage = 35 } });
        Host(page);
        Assert.Equal("150%", page.SliderFor("Health").Shown);
        Assert.Equal("2", page.SliderFor("StartingPips").Shown);
        Assert.Equal("-20%", page.SliderFor("PowerPips").Shown);
        Assert.Equal("35%", page.SliderFor("Damage").Shown);

        var wild = new RulesPage(new GameRules { Stats = new WizardStats { Health = 9999, Resist = -4, Pierce = 33 } });
        Assert.Equal(300, wild.SliderFor("Health").Value);
        Assert.Equal(0, wild.SliderFor("Resist").Value);
        Assert.Equal(33, wild.SliderFor("Pierce").Value);
    }

    [Fact]
    public void Dragging_the_knob_sets_the_stat_and_the_page_tells_the_router_once_when_it_is_let_go()
    {
        var page = new RulesPage(new GameRules());
        var host = Host(page);
        Click(host, page.StatsTab);
        var told = new List<GameRules>();
        page.Changed += told.Add;

        var health = page.SliderFor("Health");
        int y = TrackY(health);
        Down(host, TrackX(health, 0.52), y);
        // 50 + 0.52 * 250 = 180: a step of ten (the middle, 175, is a tie that a pixel decides, so it is not used).
        Assert.Equal(180, health.Value);
        Assert.Equal("180%", health.Shown);
        Assert.Equal(180, page.Rules.Stats.Health);
        Assert.Empty(told);

        // The mouse goes off the track, up and away: the knob still follows it by its x (the mouse is kept).
        Move(host, TrackX(health, 0.2), y - 300);
        Assert.Equal(100, health.Value);
        Move(host, TrackX(health, 1.0) + 400, y + 200);
        Assert.Equal(300, health.Value);                 // never over its most
        Move(host, TrackX(health, 0.0) - 400, y);
        Assert.Equal(50, health.Value);                  // nor under its least
        Assert.Empty(told);

        Move(host, TrackX(health, 0.4), y);
        Up(host, TrackX(health, 0.4), y);
        Assert.Equal(150, health.Value);
        Assert.Single(told);
        Assert.Equal(new GameRules { Stats = new WizardStats { Health = 150 } }, told[0]);

        // Once let go, moving the mouse moves nothing (control).
        Move(host, TrackX(health, 0.9), y);
        Assert.Equal(150, health.Value);
        Assert.Equal(150, page.Rules.Stats.Health);
    }

    [Fact]
    public void A_click_on_the_track_goes_there_and_every_place_snaps_to_a_step_inside_its_range()
    {
        var page = new RulesPage(new GameRules());
        var host = Host(page);
        Click(host, page.StatsTab);
        foreach (var (id, min, max, step, _, _, _) in Sliders)
        {
            var s = page.SliderFor(id);
            int y = TrackY(s);
            var seen = new SortedSet<int>();
            int previous = int.MinValue;
            for (int i = 0; i <= 100; i++)
            {
                double f = i / 100.0;
                Down(host, TrackX(s, f), y);
                Up(host, TrackX(s, f), y);
                Assert.InRange(s.Value, min, max);
                Assert.Equal(0, (s.Value - min) % step);                 // a step of its own, from its least
                Assert.True(s.Value >= previous, $"{id}: the knob never goes back as the mouse goes right ({previous} then {s.Value})");
                previous = s.Value;
                seen.Add(s.Value);
                Assert.Equal(s.Value, s.Stat.Get(page.Rules.Stats));      // the rule is the knob
            }
            Assert.Equal(min, seen.Min);
            Assert.Equal(max, seen.Max);
        }

        // Control: just over the middle of the Health track is just over the middle of its range, not an end (a knob that snapped wrongly would not be here).
        var health = page.SliderFor("Health");
        Down(host, TrackX(health, 0.52), TrackY(health));
        Up(host, TrackX(health, 0.52), TrackY(health));
        Assert.Equal(180, health.Value);
    }

    [Fact]
    public void A_value_is_snapped_to_the_nearest_step_with_a_half_going_up_and_kept_in_range()
    {
        var page = new RulesPage(new GameRules());
        Host(page);
        var told = new List<int>();
        var health = page.SliderFor("Health");                    // 50 to 300 by 10
        health.Moved += told.Add;
        foreach (var (put, want) in new[] { (174, 170), (175, 180), (176, 180), (55, 60), (54, 50), (9999, 300), (-5, 50), (304, 300), (296, 300), (299, 300) })
        {
            health.Move(put);
            Assert.Equal(want, health.Value);
            Assert.Equal(want, page.Rules.Stats.Health);
            Assert.Equal($"{want}%", health.Shown);
        }
        var power = page.SliderFor("PowerPips");                  // -50 to 60 by 5
        power.Move(-22);
        Assert.Equal(-20, power.Value);
        power.Move(-23);
        Assert.Equal(-25, power.Value);
        power.Move(-500);
        Assert.Equal(-50, power.Value);
        Assert.Equal("-50%", power.Shown);
        power.Move(3);
        Assert.Equal("+5%", power.Shown);
        var pips = page.SliderFor("StartingPips");                // 0 to 7 by 1
        pips.Move(4);
        Assert.Equal("4", pips.Shown);
        pips.Move(80);
        Assert.Equal("7", pips.Shown);
        Assert.Equal(new WizardStats { Health = 300, PowerPips = 5, StartingPips = 7 }, page.Rules.Stats);
        // The same value again tells nobody (control: Moved is for a change).
        int count = told.Count;
        health.Move(300);
        Assert.Equal(count, told.Count);
    }

    [Fact]
    public void The_arrow_keys_nudge_a_slider_by_a_step_and_stop_at_the_ends()
    {
        var page = new RulesPage(new GameRules());
        var host = Host(page);
        Click(host, page.StatsTab);
        var told = new List<GameRules>();
        page.Changed += told.Add;

        // A click on the track gives the slider the keys.
        var health = page.SliderFor("Health");
        Down(host, TrackX(health, 0.0), TrackY(health));
        Up(host, TrackX(health, 0.0), TrackY(health));
        Assert.Equal(50, health.Value);
        Assert.Same(health, host.FocusedElement);
        told.Clear();

        Press(host, Key.Right);
        Assert.Equal(60, health.Value);
        Press(host, Key.Up);
        Assert.Equal(70, health.Value);
        Press(host, Key.Left);
        Press(host, Key.Down);
        Press(host, Key.Down);
        Assert.Equal(50, health.Value);
        Assert.Equal(60, told[0].Stats.Health);
        Assert.Equal(5, told.Count);                     // each key lets it go
        Press(host, Key.Left);                            // control: not under its least
        Assert.Equal(50, health.Value);
        Assert.Equal(new GameRules { Stats = new WizardStats { Health = 50 } }, page.Rules);

        // The same by hand, as the WPF test does: Nudge past an end stays at the end.
        var pierce = page.SliderFor("Pierce");
        pierce.Nudge(99);
        Assert.Equal("50%", pierce.Shown);
        var damage = page.SliderFor("Damage");
        damage.Nudge(-1);
        Assert.Equal("0%", damage.Shown);
        var power = page.SliderFor("PowerPips");
        power.Nudge(1);
        Assert.Equal("+5%", power.Shown);

        // Esc is not eaten by a slider: it goes up to the page (nobody listens to the menu here, so the page closes).
        bool closed = false;
        page.Closed += () => closed = true;
        Press(host, Key.Escape);
        Assert.True(closed);
    }

    [Fact]
    public void Reset_all_puts_every_stat_back_and_tells_the_router()
    {
        var start = new GameRules { PvESeconds = 15, Stats = new WizardStats { Health = 250, StartingPips = 5, PowerPips = 30, Damage = 100, Resist = 40, Critical = 50, Block = 20, Pierce = 12, Accuracy = 7, HealingOut = 60, HealingIn = 10 } };
        var page = new RulesPage(start);
        var host = Host(page);
        Click(host, page.StatsTab);
        Assert.Equal("250%", page.SliderFor("Health").Shown);
        var told = new List<GameRules>();
        page.Changed += told.Add;

        Click(host, page.ResetButton);
        Assert.Single(told);
        Assert.Equal(new GameRules { PvESeconds = 15 }, told[0]);        // the stats are the default, the times are kept
        Assert.True(told[0].Stats.IsDefault);
        foreach (var (id, _, _, _, def, _, shown) in Sliders)
        {
            Assert.Equal(def, page.SliderFor(id).Value);
            Assert.Equal(shown, page.SliderFor(id).Shown);
        }

        // Moved after the reset, the slider goes on from the default (control: the reset left it alive).
        page.SliderFor("Health").Nudge(1);
        Assert.Equal(110, page.Rules.Stats.Health);
    }

    [Fact]
    public void Back_and_Escape_close_the_page_and_the_menu_board_asks_for_the_menu()
    {
        var page = new RulesPage(new GameRules());
        var host = Host(page);
        int closed = 0, menu = 0;
        page.Closed += () => closed++;
        Click(host, page.BackButton);
        Assert.Equal(1, closed);
        Press(host, Key.Escape);
        Assert.Equal(2, closed);

        page.MenuWanted += () => menu++;
        Press(host, Key.Escape);
        Assert.Equal((2, 1), (closed, menu));            // with the router listening, Esc goes to the main screen
    }

    [Fact]
    public void A_small_window_shrinks_the_bag_and_the_slider_still_goes_where_the_mouse_is()
    {
        var page = new RulesPage(new GameRules());
        var host = Host(page, 900, 520);
        Click(host, page.StatsTab, 900, 520);
        if (Seen.New) Seen.EverythingHasItsRoom(page, 900, 520, "the stats");
        else
        {
            Assert.True(page.BagScale < 0.95, $"the bag is shrunk to fit ({page.BagScale:0.00})");
            var screen = HoverTip.OnScreen(page.Bag);
            Assert.True(screen.Right <= 900 + 0.5 && screen.Bottom <= 520 + 0.5, $"the bag is in the window: {screen}");
        }

        var health = page.SliderFor("Health");
        int y = TrackY(health);
        foreach (var f in new[] { 0.0, 0.1, 0.33, 0.62, 0.9, 1.0 })
        {
            Down(host, TrackX(health, f), y);
            Up(host, TrackX(health, f), y);
            double exact = 50 + f * 250;                                // where the mouse is, in the units of the stat
            Assert.Equal(0, (health.Value - 50) % 10);                  // a step of its own
            Assert.True(Math.Abs(health.Value - exact) <= 5 + 2, $"f={f}: the knob ({health.Value}) is where the mouse is ({exact}); a shrunken bag would put it far off");
        }
        if (Seen.New) return;
        output.WriteLine($"bag scale at 900x520 = {page.BagScale:0.000}");

        // A big window leaves it at its own size (never larger: a Viewbox that is DownOnly).
        var big = new RulesPage(new GameRules());
        Host(big, 2560, 1440);
        Assert.Equal(1.0, big.BagScale);
    }

    [Fact]
    public void The_rules_page_draws_at_every_size_and_leaves_pictures()
    {
        foreach (var (w, h) in new[] { (1280, 720), (1920, 1080), (900, 520) })
        {
            var page = new RulesPage(new GameRules());
            Assert.True(Marks(page, w, h) > 4000, $"rules {w}x{h} draws something");
            page.ShowTab(stats: true);
            Assert.True(Marks(page, w, h) > 4000, $"stats {w}x{h} draws something");
        }
        var rules = new RulesPage(new GameRules());
        Snap(rules, 1280, 720, "laneR-rules.png");
        var stats = new RulesPage(new GameRules { Stats = new WizardStats { Health = 150, StartingPips = 2, PowerPips = -20, Damage = 35, Resist = 20, Critical = 60, Pierce = 12 } });
        stats.ShowTab(stats: true);
        Snap(stats, 1280, 720, "laneR-stats.png");
        var stats2 = new RulesPage(new GameRules { Stats = new WizardStats { Health = 150, StartingPips = 2, PowerPips = -20, Damage = 35 } });
        stats2.ShowTab(stats: true);
        Snap(stats2, 1920, 1080, "laneR-stats-1080.png");
    }

    private static int Marks(Element page, int w, int h)
    {
        var img = ChromeSheet.Render(page, w, h);
        int marks = 0;
        for (int i = 0; i < img.Length; i += 4)
            if (Math.Abs(img[i] - 0x1f) + Math.Abs(img[i + 1] - 0x4a) + Math.Abs(img[i + 2] - 0x4c) > 60) marks++;
        return marks;
    }

    // ================================================================ the pip school picker

    private sealed class Stage : ScreenPage
    {
        public Stage(PipSchoolPicker picker)
        {
            picker.HorizontalAlignment = HorizontalAlignment.Left;
            picker.VerticalAlignment = VerticalAlignment.Bottom;
            picker.Margin = new Thickness(100, 0, 0, 80);
            Body.Children.Add(picker);
        }
    }

    private static WizardView Me(string? pipSchool, double stored = 1.5) =>
        ChromeSheet.Wizard(0, 0, "Ben", "fire", 100, 100, 0, 0, player: true) with { PipSchool = pipSchool, StoredPower = stored };

    [Fact]
    public void The_pip_school_picker_shows_the_school_opens_the_seven_and_picks_one()
    {
        var picker = new PipSchoolPicker();
        var page = new Stage(picker);
        var host = Host(page, 1280, 720);

        // Without a pip school nothing is shown.
        picker.Show(Me(null), yourTurn: true);
        Assert.Equal(Visibility.Collapsed, picker.Visibility);
        picker.Show(Me("fire"), yourTurn: true);
        Assert.Equal(Visibility.Visible, picker.Visibility);
        Show(host, 1280, 720);
        Assert.Equal("fire", picker.School);
        Assert.True(picker.CanChoose);
        Assert.Equal($"{Palette.SchoolName("fire")} pips", picker.ButtonText);
        Assert.Contains("1.5 stored", picker.Button.ToolTip!.ToString());
        Assert.Contains("Click to collect pips of another school", picker.Button.ToolTip!.ToString());
        Assert.False(picker.IsOpen);

        string? chosen = null;
        picker.Chosen += s => chosen = s;
        Click(host, picker.Button, 1280, 720);
        Assert.True(picker.IsOpen);
        Assert.Same(picker.Layer.Parent, page.Over);
        var choices = picker.Open();
        Assert.Equal(7, choices.Count);
        Show(host, 1280, 720);

        // The seven stand above the button, one per school.
        var button = HoverTip.OnScreen(picker.Button);
        Assert.All(choices, c => Assert.True(c.RenderBounds.Bottom <= button.Y, "the row is above the button"));
        Assert.Equal(7, choices.Select(c => c.RenderBounds.X).Distinct().Count());

        int at = Spell.SevenSchools.ToList().IndexOf("ice");
        Click(host, choices[at], 1280, 720);
        Assert.Equal("ice", chosen);
        Assert.False(picker.IsOpen);

        // A click outside shuts the row without choosing (control).
        chosen = null;
        Click(host, picker.Button, 1280, 720);
        Assert.True(picker.IsOpen);
        Show(host, 1280, 720);
        Move(host, 1200, 100);
        Down(host, 1200, 100);
        Up(host, 1200, 100);
        Assert.False(picker.IsOpen);
        Assert.Null(chosen);
    }

    [Fact]
    public void The_pip_school_picker_can_only_be_used_on_your_turn()
    {
        var picker = new PipSchoolPicker();
        var page = new Stage(picker);
        var host = Host(page, 1280, 720);
        picker.Show(Me("storm", 0.25), yourTurn: false);
        Show(host, 1280, 720);
        Assert.False(picker.CanChoose);
        Assert.Equal(0.5, picker.Button.Opacity);
        Assert.Contains("You can change the school on your turn", picker.Button.ToolTip!.ToString());
        Assert.Contains("0.25 stored", picker.Button.ToolTip!.ToString());

        picker.Show(Me("storm", 0.25), yourTurn: true);
        picker.Open();
        Assert.True(picker.IsOpen);
        picker.Show(Me("storm", 0.25), yourTurn: false);
        Assert.False(picker.IsOpen, "the turn passes: the seven shut");

        // The school of the pips is marked on the picked one and follows the wizard.
        picker.Show(Me("death", 2), yourTurn: true);
        Assert.Equal("death", picker.School);
        Assert.Contains(Palette.SchoolName("death"), picker.ButtonText);
        Snap(page, 1280, 360, "laneR-pips-closed.png");
        picker.Open();
        Show(host, 1280, 720);
        if (Picture("laneR-pips-open.png") is { } file) PngWriter.WriteFile(file, ChromeSheet.Render(page, 1280, 360), 1280, 360);
    }

    // ================================================================ the replays page

    private static string TempFolder() => Path.Combine(Path.GetTempPath(), "wd-laner-replays-" + Guid.NewGuid().ToString("N"));

    private static ReplayBook BookWith(string folder, int ok, bool broken)
    {
        var book = new ReplayBook(folder);
        for (int i = 0; i < ok; i++)
        {
            using var one = DuelSession.Start(SampleContent.StarterPack, new DuelChoices { Seed = 3 + i, SideSize = 2, PlayerSchool = "fire" });
            var replay = one.Record(i == 0 ? "RoosterCat and a computer wizard against two computer wizards" : "Ben against Aric", "0.8.3");
            if (i == 1) replay = replay with { Stamp = "old" };
            string path = book.Save(replay);
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(-i));       // newest first, in the order made
        }
        if (broken)
        {
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, "broken" + Replay.Extension);
            File.WriteAllText(path, "{");
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(-10));
        }
        return book;
    }

    [Fact]
    public void An_empty_replay_book_says_so()
    {
        string folder = TempFolder();
        try
        {
            var page = new ReplaysPage(SampleContent.StarterPack, new ReplayBook(folder));
            var host = Host(page, 1280, 720);
            Assert.Equal(0, page.Count);
            var texts = Texts(page);
            Assert.Contains("Replays", texts);
            Assert.Contains("No replays yet", texts);
            Assert.Contains(texts, t => t.StartsWith("At the end of a duel, Save replay keeps it here."));
            Assert.Empty(page.DeleteButtons);
            Snap(page, 1280, 720, "laneR-replays-empty.png");
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }
    }

    [Fact]
    public void The_replays_page_lists_them_newest_first_and_watch_hands_one_to_the_router()
    {
        string folder = TempFolder();
        try
        {
            var book = BookWith(folder, ok: 2, broken: true);
            var page = new ReplaysPage(SampleContent.StarterPack, book);
            var host = Host(page, 1280, 720);
            Assert.Equal(3, page.Count);
            var texts = Texts(page);
            Assert.Contains("3 saved", texts);
            Assert.Contains(texts, t => t.Contains("Saved by version 0.8.3: it may go differently in this one."));
            // The first has a duel's words (2 against 2, level) and the second was saved by another game (it may go differently); the third could not be read.
            Assert.Contains(texts, t => t.Contains("2 against 2, PvE, level") || t.Contains("2 against 2, PvP, level"));
            Assert.Contains(texts, t => t.Contains("it may go differently in this one"));
            Assert.Contains(texts, t => t.Contains("not a replay this version can play", StringComparison.OrdinalIgnoreCase));

            // Watch: the ones that can be read have it, newest first; the broken one only has Delete.
            Assert.Equal(3, page.WatchButtons.Count);
            Assert.NotNull(page.WatchButtons[0]);
            Assert.NotNull(page.WatchButtons[1]);
            Assert.Null(page.WatchButtons[2]);
            Assert.Equal(3, page.DeleteButtons.Count);

            var wanted = new List<Replay>();
            page.WatchWanted += wanted.Add;
            Click(host, page.WatchButtons[0]!, 1280, 720);
            Assert.Single(wanted);
            Assert.Equal("RoosterCat and a computer wizard against two computer wizards", wanted[0].Title);
            Click(host, page.WatchButtons[1]!, 1280, 720);
            Assert.Equal("Ben against Aric", wanted[1].Title);
            Assert.False(wanted[1].SameGame);

            int closed = 0;
            page.Closed += () => closed++;
            Click(host, page.BackButton, 1280, 720);
            Press(host, Key.Escape);
            Assert.Equal(2, closed);
            Snap(page, 1280, 720, "laneR-replays.png");
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }
    }

    [Fact]
    public void Delete_asks_first_and_only_a_yes_takes_the_file_away()
    {
        string folder = TempFolder();
        try
        {
            var book = BookWith(folder, ok: 2, broken: true);
            var page = new ReplaysPage(SampleContent.StarterPack, book);
            var host = Host(page, 1280, 720);
            string first = book.All(SampleContent.StarterPack)[0].Path;
            int files = Directory.GetFiles(folder).Length;
            Assert.Equal(3, files);

            // The questions are answered by the hook: "Keep" leaves it (control), "Delete" takes it away.
            string? asked = null;
            Sketch.Answer = text => { asked = text; return false; };
            try
            {
                Click(host, page.DeleteButtons[0], 1280, 720);
                Assert.Contains("Delete the replay \"RoosterCat and a computer wizard against two computer wizards\"? It can not be brought back.", asked);
                Assert.Equal(3, page.Count);
                Assert.True(File.Exists(first));
                Assert.Equal(3, Directory.GetFiles(folder).Length);

                Sketch.Answer = _ => true;
                Click(host, page.DeleteButtons[0], 1280, 720);
            }
            finally { Sketch.Answer = null; }
            Assert.False(File.Exists(first));
            Assert.Equal(2, Directory.GetFiles(folder).Length);
            Assert.Equal(2, page.Count);
            Assert.Contains("2 saved", Texts(page));

            // The broken one is asked about by its file name.
            Sketch.Answer = text => { asked = text; return true; };
            try { Click(host, page.DeleteButtons[1], 1280, 720); }
            finally { Sketch.Answer = null; }
            Assert.Contains("\"broken\"", asked);
            Assert.Equal(1, page.Count);
            Assert.Single(Directory.GetFiles(folder));

            Sketch.Answer = _ => true;
            try { Click(host, page.DeleteButtons[0], 1280, 720); }
            finally { Sketch.Answer = null; }
            Assert.Equal(0, page.Count);
            Assert.Contains("No replays yet", Texts(page));
            Assert.Empty(Directory.GetFiles(folder));
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }
    }

    [Fact]
    public void Delete_with_the_real_parchment_asks_on_the_page_and_Keep_and_Delete_answer_it()
    {
        string folder = TempFolder();
        try
        {
            var book = BookWith(folder, ok: 1, broken: false);
            var page = new ReplaysPage(SampleContent.StarterPack, book);
            var host = Host(page, 1280, 720);
            Assert.Null(Sketch.Answer);
            int before = page.Over.Children.Count;

            Click(host, page.DeleteButtons[0], 1280, 720);
            Assert.Equal(before + 1, page.Over.Children.Count);                // the parchment is over the page
            var overlay = page.Over.Children[page.Over.Children.Count - 1];
            var keep = Walk(overlay).OfType<ActionButton>().Single(b => b.Text == "Keep");
            var yes = Walk(overlay).OfType<ActionButton>().Single(b => b.Text == "Delete");
            Show(host, 1280, 720);
            Snap(page, 1280, 720, "laneR-replays-ask.png");

            Click(host, keep, 1280, 720);
            Assert.Equal(before, page.Over.Children.Count);
            Assert.Equal(1, page.Count);
            Assert.Single(Directory.GetFiles(folder));

            Click(host, page.DeleteButtons[0], 1280, 720);
            overlay = page.Over.Children[page.Over.Children.Count - 1];
            yes = Walk(overlay).OfType<ActionButton>().Single(b => b.Text == "Delete");
            Click(host, yes, 1280, 720);
            Assert.Equal(before, page.Over.Children.Count);
            Assert.Equal(0, page.Count);
            Assert.Empty(Directory.GetFiles(folder));
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }
    }

    [Fact]
    public void A_long_title_is_cut_with_dots_to_its_line_and_a_short_one_is_whole()
    {
        string folder = TempFolder();
        try
        {
            var book = new ReplayBook(folder);
            using (var one = DuelSession.Start(SampleContent.StarterPack, new DuelChoices { Seed = 3, SideSize = 2, PlayerSchool = "fire" }))
                book.Save(one.Record(string.Join(" and ", Enumerable.Repeat("Somebody With A Rather Long Name", 6)) + " against Aric", "0.8.3"));
            var page = new ReplaysPage(SampleContent.StarterPack, book);
            var host = Host(page, 1280, 720);
            Assert.Equal(1, page.Count);
            // The title block never asks for more than the room beside the buttons, so the row stays inside the panel.
            if (Seen.New)              // written smaller until it fits
            {
                Assert.Contains(Texts(page), t => t.Contains("Somebody With A Rather Long Name and Somebody", StringComparison.Ordinal) && t.EndsWith(" against Aric", StringComparison.Ordinal));
                Seen.EverythingHasItsRoom(page, 1280, 720, "the replays");
                return;
            }
            var panel = Walk(page).OfType<StickerBorder>().First(b => b.Width == 820);
            var screen = HoverTip.OnScreen(panel);
            foreach (var e in Walk(panel)) Assert.True(e.RenderBounds.Right <= screen.Right + 0.5, $"{e.GetType().Name} stays inside the panel ({e.RenderBounds.Right} > {screen.Right})");
            Snap(page, 1280, 720, "laneR-replays-long.png");
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }
    }
}
