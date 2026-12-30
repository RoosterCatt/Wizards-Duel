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

/// <summary>The gear screens of a run (0.8.4.2, C7 W5) in the OpenGL toolkit, the Gl2D twin of the WPF <c>RunGearScreensTests</c>: the backpack's Gear tab (wear, take off, compare, sell), the deck
/// editor's item-card row, the gear on the wizard's figure, and the bazaar, chest and dungeon picks. The screens only show what <see cref="RunGear"/>, <see cref="Bazaar"/> and <see cref="RunEvents"/>
/// decide, so every number in a test is worked by hand from <c>content/starter-pack.json</c> (the pieces are named in the comments) and not read back from the code under test. No real window is
/// shown: <see cref="Quiet"/> answers every question through <see cref="Sketch.Answer"/> on the thread of the test (the toolkit has no blocking box, but the answer is set all the same), and the
/// clicks are the toolkit's own mouse events on a host drawn off screen. The tests that go through the router are in <c>RunScreensGlTests</c>.</summary>
[Collection("GlSounds")]
public sealed class RunGearScreensGlTests
{
    private const int W = 1280, H = 720;
    private static readonly UiFonts Fonts = UiFonts.Lato();
    private static ContentPack Pack => SampleContent.StarterPack;

    private const string PlainHelm = "gear.grand-plain-helm";           // hat, universal, level 50: resist death 24%
    private const string CinderHelm = "gear.grand-cinder-helm";         // hat, fire only, level 50: max health 180, fire critical rating 24
    private const string CinderStick = "gear.grand-cinder-stick";       // wand, fire only, level 50
    private const string PlainStick = "gear.grand-plain-stick";         // wand, universal, level 50: item card item.myth.moral-thump x5 (item-only)
    private const string Circlet = "gear.prized-plain-circlet";         // ring, universal, level 45: max health 176

    private static void Quiet(Action body)
    {
        Sketch.Answer = _ => true;
        try { body(); }
        finally { Sketch.Answer = null; }
    }

    /// <summary>A fire wizard on floor 2: level 50, wearing the plain universal level 50 set, with these pieces in the bag and 240 gold.</summary>
    private static RogueRun Geared(params string[] bag) => Runs.New(7, "fire", 2, Pack) with { GearBag = bag, Gold = 240 };

    // ---- the harness: one page on its own, drawn off screen, clicked with the toolkit's own mouse events ----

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

    private static void Move(UiHost host, int x, int y) => host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, x, y));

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

    private static bool Inside(Rect outer, Rect r) => r.Left >= outer.Left - 0.5 && r.Right <= outer.Right + 0.5 && r.Top >= outer.Top - 0.5 && r.Bottom <= outer.Bottom + 0.5;

    private static string Words(Element e) => string.Join("|", Seen.Words(e));

    private static (BackpackPopup Popup, UiHost Host) OpenGear(RogueRun run, int width = W, int height = H)
    {
        var popup = new BackpackPopup(run, PlaySpeed.Normal, BackpackPopup.Tab.Gear, Pack);
        return (popup, Mount(popup, width, height));
    }

    // ---- the backpack: wear and compare ----

    [Fact]
    public void Gear_Wear_SwapsTheWornSlot_TheCompareShowsEachStatChange_AndTheRunKeepsIt() => Quiet(() =>
    {
        var run = Geared(CinderHelm);
        var (popup, host) = OpenGear(run);
        var changed = new List<RogueRun>();
        popup.RunChanged += changed.Add;
        Assert.Equal("Hat: Grand Plain Helm", popup.WornLines["hat"].Words);
        Assert.Equal(8, popup.WornLines.Count);                                      // one line a slot

        // The compare: Plain Helm gives death resist 24%; Cinder Helm gives health 180 and fire critical rating 24 (the file). In the order of the listing: health, critical, resist.
        popup.Select(CinderHelm);
        Frame(host);
        // The new page has the name and the change beside each other.
        var lines = Seen.New ? Seen.Words(popup).Zip(Seen.Words(popup).Skip(1), (what, change) => $"{what}  {change}").ToList() : popup.CompareLines.ToList();
        int At(string change, string by) => lines.IndexOf(Seen.New ? change : $"{change}  ({by})");
        int health = At("Health  0 to 180", "+180"), crit = At("Fire critical rating  0 to 24", "+24"), resist = At("Death resist  24% to 0%", "−24%");
        Assert.True(health >= 0 && crit > health && resist > crit, string.Join(" | ", lines));

        Click(host, popup.WearButton(CinderHelm)!);                                  // a real click on the Wear board
        Assert.Contains(CinderHelm, popup.Run.GearWorn);
        Assert.DoesNotContain(PlainHelm, popup.Run.GearWorn);
        Assert.Equal(new[] { PlainHelm }, popup.Run.GearBag);                        // the old hat went into the bag
        Assert.Equal(run.GearHealth + 180, popup.Run.GearHealth);                    // +180 maximum health
        Assert.Equal(run.Health + 180, popup.Run.Health);                            // and the wizard is as hurt as before: full stays full
        Frame(host);
        Assert.Equal("Hat: Grand Cinder Helm", popup.WornLines["hat"].Words);
        Assert.Single(changed);                                                       // the router is told once, with the run as it now stands
        Assert.Same(popup.Run, changed[0]);

        // CONTROL: wearing the old hat again undoes every number.
        popup.Equip(PlainHelm);
        Frame(host);
        Assert.Equal(run.GearHealth, popup.Run.GearHealth);
        Assert.Equal("Hat: Grand Plain Helm", popup.WornLines["hat"].Words);
    });

    [Fact]
    public void Gear_APieceAboveTheWizardsLevel_CanNotBeWorn_AndTheBoardSaysWhy() => Quiet(() =>
    {
        var run = Geared(CinderHelm) with { Level = 40 };                           // the helm asks for level 50
        var (popup, host) = OpenGear(run);
        var button = popup.WearButton(CinderHelm)!;
        Assert.False(button.IsEnabled);
        Assert.Contains("can not wear", (string)button.ToolTip!);
        Click(host, button);                                                          // a click on the greyed board does nothing
        popup.Equip(CinderHelm);                                                      // CONTROL: asked anyway, nothing moves
        Assert.Equal(run.GearWorn, popup.Run.GearWorn);
        Assert.Equal(run.GearBag, popup.Run.GearBag);
        Assert.Contains("can not wear", popup.GearNote);
        // The same wizard at level 50 may.
        var (may, _) = OpenGear(run with { Level = 50 });
        Assert.True(may.WearButton(CinderHelm)!.IsEnabled);
    });

    [Fact]
    public void Gear_TakeOff_PutsThePieceInTheBag_AndTheHealthItGaveGoesWithIt() => Quiet(() =>
    {
        var run = Geared(Circlet);
        var (popup, host) = OpenGear(run);
        // The set's health is 520 (the file: 260 from the ring, Grand Plain Washer, and 260 from the rest). The circlet (+176) takes the ring's place: 520 - 260 + 176 = 436;
        // taking it off leaves the rest, 260, and the washer is not worn again.
        Assert.Equal(520, run.GearHealth);
        popup.Equip(Circlet);
        Assert.Equal(436, popup.Run.GearHealth);
        Frame(host);
        Assert.Equal("Ring: Prized Plain Circlet", popup.WornLines["ring"].Words);
        Click(host, popup.TakeOffButton("ring")!);
        Assert.Equal(260, popup.Run.GearHealth);
        Frame(host);
        Assert.Equal("Ring: nothing", popup.WornLines["ring"].Words);
        Assert.Contains(Circlet, popup.Run.GearBag);
        Assert.Null(popup.TakeOffButton("ring"));                                     // CONTROL: nothing worn there, nothing to take off
    });

    [Fact]
    public void Gear_TheFigureWearsWhatIsWorn_AndTheHoverAndClickFillTheCompare() => Quiet(() =>
    {
        var (popup, host) = OpenGear(Geared(CinderHelm));
        if (Seen.New)          // a rest of the mouse shows the tip of a piece, a click compares it on the page
        {
            Assert.Contains(Seen.Drawn(popup), d => d.Name.StartsWith("wizard.fire.", StringComparison.Ordinal) && d.How.Wear is { Length: > 0 });
            var lines = GearText.Compare(Pack.GearById(popup.Run.GearWorn.Single(id => Pack.GearById(id).Slot == "hat")), Pack.GearById(CinderHelm));
            Assert.NotEmpty(lines);
            string To(GearChange c) => $"{c.BeforeText} to {c.AfterText}";
            Assert.DoesNotContain(To(lines[0]), Seen.Words(popup));                   // CONTROL: nothing picked
            Assert.NotNull(popup.BagLines[CinderHelm].Row.ToolTip);
            Assert.NotNull(popup.WornLines["hat"].Row.ToolTip);
            var place = HoverTip.OnScreen(popup.BagLines[CinderHelm].Row);
            foreach (var kind in new[] { WindowEventKind.MouseMove, WindowEventKind.MouseDown, WindowEventKind.MouseUp })
                host.Dispatch(new WindowEvent(kind, (int)(place.X + 14), (int)(place.Y + place.Height / 2), Button: MouseButton.Left));
            Frame(host);
            Move(host, 3, 3);
            var said = Seen.Words(popup).ToArray();
            foreach (var c in lines) { Assert.Contains(c.Label, said); Assert.Contains(To(c), said); }
            return;
        }
        Assert.Equal(8, popup.Figure!.Wearing!.Count);                                // the start set: every slot has a look
        Assert.Contains("Click a piece in the bag", popup.CompareLines[0]);           // nothing picked: the hint

        // The mouse over the bag row (on its name, not on its boards) fills the compare, leaving it gives the hint back.
        var row = HoverTip.OnScreen(popup.BagLines[CinderHelm].Row);
        Move(host, (int)(row.X + 14), (int)(row.Y + row.Height / 2));
        Assert.Equal("Grand Cinder Helm", popup.CompareLines[0]);
        Assert.Contains("Against Grand Plain Helm:", popup.CompareLines);
        Move(host, 3, 3);
        Assert.Contains("Click a piece in the bag", popup.CompareLines[0]);

        // The mouse over a WORN line shows that piece's own stats, "Worn now.", not a comparison.
        var worn = HoverTip.OnScreen(popup.WornLines["hat"].Row);
        Move(host, (int)(worn.X + 14), (int)(worn.Y + worn.Height / 2));
        Assert.Equal("Grand Plain Helm", popup.CompareLines[0]);
        Assert.Contains("Worn now.", popup.CompareLines);
        Assert.Contains("Death resist  +24%", popup.CompareLines);
        Move(host, 3, 3);

        // A click on the row (not on a board) picks it: the compare stays when the mouse leaves.
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, (int)(row.X + 14), (int)(row.Y + row.Height / 2)));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseDown, (int)(row.X + 14), (int)(row.Y + row.Height / 2), Button: MouseButton.Left));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseUp, (int)(row.X + 14), (int)(row.Y + row.Height / 2), Button: MouseButton.Left));
        Frame(host);
        Move(host, 3, 3);
        Assert.Equal("Grand Cinder Helm", popup.CompareLines[0]);                     // picked, so still shown with the mouse away
        Assert.Contains("Health  0 to 180  (+180)", popup.CompareLines);
    });

    // ---- the backpack: sell ----

    [Fact]
    public void Gear_Sell_Pays30PercentOfTheValue_AfterTheQuestion() => Quiet(() =>
    {
        // Formula A: Cinder Stick is level 50 and common: (8 + 3 x 50) x 1.2 = 189.6, 190; 30% of that is 57 (being school gear costs nothing more since N-q21). The circlet is level 45: (8 + 3 x 45) x 1.2 = 171.6, 172; 30% is 51.6, 52.
        var (popup, _) = OpenGear(Geared(CinderStick, Circlet));
        var changed = new List<RogueRun>();
        popup.RunChanged += changed.Add;
        Sketch.Answer = _ => false;                                                   // "Keep it"
        popup.Sell(CinderStick);
        Assert.Equal(240, popup.Run.Gold);
        Assert.Equal(new[] { CinderStick, Circlet }, popup.Run.GearBag);              // CONTROL: said no, nothing sold
        Assert.Empty(changed);
        Sketch.Answer = _ => true;
        Assert.Equal("Sell 57", popup.SellButton(CinderStick)!.Text);
        popup.Sell(CinderStick);
        Assert.Equal(240 + 57, popup.Run.Gold);
        Assert.Equal(new[] { Circlet }, popup.Run.GearBag);
        Assert.Equal("You sold Grand Cinder Stick for 57 gold.", popup.GearNote);
        popup.Sell(Circlet);
        Assert.Equal(240 + 57 + 52, popup.Run.Gold);
        Assert.Empty(popup.Run.GearBag);
        Assert.Equal(2, changed.Count);
        popup.Sell(PlainHelm);                                                        // CONTROL: a worn piece is not in the bag; it can not be sold from there
        Assert.Equal(240 + 57 + 52, popup.Run.Gold);
        Assert.Contains(PlainHelm, popup.Run.GearWorn);
    });

    [Fact]
    public void Gear_Sell_OnTheMap_AsksOnAParchment_AndSellsOnlyWhenTheAnswerIsYes()
    {
        // No Quiet: the question is raised on the page as the toolkit does it (the answer comes later, by a click), so what is tested is the callback, not the hook.
        Sketch.Answer = null;
        var map = new RunMapPage(Geared(CinderStick), PlaySpeed.Normal, Pack);
        var changed = new List<RogueRun>();
        map.RunChanged += changed.Add;
        var host = Mount(map);
        map.OpenBackpack();
        Frame(host);
        var popup = map.Popup!;
        Click(host, popup.SellButton(CinderStick)!);                                  // the Sell board of the bag line
        Frame(host);
        var ask = All<ActionButton>(map).Single(b => b.Text == "Sell");               // the parchment's own yes board
        Assert.Contains("Sell Grand Cinder Stick for 57 gold?", Words(map));
        Assert.Equal(240, popup.Run.Gold);                                            // nothing is sold before the answer
        Click(host, All<ActionButton>(map).Single(b => b.Text == "Keep it"));
        Frame(host);
        Assert.Equal(240, popup.Run.Gold);                                            // CONTROL: "Keep it" sells nothing, and the parchment is gone
        Assert.DoesNotContain("Sell Grand Cinder Stick for", Words(map));
        Assert.Empty(changed);

        Click(host, popup.SellButton(CinderStick)!);
        Frame(host);
        Click(host, All<ActionButton>(map).Single(b => b.Text == "Sell"));
        Frame(host);
        Assert.Equal(240 + 57, popup.Run.Gold);
        Assert.Empty(popup.Run.GearBag);
        Assert.Single(changed);                                                       // the page was told, with the run as it now stands
        Assert.Equal(240 + 57, changed[0].Gold);
        Assert.NotNull(ask);
        Assert.Contains($"Health {changed[0].Health} of {RunGear.MaxHealth(changed[0])}", Words(map).Replace(",", ""), StringComparison.OrdinalIgnoreCase);      // and the side board of the map was drawn again from it
    }

    [Fact]
    public void Gear_Tab_FitsAtThreeSizes_WithTheFigureTheWornPiecesAndTheBagInsideTheBoard() => Quiet(() =>
    {
        foreach (var (w, h) in new[] { (1280, 720), (1920, 1080), (2560, 1040) })
        {
            var (popup, host) = OpenGear(Geared(CinderHelm, CinderStick, Circlet), w, h);
            popup.Select(CinderStick);
            Frame(host, w, h);
            if (Seen.New)
            {
                Seen.EverythingHasItsRoom(popup, w, h, "the gear");
                Assert.Equal((8, 3), (popup.WornLines.Count, popup.BagLines.Count));
                Assert.Contains(Seen.Drawn(popup), d => d.Name.StartsWith("wizard.fire.", StringComparison.Ordinal) && d.How.Wear is { Length: > 0 });
                var bagList = HoverTip.OnScreen(All<ScrollViewer>(popup).First());
                Assert.All(popup.BagLines.Values, l => Assert.True(Inside(bagList, HoverTip.OnScreen(l.Row)), $"{w}x{h}: {HoverTip.OnScreen(l.Row)} outside the list {bagList}"));
                Assert.All(popup.WornLines.Values, l => Assert.True(HoverTip.OnScreen(l.Row).Intersect(bagList).IsEmpty, $"{w}x{h}: a worn piece is under the bag"));
                continue;
            }
            var board = HoverTip.OnScreen(popup.Child!);
            Assert.True(board.Left >= 0 && board.Right <= w && board.Top >= 0 && board.Bottom <= h, $"{w}x{h}: board {board}");
            var figure = HoverTip.OnScreen(popup.Figure!);
            var rows = popup.WornLines.Values.Select(l => HoverTip.OnScreen(l.Row)).ToArray();
            var bag = popup.BagLines.Values.Select(l => HoverTip.OnScreen(l.Row)).ToArray();
            Assert.Equal(8, rows.Length);
            Assert.Equal(3, bag.Length);
            Assert.All(rows.Concat(bag).Append(figure), r => Assert.True(Inside(board, r), $"{w}x{h}: {r} outside the board {board}"));
            Assert.All(rows, r => Assert.False(!r.Intersect(figure).IsEmpty || bag.Any(b => !b.Intersect(r).IsEmpty), $"{w}x{h}: the worn lines overlap the figure or the bag"));
            // The words of the compare are inside the board too, and the board is not wider than 1120 (as the WPF one) nor narrower than the window leaves room for.
            Assert.All(All<TextBlock>(popup).Where(t => t.RenderBounds.Width > 0), t => Assert.True(Inside(board, HoverTip.OnScreen(t)), $"{w}x{h}: '{t.Text}' is outside the board"));
            Assert.InRange(board.Width, Math.Min(1120, w - 48) - 1, 1121);
        }
    });

    [Fact]
    public void Gear_ALongBag_Scrolls_AndKeepsEveryRowInsideTheBoard() => Quiet(() =>
    {
        var long6 = new[] { CinderHelm, CinderStick, Circlet, PlainStick, "gear.grand-plain-duster", "gear.grand-plain-wellies" };
        var (popup, host) = OpenGear(Geared(long6));
        Assert.Equal(long6.Length, popup.BagLines.Count);
        if (Seen.New)
        {
            Seen.EverythingHasItsRoom(popup, W, H, "a long bag");          // the list itself stays on the page
            var list = All<ScrollViewer>(popup).First();
            Assert.True(HoverTip.OnScreen(list).Bottom <= H, $"the list ends at {HoverTip.OnScreen(list).Bottom:0}");
            Assert.True(HoverTip.OnScreen(popup.BagLines[long6[^1]].Row).Bottom > HoverTip.OnScreen(list).Bottom, "the list is shorter than its rows, so it scrolls");
            Seen.Reach(popup.BagLines[long6[^1]].Row);
            Frame(host);
            Assert.True(Inside(HoverTip.OnScreen(list), HoverTip.OnScreen(popup.BagLines[long6[^1]].Row)), "the last row can be reached");
            return;
        }
        var board = HoverTip.OnScreen(popup.Child!);
        Assert.True(board.Bottom <= H, $"board {board}");                              // six rows do not make the board taller than the window: the list scrolls
        var scroll = All<ScrollViewer>(popup).First();                               // the bag; the compare panel under it has its own
        Assert.True(scroll.Height < 6 * 39, "the list is shorter than its rows, so it scrolls");
        Assert.Equal(4 * 39, scroll.Height);
        Frame(host);
        // CONTROL: with three pieces the list is as high as its rows and has nothing to scroll.
        var (few, _) = OpenGear(Geared(CinderHelm, CinderStick, Circlet));
        Assert.Equal(3 * 39, All<ScrollViewer>(few).First().Height);
    });

    // ---- the deck editor's bottom row ----

    private static DeckGear Hold(Func<RogueRun> read, Action<RogueRun> write) =>
        new(() => RunGear.Limits(read(), Pack), () => RunGear.ItemCardSources(read(), Pack), (piece, card) => write(RunGear.SwitchItemCard(read(), Pack, piece, card)),
            IsOff: (piece, card) => RunGear.IsItemCardOff(read(), piece, card));

    [Fact]
    public void DeckEditor_ItemCardRow_ListsTheWornGearsCards_ClickSwitchesTheCardOffButThePieceStaysOn_AndTheDeckSizeIgnoresThem() => Quiet(() =>
    {
        var current = Geared();
        var deck = current.Deck!;
        var editor = new DeckEditor(Pack, deck, 50, Runs.DeckPool(current, deck), _ => { }, schoolLocked: true, gear: Hold(() => current, r => current = r));
        var host = Mount(editor);

        // The start set: the wand brings Moral Thump x5 (item-only: 0 pips, 110 damage), the amulet Story Time x1 and Epic Stampede x1 (the file): three tiles, seven cards, none of them in the deck.
        Assert.Equal(7, editor.ItemTiles.Sum(t => t.Copies));
        Assert.Equal(new[] { "item.myth.moral-thump", "item.myth.story-time", "item.myth.epic-stampede" }, editor.ItemTiles.Select(t => t.Spell.Id));
        Assert.All(editor.ItemTiles.Select(t => t.Spell.Id), id => Assert.NotNull(editor.ItemTileOf(id)));
        int inDeck = DeckRules.Count(deck, false);
        string size = $"{inDeck} of {DeckRules.MaxCards} cards";
        Assert.Equal(size, editor.CountText);                                         // the size counts the deck's own cards only: 7 more did not move it
        Assert.StartsWith("Item cards from your gear (7)", editor.ItemsHead);

        // U11: the head says what a click does now (the old words "take off the piece that brings it" are gone).
        Assert.EndsWith("Click one to take it out of the deck (the gear stays on); click it again to put it back.", editor.ItemsHead);
        Assert.DoesNotContain("take off the piece", editor.ItemsHead);
        var worn = current.GearWorn.ToArray();
        int maxHealth = RunGear.MaxHealth(current);

        // A click on an item card switches THAT card out of the deck: its 5 copies leave the count, the tile stays (dimmed, so it can come back), and the piece that brings it STAYS WORN.
        Click(host, editor.ItemTileOf("item.myth.moral-thump")!);
        Assert.Equal(worn, current.GearWorn);
        Assert.Contains(PlainStick, current.GearWorn);                    // today's code took the stick off: this is what U11 changes
        Assert.DoesNotContain(PlainStick, current.GearBag);
        Assert.Equal(maxHealth, RunGear.MaxHealth(current));
        Assert.Equal(new[] { RunGear.ItemKey(PlainStick, "item.myth.moral-thump") }, current.ItemCardsOff);
        Frame(host);
        Assert.Equal(7, editor.ItemTiles.Sum(t => t.Copies));            // the row still lists all three tiles...
        Assert.Equal(2, RunGear.ItemCards(current, Pack).Sum(c => c.Copies));      // ...but only 2 cards are in the deck now
        Assert.StartsWith("Item cards from your gear (2)", editor.ItemsHead);
        bool Out(string id) => Seen.New ? Seen.Said(editor.ItemTileOf(id)).Split('\n').Contains("Out") : editor.ItemTileOf(id)!.Opacity == 0.45;
        Assert.True(Out("item.myth.moral-thump"));
        Assert.False(Out("item.myth.story-time"));        // CONTROL: another tile is untouched
        Assert.Same(deck, editor.Deck);
        Assert.Equal(inDeck, DeckRules.Count(editor.Deck, false));
        Assert.Equal(size, editor.CountText);

        // A second click puts it back.
        Click(host, editor.ItemTileOf("item.myth.moral-thump")!);
        Assert.Empty(current.ItemCardsOff);
        Frame(host);
        Assert.StartsWith("Item cards from your gear (7)", editor.ItemsHead);
        Assert.False(Out("item.myth.moral-thump"));
    });

    [Fact]
    public void DeckEditor_UsesTheLimitsOfTheWornDeckPiece_AndNoGearLeavesTodaysLimits() => Quiet(() =>
    {
        var one = Pack.Spells.Where(s => s.GoesInDecks && s.Level == 1 && s.SchoolId == "fire").Take(2).ToArray();
        var tiny = new Deck("t", "Tiny", "fire", new[] { new DeckCard(one[0].Id, 2) });
        var pool = one.ToDictionary(s => s.Id, _ => 4);
        // A deck that may hold 2 cards: it holds 2, so a third is refused and says why.
        var small = new DeckGear(() => new DeckLimits(2, 4, 6, 25), () => Array.Empty<(Spell, int, Gear)>(), (_, _) => { });
        var editor = new DeckEditor(Pack, tiny, 50, pool, _ => { }, schoolLocked: true, gear: small);
        Mount(editor);
        editor.Click(one[1]);
        Assert.Equal(2, DeckRules.Count(editor.Deck, false));
        Assert.Equal("The deck is full with 2 cards.", editor.Hint);
        Assert.Equal("2 of 2 cards", editor.CountText);
        // CONTROL: the same deck with today's limits takes the third card.
        var plain = new DeckEditor(Pack, tiny, 50, pool, _ => { }, schoolLocked: true, gear: new DeckGear(() => DeckLimits.Standard, () => Array.Empty<(Spell, int, Gear)>(), (_, _) => { }));
        Mount(plain);
        plain.Click(one[1]);
        Assert.Equal(3, DeckRules.Count(plain.Deck, false));
        // And the editor of a deck with no gear (the draft's, the player's own) has no bottom row at all.
        var none = new DeckEditor(Pack, tiny, 50, pool, _ => { }, schoolLocked: true);
        Mount(none);
        Assert.False(none.HasItemRow);
        Assert.True(editor.HasItemRow);
        Assert.Equal("", none.ItemsHead);
    });

    [Fact]
    public void DeckEditor_ItemCardRow_FitsAtThreeSizes_AndStaysBelowTheCardsAndTheList() => Quiet(() =>
    {
        foreach (var (w, h) in new[] { (1280, 720), (1920, 1080), (2560, 1040) })
        {
            var current = Geared();
            var deck = current.Deck!;
            var editor = new DeckEditor(Pack, deck, 50, Runs.DeckPool(current, deck), _ => { }, schoolLocked: true, gear: Hold(() => current, r => current = r));
            Mount(editor, w, h);
            var tiles = editor.ItemTiles.Select(t => HoverTip.OnScreen(editor.ItemTileOf(t.Spell.Id)!)).ToArray();
            Assert.Equal(3, tiles.Length);
            Assert.All(tiles, t => Assert.True(t.Left >= 0 && t.Right <= w && t.Top >= 0 && t.Bottom <= h, $"{w}x{h}: tile {t} is outside the window"));
            var cards = HoverTip.OnScreen(editor.Browser);
            Assert.All(tiles, t => Assert.True(Seen.New ? t.Right <= cards.Left : t.Top >= cards.Bottom - 0.5, $"{w}x{h}: the item row {t} overlaps the cards {cards}"));
            for (int i = 0; i < tiles.Length; i++)
                for (int j = i + 1; j < tiles.Length; j++)
                    Assert.True(tiles[i].Intersect(tiles[j]).IsEmpty, $"{w}x{h}: item tiles {i} and {j} overlap");
        }
    });

    // ---- the wizard in gear ----

    /// <summary>Playtest of 0.8.4.4, bug 6: a friend stands there in their own gear, not bare.</summary>
    [Fact]
    public void Duel_EveryPersonsWizardWearsTheirOwnGear()
    {
        const string stick = "gear.grand-cinder-stick";
        var me = Runs.New(7, "fire", 2, Pack);
        var friend = Runs.New(8, "ice", 2, Pack) with { GearWorn = new[] { stick } };
        var node = new MapNode(40, 5, 2, EventKind.Duel, 50, Array.Empty<int>());
        using var session = DuelSession.Start(Pack, RunCoop.CoopDuel(new[] { new CoopPlayer(me, "RoosterCat"), new CoopPlayer(friend, "Ben") }, node, Pack));
        var duel = new DuelScreen();
        duel.Begin(session, PlaySpeed.Instant);
        Assert.Equal(8, duel.Circle.FigureOf(new Seat(0, 0)).Wearing!.Count);
        Assert.Equal(new[] { Pack.GearById(stick).Look }, duel.Circle.FigureOf(new Seat(0, 1)).Wearing);
        Assert.All(session.View.Wizards.Where(w => w.Seat.Team == 1), w => Assert.Empty(duel.Circle.FigureOf(w.Seat).Wearing!));       // CONTROL
        duel.Stop();
    }

    private static byte[] Draw(IReadOnlyList<string>? wearing, string school = "fire", Pose pose = Pose.Stand)
    {
        const int w = 200, h = 320;
        var fig = new WizardFigure { Width = w, Height = h };
        fig.Set(school, Palette.SchoolColour(school), Facing.Away, pose);
        fig.Wearing = wearing;
        var root = new Canvas { Width = w, Height = h };
        root.Children.Add(fig);
        return FigureSheet.Render(root, w, h);
    }

    [Fact]
    public void Figure_DrawsTheHatRobeBootsAndWand_AndTheOtherFourSlotsChangeNothing()
    {
        var bare = Draw(null);
        string other = Seen.New ? "ice" : "fire";             // the fire wizard of the new look has the fire things as its own
        foreach (string look in new[] { $"gear.hat.{other}", $"gear.robe.{other}", $"gear.boots.{other}", $"gear.wand.{other}", "gear.hat.universal" })
            Assert.False(bare.SequenceEqual(Draw(new[] { look })), $"{look} changes the picture");
        // The slots that do not show: athame, amulet, ring and deck draw nothing (a piece of them has no place on the figure).
        Assert.True(bare.SequenceEqual(Draw(new[] { "gear.athame.fire", "gear.amulet.fire", "gear.ring.fire", "gear.deck.fire" })));
        // CONTROL: a look with no drawing changes nothing either, two schools' hats are not the same hat, and taking the gear off gives the bare figure back (the drawing is kept by what is worn).
        Assert.True(bare.SequenceEqual(Draw(new[] { "gear.hat.nonexistent" })));
        Assert.False(Draw(new[] { "gear.hat.fire" }).SequenceEqual(Draw(new[] { "gear.hat.fire" }, school: "ice")));      // the school's colour
        Assert.False(Draw(new[] { "gear.hat.fire" }).SequenceEqual(Draw(new[] { "gear.hat.ice" })));
        Assert.True(bare.SequenceEqual(Draw(Array.Empty<string>())));
        // In every pose: a worn hat changes the figure hit, cast and down too.
        foreach (var pose in new[] { Pose.Cast, Pose.Hit, Pose.Down })
            Assert.False(Draw(null, pose: pose).SequenceEqual(Draw(new[] { $"gear.hat.{other}", $"gear.robe.{other}", $"gear.boots.{other}" }, pose: pose)), pose.ToString());
    }

    [Fact]
    public void Figure_AWornPieceReplacesTheFiguresOwn_NotDrawnOnTopOfIt()
    {
        // The hat of the figure is the school's own (a red cone for fire); the worn Fire hat is another drawing. If the worn one were drawn on top of the figure's own, the pixels the own hat
        // covers and the worn one does not would stay painted: the two pictures below would then share every pixel the bare hat painted that the worn hat leaves open. They must not.
        var bare = Draw(null);
        var hat = Draw(new[] { "gear.hat.universal" });
        int differ = 0;
        for (int i = 0; i < bare.Length; i += 4) if (bare[i] != hat[i] || bare[i + 1] != hat[i + 1] || bare[i + 2] != hat[i + 2]) differ++;
        Assert.True(differ > 400, $"{differ} pixels differ");
        // The same worn hat is the same picture whatever else is worn on the other slots that do not show.
        Assert.True(hat.SequenceEqual(Draw(new[] { "gear.hat.universal", "gear.ring.fire" })));
        // The first piece of a slot is the one drawn (two hats: the first wins), and the order of the slots in the list does not matter.
        Assert.True(Draw(new[] { "gear.hat.fire", "gear.hat.ice" }).SequenceEqual(Draw(new[] { "gear.hat.fire" })));
        Assert.True(Draw(new[] { "gear.hat.fire", "gear.wand.ice" }).SequenceEqual(Draw(new[] { "gear.wand.ice", "gear.hat.fire" })));
    }

    [Fact]
    public void Figure_EveryLookOfAVisibleSlotInTheCardFileHasADoodle()
    {
        var looks = Pack.Gear.Where(g => g.Slot is "hat" or "robe" or "boots" or "wand").Select(g => g.Look).Distinct().ToArray();
        Assert.Equal(32, looks.Length);                                               // four slots, seven schools and the universal ones
        Assert.All(looks, look => Assert.True(DoodleRender.Has(look), look));
    }

    // ---- the pages of an event ----

    private static MapNode Node(EventKind kind, int level = 12) => new(40, 5, 2, kind, level, Array.Empty<int>());

    private static RogueRun Wizard(int gold) => Runs.New(3, "fire", 1) with { Level = 12, Gold = gold };

    private static int PriceOf(Gear piece) => (int)Math.Round((8m + 3m * piece.Level) * 1.2m * (piece.SchoolOnly ? 1.3m : 1m), MidpointRounding.AwayFromZero);

    [Fact]
    public void Bazaar_ShowsTwoRowsOfFourPiecesOfGear_BuyingTakesTheGoldAndFillsTheBag_SellingPays30Percent() => Quiet(() =>
    {
        var page = new RunEventPage(Wizard(1000), Node(EventKind.Bazaar), Pack) { EquipNewGear = false };      // U38: this test is the bag path (Equip off); the Equip-on path has its own tests
        var host = Mount(page);
        Assert.Equal(8, page.Stock.Gear.Count);                                       // E4b (was "user: 6 pieces"): two rows of 4; no file, so no discount pieces
        Assert.Equal(8, page.GearTiles.Count);
        Assert.Equal(new[] { "Row1", "Row2" }, page.GearRows.Keys.Order());
        Assert.All(page.Stock.Gear, id => Assert.NotNull(page.Button($"BazaarBuyGear_{id}")));

        string id = page.Stock.Gear[0];
        var piece = Pack.GearById(id);
        int price = PriceOf(piece);                                                    // formula A, (8 + 3 x level) x 1.2, x 1.3 for school gear: 46 or 59 at level 10
        Assert.Contains(price, new[] { 46, 59 });
        Assert.Equal($"Buy {price}", page.Button($"BazaarBuy" + $"Gear_{id}")!.Text);
        Click(host, page.Button($"BazaarBuyGear_{id}")!);                              // a real click on its Buy board
        Assert.Equal(1000 - price, page.Run.Gold);
        Assert.Equal(new[] { id }, page.Run.GearBag);
        Assert.Equal(7, page.Stock.Gear.Count);                                        // off the shelf
        Frame(host);
        Assert.Null(page.Button($"BazaarBuyGear_{id}"));
        Assert.DoesNotContain(id, page.GearTiles.Keys.Where(k => page.Stock.Gear.Contains(k)));
        Assert.Equal($"You bought {piece.Name}.", page.Note);

        // It is for sale again in the "Sell your gear" list, for 30% of its price: 14 of 46, 18 of 59.
        page.ChooseBazaarTab("Sell");
        Assert.NotNull(page.Button($"BazaarSellGear_{id}"));
        page.SellGear(id);
        Assert.Equal(1000 - price + (int)Math.Round(price * 0.3m, MidpointRounding.AwayFromZero), page.Run.Gold);
        Assert.Empty(page.Run.GearBag);
        page.SellGear(id);                                                             // CONTROL: nothing left to sell
        Assert.Equal(1000 - price + (int)Math.Round(price * 0.3m, MidpointRounding.AwayFromZero), page.Run.Gold);
    });

    [Fact]
    public void Bazaar_PoorPlayerCanNotBuyAPiece_AndTheBoardSaysWhy() => Quiet(() =>
    {
        var page = new RunEventPage(Wizard(0), Node(EventKind.Bazaar), Pack);
        Mount(page);
        string id = page.Stock.Gear[0];
        Assert.False(page.Button($"BazaarBuyGear_{id}")!.IsEnabled);
        page.BuyGear(id);
        Assert.Empty(page.Run.GearBag);
        Assert.Equal(0, page.Run.Gold);
        Assert.Contains("costs", page.Note);
        Assert.Equal(8, page.Stock.Gear.Count);                                        // E4b: nothing sold, still the two rows of 4
        Assert.True(page.Button("BazaarLeave")!.IsEnabled);                            // CONTROL: the leave board is not greyed, so the check can tell
    });

    [Fact]
    public void Bazaar_TheRerollAndLeaveBoardsStayAtTheTop_AboveTheShelvesAndTheGear() => Quiet(() =>
    {
        foreach (var (w, h) in new[] { (1280, 720), (1920, 1080), (2560, 1040) })
        {
            var page = new RunEventPage(Wizard(1000), Node(EventKind.Bazaar), Pack);
            Mount(page, w, h);
            var reroll = HoverTip.OnScreen(page.Button("BazaarReroll")!);
            var leave = HoverTip.OnScreen(page.Button("BazaarLeave")!);
            if (Seen.New)      // there they stand beside and under the goods, never in a list
            {
                Seen.EverythingHasItsRoom(page, w, h, "the bazaar");
                Assert.All(new[] { "BazaarReroll", "BazaarLeave" }, id => { for (var e = page.Button(id)!.Parent; e is not null; e = e.Parent) Assert.IsNotType<ScrollViewer>(e); });
                Assert.All(page.GearTiles.Values, t => Assert.True(HoverTip.OnScreen(t).Intersect(reroll).IsEmpty && HoverTip.OnScreen(t).Intersect(leave).IsEmpty, $"{w}x{h}: a board lies on the gear"));
                continue;
            }
            var firstTile = page.GearTiles.Values.Select(HoverTip.OnScreen).OrderBy(r => r.Top).First();
            Assert.True(reroll.Bottom <= h && leave.Bottom <= h, $"{w}x{h}: the boards {reroll} {leave} are off the window");        // never scrolled off
            Assert.True(reroll.Bottom <= firstTile.Top && leave.Bottom <= firstTile.Top, $"{w}x{h}: the boards are not above the gear {firstTile}");
        }
    });

    [Fact]
    public void Chest_ShowsTwoPieces_TakingOneGoesToTheBag_AndThereIsNoCardPickAfterIt() => Quiet(() =>
    {
        var page = new RunEventPage(Wizard(50), Node(EventKind.Treasure), Pack) { EquipNewGear = false };      // U38: this test is the bag path (Equip off); the Equip-on path has its own tests
        var host = Mount(page);
        Assert.Null(page.Chest);
        StepResult? step = null;
        page.Finished += s => step = s;
        Click(host, page.Button("ChestOpen")!);
        Frame(host);
        var picks = page.Chest!.GearPicks;
        Assert.Equal(2, picks.Count);                                                  // user: 1 of 2
        Assert.NotNull(page.Button("ChestGear_0"));
        Assert.NotNull(page.Button("ChestGear_1"));
        Assert.Equal(2, page.GearTiles.Count);
        Assert.Contains("The chest holds gear", Words(page));
        page.TakeChestGear("gear.not-offered");                                        // CONTROL: a piece that is not on offer is no way out
        Assert.Null(step);
        Click(host, page.Button("ChestGear_1")!);
        Assert.Equal(new[] { picks[1] }, step!.Run.GearBag);                           // only the one taken
        Assert.False(step.OffersReward);                                               // the gear IS the reward: no card pick follows
        Assert.Contains(40, step.Run.Done);
    });

    [Fact]
    public void Chest_TextPromisesOnlyTheCardPicksThatCome_AndTheHealBackReachesTheRun() => Quiet(() =>
    {
        // E10: the website's level-up settings reach the chest. A level 12 wizard holding 2264 XP gains 2571 at a level 12 chest: 2264 + 2571 = 4835 = 2255 (to 13) + 2580 (to 14), so levels 13 and 14 with nothing held.
        ContentPack WithLevelUps(string levelUps) => RunPools.Apply(Pack with { }, RunPools.Parse(
            "{\"format\":\"wizardsduel-roguelike-pools\",\"version\":1,\"spells\":{\"universal\":{},\"pools\":{}},\"bazaar\":{\"universal\":{},\"pools\":{},\"prices\":{}},\"gear\":{\"pools\":{}},\"levelUps\":" + levelUps + "}")!);
        var node = Node(EventKind.Treasure);
        var wizard = Wizard(50) with { Xp = 2264, Health = 300 };
        string ChestWords(ContentPack pack)
        {
            var page = new RunEventPage(wizard, node, pack);
            var host = Mount(page);
            Click(host, page.Button("ChestOpen")!);
            Frame(host);
            return Words(page);
        }
        var builtIn = ChestWords(Pack);
        Assert.Contains("You reach level 14: card picks come after the gear.", builtIn);
        Assert.Contains("You reach level 14: a card pick comes after the gear.", ChestWords(WithLevelUps("{\"rewardEvery\":2}")));
        Assert.Contains("You reach level 14: a card pick comes after the gear.", ChestWords(WithLevelUps("{\"rewardEvery\":13}")));
        var none = ChestWords(WithLevelUps("{\"rewardEvery\":5}"));
        Assert.Contains("You reach level 14.", none);
        Assert.DoesNotContain("card pick", none);
        Assert.DoesNotContain("a card pick comes", builtIn);

        StepResult? step = null;
        var healPage = new RunEventPage(wizard, node, WithLevelUps("{\"healPercent\":10}"));
        healPage.Finished += s => step = s;
        var healHost = Mount(healPage);
        Click(healHost, healPage.Button("ChestOpen")!);
        Frame(healHost);
        Click(healHost, healPage.Button("ChestGear_0")!);
        int ofThePiece = Pack.GearById(step!.Run.GearWorn[^1]).MaxHealth;      // the piece taken is worn at once, and its health comes with it
        int plainHealth = RunLevels.Gain(wizard, RunEvents.ChestXp(12)).Run.Health + ofThePiece;
        Assert.Equal(RunLevels.Gain(wizard, RunEvents.ChestXp(12), levelUps: new LevelUps(1, 10)).Run.Health + ofThePiece, step.Run.Health);
        Assert.True(step.Run.Health > plainHealth);
    });

    [Fact]
    public void Chest_GivesXp_AndALevelUpItReachesIsOfferedAfterTheGear() => Quiet(() =>
    {
        // E2/U8: a level 12 wizard (needs 2255) at a level 12 chest: 30% of the model fight total at 12 = 30% of round-5(3.8 x 2255 = 8569) = 30% of 8570 = 2571 XP. 2571 - 2255 = 316 held in level 13.
        var node = Node(EventKind.Treasure);
        var page = new RunEventPage(Wizard(50), node, Pack);
        var host = Mount(page);
        Assert.Contains("It also gives you 2571 XP", Words(page));
        StepResult? step = null;
        page.Finished += s => step = s;
        Click(host, page.Button("ChestOpen")!);
        Frame(host);
        Assert.Contains("You gain 2571 XP", Words(page));
        Assert.Contains("You reach level 13", Words(page));
        Click(host, page.Button("ChestGear_0")!);
        Assert.Equal((13, 316L), (step!.Run.Level, step.Run.Xp));
        Assert.Equal(new[] { 13 }, step.LevelsReached);                                // the gear step carries the level on (the control: it used to drop it)
        Assert.False(step.OffersReward);                                               // no card pick of its own ...
        var offers = RunRewards.For(node, step, Pack);                                 // ... but the level-up pick follows the gear, as in the window's AfterStep
        var pick = Assert.Single(offers);
        Assert.Equal(13, pick.ForLevel);
        Assert.NotEmpty(pick.Cards);

        // Below a level-up (a level 13 wizard needs 2580 > 2571): the XP is still gained, no level, no pick.
        var low = new RunEventPage(Wizard(50) with { Level = 13 }, node, Pack);
        var lowHost = Mount(low);
        StepResult? none = null;
        low.Finished += s => none = s;
        Click(lowHost, low.Button("ChestOpen")!);
        Frame(lowHost);
        Click(lowHost, low.Button("ChestGear_0")!);
        Assert.Equal((13, 2571L), (none!.Run.Level, none.Run.Xp));
        Assert.Empty(none.LevelsReached);
        Assert.Empty(RunRewards.For(node, none, Pack));
    });

    [Fact]
    public void Chest_BelowLevel5_IsEmpty_SaysSo_AndClosesWithContinue() => Quiet(() =>
    {
        var page = new RunEventPage(RunLevel4(), Node(EventKind.Treasure, level: 4), Pack);
        var host = Mount(page);
        StepResult? step = null;
        page.Finished += s => step = s;
        Click(host, page.Button("ChestOpen")!);
        Frame(host);
        Assert.Contains("The chest is empty", Words(page));                            // the gear file starts at level 5
        Assert.Null(page.Button("ChestGear_0"));
        Click(host, page.Button("EventContinue")!);
        Assert.Contains(40, step!.Run.Done);
        Assert.Empty(step.Run.GearBag);
    });

    private static RogueRun RunLevel4() => Runs.New(3, "fire", 1) with { Level = 4, Health = WizardLevels.Exact("fire", 4).Health - 100, Gold = 0 };

    [Fact]
    public void Dungeon_PrizeShowsTwoPicksOfThree_AndTheNodeEndsOnlyWhenBothAreTaken() => Quiet(() =>
    {
        var run = Wizard(50);
        var page = new RunEventPage(run, Node(EventKind.Dungeon), Pack) { EquipNewGear = false };      // U38: this test is the bag path (Equip off); the Equip-on path has its own tests
        var host = Mount(page);
        page.FightWanted += (_, _) => { };
        StepResult? step = null;
        page.Finished += s => step = s;
        for (int fight = 0; fight < 3; fight++)
        {
            Frame(host);
            Click(host, page.Button("EventFight")!);
            page.FightEnded(new StepResult(run, RunOver: false, OffersReward: true));
        }
        Frame(host);
        var gear = page.Prize!.GearPicks;
        Assert.Equal(2, gear.Count);                                                   // user: 2 picks
        Assert.All(gear, list => Assert.Equal(3, list.Count));                         // of 3 each
        Assert.Equal(6, page.GearTiles.Count);
        Assert.False(page.Button("EventTakePrize")!.IsEnabled);
        page.TakePrize();
        Assert.Null(step);                                                             // CONTROL: refused until a piece is taken from each list

        page.ChoosePack("ice");                                                        // a pack kind is chosen too (the pack-choice tests below look at that part)
        page.TakeDungeonGear(0, gear[0][1]);
        page.TakeDungeonGear(0, gear[0][0]);                                           // CONTROL: a second piece from the same list is refused
        Assert.Equal(gear[0][1], page.GearTaken[0]);
        Frame(host);
        Assert.False(page.Button("EventTakePrize")!.IsEnabled);                        // the second list is still open
        Assert.Equal("Taken", page.Button($"DungeonGear_0_{gear[0][1]}")!.Text);
        Assert.False(page.Button($"DungeonGear_0_{gear[0][0]}")!.IsEnabled);           // the others of a taken list are greyed
        page.TakeDungeonGear(1, gear[1][2]);
        Frame(host);
        Assert.True(page.Button("EventTakePrize")!.IsEnabled);
        Click(host, page.Button("EventTakePrize")!);
        Assert.Equal(new[] { gear[0][1], gear[1][2] }, step!.Run.GearBag);
    });

    // ---- the dungeon prize: a pack of the player's choice of kind (W-packs, user 2026-12-09) ----

    /// <summary>A dungeon page after its three fights (the player wins them all), mounted and drawn; <paramref name="step"/> is what the page finishes with.</summary>
    private static (RunEventPage Page, UiHost Host) ClearedDungeon(RogueRun run, StepResult?[] step)
    {
        var page = new RunEventPage(run, Node(EventKind.Dungeon, run.Level), Pack);
        var host = Mount(page);
        page.FightWanted += (_, _) => { };
        page.Finished += s => step[0] = s;
        for (int fight = 0; fight < 3; fight++)
        {
            Frame(host);
            Click(host, page.Button("EventFight")!);
            page.FightEnded(new StepResult(run, RunOver: false, OffersReward: true));
        }
        Frame(host);
        return (page, host);
    }

    [Fact]
    public void DungeonPrize_ShowsAButtonForEachKindOfPack_AndTakingNeedsAKindChosen_AndGivesThatKindsCards() => Quiet(() =>
    {
        var run = Geared();                                                            // a fire wizard of level 50
        var step = new StepResult?[1];
        var (page, host) = ClearedDungeon(run, step);
        var prize = page.Prize!;
        // [U26] The choice is Universal, the seven schools, and one seeded "other": eight kinds when the "other" is a school (already shown), nine when it is Enchant/Support.
        Assert.True(prize.Packs.Count is 8 or 9, $"offered {string.Join(",", prize.Packs.Select(p => p.Kind))}");
        Assert.Contains("universal", prize.Packs.Select(p => p.Kind));
        Assert.Equal(prize.Packs.Select(p => $"DungeonPack_{p.Kind}"), page.ButtonIds.Where(i => i.StartsWith("DungeonPack_", StringComparison.Ordinal)));
        Assert.Null(page.PackChosen);
        Assert.Single(All<CardControl>(page));                                         // before the choice only the school spell is shown

        // Both pieces of gear taken, no kind chosen: refused (the board is dimmed and TakePrize does nothing).
        for (int k = 0; k < prize.GearPicks.Count; k++) page.TakeDungeonGear(k, prize.GearPicks[k][0]);
        Frame(host);
        Assert.False(page.Button("EventTakePrize")!.IsEnabled);
        Assert.Equal("Pick a kind of pack first.", page.Button("EventTakePrize")!.ToolTip);
        page.TakePrize();
        Assert.Null(step[0]);

        // A fire wizard takes a MYTH pack by clicking its board: the preview is the 5 myth cards and the school spell, the board is the picked one.
        Click(host, page.Button("DungeonPack_myth")!);
        Frame(host);
        Assert.Equal("myth", page.PackChosen);
        Assert.True(page.Button("DungeonPack_myth")!.On());
        Assert.False(page.Button("DungeonPack_ice")!.On());
        var myth = prize.Packs.Single(p => p.Kind == "myth");
        Assert.Equal(6, All<CardControl>(page).Count);                                 // the school spell and the 5 cards of the kind
        Assert.All(myth.Cards, s => Assert.Equal("myth", s.SchoolId));
        Assert.True(page.Button("EventTakePrize")!.IsEnabled);

        // Nothing is in the run before the prize is taken: the page's run is the run it had, the page has not finished (a quit now loses nothing).
        Assert.Equal(run.Collection, page.Run.Collection);
        Assert.Null(step[0]);

        // Changing the mind is free until the prize is taken: death instead of myth.
        Click(host, page.Button("DungeonPack_death")!);
        Frame(host);
        Assert.Equal("death", page.PackChosen);
        var death = prize.Packs.Single(p => p.Kind == "death");
        Click(host, page.Button("EventTakePrize")!);
        var got = step[0]!.Run.Collection;
        Assert.All(prize.CardsFor("death"), s => Assert.True(got.ContainsKey(s.Id), s.Id));     // preview == taken
        Assert.All(myth.Cards.Where(s => !death.Cards.Contains(s) && !run.Collection.ContainsKey(s.Id)), s => Assert.False(got.ContainsKey(s.Id), s.Id));    // CONTROL: the other kind was not given
        Assert.False(step[0]!.OffersReward);
    });

    [Fact]
    public void DungeonPrize_BelowLevel50HasNoEnchantmentKind_AndAKindNotOfferedCanNotBeChosen() => Quiet(() =>
    {
        var run = Runs.New(3, "fire", 1) with { Level = 30 };
        var (page, _) = ClearedDungeon(run, new StepResult?[1]);
        var kinds = page.Prize!.Packs.Select(p => p.Kind).ToArray();
        Assert.DoesNotContain("enchant", kinds);                                       // MEASURED: the enchantment cards are level 50 ones, so Enchant is never offered below 50
        Assert.Null(page.Button("DungeonPack_enchant"));
        page.ChoosePack("enchant");
        Assert.Null(page.PackChosen);                                                  // CONTROL: a not-offered kind is refused...
        page.ChoosePack("sun");
        Assert.Null(page.PackChosen);                                                  // ...as is a made-up kind
        Assert.NotNull(page.Button("DungeonPack_fire"));                               // the player's own school (a school of their choice) is offered
        page.ChoosePack("fire");
        Assert.Equal("fire", page.PackChosen);
    });

    [Fact]
    public void EventPages_WithGear_FitTheWindowAtThreeSizes_NoTileOffTheSides() => Quiet(() =>
    {
        foreach (var (w, h) in new[] { (1280, 720), (1920, 1080), (2560, 1040) })
        {
            var chest = new RunEventPage(Wizard(50), Node(EventKind.Treasure), Pack);
            var host = Mount(chest, w, h);
            Click(host, chest.Button("ChestOpen")!);
            Frame(host, w, h);
            Assert.All(chest.GearTiles.Values.Select(HoverTip.OnScreen), t => Assert.True(t.Left >= 0 && t.Right <= w, $"{w}x{h}: chest tile {t}"));
            var bazaar = new RunEventPage(Wizard(1000), Node(EventKind.Bazaar), Pack);
            Mount(bazaar, w, h);
            Assert.All(bazaar.GearTiles.Values.Select(HoverTip.OnScreen), t => Assert.True(t.Left >= 0 && t.Right <= w, $"{w}x{h}: bazaar tile {t}"));
        }
    });

    // ---- what the pages say of health ----

    [Fact]
    public void TheHealthLineCountsTheHealthOfTheWornGear() => Quiet(() =>
    {
        var run = Geared();
        Assert.True(run.GearHealth > 0);                                               // the start set carries health
        Assert.Equal($"Level 50, health {run.Health} of {run.Health}, mana {RunGear.MaxMana(run, Pack)} of {RunGear.MaxMana(run, Pack)}, 240 gold", RunParts.Standing(run, Pack));       // a full wizard is full, not "of" the level's own maximum
        Assert.Equal(WizardLevels.Exact("fire", 50).Health + run.GearHealth, RunParts.MaxHealth(run));         // the level's own, and the gear's
        // CONTROL: a wizard with no gear has the level's own maximum.
        var bare = Runs.New(7, "fire", 1);
        Assert.Equal(WizardLevels.Exact("fire", bare.Level).Health, RunParts.MaxHealth(bare));
    });
}
