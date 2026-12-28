using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Logic.Pages;

/// <summary>Changing a deck in the new look (docs/new-look-art/source/tabs.js, page 4, and ui-rest.js, pages 8 and 9). The frame with the cards stays while the page is open;
/// what a click changes is drawn again on its two sheets: <see cref="Side"/> and <see cref="Items"/>.</summary>
internal static class DeckEditorPages
{
    /// <summary>How much larger the cards and the filter of the browser are than in the old look.</summary>
    private const double Large = 1.14;

    private const double SideX = 1362, SideY = 104, SideWide = 526, ItemsY = 800;

    /// <summary>The version's own parts. Side and Items are empty places that the page fills with a page of their own (1920 x 1080 as well, of which only the corner is used).</summary>
    public sealed record Parts(object Browser, object Mark, object Name, object Clock, object Side, object? Items);

    public static void Frame(Paper p, string title, string how, bool clock, Parts parts, Action done)
    {
        bool items = parts.Items is not null;
        p.Head(title, room: 560);
        p.Text(how, clock ? 1470 : 1670, clock ? 46 : 64, 23, "#fff0c8", align: 1, room: clock ? 620 : 860, lines: clock ? 2 : 1);
        if (clock) p.Put(parts.Clock, 1486, 22, Paper.W, Paper.H);
        p.Button("Done", "Done", 1700, 22, 184, 64, done, 32, Paper.Green);
        p.Page(36, 104, 1306, items ? ItemsY - 118 : 944, ruled: 0);
        double high = (items ? ItemsY - 136 : 916) - 6;
        p.Put(parts.Browser, 54, 122, 1276 / Large, high / Large, Large);
        if (parts.Items is { } row) p.Put(row, 36, ItemsY, Paper.W, Paper.H);
        p.Sheet(SideX, SideY, SideWide, 944, PaperLook.Paper, line: 4, lift: 12, seed: 5);
        p.Put(parts.Side, SideX, SideY, Paper.W, Paper.H);
        p.Put(parts.Mark, SideX + 24, SideY + 24, scale: 1.3);
        p.Put(parts.Name, SideX + 82, SideY + 18, scale: 1.26);
    }

    /// <summary>The time left in a draft; nothing while there is none.</summary>
    public static void Clock(Paper p, string time)
    {
        if (time.Length == 0) return;
        p.Sheet(0, 0, 190, 62, Paper.Sun, line: 3.4, lift: 4);
        p.Line(time, 95, 40, 26, 174, align: .5);
    }

    /// <param name="Wizard">Which school the wizard has, or null when it cannot be changed here.</param>
    /// <param name="Pips">Which pips it starts to collect, or null.</param>
    /// <param name="Hint">Why the last click did nothing.</param>
    public sealed record SideOf(ContentPack Pack, Deck Deck, int Level, bool Treasure, IReadOnlyList<(Spell Spell, int Copies)> Rows, string? Wizard, string? Pips, string Count, double Share, string Hint, bool Saved, bool HasCards, double At);

    public sealed record SideClicks(Action<string> School, Action<string> PipSchool, Action<bool> Pile, Action<Spell> Less, Action<Spell> More, Action<Spell> Spells, Action Clear, Action<double> Moved);

    public static void Side(Paper p, SideOf now, SideClicks go)
    {
        const double left = 24, wide = SideWide - 48;
        double y = 100;
        if (now.Wizard is { } wizard)
        {
            p.Line(wizard, left, y + 18, 20, wide);
            Medals(y + 26, now.Deck.School, "WizardSchool", go.School, s => $"Play this deck as a {Palette.SchoolName(s)} wizard.");
            y += 90;
        }
        if (now.Pips is { } pips)
        {
            double next = p.Text(pips, left, y + 18, 20, room: wide, lines: 2);
            Medals(next - 18, now.Deck.FirstPipSchool, "PipSchool", go.PipSchool,
                s => $"Start collecting {Palette.SchoolName(s)} pips. A school pip counts as 2 for spells of your school and of {Palette.SchoolName(s)}. Click the chosen one again to let the game pick.");
            y = next + 46;
        }
        p.Button("MainDeck", "Main deck", left, y, wide / 2 - 5, 54, () => go.Pile(false), 25, now.Treasure ? Paper.Purple : Paper.Chosen, tip: "The cards you draw from.", chosen: !now.Treasure);
        p.Button("TreasureCards", "Treasure cards", left + wide / 2 + 5, y, wide / 2 - 5, 54, () => go.Pile(true), 25, now.Treasure ? Paper.Chosen : Paper.Purple,
            tip: "Drawn only when you ask for one in a duel, and gone once they are cast.", chosen: now.Treasure);
        y += 88;
        p.Line(now.Count, left, y, 25, 240);
        p.Bar(left + 254, y - 17, wide - 260, now.Share, Paper.Good);
        y += 14;
        if (now.Hint.Length > 0) y = p.Text(now.Hint, left, y + 16, 20, Paper.Bad, room: wide, lines: 3) - 12;

        // from below: the board, then the words over it
        p.Button("ClearDeck", "Clear", left, 876, 150, 54, go.Clear, 28, Paper.Purple, now.HasCards ? null : "There is nothing in the deck to clear.");
        double foot = 864;
        if (now.Deck.Cards.Count + now.Deck.SideCards.Count > 0)
        {
            foot = DeckRules.LeftOutInPvP(now.Pack, now.Deck, now.Level) is null ? 836 : 738;
            DeckPages.Allowed(p, now.Pack, now.Deck, now.Level, left, foot + 20, wide, 20, 5);
        }
        if (!now.Saved) p.Text("This deck could not be saved on this computer.", left + 170, 898, 20, Paper.Bad, room: wide - 170, lines: 2);

        double top = y + 4;
        p.Scroll(left - 8, top, wide + 22, foot - top - 6, on =>
        {
            for (int i = 0; i < now.Rows.Count; i++) Row(on, now.Rows[i].Spell, now.Rows[i].Copies, 4 + i * 54);
            if (now.Rows.Count == 0) on.Text(now.Treasure ? "No treasure cards." : "No cards yet.", 14, 42, 26, Paper.Quiet);
            return Math.Max(foot - top - 6, 6 + now.Rows.Count * 54);
        }, now.At, go.Moved);

        void Medals(double at, string? chosen, string id, Action<string> pick, Func<string, string> tip)
        {
            double step = wide / 7;
            for (int i = 0; i < Palette.SchoolOrder.Count; i++)
            {
                string s = Palette.SchoolOrder[i];
                double x = left + step * (i + .5);
                if (string.Equals(s, chosen, StringComparison.OrdinalIgnoreCase)) p.Draw(on => PaperLook.Disc(on, x, at + 28, 27, "#ffcf3f", Paper.Ink, 3));
                p.Medal(s, x, at + 28, 21);
                p.Spot(id + s, x - step / 2 + 3, at, step - 6, 56, () => pick(s), tip(s));
                p.ChosenPlaces.Add((id + s, string.Equals(s, chosen, StringComparison.OrdinalIgnoreCase)));
            }
        }

        void Row(Paper q, Spell spell, int copies, double top)
        {
            const double w = wide - 12;
            var info = CardText.For(spell);
            string id = spell.Id, cost = info.Cost + (info.SchoolPips.Count == 0 ? "" : $"+{info.SchoolPips.Count}");
            bool brings = spell.Summons.Any();
            q.Sheet(4, top, w, 47, Paper.White, line: 2.6, lift: 3, seed: (int)top % 11);
            q.Medal(spell.SchoolId, 30, top + 24, 14);
            q.Line(cost, 66, top + 32, 22, 32, "#7a3a10", align: .5);
            q.Line(spell.Letter is null ? spell.Name : $"{spell.Name} {spell.Letter}", 88, top + 32, 22, w - 88 - (brings ? 216 : 134));
            q.CardSpot("Listed" + id, spell, now.Level, 4, top, w, 47);
            q.Spot("Cost" + id, 48, top, 36, 47, null, info.CostWords);
            if (brings) q.Button("Spells" + id, "Spells", w - 206, top + 7, 80, 34, () => go.Spells(spell), 18, tip: "Its spells, as cards.");
            q.Button("Less" + id, "-", w - 118, top + 5, 38, 38, () => go.Less(spell), 24, Paper.Purple, tip: $"Take one {spell.FullName} out");
            q.Line($"{copies}", w - 59, top + 33, 25, 34, align: .5);
            q.Button("More" + id, "+", w - 38, top + 5, 38, 38, () => go.More(spell), 24, Paper.Purple, tip: $"Put one more {spell.FullName} in");
        }
    }

    /// <summary>One item card of the worn gear.</summary>
    /// <param name="InDeck">How many copies of the same card are in the deck itself.</param>
    public sealed record ItemOf(Spell Spell, int Copies, Gear Piece, bool Off, int InDeck);

    /// <summary>The item cards the worn gear brings: no part of the deck, they are not counted.</summary>
    public static void Items(Paper p, string head, IReadOnlyList<ItemOf> items, int level, Action<ItemOf> click)
    {
        p.Sheet(0, 0, 1306, 248, "#f4dcf0", line: 4, lift: 9, seed: 6);
        p.Text(head, 24, 38, 22, room: 1258, lines: 2);
        p.Scroll(14, 76, 1284, 164, on =>
        {
            const double w = 408, h = 72;
            for (int i = 0; i < items.Count; i++)
            {
                var item = items[i];
                double x = 6 + i % 3 * (w + 10), y = 4 + i / 3 * (h + 8);
                string ink = item.Off ? "#8a7a8a" : Paper.Ink;
                on.Sheet(x, y, w, h, item.Off ? "#e6d8e2" : Paper.White, line: item.Off ? 2 : 3, lift: item.Off ? 1 : 4, seed: i);
                on.Medal(item.Spell.SchoolId, x + 28, y + h / 2, 17);
                on.Piece(item.Piece, x + 82, y + h - 8, 62, 56);
                on.Line(item.Spell.Letter is null ? item.Spell.Name : $"{item.Spell.Name} {item.Spell.Letter}", x + 122, y + 31, 22, w - 190, ink);
                on.Line((item.Off ? "Out of the deck. " : "") + (item.InDeck > 0 ? $"{item.Piece.Name}; {item.InDeck} more in the deck" : item.Piece.Name), x + 122, y + 58, 18, w - 190, item.Off ? Paper.Bad : Paper.Quiet, false);
                if (item.Off) on.Text($"x{item.Copies}", x + w - 16, y + 46, 28, ink, align: 1); else on.Title($"x{item.Copies}", x + w - 14, y + 20, 32, 1, halo: false);
                on.CardSpot($"ItemCard_{item.Spell.Id}", item.Spell, level, x, y, w, h, () => click(item));
            }
            return Math.Max(164, 8 + (items.Count + 2) / 3 * (h + 8));
        }, "items");
    }
}
