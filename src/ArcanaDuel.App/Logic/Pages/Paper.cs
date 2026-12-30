using System.Globalization;
using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.App.Logic.Pages;

/// <summary>How far the lists of a page are scrolled, each by a name of its own. The page keeps this one while its paper is drawn again and again.</summary>
internal sealed class ListPlaces
{
    private readonly Dictionary<string, double> _at = new(StringComparer.Ordinal);

    public double At(string list) => _at.GetValueOrDefault(list);
    public Action<double> Keep(string list) => to => _at[list] = to;

    /// <summary>All lists begin at the top again: the page shows something else now.</summary>
    public void Clear() => _at.Clear();
}

/// <summary>
/// A page of the new look, laid out once for both versions: 1920 x 1080 units whatever the window, the measures of the approved drawings (docs/new-look-art/source). Sheets, words and pictures are
/// drawn; buttons, cards and boxes to type in are real parts of the version (<see cref="Button"/>, <see cref="Card"/>, <see cref="Put"/>), so clicks, keys, tips and tests find them as in the old look.
/// </summary>
internal abstract class Paper
{
    public const double W = 1920, H = 1080;
    public const string Ink = PaperLook.Ink, Good = "#2f7a3a", Bad = "#b0201c", Quiet = "#6a5062";
    public const string Red = PaperLook.Red, Green = PaperLook.Green, Blue = PaperLook.Blue, Purple = PaperLook.Purple, Chosen = "#d8432a";
    public const string White = "#fffaf0", Yellow = "#ffe08a", Sun = "#fff0b8", Pink = "#ffe0d0", Sky = "#e0ecff", Leaf = "#e4f4d8", Lilac = "#e8dcf8";

    /// <summary>Everything that is drawn, in order; the version runs it on its board.</summary>
    protected List<Action<IBoard>> Under { get; } = new();

    /// <summary>All words on the page, for the tests.</summary>
    public List<string> Said { get; } = new();

    /// <summary>The words drawn on this paper itself and where they stand, for the tests: what a place of the page says (<see cref="SaidIn"/>).</summary>
    private readonly List<(string Text, double X, double Y)> _saidAt = new();

    /// <summary>The places of which one is chosen, with whether they are it, for the tests: a board knows it by itself.</summary>
    public List<(string Id, bool On)> ChosenPlaces { get; } = new();

    /// <summary>The pictures of gear on this paper: whose and where, for the tests.</summary>
    private readonly List<(string Id, double X, double Y)> _pieces = new();
    public IReadOnlyList<string> PiecesIn(double x, double y, double w, double h) => _pieces.Where(s => s.X >= x && s.X <= x + w && s.Y >= y && s.Y <= y + h).Select(s => s.Id).ToArray();

    /// <summary>The words drawn inside a part of this paper.</summary>
    public IReadOnlyList<string> SaidIn(double x, double y, double w, double h) => _saidAt.Where(s => s.X >= x && s.X <= x + w && s.Y >= y && s.Y <= y + h).Select(s => s.Text).ToArray();

    /// <summary>A page that has the parts of another one under names of its own gives them here.</summary>
    public Func<string, string> Name { get; set; } = id => id;

    /// <summary>Where the lists with a name stand (<see cref="Scroll(double, double, double, double, Func{Paper, double}, string)"/>); a page that is drawn again passes on the same one.</summary>
    public ListPlaces Lists { get; set; } = new();

    public void Paint(IBoard on)
    {
        foreach (var draw in Under) draw(on);
    }

    // ---- what a version brings

    /// <summary>How wide printed words are.</summary>
    protected abstract double TextWide(string text, double size, bool bold);

    /// <summary>How wide a line of this text would be.</summary>
    public double Wide(string text, double size, bool bold = true) => TextWide(text, size, bold);

    protected abstract void AddButton(string id, string text, double x, double y, double w, double h, double letters, string colour, bool chosen, Action click, string? whyNot, string? tip);

    /// <summary>A tab of the page: the open one is awake.</summary>
    protected abstract void AddTab(string id, string text, double x, double y, double w, double h, string colour, bool open, Action click);

    /// <summary>A card of the game around its middle, <paramref name="w"/> wide (it is 1.5 times as high).</summary>
    /// <param name="id">With a click: its name for the tests.</param>
    public abstract void Card(Spell spell, int level, double x, double y, double w, bool dim = false, bool chosen = false, string? id = null, Action? click = null, string? tip = null);

    /// <summary>A part of the version itself, as large as it says; with <paramref name="scale"/> it is made larger or smaller. Its left top corner is there.</summary>
    public abstract void Put(object part, double x, double y, double w = double.NaN, double h = double.NaN, double scale = 1);

    /// <summary>A place that can be clicked or says something under the mouse; what is seen there is drawn.</summary>
    /// <param name="tip">Words, or a part of the version.</param>
    public abstract void Spot(string id, double x, double y, double w, double h, Action? click, object? tip = null);

    /// <summary>The same with the tip of a piece of gear: all it gives, and with Shift beside what is worn.</summary>
    public abstract void GearSpot(string id, Gear piece, ContentPack pack, Gear? worn, double x, double y, double w, double h, Action? click = null);

    /// <summary>The same with a whole card as the tip.</summary>
    public abstract void CardSpot(string id, Spell spell, int level, double x, double y, double w, double h, Action? click = null);

    /// <summary>The board that goes back to the main screen.</summary>
    protected abstract void AddMenu(double x, double y, double w, double h);

    /// <summary>The board with the cog: opens the settings over the page (user, 2026-12-29).</summary>
    protected abstract void AddCog(double x, double y, double w, double h);

    /// <summary>A part of the page that is longer than its place: <paramref name="fill"/> draws it on a page of its own that begins at 0 0, and gives back how high it became.</summary>
    /// <param name="at">How far it is scrolled, kept by the page.</param>
    public abstract void Scroll(double x, double y, double w, double h, Func<Paper, double> fill, double at = 0, Action<double>? moved = null);

    /// <summary>The same for a list that stays where it is when the page is drawn again; <paramref name="list"/> is its name in <see cref="Lists"/>.</summary>
    public void Scroll(double x, double y, double w, double h, Func<Paper, double> fill, string list) => Scroll(x, y, w, h, fill, Lists.At(list), Lists.Keep(list));

    // ---- drawn

    public void Draw(Action<IBoard> draw) => Under.Add(draw);

    public void Sheet(double x, double y, double w, double h, string colour = PaperLook.Paper, int tape = 0, double ruled = 0, double top = 60, double line = 3.4, string? edge = null, double lift = 7, int seed = -1, double round = 10)
    {
        var how = new SheetOf(colour, line, seed < 0 ? (int)(x + w * 3 + h + y) % 89 : seed, ruled, top, tape, edge, lift, round);
        Under.Add(on => PaperLook.Sheet(on, x, y, w, h, how));
    }

    /// <summary>The large ruled sheet most pages lie on.</summary>
    public void Page(double x, double y, double w, double h, int tape = 0, double ruled = 48, double top = 60, string colour = PaperLook.Paper) => Sheet(x, y, w, h, colour, tape, ruled, top, 4, lift: 12);

    /// <summary>A small sheet of a list.</summary>
    public void Row(double x, double y, double w, double h, bool on = false, string colour = White) => Sheet(x, y, w, h, on ? Yellow : colour, line: on ? 5 : 2.8, lift: 4);

    /// <summary>Words in our own letters; <paramref name="y"/> is the top of the capitals. Longer than <paramref name="room"/>: smaller.</summary>
    public void Title(string text, double x, double y, double size, double align = 0, double room = 0, bool halo = true, Inked? ink = null)
    {
        Said.Add(text);
        _saidAt.Add((text, x, y));
        var paint = ink ?? (halo ? Inked.Title : Inked.Gold);
        Under.Add(on =>
        {
            double z = room > 0 ? Math.Min(size, size * room / Math.Max(1, on.Wide(text, size))) : size;
            on.Words(text, x, y + (size - z) / 2, z, paint, align);
        });
    }

    /// <summary>Printed words. <paramref name="y"/> is the line the first of them stand on; with <paramref name="room"/> they go on in the next line. Gives the line the next words can stand on.</summary>
    /// <param name="lines">More lines than this make the words smaller, so that nothing is ever cut off.</param>
    public double Text(string text, double x, double y, double size = 24, string colour = Ink, bool bold = true, double align = 0, double room = 0, int lines = 0)
    {
        if (text.Length == 0) return y;
        Said.Add(text);
        _saidAt.Add((text, x, y));
        var rows = Wrap(text, size, bold, room);
        while (lines > 0 && rows.Count > lines && size > 11) rows = Wrap(text, size -= .5, bold, room);
        double step = size * 1.32;
        for (int i = 0; i < rows.Count; i++)
        {
            string row = rows[i];
            double at = y + i * step, z = size;
            if (room > 0 && TextWide(row, z, bold) is var wide && wide > room) z *= room / wide;        // one word wider than the place
            Under.Add(on => on.Text(row, x, at, z, colour, align, bold));
        }
        return y + rows.Count * step;
    }

    private IReadOnlyList<string> Wrap(string text, double size, bool bold, double room)
    {
        if (room <= 0) return text.Split('\n');
        var rows = new List<string>();
        foreach (string part in text.Split('\n'))
        {
            string row = "";
            foreach (string word in part.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                string longer = row.Length == 0 ? word : row + " " + word;
                if (row.Length > 0 && TextWide(longer, size, bold) > room) { rows.Add(row); row = word; }
                else row = longer;
            }
            rows.Add(row);
        }
        return rows;
    }

    /// <summary>One line, smaller when it is longer than <paramref name="room"/>.</summary>
    public void Line(string text, double x, double y, double size, double room, string colour = Ink, bool bold = true, double align = 0)
    {
        if (text.Length == 0) return;
        if (TextWide(text, size, bold) is var wide && wide > room) size *= room / wide;
        Text(text, x, y, size, colour, bold, align);
    }

    public void Bar(double x, double y, double w, double share, string colour, double h = 24) => Under.Add(on =>
    {
        PaperLook.Bar(on, x - 3, y - 3, w + 6, h, 1, "#e8d6a8");
        PaperLook.Bar(on, x - 3, y - 3, w + 6, h, share, colour);
        if (share <= 0) PaperLook.Bar(on, x - 3, y - 3, w + 6, h, 1, "#e8d6a8");
    });

    public void Medal(string school, double x, double y, double r)
    {
        if (school == "random") Title("?", x, y - r * .8, r * 1.6, .5, ink: Inked.Gold);
        else Under.Add(on => DuelLook.Medal(on, school, x, y, r));
    }

    /// <summary>One of the signs the cards have: damage, heal, shield, gold ...</summary>
    public void Sign(string name, double x, double y, double r) => Under.Add(on => DuelLook.Sign(on, name, x, y, r));

    /// <summary>A gold coin that looks at you.</summary>
    public void Coin(double x, double y, double r = 26) => Under.Add(on =>
    {
        on.Push(x, y, r / 30);
        PaperLook.Disc(on, 0, 0, 30, "#ffcf3f", Ink, 3.4);
        PaperLook.Disc(on, 0, 0, 20, "#f0a020", Ink, 2);
        foreach (var (ex, ey, d) in new[] { (-7.0, -3.0, 7.0), (8, -4, 5) })
        {
            PaperLook.Disc(on, ex, ey, d, "#fffdf4", Ink, 2);
            PaperLook.Disc(on, ex + 1, ey, d * .5, Ink);
        }
        on.Pop();
    });

    /// <summary>A drawing of 120 x 90 in a box: its middle at <paramref name="x"/>, its feet at <paramref name="foot"/>.</summary>
    public void Art(string name, string colour, double x, double foot, double w, double h, bool dim = false, double lighter = 0, bool flip = false)
    {
        double k = Math.Min(w / 120, h / 90);
        Under.Add(on => on.Piece(name, colour, flip ? x + 60 * k : x - 60 * k, foot - 90 * k, k, new Placed(dim, lighter, Flip: flip)));
    }

    /// <summary>The picture of a piece of gear.</summary>
    public void Piece(Gear piece, double x, double foot, double w, double h)
    {
        _pieces.Add((piece.Id, x, foot - h / 2));
        var look = GearPictures.PartsOf(piece);
        Art(GearPictures.PaintedName(look), look.BaseColour, x, foot, w, h);
    }

    /// <summary>A wizard with the feet there, <paramref name="h"/> high.</summary>
    public void Wizard(string school, double x, double foot, double h, string pose = "stand", bool left = false, string wearing = "", bool dim = false)
    {
        double k = h / 160;
        Under.Add(on =>
        {
            on.Glow(x, foot, 38 * k, 9 * k, "#0a1a1b", .4);
            on.Piece($"wizard.{school}.{pose}", Palette.SchoolColour(school), left ? x + 50 * k : x - 50 * k, foot - 157 * k, k, new Placed(dim, Flip: left, Wear: wearing));
        });
    }

    /// <summary>The disc somebody stands on.</summary>
    public void Disc(double x, double y, string colour, double r) => Under.Add(on =>
    {
        on.Glow(x, y + r * .12, r * 1.25, r * .5, "#0a1a1b", .5);
        on.Push(x, y);
        string Oval(double rx, double ry) => string.Create(CultureInfo.InvariantCulture, $"M{-rx} 0 A{rx} {ry} 0 1 1 {rx} 0 A{rx} {ry} 0 1 1 {-rx} 0 Z");
        on.Shape(Oval(r, r * .36), ArtColours.Mix(colour, Ink, .6), Ink, 7);
        on.Push(0, -r * .07);
        on.Shape(Oval(r * .93, r * .31), $"{ArtColours.Mix(colour, "#ffffff", .7)}>{colour}", Ink, 5);
        on.Shape(Oval(r * .74, r * .23), null, "#ffffff55", 5);
        on.Pop();
        on.Pop();
    });

    public void Confetti(double x, double y, double wide, double high, int count) => Under.Add(on =>
    {
        string[] colours = ["#ffcf3f", "#d8432a", "#3a8fcb", "#3f9e49", "#7348c4", "#ff8ad0"];
        for (int i = 0; i < count; i++)
        {
            double R(double n) { double v = Math.Sin((i + 1) * n) * 43758.5453; return v - Math.Floor(v); }
            on.Push(x + (R(12.9) - .5) * wide, y + (R(78.2) - .5) * high, 1, R(37.7) * 180);
            on.Shape("M-9 -4 L8 -5 L9 4 L-8 5 Z", colours[i % colours.Length], Ink, 1.4);
            on.Pop();
        }
    });

    // ---- parts that are there on many pages

    public void Button(string id, string text, double x, double y, double w, double h, Action click, double letters = 0, string colour = Red, string? whyNot = null, string? tip = null, bool chosen = false)
    {
        Said.Add(text);
        AddButton(id, text, x, y, w, h, letters > 0 ? letters : h * .46, colour, chosen, click, whyNot, tip);
    }

    /// <summary>A row of buttons of which one is chosen.</summary>
    public void Pick<T>(IReadOnlyList<T> all, Func<T, string> text, Func<T, string> id, Func<T, bool> chosen, Action<T> click, double x, double y, double w, double h = 50, double gap = 8, double letters = 22, Func<T, string?>? whyNot = null)
    {
        for (int i = 0; i < all.Count; i++)
        {
            var one = all[i];
            bool on = chosen(one);
            Button(id(one), text(one), x + i * (w + gap), y, w, h, () => click(one), letters, on ? Chosen : Purple, whyNot?.Invoke(one), chosen: on);
        }
    }

    /// <summary>The top of every page: Back, Menu, the settings and what the page is.</summary>
    /// <param name="menu">False on the settings themselves: they lie over a page and only go back to it.</param>
    public void Head(string title, Action? back = null, string? right = null, double room = 0, bool menu = true)
    {
        double x = 36;
        if (back is not null) { Button("Back", "Back", x, 24, 120, 60, back, 28); x += 134; }
        if (menu)
        {
            AddMenu(x, 24, 130, 60);
            AddCog(x + 138, 24, 64, 60);
        }
        Title(title, x + (menu ? 226 : 10), 26, 54, room: room > 0 ? room : right is null ? 1240 : 840);
        if (right is not null) Line(right, 1880, 66, 24, 700, "#fff0c8", align: 1);
    }

    /// <summary>A page with tabs on its upper edge. The open one is on the paper.</summary>
    public void Tabs(IReadOnlyList<(string Id, string Text, string Colour)> tabs, int open, Action<int> click, double w = 270, double y = 176, double x = 36, double wide = 1848, double ruled = 48)
    {
        for (int i = 0; i < tabs.Count; i++) if (i != open) One(i);
        Page(x, y, wide, H - 32 - y, ruled: ruled);
        if (open >= 0 && open < tabs.Count) One(open);
        void One(int i)
        {
            bool on = i == open;
            Said.Add(tabs[i].Text);
            AddTab(tabs[i].Id, tabs[i].Text, x + 46 + i * (w + 8), on ? y - 88 : y - 74, w, on ? 96 : 76, tabs[i].Colour, on, () => click(i));
        }
    }

    /// <summary>The seven schools, with "random" first when there is one, as tiles.</summary>
    public void Schools(IReadOnlyList<string> all, string chosen, Func<string, string> id, Action<string> click, double x, double y, double w = 118, double h = 120, double gap = 8, int perRow = 8)
    {
        for (int i = 0; i < all.Count; i++)
        {
            string s = all[i];
            double left = x + i % perRow * (w + gap), top = y + i / perRow * (h + gap);
            bool on = s == chosen;
            string colour = s == "random" ? "#8a7a9a" : Palette.SchoolColour(s), name = s == "random" ? "Random" : Palette.SchoolName(s);
            Sheet(left, top, w, h, PageLook.Tile(colour, on), line: on ? 6 : 2.6, lift: 4, seed: i);
            Medal(s, left + w / 2, top + h * .4, Math.Min(w, h) * .26);
            Line(name, left + w / 2, top + h - 12, 20, w - 10, on ? "#ffffff" : Ink, align: .5);
            Spot(id(s), left, top, w, h, () => click(s));
            ChosenPlaces.Add((id(s), on));
        }
    }
}
