using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Careers;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Tests;

/// <summary>0.8.4.4, task 6.3: the gearset page, used through its own boards. What it saves is read back from the disk through a store of its own. The Gl2D twin is <c>GearSetPageGlTests</c>.</summary>
public sealed class GearSetPageTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "wizardsduel-gearsetpage-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true); }

    private static readonly ContentPack Pack = GearSets.PackFor(SampleContent.StarterPack, RunPools.FromBytes(SampleContent.DefaultRoguePoolBytes)!.Value.RunPack);
    private static readonly Gear[] FireHats = Pack.Gear.Where(g => RunGear.IsReal(g) && g.Slot == "hat" && RunGear.FitsSchool(g, "fire")).ToArray();
    private static readonly Gear Hat50 = FireHats.First(g => g.Level == 50 && g.MaxHealth > 0), Hat40 = FireHats.First(g => g.Level == 40), Hat60 = FireHats.First(g => g.Level == 60);
    private static readonly Gear IceHat = Pack.Gear.First(g => g.Slot == "hat" && g.SchoolOnly && g.School == "ice" && g.Level == 40);
    private static readonly Gear Ring50 = Pack.Gear.First(g => g.Slot == "ring" && !g.SchoolOnly && g.Level == 50);

    private PlayerStore Store(string part = "") => new(Path.Combine(_folder, part));
    private Player Saved => Store().Find("Tester")!;

    private Player SignIn(params Gear[] found)
    {
        var store = Store();
        return store.Found(store.SignIn("Tester", out _)!, found.Select(g => g.Id), out _);
    }

    private GearSetPage Open(Player? player, string school = "fire", int level = 50)
    {
        var page = new GearSetPage(Store(), player, Pack, school, level);
        Sta.Layout(page, 1280, 720);
        return page;
    }

    private static FrameworkElement? Find(FrameworkElement page, string id)
    {
        Sta.Layout(page, 1280, 720);
        return Sta.Descendants(page).OfType<FrameworkElement>().SingleOrDefault(e => AutomationProperties.GetAutomationId(e) == id);
    }

    private static void Click(FrameworkElement page, string id)
    {
        var e = Find(page, id) ?? throw new InvalidOperationException($"{id} is not on the page");
        if (e is ButtonBase) e.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        else Sta.Tap(e, MouseButton.Left);
        Sta.Layout(page, 1280, 720);
    }

    private static string[] Texts(FrameworkElement page) => Sta.Words(page).ToArray();
    private static string[] Offered(FrameworkElement page) =>
        Sta.Descendants(page).OfType<FrameworkElement>().Select(AutomationProperties.GetAutomationId).Where(id => id.StartsWith("GearSetPiece_", StringComparison.Ordinal)).Select(id => id["GearSetPiece_".Length..]).ToArray();
    private static int[] Marked(GearSetPage page) => GearSets.Levels.Where(l => Find(page, $"GearSetMark_{l}") is { Visibility: Visibility.Visible }).ToArray();

    [Fact]
    public void A_click_puts_a_piece_on_another_takes_it_off_and_both_are_saved_at_once() => Sta.Run(() =>
    {
        var page = Open(SignIn(Hat50, Hat40, Ring50));
        Player? told = null;
        page.Changed += p => told = p;
        Assert.Contains(Texts(page), t => t.Contains("a level 50 duel wears no gear"));
        Assert.Empty(Marked(page));

        Click(page, $"GearSetPiece_{Hat50.Id}");
        Assert.Equal(Hat50.Id, GearSets.At(Saved.GearSets, "fire", 50).BySlot["hat"]);
        Assert.Equal(Hat50.Id, told!.GearSets.Single().BySlot["hat"]);
        Assert.Equal(new[] { 50 }, Marked(page));
        Assert.Contains("Duels of level 50 to 180 wear this set. A slot that is empty here stays empty.", Texts(page));
        Assert.Contains((WizardLevels.Exact("fire", 50).Health + Hat50.MaxHealth).ToString(), Texts(page));       // the numbers follow

        Click(page, $"GearSetPiece_{Hat40.Id}");                               // another hat takes its place
        Assert.Equal(Hat40.Id, Saved.GearSets.Single().BySlot["hat"]);
        Click(page, $"GearSetPiece_{Hat40.Id}");                               // the worn one comes off
        Assert.True(Saved.GearSets.Single().IsEmpty);
        Assert.Empty(Marked(page));
        Assert.Contains(WizardLevels.Exact("fire", 50).Health.ToString(), Texts(page));
    });

    [Fact]
    public void A_slot_is_opened_with_a_click_and_emptied_with_its_board() => Sta.Run(() =>
    {
        var page = Open(SignIn(Hat50, Ring50));
        Click(page, "GearSetSlot_ring");
        Assert.Equal(new[] { Ring50.Id }, Offered(page));
        Click(page, $"GearSetPiece_{Ring50.Id}");
        Assert.Null(Find(page, "GearSetOff_hat"));
        Click(page, "GearSetSlot_ring");                                      // a click on a slot only opens it
        Assert.False(Saved.GearSets.Single().IsEmpty);
        Click(page, "GearSetOff_ring");
        Assert.True(Saved.GearSets.Single().IsEmpty);
    });

    [Fact]
    public void Pieces_of_another_school_or_a_higher_level_are_not_offered_and_a_slot_without_any_says_where_gear_comes_from() => Sta.Run(() =>
    {
        var page = Open(SignIn(Hat60, Hat40, IceHat, Hat50));
        Assert.Equal(new[] { Hat50.Id, Hat40.Id }, Offered(page));             // the best level first
        Click(page, "GearSetLevel_60");
        Assert.Equal(new[] { Hat60.Id, Hat50.Id, Hat40.Id }, Offered(page));
        Click(page, "GearSetsIce");
        Assert.Contains(IceHat.Id, Offered(page));
        Click(page, "GearSetSlot_boots");
        Assert.Empty(Offered(page));
        Assert.Contains("You have found no boots that a level 60 Ice wizard can wear. Gear comes from Roguelike runs: chests, dungeons and the bazaar.", Texts(page));
    });

    [Fact]
    public void An_empty_level_says_which_lower_set_is_worn_and_can_copy_it() => Sta.Run(() =>
    {
        var page = Open(SignIn(Hat50));
        Click(page, $"GearSetPiece_{Hat50.Id}");
        Click(page, "GearSetLevel_100");
        Assert.Contains("This set is empty: a level 100 duel wears your level 50 set.", Texts(page));
        Assert.Contains("Level 100 Fire wizard in your level 50 set", Texts(page));
        Click(page, "GearSetCopy");
        Assert.Equal(Hat50.Id, GearSets.At(Saved.GearSets, "fire", 100).BySlot["hat"]);
        Assert.Equal(new[] { 50, 100 }, Marked(page));
        Assert.Null(Find(page, "GearSetCopy"));
        Click(page, "GearSetLevel_50");
        Assert.Contains("Duels of level 50 to 90 wear this set. A slot that is empty here stays empty.", Texts(page));
        Click(page, "GearSetLevel_30");
        Assert.Contains("This set is empty and you have no lower one: a level 30 duel wears no gear.", Texts(page));
    });

    [Fact]
    public void The_set_for_every_school_fills_the_empty_slots_of_a_school_and_its_own_piece_goes_over_it() => Sta.Run(() =>
    {
        var any = FireHats.First(g => !g.SchoolOnly && g.Level == 50);
        var own = FireHats.First(g => g.SchoolOnly && g.Level is >= 1 and <= 50);
        var page = Open(SignIn(any, own, Ring50));
        Click(page, "GearSetsEvery");
        Assert.Equal(new[] { any.Id }, Offered(page));                          // only what every school can wear
        Click(page, $"GearSetPiece_{any.Id}");
        Click(page, "GearSetSlot_ring");
        Click(page, $"GearSetPiece_{Ring50.Id}");
        Assert.Equal(2, GearSets.At(Saved.GearSets, GearSets.Every, 50).BySlot.Count);
        Assert.Equal(new[] { 50 }, Marked(page));

        Click(page, "GearSetsStorm");
        Assert.Contains("This set is empty: a level 50 duel wears your Every school set.", Texts(page));
        Assert.Contains("Hat, from Every school", Texts(page));
        Assert.Contains(any.Name, Texts(page));
        Assert.Null(Find(page, "GearSetOff_hat"));                              // it is taken off where it was put on
        Assert.Empty(Marked(page));

        Click(page, "GearSetsFire");
        Click(page, "GearSetSlot_hat");
        Click(page, $"GearSetPiece_{own.Id}");
        Assert.DoesNotContain("Hat, from Every school", Texts(page));
        Assert.Contains("Ring, from Every school", Texts(page));
        Assert.NotNull(Find(page, "GearSetOff_hat"));
        Assert.Equal(any.Id, GearSets.At(Saved.GearSets, GearSets.Every, 50).BySlot["hat"]);       // CONTROL: the other set is as it was
    });

    [Fact]
    public void A_found_piece_is_compared_with_the_worn_one_also_right_after_another_was_put_on() => Sta.Run(() =>
    {
        RunParts.ShiftDown = () => false;
        try
        {
            var page = Open(SignIn(Hat50, Hat40));
            bool Compares(Gear piece) => Sta.Descendants((DependencyObject)Assert.IsType<ToolTip>(Find(page, $"GearSetPiece_{piece.Id}")!.ToolTip).Content).OfType<TextBlock>().Any(t => t.Text == GearText.HoldShift);
            Assert.False(Compares(Hat40));                                      // nothing is worn yet
            Click(page, $"GearSetPiece_{Hat50.Id}");
            Assert.Equal((true, false), (Compares(Hat40), Compares(Hat50)));    // the worn piece itself has nothing beside it
            Click(page, $"GearSetPiece_{Hat40.Id}");
            Assert.Equal((false, true), (Compares(Hat40), Compares(Hat50)));
            RunParts.ShiftDown = () => true;
            Click(page, $"GearSetPiece_{Hat50.Id}");
            var lines = Sta.Words((DependencyObject)((ToolTip)Find(page, $"GearSetPiece_{Hat40.Id}")!.ToolTip).Content).ToArray();
            Assert.Contains(Hat50.Name, lines);
            Assert.Contains(GearText.YouWear, lines);
        }
        finally { RunParts.ShiftDown = null; }
    });

    [Fact]
    public void A_save_that_fails_says_so() => Sta.Run(() =>
    {
        var player = SignIn(Hat50);
        string file = Directory.GetFiles(_folder, "*.json", SearchOption.AllDirectories).Single();
        var page = Open(player);
        using (File.Open(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) Click(page, $"GearSetPiece_{Hat50.Id}");
        Assert.Contains("This change could not be saved on this computer.", Texts(page));
        Click(page, $"GearSetPiece_{Hat50.Id}");
        Assert.DoesNotContain("This change could not be saved on this computer.", Texts(page));
    });

    [Fact]
    public void A_worn_piece_the_game_does_not_have_now_is_told_and_can_be_taken_off() => Sta.Run(() =>
    {
        var store = Store();
        var player = store.Found(store.SignIn("Tester", out _)!, new[] { "gone.piece", Hat50.Id }, out _);
        player = store.SaveGearSet(player, new GearSet("fire", 50, new Dictionary<string, string> { ["robe"] = "gone.piece" }), out _);
        var page = Open(player);
        Assert.Contains("a piece the game does not have now", Texts(page));
        Click(page, "GearSetOff_robe");
        Assert.True(Saved.GearSets.Single().IsEmpty);
    });

    [Fact]
    public void Nobody_signed_in_or_nothing_found_yet_is_a_friendly_line() => Sta.Run(() =>
    {
        var nobody = Open(null);
        Assert.Contains(Texts(nobody), t => t.StartsWith("Sign in with your name first.", StringComparison.Ordinal));
        var empty = Open(SignIn());
        Assert.Contains(Texts(empty), t => t.StartsWith("You have not found any gear yet. Play a Roguelike run", StringComparison.Ordinal));
        Assert.Null(Find(empty, "GearSetSlot_hat"));
        bool closed = false;
        empty.Closed += () => closed = true;
        Click(empty, "Back");
        Assert.True(closed);
    });

    [Fact]
    public void A_long_list_scrolls_and_stays_where_it_is_after_a_click() => Sta.Run(() =>
    {
        var page = Open(SignIn(FireHats.Where(g => g.Level <= 50).Take(40).Concat(Pack.Gear.Where(g => g.Slot == "ring" && RunGear.FitsSchool(g, "fire") && g.Level is >= 1 and <= 50).Take(40)).ToArray()));
        Assert.Equal(40, Offered(page).Length);
        if (ArcanaDuel.Art.NewLook.On) return;                                                   // a page of the new look keeps its place by another way: NewLookListPlaceTests
        var list = Sta.Descendants(page).OfType<ScrollViewer>().Single(s => AutomationProperties.GetAutomationId(s) == "GearSetFound");
        Assert.True(list.ScrollableHeight > 500, $"{list.ScrollableHeight}");
        list.ScrollToEnd();
        Sta.Layout(page, 1280, 720);
        double at = list.VerticalOffset;
        Click(page, $"GearSetPiece_{Offered(page)[^1]}");
        Assert.InRange(list.VerticalOffset, at, at + 25);                      // (the row of a worn piece can be a line higher)
        Click(page, "GearSetSlot_ring");
        Assert.Equal(40, Offered(page).Length);
        Assert.Equal(0, list.VerticalOffset);                                  // another slot starts at the top
    });

    [Fact]
    public void From_the_decks_to_the_gearsets_and_back_and_the_window_knows_the_new_set() => Sta.Run(() =>
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        string home = Path.Combine(_folder, "home");
        new Settings { LastPlayer = "Tester" }.Save(home);
        var store = new PlayerStore(Path.Combine(home, "players"));
        store.Found(store.SignIn("Tester", out _)!, new[] { Hat50.Id, IceHat.Id }, out _);
        var window = new MainWindow(home, title: false) { HostPort = 0 };
        try
        {
            Click((FrameworkElement)window.Content, "Decks");
            var decks = Assert.IsType<DeckPage>(window.Content);
            Click(decks, "DecksIce");
            Click(decks, "GearSets");
            var page = Assert.IsType<GearSetPage>(window.Content);
            Assert.Equal(("ice", WizardLevels.Default), (page.Editor.School, page.Editor.Level));   // the school open on the deck page
            Click(page, $"GearSetPiece_{IceHat.Id}");
            Assert.Equal(IceHat.Id, window.Player!.GearSets.Single().BySlot["hat"]);
            Click(page, "GearSetsStorm");
            Click(page, "GearSetsEvery");                                       // the decks have no such school: back to the last one
            Click(page, "Back");
            Assert.Equal("storm", Assert.IsType<DeckPage>(window.Content).Picked.School);
        }
        finally { window.SaveAndClose(); }
    });

    /// <summary>User, 2026-12-29. A career from before this counts too: nobody has to open it first.</summary>
    [Fact]
    public void The_gear_of_a_saved_career_is_there_without_playing_it() => Sta.Run(() =>
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        string home = Path.Combine(_folder, "home");
        new Settings { LastPlayer = "Tester" }.Save(home);
        new PlayerStore(Path.Combine(home, "players")).SignIn("Tester", out _);
        var careers = new CareerStore(Path.Combine(home, "players"));
        var mine = Career.New(new Guid(1, 2, 3, new byte[8]), 7, "ice", Pack);
        Assert.True(careers.Save("Tester", 3, mine with { Wizard = RunGear.Take(mine.Wizard, IceHat.Id) }));
        var window = new MainWindow(home, title: false) { HostPort = 0 };
        try
        {
            Click((FrameworkElement)window.Content, "Decks");
            Click(Assert.IsType<DeckPage>(window.Content), "GearSets");
            Assert.Contains(IceHat.Id, Assert.IsType<GearSetPage>(window.Content).Editor.Player!.GearFound);
            Assert.Contains(IceHat.Id, window.Player!.GearFound);
        }
        finally { window.SaveAndClose(); }
    });
}
