using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Careers;
using ArcanaDuel.Play.Roguelike;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>0.8.4.4, task 6.3: the gearset page of the Linux version, used through its own boards with the mouse. What it saves is read back from the disk. The twin of the WPF <c>GearSetPageTests</c>.</summary>
public sealed class GearSetPageGlTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), "wizardsduel-gl-gearsetpage-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }

    private static readonly UiFonts Fonts = UiFonts.Lato();
    private static readonly ContentPack Pack = GearSets.PackFor(SampleContent.StarterPack, RunPools.FromBytes(SampleContent.DefaultRoguePoolBytes)!.Value.RunPack);
    private static readonly Gear[] FireHats = Pack.Gear.Where(g => RunGear.IsReal(g) && g.Slot == "hat" && RunGear.FitsSchool(g, "fire")).ToArray();
    private static readonly Gear Hat50 = FireHats.First(g => g.Level == 50 && g.MaxHealth > 0), Hat40 = FireHats.First(g => g.Level == 40), Hat60 = FireHats.First(g => g.Level == 60);
    private static readonly Gear IceHat = Pack.Gear.First(g => g.Slot == "hat" && g.SchoolOnly && g.School == "ice" && g.Level == 40);
    private static readonly Gear Ring50 = Pack.Gear.First(g => g.Slot == "ring" && !g.SchoolOnly && g.Level == 50);

    private PlayerStore Store() => new(folder);
    private Player Saved => Store().Find("Tester")!;

    private Player SignIn(params Gear[] found)
    {
        var store = Store();
        return store.Found(store.SignIn("Tester", out _)!, found.Select(g => g.Id), out _);
    }

    private (GearSetPage Page, UiHost Host) Open(Player? player, string school = "fire", int level = 50)
    {
        var page = new GearSetPage(Store(), player, Pack, school, level);
        var host = new UiHost(Fonts) { Root = page };
        Draw(host);
        return (page, host);
    }

    /// <summary>A board takes the mouse only once it has been drawn: it sets its look as it is drawn.</summary>
    private static void Draw(UiHost host) => Draw2DSurface.RenderRgba(1280, 720, c => { host.Layout(1280, 720); host.Render(c); });

    private static void Click(UiHost host, Element? e)
    {
        Assert.NotNull(e);
        Draw(host);
        var (x, y) = ((int)Seen.Middle(e).X, (int)Seen.Middle(e).Y);
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, x, y));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseDown, x, y, Button: MouseButton.Left));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseUp, x, y, Button: MouseButton.Left));
        host.Layout(1280, 720);
    }

    private static IEnumerable<Element> Walk(Element e) => e.VisualChildren.SelectMany(Walk).Prepend(e);
    private static List<string> Texts(Element page) => Seen.Words(page).ToList();
    private static int[] Marked(GearSetPage page) => page.LevelPicks.Where(l => l.Marked).Select(l => l.Level).ToArray();
    private static Element Level(GearSetPage page, int level) => page.LevelPicks.Single(l => l.Level == level).Pick;

    [Fact]
    public void A_click_puts_a_piece_on_another_takes_it_off_and_both_are_saved_at_once()
    {
        var (page, host) = Open(SignIn(Hat50, Hat40, Ring50));
        Player? told = null;
        page.Changed += p => told = p;
        Assert.Contains(Texts(page), t => t.Contains("a level 50 duel wears no gear"));
        Assert.Empty(Marked(page));

        Click(host, page.PieceRows[Hat50.Id]);
        Assert.Equal(Hat50.Id, GearSets.At(Saved.GearSets, "fire", 50).BySlot["hat"]);
        Assert.Equal(Hat50.Id, told!.GearSets.Single().BySlot["hat"]);
        Assert.Equal(new[] { 50 }, Marked(page));
        Assert.Contains("Duels of level 50 to 180 wear this set. A slot that is empty here stays empty.", Texts(page));
        Assert.Contains((WizardLevels.Exact("fire", 50).Health + Hat50.MaxHealth).ToString(), Texts(page));

        Click(host, page.PieceRows[Hat40.Id]);
        Assert.Equal(Hat40.Id, Saved.GearSets.Single().BySlot["hat"]);
        Click(host, page.PieceRows[Hat40.Id]);
        Assert.True(Saved.GearSets.Single().IsEmpty);
        Assert.Empty(Marked(page));
        Assert.Contains(WizardLevels.Exact("fire", 50).Health.ToString(), Texts(page));
    }

    [Fact]
    public void A_slot_is_opened_with_a_click_and_emptied_with_its_board()
    {
        var (page, host) = Open(SignIn(Hat50, Ring50));
        Click(host, page.SlotRows["ring"]);
        Assert.Equal(new[] { Ring50.Id }, page.PieceRows.Keys);
        Click(host, page.PieceRows[Ring50.Id]);
        Assert.Null(page.OffButton("hat"));
        Click(host, Seen.New ? page.SlotRows["ring"] : ((Border)page.SlotRows["ring"]).Child is DockPanel line ? line.Children[1] : null);     // a click on a slot (beside its board) only opens it
        Assert.False(Saved.GearSets.Single().IsEmpty);
        Click(host, page.OffButton("ring"));
        Assert.True(Saved.GearSets.Single().IsEmpty);
    }

    [Fact]
    public void Pieces_of_another_school_or_a_higher_level_are_not_offered_and_a_slot_without_any_says_where_gear_comes_from()
    {
        var (page, host) = Open(SignIn(Hat60, Hat40, IceHat, Hat50));
        Assert.Equal(new[] { Hat50.Id, Hat40.Id }, page.PieceRows.Keys);
        Click(host, Level(page, 60));
        Assert.Equal(new[] { Hat60.Id, Hat50.Id, Hat40.Id }, page.PieceRows.Keys);
        Click(host, page.SchoolPicks.Single(s => s.School == "ice").Pick);
        Assert.Contains(IceHat.Id, page.PieceRows.Keys);
        Click(host, page.SlotRows["boots"]);
        Assert.Empty(page.PieceRows);
        Assert.Contains("You have found no boots that a level 60 Ice wizard can wear. Gear comes from Roguelike runs: chests, dungeons and the bazaar.", Texts(page));
    }

    [Fact]
    public void An_empty_level_says_which_lower_set_is_worn_and_can_copy_it()
    {
        var (page, host) = Open(SignIn(Hat50));
        Click(host, page.PieceRows[Hat50.Id]);
        Click(host, Level(page, 100));
        Assert.Contains("This set is empty: a level 100 duel wears your level 50 set.", Texts(page));
        Assert.Contains("Level 100 Fire wizard in your level 50 set", Texts(page));
        Click(host, page.CopyButton);
        Assert.Equal(Hat50.Id, GearSets.At(Saved.GearSets, "fire", 100).BySlot["hat"]);
        Assert.Equal(new[] { 50, 100 }, Marked(page));
        Assert.Null(page.CopyButton);
        Click(host, Level(page, 50));
        Assert.Contains("Duels of level 50 to 90 wear this set. A slot that is empty here stays empty.", Texts(page));
    }

    private static Element School(GearSetPage page, string school) => page.SchoolPicks.Single(s => s.School == school).Pick;

    [Fact]
    public void The_set_for_every_school_fills_the_empty_slots_of_a_school_and_its_own_piece_goes_over_it()
    {
        var any = FireHats.First(g => !g.SchoolOnly && g.Level == 50);
        var own = FireHats.First(g => g.SchoolOnly && g.Level is >= 1 and <= 50);
        var (page, host) = Open(SignIn(any, own, Ring50));
        Click(host, School(page, GearSets.Every));
        Assert.Equal(new[] { any.Id }, page.PieceRows.Keys);
        Click(host, page.PieceRows[any.Id]);
        Click(host, page.SlotRows["ring"]);
        Click(host, page.PieceRows[Ring50.Id]);
        Assert.Equal(2, GearSets.At(Saved.GearSets, GearSets.Every, 50).BySlot.Count);
        Assert.Equal(new[] { 50 }, Marked(page));

        Click(host, School(page, "storm"));
        Assert.Contains("This set is empty: a level 50 duel wears your Every school set.", Texts(page));
        Assert.Contains("Hat, from Every school", Texts(page));
        Assert.Contains(any.Name, Texts(page));
        Assert.Null(page.OffButton("hat"));
        Assert.Empty(Marked(page));

        Click(host, School(page, "fire"));
        Click(host, page.SlotRows["hat"]);
        Click(host, page.PieceRows[own.Id]);
        Assert.DoesNotContain("Hat, from Every school", Texts(page));
        Assert.Contains("Ring, from Every school", Texts(page));
        Assert.NotNull(page.OffButton("hat"));
        Assert.Equal(any.Id, GearSets.At(Saved.GearSets, GearSets.Every, 50).BySlot["hat"]);        // CONTROL: the other set is as it was
    }

    [Fact]
    public void A_found_piece_is_compared_with_the_worn_one_also_right_after_another_was_put_on()
    {
        var (page, host) = Open(SignIn(Hat50, Hat40));
        List<string> Tip(Gear piece)
        {
            Draw(host);
            var at = HoverTip.OnScreen(page.PieceRows[piece.Id]);
            host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, 1, 1, Shift: host.ShiftHeld));
            host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, (int)at.X + 60, (int)at.Y + 20, Shift: host.ShiftHeld));
            host.Tick(5);
            Draw(host);
            return Texts(Assert.IsType<HoverTip>(page.PieceRows[piece.Id].ToolTip).Content!);
        }
        Assert.DoesNotContain(GearText.HoldShift, Tip(Hat40));                  // nothing is worn yet
        Click(host, page.PieceRows[Hat50.Id]);
        Assert.Contains(GearText.HoldShift, Tip(Hat40));
        Assert.DoesNotContain(GearText.HoldShift, Tip(Hat50));                  // the worn piece itself has nothing beside it
        Click(host, page.PieceRows[Hat40.Id]);
        Assert.DoesNotContain(GearText.HoldShift, Tip(Hat40));
        Assert.Contains(GearText.HoldShift, Tip(Hat50));
        Click(host, page.PieceRows[Hat50.Id]);
        host.Dispatch(new WindowEvent(WindowEventKind.KeyDown, Key: Key.Shift));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, 1, 1, Shift: true));
        var lines = Tip(Hat40);
        Assert.Contains(Hat50.Name, lines);
        Assert.Contains(GearText.YouWear, lines);
    }

    [Fact]
    public void A_save_that_fails_says_so()
    {
        var player = SignIn(Hat50);
        string file = Directory.GetFiles(folder, "*.json", SearchOption.AllDirectories).Single();
        var (page, host) = Open(player);
        using (File.Open(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) Click(host, page.PieceRows[Hat50.Id]);
        Assert.Contains("This change could not be saved on this computer.", Texts(page));
        Click(host, page.PieceRows[Hat50.Id]);
        Assert.DoesNotContain("This change could not be saved on this computer.", Texts(page));
    }

    [Fact]
    public void Nobody_signed_in_or_nothing_found_yet_is_a_friendly_line()
    {
        var (nobody, _) = Open(null);
        Assert.Contains(Texts(nobody), t => t.StartsWith("Sign in with your name first.", StringComparison.Ordinal));
        var (empty, host) = Open(SignIn());
        Assert.Contains(Texts(empty), t => t.StartsWith("You have not found any gear yet. Play a Roguelike run", StringComparison.Ordinal));
        Assert.Empty(empty.SlotRows);
        bool closed = false;
        empty.Closed += () => closed = true;
        Click(host, empty.BackButton);
        Assert.True(closed);
    }

    [Fact]
    public void A_long_list_scrolls_and_stays_where_it_is_after_a_click()
    {
        var (page, host) = Open(SignIn(FireHats.Where(g => g.Level <= 50).Take(40).Concat(Pack.Gear.Where(g => g.Slot == "ring" && RunGear.FitsSchool(g, "fire") && g.Level is >= 1 and <= 50).Take(40)).ToArray()));
        Assert.Equal(40, page.PieceRows.Count);
        var list = page.FoundList;
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, (int)HoverTip.OnScreen(list).X + 50, (int)HoverTip.OnScreen(list).Y + 50));
        list.OnMouseWheel(new MouseWheelEventArgs(new Point(0, 0), -100));
        host.Layout(1280, 720);
        double at = list.VerticalOffset;
        Assert.True(at > 500, $"{at}");
        string last = page.PieceRows.Keys.Last();
        Click(host, page.PieceRows[last]);
        Assert.Equal(last, Saved.GearSets.Single().BySlot["hat"]);
        Assert.InRange(page.FoundList.VerticalOffset, at, at + 25);
        Click(host, page.SlotRows["ring"]);                                     // rows scrolled out of sight lie over nothing that can be clicked
        Assert.Equal(40, page.PieceRows.Count);
        Assert.Equal(0, page.FoundList.VerticalOffset);
    }

    [Fact]
    public void From_the_decks_to_the_gearsets_and_back_and_the_router_knows_the_new_set()
    {
        new Settings { LastPlayer = "Tester" }.Save(folder);
        var store = new PlayerStore(Path.Combine(folder, "players"));
        store.Found(store.SignIn("Tester", out _)!, new[] { Hat50.Id, IceHat.Id }, out _);
        var router = new AppRouter(folder, title: false) { HostPort = 0 };
        try
        {
            router.Host.Layout(1280, 720);
            Click(router.Host, Seen.Or(router.Root, "Decks", () => Walk(router.Root).OfType<DeckButton>().First()));
            var decks = Assert.IsType<DeckPage>(router.Current);
            Click(router.Host, decks.SchoolPicks.Single(s => s.School == "ice").Pick);
            Click(router.Host, decks.GearSetsButton);
            var page = Assert.IsType<GearSetPage>(router.Current);
            Assert.Equal(AppRouter.Route.GearSets, router.CurrentRoute);
            Assert.Equal(("ice", WizardLevels.Default), (page.Editor.School, page.Editor.Level));
            Click(router.Host, page.PieceRows[IceHat.Id]);
            Assert.Equal(IceHat.Id, router.Player!.GearSets.Single().BySlot["hat"]);
            router.Host.Dispatch(new WindowEvent(WindowEventKind.KeyDown, Key: Key.Escape));      // Esc goes to the menu, also after a click made the boards new
            Assert.IsType<TitleScreen>(router.Current);
            router.Show(page);
            Click(router.Host, page.SchoolPicks.Single(s => s.School == "storm").Pick);
            Click(router.Host, page.SchoolPicks.Single(s => s.School == GearSets.Every).Pick);      // the decks have no such school: back to the last one
            Click(router.Host, page.BackButton);
            Assert.Equal("storm", Assert.IsType<DeckPage>(router.Current).School);
        }
        finally { router.SaveAndClose(); }
    }

    /// <summary>User, 2026-12-29. A career from before this counts too: nobody has to open it first.</summary>
    [Fact]
    public void The_gear_of_a_saved_career_is_there_without_playing_it()
    {
        new Settings { LastPlayer = "Tester" }.Save(folder);
        new PlayerStore(Path.Combine(folder, "players")).SignIn("Tester", out _);
        var careers = new CareerStore(Path.Combine(folder, "players"));
        var mine = Career.New(new Guid(1, 2, 3, new byte[8]), 7, "ice", Pack);
        Assert.True(careers.Save("Tester", 3, mine with { Wizard = RunGear.Take(mine.Wizard, IceHat.Id) }));
        var router = new AppRouter(folder, title: false) { HostPort = 0 };
        try
        {
            router.Host.Layout(1280, 720);
            Click(router.Host, Seen.Or(router.Root, "Decks", () => Walk(router.Root).OfType<DeckButton>().First()));
            Click(router.Host, Assert.IsType<DeckPage>(router.Current).GearSetsButton);
            Assert.Contains(IceHat.Id, Assert.IsType<GearSetPage>(router.Current).Editor.Player!.GearFound);
            Assert.Contains(IceHat.Id, router.Player!.GearFound);
        }
        finally { router.SaveAndClose(); }
    }
}
