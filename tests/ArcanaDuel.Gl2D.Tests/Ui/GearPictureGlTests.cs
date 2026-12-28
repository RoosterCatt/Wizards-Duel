using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Png;
using RogueRun = ArcanaDuel.Play.Roguelike.Run;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>[P4.2] The Gl2D twin of the WPF <c>GearPictureScreenTests</c>: a piece of gear shows its own picture everywhere it is shown (the tile of a chest or the bazaar, the sell line, the backpack's
/// worn and bag rows, the deck editor's item cards), drawn by <see cref="CardArt.GearFor"/> from the look <see cref="GearPictures"/> composes (the same linked file as the WPF screen), with the school
/// colour in it. A picture is known by its drawing: <see cref="CardArt.GearFor"/> hands back the one cached drawing of a look, so a <see cref="CardPicture"/> that holds it shows that piece. The cross-screen
/// proof is the golden table, the SAME numbers as the WPF test measured on the WPF drawing. Runs serial with the rest of the suite (the assembly turns parallelism off; the collection is the GL one).</summary>
[Collection("GlSounds")]
public sealed class GearPictureGlTests
{
    private const int W = 1280, H = 720;
    private static readonly UiFonts Fonts = UiFonts.Lato();
    private static ContentPack Pack => SampleContent.StarterPack;

    private static void Quiet(Action body)
    {
        Sketch.Answer = _ => true;
        try { body(); }
        finally { Sketch.Answer = null; }
    }

    private static UiHost Mount(Element page)
    {
        var host = new UiHost(Fonts) { Root = page };
        Frame(host);
        return host;
    }

    private static void Frame(UiHost host) => Draw2DSurface.RenderRgba(W, H, c => { host.Layout(W, H); host.Render(c); });

    private static void Click(UiHost host, Element e)
    {
        var r = HoverTip.OnScreen(e);
        var (x, y) = ((int)(r.X + r.Width / 2), (int)(r.Y + r.Height / 2));
        host.Dispatch(new ArcanaDuel.Render.Windowing.WindowEvent(ArcanaDuel.Render.Windowing.WindowEventKind.MouseMove, x, y));
        host.Dispatch(new ArcanaDuel.Render.Windowing.WindowEvent(ArcanaDuel.Render.Windowing.WindowEventKind.MouseDown, x, y, Button: ArcanaDuel.Render.Windowing.MouseButton.Left));
        host.Dispatch(new ArcanaDuel.Render.Windowing.WindowEvent(ArcanaDuel.Render.Windowing.WindowEventKind.MouseUp, x, y, Button: ArcanaDuel.Render.Windowing.MouseButton.Left));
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

    /// <summary>The drawing of a piece's own picture: the one cached drawing of its look.</summary>
    private static CardDrawing Look(Gear piece) => CardArt.GearFor(GearPictures.PartsOf(piece));

    private static bool HasPictureOf(Element on, Gear piece) => on is PaperSpot ? Seen.Pieces(on).SequenceEqual(new[] { piece.Id }) : All<CardPicture>(on).Any(p => p.Doodle is { } has && Same(has, Look(piece)));

    /// <summary>The same drawing; in the new look it is made anew each time, so it is told by its paint.</summary>
    private static bool Same(CardDrawing one, CardDrawing other) => Seen.New ? Seen.Painted(one) == Seen.Painted(other) : ReferenceEquals(one, other);

    /// <summary>How many pictures of gear a page shows, and how many of this piece.</summary>
    private static int Pictures(Element page) => Seen.New ? Seen.AllPieces(page).Count : All<CardPicture>(page).Count(p => p.Doodle is not null);
    private static int PicturesOf(Element page, Gear piece) => Seen.New ? Seen.AllPieces(page).Count(id => id == piece.Id) : All<CardPicture>(page).Count(p => ReferenceEquals(p.Doodle, Look(piece)));

    /// <summary>One real piece of each slot (the first in the card file).</summary>
    private static IEnumerable<Gear> OnePerSlot() => Pack.Gear.Where(RunGear.IsReal).GroupBy(g => g.Slot).Select(g => g.First());

    [Fact]
    public void AGearTile_HoldsThePictureOfItsPiece_ForEverySlot_AtTheSizeTheTextScaleGives() => Quiet(() =>
    {
        var pieces = OnePerSlot().ToList();
        Assert.Equal(8, pieces.Count);
        Assert.Equal(8, Seen.New ? pieces.Select(p => Seen.Painted(Look(p))).Distinct().Count() : pieces.Select(Look).Distinct().Count());                                  // CONTROL: the eight pieces have eight different pictures, so "its own" can be told
        foreach (var piece in pieces)
            foreach (double text in new[] { 1.0, 1.5 })
            {
                var tile = RunParts.GearTile(piece, Pack, null, width: 215 * text, text: text);
                Mount(tile);
                var picture = Assert.Single(All<CardPicture>(tile));
                Assert.True(Same(Look(piece), picture.Doodle!), piece.Id);
                Assert.Equal(58 * text, picture.RenderBounds.Width, 3);
                Assert.Equal(58 * text * 0.75, picture.RenderBounds.Height, 3);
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
        var tile = RunParts.GearTile(piece, Pack, null);
        var tip = RunParts.GearTipCard(piece, Pack, double.PositiveInfinity);
        foreach (var board in new[] { tile, Assert.IsType<StickerBorder>(tip) })
        {
            Mount(board);
            Assert.Equal(GlTheme.Brush(colour), board.BorderBrush);
            Assert.Equal(GlTheme.Brush(colour), Assert.Single(All<CardPicture>(board)).Rim);
        }
        Assert.Contains(Seen.Words(tip), t => t.StartsWith(words, StringComparison.Ordinal));
    });

    [Fact]
    public void TheBackpack_WornRowsAndBagRows_EachShowThePictureOfTheirPiece_AnEmptySlotShowsNone() => Quiet(() =>
    {
        var run = Runs.New(7, "fire", 2, Pack) with { GearBag = new[] { "gear.grand-cinder-helm", "gear.grand-plain-stick" } };
        var popup = new BackpackPopup(run, PlaySpeed.Normal, BackpackPopup.Tab.Gear, Pack);
        Mount(popup);
        Assert.NotEmpty(run.GearWorn);
        foreach (string id in run.GearWorn) Assert.True(HasPictureOf(popup.WornLines[Pack.GearById(id).Slot].Row, Pack.GearById(id)), id);
        foreach (string id in run.GearBag) Assert.True(HasPictureOf(popup.BagLines[id].Row, Pack.GearById(id)), id);
        Assert.Equal(run.GearWorn.Count + run.GearBag.Count, Pictures(popup));

        // CONTROL: with the hat taken off, its row holds no picture.
        string hat = run.GearWorn.First(i => Pack.GearById(i).Slot == "hat");
        var bare = new BackpackPopup(run with { GearWorn = run.GearWorn.Where(i => i != hat).ToArray() }, PlaySpeed.Normal, BackpackPopup.Tab.Gear, Pack);
        Mount(bare);
        Assert.Empty(All<CardPicture>(bare.WornLines["hat"].Row));
        Assert.Empty(Seen.Pieces(bare.WornLines["hat"].Row));
        Assert.Equal(run.GearWorn.Count + run.GearBag.Count - 1, Pictures(bare));
    });

    [Fact]
    public void TheChest_EveryGearTile_ShowsThePictureOfItsPiece() => Quiet(() =>
    {
        var page = new RunEventPage(Runs.New(3, "fire", 1) with { Level = 12, Gold = 50 }, new MapNode(40, 5, 2, EventKind.Treasure, 12, Array.Empty<int>()), Pack) { EquipNewGear = false };
        var host = Mount(page);
        Click(host, page.Button("ChestOpen")!);
        Frame(host);
        var picks = page.Chest!.GearPicks;
        Assert.NotEmpty(picks);
        Assert.Equal(picks.Count, page.GearTiles.Count);
        foreach (string id in picks) Assert.True(HasPictureOf(page.GearTiles[id], Pack.GearById(id)), id);
    });

    [Fact]
    public void TheBazaar_GearTilesAndSellLines_ShowThePictureOfTheirPiece() => Quiet(() =>
    {
        var (pack, _, _, _) = BazaarTabsGlTests.FilePack();
        var page0 = new RunEventPage(Runs.New(7, "fire", 2, pack) with { Gold = 5000 }, BazaarTabsGlTests.At(), pack);
        Mount(page0);
        var stocked = page0.GearTiles.Keys.ToHashSet();
        Assert.NotEmpty(stocked);
        string owned = pack.Gear.First(g => RunGear.IsReal(g) && g.Slot == "ring" && !stocked.Contains(g.Id)).Id;

        var page = new RunEventPage(Runs.New(7, "fire", 2, pack) with { Gold = 5000, GearBag = new[] { owned } }, BazaarTabsGlTests.At(), pack);
        Mount(page);
        foreach (var (id, tile) in page.GearTiles) Assert.True(HasPictureOf(tile, pack.GearById(id)), id);
        page.ChooseBazaarTab("Sell");
        page0.ChooseBazaarTab("Sell");
        Mount(page);
        Mount(page0);
        // The sell line of the piece in the bag: its picture is on the page, once (it is on no tile, and the control page has none).
        Assert.Equal(1, PicturesOf(page, pack.GearById(owned)));
        Assert.Equal(0, PicturesOf(page0, pack.GearById(owned)));
    });

    [Fact]
    public void TheDeckEditor_EveryItemCardTile_ShowsThePictureOfThePieceThatBringsIt() => Quiet(() =>
    {
        var current = Runs.New(7, "fire", 2, Pack);
        var deck = current.Deck!;
        var gear = new DeckGear(() => RunGear.Limits(current, Pack), () => RunGear.ItemCardSources(current, Pack), (piece, card) => current = RunGear.SwitchItemCard(current, Pack, piece, card),
            IsOff: (piece, card) => RunGear.IsItemCardOff(current, piece, card));
        var editor = new DeckEditor(Pack, deck, 50, Runs.DeckPool(current, deck), _ => { }, schoolLocked: true, gear: gear);
        Mount(editor);
        Assert.NotEmpty(editor.ItemTiles);
        foreach (var (spell, _, piece) in editor.ItemTiles) Assert.True(HasPictureOf(editor.ItemTileOf(spell.Id)!, piece), spell.Id);
    });

    // ---- the picture itself ----

    /// <summary>The SAME table as the WPF test's <c>GearPictureScreenTests.Goldens</c>: how many pixels of a 480 x 360 picture are the school's own colour, measured on the WPF drawing. This test measures
    /// them on the GL drawing; the two agree within <see cref="Slack"/> only if the screens compose a piece the same way.</summary>
    private static readonly (string Id, string School, int Pixels)[] Goldens =
    {
        ("gear.grand-cinder-helm", "fire", 5400), ("gear.tidy-frost-bonnet", "ice", 9600), ("gear.heirloom-thunder-loop", "storm", 6300), ("gear.heirloom-fable-gown", "myth", 5200),
        ("gear.gilded-bramble-topper", "life", 8400), ("gear.tidy-gloom-bonnet", "death", 4100), ("gear.patched-scale-cloak", "balance", 7400), ("gear.grand-plain-stick", "universal", 8600),
    };

    private const double Slack = 0.12;

    [Fact]
    public void AGearPicture_HasTheSchoolsOwnColourInIt_AsManyPixelsAsTheWpfGoldenTable_SoTheSchoolReads() => Quiet(() =>
    {
        using var look = Seen.OldLook();          // its golden table counts the pixels of the old drawings
        foreach (var (id, school, expected) in Goldens)
        {
            var piece = Pack.GearById(id);
            Assert.Equal(school, piece.School);
            int pixels = SchoolPixels(GearSheet.RenderPicture(piece), Palette.SchoolColour(school));
            Assert.InRange(pixels, expected * (1 - Slack), expected * (1 + Slack));
        }
    });

    [Fact]
    public void EveryPieceOfTheGearSheet_HasItsLook_AndAPictureTheGlScreenCanMake() => Quiet(() =>
    {
        var pieces = GearPictures.SheetPieces();
        Assert.True(pieces.Count >= 2000);
        Assert.Equal(pieces.Count, pieces.Select(p => p.Id).Distinct().Count());
        Assert.Contains(pieces, p => p.Id.StartsWith("custom.gear.", StringComparison.Ordinal));
        foreach (var piece in pieces)
        {
            var look = GearPictures.PartsOf(piece);
            Assert.Equal(GearLooks.Parts(piece.Id, piece.Slot, piece.School), look);                  // the one shared call (the WPF screen reads the same file)
            if (!Seen.New) Assert.Same(CardArt.GearFor(look), CardArt.GearFor(look));                 // made once, then cached (the new look keeps the painted picture instead, PictureStore)
            else Assert.Equal(GearPictures.PaintedName(look), GearPictures.PaintedName(GearPictures.PartsOf(piece)));
        }
        // A piece of each slot really drawn: something is on the clear ground.
        foreach (var piece in OnePerSlot())
        {
            var png = RenderOne(piece);
            int opaque = 0;
            for (int i = 3; i < png.Length; i += 4) if (png[i] > 0) opaque++;
            Assert.True(opaque > 5000, $"{piece.Id}: {opaque}");
        }
    });

    [Fact]
    public void TheGearSheetCommand_WritesOneFilePerPiece_NamedByItsId_AndTheContactSheet() => Quiet(() =>
    {
        string folder = Path.Combine(Path.GetTempPath(), "gearsheet-gl-" + Guid.NewGuid().ToString("N"));
        try
        {
            var some = GearPictures.SheetPieces().Where(p => p.Id.StartsWith("custom.gear.", StringComparison.Ordinal)).Take(2).Concat(OnePerSlot().Take(2)).ToList();
            Assert.Equal(0, GearSheet.Run(folder, some));
            foreach (var piece in some)
            {
                string file = Path.Combine(folder, $"gear-{piece.Id}.png");
                Assert.True(File.Exists(file), file);
                var png = PngReader.Decode(File.ReadAllBytes(file));
                Assert.Equal((480, 360), (png.Width, png.Height));
            }
            Assert.True(File.Exists(Path.Combine(folder, "gear-sheet.png")));
            Assert.Equal(some.Count + 1, Directory.GetFiles(folder).Length);
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    });

    private static byte[] RenderOne(Gear piece) => GearSheet.RenderPicture(piece);

    private static int SchoolPixels(byte[] rgba, string hex)
    {
        int r = Convert.ToInt32(hex[1..3], 16), g = Convert.ToInt32(hex[3..5], 16), b = Convert.ToInt32(hex[5..7], 16), n = 0;
        for (int i = 0; i < rgba.Length; i += 4)
            if (rgba[i + 3] >= 250 && Math.Abs(rgba[i] - r) <= 6 && Math.Abs(rgba[i + 1] - g) <= 6 && Math.Abs(rgba[i + 2] - b) <= 6) n++;
        return n;
    }
}
