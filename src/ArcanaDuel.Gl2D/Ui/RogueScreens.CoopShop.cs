using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;
using RogueRun = ArcanaDuel.Play.Roguelike.Run;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// [F3 Wave 2] The co-op bazaar and campfire of <see cref="RogueScreens.CoopNode"/> at solo parity: the potion, the reroll and Edit deck boards, the Gear / spell tabs, the sell lists and the combine
/// board, and the campfire's Rest and Strengthen. Everything is READ from the <see cref="RogueView"/> Play built (the shelves, the prices, the reroll count, whether the potion is bought, the run) and
/// every board is one call on the <see cref="Lobby"/> seam of that choice; none of the run's rules is decided here ("screens listen, they do not decide"). The Gl2D twin of the WPF page.
/// </summary>
internal static partial class RogueScreens
{
    private static ActionButton Small(ActionButton b, double size = 15)
    {
        b.FontSize = size;
        b.Padding = new Thickness(10, 3, 10, 4);
        return b;
    }

    private static TextBlock CoopHead(string text, double size = 19, double top = 0)
    {
        var head = PageParts.Text(text, size, Palette.Paper, 4, bold: true);
        head.Margin = new Thickness(0, top, 0, 4);
        return head;
    }

    /// <summary>The bazaar of a co-op node: the bar of boards (potion, reroll, Edit deck), the tabs and shelves, then the sell and combine board.</summary>
    private static void CoopBazaar(RogueView view, BazaarStock shop, Lobby lobby, ContentPack pack, CoopNodeState state, Action? redraw, Action? editDeck, StackPanel stack,
        Func<string, ActionButton, ActionButton> key)
    {
        var me = view.Me;
        var bar = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
        // [F3/G3] The potion: its price is the shelf's, it is gone once the view says it was bought (a reroll does not restock it).
        if (shop.Potion is int potion && !view.PotionBought)
        {
            var drink = key("BuyPotion", PageParts.Button($"Full-health potion ({potion} gold)", lobby.BuyPotion));
            drink.Margin = new Thickness(0, 0, 10, 6);
            drink.SetReason(me.Gold >= potion ? null : $"The potion costs {potion} gold.");
            bar.Children.Add(drink);
        }
        // [F3/G5] A reroll costs 20 gold more each time; the count is the view's own (Play counts the rerolls that really happened).
        int rerollPrice = Bazaar.RerollPrice(view.Rerolls);
        var reroll = key("RerollShelves", PageParts.Button($"Reroll the shelves ({rerollPrice} gold)", lobby.RerollShop));
        reroll.Margin = new Thickness(0, 0, 10, 6);
        reroll.SetReason(me.Gold < rerollPrice ? $"A reroll costs {rerollPrice} gold and you have {me.Gold}." : null);
        bar.Children.Add(reroll);
        // [F3/G7] The deck editor of the solo run, over this wizard's deck; the router sends the edited deck through Lobby.EditDeck when it is closed.
        var edit = key("BazaarEditDeck", PageParts.Button("Edit deck", () => editDeck?.Invoke()));
        edit.Margin = new Thickness(0, 0, 0, 6);
        bar.Children.Add(edit);
        stack.Children.Add(bar);

        if (shop.SchoolSpells.Count + shop.UniversalSpells.Count + shop.OtherSpells.Count > 0)
        {
            // [F2/V5] A pool file made the stock: the shelves are tabs as in the solo bazaar. The tab is only what this screen shows (CoopNodeState.Tab); a reroll keeps it.
            var tabs = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
            foreach (var (name, label) in CoopBazaarTabs)
            {
                string tabName = name;
                var tab = key($"BazaarTab_{name}", PageParts.Button(label, () => { state.Tab = tabName; redraw?.Invoke(); }));
                (tab.FontSize, tab.Padding, tab.Margin, tab.Picked) = (17, new Thickness(14, 4, 14, 5), new Thickness(0, 0, 8, 0), name == state.Tab);
                tabs.Children.Add(tab);
            }
            stack.Children.Add(tabs);
            switch (state.Tab)
            {
                case "School": stack.Children.Add(SpellShelf(me, shop.SchoolSpells, "school", lobby, key, 0.65)); break;
                case "Universal": stack.Children.Add(SpellShelf(me, shop.UniversalSpells, "universal", lobby, key, 0.65)); break;
                case "Other": stack.Children.Add(SpellShelf(me, shop.OtherSpells, "other", lobby, key, 0.65)); break;
                default: stack.Children.Add(GearShelf(me, shop, lobby, pack, key)); break;
            }
        }
        else
        {
            // No pool file: today's single flat spell list, then the gear (two rows), as the solo bazaar's.
            stack.Children.Add(CoopHead("Spells"));
            stack.Children.Add(SpellShelf(me, shop.Spells, "flat", lobby, key, 0.65));
            stack.Children.Add(CoopHead("Gear", top: 6));
            stack.Children.Add(GearShelf(me, shop, lobby, pack, key));
        }

        // [F3/G6, G8] Selling and combining happen here and only here (ruling F-q15: the party backpack does not sell gear).
        var sell = new StackPanel();
        sell.Children.Add(CoopHead("Sell your cards"));
        var owned = me.Collection.Keys.Select(id => (Id: id, Spell: pack.AnySpell(id))).Where(x => x.Spell?.Level is not null && Runs.FreeCopies(me, x.Id) > 0)
            .OrderBy(x => x.Spell!.Name).ToArray();
        if (owned.Length == 0) sell.Children.Add(RunParts.Words("You have no card to sell. Take a card out of your deck with Edit deck, then sell it here.", 15, PageParts.Quiet));
        foreach (var (id, spell) in owned)
        {
            var line = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
            string captured = id;
            var btn = Small(key($"Sell_{id}", PageParts.Button($"Sell {Bazaar.SpellSellPrice(me, pack, spell!)}", () => lobby.SellSpell(captured))));
            DockPanel.SetDock(btn, Dock.Right);
            line.Children.Add(btn);
            string label = $"{spell!.Name} x{Runs.FreeCopies(me, id)}";
            line.Children.Add(new LobbyPage.Trimmed(PageParts.Text(label, 16, Palette.Paper), label, 16 * PageParts.TextScale, false) { VerticalAlignment = VerticalAlignment.Center });
            CardBrowser.ShowCardOnHover(line, spell, me.Level);          // the whole card while the mouse rests on the line
            sell.Children.Add(line);
        }
        if (me.GearBag.Count > 0)
        {
            sell.Children.Add(CoopHead("Sell your gear", top: 8));
            foreach (var id in me.GearBag)
            {
                var piece = pack.GearById(id);
                var line = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
                string captured = id;
                var btn = Small(key($"SellGear_{id}", PageParts.Button($"Sell {Bazaar.GearSellPrice(RunGear.Price(piece))}", () => lobby.SellGear(captured))));
                DockPanel.SetDock(btn, Dock.Right);
                line.Children.Add(btn);
                line.Children.Add(RunParts.GearIcon(piece, 32));
                line.Children.Add(new LobbyPage.Trimmed(PageParts.Text(piece.Name, 16, Palette.Paper), piece.Name, 16 * PageParts.TextScale, false) { VerticalAlignment = VerticalAlignment.Center });
                RunParts.GearTip(line, piece, pack);
                sell.Children.Add(line);
            }
        }
        var combine = CombineBoard(view, lobby, pack, state, redraw, key);
        combine.Margin = new Thickness(0, 8, 0, 0);
        sell.Children.Add(combine);
        var board = RunParts.Board(sell, new Thickness(0, 10, 0, 0));
        stack.Children.Add(board);
    }

    /// <summary>The cards of one list of offers; each Buy board is one exact offer: its tab ("school", "universal", "other" or "flat") and its place in that tab's list (<see cref="Lobby.BuySpell(string, int)"/>).</summary>
    private static WrapPanel SpellShelf(RogueRun me, IReadOnlyList<BazaarOffer> offers, string tab, Lobby lobby, Func<string, ActionButton, ActionButton> key, double scale)
    {
        var shelf = new WrapPanel();
        for (int i = 0; i < offers.Count; i++)
        {
            var offer = offers[i];
            int at = i;
            var column = new StackPanel { Margin = new Thickness(2, 0, 2, 4) };
            column.Children.Add(RunParts.Card(offer.Spell, me.Level, scale));
            var buy = key($"Buy_{tab}_{i}", PageParts.Button($"Buy {offer.Price}", () => lobby.BuySpell(tab, at)));
            buy.HorizontalAlignment = HorizontalAlignment.Center;
            buy.SetReason(me.Gold < offer.Price ? $"It costs {offer.Price} gold." : null);
            column.Children.Add(buy);
            shelf.Children.Add(column);
        }
        if (offers.Count == 0) shelf.Children.Add(PageParts.Text("The shelves are empty.", 17, PageParts.Quiet, 0));
        return shelf;
    }

    /// <summary>One piece for sale: its solo tile with a Buy board at the stock's price (<see cref="Lobby.BuyGear"/>) and its stats on hover. A discount piece says what it was.</summary>
    private static Element GearOffer(RogueRun me, string id, int price, ContentPack pack, Lobby lobby, Func<string, ActionButton, ActionButton> key, int? was = null)
    {
        var piece = pack.GearById(id);
        var buy = Small(key($"BuyGear_{id}", PageParts.Button($"Buy {price}", () => lobby.BuyGear(id))));
        buy.SetReason(me.Gold >= price ? null : $"It costs {price} gold.");
        var tile = RunParts.GearTile(piece, pack, buy, lines: 1, width: 205);
        RunParts.GearTip(tile, piece, pack);
        if (was is not int full) return tile;
        var column = new StackPanel();
        column.Children.Add(tile);
        var words = RunParts.Words($"Was {full}, now {price}", 14, Palette.Gold, 0);
        words.HorizontalAlignment = HorizontalAlignment.Center;
        column.Children.Add(words);
        return column;
    }

    /// <summary>The Gear tab: the two rows the stock holds (this level's row, then the next up) and the discount pieces under them, each at the price in <see cref="BazaarStock.GearOffers"/>.</summary>
    private static Element GearShelf(RogueRun me, BazaarStock shop, Lobby lobby, ContentPack pack, Func<string, ActionButton, ActionButton> key)
    {
        var stack = new StackPanel();
        int PriceOf(string id) => shop.GearOffers.FirstOrDefault(o => o.Id == id)?.Price ?? RunGear.Price(pack.GearById(id));
        foreach (var ids in new[] { shop.GearRow1, shop.GearRow2 })
        {
            if (ids.Count == 0) continue;
            var row = new WrapPanel();
            foreach (var id in ids) row.Children.Add(GearOffer(me, id, PriceOf(id), pack, lobby, key));
            stack.Children.Add(row);
        }
        if (shop.GearDiscount.Count > 0)
        {
            stack.Children.Add(CoopHead("Discount", 17, 6));
            var sale = new WrapPanel();
            foreach (var one in shop.GearDiscount) sale.Children.Add(GearOffer(me, one.Id, one.Price, pack, lobby, key, RunGear.Price(pack.GearById(one.Id))));
            stack.Children.Add(sale);
        }
        if (shop.Gear.Count == 0) stack.Children.Add(RunParts.Words("No gear on the shelves.", 16, PageParts.Quiet));
        return stack;
    }

    /// <summary>[F3/G8] The combine board of a bazaar or a campfire, always shown: its heading and one line saying what combining is, then where the upgrade goes and one line for each upgrade the wizard can make now
    /// (three copies of a card's A; each shows the upgrade card on hover), or, when there is none, a line saying there are no three copies yet and nothing to press.</summary>
    private static StackPanel CombineBoard(RogueView view, Lobby lobby, ContentPack pack, CoopNodeState state, Action? redraw, Func<string, ActionButton, ActionButton> key)
    {
        var options = Bazaar.CombineOptions(view.Me, pack);
        var panel = new StackPanel();
        var current = state.CombineDest ?? Runs.DefaultDestination(false);
        panel.Children.Add(CoopHead("Combine cards (free)"));
        panel.Children.Add(RunParts.Words($"{Bazaar.CombineCopies} copies of the same card (A) combine into its B or C version.", 14, PageParts.Quiet, 4));
        if (options.Count == 0)
        {
            panel.Children.Add(RunParts.Words($"You have no {Bazaar.CombineCopies} copies yet.", 15, PageParts.Quiet));
            return panel;
        }
        var dests = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
        foreach (var (dest, label, id) in new[]
        {
            (CardDestination.Collection, "Collection", "CombineDest_Collection"),
            (CardDestination.MainDeck, "Main deck", "CombineDest_MainDeck"),
            (CardDestination.Treasure, "Treasure", "CombineDest_Treasure"),
        })
        {
            var d = dest;
            var b = key(id, PageParts.Button(label, () => { state.CombineDest = d; redraw?.Invoke(); }));
            (b.FontSize, b.Padding, b.Margin, b.Picked) = (13, new Thickness(6, 1, 6, 2), new Thickness(0, 0, 4, 0), dest == current);
            dests.Children.Add(b);
        }
        panel.Children.Add(dests);
        foreach (var option in options)
        {
            var line = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
            string upgrade = option.Upgrade.Id;
            var btn = Small(key($"Combine_{upgrade}", PageParts.Button("Combine", () => lobby.Combine(upgrade, state.CombineDest ?? Runs.DefaultDestination(false)))));
            DockPanel.SetDock(btn, Dock.Right);
            line.Children.Add(btn);
            string label = option.Upgrade.FullName;
            line.Children.Add(new LobbyPage.Trimmed(PageParts.Text(label, 16, Palette.Paper), label, 16 * PageParts.TextScale, false) { VerticalAlignment = VerticalAlignment.Center });
            CardBrowser.ShowCardOnHover(line, option.Upgrade, view.Me.Level);          // the card you will get, whole, while the mouse rests on the line
            panel.Children.Add(line);
        }
        return panel;
    }

    /// <summary>[F3/G9] The campfire of a co-op node: Rest or Strengthen, one choice a visit (<see cref="Lobby.Campfire"/>), and the combine board. Nothing rests by itself.</summary>
    private static void CoopCampfire(RogueView view, Lobby lobby, ContentPack pack, CoopNodeState state, Action? redraw, StackPanel stack, Func<string, ActionButton, ActionButton> key)
    {
        var me = view.Me;
        string? chosen = state.Chosen.GetValueOrDefault("campfire");
        var node = me.At is int at ? me.Map.Nodes.FirstOrDefault(n => n.Id == at) : null;
        string back = "Sit by the fire and mend", numbers = "", reach = "";
        if (node is not null && chosen is null)
        {
            var rest = RunEvents.Rest(me, node);
            int healed = rest.Run.Health - me.Health;
            numbers = healed > 0 ? $"+{healed} health, to {rest.Run.Health} of {RunParts.MaxHealth(me)}" : "You are not hurt: it changes nothing.";
            var train = RunEvents.Strengthen(me, node, Runs.EliteXp(node.Level), RunPools.Of(pack)?.LevelUps ?? LevelUps.BuiltIn);
            reach = $"+{RunEvents.StrengthenElites * Runs.EliteXp(node.Level)} XP." + (train.LevelsReached.Count == 0 ? "" : $" You reach level {train.LevelsReached[^1]}.");
        }
        ActionButton Choice(string id, string text, bool strengthen, bool primary)
        {
            string name = strengthen ? "strengthen" : "rest";
            var b = key(id, RunParts.Big(chosen == name ? "Taken" : text, () =>
            {
                state.Chosen["campfire"] = name;
                lobby.Campfire(strengthen);
                redraw?.Invoke();
            }, primary));
            b.Margin = new Thickness(0);
            b.HorizontalAlignment = HorizontalAlignment.Left;
            b.SetReason(chosen is null ? null : chosen == name ? "You chose this one." : "You already chose at this fire.");
            return b;
        }
        Element Option(string name, string does, string figures, ActionButton button)
        {
            var inner = new StackPanel();
            inner.Children.Add(PageParts.Text(name, 26, Palette.Paper, 6, bold: true));
            inner.Children.Add(RunParts.Words(does, 19, Palette.Paper, 8));
            inner.Children.Add(RunParts.Words(figures, 21, Palette.Gold, 12));
            inner.Children.Add(button);
            return new StickerBorder
            {
                Child = inner, Padding = new Thickness(18, 14, 18, 16), Margin = new Thickness(0, 0, 14, 8), CornerRadius = new CornerRadius(12),
                Background = GlTheme.Blend(Palette.FeltDeep, Palette.Felt, 0.9), BorderBrush = GlTheme.Brush(Sketch.RimDull), BorderThickness = new Thickness(2),
            };
        }
        var options = new WrapPanel();
        options.Children.Add(Option("Rest", $"{back}: {RunEvents.RestHeal:P0} of your maximum health comes back, never above the maximum.", numbers, Choice("CampRest", "Rest", strengthen: false, primary: true)));
        options.Children.Add(Option("Strengthen", $"Train by the fire: you gain the experience of {RunEvents.StrengthenElites} elite enemies, and a level it reaches may bring a card.", reach, Choice("CampStrengthen", "Strengthen", strengthen: true, primary: false)));
        stack.Children.Add(options);
        stack.Children.Add(RunParts.Board(CombineBoard(view, lobby, pack, state, redraw, key), new Thickness(0, 6, 0, 0)));      // combining is free and does not use up the fire's choice
    }
}
