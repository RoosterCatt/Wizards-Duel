using System.Collections.Concurrent;
using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Logic.Pages;

/// <summary>Changing a deck in the new look: an open book like the deck of career mode (user, 2026-12-29; <see cref="Career.CareerDeck"/>). On the left the deck in squares, one for every copy, on the right the cards to choose from,
/// six on a page. The frame with the cards stays while the page is open; what a click changes is drawn again: <see cref="Left"/> and <see cref="Right"/>.</summary>
internal static class DeckEditorPages
{
    private const double BookX = 36, BookY = 100, BookW = 1848, BookH = 958, PageW = 886, LeftX = BookX + 30, RightX = BookX + BookW - 30 - PageW, PageY = BookY + 24, PageH = BookH - 48;
    /// <summary>What is on a page keeps clear of its edge.</summary>
    private const double In = 20, W = PageW - 2 * In, Top = PageY + 16, Foot = PageY + PageH - 16 - 54;
    private const double L = LeftX + In, R = RightX + In;
    private const double SignsHigh = 66, ChipHigh = 40, CardsY = Top + SignsHigh + 2 * (ChipHigh + 8) + 14, CardsHigh = Foot - 8 - CardsY;
    private const string Line = "#3a1a16", Leaf = "#fbeac4", FullDot = "#ffd021", EmptyDot = "#c23a2c";

    /// <summary>The version's own parts. Left and Right are empty places that the page fills with a page of their own.</summary>
    public sealed record Parts(object Browser, object Search, object Mark, object Name, object Clock, object Left, object Right);

    public static void Frame(Paper p, string title, Parts parts, Action done)
    {
        p.Head(title, room: 620);
        p.Draw(on =>
        {
            PaperLook.Box(on, BookX + 6, BookY + 10, BookW, BookH, 26, "#1d0b22");
            PaperLook.Box(on, BookX, BookY, BookW, BookH, 26, "#6a2f22", Line, 5);
            PaperLook.Box(on, BookX + 10, BookY + 10, BookW - 20, BookH - 20, 18, null, "#d8a03a", 3);
            foreach (double x in new[] { LeftX, RightX }) PaperLook.Box(on, x, PageY, PageW, PageH, 12, Leaf, Line, 3.5);
            PaperLook.Box(on, BookX + BookW / 2 - 8, PageY - 8, 16, PageH + 16, 6, "#4a1c16", Line, 2);
        });
        p.Put(parts.Left, 0, 0, Paper.W, Paper.H);
        p.Put(parts.Right, 0, 0, Paper.W, Paper.H);
        double k = CardsHigh / RowsHigh;
        p.Put(parts.Browser, R, CardsY, W / k, RowsHigh, k);
        p.Put(parts.Search, 1560, 28, scale: 1.6);
        p.Put(parts.Mark, L + 112, Top + 17, scale: 1.3);
        p.Put(parts.Name, L + 166, Top + 14, scale: 1.2);
        p.Put(parts.Clock, 1346, 22, Paper.W - 1346, 80);
        p.Button("Done", "Done", R + W - 190, Foot, 190, 54, done, 30, Paper.Green);
    }

    /// <summary>The time left in a draft; nothing while there is none.</summary>
    public static void Clock(Paper p, string time)
    {
        if (time.Length == 0) return;
        p.Sheet(1346, 22, 190, 62, Paper.Sun, line: 3.4, lift: 4);
        p.Line(time, 1441, 62, 26, 174, align: .5);
    }

    // ---- the left page: the deck

    /// <param name="Rows">The cards of the open pile, in order, with how many of each.</param>
    /// <param name="Schools">The school of the wizard can be changed here.</param>
    /// <param name="Pips">So can the pips it starts to collect.</param>
    /// <param name="Words">What to do, when nothing else is to be said.</param>
    /// <param name="Hint">Why the last click did nothing.</param>
    /// <param name="Items">The cards the worn gear of a run brings, or null; <paramref name="ItemsHead"/> is over them.</param>
    public sealed record LeftOf(ContentPack Pack, Deck Deck, int Level, bool Treasure, IReadOnlyList<(Spell Spell, int Copies)> Rows, DeckLimits Limits, bool Schools, string SchoolTip, bool Pips, string PipsTip, string Words, string Hint, bool Saved,
        bool HasCards, IReadOnlyList<ItemOf>? Items, string ItemsHead);

    public sealed record LeftClicks(Action<string> School, Action<string> PipSchool, Action<bool> Pile, Action<Spell> Less, Action<Spell> Spells, Action Clear, Action<ItemOf> Item);

    /// <summary>One item card of the worn gear.</summary>
    public sealed record ItemOf(Spell Spell, int Copies, Gear Piece, bool Off);

    public static void Left(Paper p, LeftOf now, LeftClicks go)
    {
        int count = DeckRules.Count(now.Deck, now.Treasure), most = now.Treasure ? now.Limits.Treasure : now.Limits.Cards;

        // The cards that change between the two piles, the board with the name, and how full it is.
        p.Draw(on =>
        {
            PaperLook.Box(on, L, Top, 84, 76, 12, now.Treasure ? PaperLook.Blue : PaperLook.Purple, Line, 3);
            for (int i = 0; i < 3; i++)
            {
                on.Push(L + 42, Top + 58, 1, -24 + i * 24);
                PaperLook.Box(on, -13, -44, 26, 38, 4, now.Treasure ? new[] { "#7ab8e8", "#e8876a", "#8ac878" }[i] : new[] { "#e8a820", "#ffc83a", "#ffe27a" }[i], Line, 2.4);
                on.Pop();
            }
            PaperLook.Box(on, L + 98, Top + 4, W - 98, 68, 12, now.Treasure ? "#e8b43a" : PageLook.Tile(Palette.SchoolColour(now.Deck.School), false), Line, 3);
        });
        p.Spot(now.Treasure ? "MainDeck" : "TreasureCards", L, Top, 84, 76, () => go.Pile(!now.Treasure),
            now.Treasure ? "Back to your main deck." : "Your treasure cards: drawn only when you ask for one in a duel, and gone once they are cast.");
        p.Line(now.Treasure ? $"{count} of {most} treasure cards" : $"{count} of {most} cards", L + W - 16, Top + 49, 28, 230, count > most ? Paper.Bad : Paper.Ink, align: 1);

        double y = Top + 90;
        if (now.Schools || now.Pips)
        {
            double half = W / 2 - 10, x = L;
            if (now.Schools) { Medals(x, "Your wizard", now.Deck.School, "WizardSchool", go.School, now.SchoolTip, s => $"Play this deck as a {Palette.SchoolName(s)} wizard."); x += half + 20; }
            if (now.Pips)
                Medals(x, now.Deck.FirstPipSchool is null ? "First pips: picked for you" : "First pips", now.Deck.FirstPipSchool, "PipSchool", go.PipSchool, now.PipsTip,
                    s => $"Start collecting {Palette.SchoolName(s)} pips. A school pip counts as 2 for spells of your school and of {Palette.SchoolName(s)}. Click the chosen one again to let the game pick.");
            y += 84;

            void Medals(double left, string head, string? chosen, string id, Action<string> pick, string about, Func<string, string> tip)
            {
                p.Line(head, left + 4, y + 20, 21, half, Paper.Quiet);
                p.Spot(id + "Words", left, y, half, 26, null, about);
                double step = half / 7;
                for (int i = 0; i < Palette.SchoolOrder.Count; i++)
                {
                    string s = Palette.SchoolOrder[i];
                    double mx = left + step * (i + .5), my = y + 52;
                    bool on = string.Equals(s, chosen, StringComparison.OrdinalIgnoreCase);
                    if (on) p.Draw(b => PaperLook.Disc(b, mx, my, 25, "#ffcf3f", Paper.Ink, 3));
                    p.Medal(s, mx, my, 19);
                    p.Spot(id + s, mx - step / 2 + 2, y + 27, step - 4, 50, () => pick(s), tip(s));
                    p.ChosenPlaces.Add((id + s, on));
                }
            }
        }

        // From below: the board and the words, then what PvP leaves out, then the item cards.
        p.Button("ClearDeck", "Clear", L, Foot, 130, 54, go.Clear, 27, Paper.Purple, now.HasCards ? null : "There is nothing in the deck to clear.");
        string words = now.Hint.Length > 0 ? now.Hint : !now.Saved ? "This deck could not be saved on this computer." : (count == 0 ? now.Treasure ? "No treasure cards. " : "No cards yet. " : "") + now.Words;
        p.Text(words, L + 148, Foot + 22, 20, now.Hint.Length > 0 || !now.Saved ? Paper.Bad : Paper.Quiet, room: W - 150, lines: 2);
        double foot = Foot - 10;
        if (now.Deck.Cards.Count + now.Deck.SideCards.Count > 0)
        {
            string? why = DeckRules.LeftOutInPvP(now.Pack, now.Deck, now.Level);
            int kinds = DeckRules.NotAllowed(now.Pack, now.Deck, DuelFormat.PvPAlternating, now.Level).Count;
            foot -= 28;
            p.Line(why is null ? $"Every card may be used in PvP at level {now.Level}." : $"{(kinds == 1 ? "1 card stays" : $"{kinds} cards stay")} out of a PvP duel, or only for fusing. Point here to see which.", L + 4, foot + 20, 20, W - 8, why is null ? Paper.Good : Paper.Ink);
            if (why is not null) p.Spot("PvPWords", L, foot - 2, W, 28, null, why);
        }
        if (now.Items is { } items)
        {
            const double high = 150;
            foot -= high + 70;
            p.Text(now.ItemsHead, L + 4, foot + 18, 18, Paper.Quiet, room: W - 8, lines: 2);
            p.Draw(on => PaperLook.Box(on, L - 4, foot + 58, W + 8, high + 8, 10, "#9aa2b4", Line, 3));
            var (across, side) = Fit(Math.Max(22, items.Count), W, high, 76);
            int places = Math.Max(items.Count, across * (int)(high / side));
            for (int i = 0; i < places; i++)
            {
                double x = L + i % across * side, top = foot + 62 + i / across * side;
                if (i >= items.Count) { Free(x, top, side, "#b8bfce", "#7d8598"); continue; }
                var item = items[i];
                Square(p, item.Spell, x, top, side, item.Off);
                p.Piece(item.Piece, x + side - 17, top + side - 5, 30, 26);
                if (item.Copies > 1) p.Title($"x{item.Copies}", x + 7, top + 8, 21);
                if (item.Off) p.Line("Out", x + side / 2, top + side / 2 + 8, 22, side - 8, Paper.Bad, align: .5);
                p.CardSpot($"ItemCard_{item.Spell.Id}", item.Spell, now.Level, x, top, side, side, () => go.Item(item));
            }
            foot -= 8;
        }

        // The deck itself, as large as its squares fit.
        int n = Math.Max(most, count);
        var (cols, size) = Fit(n, W, foot - y, 100);
        double off = (W - cols * size) / 2;
        int at = 0;
        foreach (var (spell, copies) in now.Rows)
            for (int c = 0; c < copies; c++, at++)
            {
                double x = L + off + at % cols * size, top = y + at / cols * size;
                Square(p, spell, x, top, size, false);
                p.CardSpot(c == 0 ? "Less" + spell.Id : $"Less{spell.Id}.{c + 1}", spell, now.Level, x, top, size, size, () => go.Less(spell));
                if (c == 0 && spell.Summons.Any()) p.Button("Spells" + spell.Id, "Spells", x + 6, top + size - 27, size - 12, 23, () => go.Spells(spell), 14, tip: "The spells of its minions, as cards.");
            }
        for (; at < n; at++) Free(L + off + at % cols * size, y + at / cols * size, size, now.Treasure ? "#f3dc9a" : "#ead3a2", "#c8a870");

        void Free(double x, double top, double side, string colour, string edge) => p.Draw(on => PaperLook.Box(on, x + 2.5, top + 2.5, side - 5, side - 5, 7, colour, edge, 2));
    }

    /// <summary>How many squares stand side by side, and how large, when so many shall fill this room.</summary>
    private static (int Across, double Side) Fit(int count, double wide, double high, double most) =>
        Enumerable.Range(6, 19).Select(c => (Across: c, Side: Math.Min(most, Math.Min(wide / c, high / Math.Ceiling(count / (double)c))))).MaxBy(g => g.Side);

    private static readonly ConcurrentDictionary<string, string> Drawings = new();

    /// <summary>A card as a small square: its drawing on the colour of its school, and the letter of a version.</summary>
    private static void Square(Paper p, Spell spell, double x, double y, double side, bool off)
    {
        string colour = Palette.SchoolColour(spell.SchoolId), art = Drawings.GetOrAdd(spell.Id, _ => DisplayModels.Face(new CardView(0, spell, false, true), 180).SpellId);
        double k = (side - 9) / 90;
        p.Draw(on =>
        {
            PaperLook.Box(on, x + 2.5, y + 2.5, side - 5, side - 5, 7, off ? "#c9c4c4" : PageLook.Tile(colour, false), Line, 2.6);
            var clip = on as IWideBoard;
            clip?.Clip(x + 4.5, y + 4.5, side - 9, side - 9);
            on.Piece(art, colour, x + side / 2 - 60 * k, y + side / 2 - 45 * k, k, new Placed(off, off ? .45 : 0));
            if (clip is not null) on.Pop();
        });
        if (spell.Letter is { } letter) p.Title($"{letter}", x + side - 8, y + 9, Math.Min(22, side * .28), 1);
    }

    // ---- the right page: the cards to choose from

    /// <summary>The dots beside a card: how many copies are in the open pile and how many may be; null where a number says more.</summary>
    /// <param name="pool">How many of each card there are, or null for all.</param>
    public static (int In, int Most)? Dots(Deck deck, Spell spell, IReadOnlyList<Spell> versions, IReadOnlyDictionary<string, int>? pool, bool treasure, DeckLimits limits)
    {
        if (!spell.GoesInDecks || pool is null && treasure) return null;
        int here = DeckRules.FamilyCopies(deck, spell.Family, treasure), most = treasure ? int.MaxValue : DeckRules.CopyLimit(deck, spell, limits);
        if (pool is not null) most = Math.Min(most, versions.Sum(v => pool.GetValueOrDefault(v.Id)) - DeckRules.FamilyCopies(deck, spell.Family, !treasure));
        most = Math.Max(here, most);
        return most > 10 ? null : (here, most);
    }

    /// <param name="Picked">The schools that are picked, none = all.</param>
    /// <param name="Cards">The dots of the six cards of the open page.</param>
    public sealed record RightOf(IReadOnlyList<string> Schools, IReadOnlyCollection<string> Picked, IReadOnlyCollection<CardGroup> Kinds, IReadOnlyCollection<int> Pips, bool PvPOnly, int Level, int Page, int Pages, int Count, IReadOnlyList<(int In, int Most)?> Cards);

    public sealed record RightClicks(Action<string?> School, Action<CardGroup> Kind, Action<int> Pips, Action PvP, Action All, Action<int> Turn);

    private static readonly (CardGroup Kind, string Text, string Tip)[] Kinds =
    [
        (CardGroup.Attack, "Attack", "Cards that do damage"), (CardGroup.Heal, "Heal", "Cards that heal"), (CardGroup.BladeOrTrap, "Blades", "Blades and traps: cards that make a later hit stronger"),
        (CardGroup.Shield, "Shield", "Cards that make a later hit on you weaker"), (CardGroup.Enchant, "Enchant", "Cards you put on another card in your hand"),
        (CardGroup.Fusion, "Fusion", "Cards you make out of two others in your hand"), (CardGroup.Other, "Other", "Weaknesses, auras, stuns and the rest"),
    ];

    public static void Right(Paper p, RightOf now, RightClicks go)
    {
        double step = W / (now.Schools.Count + 1);
        for (int i = 0; i <= now.Schools.Count; i++)
        {
            string? school = i == 0 ? null : now.Schools[i - 1];
            double left = R + i * step, x = left + step / 2, y = Top + 32;
            bool on = school is null ? now.Picked.Count == 0 : now.Picked.Contains(school);
            p.Draw(b =>
            {
                if (on) PaperLook.Box(b, left + 1, Top, step - 2, SignsHigh, 10, "#ffdf7a", Line, 3);
                if (school is not null) { b.Piece("ui/medal/" + school, Palette.SchoolColour(school), x, y, Math.Min(1.2, step / 48)); return; }
                for (int c = 0; c < 3; c++)
                {
                    b.Push(x, y + 20, 1, -22 + c * 22);
                    PaperLook.Box(b, -11, -40, 22, 34, 4, new[] { "#7ab8e8", "#e8876a", "#8ac878" }[c], Line, 2.2);
                    b.Pop();
                }
            });
            string id = "Tab_" + (school ?? "all");
            p.Spot(id, left, Top, step, SignsHigh, () => go.School(on ? null : school), school is null ? "Cards of all schools." : $"{Palette.SchoolName(school)} cards.");
            p.ChosenPlaces.Add((id, on));
        }
        p.Draw(on => PaperLook.Box(on, R, Top + SignsHigh, W, 4, 2, Line));

        double chips = Top + SignsHigh + 12;
        for (int i = 0; i < Kinds.Length; i++)
        {
            var (kind, text, tip) = Kinds[i];
            bool on = now.Kinds.Contains(kind);
            p.Button($"Kind{kind}", text, R + i * (W + 6) / 7, chips, (W - 36) / 7, ChipHigh, () => go.Kind(kind), 20, on ? Paper.Chosen : Paper.Purple, tip: tip, chosen: on);
        }
        chips += ChipHigh + 8;
        p.Text("Pips", R + 4, chips + 28, 22, Paper.Quiet);
        p.Pick(Enumerable.Range(0, CardFilter.ManyPips + 1).ToArray(), n => n == CardFilter.ManyPips ? $"{n}+" : $"{n}", n => $"Pips{n}", now.Pips.Contains, go.Pips, R + 60, chips, 52, ChipHigh, 6, 20);
        double rest = R + 60 + (CardFilter.ManyPips + 1) * 58 + 8, half = (R + W - rest - 8) / 2;
        p.Button("PvPOnly", "PvP only", rest, chips, half, ChipHigh, go.PvP, 20, now.PvPOnly ? Paper.Chosen : Paper.Purple, tip: $"Only cards that a level {now.Level} wizard may use in PvP", chosen: now.PvPOnly);
        bool any = now.Kinds.Count + now.Pips.Count > 0 || now.PvPOnly;
        p.Button("AllCards", "All cards", rest + half + 8, chips, half, ChipHigh, go.All, 20, Paper.Blue, any || now.Picked.Count > 0 ? null : "All cards are shown.");

        // The dots stand left of the cards of the browser, which has six on a page.
        double wide = W / 3, high = CardsHigh / 2, k = CardsHigh / RowsHigh, card = CardWide * k, dots = DotRoom * k;
        for (int i = 0; i < now.Cards.Count; i++)
        {
            if (now.Cards[i] is not { } d) continue;
            double x = R + i % 3 * wide + (wide - card + dots) / 2 - 16, y = CardsY + i / 3 * high + (CardTop + 16) * k;
            double apart = Math.Min(27, (CardHigh * k - 30) / Math.Max(1, d.Most));
            p.Draw(on => { for (int n = 0; n < d.Most; n++) PaperLook.Disc(on, x, y + n * apart, Math.Min(9.5, apart * .4), n < d.In ? FullDot : EmptyDot, Line, 2.4); });
        }

        p.Button("PageBack", "Before", R, Foot, 140, 54, () => go.Turn(-1), 27, Paper.Purple, now.Page > 0 ? null : "This is the first page.");
        p.Line($"{now.Page + 1} of {now.Pages}", R + 206, Foot + 36, 25, 116, align: .5);
        p.Button("PageOn", "More", R + 272, Foot, 140, 54, () => go.Turn(1), 27, Paper.Purple, now.Page < now.Pages - 1 ? null : "This is the last page.");
        p.Line(now.Count == 1 ? "1 card" : $"{now.Count} cards", R + 534, Foot + 36, 22, 220, Paper.Quiet, align: .5);
    }

    /// <summary>The measures of the browser as a book: a card, the room of its dots, where its first row begins, and two rows with their badges.</summary>
    private const double CardWide = 176, CardHigh = 264, DotRoom = 26, CardTop = 14;
    public const double RowsHigh = 2 * 303;
}
