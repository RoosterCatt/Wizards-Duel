using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Tests;

/// <summary>The gear screens of a run (0.8.4.2, C7 W4): the backpack's Gear tab (wear, take off, compare, sell), the deck editor's item-card row, the gear on the wizard's figure, and the
/// bazaar, chest and dungeon picks. The screens only show what <see cref="RunGear"/>, <see cref="Bazaar"/> and <see cref="RunEvents"/> decide, so every number in a test is worked by hand
/// from <c>content/starter-pack.json</c> (the pieces are named in the comments) and not read back from the code under test. No real window is shown: every question is answered through
/// <see cref="Sketch.Answer"/> on the test's own STA thread.</summary>
public sealed class RunGearScreensTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    private const string PlainHelm = "gear.grand-plain-helm";           // hat, universal, level 50: resist death 24%
    private const string CinderHelm = "gear.grand-cinder-helm";         // hat, fire only, level 50: max health 180, fire critical rating 24
    private const string CinderStick = "gear.grand-cinder-stick";       // wand, fire only, level 50
    private const string PlainStick = "gear.grand-plain-stick";         // wand, universal, level 50: item card item.myth.moral-thump x5 (item-only)
    private const string Circlet = "gear.prized-plain-circlet";         // ring, universal, level 45: max health 176

    private static void Quiet(Action body) => Sta.Run(() =>
    {
        Sketch.Answer = _ => true;
        try { body(); }
        finally { Sketch.Answer = null; }
    });

    /// <summary>A fire wizard on floor 2: level 50, wearing the plain universal level 50 set, with these pieces in the bag and 240 gold.</summary>
    private static Run Geared(params string[] bag) => Runs.New(7, "fire", 2, Pack) with { GearBag = bag, Gold = 240 };

    private static ButtonBase Btn(FrameworkElement page, string id) => Sta.Descendants(page).OfType<ButtonBase>().Single(b => AutomationProperties.GetAutomationId(b) == id);

    private static void Click(FrameworkElement page, string id)
    {
        var b = Btn(page, id);
        Assert.True(b.IsEnabled, $"{id}: {b.ToolTip}");
        b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    private static void Tap(UIElement element) =>
        Sta.Tap(element, MouseButton.Left);

    private static FrameworkElement ById(FrameworkElement page, string id) => Sta.Descendants(page).OfType<FrameworkElement>().First(e => AutomationProperties.GetAutomationId(e) == id);

    private static bool Has(FrameworkElement page, string id) => Sta.Descendants(page).OfType<FrameworkElement>().Any(e => AutomationProperties.GetAutomationId(e) == id);

    private static string Said(FrameworkElement page, string id) => AutomationProperties.GetName(ById(page, id));

    private static BackpackPopup OpenGear(Run run, double width = 1280, double height = 720)
    {
        var popup = new BackpackPopup(run, PlaySpeed.Normal, BackpackPopup.Tab.Gear, Pack);
        Sta.Layout(popup, width, height);
        return popup;
    }

    // ---- the backpack: wear and compare ----

    [Fact]
    public void Gear_Wear_SwapsTheWornSlot_TheCompareShowsEachStatChange_AndTheRunKeepsIt() => Quiet(() =>
    {
        var run = Geared(CinderHelm);
        var popup = OpenGear(run);
        var changed = new List<Run>();
        popup.RunChanged += changed.Add;
        Assert.Equal("Hat: Grand Plain Helm", Sta.Worn(popup, "hat"));
        Assert.Equal(8, Sta.Descendants(popup).OfType<FrameworkElement>().Count(e => AutomationProperties.GetAutomationId(e).StartsWith("GearWorn_", StringComparison.Ordinal)));   // one line a slot

        // The compare: Plain Helm gives death resist 24%; Cinder Helm gives health 180 and fire critical rating 24 (the file). In the order of the listing: health, critical, resist.
        popup.Select(CinderHelm);
        Sta.Layout(popup, 1280, 720);
        var lines = (ArcanaDuel.Art.NewLook.On ? Sta.Words(popup).ToArray() : popup.CompareLines).ToList();
        if (ArcanaDuel.Art.NewLook.On)
            foreach (var (what, change) in new[] { ("Health", "0 to 180"), ("Fire critical rating", "0 to 24"), ("Death resist", "24% to 0%") })
                Assert.Contains(change, lines.Skip(1 + lines.LastIndexOf(what)).Take(1));          // its change stands right behind its name
        else ShowsThem();
        void ShowsThem()
        {
        int health = lines.IndexOf("Health  0 to 180  (+180)"), crit = lines.IndexOf("Fire critical rating  0 to 24  (+24)"), resist = lines.IndexOf("Death resist  24% to 0%  (−24%)");
        Assert.True(health >= 0 && crit > health && resist > crit, string.Join(" | ", lines));
        }

        Click(popup, $"GearEquip_{CinderHelm}");
        Assert.Contains(CinderHelm, popup.Run.GearWorn);
        Assert.DoesNotContain(PlainHelm, popup.Run.GearWorn);
        Assert.Equal(new[] { PlainHelm }, popup.Run.GearBag);                       // the old hat went into the bag
        Assert.Equal(run.GearHealth + 180, popup.Run.GearHealth);                   // +180 maximum health
        Assert.Equal(run.Health + 180, popup.Run.Health);                           // and the wizard is as hurt as before: full stays full
        Sta.Layout(popup, 1280, 720);
        Assert.Equal("Hat: Grand Cinder Helm", Sta.Worn(popup, "hat"));
        Assert.Single(changed);                                                      // the window is told once, with the run as it now stands
        Assert.Same(popup.Run, changed[0]);

        // CONTROL: wearing the old hat again undoes every number.
        popup.Equip(PlainHelm);
        Sta.Layout(popup, 1280, 720);
        Assert.Equal(run.GearHealth, popup.Run.GearHealth);
        Assert.Equal("Hat: Grand Plain Helm", Sta.Worn(popup, "hat"));
    });

    [Fact]
    public void Gear_APieceAboveTheWizardsLevel_CanNotBeWorn_AndTheButtonSaysWhy() => Quiet(() =>
    {
        var run = Geared(CinderHelm) with { Level = 40 };                          // the helm asks for level 50
        var popup = OpenGear(run);
        var button = Btn(popup, $"GearEquip_{CinderHelm}");
        Assert.False(button.IsEnabled);
        Assert.Contains("can not wear", (string)button.ToolTip);
        popup.Equip(CinderHelm);                                                     // CONTROL: asked anyway, nothing moves
        Assert.Equal(run.GearWorn, popup.Run.GearWorn);
        Assert.Equal(run.GearBag, popup.Run.GearBag);
        Assert.Contains("can not wear", popup.GearNote);
        // The same wizard at level 50 may.
        var may = OpenGear(run with { Level = 50 });
        Assert.True(Btn(may, $"GearEquip_{CinderHelm}").IsEnabled);
    });

    [Fact]
    public void Gear_TakeOff_PutsThePieceInTheBag_AndTheHealthItGaveGoesWithIt() => Quiet(() =>
    {
        var run = Geared(Circlet);
        var popup = OpenGear(run);
        // The set's health is 520 (the file: 260 from the ring, Grand Plain Washer, and 260 from the rest). The circlet (+176) takes the ring's place: 520 - 260 + 176 = 436;
        // taking it off leaves the rest, 260, and the washer is not worn again.
        Assert.Equal(520, run.GearHealth);
        popup.Equip(Circlet);
        Assert.Equal(436, popup.Run.GearHealth);
        Sta.Layout(popup, 1280, 720);
        Assert.Equal("Ring: Prized Plain Circlet", Sta.Worn(popup, "ring"));
        Click(popup, "GearTakeOff_ring");
        Assert.Equal(260, popup.Run.GearHealth);
        Sta.Layout(popup, 1280, 720);
        Assert.Equal("Ring: nothing", Sta.Worn(popup, "ring"));
        Assert.Contains(Circlet, popup.Run.GearBag);
        Assert.False(Has(popup, "GearTakeOff_ring"));                                // CONTROL: nothing worn there, nothing to take off
    });

    // ---- the backpack: sell ----

    [Fact]
    public void Gear_Sell_Pays30PercentOfTheValue_AfterTheQuestion() => Quiet(() =>
    {
        // Formula A: Cinder Stick is level 50 and common: (8 + 3 x 50) x 1.2 = 189.6, 190; 30% of that is 57 (being school gear costs nothing more since N-q21). The circlet is level 45: (8 + 3 x 45) x 1.2 = 171.6, 172; 30% is 51.6, 52.
        var popup = OpenGear(Geared(CinderStick, Circlet));
        var changed = new List<Run>();
        popup.RunChanged += changed.Add;
        Sketch.Answer = _ => false;                                                  // "Keep it"
        popup.Sell(CinderStick);
        Assert.Equal(240, popup.Run.Gold);
        Assert.Equal(new[] { CinderStick, Circlet }, popup.Run.GearBag);             // CONTROL: said no, nothing sold
        Assert.Empty(changed);
        Sketch.Answer = _ => true;
        popup.Sell(CinderStick);
        Assert.Equal(240 + 57, popup.Run.Gold);
        Assert.Equal(new[] { Circlet }, popup.Run.GearBag);
        Assert.Equal("You sold Grand Cinder Stick for 57 gold.", popup.GearNote);
        popup.Sell(Circlet);
        Assert.Equal(240 + 57 + 52, popup.Run.Gold);
        Assert.Empty(popup.Run.GearBag);
        Assert.Equal(2, changed.Count);
        popup.Sell(PlainHelm);                                                       // CONTROL: a worn piece is not in the bag; it can not be sold from there
        Assert.Equal(240 + 57 + 52, popup.Run.Gold);
        Assert.Contains(PlainHelm, popup.Run.GearWorn);
    });

    [Fact]
    public void Gear_Tab_FitsAtThreeSizes_WithTheFigureTheWornPiecesAndTheBagInsideTheBoard() => Quiet(() =>
    {
        foreach (var (w, h) in new[] { (1280, 720), (1920, 1080), (2560, 1040) })
        {
            var popup = OpenGear(Geared(CinderHelm, CinderStick, Circlet), w, h);
            popup.Select(CinderStick);
            Sta.Layout(popup, w, h);
            Rect Box(FrameworkElement e) => e.TransformToAncestor(popup).TransformBounds(new Rect(e.RenderSize));
            var board = ArcanaDuel.Art.NewLook.On ? new Rect(0, 0, w, h) : Box(Sta.Descendants(popup).OfType<StickerBorder>().First());
            Assert.True(board.Left >= 0 && board.Right <= w && board.Top >= 0 && board.Bottom <= h, $"{w}x{h}: board {board}");
            var figure = ArcanaDuel.Art.NewLook.On ? Rect.Empty : Box(ById(popup, "GearWizard"));          // there the wizard is painted on the page itself
            var rows = Sta.Descendants(popup).OfType<FrameworkElement>().Where(e => AutomationProperties.GetAutomationId(e).StartsWith("GearWorn_", StringComparison.Ordinal)).Select(Box).ToArray();
            var bag = Sta.Descendants(popup).OfType<FrameworkElement>().Where(e => AutomationProperties.GetAutomationId(e).StartsWith("GearBag_", StringComparison.Ordinal)).Select(Box).ToArray();
            Assert.Equal(8, rows.Length);
            Assert.Equal(3, bag.Length);
            Assert.All(rows.Concat(bag).Concat(figure.IsEmpty ? Array.Empty<Rect>() : new[] { figure }), r => Assert.True(board.Contains(r), $"{w}x{h}: {r} outside the board {board}"));
            Assert.All(rows, r => Assert.False(r.IntersectsWith(figure) || bag.Any(b => b.IntersectsWith(r)), $"{w}x{h}: the worn lines overlap the figure or the bag"));
        }
    });

    // ---- the deck editor's bottom row ----

    private static DeckGear Hold(Func<Run> read, Action<Run> write) =>
        new(() => RunGear.Limits(read(), Pack), () => RunGear.ItemCardSources(read(), Pack), (piece, card) => write(RunGear.SwitchItemCard(read(), Pack, piece, card)),
            IsOff: (piece, card) => RunGear.IsItemCardOff(read(), piece, card));

    [Fact]
    public void DeckEditor_ItemCardRow_ListsTheWornGearsCards_ClickSwitchesTheCardOffButThePieceStaysOn_AndTheDeckSizeIgnoresThem() => Quiet(() =>
    {
        var current = Geared();
        var deck = current.Deck!;
        var editor = new DeckEditor(Pack, deck, 50, Runs.DeckPool(current, deck), _ => { }, schoolLocked: true, gear: Hold(() => current, r => current = r));
        Sta.Layout(editor, 1280, 720);

        // The start set: the wand brings Moral Thump x5 (item-only: 0 pips, 110 damage), the amulet Story Time x1 and Epic Stampede x1 (the file): three tiles, seven cards, none of them in the deck.
        Assert.Equal(7, editor.ItemTiles.Sum(t => t.Copies));
        Assert.Equal(new[] { "item.myth.moral-thump", "item.myth.story-time", "item.myth.epic-stampede" }, editor.ItemTiles.Select(t => t.Spell.Id));
        Assert.All(editor.ItemTiles.Select(t => t.Spell.Id), id => Assert.True(Has(editor, $"ItemCard_{id}"), id));
        int inDeck = DeckRules.Count(deck, false);
        string size = $"{inDeck} of {DeckRules.MaxCards} cards";
        Assert.Contains(Sta.Words(editor), t => t == size);          // the size counts the deck's own cards only: 7 more did not move it
        Assert.Contains(Sta.Words(editor), t => t.StartsWith("Item cards from your gear (7)", StringComparison.Ordinal));

        // U11: the head says what a click does now (the old words "take off the piece that brings it" are gone).
        Assert.Contains(Sta.Words(editor), t => t.EndsWith("Click one to take it out of the deck (the gear stays on); click it again to put it back.", StringComparison.Ordinal));
        Assert.DoesNotContain(Sta.Words(editor), t => t.Contains("take off the piece", StringComparison.Ordinal));
        var worn = current.GearWorn.ToArray();
        int maxHealth = RunGear.MaxHealth(current);

        // A click on an item card switches THAT card out of the deck: its 5 copies leave the count, the tile stays (dimmed, so it can come back), and the piece that brings it STAYS WORN.
        Tap(ById(editor, "ItemCard_item.myth.moral-thump"));
        Assert.Equal(worn, current.GearWorn);
        Assert.Contains(PlainStick, current.GearWorn);                    // today's code took the stick off: this is what U11 changes
        Assert.DoesNotContain(PlainStick, current.GearBag);
        Assert.Equal(maxHealth, RunGear.MaxHealth(current));
        Assert.Equal(new[] { RunGear.ItemKey(PlainStick, "item.myth.moral-thump") }, current.ItemCardsOff);
        Sta.Layout(editor, 1280, 720);
        Assert.Equal(7, editor.ItemTiles.Sum(t => t.Copies));            // the row still lists all three tiles...
        Assert.Equal(2, RunGear.ItemCards(current, Pack).Sum(c => c.Copies));      // ...but only 2 cards are in the deck now
        Assert.Contains(Sta.Words(editor), t => t.StartsWith("Item cards from your gear (2)", StringComparison.Ordinal));
        Assert.True(Out("item.myth.moral-thump"));
        Assert.False(Out("item.myth.story-time"));       // CONTROL: another tile is untouched
        Assert.Same(deck, editor.Deck);
        Assert.Equal(inDeck, DeckRules.Count(editor.Deck, false));
        Assert.Contains(Sta.Words(editor), t => t == size);

        // A second click puts it back.
        Tap(ById(editor, "ItemCard_item.myth.moral-thump"));
        Assert.Empty(current.ItemCardsOff);
        Sta.Layout(editor, 1280, 720);
        Assert.Contains(Sta.Words(editor), t => t.StartsWith("Item cards from your gear (7)", StringComparison.Ordinal));
        Assert.False(Out("item.myth.moral-thump"));

        // The tile of a card that is out says so: dimmed, and in its name; in the new look in its words.
        bool Out(string card)
        {
            var tile = ById(editor, "ItemCard_" + card);
            if (ArcanaDuel.Art.NewLook.On) return Sta.Said(tile).Contains("Out of the deck.", StringComparison.Ordinal);
            bool dim = tile.Opacity == 0.45;
            Assert.Equal(dim ? 0.45 : 1.0, tile.Opacity);
            Assert.Equal(dim, AutomationProperties.GetName(tile).EndsWith(", out of the deck", StringComparison.Ordinal));
            return dim;
        }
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
        Sta.Layout(editor, 1280, 720);
        editor.Click(one[1]);
        Assert.Equal(2, DeckRules.Count(editor.Deck, false));
        Assert.Equal("The deck is full with 2 cards.", editor.Hint);
        Assert.Contains(Sta.Words(editor), t => t == "2 of 2 cards");
        // CONTROL: the same deck with today's limits takes the third card.
        var plain = new DeckEditor(Pack, tiny, 50, pool, _ => { }, schoolLocked: true, gear: new DeckGear(() => DeckLimits.Standard, () => Array.Empty<(Spell, int, Gear)>(), (_, _) => { }));
        Sta.Layout(plain, 1280, 720);
        plain.Click(one[1]);
        Assert.Equal(3, DeckRules.Count(plain.Deck, false));
        // And the editor of a deck with no gear (the draft's, the player's own) has no bottom row at all.
        var none = new DeckEditor(Pack, tiny, 50, pool, _ => { }, schoolLocked: true);
        Sta.Layout(none, 1280, 720);
        Assert.False(Row(none));
        Assert.True(Row(editor));
        static bool Row(FrameworkElement e) => ArcanaDuel.Art.NewLook.On ? Sta.Words(e).Any(w => w.StartsWith("Item cards from your gear", StringComparison.Ordinal)) : Has(e, "ItemCards");
    });

    // ---- the wizard in gear ----

    private static byte[] Draw(IReadOnlyList<string>? wearing, string school = "fire", Pose pose = Pose.Stand)
    {
        var figure = new WizardFigure { Width = 100, Height = 160 };
        figure.Set(school, ArcanaDuel.App.Logic.Palette.SchoolColour(school), Facing.Away, pose);
        figure.Wearing = wearing;
        Sta.Layout(figure, 100, 160);
        var bitmap = new RenderTargetBitmap(100, 160, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(figure);
        var pixels = new byte[100 * 160 * 4];
        bitmap.CopyPixels(pixels, 100 * 4, 0);
        return pixels;
    }

    /// <summary>A painted wizard stands there in the clothes of its school, so what changes it is a piece of another one.</summary>
    [Fact]
    public void The_new_figure_wears_the_hat_robe_boots_and_wand_and_the_other_four_slots_change_nothing() => Quiet(() =>
    {
        using var _ = Sta.NewOne();
        var bare = Draw(null);
        foreach (string look in new[] { "gear.hat.ice", "gear.robe.ice", "gear.boots.ice", "gear.wand.ice", "gear.hat.universal" })
            Assert.False(bare.SequenceEqual(Draw(new[] { look })), $"{look} changes the picture");
        Assert.True(bare.SequenceEqual(Draw(new[] { "gear.athame.ice", "gear.amulet.ice", "gear.ring.ice", "gear.deck.ice" })));
        Assert.True(bare.SequenceEqual(Draw(new[] { "gear.hat.nonexistent" })));
        foreach (var pose in new[] { Pose.Cast, Pose.Hit, Pose.Down })
            Assert.False(Draw(null, pose: pose).SequenceEqual(Draw(new[] { "gear.hat.ice", "gear.robe.ice", "gear.boots.ice" }, pose: pose)), pose.ToString());
    });

    [Fact]
    public void Figure_DrawsTheHatRobeBootsAndWand_AndTheOtherFourSlotsChangeNothing() => Quiet(() =>
    {
        using var _ = Sta.OldLook();                 // the old figure stands bare; the next test looks at the new one
        var bare = Draw(null);
        foreach (string look in new[] { "gear.hat.fire", "gear.robe.fire", "gear.boots.fire", "gear.wand.fire", "gear.hat.universal" })
            Assert.False(bare.SequenceEqual(Draw(new[] { look })), $"{look} changes the picture");
        // The slots that do not show: athame, amulet, ring and deck draw nothing (a piece of them has no place on the figure).
        Assert.True(bare.SequenceEqual(Draw(new[] { "gear.athame.fire", "gear.amulet.fire", "gear.ring.fire", "gear.deck.fire" })));
        // CONTROL: a look with no drawing changes nothing either, and two schools' hats are not the same hat.
        Assert.True(bare.SequenceEqual(Draw(new[] { "gear.hat.nonexistent" })));
        Assert.False(Draw(new[] { "gear.hat.fire" }).SequenceEqual(Draw(new[] { "gear.hat.fire" }, school: "ice")));      // the school's colour
        Assert.False(Draw(new[] { "gear.hat.fire" }).SequenceEqual(Draw(new[] { "gear.hat.ice" })));
        // In every pose: a worn hat changes the figure hit, cast and down too.
        foreach (var pose in new[] { Pose.Cast, Pose.Hit, Pose.Down })
            Assert.False(Draw(null, pose: pose).SequenceEqual(Draw(new[] { "gear.hat.fire", "gear.robe.fire", "gear.boots.fire" }, pose: pose)), pose.ToString());
    });

    [Fact]
    public void Figure_EveryLookOfAVisibleSlotInTheCardFileHasADoodle() => Quiet(() =>
    {
        var looks = Pack.Gear.Where(g => g.Slot is "hat" or "robe" or "boots" or "wand").Select(g => g.Look).Distinct().ToArray();
        Assert.Equal(32, looks.Length);                                              // four slots, seven schools and the universal ones
        Assert.All(looks, look => Assert.True(Doodles.Has(look), look));
    });

    [Fact]
    public void Duel_ThePlayersWizardWearsTheRunsGear_TheEnemiesDoNot() => Quiet(() =>
    {
        var run = Geared();
        var node = new MapNode(40, 5, 2, EventKind.Duel, 50, Array.Empty<int>());
        using var session = DuelSession.Start(Pack, RunDuels.Duel(run, node, Pack));
        var duel = new DuelScreen();
        duel.Begin(session, PlaySpeed.Instant);
        Sta.Layout(duel, 1280, 720);
        Assert.True(Sta.Pump(() => session.IsChoosing, TimeSpan.FromSeconds(30)));
        Sta.Layout(duel, 1280, 720);
        var mine = duel.Circle.FigureOf(session.View.Player.Seat);
        Assert.Equal(8, mine.Wearing!.Count);
        var others = session.View.Wizards.Where(w => w.Seat != session.View.Player.Seat).Select(w => duel.Circle.FigureOf(w.Seat)).ToArray();
        Assert.NotEmpty(others);
        Assert.All(others, f => Assert.True(f.Wearing is null or { Count: 0 }));
        duel.Stop();
    });

    /// <summary>Playtest of 0.8.4.4, bug 6: a friend stands there in their own gear, not bare.</summary>
    [Fact]
    public void Duel_AFriendsWizardWearsTheirOwnGear() => Quiet(() =>
    {
        var friend = Runs.New(8, "ice", 2, Pack) with { GearWorn = new[] { CinderStick } };
        var node = new MapNode(40, 5, 2, EventKind.Duel, 50, Array.Empty<int>());
        using var session = DuelSession.Start(Pack, RunCoop.CoopDuel(new[] { new CoopPlayer(Geared(), "RoosterCat"), new CoopPlayer(friend, "Ben") }, node, Pack));
        var duel = new DuelScreen();
        duel.Begin(session, PlaySpeed.Instant);
        Sta.Layout(duel, 1280, 720);
        Assert.Equal(8, duel.Circle.FigureOf(new Seat(0, 0)).Wearing!.Count);
        Assert.Equal(new[] { Pack.GearById(CinderStick).Look }, duel.Circle.FigureOf(new Seat(0, 1)).Wearing);
        Assert.All(session.View.Wizards.Where(w => w.Seat.Team == 1), w => Assert.Empty(duel.Circle.FigureOf(w.Seat).Wearing!));       // CONTROL
        duel.Stop();
    });

    // ---- the pages of an event ----

    private static MapNode Node(EventKind kind, int level = 12) => new(40, 5, 2, kind, level, Array.Empty<int>());

    private static Run Wizard(int gold) => Runs.New(3, "fire", 1) with { Level = 12, Gold = gold };

    private static int PriceOf(Gear piece) => (int)Math.Round((8m + 3m * piece.Level) * 1.2m * (piece.SchoolOnly ? 1.3m : 1m), MidpointRounding.AwayFromZero);

    [Fact]
    public void Bazaar_ShowsTwoRowsOfFourPiecesOfGear_BuyingTakesTheGoldAndFillsTheBag_SellingPays30Percent() => Quiet(() =>
    {
        var page = new RunEventPage(Wizard(1000), Node(EventKind.Bazaar), Pack) { EquipNewGear = false };      // U38: this test is the bag path (Equip off); the Equip-on path has its own tests
        Sta.Layout(page, 1280, 720);
        Assert.Equal(8, page.Stock.Gear.Count);                                       // E4b (was "user: 6 pieces"): two rows of 4; no file, so no discount pieces
        Assert.Equal(8, Sta.Descendants(page).OfType<FrameworkElement>().Count(b => AutomationProperties.GetAutomationId(b).StartsWith("Gear_", StringComparison.Ordinal)));
        Assert.All(page.Stock.Gear, id => Assert.True(Has(page, $"BazaarBuyGear_{id}"), id));

        string id = page.Stock.Gear[0];
        int copies = page.Stock.Gear.Count(g => g == id);
        var piece = Pack.GearById(id);
        int price = PriceOf(piece);                                                   // formula A, (8 + 3 x level) x 1.2, x 1.3 for school gear: 46 or 59 at level 10
        Assert.Contains(price, new[] { 46, 59 });
        page.BuyGear(id);
        Assert.Equal(1000 - price, page.Run.Gold);
        Assert.Equal(new[] { id }, page.Run.GearBag);
        Assert.Equal(7, page.Stock.Gear.Count);                                       // off the shelf
        Sta.Layout(page, 1280, 720);
        // The two rows draw independently, so the same piece may stand in both (a copy of it then stays); the control is on how many copies were there.
        Assert.Equal(copies - 1, Sta.Descendants(page).OfType<FrameworkElement>().Count(b => AutomationProperties.GetAutomationId(b) == $"BazaarBuyGear_{id}"));
        Assert.Equal($"You bought {piece.Name}.", page.Note);

        // It is for sale again in the "Sell your gear" list, for 30% of its price: 14 of 46, 18 of 59.
        page.ChooseBazaarTab("Sell");
        Sta.Layout(page, 1280, 720);
        Assert.True(Has(page, $"BazaarSellGear_{id}"));
        page.SellGear(id);
        Assert.Equal(1000 - price + (int)Math.Round(price * 0.3m, MidpointRounding.AwayFromZero), page.Run.Gold);
        Assert.Empty(page.Run.GearBag);
        page.SellGear(id);                                                            // CONTROL: nothing left to sell
        Assert.Equal(1000 - price + (int)Math.Round(price * 0.3m, MidpointRounding.AwayFromZero), page.Run.Gold);
    });

    [Fact]
    public void Bazaar_PoorPlayerCanNotBuyAPiece_AndTheButtonSaysWhy() => Quiet(() =>
    {
        var page = new RunEventPage(Wizard(0), Node(EventKind.Bazaar), Pack);
        Sta.Layout(page, 1280, 720);
        string id = page.Stock.Gear[0];
        Assert.False(Btn(page, $"BazaarBuyGear_{id}").IsEnabled);
        page.BuyGear(id);
        Assert.Empty(page.Run.GearBag);
        Assert.Equal(0, page.Run.Gold);
        Assert.Contains("costs", page.Note);
        Assert.Equal(8, page.Stock.Gear.Count);                                       // E4b: nothing sold, still the two rows of 4
    });

    [Fact]
    public void Chest_ShowsTwoPieces_TakingOneGoesToTheBag_AndThereIsNoCardPickAfterIt() => Quiet(() =>
    {
        var page = new RunEventPage(Wizard(50), Node(EventKind.Treasure), Pack) { EquipNewGear = false };      // U38: this test is the bag path (Equip off); the Equip-on path has its own tests
        Sta.Layout(page, 1280, 720);
        Assert.Null(page.Chest);
        StepResult? step = null;
        page.Finished += s => step = s;
        Click(page, "ChestOpen");
        Sta.Layout(page, 1280, 720);
        var picks = page.Chest!.GearPicks;
        Assert.Equal(2, picks.Count);                                                 // user: 1 of 2
        Assert.True(Has(page, "ChestGear_0") && Has(page, "ChestGear_1"));
        page.TakeChestGear("gear.not-offered");                                       // CONTROL: a piece that is not on offer is no way out
        Assert.Null(step);
        Click(page, "ChestGear_1");
        Assert.Equal(new[] { picks[1] }, step!.Run.GearBag);                          // only the one taken
        Assert.False(step.OffersReward);                                              // the gear IS the reward: no card pick follows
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
            Sta.Layout(page, 1280, 720);
            Click(page, "ChestOpen");
            Sta.Layout(page, 1280, 720);
            return string.Join("|", Sta.Words(page));
        }
        // Built in (no pools on the pack: what online play has): both levels bring a pick -> "card picks come after the gear".
        var builtIn = ChestWords(Pack);
        Assert.Contains("You reach level 14: card picks come after the gear.", builtIn);
        // Every 2 levels: only level 14 counts -> one pick.
        Assert.Contains("You reach level 14: a card pick comes after the gear.", ChestWords(WithLevelUps("{\"rewardEvery\":2}")));
        // Every 13 levels: only level 13 counts -> one pick, and the text still names the real top level 14.
        Assert.Contains("You reach level 14: a card pick comes after the gear.", ChestWords(WithLevelUps("{\"rewardEvery\":13}")));
        // Every 5 levels: neither 13 nor 14 -> no promise at all, but the level is still said.
        var none = ChestWords(WithLevelUps("{\"rewardEvery\":5}"));
        Assert.Contains("You reach level 14.", none);
        Assert.DoesNotContain("card pick", none);
        // CONTROL: the built-in text is not the "one pick" text (a screen that ignored the count would show the same line for every N).
        Assert.DoesNotContain("a card pick comes", builtIn);

        // The heal reaches the run the chest page hands on: 10% on, health 300 at level 12 -> the same number the shared rule gives, higher than with no setting.
        StepResult? step = null;
        var healPack = WithLevelUps("{\"healPercent\":10}");
        var healPage = new RunEventPage(wizard, node, healPack);
        healPage.Finished += s => step = s;
        Sta.Layout(healPage, 1280, 720);
        Click(healPage, "ChestOpen");
        Sta.Layout(healPage, 1280, 720);
        Click(healPage, "ChestGear_0");
        int ofThePiece = healPack.GearById(step!.Run.GearWorn[^1]).MaxHealth;      // the piece taken is worn at once, and its health comes with it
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
        Sta.Layout(page, 1280, 720);
        Assert.Contains(Sta.Words(page), t => t.Contains("It also gives you 2571 XP"));
        StepResult? step = null;
        page.Finished += s => step = s;
        Click(page, "ChestOpen");
        Sta.Layout(page, 1280, 720);
        Assert.Contains(Sta.Words(page), t => t.Contains("You gain 2571 XP") && t.Contains("You reach level 13"));
        Click(page, "ChestGear_0");
        Assert.Equal((13, 316L), (step!.Run.Level, step.Run.Xp));
        Assert.Equal(new[] { 13 }, step.LevelsReached);                                // the gear step carries the level on (the control: it used to drop it)
        Assert.False(step.OffersReward);                                               // no card pick of its own ...
        var offers = RunRewards.For(node, step, Pack);                                 // ... but the level-up pick follows the gear, as in the window's AfterStep
        var pick = Assert.Single(offers);
        Assert.Equal(13, pick.ForLevel);
        Assert.NotEmpty(pick.Cards);

        // Below a level-up (a level 13 wizard needs 2580 > 2571): the XP is still gained, no level, no pick.
        var low = new RunEventPage(Wizard(50) with { Level = 13 }, node, Pack);
        Sta.Layout(low, 1280, 720);
        StepResult? none = null;
        low.Finished += s => none = s;
        Click(low, "ChestOpen");
        Sta.Layout(low, 1280, 720);
        Click(low, "ChestGear_0");
        Assert.Equal((13, 2571L), (none!.Run.Level, none.Run.Xp));
        Assert.Empty(none.LevelsReached);
        Assert.Empty(RunRewards.For(node, none, Pack));
    });

    [Fact]
    public void Dungeon_PrizeShowsTwoPicksOfThree_AndTheNodeEndsOnlyWhenBothAreTaken() => Quiet(() =>
    {
        var run = Wizard(50);
        var page = new RunEventPage(run, Node(EventKind.Dungeon), Pack) { EquipNewGear = false };      // U38: this test is the bag path (Equip off); the Equip-on path has its own tests
        page.FightWanted += (_, _) => { };
        StepResult? step = null;
        page.Finished += s => step = s;
        for (int fight = 0; fight < 3; fight++)
        {
            Sta.Layout(page, 1280, 720);
            Click(page, "EventFight");
            page.FightEnded(new StepResult(run, RunOver: false, OffersReward: true));
        }
        Sta.Layout(page, 1280, 720);
        var gear = page.Prize!.GearPicks;
        Assert.Equal(2, gear.Count);                                                  // user: 2 picks
        Assert.All(gear, list => Assert.Equal(3, list.Count));                        // of 3 each
        Assert.False(Btn(page, "EventTakePrize").IsEnabled);
        page.TakePrize();
        Assert.Null(step);                                                            // CONTROL: refused until a piece is taken from each list

        page.ChoosePack("ice");                                                       // a pack kind is chosen too (the pack-choice tests below look at that part)
        page.TakeDungeonGear(0, gear[0][1]);
        page.TakeDungeonGear(0, gear[0][0]);                                          // CONTROL: a second piece from the same list is refused
        Assert.Equal(gear[0][1], page.GearTaken[0]);
        Sta.Layout(page, 1280, 720);
        Assert.False(Btn(page, "EventTakePrize").IsEnabled);                          // the second list is still open
        page.TakeDungeonGear(1, gear[1][2]);
        Sta.Layout(page, 1280, 720);
        Assert.True(Btn(page, "EventTakePrize").IsEnabled);
        Click(page, "EventTakePrize");
        Assert.Equal(new[] { gear[0][1], gear[1][2] }, step!.Run.GearBag);
    });

    // ---- the dungeon prize: a pack of the player's choice of kind (W-packs, user 2026-12-09) ----

    /// <summary>A dungeon page after its three fights (the player wins them all), laid out; <paramref name="step"/> is what the page finishes with.</summary>
    private static RunEventPage ClearedDungeon(Run run, StepResult?[] step)
    {
        var page = new RunEventPage(run, Node(EventKind.Dungeon, run.Level), Pack);
        page.FightWanted += (_, _) => { };
        page.Finished += s => step[0] = s;
        for (int fight = 0; fight < 3; fight++)
        {
            Sta.Layout(page, 1280, 720);
            Click(page, "EventFight");
            page.FightEnded(new StepResult(run, RunOver: false, OffersReward: true));
        }
        Sta.Layout(page, 1280, 720);
        return page;
    }

    private static void TakeBothGear(RunEventPage page)
    {
        for (int k = 0; k < page.Prize!.GearPicks.Count; k++) page.TakeDungeonGear(k, page.Prize.GearPicks[k][0]);
        Sta.Layout(page, 1280, 720);
    }

    [Fact]
    public void DungeonPrize_ShowsAButtonForEachKindOfPack_AndTakingNeedsAKindChosen_AndGivesThatKindsCards() => Quiet(() =>
    {
        var run = Geared();                                                           // a fire wizard of level 50
        var step = new StepResult?[1];
        var page = ClearedDungeon(run, step);
        var prize = page.Prize!;
        // [U26] The choice is Universal, the seven schools, and one seeded "other": eight kinds when the "other" is a school (already shown), nine when it is Enchant/Support.
        Assert.True(prize.Packs.Count is 8 or 9, $"offered {string.Join(",", prize.Packs.Select(p => p.Kind))}");
        Assert.Contains("universal", prize.Packs.Select(p => p.Kind));
        Assert.Equal(prize.Packs.Select(p => $"DungeonPack_{p.Kind}"), Sta.Descendants(page).OfType<FrameworkElement>().Select(b => AutomationProperties.GetAutomationId(b)).Where(i => i.StartsWith("DungeonPack_", StringComparison.Ordinal)));
        Assert.Null(page.PackChosen);
        Assert.Single(Sta.Descendants(page).OfType<CardControl>());                  // before the choice only the school spell is shown

        // Both pieces of gear taken, no kind chosen: refused (the button is dimmed and TakePrize does nothing).
        TakeBothGear(page);
        Assert.False(Btn(page, "EventTakePrize").IsEnabled);
        Assert.Equal("Pick a kind of pack first.", Btn(page, "EventTakePrize").ToolTip);
        page.TakePrize();
        Assert.Null(step[0]);

        // A fire wizard takes a MYTH pack: the preview is the 5 myth cards and the school spell, the button is the picked one.
        Click(page, "DungeonPack_myth");
        Sta.Layout(page, 1280, 720);
        Assert.Equal("myth", page.PackChosen);
        Assert.True(Sta.On(Btn(page, "DungeonPack_myth")));
        Assert.False(Sta.On(Btn(page, "DungeonPack_ice")));
        var myth = prize.Packs.Single(p => p.Kind == "myth");
        Assert.Equal(6, Sta.Descendants(page).OfType<CardControl>().Count());         // the school spell and the 5 cards of the kind
        Assert.All(myth.Cards, s => Assert.Equal("myth", s.SchoolId));
        Assert.True(Btn(page, "EventTakePrize").IsEnabled);

        // Nothing is in the run before the prize is taken: the page's run is the run it had, the page has not finished (a quit now loses nothing).
        Assert.Equal(run.Collection, page.Run.Collection);
        Assert.Null(step[0]);

        // Changing the mind is free until the prize is taken: death instead of myth.
        Click(page, "DungeonPack_death");
        Sta.Layout(page, 1280, 720);
        Assert.Equal("death", page.PackChosen);
        var death = prize.Packs.Single(p => p.Kind == "death");
        Click(page, "EventTakePrize");
        var got = step[0]!.Run.Collection;
        Assert.All(prize.CardsFor("death"), s => Assert.True(got.ContainsKey(s.Id), s.Id));    // preview == taken
        Assert.All(myth.Cards.Where(s => !death.Cards.Contains(s) && !run.Collection.ContainsKey(s.Id)), s => Assert.False(got.ContainsKey(s.Id), s.Id));   // CONTROL: the other kind was not given
        Assert.False(step[0]!.OffersReward);
    });

    [Fact]
    public void DungeonPrize_BelowLevel50HasNoEnchantmentKind_AndAKindNotOfferedCanNotBeChosen() => Quiet(() =>
    {
        var run = Runs.New(3, "fire", 1) with { Level = 30 };
        var step = new StepResult?[1];
        var page = ClearedDungeon(run, step);
        var kinds = page.Prize!.Packs.Select(p => p.Kind).ToArray();
        Assert.DoesNotContain("enchant", kinds);                                      // MEASURED: the enchantment cards are level 50 ones, so Enchant is never offered below 50
        Assert.False(Has(page, "DungeonPack_enchant"));
        page.ChoosePack("enchant");
        Assert.Null(page.PackChosen);                                                 // CONTROL: a not-offered kind is refused...
        page.ChoosePack("sun");
        Assert.Null(page.PackChosen);                                                 // ...as is a made-up kind
        Assert.True(Has(page, "DungeonPack_fire"));                                   // the player's own school (a school of their choice) is offered
        page.ChoosePack("fire");
        Assert.Equal("fire", page.PackChosen);
    });

    // ---- what the pages say of health ----

    [Fact]
    public void TheHealthLineCountsTheHealthOfTheWornGear() => Quiet(() =>
    {
        var run = Geared();
        Assert.True(run.GearHealth > 0);                                              // the start set carries health
        Assert.Equal($"Level 50, health {run.Health} of {run.Health}, mana {RunGear.MaxMana(run, Pack)} of {RunGear.MaxMana(run, Pack)}, 240 gold", RunParts.Standing(run, Pack));      // a full wizard is full, not "of" the level's own maximum
    });
}
