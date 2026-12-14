using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Tests;

/// <summary>[U1, E5] A piece of gear shows ALL its words (every stat, the deck line, every item card) in a tooltip while the mouse rests on it, in the places E4 did not cover: the backpack's worn
/// and bag rows, the chest's gear tiles and the dungeon's gear tiles (the bazaar is in <see cref="BazaarTabsScreenTests"/>). It is the same <see cref="RunParts.GearTip"/> the bazaar uses, so the
/// words are the <see cref="GearText"/> lines of the piece; every test builds the real screen and reads the tooltip it holds. A tip is never a new place: nothing is clicked or changed here.</summary>
public sealed class GearHoverScreenTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    private const string PlainHelm = "gear.grand-plain-helm";           // hat, universal, level 50: resist death 24%
    private const string CinderHelm = "gear.grand-cinder-helm";         // hat, fire only, level 50: max health 180, fire critical 24%
    private const string PlainStick = "gear.grand-plain-stick";         // wand, universal, level 50: item card item.myth.moral-thump x5

    private static void Quiet(Action body) => Sta.Run(() =>
    {
        Sketch.Answer = _ => true;
        try { body(); }
        finally { Sketch.Answer = null; }
    });

    private static Run Geared(params string[] bag) => Runs.New(7, "fire", 2, Pack) with { GearBag = bag, Gold = 240 };

    private static MapNode Node(EventKind kind, int level = 12) => new(40, 5, 2, kind, level, Array.Empty<int>());

    private static Run Wizard(int gold) => Runs.New(3, "fire", 1) with { Level = 12, Gold = gold };

    private static ButtonBase Btn(FrameworkElement page, string id) => Sta.Descendants(page).OfType<ButtonBase>().Single(b => AutomationProperties.GetAutomationId(b) == id);

    private static FrameworkElement ById(FrameworkElement page, string id) => Sta.Descendants(page).OfType<FrameworkElement>().First(e => AutomationProperties.GetAutomationId(e) == id);

    private static IEnumerable<string> Words(DependencyObject root) => Sta.Descendants(root).OfType<TextBlock>().Select(t => t.Text);

    private static BackpackPopup OpenGear(Run run)
    {
        var popup = new BackpackPopup(run, PlaySpeed.Normal, BackpackPopup.Tab.Gear, Pack);
        Sta.Layout(popup, 1280, 720);
        return popup;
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

    /// <summary>Asserts <paramref name="on"/> holds the piece's tooltip with all its words, and none of the tile's "and N more" cut.</summary>
    private static void AssertTip(FrameworkElement on, string id)
    {
        var piece = Pack.GearById(id);
        var tip = Assert.IsType<ToolTip>(on.ToolTip);
        var card = Assert.IsAssignableFrom<DependencyObject>(tip.Content);
        Assert.Equal($"GearTip_{id}", AutomationProperties.GetAutomationId((UIElement)card));
        var said = Words(card).ToArray();
        foreach (string line in Expected(piece)) Assert.Contains(line, said);
        Assert.DoesNotContain(said, w => w.StartsWith("and ", StringComparison.Ordinal) && w.EndsWith(" more", StringComparison.Ordinal));
    }

    private static IEnumerable<StickerBorder> GearTilesOf(FrameworkElement page) =>
        Sta.Descendants(page).OfType<StickerBorder>().Where(b => AutomationProperties.GetAutomationId(b).StartsWith("Gear_", StringComparison.Ordinal));

    [Fact]
    public void TheBackpack_WornRowsAndBagRows_ShowAPiecesStatsOnHover_AnEmptySlotShowsNone() => Quiet(() =>
    {
        // The wizard wears the plain set; the bag holds the cinder helm (stats) and the plain stick (an item card).
        var popup = OpenGear(Geared(CinderHelm, PlainStick));
        string[] worn = popup.Run.GearWorn.ToArray();
        Assert.NotEmpty(worn);
        foreach (string id in worn) AssertTip(ById(popup, $"GearWorn_{Pack.GearById(id).Slot}"), id);
        AssertTip(ById(popup, $"GearBag_{CinderHelm}"), CinderHelm);
        AssertTip(ById(popup, $"GearBag_{PlainStick}"), PlainStick);
        Assert.Contains(GearText.Cards(Pack.GearById(PlainStick), Pack).Select(c => $"Item card: {c}").First(), Words((DependencyObject)Assert.IsType<ToolTip>(ById(popup, $"GearBag_{PlainStick}").ToolTip).Content));   // CONTROL: more than a stat line

        // CONTROL: an empty slot has no piece, so there is no tip to show (and the other slots keep theirs).
        var bare = OpenGear(Geared() with { GearWorn = worn.Where(i => i != PlainHelm).ToArray() });
        Assert.Null(ById(bare, "GearWorn_hat").ToolTip);
        AssertTip(ById(bare, $"GearWorn_{Pack.GearById(worn.First(i => i != PlainHelm)).Slot}"), worn.First(i => i != PlainHelm));
    });

    [Fact]
    public void TheChest_GearTiles_ShowAPiecesStatsOnHover_AndTheTakeButtonStillTakes() => Quiet(() =>
    {
        var page = new RunEventPage(Wizard(50), Node(EventKind.Treasure), Pack) { EquipNewGear = false };      // U38: this test is the bag path (Equip off); the Equip-on path has its own tests
        Sta.Layout(page, 1280, 720);
        StepResult? step = null;
        page.Finished += s => step = s;
        Btn(page, "ChestOpen").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Sta.Layout(page, 1280, 720);
        var picks = page.Chest!.GearPicks;
        var tiles = GearTilesOf(page).ToArray();
        Assert.Equal(picks.Count, tiles.Length);
        foreach (string id in picks) AssertTip(tiles.Single(t => AutomationProperties.GetAutomationId(t) == $"Gear_{id}"), id);
        Btn(page, "ChestGear_1").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));         // the hover changed nothing: a click still takes the piece
        Assert.Equal(new[] { picks[1] }, step!.Run.GearBag);
    });

    [Fact]
    public void TheDungeon_GearTiles_ShowAPiecesStatsOnHover_AndTheTakeButtonStillTakes() => Quiet(() =>
    {
        var run = Wizard(50);
        var page = new RunEventPage(run, Node(EventKind.Dungeon), Pack);
        page.FightWanted += (_, _) => { };
        for (int fight = 0; fight < 3; fight++)
        {
            Sta.Layout(page, 1280, 720);
            Btn(page, "EventFight").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            page.FightEnded(new StepResult(run, RunOver: false, OffersReward: true));
        }
        Sta.Layout(page, 1280, 720);
        var gear = page.Prize!.GearPicks;
        var tiles = GearTilesOf(page).ToArray();
        Assert.Equal(gear.Sum(l => l.Count), tiles.Length);
        foreach (var list in gear)
            foreach (string id in list) AssertTip(tiles.First(t => AutomationProperties.GetAutomationId(t) == $"Gear_{id}"), id);
        Btn(page, $"DungeonGear_0_{gear[0][1]}").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));   // the hover changed nothing: a click still takes the piece
        Assert.Equal(gear[0][1], page.GearTaken[0]);
    });
}
