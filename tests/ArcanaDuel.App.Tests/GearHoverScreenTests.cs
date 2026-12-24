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
    private const string CinderHelm = "gear.grand-cinder-helm";         // hat, fire only, level 50: max health 180, fire critical rating 24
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

    // ---- [item 5] a long tip never covers the pointer and never leaves the screen ----

    private const string LongCoat = "gear.gilded-frost-coat";            // the longest piece of the starter pack: 9 lines under its name (a 261 high tip, measured)

    /// <summary>What a shown tip did: where the tip, the item and the window are on the screen (device-independent units), and what the tip says.</summary>
    private sealed record Shown(Rect Tip, Rect Item, Rect Window, Point Pointer, double Wanted, List<string> Said);

    /// <summary>Shows the piece's tooltip in a real window <paramref name="winH"/> high at the top left of the screen, over an item at <paramref name="item"/> (scaled <paramref name="scale"/> times, as a stage scales its board), the way the
    /// tooltip service opens it (its opening cut, the item as target), and reads where WPF put it.</summary>
    private static Shown ShowTip(string id, double winH, Rect item, double scale = 1)
    {
        var piece = Pack.GearById(id);
        var on = new System.Windows.Controls.Border { Width = item.Width, Height = item.Height, Background = System.Windows.Media.Brushes.Gray };
        FrameworkElement placed = scale == 1 ? on : new Viewbox { Child = on, Width = item.Width * scale, Height = item.Height * scale };
        var canvas = new Canvas();
        Canvas.SetLeft(placed, item.X);
        Canvas.SetTop(placed, item.Y);
        canvas.Children.Add(placed);
        var win = new Window { Left = 0, Top = 0, Width = 1280, Height = winH, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false, Content = canvas };
        try
        {
            win.Show();
            Sta.Pump(() => false, TimeSpan.FromMilliseconds(100));
            RunParts.GearTip(on, piece, Pack);
            var tip = Assert.IsType<ToolTip>(on.ToolTip);
            RunParts.FitGearTip(on, tip, piece, Pack);                       // what the tooltip service does as it opens the tip
            tip.PlacementTarget = on;
            tip.IsOpen = true;
            Sta.Pump(() => false, TimeSpan.FromMilliseconds(300));
            var from = PresentationSource.FromVisual(on)!.CompositionTarget!.TransformFromDevice;
            Rect Screen(FrameworkElement e) => new(from.Transform(e.PointToScreen(new Point(0, 0))), new Size(e.ActualWidth * scaleOf(e), e.ActualHeight * scaleOf(e)));
            double scaleOf(FrameworkElement e) => ReferenceEquals(e, on) ? scale : 1;
            var shown = Screen(on);
            var tipAt = Screen(tip);
            var card = (FrameworkElement)tip.Content;
            card.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var said = Words(card).ToList();
            tip.IsOpen = false;
            return new Shown(tipAt, shown, Screen(canvas), new Point(shown.X + shown.Width / 2, shown.Y + shown.Height / 2), card.DesiredSize.Height, said);
        }
        finally { win.Close(); }
    }

    private static void AssertClear(Shown s)
    {
        Assert.True(s.Tip.Left >= s.Window.Left - 0.5 && s.Tip.Top >= s.Window.Top - 0.5 && s.Tip.Right <= s.Window.Right + 0.5 && s.Tip.Bottom <= s.Window.Bottom + 0.5, $"tip {s.Tip} leaves the window {s.Window}");
        Assert.False(s.Tip.IntersectsWith(s.Item), $"tip {s.Tip} lies over the item {s.Item}");
        Assert.False(s.Tip.Contains(s.Pointer), $"tip {s.Tip} covers the pointer {s.Pointer}");
        Assert.True(s.Tip.Height >= s.Wanted - 1, $"tip is clipped: {s.Tip.Height} high, its words need {s.Wanted}");     // WPF's old Top placement squeezed (clipped) a tip that had no room above or below
    }

    [Fact]
    public void ALongTip_StandsBesideTheItem_NeverOverThePointerNorOffTheScreen() => Quiet(() =>
    {
        // CONTROL on the old Top placement: an item as tall as a scaled stage's tile, with less than the tip's height above and below it. WPF used to squeeze the tip (clipped words) there.
        var tall = ShowTip(LongCoat, 1000, new Rect(500, 240, 214, 600));
        AssertClear(tall);
        Assert.True(tall.Tip.Left >= tall.Item.Right, "the tip stands on the right of the item when there is room");
        Assert.DoesNotContain(tall.Said, w => w.StartsWith("and ", StringComparison.Ordinal) && w.EndsWith(" more", StringComparison.Ordinal));      // 261 high fits a 1000 high window: every word

        // No room on the right: it falls to the left of the item, still clear of it.
        var edge = ShowTip(LongCoat, 1000, new Rect(1000, 300, 260, 200));
        AssertClear(edge);
        Assert.True(edge.Tip.Right <= edge.Item.Left, "the tip stands on the left of the item when the right has no room");

        // A scaled item (a tile of a stage scaled 1.7 times) is still cleared.
        AssertClear(ShowTip(LongCoat, 1000, new Rect(300, 200, 214, 150), scale: 1.7));
    });

    [Fact]
    public void ATipTallerThanTheWindow_IsCutWithAndNMore_AShortPieceIsNot() => Quiet(() =>
    {
        // A window 240 high leaves 228 for a tip, and the longest piece needs 261: it is cut to fit, with the tile's "and N more".
        var cut = ShowTip(LongCoat, 240, new Rect(100, 60, 214, 120));
        AssertClear(cut);
        Assert.Contains(cut.Said, w => w.StartsWith("and ", StringComparison.Ordinal) && w.EndsWith(" more", StringComparison.Ordinal));
        Assert.Contains(Pack.GearById(LongCoat).Name, cut.Said);
        Assert.True(cut.Tip.Height <= 240 - 2 * GearTipLayout.ScreenMargin + 1, $"tip is {cut.Tip.Height} high in a 240 window");

        // CONTROL: the same window and a short piece (one stat line): nothing is cut, every word shows.
        var plain = ShowTip(PlainHelm, 240, new Rect(100, 60, 214, 120));
        AssertClear(plain);
        foreach (string line in Expected(Pack.GearById(PlainHelm))) Assert.Contains(line, plain.Said);
        Assert.DoesNotContain(plain.Said, w => w.StartsWith("and ", StringComparison.Ordinal) && w.EndsWith(" more", StringComparison.Ordinal));
    });

    /// <summary>Playtest of 0.8.4.4: nobody knew what "Item card: Cursed Yo-Yo" does. The tip draws the cards a piece gives, where it has room for them; the words come first.</summary>
    [Fact]
    public void TheTip_DrawsTheCardsThePieceGives_WhenItHasRoom() => Quiet(() =>
    {
        var piece = Pack.Gear.First(g => g.ItemCards.Count == 2);
        static (StickerBorder Tip, CardControl[] Cards) Of(Gear g, double most)
        {
            var tip = (StickerBorder)RunParts.GearTipCard(g, Pack, most);
            Sta.Layout(tip, 300, 900);
            return (tip, Sta.Descendants(tip).OfType<CardControl>().ToArray());
        }
        var (full, drawn) = Of(piece, double.PositiveInfinity);
        Assert.Equal(piece.ItemCards.Select(c => Pack.Spell(c.SpellId).Name), drawn.Select(c => c.Title));
        foreach (string line in Expected(piece)) Assert.Contains(line, Words(full));                  // the names stay, with how many
        if (Environment.GetEnvironmentVariable("WIZARDSDUEL_LOOK") is { Length: > 0 } folder)
        {
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(320, (int)full.ActualHeight + 20, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            bitmap.Render(full);
            var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
            png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
            using var file = System.IO.File.Create(System.IO.Path.Combine(folder, "gear-tip.png"));
            png.Save(file);
        }
        full.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var (low, none) = Of(piece, full.DesiredSize.Height - 10);                                     // no room for the drawings: the words alone, all of them
        Assert.Empty(none);
        foreach (string line in Expected(piece)) Assert.Contains(line, Words(low));
        Assert.Empty(Of(Pack.Gear.First(g => g.ItemCards.Count == 0), double.PositiveInfinity).Cards);   // CONTROL: a piece without item cards draws none
    });

    [Fact]
    public void TheTipLayout_PlacesBesideThenAboveOrBelow_AndEllipsisesAnOverLongName()
    {
        const double L = GearTipLayout.Gap;
        // Right of the item, at its top.
        Assert.Equal((300 + 100 + L, 50d), GearTipLayout.Place(300, 50, 100, 80, 300, 200, 0, 0, 1280, 720));
        // No room on the right: the left. No room beside at all (an item as wide as the screen): below it, and above it when there is no room below.
        Assert.Equal((900 - L - 300, 50d), GearTipLayout.Place(900, 50, 360, 80, 300, 200, 0, 0, 1280, 720));
        var below = GearTipLayout.Place(0, 50, 1280, 80, 300, 200, 0, 0, 1280, 720);
        Assert.Equal(130 + L, below.Y);
        var above = GearTipLayout.Place(0, 500, 1280, 150, 300, 200, 0, 0, 1280, 720);
        Assert.Equal(500 - L - 200, above.Y);
        // Kept on the screen: a tip lower than the item's top is lifted so its bottom stays on the screen.
        Assert.Equal(720 - GearTipLayout.ScreenMargin - 200, GearTipLayout.Place(300, 650, 100, 60, 300, 200, 0, 0, 1280, 720).Y);

        string longName = new('W', 60);
        Assert.Equal(GearTipLayout.NameMax, GearTipLayout.TipName(longName).Length);
        Assert.EndsWith("\u2026", GearTipLayout.TipName(longName));
        Assert.Equal("Cinder Helm", GearTipLayout.TipName("Cinder Helm"));                        // CONTROL: a short name is as it is
        Assert.All(Pack.Gear, g => Assert.Equal(g.Name, GearTipLayout.TipName(g.Name)));          // and no name of the starter pack is cut
    }
}
