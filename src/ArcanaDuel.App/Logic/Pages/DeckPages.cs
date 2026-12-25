using ArcanaDuel.Art;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Logic.Pages;

/// <summary>The page of the decks in the new look (docs/new-look-art/source/tabs.js, page 3, and ui-rest.js, page 21).</summary>
internal static class DeckPages
{
    /// <summary>The decks of a school.</summary>
    /// <param name="Cards">The version's own card browser with the cards of the picked deck, or null while it has none.</param>
    /// <param name="Groups">What the main deck is made of, in words.</param>
    /// <param name="Sure">Delete was clicked once.</param>
    public sealed record Shown(DeckBook Book, ContentPack Pack, string School, int Level, Func<Deck, string> Size, string Groups, object? Cards, bool Sure, double At);

    public sealed record Clicks(Action Back, Action<string> School, Action GearSets, Action<Deck> Choose, Action Make, Action Change, Action Copy, Action Delete, Action<double> Moved);

    /// <summary>The tabs of the schools.</summary>
    public static void SchoolTabs(Paper p, string school, string id, Action<string> open, double wide = 240)
    {
        var all = Palette.SchoolOrder;
        p.Tabs(all.Select(s => (id + Palette.SchoolName(s), Palette.SchoolName(s), ArtColours.Fresh(Palette.SchoolColour(s)))).ToArray(),
            all.ToList().IndexOf(school), i => open(all[i]), wide);
    }

    public static void Decks(Paper p, Shown now, Clicks go)
    {
        var book = now.Book;
        var picked = book.Chosen(now.School);
        p.Head("Decks", go.Back, room: 700);
        p.Button("GearSets", "Gear sets", 1690, 24, 190, 60, go.GearSets, 26, tip: "What your wizards wear in duels.");
        SchoolTabs(p, now.School, "Decks", go.School);

        p.Scroll(66, 204, 414, 832, on =>
        {
            double y = 4;
            var own = book.Own(now.School);
            on.Text("Your decks", 18, y + 26, 28);
            y += 46;
            foreach (var deck in own) y = Row(on, deck, 86);
            if (own.Count == 0)
            {
                on.Sheet(10, y, 376, 150, Paper.Sun, tape: 1, seed: 3);
                on.Text($"None for {Palette.SchoolName(now.School)} yet. Start with an empty one, or copy a ready-made deck and change it.", 30, y + 44, 22, bold: false, room: 336, lines: 4);
                y += 166;
            }
            on.Button("NewDeck", "New deck", 10, y + 4, 220, 66, go.Make, 28);
            y += 106;
            on.Text("Ready-made decks", 18, y + 6, 28);
            y += 26;
            foreach (var deck in book.Ready(now.School)) y = Row(on, deck, 72);
            return Math.Max(832, y + 6);

            double Row(Paper q, Deck deck, double h)
            {
                bool chosen = deck.Id == picked.Id;
                q.Sheet(10, y, 376, h, chosen ? "#ffd9a0" : Paper.White, line: chosen ? 5 : 3, lift: 4);
                q.Line(deck.Name, 32, y + h * .45, h > 80 ? 27 : 24, 340);
                q.Line(now.Size(deck), 32, y + h * .8, h > 80 ? 21 : 19, 340, bold: false);
                q.Spot("Deck_" + deck.Id, 10, y, 376, h, () => go.Choose(deck));
                return y + h + 12;
            }
        }, now.At, go.Moved);

        bool mine = book.IsOwn(picked);
        p.Title(picked.Name, 500, 212, 48, room: mine ? 820 : 990);
        if (mine)
        {
            p.Button("ChangeDeck", "Change", 1350, 208, 160, 60, go.Change, 26, tip: "Change this deck");
            p.Button("CopyDeck", "Copy", 1524, 208, 130, 60, go.Copy, 26);
            p.Button("DeleteDeck", now.Sure ? "Really?" : "Delete", 1668, 208, 170, 60, go.Delete, 26, now.Sure ? Paper.Chosen : Paper.Purple, tip: now.Sure ? "Click again to delete this deck for good." : null);
        }
        else p.Button("CopyDeck", "Copy and change", 1530, 208, 308, 60, go.Copy, 27);
        double at = 302;
        if (picked.About is { } about) at = p.Text(about, 504, at, 24, room: 1330, lines: 2);
        if (now.Groups.Length > 0) at = p.Text(now.Groups, 504, at, 23, bold: false, room: 1330, lines: 1);
        if (picked.Cards.Count + picked.SideCards.Count > 0) at = Allowed(p, now.Pack, picked, now.Level, 504, at, 1330);
        if (!book.IsSaved) at = p.Text("Your decks could not be saved on this computer.", 504, at, 22, Paper.Bad);

        double top = at - 12;
        if (now.Cards is not null) p.Put(now.Cards, 496, top, 1356 / Browser, (1036 - top) / Browser, Browser);
        else
        {
            p.Sheet(700, 480, 900, 300, Paper.Sun, tape: 1, line: 4);
            p.Title("Nothing in it yet", 990, 530, 48, room: 580);
            p.Text("There are no cards in this deck yet.", 992, 640, 27, bold: false, room: 580);
            p.Wizard(now.School, 850, 760, 230, "cast");
        }
    }

    /// <summary>All cards (docs/new-look-art/source/ui-pages.js, page 0): the frame; the cards with their filter and the number of them are the version's own parts.</summary>
    public static void AllCards(Paper p, object browser, object count, Action back, Action signs, Action create)
    {
        p.Head("All cards", back, room: 700);
        p.Button("CardSigns", "What the signs mean", 1254, 24, 370, 60, signs, 27);
        p.Button("CreateDeck", "Create deck", 1640, 24, 244, 60, create, 28, Paper.Green, tip: "A new deck in the deck editor, for the school picked below, or else for your wizard's school.");
        p.Page(36, 104, 1848, 944, ruled: 0);
        p.Put(count, 60, 118, scale: 1.3);
        p.Put(browser, 56, 158, 1812 / Browser, 878 / Browser, Browser);
    }

    /// <summary>How much larger the cards of a browser are on a page.</summary>
    private const double Browser = 1.16;

    /// <summary>Which cards PvP leaves out, and why.</summary>
    public static double Allowed(Paper p, ContentPack pack, Deck deck, int level, double x, double y, double room, double size = 21, int lines = 2) =>
        DeckRules.LeftOutInPvP(pack, deck, level) is { } why
            ? p.Text(why, x, y, size, why.Contains("leaves them out", StringComparison.Ordinal) ? Paper.Bad : Paper.Ink, room: room, lines: lines)
            : p.Text($"Every card may be used in PvP at level {level}.", x, y, size, Paper.Good, room: room, lines: lines);
}
