using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Imaging;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Tests;

/// <summary>[P4.2] A piece of gear shows its own picture everywhere it is shown (the tile of a chest, a dungeon prize or the bazaar, the sell line, the backpack's worn and bag rows, the deck editor's
/// item cards), and the picture is the one <see cref="GearPictures"/> composes: the same look as the GL screen (the same linked file), with the school colour in it. The cross-screen proof is the
/// <see cref="Goldens"/> table: the GL test project holds the SAME numbers and checks them against its own drawing.</summary>
public sealed class GearPictureScreenTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    private static void Quiet(Action body) => Sta.Run(() =>
    {
        Sketch.Answer = _ => true;
        try { body(); }
        finally { Sketch.Answer = null; }
    });

    private static IReadOnlyList<CardPicture> PicturesOf(DependencyObject root) =>
        Sta.Descendants(root).OfType<CardPicture>().Where(p => AutomationProperties.GetAutomationId(p).StartsWith("GearPicture_", StringComparison.Ordinal)).ToList();

    private static string IdOf(CardPicture p) => AutomationProperties.GetAutomationId(p)["GearPicture_".Length..];

    private static ButtonBase Btn(FrameworkElement page, string id) => Sta.Descendants(page).OfType<ButtonBase>().Single(b => AutomationProperties.GetAutomationId(b) == id);

    /// <summary>One real piece of each slot (the first in the card file).</summary>
    private static IEnumerable<Gear> OnePerSlot() => Pack.Gear.Where(RunGear.IsReal).GroupBy(g => g.Slot).Select(g => g.First());

    [Fact]
    public void AGearTile_HoldsThePicturesOfItsPiece_ForEverySlot_AtTheSizeTheTextScaleGives() => Quiet(() =>
    {
        var pieces = OnePerSlot().ToList();
        Assert.Equal(8, pieces.Count);
        foreach (var piece in pieces)
        {
            foreach (double text in new[] { 1.0, 1.5 })
            {
                var tile = RunParts.GearTile(piece, Pack, null, width: 215 * text, text: text);
                Sta.Layout(tile, 400, 700);
                var picture = Assert.Single(PicturesOf(tile));
                Assert.Equal(piece.Id, IdOf(picture));
                Assert.Equal(58 * text, picture.ActualWidth, 3);
                Assert.Equal(58 * text * 0.75, picture.ActualHeight, 3);
            }
        }
    });

    /// <summary>[4.1] The frame of the tile and of the picture say the kind (grey, green, blue, gold), the popup says it in words too, and the frame takes no room.</summary>
    [Theory]
    [InlineData(GearTier.Common, "#aab4b6", "Common hat, ")]
    [InlineData(GearTier.Uncommon, "#4fcb57", "Uncommon hat, ")]
    [InlineData(GearTier.Rare, "#459cff", "Rare hat, ")]
    [InlineData(GearTier.Legendary, "#ffb81c", "Legendary hat, ")]
    public void TheKindOfAPiece_IsTheColourOfItsFrames_AndAWordInThePopup(GearTier tier, string colour, string words) => Quiet(() =>
    {
        var piece = OnePerSlot().First(g => g.Slot == "hat") with { Tier = tier };
        var expected = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(colour);
        System.Windows.Media.Color Of(System.Windows.Media.Brush? brush) => Assert.IsType<System.Windows.Media.SolidColorBrush>(brush).Color;
        var tile = RunParts.GearTile(piece, Pack, null);
        var tip = (StickerBorder)RunParts.GearTipCard(piece, Pack, double.PositiveInfinity);
        foreach (var board in new[] { tile, tip })
        {
            Sta.Layout(board, 400, 700);
            Assert.Equal(expected, Of(board.BorderBrush));
            Assert.Equal(expected, Of(Assert.Single(PicturesOf(board)).Rim));
        }
        Assert.Contains(Sta.Words(tip), t => t.StartsWith(words, StringComparison.Ordinal));
    });

    [Fact]
    public void TheBackpack_WornRowsAndBagRows_EachShowThePictureOfTheirPiece_AnEmptySlotShowsNone() => Quiet(() =>
    {
        var run = Runs.New(7, "fire", 2, Pack) with { GearBag = new[] { "gear.grand-cinder-helm", "gear.grand-plain-stick" } };
        var popup = new BackpackPopup(run, PlaySpeed.Normal, BackpackPopup.Tab.Gear, Pack);
        Sta.Layout(popup, 1280, 720);
        var shown = Sta.Pictured(popup).ToList();
        Assert.NotEmpty(run.GearWorn);
        foreach (string id in run.GearWorn.Concat(run.GearBag)) Assert.Contains(id, shown);
        Assert.Equal(run.GearWorn.Count + run.GearBag.Count, shown.Count);

        // CONTROL: with the hat taken off there is one picture fewer, and none for it.
        string hat = run.GearWorn.First(i => Pack.GearById(i).Slot == "hat");
        var bare = new BackpackPopup(run with { GearWorn = run.GearWorn.Where(i => i != hat).ToArray() }, PlaySpeed.Normal, BackpackPopup.Tab.Gear, Pack);
        Sta.Layout(bare, 1280, 720);
        Assert.Equal(shown.Count - 1, Sta.Pictured(bare).Length);
        Assert.DoesNotContain(hat, Sta.Pictured(bare));
    });

    [Fact]
    public void TheChest_EveryGearTile_ShowsThePictureOfItsPiece() => Quiet(() =>
    {
        var page = new RunEventPage(Runs.New(3, "fire", 1) with { Level = 12, Gold = 50 }, new MapNode(40, 5, 2, EventKind.Treasure, 12, Array.Empty<int>()), Pack) { EquipNewGear = false };
        Sta.Layout(page, 1280, 720);
        Btn(page, "ChestOpen").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Sta.Layout(page, 1280, 720);
        var picks = page.Chest!.GearPicks;
        Assert.NotEmpty(picks);
        Assert.Equal(picks.OrderBy(i => i, StringComparer.Ordinal), Sta.Pictured(page).OrderBy(i => i, StringComparer.Ordinal));
    });

    [Fact]
    public void TheBazaar_GearTilesAndSellLines_ShowThePictureOfTheirPiece() => Quiet(() =>
    {
        var (pack, _, _, _) = BazaarTabsScreenTests.FilePack();
        string owned = pack.Gear.First(g => RunGear.IsReal(g) && g.Slot == "ring").Id;
        var run = Runs.New(7, "fire", 2, pack) with { Gold = 5000, GearBag = new[] { owned } };
        var page = new RunEventPage(run, BazaarTabsScreenTests.At(), pack);
        Sta.Layout(page, 1280, 720);
        var tiles = Sta.Descendants(page).OfType<FrameworkElement>().Where(b => AutomationProperties.GetAutomationId(b).StartsWith("Gear_", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(tiles);
        foreach (var tile in tiles)
            Assert.Equal(AutomationProperties.GetAutomationId(tile)["Gear_".Length..], Assert.Single(Sta.Pictured(tile)));

        // The sell line of the piece in the bag has its picture too (the line is the parent of its Sell button).
        page.ChooseBazaarTab("Sell");
        Sta.Layout(page, 1280, 720);
        var line = Sta.Part(page, $"SellPiece_{owned}") ?? Btn(page, $"BazaarSellGear_{owned}").Parent;
        Assert.Equal(owned, Assert.Single(Sta.Pictured(line)));
    });

    [Fact]
    public void TheDeckEditor_EveryItemCardTile_ShowsThePictureOfThePieceThatBringsIt() => Quiet(() =>
    {
        var current = Runs.New(7, "fire", 2, Pack);
        var deck = current.Deck!;
        var gear = new DeckGear(() => RunGear.Limits(current, Pack), () => RunGear.ItemCardSources(current, Pack), (piece, card) => current = RunGear.SwitchItemCard(current, Pack, piece, card),
            IsOff: (piece, card) => RunGear.IsItemCardOff(current, piece, card));
        var editor = new DeckEditor(Pack, deck, 50, Runs.DeckPool(current, deck), _ => { }, schoolLocked: true, gear: gear);
        Sta.Layout(editor, 1280, 720);
        Assert.NotEmpty(editor.ItemTiles);
        foreach (var (spell, _, piece) in editor.ItemTiles)
        {
            var tile = Sta.Descendants(editor).OfType<FrameworkElement>().First(e => AutomationProperties.GetAutomationId(e) == $"ItemCard_{spell.Id}");
            Assert.Equal(piece.Id, Assert.Single(Sta.Pictured(tile)));
        }
    });

    // ---- the picture itself ----

    /// <summary>[ours] How many pixels of a 480 x 360 picture are the school's own colour (within 6 of each channel, fully opaque), for a piece of each school. THE SAME TABLE is in the GL test project
    /// (<c>GearPictureGlTests</c>), measured on the GL drawing: the two screens agree within <see cref="Slack"/> if they compose a piece the same way.</summary>
    internal static readonly (string Id, string School, int Pixels)[] Goldens =
    {
        ("gear.grand-cinder-helm", "fire", 5400), ("gear.tidy-frost-bonnet", "ice", 9600), ("gear.heirloom-thunder-loop", "storm", 6300), ("gear.heirloom-fable-gown", "myth", 5200),
        ("gear.gilded-bramble-topper", "life", 8400), ("gear.tidy-gloom-bonnet", "death", 4100), ("gear.patched-scale-cloak", "balance", 7400), ("gear.grand-plain-stick", "universal", 8600),
    };

    internal const double Slack = 0.12;

    [Fact]
    public void AGearPicture_HasTheSchoolsOwnColourInIt_AsManyPixelsAsTheGoldenTable_SoTheSchoolReads() => Sta.Run(() =>
    {
        using var _ = Sta.OldLook();                 // its golden table counts the pixels of the old drawings
        foreach (var (id, school, expected) in Goldens)
        {
            var piece = Pack.GearById(id);
            Assert.Equal(school, piece.School);
            int pixels = SchoolPixels(GearSheet.RenderPicture(piece), Palette.SchoolColour(school));
            Assert.InRange(pixels, expected * (1 - Slack), expected * (1 + Slack));
        }
    });

    [Fact]
    public void EveryPieceOfTheGearSheet_IsComposedFromItsLook_AndStaysInTheFrame_AndTheTwoScreensShareTheLooks() => Sta.Run(() =>
    {
        using var _ = Sta.OldLook();                 // the drawing itself; the new pictures are kept by the store
        var pieces = GearPictures.SheetPieces();
        Assert.True(pieces.Count >= 2000);                                                                   // the card file's 876 and the default pool's custom pieces
        Assert.Equal(pieces.Count, pieces.Select(p => p.Id).Distinct().Count());                             // so the file names gear-<id>.png are all different
        Assert.Contains(pieces, p => p.Id.StartsWith("custom.gear.", StringComparison.Ordinal));
        foreach (var piece in pieces)
        {
            var look = GearPictures.PartsOf(piece);
            Assert.Equal(GearLooks.Parts(piece.Id, piece.Slot, piece.School), look);                         // the one shared call (the GL screen reads the same file)
            var drawing = Doodles.GearFor(look);
            Assert.False(drawing.Bounds.IsEmpty);
            Assert.True(drawing.Bounds.Width <= Doodles.FrameWidth + 0.01 && drawing.Bounds.Height <= Doodles.FrameHeight + 0.01, $"{piece.Id}: {drawing.Bounds}");
            Assert.Same(drawing, Doodles.GearFor(look));                                                     // cached
        }
    });

    [Fact]
    public void TheGearSheetCommand_WritesOneFilePerPiece_NamedByItsId_AndTheContactSheet() => Sta.Run(() =>
    {
        string folder = Path.Combine(Path.GetTempPath(), "gearsheet-" + Guid.NewGuid().ToString("N"));
        try
        {
            var some = GearPictures.SheetPieces().Where(p => p.Id.StartsWith("custom.gear.", StringComparison.Ordinal)).Take(2).Concat(OnePerSlot().Take(2)).ToList();
            Assert.Equal(0, GearSheet.Run(folder, some));
            foreach (var piece in some)
            {
                string file = Path.Combine(folder, $"gear-{piece.Id}.png");
                Assert.True(File.Exists(file), file);
                var png = BitmapFrame.Create(new Uri(file), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                Assert.Equal((480, 360), (png.PixelWidth, png.PixelHeight));
            }
            Assert.True(File.Exists(Path.Combine(folder, "gear-sheet.png")));
            Assert.Equal(some.Count + 1, Directory.GetFiles(folder).Length);
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    });

    private static int SchoolPixels(BitmapSource bitmap, string hex)
    {
        var source = new FormatConvertedBitmap(bitmap, System.Windows.Media.PixelFormats.Bgra32, null, 0);
        int w = source.PixelWidth, h = source.PixelHeight;
        var px = new byte[w * h * 4];
        source.CopyPixels(px, w * 4, 0);
        int r = Convert.ToInt32(hex[1..3], 16), g = Convert.ToInt32(hex[3..5], 16), b = Convert.ToInt32(hex[5..7], 16), n = 0;
        for (int i = 0; i < px.Length; i += 4)
            if (px[i + 3] >= 250 && Math.Abs(px[i + 2] - r) <= 6 && Math.Abs(px[i + 1] - g) <= 6 && Math.Abs(px[i] - b) <= 6) n++;
        return n;
    }
}
