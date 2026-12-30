using ArcanaDuel.App.Logic;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>Update 0.8.4.2, C8 W3: the Gl2D twin of the WPF <c>BadgeSectionsTests</c>. The badges page has a Roguelike section and a Gear sets section (earned tiles with a Wear
/// board, locked ones without), a roguelike badge and the Delver's edge trim show on a name plate with no change to the plate. Each test has its CONTROL: the same page for a
/// player who has none of it. Laid out and drawn off screen only; Gl2D tests run serial.</summary>
public sealed class BadgeSectionsGlTests
{
    private static readonly UiFonts Fonts = UiFonts.Lato();
    private static readonly Color Gold = Color.Parse("#ffe7a6"), Grey = Color.Parse("#8fa6a0");

    private static Player Fresh() => new("RoosterCat", DateTime.UtcNow, Array.Empty<DuelRecord>());

    private static Player Dressed(Player p, string? badge, IReadOnlyDictionary<string, string>? looks) => p with { Badge = badge, Looks = looks };

    private static UiHost Host(Element page)
    {
        var host = new UiHost(Fonts) { Root = page };
        Show(host);
        return host;
    }

    private static void Show(UiHost host) => Draw2DSurface.RenderRgba(1280, 720, c => { host.Layout(1280, 720); host.Render(c); });

    private static IEnumerable<Element> Walk(Element e)
    {
        yield return e;
        foreach (var c in e.VisualChildren)
            foreach (var d in Walk(c)) yield return d;
    }

    /// <summary>[new look] A tab for each game mode (user, 2026-12-29).</summary>
    private static void Open(UiHost host, BadgesPage page, string tab)
    {
        if (!Seen.New) return;
        Click(host, page.Boards["Badges" + tab]);
        Show(host);
    }

    private static List<string> Texts(Element page) => Seen.Words(page).ToList();

    private static string? Ink(Element page, string name) => Seen.Ink(page, name);
    private static void Locked(Element page, string name, bool locked)
    {
        if (Seen.New) Assert.Equal(locked ? "#6a5a6a" : ArcanaDuel.App.Logic.Pages.Paper.Ink, Ink(page, name));
        else Assert.Equal(locked ? Grey : Gold, NameColour(page, name));
    }
    /// <summary>How many badges the player has, as the page tells it.</summary>
    private static void SaysHave(int n, List<string> texts)
    {
        Assert.Contains(Seen.New ? $"{n} of {Badges.All.Count} badges" : $"You have {n} of {Badges.All.Count}. The one you wear shows under your name in every duel, for everybody.", texts);
        Assert.Contains(texts, t => t.EndsWith("The one you wear shows under your name in every duel, for everybody.", StringComparison.Ordinal));
    }

    private static Color NameColour(Element page, string name) => ((SolidColorBrush)Walk(page).OfType<TextBlock>().First(t => t.Text == name).Foreground).Color;

    private static void Click(UiHost host, Element e)
    {
        if (Seen.New) { Show(host); Seen.Reach(e); Show(host); }              // the badges stand in a list that scrolls
        var p = Seen.Middle(e);
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, (int)p.X, (int)p.Y));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseDown, (int)p.X, (int)p.Y, Button: MouseButton.Left));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseUp, (int)p.X, (int)p.Y, Button: MouseButton.Left));
    }

    private static IEnumerable<Badge> Rogue => Badges.All.Where(b => b.Id.StartsWith("rogue.", StringComparison.Ordinal));
    private static IEnumerable<Badge> Gear => Badges.All.Where(b => b.Id.StartsWith("gear.", StringComparison.Ordinal));
    private static string[] MyBoards(BadgesPage page) =>
        page.Picks.Keys.Where(k => k.StartsWith("Wear.rogue.", StringComparison.Ordinal) || k.StartsWith("Wear.gear.", StringComparison.Ordinal)).Order().ToArray();

    [Fact]
    public void The_page_has_a_Roguelike_and_a_Gear_sets_section_with_earned_tiles_and_locked_tiles()
    {
        Assert.Equal(6, Rogue.Count());           // the five arcs and the whole run
        Assert.Equal(28, Gear.Count());           // seven schools, four levels
        var page = new BadgesPage(Fresh() with { RogueFloorsCleared = 2, GearSetsWorn = new[] { "fire.50" } }, Dressed);
        Open(Host(page), page, "Roguelike");
        var texts = Texts(page);

        Assert.Contains("Roguelike", texts);
        Assert.Contains("Gear sets", texts);
        if (!Seen.New) Assert.True(texts.IndexOf("Roguelike") > texts.IndexOf("Feats"), "after the feats");
        Assert.True(texts.IndexOf("Gear sets") > texts.IndexOf("Roguelike"), "the gear sets after the roguelike");
        foreach (var badge in Rogue.Concat(Gear)) Assert.Contains(badge.Name, texts);          // every tile is there, earned or not

        Assert.Equal(new[] { "Wear.gear.fire.50", "Wear.rogue.arc.1", "Wear.rogue.arc.2" }, MyBoards(page));
        Locked(page, Badges.Find("rogue.arc.2")!.Name, false);
        Locked(page, Badges.Find("gear.fire.50")!.Name, false);
        Locked(page, Badges.Find("rogue.arc.3")!.Name, true);
        Locked(page, Badges.Find("rogue.run")!.Name, true);
        Locked(page, Badges.Find("gear.ice.50")!.Name, true);           // another school's set
        Locked(page, Badges.Find("gear.fire.100")!.Name, true);         // a level that has no gear yet
        SaysHave(3, texts);
    }

    [Fact]
    public void CONTROL_a_player_with_no_floors_and_no_set_sees_every_one_locked()
    {
        var page = new BadgesPage(Fresh(), Dressed);
        Open(Host(page), page, "Roguelike");
        var texts = Texts(page);
        Assert.Contains("Roguelike", texts);                                  // the sections are there for everybody
        Assert.Contains("Gear sets", texts);
        foreach (var badge in Rogue.Concat(Gear))
        {
            Assert.Contains(badge.Name, texts);
            Locked(page, badge.Name, true);
        }
        Assert.Empty(MyBoards(page));
        SaysHave(0, texts);
    }

    [Fact]
    public void A_roguelike_badge_and_a_gear_set_badge_can_be_worn_from_the_page_and_taken_off()
    {
        var calls = new List<string?>();
        var page = new BadgesPage(Fresh() with { RogueFloorsCleared = 5, GearSetsWorn = new[] { "fire.50" } }, (p, b, l) => { calls.Add(b); return Dressed(p, b, l); });
        var host = Host(page);
        Open(host, page, "Roguelike");
        Click(host, page.Picks["Wear.rogue.arc.1"]);
        Show(host);
        Assert.Equal("rogue.arc.1", page.Player.Badge);
        Assert.Equal("You wear: Cellar Crawler", page.Wearing);
        Assert.Equal(Seen.New ? "Worn" : "Wearing", Seen.Said(page.Picks["Wear.rogue.arc.1"]));
        Click(host, page.Picks["Wear.gear.fire.50"]);                         // another badge takes its place
        Show(host);
        Assert.Equal("gear.fire.50", page.Player.Badge);
        Click(host, page.Picks["Wear.gear.fire.50"]);                         // the same board again takes it off
        Show(host);
        Assert.Null(page.Player.Badge);
        Assert.Equal(new string?[] { "rogue.arc.1", "gear.fire.50", null }, calls);
        // CONTROL: a badge the player does not have has no board, and a worn badge that is no longer earned is not worn.
        Assert.DoesNotContain("Wear.gear.ice.50", page.Picks.Keys);
        Assert.Null(Badges.Worn(Fresh() with { Badge = "gear.fire.50" }));
    }

    [Fact]
    public void The_whole_run_unlocks_the_Delvers_edge_for_every_school_and_four_floors_do_not()
    {
        var page = new BadgesPage(Fresh() with { RogueFloorsCleared = 5 }, Dressed);
        var host = Host(page);
        void Edges(BadgesPage of, UiHost on) { if (Seen.New) { Click(on, of.Boards["BadgesEdges"]); Show(on); } }        // they have a leaf of their own
        Edges(page, host);
        foreach (var school in Palette.SchoolOrder) Assert.Contains($"Trim.{school}.look.run", page.Picks.Keys);
        Click(host, page.Picks["Trim.fire.look.run"]);
        Show(host);
        Assert.Equal("look.run", page.Player.Looks!["fire"]);
        Assert.Equal("Delver's edge", Badges.WornLook(page.Player, "fire")!.Name);
        Assert.Null(Badges.WornLook(page.Player, "ice"));                     // only the school it was picked for

        // CONTROL: four floors cleared is four arcs and no run badge, so no trim.
        var four = new BadgesPage(Fresh() with { RogueFloorsCleared = 4 }, Dressed);
        var fourHost = Host(four);
        Open(fourHost, four, "Roguelike");
        Assert.Contains("Wear.rogue.arc.4", four.Picks.Keys);
        Assert.DoesNotContain("Wear.rogue.run", four.Picks.Keys);
        Edges(four, fourHost);
        Assert.Contains("Trim.fire.plain", four.Picks.Keys);
        Assert.DoesNotContain(four.Picks.Keys, k => k.EndsWith(".look.run", StringComparison.Ordinal));
    }

    // ---- the name plate (2b.2): no change to it, a roguelike badge and the Delver's edge show ----

    private static WizardView Wizard(string? badge, string? look) =>
        ChromeSheet.Wizard(0, 0, "Aric Emberkin", "fire", 1493, 1493, 0, 0, true) with { Badge = badge, Look = look };

    private static (int Trim, int Shine) Drawn(WizardView w)
    {
        var img = ChromeSheet.Render(ChromeSheet.Plate(w), 300, 90);
        int trim = 0, shine = 0;
        for (int i = 0; i < img.Length; i += 4)             // straight RGBA
        {
            if (Math.Abs(img[i] - 0x8f) < 10 && Math.Abs(img[i + 1] - 0xd6) < 10 && Math.Abs(img[i + 2] - 0xc2) < 10) trim++;
            if (Math.Abs(img[i] - 0xf2) < 10 && Math.Abs(img[i + 1] - 0xe2) < 10 && Math.Abs(img[i + 2] - 0x9b) < 10) shine++;
        }
        return (trim, shine);
    }

    [Fact]
    public void A_worn_roguelike_badge_and_the_Delvers_edge_reach_the_plate_without_a_change_to_it()
    {
        var player = Fresh() with { RogueFloorsCleared = 5, Badge = "rogue.run", Looks = new Dictionary<string, string> { ["fire"] = "look.run" } };
        var worn = Badges.Worn(player)!;
        Assert.Equal("Run Conqueror", worn.Name);
        string look = Badges.WornLook(player, "fire")!.Id;
        var chrome = DisplayModels.Chrome(Wizard(worn.Name, look), 1);
        Assert.Equal("Run Conqueror", chrome.Badge);
        Assert.Equal("Delver's edge", chrome.Trim!.Name);
        var (trim, shine) = Drawn(Wizard(worn.Name, look));
        Assert.True(trim > 300, $"edge pixels {trim} (the shine ring is a pixel wide under the edge, {shine})");
        var gear = Fresh() with { GearSetsWorn = new[] { "fire.50" }, Badge = "gear.fire.50" };
        Assert.Equal(Badges.Find("gear.fire.50")!.Name, DisplayModels.Chrome(Wizard(Badges.Worn(gear)!.Name, null), 1).Badge);

        // CONTROL: the same wizard with no trim has neither colour on the plate; a trim of another school's does not show on this one.
        var (plainTrim, plainShine) = Drawn(Wizard(worn.Name, null));
        Assert.True(plainTrim < 20, $"plain plate: {plainTrim} (shine {plainShine})");
        Assert.Null(DisplayModels.Chrome(Wizard(worn.Name, "look.ice"), 1).Trim);
    }

    /// <summary>Pictures for a person to look at, written only when WD_C8W3_DIR names a folder: the badges page of a player with two arcs and the fire set earned, scrolled to the
    /// Roguelike section and on down to the end, at the three sizes.</summary>
    [Fact]
    public void The_new_sections_for_a_look()
    {
        if (Environment.GetEnvironmentVariable("WD_C8W3_DIR") is not { Length: > 0 } folder) return;
        Directory.CreateDirectory(folder);
        foreach (var (w, h) in new[] { (1280, 720), (1920, 1080), (2560, 1040) })
        {
            var page = new BadgesPage(Fresh() with { RogueFloorsCleared = 2, GearSetsWorn = new[] { "fire.50" }, Badge = "rogue.arc.2" }, Dressed);
            var host = new UiHost(Fonts) { Root = page };
            Draw2DSurface.RenderRgba(w, h, c => { host.Layout(w, h); host.Render(c); });
            var scroll = Walk(page).OfType<ScrollViewer>().Single();
            var heading = Walk(page).OfType<TextBlock>().First(t => t.Text == "Roguelike");
            double ScrollBy(double px)
            {
                double before = scroll.VerticalOffset;
                host.Dispatch(new WindowEvent(WindowEventKind.MouseWheel, w / 2, h / 2, Wheel: (int)Math.Round(-px / scroll.WheelStep)));
                Draw2DSurface.RenderRgba(w, h, c => { host.Layout(w, h); host.Render(c); });
                return scroll.VerticalOffset - before;
            }
            ScrollBy(heading.RenderBounds.Y - scroll.RenderBounds.Y - 10);
            for (int n = 0; ; n++)
            {
                var img = ChromeSheet.Render(page, w, h);
                ArcanaDuel.Render.Png.PngWriter.WriteFile(Path.Combine(folder, $"gl-badges-new_{w}x{h}_{n}.png"), img, w, h);
                if (Math.Abs(ScrollBy(h * 0.85)) < 1) break;
            }
        }
    }
}
