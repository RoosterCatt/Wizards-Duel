using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>User, playtest of 0.8.4.4: nobody found the stash, and nobody could compare a piece with the one they wear. The twin of the WPF <c>BazaarPlacesScreenTests</c>.</summary>
[Collection("GlSounds")]
public sealed class BazaarPlacesGlTests
{
    private const string CinderHelm = "gear.grand-cinder-helm";
    private static readonly UiFonts Fonts = UiFonts.Lato();

    private static void Frame(UiHost host) => Draw2DSurface.RenderRgba(1280, 720, c => { host.Layout(1280, 720); host.Render(c); });

    private static UiHost Mount(Element page)
    {
        var host = new UiHost(Fonts) { Root = page };
        Frame(host);
        return host;
    }

    private static IEnumerable<TextBlock> Texts(Element e) => (e is TextBlock t ? new[] { t } : Array.Empty<TextBlock>()).Concat(e.VisualChildren.SelectMany(Texts));
    private static string[] Lines(Element e) => Texts(e).Select(t => t.Text).ToArray();
    private static void Press(ActionButton board) => board.OnKeyDown(new KeyEventArgs(Key.Enter));

    /// <summary>What stands in each place, and in no other: the start of an id.</summary>
    private static readonly (string Tab, string[] Holds)[] Places =
    {
        ("Gear", new[] { "BuyGear_" }), ("Cards", new[] { "BazaarTab_School", "BazaarEditDeck" }), ("Potions", new[] { "BazaarFill" }), ("Sell", new[] { "BazaarSellTab_Gear" }), ("Stash", new[] { "StashPut_10", "StashBack" }),
    };

    private static void EachPlaceHoldsItsOwn(Func<IReadOnlyDictionary<string, ActionButton>> boards, string reroll, string leave)
    {
        foreach (var (tab, holds) in Places)
        {
            Press(boards()[$"BazaarTab_{tab}"]);
            var here = boards();
            foreach (var place in Places)
                foreach (string id in place.Holds)
                    Assert.True(here.Keys.Any(k => k.Replace("BazaarBuyGear_", "BuyGear_").StartsWith(id, StringComparison.Ordinal)) == (place.Tab == tab), $"{id} while {tab} is open");
            foreach (string id in Places.Select(p => $"BazaarTab_{p.Tab}").Append(leave)) Assert.Contains(id, here.Keys);
            Assert.Equal(!Seen.New || tab is "Gear" or "Cards", here.ContainsKey(reroll));        // the new page has it where there are goods to change
            Assert.Equal(new[] { $"BazaarTab_{tab}" }, Places.Select(p => $"BazaarTab_{p.Tab}").Where(i => here[i].On()));
        }
    }

    [Fact]
    public void Alone_every_thing_has_its_own_place_and_a_deal_leaves_it_open()
    {
        var (pack, _, _, _) = BazaarTabsGlTests.FilePack();
        var page = new RunEventPage(Runs.New(7, "fire", 2, pack) with { Gold = 5000 }, BazaarTabsGlTests.At(), pack, stash: true);
        Assert.Contains(page.ButtonIds, i => i.StartsWith("BazaarBuyGear_", StringComparison.Ordinal));          // the gear comes first
        EachPlaceHoldsItsOwn(() => page.ButtonIds.ToDictionary(i => i, i => page.Button(i)!), "BazaarReroll", "BazaarLeave");
        Press(page.Button("StashPut_10")!);
        Assert.Equal((10, 4990), (page.Run.Stashed, page.Run.Gold));
        Assert.Equal("Stash", page.BazaarTabShown);
        if (Seen.New) Press(page.Button("BazaarTab_Cards")!);
        string open = page.BazaarTabShown;
        Assert.NotEqual("Gear", open);
        Press(page.Button("BazaarReroll")!);
        Assert.Equal(open, page.BazaarTabShown);
        // CONTROL: a bazaar without a stash has no place for it.
        Assert.Null(new RunEventPage(Runs.New(7, "fire", 2, pack), BazaarTabsGlTests.At(), pack).Button("BazaarTab_Stash"));
    }

    [Fact]
    public void With_others_every_thing_has_the_same_place_and_a_page_drawn_again_keeps_it()
    {
        var (pack, _, _, _) = BazaarTabsGlTests.FilePack();
        using var lobby = HostLobby.Alone(pack, "Zed", new DuelChoices(), out _)!;
        var coop = RogueShots.CoopView();
        var me = coop.Me with { Level = 25, Gold = 9000 };
        var node = Runs.NextNodes(me)[0] with { Level = 25 };
        var view = coop with { Me = me, Phase = RoguePhase.AtNode, NodeKind = EventKind.Bazaar, Shop = Bazaar.Stock(me, node, pack) };
        var ui = new CoopNodeState();
        RogueBoardPage page = null!;
        void Draw() => page = RogueScreens.CoopNode(view, 0, lobby, pack, ui, Draw);
        Draw();
        EachPlaceHoldsItsOwn(() => page.Buttons, "RerollShelves", "NodeLeave");
        Draw();
        Assert.Contains("StashPut_10", page.Buttons.Keys);
        Press(page.Buttons["BazaarTab_Cards"]);
        Press(page.Buttons["BazaarTab_Other"]);
        string Buy(string row, IReadOnlyList<BazaarOffer> offers) => Seen.New ? $"Buy_{offers[0].Spell.Id}" : $"Buy_{row}_0";
        Assert.Contains(Buy("other", view.Shop!.OtherSpells), page.Buttons.Keys);
        Assert.DoesNotContain(Buy("school", view.Shop!.SchoolSpells), page.Buttons.Keys);
    }

    // ---- Shift ----

    private static void Shift(UiHost host, bool down) => host.Dispatch(new WindowEvent(down ? WindowEventKind.KeyDown : WindowEventKind.KeyUp, Key: Key.Shift));

    [Fact]
    public void Shift_shows_the_worn_piece_beside_the_other_while_it_is_held_with_better_numbers_green_and_worse_red()
    {
        var pack = SampleContent.StarterPack;
        var run = Runs.New(7, "fire", 2, pack);
        var piece = pack.GearById(CinderHelm);
        var worn = RunGear.WornFor(run, pack, piece)!;
        var on = new Border { Width = 50, Height = 50, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Background = GlTheme.Brush("#808080") };
        RunParts.GearTip(on, piece, pack, worn);
        var root = new Grid();
        root.Children.Add(on);
        var host = Mount(root);
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, 640, 360));
        Assert.True(on.IsMouseOver, $"the mouse is on the piece, which is at {on.RenderBounds}");
        host.Tick(5);
        Frame(host);
        var tip = Assert.IsType<HoverTip>(on.ToolTip);
        Assert.Contains(GearText.HoldShift, Lines(tip.Content!));
        Assert.DoesNotContain(worn.Name, Lines(tip.Content!));

        Shift(host, true);
        Frame(host);
        var both = tip.Content!;
        Assert.Contains(piece.Name, Lines(both));
        Assert.Contains(worn.Name, Lines(both));
        Assert.Contains(GearText.YouWear, Lines(both));
        var against = GearText.Against(worn, piece);
        Assert.Contains(against, l => l.Way > 0);
        Assert.Contains(against, l => l.Way < 0);
        foreach (var line in against)
            Assert.Equal(GlTheme.Brush(line.Way > 0 ? PageParts.Good : line.Way < 0 ? PageParts.Bad : Palette.Paper), Texts(both).First(t => t.Text == line.Text).Foreground);
        Assert.InRange(both.RenderBounds.Left, 0, 1280);
        Assert.InRange(both.RenderBounds.Right, 0, 1280);

        Frame(host);
        Assert.Same(both, tip.Content);                                                      // CONTROL: still held, nothing is built again
        Shift(host, false);
        Frame(host);
        Assert.DoesNotContain(worn.Name, Lines(tip.Content!));
        // Shift let go over another window: the next move of the mouse says so.
        Shift(host, true);
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, 641, 360));
        Assert.False(host.ShiftHeld);
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, 642, 360, Shift: true));
        Assert.True(host.ShiftHeld);
    }

    [Fact]
    public void Every_place_that_shows_gear_of_a_run_compares_it()
    {
        var (pack, _, _, _) = BazaarTabsGlTests.FilePack();
        var run = Runs.New(7, "fire", 2, pack) with { Gold = 5000, GearBag = new[] { CinderHelm } };
        void Compared(Element page, Func<Element> row, string id)
        {
            var host = Mount(page);
            Shift(host, true);
            var at = row();
            while (at.ToolTip is not HoverTip) at = at.Parent!;
            var tip = (HoverTip)at.ToolTip!;
            tip.OwnerHost = host;
            tip.Measure(new Size(1280, 720));
            Assert.Equal(RunGear.WornFor(run, pack, pack.GearById(id)) is not null, Lines(tip.Content!).Contains(GearText.YouWear));
        }
        var shop = new RunEventPage(run, BazaarTabsGlTests.At(), pack);
        string first = shop.Stock.GearRow1[0];
        Compared(shop, () => shop.GearTiles[first], first);
        shop.ChooseBazaarTab("Sell");
        Compared(shop, () => Seen.Line(shop, $"SellPiece_{CinderHelm}", shop.Button($"BazaarSellGear_{CinderHelm}")), CinderHelm);
        Compared(shop, () => Seen.Line(shop, $"SellPiece_{run.GearWorn[0]}", shop.Button($"BazaarSellWorn_{run.GearWorn[0]}")), run.GearWorn[0]);          // CONTROL: the worn piece itself is not
        var bag = new BackpackPopup(run, PlaySpeed.Normal, BackpackPopup.Tab.Gear, pack);
        Compared(bag, () => bag.BagLines[CinderHelm].Row, CinderHelm);
    }
}
