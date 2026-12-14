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
    private const string CinderHelm = "gear.grand-cinder-helm";         // hat, fire only, level 50: max health 180, fire critical 24%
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
}
