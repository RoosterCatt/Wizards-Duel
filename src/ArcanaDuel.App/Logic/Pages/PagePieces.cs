using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Logic.Pages;

/// <summary>The board that opens the decks: what it says, what its tip says and why the deck is no good for the duel that is picked.</summary>
internal sealed record DeckFace(string Name, string? Problem, string Tip, Action Click)
{
    /// <param name="size">How the version says how large a deck is.</param>
    public static DeckFace Of(Deck? deck, string none, string? problem, Func<Deck, string> size, Action click) => new(deck?.Name ?? none, problem,
        deck is null ? "Click to look at your decks." : $"{deck.Name}: {size(deck)}. {(problem is null ? "" : problem + " ")}Click to pick another deck or to make your own.", click);
}

/// <summary>One of the choices of a row: what it says, its name for the tests, what its tip says.</summary>
internal sealed record Choice(string Text, string Id, string? Tip, bool On, Action Click, string? WhyNot = null);

/// <summary>Parts the pages of lobbies, tournaments and boss fights share.</summary>
internal static class PagePieces
{
    public const string Gold = "#ffe9a8", Off = "#e0d8ea";
    public static readonly IReadOnlyList<string?> Schools = new string?[] { null }.Concat(Palette.SchoolOrder).ToArray();

    public static string NameOf(string? school) => school is null ? "Random" : Palette.SchoolName(school);
    public static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>The schools as tiles in one row, null = random, with the tips they always had.</summary>
    public static void Tiles(Paper p, IReadOnlyList<string?> all, string? chosen, Func<string?, string> id, Action<string?> click, double x, double y, double step, double h, bool none = false, Func<string, int>? count = null, Func<string, string>? tip = null)
    {
        double w = step - Math.Max(8, step * .08);
        for (int i = 0; i < all.Count; i++)
        {
            string? s = all[i];
            double left = x + i * step;
            bool on = !none && Same(s, chosen);
            p.Sheet(left, y, w, h, PageLook.Tile(s is null ? "#8a7a9a" : Palette.SchoolColour(s), on), line: on ? 6 : 2.6, lift: 4, seed: i);
            if (count is null) p.Medal(s ?? "random", left + w / 2, y + h * (h < 100 ? .36 : .4), h < 100 ? h * .25 : Math.Min(w, h) * .27);
            else
            {
                p.Medal(s!, left + w * .28, y + h * .4, h * .24);
                p.Title(count(s!).ToString(), left + w * .69, y + h * .2, h * .4, .5, w * .5);
            }
            p.Line(NameOf(s), left + w / 2, y + h - (h < 100 ? 8 : 12), h > 100 ? 21 : 18, w - 8, on ? "#ffffff" : Paper.Ink, align: .5);
            p.Spot(id(s), left, y, w, h, () => click(s), tip is not null ? tip(s!) : s is null ? "A school and one of its decks, ready-made or your own, picked at random when the duel starts." : $"{NameOf(s)} school");
            p.ChosenPlaces.Add((id(s), on));
        }
    }

    public static void Deck(Paper p, string id, DeckFace deck, double x, double y, double w, double h, double letters = 0) =>
        p.Button(id, deck.Name, x, y, w, h, deck.Click, letters > 0 ? letters : Math.Min(32, h * .4), Paper.Purple, tip: deck.Tip);

    /// <summary>"Your deck", or that it has too few cards.</summary>
    public static void DeckWords(Paper p, DeckFace deck, double x, double y, double room, double size = 25, string label = "Your deck") =>
        p.Line(deck.Problem is null ? label : $"{label}, too few cards", x, y, size, room, deck.Problem is null ? Paper.Ink : Paper.Bad);

    /// <summary>A caption with its choices under it. They grow smaller when they do not fit into <paramref name="room"/>.</summary>
    public static void Row(Paper p, string caption, IReadOnlyList<Choice> all, double x, double y, double w, double room, double h = 56, double gap = 6, double letters = 25)
    {
        p.Text(caption, x + 4, y, 23);
        w = Math.Min(w, (room - (all.Count - 1) * gap) / all.Count);
        for (int i = 0; i < all.Count; i++) Pick(p, all[i], x + i * (w + gap), y + 12, w, h, letters);
    }

    public static void Pick(Paper p, Choice c, double x, double y, double w, double h, double letters = 25, string? colour = null) =>
        p.Button(c.Id, c.Text, x, y, w, h, c.Click, letters, c.On ? Paper.Chosen : colour ?? Paper.Purple, c.WhyNot, c.Tip, c.On);

    public const string LevelTip = "Every wizard in the duel has this level. It decides health and power pips, and in PvP which cards may be used.";

    /// <summary>The level with a minus and a plus.</summary>
    public static void Level(Paper p, string caption, int level, Action<int> set, double x, double y, double w = 76, double h = 56, string id = "Level") =>
        Number(p, caption, level, level > WizardLevels.Lowest ? () => set(WizardLevels.Fit(level - WizardLevels.Step)) : null, level < WizardLevels.Highest ? () => set(WizardLevels.Fit(level + WizardLevels.Step)) : null,
            "A lower level", "A higher level", LevelTip, x, y, w, h, id);

    public static void Number(Paper p, string caption, int now, Action? less, Action? more, string lessTip, string moreTip, string tip, double x, double y, double w, double h, string id)
    {
        p.Text(caption, x + 4, y, 23);
        p.Button(id + "Lower", "-", x, y + 12, w, h, () => less?.Invoke(), h * .6, Paper.Purple, less is null ? "This is the lowest." : null, lessTip);
        p.Row(x + w + 6, y + 14, w, h - 4);
        p.Text(now.ToString(), x + w * 1.5 + 6, y + 14 + h * .64, h * .52, align: .5);
        p.Spot(id + "Now", x + w + 6, y + 12, w, h, null, tip);
        p.Button(id + "Higher", "+", x + 2 * (w + 6), y + 12, w, h, () => more?.Invoke(), h * .5, Paper.Purple, more is null ? "This is the highest." : null, moreTip);
    }

    /// <summary>A line of a list: a school (or "?"), a name, small words under it.</summary>
    public static void Person(Paper p, string? school, string name, string? sub, double x, double y, double w, double h, string colour, bool strong = false, double right = 0, string? words = null, string wordsColour = Paper.Good, string? badge = null)
    {
        p.Sheet(x, y, w, h, colour, line: strong ? 4.6 : 2.6, lift: 4);
        double r = Math.Min(25, h * .31), left = x + Math.Max(56, 38 + r);
        p.Medal(school ?? "random", x + 32, y + h / 2, r);
        double z = Math.Min(24, h * .42), room = x + w - 14 - left - right - (words is null ? 0 : 74);
        if (badge is not null && sub is not null && room < 300)
        {
            // Too narrow for both in one line: name, badge and the rest under each other.
            p.Line(name, left, y + h * .35, Math.Min(22, h * .34), room);
            p.Line(badge, left, y + h * .61, Math.Min(18, h * .27), room, BadgeInk);
            p.Line(sub, left, y + h * .88, Math.Min(18, h * .27), room, bold: false);
        }
        else Named(p, name, badge, left, y + (sub is null ? h * .5 + z * .35 : h * .44), z, room);
        if (sub is not null && (badge is null || room >= 300)) p.Line(sub, left, y + h * .82, Math.Min(19, h * .29), room, bold: false);
        if (words is not null) p.Text(words, x + w - 14, y + h * .5 + 7, 19, wordsColour, align: 1);
    }

    /// <summary>The colour of the badge somebody wears, beside or under their name.</summary>
    public const string BadgeInk = "#5a34a8";

    /// <summary>A name and behind it, smaller, the badge its owner wears.</summary>
    public static void Named(Paper p, string name, string? badge, double x, double y, double size, double room, string colour = Paper.Ink, bool bold = true)
    {
        if (badge is null) { p.Line(name, x, y, size, room, colour, bold); return; }
        double wide = Math.Min(p.Wide(name, size, bold), room * .58);
        p.Line(name, x, y, size, wide, colour, bold);
        p.Line(badge, x + wide + size * .5, y, size * .74, room - wide - size * .5, BadgeInk);
    }

    /// <summary>Something that has no colour any more: a pale veil over a round sign.</summary>
    public static void Pale(Paper p, double x, double y, double r, string over) => p.Draw(on => PaperLook.Disc(on, x, y, r * 1.18, over + "c8"));

    /// <summary>The whole page darker, for a sheet that lies over it.</summary>
    public static void Veil(Paper p) => p.Draw(on => on.Shape("M-2000 -2000 H4000 V4000 H-2000 Z", "#180a2c98"));
}
