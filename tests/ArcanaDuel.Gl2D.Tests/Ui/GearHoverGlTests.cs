using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;
using RogueRun = ArcanaDuel.Play.Roguelike.Run;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>[U1, E5] The Gl2D twin of the WPF <c>GearHoverScreenTests</c>: a piece of gear shows ALL its words (every stat, the deck line, every item card) in a <see cref="HoverTip"/> while the mouse
/// rests on it, in the places E4 did not cover: the backpack's worn and bag rows, the chest's gear tiles and the dungeon's gear tiles (the bazaar is in <c>BazaarTabsGlTests</c>). It is the same
/// <see cref="RunParts.GearTip"/> the bazaar uses, so the words are the <see cref="GearText"/> lines of the piece. The real screens are mounted on a host drawn off screen and the tip is made as the
/// host makes it at its first draw. Layout (where the tip stands) was never checked by a picture here. Runs serial with the rest of the suite.</summary>
[Collection("GlSounds")]
public sealed class GearHoverGlTests
{
    private const int W = 1280, H = 720;
    private static readonly UiFonts Fonts = UiFonts.Lato();
    private static ContentPack Pack => SampleContent.StarterPack;

    private const string PlainHelm = "gear.grand-plain-helm";           // hat, universal, level 50: resist death 24%
    private const string CinderHelm = "gear.grand-cinder-helm";         // hat, fire only, level 50: max health 180, fire critical rating 24
    private const string PlainStick = "gear.grand-plain-stick";         // wand, universal, level 50: item card item.myth.moral-thump x5

    private static void Quiet(Action body)
    {
        Sketch.Answer = _ => true;
        try { body(); }
        finally { Sketch.Answer = null; }
    }

    private static RogueRun Geared(params string[] bag) => Runs.New(7, "fire", 2, Pack) with { GearBag = bag, Gold = 240 };

    private static MapNode Node(EventKind kind, int level = 12) => new(40, 5, 2, kind, level, Array.Empty<int>());

    private static RogueRun Wizard(int gold) => Runs.New(3, "fire", 1) with { Level = 12, Gold = gold };

    private static UiHost Mount(Element page, int w = W, int h = H)
    {
        var host = new UiHost(Fonts) { Root = page };
        Frame(host, w, h);
        return host;
    }

    private static void Frame(UiHost host, int w = W, int h = H) => Draw2DSurface.RenderRgba(w, h, c => { host.Layout(w, h); host.Render(c); });

    private static void Click(UiHost host, Element e)
    {
        var r = HoverTip.OnScreen(e);
        var (x, y) = ((int)(r.X + r.Width / 2), (int)(r.Y + r.Height / 2));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, x, y));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseDown, x, y, Button: MouseButton.Left));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseUp, x, y, Button: MouseButton.Left));
    }

    private static List<T> All<T>(Element e) where T : Element
    {
        var found = new List<T>();
        void Walk(Element x)
        {
            if (x is T t) found.Add(t);
            foreach (var c in x.VisualChildren) Walk(c);
        }
        Walk(e);
        return found;
    }

    private static List<string> Words(Element e) => All<TextBlock>(e).Select(t => t.Text).ToList();

    /// <summary>Makes the tip of an element as the host does at its first draw, and returns what it holds.</summary>
    private static Element TipContent(Element on, UiHost host)
    {
        var tip = Assert.IsType<HoverTip>(on.ToolTip);
        Assert.Null(tip.Content);                                                           // made only when wanted
        tip.OwnerHost = host;
        tip.Measure(new Size(W, H));
        Assert.True(tip.IsReady);
        return tip.Content!;
    }

    /// <summary>Every line a piece's tip must say, worked from <see cref="GearText"/> (what the bazaar's tip says too): the name, each stat as "label text", the deck line, each item card.</summary>
    private static List<string> Expected(Gear piece)
    {
        var lines = new List<string> { piece.Name };
        lines.AddRange(GearText.Stats(piece).Select(s => $"{s.Label} {s.Text}"));
        if (GearText.DeckLine(piece) is { } deck) lines.Add(deck);
        lines.AddRange(GearText.Cards(piece, Pack).Select(c => $"Item card: {c}"));
        return lines;
    }

    /// <summary>Asserts <paramref name="on"/> holds the piece's tip with all its words, and none of the tile's "and N more" cut.</summary>
    private static void AssertTip(Element on, string id, UiHost host)
    {
        var said = Words(TipContent(on, host));
        foreach (string line in Expected(Pack.GearById(id))) Assert.Contains(line, said);
        Assert.DoesNotContain(said, w => w.StartsWith("and ", StringComparison.Ordinal) && w.EndsWith(" more", StringComparison.Ordinal));
    }

    [Fact]
    public void TheBackpack_WornRowsAndBagRows_ShowAPiecesStatsOnHover_AnEmptySlotShowsNone() => Quiet(() =>
    {
        // The wizard wears the plain set; the bag holds the cinder helm (stats) and the plain stick (an item card).
        var popup = new BackpackPopup(Geared(CinderHelm, PlainStick), PlaySpeed.Normal, BackpackPopup.Tab.Gear, Pack);
        var host = Mount(popup);
        string[] worn = popup.Run.GearWorn.ToArray();
        Assert.NotEmpty(worn);
        foreach (string id in worn) AssertTip(popup.WornLines[Pack.GearById(id).Slot].Row, id, host);
        AssertTip(popup.BagLines[CinderHelm].Row, CinderHelm, host);
        AssertTip(popup.BagLines[PlainStick].Row, PlainStick, host);
        Assert.Contains(GearText.Cards(Pack.GearById(PlainStick), Pack).Select(c => $"Item card: {c}").First(), Words(popup.BagLines[PlainStick].Row.ToolTip is HoverTip t ? t.Content! : null!));   // CONTROL: more than a stat line

        // CONTROL: an empty slot has no piece, so there is no tip to show (and the other slots keep theirs).
        var bare = new BackpackPopup(Geared() with { GearWorn = worn.Where(i => i != PlainHelm).ToArray() }, PlaySpeed.Normal, BackpackPopup.Tab.Gear, Pack);
        var bareHost = Mount(bare);
        Assert.Null(bare.WornLines["hat"].Row.ToolTip);
        string other = worn.First(i => i != PlainHelm);
        AssertTip(bare.WornLines[Pack.GearById(other).Slot].Row, other, bareHost);
    });

    /// <summary>The twin of the WPF test (playtest of 0.8.4.4): the tip draws the cards a piece gives where it has room for them; the words come first.</summary>
    [Fact]
    public void TheTip_DrawsTheCardsThePieceGives_WhenItHasRoom() => Quiet(() =>
    {
        var piece = Pack.Gear.First(g => g.ItemCards.Count == 2);
        var full = RunParts.GearTipCard(piece, Pack, double.PositiveInfinity);
        Assert.Equal(piece.ItemCards.Select(c => Pack.Spell(c.SpellId).Name), All<CardControl>(full).Select(c => c.Title));
        foreach (string line in Expected(piece)) Assert.Contains(line, Words(full));
        full.Measure(new Size(10000, 10000));
        double high = full.DesiredSize.Height;
        if (Environment.GetEnvironmentVariable("WIZARDSDUEL_LOOK") is { Length: > 0 } folder)
        {
            var host = new UiHost(Fonts) { Root = full };
            var img = Draw2DSurface.RenderRgba(320, (int)high + 20, c => { c.Clear(ArcanaDuel.Gl2D.Ui.Color.Parse("#143a3a").ToColorF()); host.Layout(320, (int)high + 20); host.Render(c); });
            ArcanaDuel.Render.Png.PngWriter.WriteFile(System.IO.Path.Combine(folder, "gl-gear-tip.png"), img, 320, (int)high + 20);
        }
        var low = RunParts.GearTipCard(piece, Pack, high - 10);                                        // no room for the drawings: the words alone, all of them
        Assert.Empty(All<CardControl>(low));
        foreach (string line in Expected(piece)) Assert.Contains(line, Words(low));
        Assert.Empty(All<CardControl>(RunParts.GearTipCard(Pack.Gear.First(g => g.ItemCards.Count == 0), Pack, double.PositiveInfinity)));      // CONTROL
    });

    [Fact]
    public void TheChest_GearTiles_ShowAPiecesStatsOnHover_AndTheTakeButtonStillTakes() => Quiet(() =>
    {
        var page = new RunEventPage(Wizard(50), Node(EventKind.Treasure), Pack) { EquipNewGear = false };      // U38: this test is the bag path (Equip off); the Equip-on path has its own tests
        var host = Mount(page);
        StepResult? step = null;
        page.Finished += s => step = s;
        Click(host, page.Button("ChestOpen")!);
        Frame(host);
        var picks = page.Chest!.GearPicks;
        Assert.Equal(picks.Count, page.GearTiles.Count);
        foreach (string id in picks) AssertTip(page.GearTiles[id], id, host);
        Click(host, page.Button("ChestGear_1")!);                                         // the hover changed nothing: a click still takes the piece
        Assert.Equal(new[] { picks[1] }, step!.Run.GearBag);
    });

    [Fact]
    public void TheDungeon_GearTiles_ShowAPiecesStatsOnHover_AndTheTakeButtonStillTakes() => Quiet(() =>
    {
        var run = Wizard(50);
        var page = new RunEventPage(run, Node(EventKind.Dungeon), Pack);
        var host = Mount(page);
        page.FightWanted += (_, _) => { };
        for (int fight = 0; fight < 3; fight++)
        {
            Frame(host);
            Click(host, page.Button("EventFight")!);
            page.FightEnded(new StepResult(run, RunOver: false, OffersReward: true));
        }
        Frame(host);
        var gear = page.Prize!.GearPicks;
        Assert.Equal(gear.Sum(l => l.Count), page.GearTiles.Count);
        foreach (var list in gear)
            foreach (string id in list) AssertTip(page.GearTiles[id], id, host);
        Click(host, page.Button($"DungeonGear_0_{gear[0][1]}")!);                         // the hover changed nothing: a click still takes the piece
        Assert.Equal(gear[0][1], page.GearTaken[0]);
    });

    // ---- [item 5] a long tip never covers the pointer and never leaves the screen ----

    private const string LongCoat = "gear.gilded-frost-coat";            // the longest piece of the starter pack: 9 lines under its name (a 261 high tip, measured in the WPF twin)

    /// <summary>Hangs the piece's tip on an item at <paramref name="item"/> of a host <paramref name="w"/> x <paramref name="h"/>, makes and places it as the host does at a draw, and returns where the tip and the item are and what it says.</summary>
    private static (Rect Tip, Rect Item, Rect Screen, List<string> Said) Hover(string id, int w, int h, Rect item)
    {
        var on = new ArcanaDuel.Gl2D.Ui.Border { Width = item.Width, Height = item.Height };
        var canvas = new ArcanaDuel.Gl2D.Ui.Canvas();
        ArcanaDuel.Gl2D.Ui.Canvas.SetLeft(on, item.X);
        ArcanaDuel.Gl2D.Ui.Canvas.SetTop(on, item.Y);
        canvas.Children.Add(on);
        RunParts.GearTip(on, Pack.GearById(id), Pack);
        var host = Mount(canvas, w, h);
        var tip = Assert.IsType<HoverTip>(on.ToolTip);
        tip.OwnerHost = host;
        tip.Measure(new Size(w, h));
        Assert.True(tip.IsReady);
        tip.Arrange(new Rect(0, 0, tip.DesiredSize.Width, tip.DesiredSize.Height));
        return (tip.Content!.RenderBounds, HoverTip.OnScreen(on), new Rect(0, 0, w, h), Words(tip.Content!));
    }

    private static bool Over(Rect a, Rect b) => a.Left < b.Right && b.Left < a.Right && a.Top < b.Bottom && b.Top < a.Bottom;

    private static void AssertClear(Rect tip, Rect item, Rect screen)
    {
        Assert.True(tip.Left >= screen.Left && tip.Top >= screen.Top && tip.Right <= screen.Right && tip.Bottom <= screen.Bottom, $"tip {tip} leaves the screen {screen}");
        Assert.False(Over(tip, item), $"tip {tip} lies over the item {item}");
        Assert.False(tip.Contains(item.X + item.Width / 2, item.Y + item.Height / 2), $"tip {tip} covers the pointer");
    }

    private static bool Cut(IEnumerable<string> said) => said.Any(w => w.StartsWith("and ", StringComparison.Ordinal) && w.EndsWith(" more", StringComparison.Ordinal));

    [Fact]
    public void ALongTip_StandsBesideTheItem_NeverOverThePointerNorOffTheScreen() => Quiet(() =>
    {
        // CONTROL on the old Top placement: an item with less than the tip's height above it, and whose bottom is too low for the tip below it. The old tip was pushed up over the item.
        var (tip, item, screen, said) = Hover(LongCoat, W, H, new Rect(500, 120, 214, 560));
        AssertClear(tip, item, screen);
        Assert.True(tip.Left >= item.Right, "the tip stands on the right of the item when there is room");
        Assert.False(Cut(said));                                                          // 261 high fits a 720 high screen: every word
        foreach (string line in Expected(Pack.GearById(LongCoat))) Assert.Contains(line, said);

        // No room on the right: the left of the item.
        var edge = Hover(LongCoat, W, H, new Rect(1000, 300, 260, 200));
        AssertClear(edge.Tip, edge.Item, edge.Screen);
        Assert.True(edge.Tip.Right <= edge.Item.Left, "the tip stands on the left of the item when the right has no room");

        // At the screen's bottom the tip is lifted to stay on it.
        var low = Hover(LongCoat, W, H, new Rect(100, 640, 214, 70));
        AssertClear(low.Tip, low.Item, low.Screen);
    });

    [Fact]
    public void ATipTallerThanTheScreen_IsCutWithAndNMore_AShortPieceIsNot() => Quiet(() =>
    {
        // A screen 240 high leaves 228 for a tip, and the longest piece needs 261: it is cut to fit, with the tile's "and N more".
        var cut = Hover(LongCoat, W, 240, new Rect(100, 60, 214, 120));
        AssertClear(cut.Tip, cut.Item, cut.Screen);
        Assert.True(Cut(cut.Said));
        Assert.Contains(Pack.GearById(LongCoat).Name, cut.Said);
        Assert.True(cut.Tip.Height <= 240 - 2 * GearTipLayout.ScreenMargin + 1, $"tip is {cut.Tip.Height} high on a 240 screen");

        // CONTROL: the same screen and a short piece: nothing is cut, every word shows.
        var plain = Hover(PlainHelm, W, 240, new Rect(100, 60, 214, 120));
        AssertClear(plain.Tip, plain.Item, plain.Screen);
        foreach (string line in Expected(Pack.GearById(PlainHelm))) Assert.Contains(line, plain.Said);
        Assert.False(Cut(plain.Said));
    });
}
