using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Logic.Pages;

/// <summary>What a bazaar shows and what its boards do: alone, with others and in career mode. The page that has it decides everything.</summary>
internal sealed record Shop(Traveller Who, BazaarStock Stock, BazaarTab Tab, SellTab Selling, string Note, int RerollPrice, bool Equip, CardDestination CombineTo, int StashedBefore)
{
    /// <summary>Which places there are.</summary>
    public bool HasStash { get; init; }
    public bool HasCards { get; init; } = true;

    public required Action<string> Open { get; init; }
    public required Action<BazaarOffer, string, int> BuyCard { get; init; }
    public required Func<BazaarOffer, string, int, string> BuyCardId { get; init; }
    public required Action<string> BuyGear { get; init; }
    public required Action<bool> SetEquip { get; init; }
    public required Action Reroll { get; init; }
    public required Action Fill { get; init; }
    public required Action EditDeck { get; init; }
    public required Action<CardDestination> ChooseCombine { get; init; }
    public required Action<string> Combine { get; init; }
    public required Action<SellTab> OpenSelling { get; init; }
    public required Action<Spell> SellCard { get; init; }
    public required Action<Gear> SellGear { get; init; }
    public required Action<Gear> SellWorn { get; init; }
    public required Action<int> PutIn { get; init; }
    public required Action TakeBack { get; init; }
    public required Action Leave { get; init; }
    public string RerollId { get; init; } = "BazaarReroll";
    public string LeaveId { get; init; } = "BazaarLeave";
    public string LeaveText { get; init; } = "Leave";
    public string? WhyNotLeave { get; init; }
    /// <summary>With others: the party, in the place of the shopkeeper's picture (left, top, width, height).</summary>
    public Action<Paper, double, double, double, double>? Party { get; init; }

    /// <summary>How far the list on show is scrolled, kept by the page.</summary>
    public double At { get; init; }
    public Action<double>? Moved { get; init; }
}

/// <summary>The bazaar in the new look (docs/new-look-art/source/tabs.js Tab 08, 09; ui-rogue.js Run 13 to 15): five places as tabs, the shopkeeper at the right.</summary>
internal static class RunBazaar
{
    private static string Many(double n) => n.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);

    public static void Page(Paper p, Shop s)
    {
        var places = BazaarTab.Places(s.HasStash, s.HasCards);
        p.Head("Bazaar");
        p.Tabs(places.Select(x => ($"BazaarTab_{x}", x.ToString(), PageLook.TabColour(x.ToString()))).ToArray(), places.ToList().IndexOf(s.Tab.Place), i => s.Open(places[i].ToString()));
        Keeper(p, s);
        switch (s.Tab.Place)
        {
            case BazaarPlace.Cards: Cards(p, s); break;
            case BazaarPlace.Potions: Potions(p, s); break;
            case BazaarPlace.Sell: Sell(p, s); break;
            case BazaarPlace.Stash: Stash(p, s); break;
            default: GearShelf(p, s); break;
        }
    }

    // ---- the shopkeeper

    private static void Keeper(Paper p, Shop s)
    {
        var (run, pack) = (s.Who.Run, s.Who.Pack);
        p.Sheet(1480, 204, 370, 806, "#f4d8a8", line: 3.4);
        if (s.Party is { } party) party(p, 1494, 214, 342, 310);
        else p.Art("rogue.bazaar", Palette.SchoolColour(run.School), 1665, 500, 320, 270);
        string line = s.Note.Length > 0 ? s.Note : s.Tab.Place switch
        {
            BazaarPlace.Cards => "All cards read at least once. Some of them read back.",
            BazaarPlace.Potions => "Shake well before use. It hates that.",
            BazaarPlace.Sell => "I give you a good price. For me.",
            BazaarPlace.Stash => "I never look inside. Twice.",
            _ => "Fresh from the attic. No returns, no refunds, no teeth marks. Almost.",
        };
        p.Text(line, 1510, 552, 24, room: 316, lines: 4);
        p.Spot("BazaarNote", 1500, 528, 330, 130, null);
        p.Title(Many(run.Gold), 1510, 666, 56, room: 170);
        p.Text("gold", 1512, 766, 25);
        p.Art($"rogue.potion.{s.Who.Held.FullBottles}of{s.Who.Held.Bottles}", Palette.SchoolColour(run.School), 1766, 766, 128, 100, dim: s.Who.Drink is not null && RunPotion.WhyNot(s.Who.Held, pack) is not null);
        if (s.Who.Drink is { } drink) p.Spot("Potion", 1704, 664, 124, 104, RunPotion.WhyNot(s.Who.Held, pack) is null ? drink : null, RunWords.PotionTip(s.Who.Held, pack));
        p.Text($"Level {run.Level}, health {Many(run.Health)} of {Many(RunGear.MaxHealth(run))}", 1510, 800, 20, bold: false, room: 316, lines: 1);
        if (!run.ManaOff) p.Text(RunWords.Mana(run, pack), 1510, 830, 20, bold: false, room: 316, lines: 1);
        p.Button(s.LeaveId, s.LeaveText, 1506, 880, 318, 104, s.Leave, 40, whyNot: s.WhyNotLeave);
    }

    private static void Reroll(Paper p, Shop s, double x, double y, double w, double h) =>
        p.Button(s.RerollId, $"New goods: {s.RerollPrice} gold", x, y, w, h, s.Reroll, 28, Paper.Blue, s.Who.Run.Gold >= s.RerollPrice ? null : $"New goods cost {s.RerollPrice} gold.");

    private static string? WhyNotPay(Shop s, int price) => s.Who.Run.Gold >= price ? null : $"It costs {price} gold.";

    // ---- gear

    private static void GearShelf(Paper p, Shop s)
    {
        var (run, pack, stock) = (s.Who.Run, s.Who.Pack, s.Stock);
        var all = stock.GearRow1.Concat(stock.GearRow2)
            .Select(id => (Id: id, Price: stock.GearOffers.FirstOrDefault(o => o.Id == id)?.Price ?? RunGear.Price(pack.GearById(id)), Was: (int?)null))
            .Concat(stock.GearDiscount.Select(o => (o.Id, o.Price, Was: (int?)RunGear.Price(pack.GearById(o.Id))))).ToArray();
        if (all.Length == 0) p.Text("No gear on the shelves.", 90, 270, 28, Paper.Quiet);
        if (all.Length <= 8) Fill(p, 74, 208);
        else p.Scroll(70, 202, 1404, 722, inside => Fill(inside, 4, 6), s.At, s.Moved);
        Reroll(p, s, 74, 938, 400, 72);
        RunPages.Equip(p, s.Equip, s.SetEquip, 520, 946);
        p.Text("Shift over a piece compares it with yours.", 970, 984, 21, Paper.Quiet, false, room: 480, lines: 1);

        double Fill(Paper on, double x, double y)
        {
            for (int i = 0; i < all.Length; i++)
            {
                var (id, price, was) = all[i];
                var piece = pack.GearById(id);
                RunPages.SmallPiece(on, piece, pack, RunGear.WornFor(run, pack, piece), x + i % 4 * 348, y + i / 4 * 362, 330, 344, $"BazaarBuyGear_{id}", $"Buy {price}", () => s.BuyGear(id),
                    WhyNotPay(s, price), was: was is { } full ? $"was {full}" : null, tape: i % 3 == 1 ? 1 : 0);
            }
            return (all.Length + 3) / 4 * 362 + y;
        }
    }

    // ---- cards

    private static void Cards(Paper p, Shop s)
    {
        var (run, stock) = (s.Who.Run, s.Stock);
        var (offers, list) = !s.Tab.HasLists ? (stock.Spells, "flat") : s.Tab.List switch { "Universal" => (stock.UniversalSpells, "universal"), "Other" => (stock.OtherSpells, "other"), _ => (stock.SchoolSpells, "school") };
        if (s.Tab.HasLists) p.Pick(BazaarTab.Lists, l => l.Label, l => $"BazaarTab_{l.Name}", l => l.Name == s.Tab.List, l => s.Open(l.Name), 76, 204, 220, 56, 10, 26);
        if (offers.Count == 0) p.Text("The shelves are empty.", 90, 330, 28, Paper.Quiet);
        int per = offers.Count is > 5 and <= 6 ? 6 : 5;
        double step = per == 6 ? 230 : 266, w = per == 6 ? 206 : 226;
        if (offers.Count <= 6) Fill(p, 76 + step / 2 - 8, 278);
        else p.Scroll(70, 270, 1404, 482, inside => Fill(inside, step / 2 + 4, 6), s.At, s.Moved);
        double Fill(Paper on, double x, double y)
        {
            for (int i = 0; i < offers.Count; i++)
            {
                var offer = offers[i];
                int at = i;
                string? why = WhyNotPay(s, offer.Price);
                double cx = x + i % per * step, top = y + i / per * (w * 1.5 + 96);
                on.Card(offer.Spell, run.Level, cx, top + w * .75, w, dim: why is not null);
                on.Button(s.BuyCardId(offer, list, at), $"Buy {offer.Price}", cx - w / 2, top + w * 1.5 + 12, w, 66, () => s.BuyCard(offer, list, at), 30, whyNot: why);
            }
            return y + (offers.Count + per - 1) / per * (w * 1.5 + 96);
        }
        p.Sheet(76, 760, 1050, 250, "#fff6c8", line: 3.6, tape: 1);
        RunPages.Combine(p, run, s.Who.Pack, Bazaar.CombineOptions(run, s.Who.Pack), s.CombineTo, s.ChooseCombine, s.Combine, null, 104, 772, 994, 226);
        Reroll(p, s, 1152, 768, 300, 92);
        p.Button("BazaarEditDeck", "Edit deck", 1152, 880, 300, 92, s.EditDeck, 32, Paper.Purple);
    }

    // ---- potions

    private static void Potions(Paper p, Shop s)
    {
        var run = s.Who.Run;
        string colour = Palette.SchoolColour(run.School);
        p.Sheet(90, 226, 640, 770, "#eadcf8", tape: 2, line: 4);
        p.Art($"rogue.potion.{run.FullBottles}of{run.Bottles}", colour, 410, 610, 560, 340);
        p.Title("Your bottles", 410, 632, 48, .5);
        double y = p.Text($"{RunWords.Bottles(run)}.", 130, 732, 27, room: 560);
        p.Text(RunWords.FillLead(run), 130, y + 4, 25, bold: false, room: 560, lines: 3);
        p.Button("BazaarFill", $"Fill one: {RunPotion.FillPrice(run.Level)} gold", 150, 880, 520, 92, s.Fill, 42, whyNot: RunWords.WhyNotBuy(run));
        if (s.Who.Drink is not { } drink) return;
        var (held, pack) = (s.Who.Held, s.Who.Pack);
        string? why = RunPotion.WhyNot(held, pack);
        p.Sheet(790, 226, 640, 770, "#d8f0e0", tape: 2, line: 4);
        p.Wizard(run.School, 1110, 604, 330, "cast");
        p.Title("Thirsty?", 1110, 632, 48, .5);
        p.Text(why ?? $"One bottle fills your {(run.ManaOff ? "health" : "health and mana")}. You can drink between two fights.", 830, 732, 26, bold: false, room: 560, lines: 3);
        p.Button("PotionDrink", "Drink one", 850, 880, 520, 92, drink, 42, Paper.Purple, why);
    }

    // ---- sell

    private static void Sell(Paper p, Shop s)
    {
        var (run, pack) = (s.Who.Run, s.Who.Pack);
        bool onlyGear = !s.HasCards;
        var tabs = SellList.Tabs.Where(t => !onlyGear || t == SellTab.Gear).ToArray();
        p.Pick(tabs, t => SellList.TabText(run, pack, t), t => $"BazaarSellTab_{t}", t => t == s.Selling, s.OpenSelling, 76, 206, 240, 56, 10, 24);
        var better = onlyGear || s.Selling == SellTab.Gear ? Array.Empty<Bazaar.CombineOption>() : Bazaar.CombineOptions(run, pack).ToArray();
        double top = 280;
        if (SellList.AsksFirst(s.Selling)) { p.Text("A card you sell here leaves your deck.", 80, 296, 22, bold: false); top = 312; }
        double end = better.Length > 0 ? 812 : 1012;
        if (SellList.Count(run, pack, s.Selling) == 0) p.Text(SellList.Empty(run, s.Selling), 90, top + 60, 28, Paper.Quiet, room: 1300);
        else p.Scroll(70, top, 1404, end - top, List, s.At, s.Moved);
        if (better.Length > 0)
        {
            p.Sheet(76, 824, 1364, 190, Paper.Sky, line: 3.6);
            RunPages.Combine(p, run, pack, better, s.CombineTo, s.ChooseCombine, s.Combine, null, 104, 832, 1308, 176);
        }

        double List(Paper on)
        {
            double y = 4;
            if (s.Selling == SellTab.Gear)
                foreach (var kind in SellList.Gear(run, pack).GroupBy(g => g.Worn))
                {
                    on.Text(kind.Key ? "You wear" : "In your bag", 8, y + 24, 25);
                    y += 40;
                    int i = 0;
                    foreach (var (piece, worn, price) in kind)
                    {
                        double x = 4 + i % 2 * 690, row = y + i / 2 * 92;
                        i++;
                        on.Sheet(x, row, 674, 80, worn ? Paper.Sun : Paper.White, line: 3, edge: Palette.TierColour(piece.Tier), lift: 4);
                        on.Piece(piece, x + 62, row + 72, 92, 62);
                        on.Line(piece.Name, x + 122, row + 40, 25, 370);
                        on.Line($"{GearText.SlotName(piece.Slot)}, level {piece.Level}", x + 122, row + 66, 19, 370, Paper.Quiet, false);
                        on.GearSpot($"SellPiece_{piece.Id}", piece, pack, RunGear.WornFor(run, pack, piece), x, row, 500, 80);
                        on.Button($"{(worn ? "BazaarSellWorn" : "BazaarSellGear")}_{piece.Id}", $"Sell {price}", x + 508, row + 11, 150, 58, () => (worn ? s.SellWorn : s.SellGear)(piece), 25, Paper.Green);
                    }
                    y += (i + 1) / 2 * 92 + 10;
                }
            else
            {
                int i = 0;
                foreach (var one in Bazaar.SellRows(run, pack, s.Selling))
                {
                    double x = 4 + i % 2 * 690, row = y + i / 2 * 92;
                    i++;
                    var spell = one.Spell;
                    on.Sheet(x, row, 674, 80, Paper.White, line: 3, lift: 4);
                    if (ArtBook.Game.Has(spell.Family)) on.Art(spell.Family, Palette.SchoolColour(spell.SchoolId), x + 62, row + 74, 90, 66); else on.Medal(spell.SchoolId, x + 62, row + 40, 24);
                    on.Line(one.Label, x + 122, row + 49, 26, 370);
                    on.CardSpot($"SellCard_{spell.Id}", spell, run.Level, x, row, 500, 80);
                    on.Button($"BazaarSell_{spell.Id}", $"Sell {Bazaar.SpellSellPrice(run, pack, spell)}", x + 508, row + 11, 150, 58, () => s.SellCard(spell), 25, Paper.Green);
                }
                y += (i + 1) / 2 * 92;
            }
            return y;
        }
    }

    // ---- the stash

    private static void Stash(Paper p, Shop s)
    {
        var run = s.Who.Run;
        p.Sheet(90, 226, 640, 770, "#ffe9a8", tape: 2, line: 4);
        p.Draw(on =>
        {
            on.Push(410, 470, 1.02);
            on.Shape("M-120 -210 Q-150 -190 -150 -140 L-150 90 Q-146 130 -100 130 L100 130 Q148 130 150 90 L150 -140 Q150 -190 120 -210 Z", "#dff0f6>#8fc4dc", Paper.Ink, 5);
            for (int i = 0; i < 22 && run.Stashed > 0; i++) PaperLook.Disc(on, -112 + i % 7 * 37 + (i * 7 % 9 - 4), 104 - i / 7 * 42 + (i * 5 % 9 - 4), 25, i % 3 == 0 ? "#f0a020" : "#ffcf3f", Paper.Ink, 3);
            on.Shape("M-132 -250 L132 -254 L128 -204 L-128 -200 Z", "#b8703a", Paper.Ink, 5);
            foreach (var (x, y, r) in new[] { (-42.0, -110.0, 30.0), (44, -114, 23) }) { PaperLook.Disc(on, x, y, r, "#fffdf4", Paper.Ink, 4); PaperLook.Disc(on, x + 4, y + 8, r * .45, Paper.Ink); }
            on.Shape("M-40 -52 Q4 -34 46 -56", null, Paper.Ink, 6);
            on.Pop();
        });
        p.Title($"{Many(run.Stashed)} gold", 410, 640, 70, .5, 580);
        p.Text(RunBankText.StashSafe, 130, 776, 27, bold: false, room: 560, lines: 3);
        p.Text(RunBankText.StashedLine(run.Stashed), 130, 900, 27, room: 560, lines: 1);
        p.Spot("StashLine", 120, 870, 580, 44, null);
        p.Sheet(790, 226, 640, 770, Paper.White, line: 4);
        p.Title("Put gold away", 1110, 252, 48, .5);
        p.Text($"You have {Many(run.Gold)} gold.", 1110, 360, 27, bold: false, align: .5);
        int[] sums = [10, 50];
        for (int i = 0; i < 2; i++) { int gold = sums[i]; p.Button($"StashPut_{gold}", $"+{gold}", 836 + i * 188, 400, 172, 120, () => s.PutIn(gold), 52, Paper.Chosen, run.Gold >= gold ? null : $"You have {run.Gold} gold."); }
        p.Button("StashPutAll", "All", 1212, 400, 172, 120, () => s.PutIn(run.Gold), 52, Paper.Chosen, run.Gold > 0 ? null : "You have no gold.");
        p.Title("Take it back", 1110, 590, 48, .5);
        p.Text("Only what you put in at this bazaar.", 1110, 698, 25, bold: false, align: .5);
        p.Button("StashBack", "Take back", 836, 740, 548, 120, s.TakeBack, 52, Paper.Blue, run.Stashed > s.StashedBefore ? null : "You put nothing in at this bazaar.");
    }
}
