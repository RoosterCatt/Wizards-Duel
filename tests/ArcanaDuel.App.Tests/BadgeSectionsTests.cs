using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Tests;

/// <summary>Update 0.8.4.2, C8 W3: the badges page has a Roguelike section and a Gear sets section (earned tiles with a Wear board, locked ones without), the badge and the
/// Delver's edge trim of a run show on a name plate with no change to the plate, and the damage and healing headings say "biggest hit" and "biggest heal". The page is laid out, never shown in a
/// window. Each test has its CONTROL: the same page for a player who has none of it.</summary>
public sealed class BadgeSectionsTests
{
    private static Player Fresh() => new("RoosterCat", DateTime.UtcNow, Array.Empty<DuelRecord>());

    private static BadgesPage Page(Player player, Func<Player, string?, IReadOnlyDictionary<string, string>?, Player>? dress = null)
    {
        var page = new BadgesPage(player, dress ?? ((p, b, l) => p with { Badge = b, Looks = l }));
        page.Measure(new Size(1600, 900));            // the scroller's content joins the tree once laid out
        page.Arrange(new Rect(0, 0, 1600, 900));
        page.UpdateLayout();
        return page;
    }

    private static string[] Texts(DependencyObject page) => Sta.Words(page).ToArray();

    private static string[] Ids(DependencyObject page) =>
        Sta.Descendants(page).OfType<FrameworkElement>().Select(AutomationProperties.GetAutomationId).Where(i => i.Length > 0).ToArray();

    private static string Colour(DependencyObject page, string text) =>
        ((SolidColorBrush)Sta.Descendants(page).OfType<TextBlock>().First(t => t.Text == text).Foreground).Color.ToString();

    private static void Tap(DependencyObject page, string id)
    {
        Sta.Tap(Sta.Part(page, id)!);
        Sta.Layout((FrameworkElement)page, 1280, 720);          // it may have been drawn again
    }

    /// <summary>[new look] A tab for each game mode (user, 2026-12-29).</summary>
    private static void Open(DependencyObject page, string tab) { if (ArcanaDuel.Art.NewLook.On) Tap(page, "Badges" + tab); }

    /// <summary>How many badges the player has, as the page tells it.</summary>
    private static void SaysHave(int n, string[] texts)
    {
        if (ArcanaDuel.Art.NewLook.On) Assert.Contains($"{n} of {Badges.All.Count} badges", texts);
        else Assert.Contains($"You have {n} of {Badges.All.Count}. The one you wear shows under your name in every duel, for everybody.", texts);
        Assert.Contains(texts, t => t.EndsWith("The one you wear shows under your name in every duel, for everybody.", StringComparison.Ordinal));
    }

    private static IEnumerable<Badge> Rogue => Badges.All.Where(b => b.Id.StartsWith("rogue.", StringComparison.Ordinal));
    private static IEnumerable<Badge> Gear => Badges.All.Where(b => b.Id.StartsWith("gear.", StringComparison.Ordinal));

    [Fact]
    public void The_page_has_a_Roguelike_and_a_Gear_sets_section_with_earned_tiles_and_locked_tiles() => Sta.Run(() =>
    {
        Assert.Equal(6, Rogue.Count());           // the five arcs and the whole run
        Assert.Equal(28, Gear.Count());           // seven schools, four levels
        var page = Page(Fresh() with { RogueFloorsCleared = 2, GearSetsWorn = new[] { "fire.50" } });
        Open(page, "Roguelike");
        var texts = Texts(page);
        var ids = Ids(page);

        Assert.Contains("Roguelike", texts);
        Assert.Contains("Gear sets", texts);
        if (!ArcanaDuel.Art.NewLook.On) Assert.True(Array.IndexOf(texts, "Roguelike") > Array.IndexOf(texts, "Feats"), "after the feats");
        Assert.True(Array.IndexOf(texts, "Gear sets") > Array.IndexOf(texts, "Roguelike"), "the gear sets after the roguelike");
        foreach (var badge in Rogue.Concat(Gear)) Assert.Contains(badge.Name, texts);          // every tile is there, earned or not

        // Earned: two arcs and the fire set at level 50 (a Wear board and the gold name); the rest are locked tiles (grey name, no board).
        Assert.Equal(new[] { "Wear.gear.fire.50", "Wear.rogue.arc.1", "Wear.rogue.arc.2" }, ids.Where(i => i.StartsWith("Wear.rogue.", StringComparison.Ordinal) || i.StartsWith("Wear.gear.", StringComparison.Ordinal)).Order());
        SaysHave(3, texts);
        if (ArcanaDuel.Art.NewLook.On) return;                 // the colours of the old names
        Assert.Equal("#FFFFE7A6", Colour(page, Badges.Find("rogue.arc.2")!.Name));
        Assert.Equal("#FFFFE7A6", Colour(page, Badges.Find("gear.fire.50")!.Name));
        Assert.Equal("#FF8FA6A0", Colour(page, Badges.Find("rogue.arc.3")!.Name));
        Assert.Equal("#FF8FA6A0", Colour(page, Badges.Find("rogue.run")!.Name));
        Assert.Equal("#FF8FA6A0", Colour(page, Badges.Find("gear.ice.50")!.Name));           // another school's set
        Assert.Equal("#FF8FA6A0", Colour(page, Badges.Find("gear.fire.100")!.Name));         // a level that has no gear yet
    });

    [Fact]
    public void CONTROL_a_player_with_no_floors_and_no_set_sees_every_one_locked() => Sta.Run(() =>
    {
        var page = Page(Fresh());
        Open(page, "Roguelike");
        var texts = Texts(page);
        Assert.Contains("Roguelike", texts);                                  // the sections are there for everybody
        Assert.Contains("Gear sets", texts);
        foreach (var badge in Rogue.Concat(Gear))
        {
            Assert.Contains(badge.Name, texts);
            if (!ArcanaDuel.Art.NewLook.On) Assert.Equal("#FF8FA6A0", Colour(page, badge.Name));
        }
        Assert.DoesNotContain(Ids(page), i => i.StartsWith("Wear.rogue.", StringComparison.Ordinal) || i.StartsWith("Wear.gear.", StringComparison.Ordinal));
        SaysHave(0, texts);
    });

    [Fact]
    public void A_roguelike_badge_and_a_gear_set_badge_can_be_worn_from_the_page_and_taken_off() => Sta.Run(() =>
    {
        var calls = new List<string?>();
        var page = Page(Fresh() with { RogueFloorsCleared = 5, GearSetsWorn = new[] { "fire.50" } }, (p, b, l) => { calls.Add(b); return p with { Badge = b, Looks = l }; });
        Open(page, "Roguelike");
        Tap(page, "Wear.rogue.arc.1");
        Assert.Equal("rogue.arc.1", page.Player.Badge);
        Assert.Equal("Cellar Crawler", Badges.Worn(page.Player)!.Name);
        Assert.Contains(Texts(page), t => t.StartsWith("You wear: Cellar Crawler", StringComparison.Ordinal));
        Tap(page, "Wear.gear.fire.50");                                       // another badge takes its place
        Assert.Equal("gear.fire.50", page.Player.Badge);
        Tap(page, "Wear.gear.fire.50");                                       // the same board again takes it off
        Assert.Null(page.Player.Badge);
        Assert.Equal(new string?[] { "rogue.arc.1", "gear.fire.50", null }, calls);
        // CONTROL: a badge the player does not have has no board to tap, and a worn badge that is no longer earned is not worn.
        Assert.DoesNotContain("Wear.gear.ice.50", Ids(page));
        Assert.Null(Badges.Worn(Fresh() with { Badge = "gear.fire.50" }));
    });

    [Fact]
    public void The_whole_run_unlocks_the_Delvers_edge_for_every_school_and_four_floors_do_not() => Sta.Run(() =>
    {
        var calls = new List<IReadOnlyDictionary<string, string>?>();
        var page = Page(Fresh() with { RogueFloorsCleared = 5 }, (p, b, l) => { calls.Add(l); return p with { Badge = b, Looks = l }; });
        Open(page, "Roguelike");
        if (ArcanaDuel.Art.NewLook.On)
        {
            Assert.EndsWith("Unlocks the delver's edge for every school.", Assert.IsType<string>(Sta.Part(page, "Badge.rogue.run")!.ToolTip), StringComparison.Ordinal);
            Assert.Contains("+ Delver's edge", Texts(page));
        }
        else Assert.Contains("Unlocks the delver's edge for every school.", Texts(page));
        if (ArcanaDuel.Art.NewLook.On) { Tap(page, "BadgesEdges"); page.UpdateLayout(); }          // the edges have a page of their own
        foreach (var school in Palette.SchoolOrder) Assert.Contains($"Trim.{school}.look.run", Ids(page));
        Tap(page, "Trim.fire.look.run");
        Assert.Equal("look.run", page.Player.Looks!["fire"]);
        Assert.Equal("Delver's edge", Badges.WornLook(page.Player, "fire")!.Name);
        Assert.Null(Badges.WornLook(page.Player, "ice"));                     // only the school it was picked for

        // CONTROL: four floors cleared is four arcs and no run badge, so no trim.
        var four = Page(Fresh() with { RogueFloorsCleared = 4 });
        Open(four, "Roguelike");
        Assert.Contains("Wear.rogue.arc.4", Ids(four));
        Assert.DoesNotContain("Wear.rogue.run", Ids(four));
        if (ArcanaDuel.Art.NewLook.On) { Tap(four, "BadgesEdges"); four.UpdateLayout(); Assert.Contains("Trim.fire.plain", Ids(four)); }
        Assert.DoesNotContain(Ids(four), i => i.StartsWith("Trim.", StringComparison.Ordinal) && i.EndsWith(".look.run", StringComparison.Ordinal));
    });

    /// <summary>Every badge stands under exactly one tab, and a tab without badges says so.</summary>
    [Fact]
    public void The_new_look_has_a_tab_for_every_game_mode_and_each_badge_under_one_of_them() => Sta.Run(() =>
    {
        if (!ArcanaDuel.Art.NewLook.On) return;
        Assert.Equal(new[] { "Duels", "Tournaments", "Boss fights", "Roguelike", "Career", "Edges" }, ArcanaDuel.App.Logic.Pages.BookPages.BadgeTabs.Select(t => t.Text));
        var page = Page(Fresh());
        var seen = new List<string>();
        foreach (string tab in new[] { "Duels", "Tournaments", "Bosses", "Roguelike", "Career" })
        {
            Open(page, tab);
            var here = Ids(page).Where(i => i.StartsWith("Badge.", StringComparison.Ordinal)).Select(i => i["Badge.".Length..]).ToArray();
            seen.AddRange(here);
            Assert.Equal(here.Length == 0, Texts(page).Any(t => t.StartsWith("No badges for ", StringComparison.Ordinal)));
            foreach (string id in here) Assert.Contains(Badges.Find(id)!.Name, Texts(page));
        }
        Assert.Equal(Badges.All.Select(b => b.Id).Order(), seen.Order());
    });

    // ---- the name plate (2b.2): no change to it, a roguelike badge and the Delver's edge show ----

    private static WizardView Wizard(string? badge, string? look) =>
        new(new Seat(0, 0), "Aric Emberkin", "fire", 50, 1493, 1493, 0, 0, Array.Empty<CombatantEffect>(), false, true) { Badge = badge, Look = look };

    private static (int Trim, int Shine) Drawn(WizardChrome chrome)
    {
        var plate = new NamePlate { Width = 300 };
        plate.Set(chrome, chrome.Name, "", false, false, false, 1);
        Sta.Layout(plate, 300, 90);
        var bitmap = new RenderTargetBitmap(300, 90, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(plate);
        var pixels = new byte[300 * 90 * 4];
        bitmap.CopyPixels(pixels, 300 * 4, 0);
        int trim = 0, shine = 0;
        for (int i = 0; i < pixels.Length; i += 4)           // Pbgra32: blue, green, red, alpha
        {
            if (Math.Abs(pixels[i + 2] - 0x8f) < 10 && Math.Abs(pixels[i + 1] - 0xd6) < 10 && Math.Abs(pixels[i] - 0xc2) < 10) trim++;
            if (Math.Abs(pixels[i + 2] - 0xf2) < 10 && Math.Abs(pixels[i + 1] - 0xe2) < 10 && Math.Abs(pixels[i] - 0x9b) < 10) shine++;
        }
        return (trim, shine);
    }

    [Fact]
    public void A_worn_roguelike_badge_and_the_Delvers_edge_reach_the_plate_without_a_change_to_it() => Sta.Run(() =>
    {
        var player = Fresh() with { RogueFloorsCleared = 5, Badge = "rogue.run", Looks = new Dictionary<string, string> { ["fire"] = "look.run" } };
        // What the window gives a duel for this player (MainWindow: the worn badge's name, the trim by school) ...
        var worn = Badges.Worn(player)!;
        Assert.Equal("Run Conqueror", worn.Name);
        string look = Badges.WornLook(player, "fire")!.Id;
        var chrome = DisplayModels.Chrome(Wizard(worn.Name, look), 1);
        Assert.Equal("Run Conqueror", chrome.Badge);
        Assert.Equal("Delver's edge", chrome.Trim!.Name);
        // ... the plate draws that trim (its two colours are on the edge) ...
        var (trim, shine) = Drawn(chrome);
        Assert.True(trim > 150 && shine > 150, $"edge pixels {trim} + {shine}");
        // ... and a gear-set badge is as good a badge to wear.
        var gear = Fresh() with { GearSetsWorn = new[] { "fire.50" }, Badge = "gear.fire.50" };
        Assert.Equal(Badges.Find("gear.fire.50")!.Name, DisplayModels.Chrome(Wizard(Badges.Worn(gear)!.Name, null), 1).Badge);

        // CONTROL: the same wizard with no trim has neither colour on the plate; a trim of another school's does not show on this one.
        var (plainTrim, plainShine) = Drawn(DisplayModels.Chrome(Wizard(worn.Name, null), 1));
        Assert.True(plainTrim < 20 && plainShine < 20, $"plain plate: {plainTrim} + {plainShine}");
        Assert.Null(DisplayModels.Chrome(Wizard(worn.Name, "look.ice"), 1).Trim);
    });

    /// <summary>Pictures for a person to look at, written only when WD_C8W3_DIR names a folder: the badges page of a player with two arcs and the storm set earned, scrolled to the
    /// Roguelike section and on down to the end, at the three sizes.</summary>
    [Fact]
    public void The_new_sections_for_a_look()
    {
        if (Environment.GetEnvironmentVariable("WD_C8W3_DIR") is not { Length: > 0 } folder) return;
        Sta.Run(() =>
        {
            Directory.CreateDirectory(folder);
            foreach (var (w, h) in new[] { (1280, 720), (1920, 1080), (2560, 1040) })
            {
                var page = new BadgesPage(Fresh() with { RogueFloorsCleared = 2, GearSetsWorn = new[] { "storm.50" }, Badge = "rogue.arc.2" }, (p, b, l) => p);
                Sta.Layout(page, w, h);
                var scroll = Sta.Descendants(page).OfType<ScrollViewer>().Single();
                var heading = Sta.Descendants(page).OfType<TextBlock>().First(t => t.Text == "Roguelike");
                double top = heading.TranslatePoint(new Point(0, 0), (UIElement)scroll.Content).Y - 10;
                for (int n = 0; ; n++)
                {
                    scroll.ScrollToVerticalOffset(top + n * h * 0.85);
                    Sta.Layout(page, w, h);
                    Shots.Save(page, w, h, Path.Combine(folder, $"wpf-badges-new_{w}x{h}_{n}.png"));
                    if (scroll.VerticalOffset >= scroll.ScrollableHeight - 1) break;
                }
            }
        });
    }
}
