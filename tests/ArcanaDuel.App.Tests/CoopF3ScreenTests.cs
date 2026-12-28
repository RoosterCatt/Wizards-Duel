using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Tests;

/// <summary>
/// [F3 Wave 2, 0.8.4.4] The co-op / online run screens at solo parity for the bazaar, campfire, chest and deck group (G2..G9, G16, G17, G19, V6). Two kinds of test: a page built from a view
/// (what is drawn, what is greyed, which tab and index a button carries) and the REAL windows over a real lobby (which Lobby seam each click calls, proved by the run that results on both
/// computers). The pool is the embedded default (never the Documents file). Every test names its control.
/// </summary>
public sealed partial class CoopF2ScreenTests
{
    private static ContentPack PooledPack() =>
        RunPools.Apply(Pack with { Gear = Pack.Gear.ToArray() }, RunPools.Parse(System.Text.Encoding.UTF8.GetString(SampleContent.DefaultRoguePoolBytes))!);

    /// <summary>A co-op bazaar view on the embedded pool: the wizard at <paramref name="level"/> with <paramref name="gold"/>, the stock Play makes for it after <paramref name="rerolls"/> rerolls.</summary>
    private static (RogueView View, ContentPack Pack, MapNode Node) PooledBazaar(int level, int gold, int rerolls = 0)
    {
        var pack = PooledPack();
        var coop = RogueShots.CoopView();
        var me = coop.Me with { Level = level, Gold = gold };
        var node = Runs.NextNodes(me)[0] with { Level = level };
        var stock = Bazaar.Stock(me, node, pack, rerolls);
        return (coop with { Me = me, Phase = RoguePhase.AtNode, NodeKind = EventKind.Bazaar, Shop = stock, Rerolls = rerolls }, pack, node);
    }

    private static IEnumerable<string> Ids(DependencyObject page, string prefix) => All<ButtonBase>(page).Select(Id).Where(i => i.StartsWith(prefix, StringComparison.Ordinal));

    // ---------------------------------------------------------------- G2 + V6: the Gear tab

    /// <summary>The board to combine says that it is free and what it does.</summary>
    private static void AssertCombineHead(string[] words)
    {
        Assert.Contains(ArcanaDuel.Art.NewLook.On ? "Combine cards" : "Combine cards (free)", words);
        Assert.Contains(ArcanaDuel.Art.NewLook.On ? "Free. 3 copies of one card (A) become its B or C version." : "3 copies of the same card (A) combine into its B or C version.", words);
    }

    [Fact]
    public void G2_the_bazaar_has_a_Gear_tab_that_draws_every_offer_with_its_price_and_its_discount_and_each_Buy_is_wired_and_V6_a_level_6_bazaar_shows_the_level_5_row() => Sta.Run(() =>
    {
        using var lobby = HostLobby.Alone(Pack, "Zed", new DuelChoices(), out _)!;
        var (view, pack, _) = PooledBazaar(20, 9000);
        var shop = view.Shop!;
        Assert.NotEmpty(shop.GearRow1);
        Assert.NotEmpty(shop.GearDiscount);                                       // level 20: a row below it gives the discount pieces
        var page = RogueScreens.CoopNode(view, 0, lobby, pack, new CoopNodeState());
        Sta.Layout(page, 1280, 720);
        Assert.DoesNotContain(Words(page), w => w.Contains("not bought in a party run", StringComparison.Ordinal));
        Assert.DoesNotContain(Words(page), w => w.Contains("not sold in a party run", StringComparison.Ordinal));
        // The rows hold exactly the pieces Play put in each row, in order, and every offer has its Buy at Play's price.
        if (ArcanaDuel.Art.NewLook.On) Assert.Equal(shop.GearRow1.Concat(shop.GearRow2).Concat(shop.GearDiscount.Select(d => d.Id)), Sta.Ids(page, "Gear_").Select(i => i["Gear_".Length..]));
        else foreach (var (rowId, ids) in new[] { ("BazaarGearRow1", shop.GearRow1), ("BazaarGearRow2", shop.GearRow2) })
        {
            if (ids.Count == 0) continue;
            var row = All<FrameworkElement>(page).Single(w => Id(w) == rowId);
            Assert.Equal(ids, All<StickerBorder>(row).Select(Id).Where(i => i.StartsWith("Gear_", StringComparison.Ordinal)).Select(i => i["Gear_".Length..]));
        }
        foreach (var offer in shop.GearOffers)
        {
            var buy = Ids(page, $"BazaarBuyGear_{offer.Id}").ToArray();
            Assert.NotEmpty(buy);
            Assert.All(All<FrameworkElement>(page).Where(b => Id(b) == $"BazaarBuyGear_{offer.Id}"), b => { Assert.Equal($"Buy {offer.Price}", Sta.Said(b)); Assert.True(b.IsEnabled); });
        }
        foreach (var sale in shop.GearDiscount)
            Assert.Contains(ArcanaDuel.Art.NewLook.On ? $"was {RunGear.Price(pack.GearById(sale.Id))}" : $"Was {RunGear.Price(pack.GearById(sale.Id))}, now {sale.Price}", Words(page));
        AssertTip(All<FrameworkElement>(page).First(x => Id(x) == $"Gear_{shop.GearRow1[0]}"), shop.GearRow1[0], pack);       // the whole gear card on hover, as the solo bazaar shows it
        // The gear is the place on show; the cards have their own.
        Assert.False(Has(page, "BazaarShelf_School"));

        // V6: a level-6 node offers the level-5 band. The pool authors gear every 5 levels; the first row at level 6 is the pieces the pool's level-5 row names.
        var (six, pack6, _) = PooledBazaar(6, 9000);
        var rows = RunPools.Of(pack6)!.GearRows(six.Me.School);
        Assert.Contains(5, rows.Keys);
        Assert.NotEmpty(six.Shop!.GearRow1);
        Assert.All(six.Shop.GearRow1, id => Assert.Contains(id, rows[5]));
        var page6 = RogueScreens.CoopNode(six, 0, lobby, pack6, new CoopNodeState());
        Sta.Layout(page6, 1280, 720);
        var drawn = ArcanaDuel.Art.NewLook.On ? Sta.Ids(page6, "Gear_").Take(six.Shop.GearRow1.Count).Select(i => i["Gear_".Length..]).ToArray() : All<FrameworkElement>(All<FrameworkElement>(page6).Single(w => Id(w) == "BazaarGearRow1")).Select(Id).Where(i => i.StartsWith("Gear_", StringComparison.Ordinal)).Select(i => i["Gear_".Length..]).ToArray();
        Assert.Equal(six.Shop.GearRow1, drawn);
        Assert.All(drawn, id => Assert.Contains("-l5", id));                                  // the level-5 band, on the screen
        // CONTROL: a level-20 node shows the level-20 band, not the level-5 one (the check can fail).
        Assert.All(shop.GearRow1, id => Assert.DoesNotContain("-l5", id));

        // CONTROL (gold): a wizard who cannot pay has every gear Buy off, and it says the price.
        var (poor, _, _) = PooledBazaar(20, 0);
        var broke = RogueScreens.CoopNode(poor, 0, lobby, pack, new CoopNodeState());
        Sta.Layout(broke, 1280, 720);
        var any = All<FrameworkElement>(broke).First(b => Id(b).StartsWith("BazaarBuyGear_", StringComparison.Ordinal));
        Assert.False(any.IsEnabled);
        Assert.Contains("gold", (string)any.ToolTip);
    });

    [Fact]
    public void G2_a_pool_free_stock_shows_the_gear_with_Buy_and_has_no_lists_of_cards() => Sta.Run(() =>
    {
        using var lobby = HostLobby.Alone(Pack, "Zed", new DuelChoices(), out _)!;
        var coop = RogueShots.CoopView();
        var me = coop.Me with { Gold = 9000, Level = 20 };
        var node = Runs.NextNodes(me)[0] with { Level = 20 };
        var view = coop with { Me = me, Phase = RoguePhase.AtNode, NodeKind = EventKind.Bazaar, Shop = Bazaar.Stock(me, node, Pack) };
        var page = RogueScreens.CoopNode(view, 0, lobby, Pack);
        Sta.Layout(page, 1280, 720);
        Assert.False(Has(page, "BazaarTab_School"));
        Assert.NotEmpty(view.Shop!.GearOffers);
        Assert.All(view.Shop.GearOffers, o => Assert.True(Has(page, $"BazaarBuyGear_{o.Id}")));
    });

    /// <summary>The page's own memory with a place of the bazaar open.</summary>
    private static CoopNodeState Ui(string place, SellTab sell = SellTab.Gear)
    {
        var ui = new CoopNodeState { SellTab = sell };
        ui.Tab.Choose(place);
        return ui;
    }

    // ---------------------------------------------------------------- G3 + G5: the potion and the reroll price

    [Fact]
    public void G3_a_bottle_is_filled_for_gold_only_when_one_is_empty_and_G5_the_reroll_price_is_the_views_count() => Sta.Run(() =>
    {
        using var lobby = HostLobby.Alone(Pack, "Zed", new DuelChoices(), out _)!;
        var (view, pack, _) = PooledBazaar(6, 9000);
        var page = RogueScreens.CoopNode(view, 0, lobby, pack, Ui("Potions"));
        Sta.Layout(page, 1280, 720);
        // Every bottle is full: the button says so and is off.
        Assert.Equal(ArcanaDuel.Art.NewLook.On ? $"Fill one: {RunPotion.FillPrice(6)} gold" : RunWords.FillButton(RunPotion.FillPrice(6)), Sta.Said(Btn(page, "BazaarFill")));
        Assert.False(Btn(page, "BazaarFill").IsEnabled);
        var empty = RogueScreens.CoopNode(view with { Me = view.Me with { FullBottles = 0 } }, 0, lobby, pack, Ui("Potions"));
        Sta.Layout(empty, 1280, 720);
        Assert.True(Btn(empty, "BazaarFill").IsEnabled);
        // CONTROL: too little gold and it is off, with its price.
        var broke = RogueScreens.CoopNode(view with { Me = view.Me with { FullBottles = 0, Gold = 1 } }, 0, lobby, pack, Ui("Potions"));
        Sta.Layout(broke, 1280, 720);
        Assert.False(Btn(broke, "BazaarFill").IsEnabled);
        Assert.Contains($"{RunPotion.FillPrice(6)}", (string)Btn(broke, "BazaarFill").ToolTip);

        // G5: the reroll price is Bazaar.RerollPrice(view.Rerolls); the page's own clicks are not counted (a CoopNodeState that has "seen" nothing still prices from the view).
        var (third, _, _) = PooledBazaar(6, 9000, rerolls: 2);
        var thirdPage = RogueScreens.CoopNode(third, 0, lobby, pack, new CoopNodeState());
        var goods = RogueScreens.CoopNode(view, 0, lobby, pack, new CoopNodeState());
        Sta.Layout(goods, 1280, 720);
        Sta.Layout(thirdPage, 1280, 720);
        Assert.Contains($"{Bazaar.RerollPrice(2)} gold", Sta.Said(Btn(thirdPage, "RerollShelves")));
        // CONTROL: the first visit says the first price.
        Assert.Contains($"{Bazaar.RerollPrice(0)} gold", Sta.Said(Btn(goods, "RerollShelves")));
        Assert.NotEqual(Bazaar.RerollPrice(0), Bazaar.RerollPrice(2));
    });

    // ---------------------------------------------------------------- G4: each spell tile's Buy carries its own tab and index

    [Fact]
    public void G4_each_spell_Buy_carries_the_tab_and_index_of_its_own_tile_so_a_card_on_two_tabs_charges_the_clicked_one() => Sta.Run(() =>
    {
        using var lobby = HostLobby.Alone(Pack, "Zed", new DuelChoices(), out _)!;
        // A stock where one card sits on two tabs at two prices (found by the same Play calls the run makes; 20 gold a reroll step is not a price here, it is only the search).
        var pack = PooledPack();
        var coop = RogueShots.CoopView();
        var me = coop.Me with { Level = 6, Gold = 9000 };
        var node = Runs.NextNodes(me)[0] with { Level = 6 };
        BazaarStock? found = null;
        int rerolls = 0;
        for (; rerolls < 60 && found is null; rerolls++)
        {
            var s = Bazaar.Stock(me, node, pack, rerolls);
            var all = s.SchoolSpells.Concat(s.UniversalSpells).Concat(s.OtherSpells);
            if (all.GroupBy(o => o.Spell.Id).Any(g => g.Select(o => o.Price).Distinct().Count() > 1)) found = s;
        }
        Assert.NotNull(found);
        var view = coop with { Me = me, Phase = RoguePhase.AtNode, NodeKind = EventKind.Bazaar, Shop = found, Rerolls = rerolls - 1 };
        var lists = new (string Tab, string Shelf, IReadOnlyList<BazaarOffer> Offers)[] { ("school", "School", found!.SchoolSpells), ("universal", "Universal", found.UniversalSpells), ("other", "Other", found.OtherSpells) };
        var every = new List<FrameworkElement>();
        foreach (var (tab, shelf, offers) in lists)
        {
            var page = RogueScreens.CoopNode(view, 0, lobby, pack, Ui(shelf));
            Sta.Layout(page, 1280, 720);
            var buys = All<FrameworkElement>(ArcanaDuel.Art.NewLook.On ? page : All<FrameworkElement>(page).Single(w => Id(w) == $"BazaarShelf_{shelf}")).Where(b => Id(b).StartsWith("Buy_", StringComparison.Ordinal)).ToArray();
            Assert.Equal(offers.Count, buys.Length);
            every.AddRange(buys);
            for (int i = 0; i < offers.Count; i++)
            {
                if (!ArcanaDuel.Art.NewLook.On) Assert.Equal($"{tab}:{i}", AutomationProperties.GetHelpText(buys[i]));      // the seam call: Lobby.BuySpell(tab, i); in the new look the real bazaar below clicks it
                Assert.Equal($"Buy_{offers[i].Spell.Id}", Id(buys[i]));
                Assert.Equal($"Buy {offers[i].Price}", Sta.Said(buys[i]));                     // and the price on the button is that tile's own
            }
        }
        // CONTROL: a card on two tabs has two buttons whose seam calls differ (id alone could not tell them apart) and whose prices differ.
        var twice = found.SchoolSpells.Concat(found.UniversalSpells).Concat(found.OtherSpells).GroupBy(o => o.Spell.Id).First(g => g.Select(o => o.Price).Distinct().Count() > 1).Key;
        var twin = every.Where(b => Id(b) == $"Buy_{twice}").ToArray();
        Assert.True(twin.Length >= 2);
        if (!ArcanaDuel.Art.NewLook.On) Assert.Equal(twin.Length, twin.Select(b => AutomationProperties.GetHelpText(b)).Distinct().Count());
        Assert.True(twin.Select(b => Sta.Said(b)).Distinct().Count() >= 2);
    });

    // ---------------------------------------------------------------- G16 + G17 + G19: the dungeon prize and the chest

    [Fact]
    public void G16_the_dungeon_prize_refuses_Move_on_until_a_piece_of_each_list_and_a_pack_kind_are_taken() => Sta.Run(() =>
    {
        using var lobby = HostLobby.Alone(Pack, "Zed", new DuelChoices(), out _)!;
        var pack = PooledPack();
        var coop = RogueShots.CoopView();
        var me = coop.Me with { Level = 20 };
        var node = Runs.NextNodes(me)[0] with { Kind = EventKind.Dungeon, Level = 20 };
        var prize = RunEvents.DungeonRewards(me, node, pack);
        var lists = prize.GearPicks.Where(l => l.Count > 0).ToArray();
        Assert.True(lists.Length >= 2 && prize.Packs.Count >= 2);
        var view = coop with { Me = me, Phase = RoguePhase.AtNode, NodeKind = EventKind.Dungeon, DungeonPrize = prize };
        var ui = new CoopNodeState();
        var page = RogueScreens.CoopNode(view, 0, lobby, pack, ui);
        Sta.Layout(page, 1280, 720);
        var leave = Btn(page, "TakePrize");
        void Again() { Sta.Layout(page, 1280, 720); leave = Btn(page, "TakePrize"); }          // a page of the new look is drawn again by a click
        Assert.False(leave.IsEnabled);                                                    // nothing taken yet
        Assert.NotNull(leave.ToolTip);
        Click(Btn(page, $"TakeGear_{lists[0][0]}"));
        Again();
        Assert.False(leave.IsEnabled);                                                    // one list of two: still shut
        Click(Btn(page, $"TakeGear_{lists[1][0]}"));
        Again();
        Assert.False(leave.IsEnabled);                                                    // both lists taken, no pack: still shut (CONTROL: pieces alone do not open it)
        Click(Btn(page, $"Pack_{prize.Packs[0].Kind}"));
        Again();
        Assert.True(leave.IsEnabled, $"{leave.ToolTip}");                                // CONTROL: everything taken opens it
        if (!ArcanaDuel.Art.NewLook.On) Assert.Null(leave.ToolTip);
        // CONTROL: a pack taken but a list of gear still untaken is shut too (each of the two conditions can fail on its own).
        var packFirst = RogueScreens.CoopNode(view, 0, lobby, pack, new CoopNodeState());
        Sta.Layout(packFirst, 1280, 720);
        Click(Btn(packFirst, $"Pack_{prize.Packs[0].Kind}"));
        Sta.Layout(packFirst, 1280, 720);
        Click(Btn(packFirst, $"TakeGear_{lists[0][0]}"));
        Sta.Layout(packFirst, 1280, 720);
        Assert.False(Btn(packFirst, "TakePrize").IsEnabled);
        Click(Btn(packFirst, $"TakeGear_{lists[1][0]}"));
        Sta.Layout(packFirst, 1280, 720);
        Assert.True(Btn(packFirst, "TakePrize").IsEnabled);
        // The page built again from a newer view keeps it open (what was taken is remembered).
        var again = RogueScreens.CoopNode(view, 0, lobby, pack, ui);
        Sta.Layout(again, 1280, 720);
        Assert.True(Btn(again, "TakePrize").IsEnabled);
        // CONTROL: a fresh page of the same prize is shut again.
        var fresh = RogueScreens.CoopNode(view, 0, lobby, pack, new CoopNodeState());
        Sta.Layout(fresh, 1280, 720);
        Assert.False(Btn(fresh, "TakePrize").IsEnabled);
        // [task 7.9] Taken: the button is Move on again. A prize of which something is still open does not offer it.
        var gone = RogueScreens.CoopNode(view with { Took = new[] { lists[0][0], lists[1][0], "pack:" + prize.Packs[0].Kind } }, 0, lobby, pack, ui);
        Sta.Layout(gone, 1280, 720);
        Assert.True(Btn(gone, "NodeLeave").IsEnabled);
        Assert.False(Has(fresh, "NodeLeave"));
    });

    [Fact]
    public void G17_a_take_greys_its_own_button_and_the_rest_of_its_list_and_G19_the_Equip_tick_starts_on_and_can_be_turned_off() => Sta.Run(() =>
    {
        using var lobby = HostLobby.Alone(Pack, "Zed", new DuelChoices(), out _)!;
        var pack = PooledPack();
        var coop = RogueShots.CoopView();
        var me = coop.Me with { Level = 20 };
        var node = Runs.NextNodes(me)[0] with { Kind = EventKind.Treasure, Level = 20 };
        var chest = RunEvents.Chest(me, node, pack);
        Assert.True(chest.GearPicks.Count >= 2);
        var view = coop with { Me = me, Phase = RoguePhase.AtNode, NodeKind = EventKind.Treasure, Node = node, Chest = chest };
        var ui = new CoopNodeState();
        var page = RogueScreens.CoopNode(view, 0, lobby, pack, ui);
        Sta.Layout(page, 1280, 720);
        Assert.All(chest.GearPicks, id => Assert.True(Btn(page, $"TakeGear_{id}").IsEnabled));
        Assert.True(Sta.On(Sta.Part(page, "EquipGear")));                                                     // the setting's default: on
        string took = chest.GearPicks[0];
        Click(Btn(page, $"TakeGear_{took}"));
        Sta.Layout(page, 1280, 720);
        Assert.False(Btn(page, $"TakeGear_{took}").IsEnabled);                           // the taken one can not be clicked again
        Assert.Equal("Taken", Sta.Said(Btn(page, $"TakeGear_{took}")));
        Assert.All(chest.GearPicks.Skip(1), id => Assert.False(Btn(page, $"TakeGear_{id}").IsEnabled));
        // CONTROL: before any take every button was on (above); a fresh page of the same chest is on again.
        var fresh = RogueScreens.CoopNode(view, 0, lobby, pack, new CoopNodeState());
        Sta.Layout(fresh, 1280, 720);
        Assert.All(chest.GearPicks, id => Assert.True(Btn(fresh, $"TakeGear_{id}").IsEnabled));
        // The tick turned off stays off when the page is built again from a newer view (it is the page's own choice; the window keeps the state).
        var kept = new CoopNodeState();
        var first = RogueScreens.CoopNode(view, 0, lobby, pack, kept);
        Sta.Layout(first, 1280, 720);
        Sta.Tick(first, "EquipGear", false);
        var second = RogueScreens.CoopNode(view, 0, lobby, pack, kept);
        Sta.Layout(second, 1280, 720);
        Assert.False(Sta.On(Sta.Part(second, "EquipGear")));
        Assert.True(Sta.On(Sta.Part(page, "EquipGear")));        // CONTROL: the page of the other state still has it on
    });

    // ---------------------------------------------------------------- G9: the campfire

    [Fact]
    public void G9_the_campfire_offers_Rest_Fill_potion_or_Strengthen_and_neither_is_automatic_and_a_choice_greys_both() => Sta.Run(() =>
    {
        using var lobby = HostLobby.Alone(Pack, "Zed", new DuelChoices(), out _)!;
        var coop = RogueShots.CoopView();
        var view = coop with { Phase = RoguePhase.AtNode, NodeKind = EventKind.Campfire, Node = Runs.NextNodes(coop.Me)[0] };
        var ui = new CoopNodeState();
        var page = RogueScreens.CoopNode(view, 0, lobby, Pack, ui);
        Sta.Layout(page, 1280, 720);
        Assert.True(Btn(page, "CampRest").IsEnabled);
        Assert.True(Btn(page, "CampStrengthen").IsEnabled);
        Assert.DoesNotContain(Words(page), w => w.Contains("every wizard is mended", StringComparison.Ordinal));      // no auto rest any more
        Assert.Contains(Words(page), w => w.Contains("Choose one of the three", StringComparison.Ordinal));
        Click(Btn(page, "CampRest"));
        Assert.False(Btn(page, "CampRest").IsEnabled);
        Assert.False(Btn(page, "CampStrengthen").IsEnabled);
        // The page built again keeps the choice (CONTROL: a fresh state has both on).
        var again = RogueScreens.CoopNode(view, 0, lobby, Pack, ui);
        Sta.Layout(again, 1280, 720);
        Assert.False(Btn(again, "CampStrengthen").IsEnabled);
        Assert.Contains(Words(again), w => w.Contains("You chose: Rest", StringComparison.Ordinal));
        Assert.DoesNotContain(Words(again), w => w.Contains("Choose one of the three", StringComparison.Ordinal));
        var fresh = RogueScreens.CoopNode(view, 0, lobby, Pack, new CoopNodeState());
        Sta.Layout(fresh, 1280, 720);
        Assert.True(Btn(fresh, "CampStrengthen").IsEnabled);
    });

    // ---------------------------------------------------------------- G7: the deck, in the bazaar and in the backpack

    [Fact]
    public void G7_the_bazaar_Edit_deck_button_asks_the_window_and_the_party_backpack_Deck_tab_edits_but_never_sells_gear() => Sta.Run(() =>
    {
        using var lobby = HostLobby.Alone(Pack, "Zed", new DuelChoices(), out _)!;
        var (view, pack, _) = PooledBazaar(6, 100);
        int asked = 0;
        var page = RogueScreens.CoopNode(view, 0, lobby, pack, Ui("Cards"), () => asked++);
        Sta.Layout(page, 1280, 720);
        Click(Btn(page, "BazaarEditDeck"));
        Assert.Equal(1, asked);
        // The backpack of a party run: the Deck tab now has Edit deck (and tells the window), and [task 7.9] Clear, as in a solo run.
        int wanted = 0;
        var popup = new BackpackPopup(view.Me, PlaySpeed.Normal, BackpackPopup.Tab.Deck, pack, false, false, true, new PartyBackpack(_ => { }, _ => { }));
        popup.DeckEditWanted += () => wanted++;
        Sta.Layout(popup, 1280, 720);
        Click(Btn(popup, "BackpackEditDeck"));
        Assert.Equal(1, wanted);
        Assert.True(Has(popup, "BackpackClearDeck"));
        // [user 2026-12-21, N-q57] The backpack sells gear in a party run too.
        string piece = view.Shop!.GearRow1[0];
        var withBag = view.Me with { GearBag = new[] { piece } };
        var party = new BackpackPopup(withBag, PlaySpeed.Normal, BackpackPopup.Tab.Gear, pack, false, false, true, new PartyBackpack(_ => { }, _ => { }));
        Sta.Layout(party, 1280, 720);
        Assert.True(Btn(party, $"GearSell_{piece}").IsEnabled);
        // [task 7.9] The Save tab of a run with others says what is true there and only leaves; CONTROL: a solo run has its three buttons. The save copies are the host's.
        int left = 0;
        var save = new BackpackPopup(withBag, PlaySpeed.Normal, BackpackPopup.Tab.Save, pack, party: new PartyBackpack(_ => { }, _ => { })) { Online = RunWords.OnlineSave(coop: true, host: false) };
        save.QuitWanted += () => left++;
        Sta.Layout(save, 1280, 720);
        Assert.False(Has(save, "BackpackSave") || Has(save, "BackpackEndRun"));
        Click(Btn(save, "BackpackLeaveRun"));
        Assert.Equal(1, left);
        var soloSave = new BackpackPopup(withBag, PlaySpeed.Normal, BackpackPopup.Tab.Save, pack);
        Sta.Layout(soloSave, 1280, 720);
        Assert.True(Has(soloSave, "BackpackSave") && Has(soloSave, "BackpackEndRun") && !Has(soloSave, "BackpackLeaveRun"));
        var settings = new BackpackPopup(withBag, PlaySpeed.Normal, BackpackPopup.Tab.Settings, pack, party: new PartyBackpack(_ => { }, _ => { }));
        Sta.Layout(settings, 1280, 720);
        Assert.True(Has(settings, "BackpackAddWon_On") && Has(settings, "BackpackEquipGear_On") && !Has(settings, "BackpackKeepCopy_On"));
        var solo = new BackpackPopup(withBag, PlaySpeed.Normal, BackpackPopup.Tab.Gear, pack, false, false, true);
        Sta.Layout(solo, 1280, 720);
        Assert.True(Btn(solo, $"GearSell_{piece}").IsEnabled);
    });

    // ---------------------------------------------------------------- G6 + G8: the sell panels and the combine panel

    [Fact]
    public void G6_the_bazaar_lists_the_cards_and_gear_to_sell_and_G8_the_combine_panel_lists_the_upgrades_and_the_campfire_has_it_too() => Sta.Run(() =>
    {
        using var lobby = HostLobby.Alone(Pack, "Zed", new DuelChoices(), out _)!;
        var (view, pack, _) = PooledBazaar(6, 100);
        var a = pack.Spells.First(s => s.VersionOf is null && s.HasVersions && s.Level is not null);
        string piece = view.Shop!.GearRow1[0];
        var me = view.Me with { GearBag = new[] { piece }, Collection = new Dictionary<string, int>(view.Me.Collection) { [a.Id] = 3 } };
        var full = view with { Me = me };
        var gear = RogueScreens.CoopNode(full, 0, lobby, pack, Ui("Sell"));
        Sta.Layout(gear, 1280, 720);
        var cards = RogueScreens.CoopNode(full, 0, lobby, pack, Ui("Sell", SellTab.Collection));
        Sta.Layout(cards, 1280, 720);
        var page = RogueScreens.CoopNode(full, 0, lobby, pack, Ui("Cards"));
        Sta.Layout(page, 1280, 720);
        var sell = Btn(cards, $"BazaarSell_{a.Id}");
        Assert.Equal($"Sell {Bazaar.SpellSellPrice(me, pack, a)}", Sta.Said(sell));          // the price is Play's, for this wizard
        Assert.True(Has(gear, $"BazaarSellGear_{piece}"));
        Assert.Equal($"Sell {Bazaar.GearSellPrice(RunGear.Price(pack.GearById(piece)))}", Sta.Said(Btn(gear, $"BazaarSellGear_{piece}")));
        Assert.NotEmpty(Bazaar.CombineOptions(me, pack));
        foreach (var option in Bazaar.CombineOptions(me, pack)) Assert.True(Has(page, $"Combine_{option.Upgrade.Id}"));
        foreach (var dest in new[] { "Collection", "MainDeck", "Treasure" }) Assert.True(Has(page, $"CombineDest_{dest}"));
        Assert.DoesNotContain("You have no 3 copies yet.", Words(page));
        // Item 9: each Combine line shows the upgrade card it gives on hover, exactly as the sell rows do (the card is only made when the mouse rests on the line).
        foreach (var option in Bazaar.CombineOptions(me, pack))
        {
            var line = Sta.Part(page, $"CombineCard_{option.Upgrade.Id}") ?? (FrameworkElement)Btn(page, $"Combine_{option.Upgrade.Id}").Parent;
            var tip = Assert.IsType<ToolTip>(line.ToolTip);
            Assert.Null(tip.Content);
            var opening = (ToolTipEventArgs)typeof(ToolTipEventArgs).GetConstructor(System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance, new[] { typeof(bool) })!.Invoke(new object[] { true });
            opening.RoutedEvent = FrameworkElement.ToolTipOpeningEvent;
            line.RaiseEvent(opening);
            Assert.Equal(option.Upgrade.Letter, Assert.IsType<CardControl>(tip.Content).Letter);
        }
        // CONTROL: a wizard with no spare card and an empty bag sells nothing and offers nothing to combine, but the combine board is still on the page (item 8).
        var (bare, _, _) = PooledBazaar(6, 100);
        var nothing = bare with { Me = bare.Me with { GearBag = Array.Empty<string>(), Collection = new Dictionary<string, int>() } };
        var noSale = RogueScreens.CoopNode(nothing, 0, lobby, pack, Ui("Sell"));
        Sta.Layout(noSale, 1280, 720);
        Assert.Empty(Ids(noSale, "BazaarSellGear_"));
        var none = RogueScreens.CoopNode(nothing, 0, lobby, pack, Ui("Cards"));
        Sta.Layout(none, 1280, 720);
        Assert.Empty(Ids(none, "Combine_"));
        Assert.Empty(Ids(none, "CombineDest_"));
        AssertCombineHead(Words(none));
        Assert.Contains("You have no 3 copies yet.", Words(none));
        // The campfire has the combine panel too (and no sell panel), empty or not.
        var campNone = RogueScreens.CoopNode(bare with { NodeKind = EventKind.Campfire, Node = Runs.NextNodes(bare.Me)[0], Shop = null, Me = bare.Me with { Collection = new Dictionary<string, int>() } }, 0, lobby, pack, new CoopNodeState());
        Sta.Layout(campNone, 1280, 720);
        Assert.Empty(Ids(campNone, "Combine_"));
        AssertCombineHead(Words(campNone));
        Assert.Contains("You have no 3 copies yet.", Words(campNone));
        var camp = RogueScreens.CoopNode(full with { NodeKind = EventKind.Campfire, Node = Runs.NextNodes(bare.Me)[0], Shop = null }, 0, lobby, pack, new CoopNodeState());
        Sta.Layout(camp, 1280, 720);
        foreach (var option in Bazaar.CombineOptions(me, pack)) Assert.True(Has(camp, $"Combine_{option.Upgrade.Id}"));
        Assert.Empty(Ids(camp, "BazaarSell"));
    });

    // ---------------------------------------------------------------- the REAL windows: which seam each click calls

    /// <summary>The window's page, laid out, has an element with this id (a page built from a lobby event is only a tree until it is laid out).</summary>
    private static bool PageHas(MainWindow w, string id) { var page = (FrameworkElement)w.Content; Sta.Layout(page, 1280, 720); return Has(page, id); }

    private static ButtonBase BtnIn(DependencyObject root, string id) => All<ButtonBase>(root).First(b => Id(b) == id);

    /// <summary>[task 7.8, user 2026-12-21: "yes add the stash to online bazaars too. any updates to solo should also be in online"] The bazaar of a party has the stash, the Equip tick with its question, the place of a
    /// bought card and the line about the last deal, on two real windows; the other computer holds the same run.</summary>
    [Fact]
    public void A_real_party_bazaar_has_the_stash_the_equip_tick_with_its_question_the_place_of_a_card_and_the_line_of_the_last_deal()
    {
        Sta.Run(() =>
        {
            var (host, guest) = Joined();
            var asked = new List<string>();
            try
            {
                var (seed, path) = PathTo(host, EventKind.Bazaar, v => v.Shop!.GearOffers.Any(o => Pack.GearById(o.Id).Level <= v.Me.Level));
                Started(seed, host, guest);
                GiveGold(host, guest, 5000);
                Walk(host, guest, path);
                Assert.True(Sta.Pump(() => OnPage(host, "Bazaar") && OnPage(guest, "Bazaar"), Wait), "both windows are at the bazaar");
                var pack = host.MultiPack;
                Run Run0() => host.Lobby!.RogueState!.RunOf(0);
                Run There() => guest.Lobby!.RogueState!.RunOf(0);
                string Line() { var page = Page<RogueBoardPage>(host); return Sta.Said(Sta.Part(page, "BazaarNote")); }

                // The stash: put in, all, back again.
                int purse = Run0().Gold;
                Press(host, "BazaarTab_Stash");
                Press(host, "StashPut_50");
                Assert.True(Sta.Pump(() => Run0().Stashed == 50 && There().Stashed == 50, Wait));
                Assert.True(Sta.Pump(() => Line() == "You put 50 gold in your stash.", Wait), Line());
                Assert.Equal("Stashed this run: 50 gold", Sta.Said(Sta.Part(Page<RogueBoardPage>(host), "StashLine")));
                Press(host, "StashBack");
                Assert.True(Sta.Pump(() => There().Stashed == 0 && There().Gold == purse, Wait));
                Assert.True(Sta.Pump(() => !BtnIn(Page<RogueBoardPage>(host), "StashBack").IsEnabled, Wait), "nothing left to take back");

                Press(host, "BazaarTab_Gear");
                // The tick is on, as the setting: the piece is worn at once and no question is asked for a free slot.
                Sketch.Answer = text => { asked.Add(text); return true; };
                var offers = host.MultiView!.Shop!.GearOffers;
                var first = offers.First(o => Bazaar.WouldReplace(Run0(), host.MultiView.Shop, pack, o.Id, true) is null && pack.GearById(o.Id).Level <= Run0().Level);
                Press(host, $"BazaarBuyGear_{first.Id}");
                Assert.True(Sta.Pump(() => There().GearWorn.Contains(first.Id), Wait), "worn on the other computer too");
                Assert.True(Sta.Pump(() => Line() == $"You bought {pack.GearById(first.Id).Name} and put it on.", Wait), Line());
                Assert.Empty(asked);

                // A card goes where the setting says: the main deck.
                Assert.True(Runs.DefaultDestination(((Settings)typeof(MainWindow).GetField("_settings", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(host)!).AddWonCardsToDeck) == CardDestination.MainDeck);
                var stock = host.MultiView!.Shop!;
                int at = Enumerable.Range(0, stock.SchoolSpells.Count).First(i => DeckRules.Copies(Run0().Deck!, stock.SchoolSpells[i].Spell.Id, false) == 0);
                var card = stock.SchoolSpells[at].Spell;
                Press(host, "BazaarTab_Cards");
                if (ArcanaDuel.Art.NewLook.On) Click(All<ButtonBase>(Page<RogueBoardPage>(host)).Where(b => Id(b).StartsWith("Buy_", StringComparison.Ordinal)).ElementAt(at));
                else Click(All<ButtonBase>(Page<RogueBoardPage>(host)).Single(b => AutomationProperties.GetHelpText(b) == $"school:{at}"));
                Assert.True(Sta.Pump(() => DeckRules.Copies(There().Deck!, card.Id, false) == 1, Wait), "the card is in the main deck");
                Assert.True(Sta.Pump(() => Line().Contains(card.Name), Wait), Line());
            }
            finally { Sketch.Answer = null; guest.SaveAndClose(); host.SaveAndClose(); }
        });
    }

    /// <summary>[task 7.8] A piece in the way: the page asks, and the answer travels (sold, or into the bag); with the tick off nothing is asked. No sockets: the choice of the page is what the lobby gets.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_piece_that_replaces_one_asks_first_at_a_party_bazaar(bool sell) => Sta.Run(() =>
    {
        var (host, guest) = Joined();
        var asked = new List<string>();
        try
        {
            var (seed, path) = PathTo(host, EventKind.Bazaar, v => v.Shop!.GearOffers.Any(o => Pack.GearById(o.Id).Level <= v.Me.Level));
            Started(seed, host, guest);
            GiveGold(host, guest, 5000);
            var pack = host.MultiPack;
            Walk(host, guest, path);
            Assert.True(Sta.Pump(() => OnPage(host, "Bazaar") && OnPage(guest, "Bazaar"), Wait));
            Run Run0() => host.Lobby!.RogueState!.RunOf(0);
            // The wizard wears a piece of the slot of one on the shelves, on both computers.
            var shop = host.MultiView!.Shop!;
            var (offer, old, wearing) = (from o in shop.GearOffers from g in pack.Gear
                                         where g.Slot == pack.GearById(o.Id).Slot && g.Id != o.Id && RunGear.IsReal(g) && RunGear.FitsSchool(g, Run0().School) && g.Level <= Run0().Level
                                         let run = RunGear.Gain(Run0(), pack, g.Id, equip: true)
                                         where Bazaar.WouldReplace(run, shop, pack, o.Id, true)?.Old.Id == g.Id
                                         select (o, g, run)).First();
            foreach (var w in new[] { host, guest })
            {
                var member = ((System.Collections.IEnumerable)typeof(RogueSession).GetField("_party", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(w.Lobby!.RogueState!)!).Cast<object>()
                    .First(m => (int)m.GetType().GetProperty("Id")!.GetValue(m)! == 0);
                member.GetType().GetProperty("Run")!.SetValue(member, wearing);
            }
            host.Lobby!.PutInStash(10);          // the page is told of it
            Assert.True(Sta.Pump(() => host.MultiView!.Me.GearWorn.Contains(old.Id), Wait));
            Sketch.Answer = text => { asked.Add(text); return sell; };
            Press(host, $"BazaarBuyGear_{offer.Id}");
            Assert.True(Sta.Pump(() => guest.Lobby!.RogueState!.RunOf(0).GearWorn.Contains(offer.Id), Wait));
            Assert.Contains(old.Name, Assert.Single(asked));
            Assert.Equal(!sell, Run0().GearBag.Contains(old.Id));
        }
        finally { Sketch.Answer = null; guest.SaveAndClose(); host.SaveAndClose(); }
    });

    /// <summary>[user 2026-12-22] The Equip tick goes with the sale of a worn piece: on, the best piece of the bag takes its place on both computers.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Selling_a_worn_piece_at_a_party_bazaar_sends_what_the_Equip_tick_says(bool equip) => Sta.Run(() =>
    {
        var (host, guest) = Joined();
        try
        {
            var (seed, path) = PathTo(host, EventKind.Bazaar, v => v.Shop is not null);
            Started(seed, host, guest);
            Walk(host, guest, path);
            Assert.True(Sta.Pump(() => OnPage(host, "Bazaar") && OnPage(guest, "Bazaar"), Wait));
            GiveGold(host, guest, 50);
            var run = host.Lobby!.RogueState!.RunOf(0) with { Level = 50 };
            var hats = host.MultiPack.Gear.Where(g => g.Slot == "hat" && RunGear.CanWear(run, g)).Take(2).ToArray();
            run = run with { GearWorn = new[] { hats[0].Id }, GearBag = new[] { hats[1].Id } };
            foreach (var w in new[] { host, guest })
            {
                var member = ((System.Collections.IEnumerable)typeof(RogueSession).GetField("_party", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(w.Lobby!.RogueState!)!).Cast<object>()
                    .First(m => (int)m.GetType().GetProperty("Id")!.GetValue(m)! == 0);
                member.GetType().GetProperty("Run")!.SetValue(member, run);
            }
            host.Lobby!.PutInStash(10);          // the page is told of it
            Assert.True(Sta.Pump(() => host.MultiView!.Me.GearWorn.Contains(hats[0].Id), Wait));
            Sta.Tick(Page<RogueBoardPage>(host), "EquipGear", equip);
            Sketch.Answer = _ => true;
            Press(host, "BazaarTab_Sell");
            Press(host, $"BazaarSellWorn_{hats[0].Id}");
            foreach (var w in new[] { host, guest })
            {
                Assert.True(Sta.Pump(() => !w.Lobby!.RogueState!.RunOf(0).GearWorn.Contains(hats[0].Id), Wait));
                Assert.Equal(equip ? new[] { hats[1].Id } : Array.Empty<string>(), w.Lobby!.RogueState!.RunOf(0).GearWorn);
            }
        }
        finally { Sketch.Answer = null; guest.SaveAndClose(); host.SaveAndClose(); }
    });

    [Fact]
    public void Seams_at_a_real_bazaar_gear_potion_exact_spell_sell_spell_sell_gear_and_combine_each_change_the_run_on_both_computers()
    {
        Sta.Run(() =>
        {
            var (host, guest) = Joined();
            try
            {
                var (seed, path) = PathTo(host, EventKind.Bazaar, v => v.Shop!.GearOffers.Any(o => Pack.GearById(o.Id).Level <= v.Me.Level));
                Started(seed, host, guest);
                GiveGold(host, guest, 5000);
                var pack = host.MultiPack;
                var a = pack.Spells.First(s => s.VersionOf is null && s.HasVersions && s.Level is not null);
                foreach (var w in new[] { host, guest }) w.Lobby!.RogueState!.GiveCardsForTest(0, a.Id, 5);
                Walk(host, guest, path);
                Assert.True(Sta.Pump(() => OnPage(host, "Bazaar") && OnPage(guest, "Bazaar"), Wait), "both windows are at the bazaar");
                int guestGold = host.Lobby!.RogueState!.RunOf(1).Gold;
                var shop = host.MultiView!.Shop!;
                var run0 = () => host.Lobby!.RogueState!.RunOf(0);
                Page<RogueBoardPage>(host);

                // G2: with the Equip tick off a gear Buy puts that piece in the bag and charges the offer's price, on the guest's computer too.
                var offer = shop.GearOffers[0];
                int gold = run0().Gold;
                Sta.Tick(Page<RogueBoardPage>(host), "EquipGear", false);
                Press(host, $"BazaarBuyGear_{offer.Id}");
                Assert.True(Sta.Pump(() => run0().GearBag.Contains(offer.Id) && guest.Lobby!.RogueState!.RunOf(0).GearBag.Contains(offer.Id), Wait), "the gear is in the bag on both");
                Assert.Equal(gold - offer.Price, run0().Gold);

                // G4: the Buy of a tile on the Universal (or Other) tab buys THAT tile: its spell joins the collection and its own price is charged.
                var list = host.MultiView!.Shop!.UniversalSpells.Count > 1 ? host.MultiView.Shop.UniversalSpells : host.MultiView.Shop.OtherSpells;
                string tab = ReferenceEquals(list, host.MultiView.Shop.UniversalSpells) ? "Universal" : "Other";
                var pick = list[^1];
                gold = run0().Gold;
                int had = run0().Collection.GetValueOrDefault(pick.Spell.Id);
                Press(host, "BazaarTab_Cards");
                Press(host, $"BazaarTab_{tab}");
                Page<RogueBoardPage>(host);
                var shelf = ArcanaDuel.Art.NewLook.On ? Page<RogueBoardPage>(host) : All<FrameworkElement>((DependencyObject)host.Content).Single(w => Id(w) == $"BazaarShelf_{tab}");
                var tile = All<ButtonBase>(shelf).Where(b => Id(b).StartsWith("Buy_", StringComparison.Ordinal)).ToArray()[list.Count - 1];
                if (!ArcanaDuel.Art.NewLook.On) Assert.Equal($"{tab.ToLowerInvariant()}:{list.Count - 1}", AutomationProperties.GetHelpText(tile));
                Click(tile);
                Assert.True(Sta.Pump(() => run0().Collection.GetValueOrDefault(pick.Spell.Id) > had, Wait), "the clicked tile's spell was bought");
                Assert.Equal(gold - pick.Price, run0().Gold);

                // G3: the purple potion: a drink and a filled bottle reach both computers.
                foreach (var w in new[] { host, guest }) w.Lobby!.RogueState!.WoundForTest(0, 1);
                Press(host, "RerollShelves");
                Assert.True(Sta.Pump(() => host.MultiView!.Me.Health == 1 && host.MultiView.Rerolls == 1, Wait), "the wound shows");
                Page<RogueBoardPage>(host);
                Press(host, "Potion");
                Assert.True(Sta.Pump(() => run0().FullBottles == 0 && guest.Lobby!.RogueState!.RunOf(0).FullBottles == 0 && host.MultiView!.Me.FullBottles == 0, Wait), "the bottle was drunk on both");
                Assert.Equal(RunGear.MaxHealth(run0()), guest.Lobby!.RogueState!.RunOf(0).Health);
                gold = run0().Gold;
                Press(host, "BazaarTab_Potions");
                Press(host, "BazaarFill");
                Assert.True(Sta.Pump(() => run0().FullBottles == 1 && guest.Lobby!.RogueState!.RunOf(0).FullBottles == 1, Wait), "the bottle was filled on both");
                Assert.Equal(gold - RunPotion.FillPrice(run0().Level), run0().Gold);

                // G6: sell a spare card (the five copies are free) and the piece just bought.
                gold = run0().Gold;
                int copies = run0().Collection[a.Id];
                int spellPrice = Bazaar.SpellSellPrice(run0(), pack, a);
                Press(host, "BazaarTab_Sell");
                Press(host, "BazaarSellTab_Collection");
                Page<RogueBoardPage>(host);
                Press(host, $"BazaarSell_{a.Id}");
                Assert.True(Sta.Pump(() => run0().Collection.GetValueOrDefault(a.Id) == copies - 1, Wait), "one copy sold");
                Assert.Equal(gold + spellPrice, run0().Gold);
                gold = run0().Gold;
                int gearPrice = Bazaar.GearSellPrice(RunGear.Price(pack.GearById(offer.Id)));
                Page<RogueBoardPage>(host);
                Press(host, "BazaarSellTab_Gear");
                Assert.True(Sta.Pump(() => PageHas(host, $"BazaarSellGear_{offer.Id}"), Wait));
                Press(host, $"BazaarSellGear_{offer.Id}");
                Assert.True(Sta.Pump(() => !run0().GearBag.Contains(offer.Id) && !guest.Lobby!.RogueState!.RunOf(0).GearBag.Contains(offer.Id), Wait), "the piece was sold on both");
                Assert.Equal(gold + gearPrice, run0().Gold);

                // G8: combine three of A into one upgrade, free; then the same page drawn from the new run.
                var option = Bazaar.CombineOptions(run0(), pack).First(o => o.Base.Id == a.Id);
                gold = run0().Gold;
                int aBefore = run0().Collection[a.Id];
                Press(host, "BazaarTab_Cards");
                Assert.True(Sta.Pump(() => PageHas(host, $"Combine_{option.Upgrade.Id}"), Wait));
                Press(host, $"Combine_{option.Upgrade.Id}");
                Assert.True(Sta.Pump(() => run0().Collection.GetValueOrDefault(option.Upgrade.Id) >= 1, Wait), "the upgrade was made");
                Assert.Equal(aBefore - Bazaar.CombineCopies, run0().Collection.GetValueOrDefault(a.Id));
                Assert.Equal(gold, run0().Gold);                                          // free
                Assert.True(Sta.Pump(() => guest.Lobby!.RogueState!.RunOf(0).Collection.GetValueOrDefault(option.Upgrade.Id) >= 1, Wait), "and on the guest's computer");
                // CONTROL: the guest's own wizard never moved: the host's deals did not touch its gold, bag or collection.
                Assert.Equal(guestGold, host.Lobby!.RogueState!.RunOf(1).Gold);
                Assert.Empty(host.Lobby.RogueState.RunOf(1).GearBag);
                Assert.Equal(0, host.Lobby.RogueState.RunOf(1).Collection.GetValueOrDefault(option.Upgrade.Id));
            }
            finally { Finish(guest, host); }
        });
    }

    [Fact]
    public void Seams_at_a_real_campfire_Strengthen_gives_XP_and_Rest_mends_and_a_choice_is_taken_once()
    {
        Sta.Run(() =>
        {
            var (host, guest) = Joined();
            try
            {
                var (seed, path) = PathTo(host, EventKind.Campfire);
                Started(seed, host, guest);
                Walk(host, guest, path);
                Assert.True(Sta.Pump(() => OnPage(host, "Campfire") && OnPage(guest, "Campfire"), Wait), "both windows are at the campfire");
                var run0 = () => host.Lobby!.RogueState!.RunOf(0);
                var run1 = () => host.Lobby!.RogueState!.RunOf(1);
                long xp0 = run0().Xp, xp1 = run1().Xp;
                int level0 = run0().Level;
                int health1 = run1().Health;
                // The host strengthens (XP rises on both computers); the guest has not chosen, so its wizard did not move: no auto rest, no shared effect.
                Press(host, "CampStrengthen");
                Assert.True(Sta.Pump(() => run0().Xp != xp0 || run0().Level > level0, Wait), $"Strengthen gave XP (xp {xp0} -> {run0().Xp}, level {level0} -> {run0().Level})");
                Assert.True(Sta.Pump(() => guest.Lobby!.RogueState!.RunOf(0).Xp == run0().Xp, Wait), "and the same on the guest's computer");
                Assert.Equal(xp1, run1().Xp);
                Assert.Equal(health1, run1().Health);
                // [F3 part 2] A level Strengthen reaches brings its card pick before the fire's page comes back.
                if (run0().Level > level0)
                {
                    Assert.True(Sta.Pump(() => host.Content is RewardPickPage, Wait), "the level reached brings its card pick");
                    while (host.Content is RewardPickPage) TakeOffer(host);
                }
                // The host's page greys both buttons; the guest's are still on (CONTROL).
                var hostPage = Page<RogueBoardPage>(host);
                Assert.False(BtnIn(hostPage, "CampRest").IsEnabled);
                Assert.False(BtnIn(hostPage, "CampStrengthen").IsEnabled);
                Assert.True(Btn(Page<RogueBoardPage>(guest), "CampStrengthen").IsEnabled);
                // The guest rests: its health is what Play's rest gives (nothing changes for the host).
                Press(guest, "CampRest");
                Assert.True(Sta.Pump(() => host.Lobby!.RogueState!.RunOf(1).Health >= health1, Wait));
                Assert.Equal(xp1, run1().Xp);                                             // Rest gave no XP
            }
            finally { Finish(guest, host); }
        });
    }

    [Fact]
    public void Seams_at_a_real_chest_the_ticked_take_wears_the_piece_and_the_unticked_take_keeps_it_in_the_bag()
    {
        Sta.Run(() =>
        {
            var (host, guest) = Joined();
            try
            {
                var (seed, path) = PathTo(host, EventKind.Treasure);
                Started(seed, host, guest);
                Walk(host, guest, path);
                Assert.True(Sta.Pump(() => OnPage(host, "Chest") && OnPage(guest, "Chest"), Wait), "both windows are at the chest");
                // The host leaves the tick on (the default): TakeGearEquipped puts the piece on. The guest turns it off: TakeGear keeps it in the bag.
                string hostPiece = host.MultiView!.Chest!.GearPicks[0], guestPiece = guest.MultiView!.Chest!.GearPicks[0];
                Sta.Tick(Page<RogueBoardPage>(guest), "EquipGear", false);
                Click(Btn(Page<RogueBoardPage>(host), $"TakeGear_{hostPiece}"));
                Click(Btn(Page<RogueBoardPage>(guest), $"TakeGear_{guestPiece}"));
                Assert.True(Sta.Pump(() => host.Lobby!.RogueState!.RunOf(0).GearWorn.Contains(hostPiece) && guest.Lobby!.RogueState!.RunOf(0).GearWorn.Contains(hostPiece), Wait), "worn on both computers");
                Assert.True(Sta.Pump(() => host.Lobby!.RogueState!.RunOf(1).GearBag.Contains(guestPiece), Wait), "the unticked take is in the bag");
                Assert.DoesNotContain(guestPiece, host.Lobby!.RogueState!.RunOf(1).GearWorn);        // CONTROL: the other wizard's piece is NOT worn
                Assert.DoesNotContain(hostPiece, host.Lobby.RogueState.RunOf(0).GearBag);
            }
            finally { Finish(guest, host); }
        });
    }

    [Fact]
    public void Seams_at_a_real_bazaar_Edit_deck_opens_the_editor_and_the_edited_deck_is_the_run_on_both_computers()
    {
        Sta.Run(() =>
        {
            Sketch.Answer = _ => true;
            var (host, guest) = Joined();
            try
            {
                var (seed, path) = PathTo(host, EventKind.Bazaar);
                Started(seed, host, guest);
                Walk(host, guest, path);
                Assert.True(Sta.Pump(() => OnPage(host, "Bazaar") && OnPage(guest, "Bazaar"), Wait), "both windows are at the bazaar");
                var run0 = () => host.Lobby!.RogueState!.RunOf(0);
                var before1 = host.Lobby!.RogueState!.RunOf(1).Deck;
                Press(host, "BazaarTab_Cards");
                Press(host, "BazaarEditDeck");
                Assert.True(Sta.Pump(() => host.Content is DeckEditor, Wait), "the deck editor opened");
                var editor = Page<DeckEditor>(host);
                // Take one card out of the main deck (the editor works on the run's own deck; the ready-made deck of a new wizard is its start).
                var deck = host.MultiView!.Me.Deck ?? DeckRules.Ready(host.MultiPack, host.MultiView.Me.School, DuelFormat.PvE, host.MultiView.Me.Level).First();
                string card = DeckRules.Pile(deck, false).First(c => c?.SpellId is not null).SpellId!;
                Sta.Descendants(editor.Browser).OfType<TextBox>().Last().Text = host.MultiPack.Spell(card).Name;
                Sta.Layout(editor, 1280, 720);
                var live = editor.Browser.Live.Single(l => l.Spell.Id == card).Control;
                live.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Right) { RoutedEvent = System.Windows.Input.Mouse.MouseDownEvent });
                Press(host, "Done");
                Assert.True(Sta.Pump(() => host.Content is RogueBoardPage, Wait), "back at the bazaar");
                Assert.True(Sta.Pump(() => run0().Deck is { } d && DeckRules.Count(d, false) == DeckRules.Count(deck, false) - 1, Wait), "the edited deck is the run's, on the host");
                Assert.True(Sta.Pump(() => guest.Lobby!.RogueState!.RunOf(0).Deck is { } d && DeckRules.Count(d, false) == DeckRules.Count(deck, false) - 1, Wait), "and on the guest's computer");
                // CONTROL: the guest's own deck did not change.
                string Enc(Deck? d) => d is null ? "" : RogueSession.EncodeDeck(d);
                Assert.Equal(Enc(host.Lobby!.RogueState!.RunOf(1).Deck), Enc(guest.Lobby!.RogueState!.RunOf(1).Deck));
                Assert.Equal(Enc(before1), Enc(host.Lobby.RogueState.RunOf(1).Deck));         // the guest's deck is what it was before the host edited
            }
            finally { Sketch.Answer = null; Finish(guest, host); }
        });
    }
}
