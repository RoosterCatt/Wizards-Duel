using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Tests;

/// <summary>User, playtest of 0.8.4.4: nobody found the stash, and nobody could compare a piece with the one they wear. The bazaar has a place for each thing, alone and with others, and Shift shows both pieces.</summary>
public sealed class BazaarPlacesScreenTests
{
    private static string Id(DependencyObject e) => AutomationProperties.GetAutomationId(e);
    private static IEnumerable<string> Ids(DependencyObject page) => Sta.Descendants(page).OfType<FrameworkElement>().Select(Id).Where(i => i.Length > 0);
    private static ButtonBase Btn(DependencyObject page, string id) => Sta.Descendants(page).OfType<ButtonBase>().Single(b => Id(b) == id);

    private static void Click(FrameworkElement page, string id)
    {
        Btn(page, id).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Sta.Layout(page, 1280, 720);
    }

    /// <summary>What stands in each place, and in no other: the start of an id.</summary>
    private static readonly (string Tab, string[] Holds)[] Places =
    {
        ("Gear", new[] { "BazaarBuyGear_" }), ("Cards", new[] { "BazaarTab_School", "BazaarEditDeck" }), ("Potions", new[] { "BazaarFill" }), ("Sell", new[] { "BazaarSellTab_Gear" }), ("Stash", new[] { "StashPut_10", "StashBack" }),
    };

    private static void EachPlaceHoldsItsOwn(FrameworkElement page, string reroll, string leave)
    {
        Sta.Layout(page, 1280, 720);
        Assert.Contains(Ids(page), i => i.StartsWith("BazaarBuyGear_", StringComparison.Ordinal));          // the gear comes first
        foreach (var (tab, holds) in Places)
        {
            Click(page, $"BazaarTab_{tab}");
            var here = Ids(page).ToArray();
            foreach (var place in Places)
                foreach (string id in place.Holds)
                    Assert.True(here.Any(i => i.StartsWith(id, StringComparison.Ordinal)) == (place.Tab == tab), $"{id} while {tab} is open");
            foreach (string id in Places.Select(p => $"BazaarTab_{p.Tab}").Append(leave)) Assert.Contains(id, here);
            Assert.Equal(!ArcanaDuel.Art.NewLook.On || tab is "Gear" or "Cards", here.Contains(reroll));        // the new page has it where there are goods to change
            if (!ArcanaDuel.Art.NewLook.On) Assert.Contains("BazaarNote", here);
            Assert.Equal(new[] { $"BazaarTab_{tab}" }, Places.Select(p => $"BazaarTab_{p.Tab}").Where(i => Sta.On(Btn(page, i))));
        }
    }

    [Fact]
    public void Alone_every_thing_has_its_own_place_and_a_deal_leaves_it_open() => Sta.Run(() =>
    {
        var (pack, _, _, _) = BazaarTabsScreenTests.FilePack();
        var page = new RunEventPage(Runs.New(7, "fire", 2, pack) with { Gold = 5000 }, BazaarTabsScreenTests.At(), pack, stash: true);
        EachPlaceHoldsItsOwn(page, "BazaarReroll", "BazaarLeave");
        Click(page, "StashPut_10");
        Assert.Equal((10, 4990), (page.Run.Stashed, page.Run.Gold));
        Assert.True(Sta.On(Btn(page, "BazaarTab_Stash")));
        string open = ArcanaDuel.Art.NewLook.On ? "BazaarTab_Cards" : "BazaarTab_Stash";
        Click(page, open);
        Click(page, "BazaarReroll");
        Assert.True(Sta.On(Btn(page, open)));
        // CONTROL: a bazaar without a stash has no place for it.
        var none = new RunEventPage(Runs.New(7, "fire", 2, pack), BazaarTabsScreenTests.At(), pack);
        Sta.Layout(none, 1280, 720);
        Assert.DoesNotContain("BazaarTab_Stash", Ids(none));
    });

    [Fact]
    public void With_others_every_thing_has_the_same_place_and_a_page_drawn_again_keeps_it() => Sta.Run(() =>
    {
        var (pack, _, _, _) = BazaarTabsScreenTests.FilePack();
        using var lobby = HostLobby.Alone(pack, "Zed", new DuelChoices(), out _)!;
        var coop = RogueShots.CoopView();
        var me = coop.Me with { Level = 25, Gold = 9000 };
        var node = Runs.NextNodes(me)[0] with { Level = 25 };
        var view = coop with { Me = me, Phase = RoguePhase.AtNode, NodeKind = EventKind.Bazaar, Shop = Bazaar.Stock(me, node, pack) };
        var ui = new CoopNodeState();
        var page = RogueScreens.CoopNode(view, 0, lobby, pack, ui);
        EachPlaceHoldsItsOwn(page, "RerollShelves", "NodeLeave");
        var again = RogueScreens.CoopNode(view, 0, lobby, pack, ui);
        Sta.Layout(again, 1280, 720);
        Assert.Contains("StashPut_10", Ids(again));
        Click(again, "BazaarTab_Cards");
        Click(again, "BazaarTab_Other");
        string Shelf(string name, IReadOnlyList<BazaarOffer> offers) => ArcanaDuel.Art.NewLook.On ? $"Buy_{offers[0].Spell.Id}" : $"BazaarShelf_{name}";
        Assert.Contains(Shelf("Other", view.Shop!.OtherSpells), Ids(again));
        Assert.DoesNotContain(Shelf("School", view.Shop!.SchoolSpells), Ids(again));
    });

    // ---- Shift ----

    private const string CinderHelm = "gear.grand-cinder-helm";

    private static void WithShift(Action<Action<bool>> body)
    {
        bool down = false;
        RunParts.ShiftDown = () => down;
        try { body(d => down = d); }
        finally { RunParts.ShiftDown = null; }
    }

    private static string[] Lines(DependencyObject card) => Sta.Words(card).ToArray();

    [Fact]
    public void Shift_shows_the_worn_piece_beside_the_other_with_better_numbers_green_and_worse_red() => Sta.Run(() => WithShift(shift =>
    {
        var pack = SampleContent.StarterPack;
        var run = Runs.New(7, "fire", 2, pack);
        var piece = pack.GearById(CinderHelm);
        var worn = RunGear.WornFor(run, pack, piece)!;
        var on = new Border { Width = 50, Height = 50 };
        RunParts.GearTip(on, piece, pack, worn);
        var tip = Assert.IsType<ToolTip>(on.ToolTip);

        RunParts.FitGearTip(on, tip, piece, pack, worn);
        Assert.Contains(GearText.HoldShift, Lines((DependencyObject)tip.Content));
        Assert.DoesNotContain(worn.Name, Lines((DependencyObject)tip.Content));

        shift(true);
        RunParts.FitGearTip(on, tip, piece, pack, worn);
        var both = (DependencyObject)tip.Content;
        Assert.Contains($"GearTip_{piece.Id}", Ids(both));
        Assert.Contains($"GearTipWorn_{worn.Id}", Ids(both));
        Assert.Contains(GearText.YouWear, Lines(both));
        var against = GearText.Against(worn, piece);
        Assert.Contains(against, l => l.Way > 0);
        Assert.Contains(against, l => l.Way < 0);
        foreach (var line in against)
        {
            var text = Sta.Descendants(both).OfType<TextBlock>().First(t => t.Text == line.Text);
            string colour = line.Way > 0 ? PageParts.Good : line.Way < 0 ? PageParts.Bad : Palette.Paper;
            Assert.Equal(ArcanaDuel.Art.NewLook.On ? ArcanaDuel.App.Logic.PageLook.OnPaper(colour) : colour, "#" + ((SolidColorBrush)text.Foreground).Color.ToString()[3..].ToLowerInvariant());
        }

        // CONTROL: the piece they wear has nothing to be compared with: no hint, and Shift changes nothing.
        var self = new Border();
        RunParts.GearTip(self, worn, pack, RunGear.WornFor(run, pack, worn));
        var own = Assert.IsType<ToolTip>(self.ToolTip);
        RunParts.FitGearTip(self, own, worn, pack, null);
        Assert.DoesNotContain(GearText.HoldShift, Lines((DependencyObject)own.Content));
        Assert.DoesNotContain(GearText.YouWear, Lines((DependencyObject)own.Content));
    }));

    [Fact]
    public void Shift_pressed_and_let_go_while_the_tip_is_open_changes_it() => Sta.Run(() => WithShift(shift =>
    {
        var pack = SampleContent.StarterPack;
        var piece = pack.GearById(CinderHelm);
        var worn = RunGear.WornFor(Runs.New(7, "fire", 2, pack), pack, piece)!;
        var on = new Border { Width = 50, Height = 50, Background = Brushes.Gray };
        RunParts.GearTip(on, piece, pack, worn);
        var win = new Window { Left = 0, Top = 0, Width = 1280, Height = 720, WindowStyle = WindowStyle.None, ShowInTaskbar = false, ShowActivated = false, Content = on };
        win.Show();
        try
        {
            var tip = (ToolTip)on.ToolTip;
            tip.PlacementTarget = on;
            tip.IsOpen = true;
            Sta.Pump(() => false, TimeSpan.FromMilliseconds(60));
            Assert.DoesNotContain(worn.Name, Lines((DependencyObject)tip.Content));
            void Key(RoutedEvent what) => win.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, PresentationSource.FromVisual(win), 0, System.Windows.Input.Key.LeftShift) { RoutedEvent = what });
            shift(true);
            Key(UIElement.PreviewKeyDownEvent);
            Assert.Contains(worn.Name, Lines((DependencyObject)tip.Content));
            shift(false);
            Key(UIElement.PreviewKeyUpEvent);
            Assert.DoesNotContain(worn.Name, Lines((DependencyObject)tip.Content));
            // CONTROL: a closed tip does not listen.
            tip.IsOpen = false;
            Sta.Pump(() => false, TimeSpan.FromMilliseconds(60));
            var before = tip.Content;
            shift(true);
            Key(UIElement.PreviewKeyDownEvent);
            Assert.Same(before, tip.Content);
        }
        finally { win.Close(); }
    }));

    [Fact]
    public void Every_place_that_shows_gear_of_a_run_compares_it() => Sta.Run(() => WithShift(shift =>
    {
        shift(true);
        var (pack, _, _, _) = BazaarTabsScreenTests.FilePack();
        var run = Runs.New(7, "fire", 2, pack) with { Gold = 5000, GearBag = new[] { CinderHelm } };
        void Compared(FrameworkElement page, string rowId, string id)
        {
            Sta.Layout(page, 1280, 720);
            var piece = pack.GearById(id);
            string placeId = ArcanaDuel.Art.NewLook.On ? (rowId.StartsWith("BazaarSell", StringComparison.Ordinal) ? "SellPiece_" : "Gear_") + id : rowId;            // the new page has the tip on the whole line
            var row = Sta.Descendants(page).OfType<FrameworkElement>().First(e => e.ToolTip is ToolTip && (Id(e) == rowId || Id(e) == placeId || Sta.Descendants(e).Any(d => Id(d) == rowId)));
            Assert.Equal(RunGear.WornFor(run, pack, piece) is not null, Lines((DependencyObject)((ToolTip)row.ToolTip).Content).Contains(GearText.YouWear));
        }
        var shop = new RunEventPage(run, BazaarTabsScreenTests.At(), pack);
        Compared(shop, $"BazaarBuyGear_{shop.Stock.GearRow1[0]}", shop.Stock.GearRow1[0]);
        shop.ChooseBazaarTab("Sell");
        Compared(shop, $"BazaarSellGear_{CinderHelm}", CinderHelm);
        Compared(shop, $"BazaarSellWorn_{run.GearWorn[0]}", run.GearWorn[0]);                    // CONTROL: the worn piece itself is not
        Compared(new BackpackPopup(run, PlaySpeed.Normal, BackpackPopup.Tab.Gear, pack), $"GearBag_{CinderHelm}", CinderHelm);
    }));
}
