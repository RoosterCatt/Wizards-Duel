using System.Reflection;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;
using RogueRun = ArcanaDuel.Play.Roguelike.Run;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>
/// [F3 Wave 2, Gl2D] The online co-op bazaar / campfire / chest / dungeon / deck pages brought up to the solo pages (G2..G9, G16, G17, G19, V6). Every test here builds the page over a REAL lobby with a REAL
/// run session on this computer (<see cref="CoopAt"/>), presses the real board, and reads what Play did to the run: the lobby seam each board calls is proved by its effect, never by a mock. Each has a
/// CONTROL line that makes the check fail when the rule breaks.
/// </summary>
public sealed partial class RogueMultiplayerGlTests
{
    private const int TallW = 1920, TallH = 3600;       // a window tall enough that the whole scrolled board is on screen, so a click lands where the board is

    private static RogueSession StateOf(Lobby lobby) =>
        typeof(Lobby).GetProperty("RogueState", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(lobby) as RogueSession ?? throw new InvalidOperationException("no run session");

    /// <summary>Test seam: changes the run of a member of THIS computer's session (Play offers no setter).</summary>
    private static void SetRunOn(Lobby lobby, int playerId, Func<RogueRun, RogueRun> change)
    {
        var session = StateOf(lobby);
        var party = (System.Collections.IEnumerable)typeof(RogueSession).GetField("_party", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(session)!;
        foreach (object member in party)
        {
            var (id, run) = (member.GetType().GetProperty("Id")!, member.GetType().GetProperty("Run")!);
            if ((int)id.GetValue(member)! == playerId) run.SetValue(member, change((RogueRun)run.GetValue(member)!));
        }
    }

    /// <summary>Test seam: puts a value in a private per-player dictionary of the session (the chest, the shelves) so a page can be built over an offer Play would only make at a deeper level.</summary>
    private static object PrivateMap(RogueSession s, string field) => typeof(RogueSession).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(s)!;

    /// <summary>A lone host in a co-op run (the default pool when <paramref name="pool"/>), moved to the first-row node of <paramref name="kind"/>; a Dungeon has its three fights won so the prize is up.</summary>
    private (HostLobby Lobby, RogueSession Session, MapNode Node) CoopAt(EventKind kind, bool pool = true, Func<RogueRun, RogueRun>? before = null)
    {
        // The first rows are fights, so the place is deeper: a seed with a road of plain Duels to a node of this kind (each fight is won in the session itself, as the shared fight's result would).
        int seed = 0;
        List<MapNode>? road = null;
        List<MapNode>? Walk(RogueSession probe, Dictionary<int, MapNode> map, MapNode at, List<MapNode> so, int depth)
        {
            so = new List<MapNode>(so) { at };
            if (at.Kind == kind && (kind == EventKind.Dungeon || !Runs.LeadsToFight(probe.RunOf(0), at))) return so;
            if (at.Kind != EventKind.Duel || depth > 6) return null;
            foreach (int n in at.Next) if (Walk(probe, map, map[n], so, depth + 1) is { } way) return way;
            return null;
        }
        for (int s = 1; s < 4000 && road is null; s++)
        {
            var probe = RogueSession.StartCoop(1, s, Pack, new[] { (0, "Zed", (string?)"fire") });
            var map = probe.RunOf(0).Map.Nodes.ToDictionary(n => n.Id);
            foreach (var n1 in probe.LegalNodes()) if (road is null && Walk(probe, map, n1, new List<MapNode>(), 0) is { } way) (road, seed) = (way, s);
        }
        Assert.True(road is not null, $"no seed reaches a {kind} over plain duels");
        var found = road![^1];
        var lobby = Host();
        lobby.GoTo(LobbyStep.Roguelike);
        lobby.SetRoguelike(RoguelikeMode.Coop);
        Assert.Null(lobby.StartRoguelike(pool ? SampleContent.DefaultRoguePoolBytes : null, seed));
        var session = StateOf(lobby);
        foreach (var step in road.Take(road.Count - 1))
        {
            session.VotePath(0, step.Id);
            session.MoveTo(session.ResolvePath()!.Value);
            session.ApplyFightResult(true, new Dictionary<int, int> { [0] = session.RunOf(0).Health });
            Assert.Equal(RoguePhase.Choosing, session.Phase);
        }
        if (before is not null) SetRunOn(lobby, 0, before);
        session.VotePath(0, found.Id);
        session.MoveTo(session.ResolvePath()!.Value);
        if (kind == EventKind.Dungeon)
            for (int i = 0; i < RunCoop.DungeonFightCount; i++) session.ApplyFightResult(true, new Dictionary<int, int> { [0] = session.RunOf(0).Health });
        Assert.Equal(RoguePhase.AtNode, session.Phase);
        return (lobby, session, found);
    }

    private static RogueBoardPage PageOf(HostLobby lobby, RogueSession s, CoopNodeState state, bool equipDefault = true, Action? edit = null, Action? redraw = null)
    {
        var view = s.ViewFor(0);
        state.Observe(view);
        return RogueScreens.CoopNode(view, 0, lobby, lobby.RunCards, state, redraw, edit, equipDefault);
    }

    private static void Press(UiHost ui, RogueBoardPage page, string key) { Frame(ui, TallW, TallH); Click(ui, page.Buttons[key]); }

    private static RogueBoardPage Shown(out UiHost ui, HostLobby lobby, RogueSession s, CoopNodeState state, bool equipDefault = true, Action? edit = null, Action? redraw = null)
    {
        var page = PageOf(lobby, s, state, equipDefault, edit, redraw);
        ui = Mount(page, TallW, TallH);
        return page;
    }

    private static IEnumerable<string> KeysWith(RogueBoardPage page, string prefix) => page.Buttons.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal));

    // ---------------------------------------------------------------- G2 + G3 + G5: gear, potion, reroll price

    [Fact]
    public void F3_G2_the_gear_tab_draws_the_stock_rows_with_prices_and_buys_the_exact_piece_into_the_bag_and_an_unaffordable_piece_is_shut()
    {
        var (lobby, s, _) = CoopAt(EventKind.Bazaar, before: r => r with { Gold = 5000 });
        // A level-1 wizard's shelves hold no gear (the rows start higher), so Play's shelves are given two rows and a discount piece, as a deeper bazaar has them.
        var pieces = lobby.RunCards.Gear.Where(g => RunGear.IsReal(g) && !g.SchoolOnly).Take(5).ToArray();
        var rows = s.ViewFor(0).Shop! with
        {
            GearRow1 = pieces.Take(2).Select(g => g.Id).ToArray(), GearRow2 = pieces.Skip(2).Take(2).Select(g => g.Id).ToArray(),
            GearDiscount = new[] { new GearSale(pieces[4].Id, RunGear.Price(pieces[4]) / 2) },
        };
        rows = rows with { GearOffers = rows.GearRow1.Concat(rows.GearRow2).Select(id => new GearSale(id, RunGear.Price(lobby.RunCards.GearById(id)))).Concat(rows.GearDiscount).ToArray() };
        rows = rows with { Gear = rows.GearOffers.Select(o => o.Id).ToArray() };
        SetStock(s, rows);
        var state = new CoopNodeState();
        var page = Shown(out var ui, lobby, s, state);
        var stock = s.ViewFor(0).Shop!;
        Assert.Equal(5, stock.GearOffers.Count);
        Assert.Contains(Words(page), w => w == "Discount");
        Assert.Contains(Words(page), w => w.StartsWith("Was ", StringComparison.Ordinal));
        Assert.Equal("Gear", state.Tab);                                                         // the Gear tab is the first one, as in the solo bazaar
        Assert.Equal(new[] { "BazaarTab_Gear", "BazaarTab_School", "BazaarTab_Universal", "BazaarTab_Other" }, KeysWith(page, "BazaarTab_"));
        Assert.Equal(stock.GearOffers.Select(o => $"BuyGear_{o.Id}"), KeysWith(page, "BuyGear_"));
        Assert.DoesNotContain(Words(page), w => w.Contains("not bought", StringComparison.OrdinalIgnoreCase));    // the old note is gone
        Assert.Empty(KeysWith(page, "Buy_"));                                                    // the Gear tab holds no spell
        foreach (var offer in stock.GearOffers)
        {
            Assert.Equal($"Buy {offer.Price}", page.Buttons[$"BuyGear_{offer.Id}"].Text);       // the price is the stock's own (a discount piece costs less)
            Element? tile = page.Buttons[$"BuyGear_{offer.Id}"];
            while (tile is not null && tile.ToolTip is not HoverTip) tile = tile.Parent;
            Assert.NotNull(tile);                                                                // gear hover shows the full card (ruling EM): a tip on the tile
        }
        var pick = stock.GearOffers[0];
        var before = s.RunOf(0);
        Press(ui, page, $"BuyGear_{pick.Id}");
        var after = s.RunOf(0);
        Assert.Equal(before.Gold - pick.Price, after.Gold);                                     // Play charged this piece's own price
        Assert.Equal(before.GearBag.Count + 1, after.GearBag.Count);
        Assert.Contains(pick.Id, after.GearBag);
        // CONTROL: with no gold the same board is shut with its reason and a press changes nothing.
        SetRunOn(lobby, 0, r => r with { Gold = 0 });
        var poor = Shown(out var poorUi, lobby, s, new CoopNodeState());
        var shut = poor.Buttons[$"BuyGear_{stock.GearOffers[^1].Id}"];
        Assert.False(shut.IsEnabled);
        Assert.NotNull(shut.ToolTip);
        Press(poorUi, poor, $"BuyGear_{stock.GearOffers[^1].Id}");
        Assert.Equal(0, s.RunOf(0).Gold);
        Assert.Equal(after.GearBag.Count, s.RunOf(0).GearBag.Count);
    }

    [Fact]
    public void F3_G3_the_potion_button_shows_the_price_heals_once_and_is_gone_for_the_visit_even_after_a_reroll()
    {
        var (lobby, s, _) = CoopAt(EventKind.Bazaar, before: r => r with { Gold = 5000, Health = 1 });
        var state = new CoopNodeState();
        var page = Shown(out var ui, lobby, s, state);
        int price = s.ViewFor(0).Shop!.Potion!.Value;
        Assert.Equal($"Health potion ({price} gold)", page.Buttons["BuyPotion"].Text);
        Assert.True(page.Buttons["BuyPotion"].IsEnabled);
        Assert.True(s.RunOf(0).Health < RunGear.MaxHealth(s.RunOf(0)));
        int gold = s.RunOf(0).Gold;
        Press(ui, page, "BuyPotion");
        Assert.Equal(RunGear.MaxHealth(s.RunOf(0)), s.RunOf(0).Health);
        Assert.Equal(gold - price, s.RunOf(0).Gold);
        Assert.True(s.ViewFor(0).PotionBought);
        int mana = s.ViewFor(0).Shop!.ManaPotion!.Value, had = s.RunOf(0).Gold;
        var other = PageOf(lobby, s, state);                                                    // the mana potion has its own button
        Assert.Equal($"Mana potion ({mana} gold)", other.Buttons["BuyManaPotion"].Text);
        Assert.DoesNotContain("BuyPotion", PageOf(lobby, s, state).Buttons.Keys);               // bought: the button is gone
        Press(ui, PageOf(lobby, s, state), "RerollShelves");
        Assert.DoesNotContain("BuyPotion", PageOf(lobby, s, state).Buttons.Keys);               // a reroll does not restock it
        // CONTROL: a view that says the potion is not bought (and still carries its price) has the button; one that says it is bought hides it even when the shelf still holds a price.
        var view = s.ViewFor(0);
        Assert.Contains("BuyPotion", RogueScreens.CoopNode(view with { PotionBought = false, Shop = view.Shop! with { Potion = 40 } }, 0, lobby, lobby.RunCards, new CoopNodeState()).Buttons.Keys);
        Assert.DoesNotContain("BuyPotion", RogueScreens.CoopNode(view with { PotionBought = true, Shop = view.Shop! with { Potion = 40 } }, 0, lobby, lobby.RunCards, new CoopNodeState()).Buttons.Keys);
        // ...and too little gold shuts it with the reason.
        var broke = RogueScreens.CoopNode(view with { PotionBought = false, Me = view.Me with { Gold = 0 }, Shop = view.Shop! with { Potion = 40 } }, 0, lobby, lobby.RunCards, new CoopNodeState());
        Assert.False(broke.Buttons["BuyPotion"].IsEnabled);
    }

    [Fact]
    public void F3_G5_the_reroll_price_comes_from_the_views_count_and_Play_counts_the_real_rerolls_not_the_screen()
    {
        var (lobby, s, _) = CoopAt(EventKind.Bazaar, before: r => r with { Gold = 5000 });
        var state = new CoopNodeState();
        var page = Shown(out var ui, lobby, s, state);
        Assert.Equal("Reroll the shelves (20 gold)", page.Buttons["RerollShelves"].Text);
        Press(ui, page, "RerollShelves");
        Assert.Equal(1, s.ViewFor(0).Rerolls);
        Assert.Equal("Reroll the shelves (40 gold)", PageOf(lobby, s, state).Buttons["RerollShelves"].Text);
        // The price reads view.Rerolls: a view that says 5 prices 120 whatever the gold and the shelves did between two views.
        var view = s.ViewFor(0) with { Rerolls = 5 };
        Assert.Equal("Reroll the shelves (120 gold)", RogueScreens.CoopNode(view, 0, lobby, lobby.RunCards, new CoopNodeState()).Buttons["RerollShelves"].Text);
        // CONTROL: the screen no longer works the count out from gold and shelves: gold falling while the shelves stay full (the old heuristic's "a reroll") moves nothing.
        var fresh = new CoopNodeState();
        var calm = s.ViewFor(0) with { Rerolls = 0 };
        fresh.Observe(calm);
        fresh.Observe(calm with { Me = calm.Me with { Gold = calm.Me.Gold - 20 } });
        Assert.Equal("Reroll the shelves (20 gold)", RogueScreens.CoopNode(calm with { Me = calm.Me with { Gold = calm.Me.Gold - 20 } }, 0, lobby, lobby.RunCards, fresh).Buttons["RerollShelves"].Text);
    }

    // ---------------------------------------------------------------- G4: the exact offer

    private static void SetStock(RogueSession s, BazaarStock stock)
    {
        object state = ((System.Collections.IDictionary)PrivateMap(s, "_shop"))[0]!;
        state.GetType().GetProperty("Stock")!.SetValue(state, stock);
    }

    [Fact]
    public void F3_G4_each_spell_tile_buys_its_own_tab_and_index_so_a_card_on_two_tabs_charges_the_one_clicked()
    {
        var (lobby, s, _) = CoopAt(EventKind.Bazaar, before: r => r with { Gold = 5000 });
        var real = s.ViewFor(0).Shop!;
        var card = real.Spells.First().Spell;
        // A card on the school tab at 10 and on the universal tab at 30: two entries of one id at two prices (what a pool file may do).
        var dear = new BazaarOffer(card, 30);
        var cheap = new BazaarOffer(card, 10);
        SetStock(s, real with { SchoolSpells = new[] { cheap }, UniversalSpells = new[] { dear }, OtherSpells = Array.Empty<BazaarOffer>(), Spells = new[] { cheap, dear } });
        var state = new CoopNodeState();
        state.Observe(s.ViewFor(0));
        state.Tab = "Universal";
        var page = Shown(out var ui, lobby, s, state);
        Assert.Equal(new[] { "Buy_universal_0" }, KeysWith(page, "Buy_"));
        Assert.Equal("Buy 30", page.Buttons["Buy_universal_0"].Text);
        int gold = s.RunOf(0).Gold, copies = s.RunOf(0).Collection.GetValueOrDefault(card.Id);
        Press(ui, page, "Buy_universal_0");
        Assert.Equal(gold - 30, s.RunOf(0).Gold);                                                 // the universal entry's own price, NOT the cheaper school one a buy-by-id would take first
        Assert.Equal(copies + 1, s.RunOf(0).Collection.GetValueOrDefault(card.Id));
        var left = s.ViewFor(0).Shop!;
        Assert.Empty(left.UniversalSpells);
        Assert.Single(left.SchoolSpells);                                                         // the other tab's entry is still on its shelf
        // CONTROL: the school tab's board buys the school entry at ITS price.
        state.Tab = "School";
        var school = Shown(out var schoolUi, lobby, s, state);
        Assert.Equal(new[] { "Buy_school_0" }, KeysWith(school, "Buy_"));
        gold = s.RunOf(0).Gold;
        Press(schoolUi, school, "Buy_school_0");
        Assert.Equal(gold - 10, s.RunOf(0).Gold);
    }

    [Fact]
    public void F3_G4_a_flat_shop_without_a_pool_file_buys_by_the_flat_list_index()
    {
        var (lobby, s, _) = CoopAt(EventKind.Bazaar, pool: false, before: r => r with { Gold = 5000 });
        var stock = s.ViewFor(0).Shop!;
        Assert.Empty(stock.SchoolSpells);
        var page = Shown(out var ui, lobby, s, new CoopNodeState());
        Assert.Equal(stock.Spells.Select((_, i) => $"Buy_flat_{i}"), KeysWith(page, "Buy_"));
        Assert.DoesNotContain("BazaarTab_Gear", page.Buttons.Keys);                               // no tabs: the gear is a shelf under the spells
        int last = stock.Spells.Count - 1;
        int gold = s.RunOf(0).Gold;
        Press(ui, page, $"Buy_flat_{last}");
        Assert.Equal(gold - stock.Spells[last].Price, s.RunOf(0).Gold);
        Assert.Equal(stock.Spells.Count - 1, s.ViewFor(0).Shop!.Spells.Count);
    }

    // ---------------------------------------------------------------- G6: sell panels

    [Fact]
    public void F3_G6_the_bazaar_sells_free_spell_copies_and_bag_gear_and_a_card_held_by_the_deck_is_not_offered()
    {
        var (lobby, s, _) = CoopAt(EventKind.Bazaar, before: r => r with { Gold = 100 });
        var pack = lobby.RunCards;
        var spell = pack.Spells.First(x => x.Level is not null && x.VersionOf is null && x.GoesInDecks && x.SchoolId == "fire");
        var piece = pack.Gear.First(g => RunGear.IsReal(g));
        SetRunOn(lobby, 0, r => r with { Collection = new Dictionary<string, int>(r.Collection) { [spell.Id] = 2 }, GearBag = r.GearBag.Append(piece.Id).ToArray() });
        var state = new CoopNodeState();
        PageOf(lobby, s, state);
        state.SellTab = SellTab.Collection;
        var page = Shown(out var ui, lobby, s, state);
        var run = s.RunOf(0);
        Assert.Equal($"Sell {Bazaar.SpellSellPrice(run, pack, spell)}", page.Buttons[$"BazaarSell_{spell.Id}"].Text);
        // CONTROL: a card with no free copy (all in the deck) has no Sell board in this tab.
        string held = DeckRules.Pile(run.Deck!, false).First(c => Runs.FreeCopies(run, c.SpellId) < 1).SpellId;
        Assert.DoesNotContain($"BazaarSell_{held}", page.Buttons.Keys);
        int free = Runs.FreeCopies(run, spell.Id), gold = run.Gold;
        Press(ui, page, $"BazaarSell_{spell.Id}");
        Assert.Equal(gold + Bazaar.SpellSellPrice(run, pack, spell), s.RunOf(0).Gold);
        Assert.Equal(free - 1, Runs.FreeCopies(s.RunOf(0), spell.Id));                            // exactly one copy left
        gold = s.RunOf(0).Gold;
        state.SellTab = SellTab.Gear;
        var again = Shown(out var ui2, lobby, s, state);
        Assert.Equal($"Sell {Bazaar.GearSellPrice(RunGear.Price(piece))}", again.Buttons[$"BazaarSellGear_{piece.Id}"].Text);
        Press(ui2, again, $"BazaarSellGear_{piece.Id}");
        Assert.Equal(gold + Bazaar.GearSellPrice(RunGear.Price(piece)), s.RunOf(0).Gold);
        Assert.DoesNotContain(piece.Id, s.RunOf(0).GearBag);
        Assert.DoesNotContain($"BazaarSellGear_{piece.Id}", PageOf(lobby, s, state).Buttons.Keys);
    }

    /// <summary>[user 2026-12-22] The Equip tick goes with the sale of a worn piece: on, the best piece of the bag takes its place.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Selling_a_worn_piece_at_a_party_bazaar_sends_what_the_Equip_tick_says(bool equip)
    {
        var (lobby, s, _) = CoopAt(EventKind.Bazaar, before: r => r with { Gold = 100 });
        var hats = lobby.RunCards.Gear.Where(g => g.Slot == "hat" && RunGear.CanWear(s.RunOf(0) with { Level = 50 }, g)).Take(2).ToArray();
        SetRunOn(lobby, 0, r => r with { Level = 50, GearWorn = new[] { hats[0].Id }, GearBag = new[] { hats[1].Id } });
        var page = Shown(out var ui, lobby, s, new CoopNodeState { SellTab = SellTab.Gear }, equipDefault: equip);
        Sketch.Answer = _ => true;
        try { Press(ui, page, $"BazaarSellWorn_{hats[0].Id}"); }
        finally { Sketch.Answer = null; }
        Assert.Equal(equip ? new[] { hats[1].Id } : Array.Empty<string>(), s.RunOf(0).GearWorn);
        Assert.Equal(equip ? Array.Empty<string>() : new[] { hats[1].Id }, s.RunOf(0).GearBag);
    }

    // ---------------------------------------------------------------- G7: deck editing (the page's board; the router's editor round trip is below)

    [Fact]
    public void F3_G7_the_bazaar_has_an_Edit_deck_board_that_asks_the_router_for_the_editor()
    {
        var (lobby, s, _) = CoopAt(EventKind.Bazaar);
        int asked = 0;
        var page = Shown(out var ui, lobby, s, new CoopNodeState(), edit: () => asked++);
        Assert.Equal("Edit deck", page.Buttons["BazaarEditDeck"].Text);
        Assert.True(page.Buttons["BazaarEditDeck"].IsEnabled);
        Press(ui, page, "BazaarEditDeck");
        Assert.Equal(1, asked);
        // CONTROL: the other node pages have no such board.
        var (fireLobby, fire, _) = CoopAt(EventKind.Campfire);
        Assert.DoesNotContain("BazaarEditDeck", PageOf(fireLobby, fire, new CoopNodeState()).Buttons.Keys);
    }

    // ---------------------------------------------------------------- G8: combine

    private static Spell CombinableBase(ContentPack pack) =>
        pack.Spells.First(a => a.VersionOf is null && a.HasVersions && a.SchoolId == "fire" && pack.Spells.Any(v => v.VersionOf == a.Id));

    [Theory]
    [InlineData(EventKind.Bazaar)]
    [InlineData(EventKind.Campfire)]
    public void F3_G8_three_copies_combine_into_the_upgrade_free_at_a_bazaar_and_at_a_campfire_and_two_copies_offer_nothing(EventKind kind)
    {
        var (lobby, s, _) = CoopAt(kind, before: r => r with { Gold = 100 });
        var pack = lobby.RunCards;
        var a = CombinableBase(pack);
        var state = new CoopNodeState();
        var none = PageOf(lobby, s, state);
        Assert.Empty(KeysWith(none, "Combine_"));                                                 // CONTROL (first): no copies, no lines and no destination buttons ...
        Assert.Empty(KeysWith(none, "CombineDest_"));
        Assert.Contains("Combine cards (free)", Words(none));                                     // ... but the board itself is always there (item 8), saying why
        Assert.Contains("3 copies of the same card (A) combine into its B or C version.", Words(none));
        Assert.Contains("You have no 3 copies yet.", Words(none));
        SetRunOn(lobby, 0, r => r with { Collection = new Dictionary<string, int>(r.Collection) { [a.Id] = 2 } });
        Assert.Empty(KeysWith(PageOf(lobby, s, state), "Combine_"));                              // two is not enough
        SetRunOn(lobby, 0, r => r with { Collection = new Dictionary<string, int>(r.Collection) { [a.Id] = 3 } });
        var page = Shown(out var ui, lobby, s, state);
        var options = Bazaar.CombineOptions(s.RunOf(0), pack);
        Assert.Equal(options.Select(o => $"Combine_{o.Upgrade.Id}"), KeysWith(page, "Combine_"));
        Assert.Equal(new[] { "CombineDest_Collection", "CombineDest_MainDeck", "CombineDest_Treasure" }, KeysWith(page, "CombineDest_"));
        Assert.True(page.Buttons["CombineDest_Collection"].Picked);
        Assert.DoesNotContain("You have no 3 copies yet.", Words(page));
        foreach (var option in options)                                                           // item 9: each line shows the upgrade card it gives, made only when wanted
        {
            var tip = Assert.IsType<HoverTip>(page.Buttons[$"Combine_{option.Upgrade.Id}"].Parent!.ToolTip);
            Assert.Null(tip.Content);
            tip.OwnerHost = ui;
            tip.Measure(new Size(1280, 720));
            Assert.True(tip.IsReady);
            Assert.Equal(option.Upgrade.Letter, Assert.IsType<CardControl>(tip.Content).Letter);
        }
        var up = options[0].Upgrade;
        int gold = s.RunOf(0).Gold, copies = s.RunOf(0).Collection[a.Id];
        Press(ui, page, $"Combine_{up.Id}");
        var run = s.RunOf(0);
        Assert.Equal(gold, run.Gold);                                                             // free
        Assert.Equal(copies - Bazaar.CombineCopies, run.Collection.GetValueOrDefault(a.Id));
        Assert.Equal(1, run.Collection.GetValueOrDefault(up.Id));
        Assert.Empty(KeysWith(PageOf(lobby, s, state), "Combine_"));                              // used up: the board is gone
    }

    [Fact]
    public void F3_G8_the_destination_boards_choose_where_the_upgrade_goes_and_ask_for_the_page_again()
    {
        var (lobby, s, _) = CoopAt(EventKind.Bazaar);
        var a = CombinableBase(lobby.RunCards);
        SetRunOn(lobby, 0, r => r with { Collection = new Dictionary<string, int>(r.Collection) { [a.Id] = 3 } });
        var state = new CoopNodeState();
        int redraws = 0;
        var page = Shown(out var ui, lobby, s, state, redraw: () => redraws++);
        Press(ui, page, "CombineDest_Treasure");
        Assert.Equal(1, redraws);
        Assert.Equal(CardDestination.Treasure, state.CombineDest);
        var again = PageOf(lobby, s, state);
        Assert.True(again.Buttons["CombineDest_Treasure"].Picked);
        Assert.False(again.Buttons["CombineDest_Collection"].Picked);                             // CONTROL: only the chosen one is lit
        var up = Bazaar.CombineOptions(s.RunOf(0), lobby.RunCards)[0].Upgrade;
        var start = s.RunOf(0);
        int Treasure(RogueRun r) => r.Deck is { } d ? DeckRules.Copies(d, up.Id, true) : 0;
        var intoTreasure = Bazaar.Combine(start, up, lobby.RunCards, CardDestination.Treasure).Run;
        var intoCollection = Bazaar.Combine(start, up, lobby.RunCards, CardDestination.Collection).Run;
        Assert.NotEqual(Treasure(intoCollection), Treasure(intoTreasure));                         // the two destinations really differ for this wizard, so the press below can tell them apart
        var shown = Shown(out var ui2, lobby, s, state);
        Press(ui2, shown, $"Combine_{up.Id}");
        Assert.Equal(Treasure(intoTreasure), Treasure(s.RunOf(0)));                                // Lobby.Combine(upgrade, Treasure): the upgrade is in the treasure pile, not the collection's default
    }

    // ---------------------------------------------------------------- G9: the campfire

    [Fact]
    public void F3_G9_the_campfire_has_Rest_and_Strengthen_boards_nothing_rests_by_itself_and_one_choice_shuts_both()
    {
        var (lobby, s, node) = CoopAt(EventKind.Campfire, before: r => r with { Health = 10 });
        Assert.Equal(10, s.RunOf(0).Health);                                                      // no auto-rest on arrival
        var state = new CoopNodeState();
        var page = Shown(out var ui, lobby, s, state);
        Assert.True(page.Buttons["CampRest"].IsEnabled);
        Assert.True(page.Buttons["CampStrengthen"].IsEnabled);
        var expected = RunEvents.Rest(s.RunOf(0), node).Run.Health;
        Press(ui, page, "CampRest");
        Assert.Equal(expected, s.RunOf(0).Health);                                                // Campfire(false) healed
        var after = PageOf(lobby, s, state);
        Assert.False(after.Buttons["CampRest"].IsEnabled);
        Assert.False(after.Buttons["CampStrengthen"].IsEnabled);                                  // one choice a visit
        Assert.Equal("Taken", after.Buttons["CampRest"].Text);
        // CONTROL: a fresh visit chooses Strengthen instead: XP of two elites, health untouched.
        var (lobby2, s2, node2) = CoopAt(EventKind.Campfire, before: r => r with { Health = 10 });
        long xp = s2.RunOf(0).Xp;
        var page2 = Shown(out var ui2, lobby2, s2, new CoopNodeState());
        Press(ui2, page2, "CampStrengthen");
        Assert.True(s2.RunOf(0).Xp > xp || s2.RunOf(0).Level > 1);
        Assert.Equal(10, s2.RunOf(0).Health);
    }

    // ---------------------------------------------------------------- chest + dungeon: G16, G17, G19

    private static ChestResult GiveChest(RogueSession s, HostLobby lobby, int level = 50)
    {
        SetRunOn(lobby, 0, r => r with { Level = level });
        var run = s.RunOf(0);
        var picks = lobby.RunCards.Gear.Where(g => RunGear.IsReal(g) && RunGear.CanWear(run, g) && !g.SchoolOnly).Take(2).Select(g => g.Id).ToArray();
        Assert.Equal(2, picks.Length);
        var chest = new ChestResult(new StepResult(run, false, false), picks);
        ((System.Collections.IDictionary)PrivateMap(s, "_chest"))[0] = chest;
        return chest;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void F3_G19_the_Equip_tick_takes_and_wears_the_piece_when_on_and_bags_it_when_off(bool equipDefault)
    {
        var (lobby, s, _) = CoopAt(EventKind.Treasure);
        var chest = GiveChest(s, lobby);
        var page = Shown(out var ui, lobby, s, new CoopNodeState(), equipDefault: equipDefault);
        var tick = Find<Sketch.OptionBox>(page)!;
        Assert.Equal(equipDefault, tick.IsOn);
        string id = chest.GearPicks[0];
        Press(ui, page, $"Gear_{id}");
        var run = s.RunOf(0);
        Assert.Equal(equipDefault, run.GearWorn.Contains(id));                                    // ticked: TakeGearEquipped wore it; unticked: TakeGear bagged it
        Assert.Equal(!equipDefault, run.GearBag.Contains(id));
    }

    [Fact]
    public void F3_G19_a_tick_pressed_on_the_page_changes_the_take_and_the_other_piece_is_shut_after_one_take()
    {
        var (lobby, s, _) = CoopAt(EventKind.Treasure);
        var chest = GiveChest(s, lobby);
        var state = new CoopNodeState();
        var page = Shown(out var ui, lobby, s, state, equipDefault: true);
        Frame(ui, TallW, TallH);
        Click(ui, Find<Sketch.OptionBox>(page)!);                                                 // untick
        Assert.False(state.Equip);
        string id = chest.GearPicks[1];
        Press(ui, page, $"Gear_{id}");
        Assert.Contains(id, s.RunOf(0).GearBag);
        Assert.DoesNotContain(id, s.RunOf(0).GearWorn);
        // G17: the taken board says so, the other is shut with a reason, and a press on it takes nothing more.
        Assert.Equal("Taken", page.Buttons[$"Gear_{id}"].Text);
        var other = page.Buttons[$"Gear_{chest.GearPicks[0]}"];
        Assert.False(other.IsEnabled);
        Assert.NotNull(other.ToolTip);
        int owned = s.RunOf(0).GearBag.Count + s.RunOf(0).GearWorn.Count;
        Click(ui, other);
        Assert.Equal(owned, s.RunOf(0).GearBag.Count + s.RunOf(0).GearWorn.Count);
        Assert.DoesNotContain(chest.GearPicks[0], s.RunOf(0).GearBag);
    }

    [Fact]
    public void F3_G16_G17_a_cleared_dungeon_will_not_move_on_until_a_piece_of_each_list_and_a_pack_are_taken_and_each_taken_board_is_shut()
    {
        var (lobby, s, _) = CoopAt(EventKind.Dungeon);
        var prize = s.ViewFor(0).DungeonPrize!;
        // Each list is its own draw, so a piece can be in both; here the second list is without the pieces of the first.
        prize = prize with { GearPicks = prize.GearPicks.Select((l, i) => i == 0 ? l : (IReadOnlyList<string>)l.Except(prize.GearPicks[0]).ToArray()).ToArray() };
        ((System.Collections.IDictionary)PrivateMap(s, "_prize"))[0] = prize;
        Assert.NotEmpty(prize.Packs);
        var lists = prize.GearPicks.Select((l, i) => (List: l, Index: i)).Where(x => x.List.Count > 0).ToArray();
        Assert.NotEmpty(lists);
        var state = new CoopNodeState();
        var page = Shown(out var ui, lobby, s, state);
        Assert.False(page.Buttons["TakePrize"].IsEnabled);                                        // nothing taken
        Assert.NotNull(page.Buttons["TakePrize"].ToolTip);
        foreach (var (list, i) in lists)
        {
            string id = list[0];
            Assert.False(PageOf(lobby, s, state).Buttons["TakePrize"].IsEnabled);                 // CONTROL: still shut before this list is done
            var now = Shown(out var gui, lobby, s, state);
            Press(gui, now, $"Gear_{id}");
            Assert.Equal("Taken", now.Buttons[$"Gear_{id}"].Text);
            foreach (string other in list.Skip(1)) Assert.False(now.Buttons[$"Gear_{other}"].IsEnabled);
        }
        Assert.False(PageOf(lobby, s, state).Buttons["TakePrize"].IsEnabled);                     // both lists taken, no pack yet: still shut
        var withPack = Shown(out var pui, lobby, s, state);
        string kind = prize.Packs[0].Kind;
        var cards = s.RunOf(0).Collection;
        Press(pui, withPack, $"Pack_{kind}");
        Assert.Same(cards, s.RunOf(0).Collection);                                               // [task 7.9] a pack is shown before it is taken, as in a solo run
        var ready = Shown(out var tui, lobby, s, state);                                          // the router draws the page again
        Press(tui, ready, "TakePrize");
        Assert.Equal(prize.CardsFor(kind).Count > 0, s.RunOf(0).Collection.ContainsKey(prize.CardsFor(kind)[0].Id));
        var done = PageOf(lobby, s, state);
        foreach (var option in prize.Packs.Skip(1)) Assert.False(done.Buttons[$"Pack_{option.Kind}"].IsEnabled);    // one pack
        Assert.True(done.Buttons["NodeLeave"].IsEnabled);
        Assert.Equal(lists.Length, lists.Count(x => s.RunOf(0).GearBag.Contains(x.List[0]) || s.RunOf(0).GearWorn.Contains(x.List[0])));
    }

    // ---------------------------------------------------------------- G7 through the real router: the solo editor, then Lobby.EditDeck

    private static int MainCopies(RogueRun run, string id) => run.Deck is { } d ? DeckRules.Copies(d, id, false) : 0;

    [Fact]
    public void F3_G7_the_bazaars_Edit_deck_opens_the_solo_editor_and_a_card_taken_out_travels_to_Play_and_an_untouched_visit_sends_nothing()
    {
        var (seed, fight, node) = SeedWinningTo(EventKind.Bazaar);
        var host = CoopAloneAtNode(seed, fight, node, withPool: true);
        var page = (RogueBoardPage)host.Current;
        var session = StateOf(host.Lobby!);
        // CONTROL (first): open the editor and leave it untouched: no deck choice is sent, Play's deck is the very same object.
        var deck0 = session.RunOf(0).Deck;
        ClickElement(host, page.Buttons["BazaarEditDeck"]);
        Assert.True(Pump(() => host.CurrentRoute == AppRouter.Route.DeckEditor, host), $"{host.CurrentRoute}");
        ClickButton(host, "Done");
        Assert.True(Pump(() => host.Current is RogueBoardPage { Title: "Bazaar" }, host), "back at the bazaar");
        Pump(() => false, 0.3, host);
        Assert.Same(deck0, session.RunOf(0).Deck);
        // Now take a card out of the deck in the editor.
        page = (RogueBoardPage)host.Current;
        ClickElement(host, page.Buttons["BazaarEditDeck"]);
        Assert.True(Pump(() => host.CurrentRoute == AppRouter.Route.DeckEditor, host));
        var editor = (DeckEditor)host.Current;
        var (spell, copies) = editor.Listed.First(l => l.Copies > 0);
        Assert.Equal(copies, MainCopies(host.CurrentRun!, spell.Id));
        editor.RightClick(spell);
        ClickButton(host, "Done");
        Assert.True(Pump(() => host.Current is RogueBoardPage { Title: "Bazaar" }, host), "back at the bazaar");
        Assert.True(Pump(() => MainCopies(session.RunOf(0), spell.Id) == copies - 1, host), "Play took the card out of the wizard's deck (Lobby.EditDeck travelled)");
        Assert.Null(host.CurrentRun);                                                          // the screen keeps no run of its own after the editor
    }

    [Fact]
    public void F3_G7_the_party_backpacks_Deck_tab_edits_and_the_backpack_opens_again_on_the_deck_Play_holds()
    {
        var host = Router("one", "RoosterCat");
        ClickButton(host, "Play with others");
        ClickButton(host, "Open a lobby");
        ((ModesPage)host.Current).ModeButtons.Single(m => m.Mode.Id == GameModes.Roguelike).Pick.Tap();
        host.Host.Layout(W, H);
        ClickButton(host, "Go");
        Assert.True(Pump(() => host.CurrentRoute == AppRouter.Route.RogueLobby, host));
        ((RogueLobbyScreen)host.Current).ModeButtons.Single(m => m.Mode == RoguelikeMode.Coop).Pick.Tap();
        Assert.True(Pump(() => host.Lobby!.State.Roguelike == RoguelikeMode.Coop, host));
        Assert.Null(((HostLobby)host.Lobby!).StartRoguelike(null, 4242));
        TakeStartPacks(host);
        Assert.True(Pump(() => host.Current is RunMapPage, host), $"{host.CurrentRoute}");
        var session = StateOf(host.Lobby!);
        var map = (RunMapPage)host.Current;
        map.OpenBackpack(BackpackPopup.Tab.Deck);
        host.Host.Layout(W, H);
        Assert.NotNull(map.Popup!.EditDeckButton);
        Assert.NotNull(map.Popup.ClearDeckButton);          // [task 7.9] as in a solo run
        ClickElement(host, map.Popup.EditDeckButton!);
        Assert.True(Pump(() => host.CurrentRoute == AppRouter.Route.DeckEditor, host), $"{host.CurrentRoute}");
        var editor = (DeckEditor)host.Current;
        var (spell, copies) = editor.Listed.First(l => l.Copies > 0);
        editor.RightClick(spell);
        ClickButton(host, "Done");
        Assert.True(Pump(() => MainCopies(session.RunOf(0), spell.Id) == copies - 1, host), "Play took the card out");
        Assert.True(Pump(() => host.Current is RunMapPage { BackpackOpen: true }, host), "the backpack is open again");
        var shown = Words(((RunMapPage)host.Current).Popup!).First(w => w.StartsWith("Your deck:", StringComparison.Ordinal));
        var now = session.RunOf(0).Deck!;
        Assert.Contains($"({DeckRules.Count(now, false)} cards", shown);                       // the popup was built from Play's deck, not the screen's copy
    }

    // ---------------------------------------------------------------- V6: level 6 shows the level-5 gear row

    private static ContentPack DefaultPoolPack()
    {
        var pools = RunPools.Parse(System.Text.Encoding.UTF8.GetString(SampleContent.DefaultRoguePoolBytes))!;
        return RunPools.Apply(SampleContent.PackWithLanes(pools.CardLanes()), pools);
    }

    [Fact]
    public void F3_V6_a_level_6_online_bazaar_shows_the_level_5_gear_row_on_the_Gear_tab_and_level_11_shows_the_level_10_row()
    {
        var pack = DefaultPoolPack();                                                              // the embedded default pool: no file read, nothing from Documents
        var lobby = Host();
        var rows = RunPools.Of(pack)!.GearRows("fire");
        Assert.True(rows.ContainsKey(5) && rows.ContainsKey(10), $"gear rows authored at {string.Join(",", rows.Keys.OrderBy(k => k))}");
        foreach (var (level, rowLevel) in new[] { (6, 5), (11, 10) })
        {
            var run = Runs.New(7, "fire", 2, pack) with { Level = level, Gold = 5000 };
            var node = new MapNode(40, 5, 2, EventKind.Bazaar, level, Array.Empty<int>());
            var stock = Bazaar.Stock(run, node, pack);                                             // the same call the session makes for a player's shelves
            Assert.NotEmpty(stock.GearRow1);
            var view = RogueShots.CoopView() with { Me = run, Phase = RoguePhase.AtNode, NodeKind = EventKind.Bazaar, Shop = stock };
            var state = new CoopNodeState();
            state.Observe(view);
            var page = RogueScreens.CoopNode(view, 0, lobby, pack, state);
            Mount(page, TallW, TallH);
            Assert.Equal("Gear", state.Tab);
            var shown = KeysWith(page, "BuyGear_").Select(k => k.Substring("BuyGear_".Length)).ToArray();
            Assert.Equal(stock.GearOffers.Select(o => o.Id).Distinct(), shown);
            Assert.All(stock.GearRow1, id => Assert.Contains(id, rows[rowLevel]));                 // every top-row piece is authored at the row level
            if (level == 6) Assert.All(stock.GearRow1, id => Assert.DoesNotContain(id, rows[10]));  // CONTROL: and not from the level-10 row (a level-6 wizard is not offered level 10)
        }
    }
}
