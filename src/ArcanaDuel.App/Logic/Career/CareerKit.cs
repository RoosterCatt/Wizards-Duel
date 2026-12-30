using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Careers;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Logic.Career;

/// <summary>A place on the screen that can be clicked. <see cref="Id"/> is its name for the tests, <see cref="Tip"/> what the bottom line says while the mouse is over it.</summary>
internal sealed record Hot(string Id, double X, double Y, double W, double H, Action Click, string? Tip = null)
{
    public bool Has(double x, double y) => x >= X && x < X + W && y >= Y && y < Y + H;
}

/// <summary>What the pages of career mode are drawn with: one drawing for WPF and OpenGL. The screen is <see cref="High"/> units high whatever the window, and as wide as that makes it. Everything is drawn anew each time,
/// and what can be clicked is written down while it is drawn.</summary>
internal sealed class CareerKit
{
    public const double High = 1080, Least = 1440;
    public const string Ink = "#2a1230", Quiet = "#6a5062", Good = "#2e7a36", Bad = "#b3241a", Blue = "#2a5a8a";

    private List<Hot> _hots = new(), _last = new();
    private readonly Dictionary<(string, double, double, bool), IReadOnlyList<string>> _wrapped = new();
    private IWideBoard _on = null!;

    public IWideBoard On => _on;
    public double W { get; private set; } = 1920;
    public double H { get; private set; } = High;
    /// <summary>The screen's pixels for one unit.</summary>
    public double Scale { get; private set; } = 1;
    public double Time { get; set; }
    public double MouseX { get; set; } = -1;
    public double MouseY { get; set; } = -1;
    public bool Down { get; set; }

    public IReadOnlyList<Hot> Hots => _last;
    public Hot? Over => _last.LastOrDefault(h => h.Has(MouseX, MouseY));

    /// <summary>Fits the units into a window. A narrow window shows less height of paper, never less than <see cref="Least"/> units of width.</summary>
    public void Fit(double width, double height)
    {
        Scale = Math.Max(.01, Math.Min(height / High, width / Least));
        (W, H) = (width / Scale, height / Scale);
    }

    public void Begin(IWideBoard on)
    {
        _on = on;
        _hots = new List<Hot>();
    }

    public void End() => _last = _hots;

    /// <summary>Nothing drawn so far can be clicked any more: a sheet lies over it.</summary>
    public void Cover() => _hots.Clear();

    public void Spot(string id, double x, double y, double w, double h, Action click, string? tip = null) => _hots.Add(new Hot(id, x, y, w, h, click, tip));
    public bool IsOver(double x, double y, double w, double h) => new Hot("", x, y, w, h, () => { }).Has(MouseX, MouseY);

    /// <summary>A button. One that can not be pressed says why when the mouse is on it.</summary>
    public void Button(string id, string text, double x, double y, double w, double h, Action click, string? whyNot = null, string? colour = null, string? tip = null)
    {
        bool can = whyNot is null, over = can && _last.LastOrDefault(s => s.Has(MouseX, MouseY))?.Id == id;
        DuelLook.Button(_on, text, w, h, colour ?? DuelLook.ButtonColour(text), can, over, over && Down, x: x, y: y);
        Spot(id, x, y, w, h, can ? click : () => { }, whyNot ?? tip);
    }

    public void Sheet(double x, double y, double w, double h, string colour = PaperLook.Paper, int tape = 0, string? edge = null, double lift = 8, double ruled = 0) =>
        PaperLook.Sheet(_on, x, y, w, h, new SheetOf(colour, Tape: tape, Seed: (int)(x + w * 3 + h) % 89, Edge: edge, Lift: lift, Ruled: ruled, Round: 14));

    public void Heading(string text, double x, double y, double size, double align = 0, Inked? ink = null, double room = 0)
    {
        if (room > 0) size = Math.Min(size, size * room / Math.Max(1, _on.Wide(text, size)));
        _on.Words(text, x, y, size, ink ?? Inked.Title, align);
    }

    /// <summary>One line. <paramref name="room"/> &gt; 0: smaller when it is longer than that.</summary>
    public void Line(string text, double x, double y, double size, string colour = Ink, double align = 0, bool bold = true, double room = 0)
    {
        if (room > 0 && _on.TextWide(text, size, bold) is var wide && wide > room) size *= room / wide;
        _on.Text(text, x, y, size, colour, align, bold);
    }

    /// <summary>The lines words make in this width.</summary>
    public IReadOnlyList<string> Wrap(string text, double width, double size, bool bold = true)
    {
        var key = (text, Math.Round(width), size, bold);
        if (_wrapped.TryGetValue(key, out var known)) return known;
        if (_wrapped.Count > 800) _wrapped.Clear();
        var lines = new List<string>();
        foreach (string part in text.Split('\n'))
        {
            string line = "";
            foreach (string word in part.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                string longer = line.Length == 0 ? word : line + " " + word;
                if (line.Length > 0 && _on.TextWide(longer, size, bold) > width) { lines.Add(line); line = word; }
                else line = longer;
            }
            lines.Add(line);
        }
        return _wrapped[key] = lines;
    }

    /// <summary>Words in as many lines as they need; gives the height they took. <paramref name="y"/> is their top.</summary>
    public double Words(string text, double x, double y, double width, double size, string colour = Ink, double align = 0, bool bold = true)
    {
        var lines = Wrap(text, width, size, bold);
        double step = size * 1.3;
        for (int i = 0; i < lines.Count; i++) _on.Text(lines[i], x + width * align, y + size * .95 + i * step, size, colour, align, bold);
        return lines.Count * step;
    }

    public double WordsHigh(string text, double width, double size, bool bold = true) => Wrap(text, width, size, bold).Count * size * 1.3;

    // ---- somebody

    /// <summary>A wizard with the feet there. <paramref name="size"/>: units of the screen for one of the figure (it is 160 high).</summary>
    public void Wizard(string school, string wearing, double x, double y, double size, bool left = false, double hop = 0, double turn = 0, bool dim = false, double lighter = 0, string pose = "stand")
    {
        Shadow(x, y, 27 * size, 6 * size);
        _on.Push(x, y - hop, 1, turn);
        _on.Piece($"wizard.{school}.{pose}", Palette.SchoolColour(school), left ? 50 * size : -50 * size, -157 * size, size, new Placed(dim, lighter, Flip: left, Wear: wearing));
        _on.Pop();
    }

    /// <summary>A creature with the feet there; it is drawn 120 wide and stands on 80. They look to the right as drawn.</summary>
    public bool Creature(string name, string school, double x, double y, double size, bool left = true, double hop = 0, double turn = 0, bool dim = false, double lighter = 0)
    {
        Shadow(x, y, 34 * size, 6 * size);
        _on.Push(x, y - hop, 1, turn);
        bool drawn = _on.Piece(name, Palette.SchoolColour(school), left ? 60 * size : -60 * size, -80 * size, size, new Placed(dim, lighter, Flip: left));
        _on.Pop();
        return drawn;
    }

    public void Shadow(double x, double y, double rx, double ry) => _on.Glow(x, y, rx * 1.3, ry * 1.5, "#0a1a1b", .5);

    /// <summary>The drawing of an enemy: its own, that of the one it looks like, or a wizard of its school.</summary>
    public static string DrawingOf(FightSeatInfo who) =>
        who.CharacterId is { } id && new[] { RunFoes.DrawingOf(id, who.Looks), id }.FirstOrDefault(ArtBook.Game.Has) is { } own ? own : $"wizard.{who.School}.stand";

    public static string Wearing(Run run, Content.ContentPack pack) => string.Join('|', new[] { "hat", "robe", "boots", "wand" }
        .Select(slot => run.GearWorn.Select(id => pack.Gear.FirstOrDefault(g => g.Id == id)).FirstOrDefault(g => g?.Slot == slot)).Where(g => g is not null).Select(g => g!.Look));

    // ---- cards and gear

    public const double CardW = CardLook.Width, CardH = CardLook.Height;

    /// <summary>A card of the game in the new look, at <paramref name="k"/> of its size.</summary>
    public void Card(Spell spell, double x, double y, double k, bool dim = false, bool chosen = false)
    {
        var face = DisplayModels.Face(new CardView(0, spell, false, true), 180);
        string ink = dim ? "#5a4c52" : "#4a1420";
        double size = 15;
        IReadOnlyList<IReadOnlyList<(string Bit, double X, double Wide)>> lines;
        const double wide = CardW - 38;
        do { lines = face.Signs.SelectMany(s => Signs(s, wide, size)).ToArray(); size -= .5; } while (lines.Count * size * 1.36 > 92 && size > 7);
        size += .5;
        double step = size * 1.36, sheet = Math.Max(58, lines.Count * step + 12);
        _on.Push(x, y, k);
        if (!CardLook.Frame(_on, new CardLookOf(face.Title, ArtColours.Fresh(face.ColourHex), face.MakerHex, false, 0, chosen, false, dim, sheet)))
            PaperLook.Box(_on, 2, 2, CardW - 4, CardH - 4, 12, ArtColours.Fresh(face.ColourHex), "#1d0b22", 3);
        double top = 27, foot = CardH - sheet - 23, room = foot - top, pk = Math.Min((CardW - 34) / 120, (room - 6) / 90);
        _on.Piece(face.SpellId, face.ColourHex, CardW / 2 - 60 * pk, top + room / 2 - 45 * pk, pk, new Placed(dim));
        for (int i = 0; i < lines.Count; i++)
        {
            double all = lines[i].Count == 0 ? 0 : lines[i][^1].X + lines[i][^1].Wide, left = CardW / 2 - all / 2, mid = CardH - 17 - sheet / 2 + (i - (lines.Count - 1) / 2.0) * step;
            Signs(lines[i], left, mid, size, ink, dim);
        }
        CardLook.Pips(_on, 13, 50, face.Cost, dim);
        CardLook.School(_on, CardW - 14, 46, face.SchoolId, ArtColours.Fresh(face.ColourHex), dim);
        CardLook.Accuracy(_on, 16, foot - 2, $"{Math.Round(spell.Accuracy * 100)}%", dim);
        CardLook.Modes(_on, CardW / 2, CardH - 6, face.Standard, face.Level?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "", face.Advanced, dim);
        _on.Pop();
    }

    /// <summary>One line with signs in it ("+40% {trap}"), its letters standing at <paramref name="y"/>; smaller if there is no room for it.</summary>
    public void SignLine(string text, double x, double y, double size, string colour = Ink, double align = 0, double room = 0, bool dim = false)
    {
        double wide = SignsWide(text, size);
        if (room > 0 && wide > room) (size, wide) = (size * room / wide, room);
        foreach (var line in Signs(text, double.MaxValue, size)) Signs(line, x - wide * align, y - size * .35, size, colour, dim);
    }
    public double SignsWide(string text, double size) => Signs(text, double.MaxValue, size).Select(l => l[^1].X + l[^1].Wide).DefaultIfEmpty(0).Max();
    /// <summary>A text with signs, broken so that no line is wider.</summary>
    public IReadOnlyList<string> WrapSigns(string text, double width, double size)
    {
        var lines = new List<string>();
        foreach (string word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            if (lines.Count > 0 && SignsWide($"{lines[^1]} {word}", size) <= width) lines[^1] += " " + word;
            else lines.Add(word);
        return lines;
    }

    private void Signs(IReadOnlyList<(string Bit, double X, double Wide)> line, double left, double mid, double size, string ink, bool dim)
    {
        foreach (var (bit, bx, w) in line)
            if (bit[0] == '{')
            {
                var (name, colour, scale) = CardLook.SignOf(bit[1..^1]);
                _on.Piece(name, colour, left + bx + w / 2, mid, scale * size * 1.32 / 40, new Placed(dim));
            }
            else _on.Text(bit, left + bx, mid + size * .35, size, CardSigns.Verbs.Contains(bit) && !dim ? "#6a1250" : ink);
    }

    /// <summary>The lines of a card's words with the signs in them: every bit, where it starts and how wide it is.</summary>
    private IEnumerable<IReadOnlyList<(string Bit, double X, double Wide)>> Signs(string text, double width, double size)
    {
        double sign = size * 1.32, space = size * .26;
        var line = new List<(string, double, double)>();
        double x = 0;
        foreach (string word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var bits = new List<(string Bit, double X, double Wide)>();
            double w = 0;
            foreach (string part in Parts(word))
            {
                double one = part[0] == '{' ? sign : _on.TextWide(part, size);
                bits.Add((part, w, one));
                w += one;
            }
            if (line.Count > 0 && x + space + w > width) { yield return line; line = new(); x = 0; }
            double start = line.Count > 0 ? x + space : 0;
            line.AddRange(bits.Select(b => (b.Bit, b.X + start, b.Wide)));
            x = start + w;
        }
        if (line.Count > 0) yield return line;
    }

    private static IEnumerable<string> Parts(string word)
    {
        for (int i = 0; i < word.Length;)
        {
            int end = word[i] == '{' ? word.IndexOf('}', i) + 1 : word.IndexOf('{', i);
            if (end <= 0) end = word.Length;
            yield return word[i..end];
            i = end;
        }
    }

    /// <summary>A piece of gear: its picture, name, kind and numbers.</summary>
    public void Gear(Gear piece, Content.ContentPack pack, double x, double y, double w, double h, Gear? worn = null)
    {
        Sheet(x, y, w, h, "#fffaf0", edge: Palette.TierColour(piece.Tier));
        var look = GearPictures.PartsOf(piece);
        _on.Piece(GearPictures.PaintedName(look), look.BaseColour, x + 14, y + 12, 1);
        double left = x + 146, room = w - 160;
        double at = y + 14;
        at += Words(piece.Name, left, at, room, 23);
        Line($"{GearText.KindAndSlot(piece)}, level {piece.Level}", left, at + 20, 18, Quiet, room: room);
        at = Math.Max(at + 34, y + 112);
        // Beside the worn piece: what every number becomes, better in green, worse in red (user, 2026-12-27).
        var lines = (worn is not null ? GearText.Against(worn, piece).Select(l => (Text: l.Text, Colour: l.Way > 0 ? Good : l.Way < 0 ? Bad : Ink))
            : GearText.Stats(piece).Select(s => (Text: $"{s.Label} {s.Text}", Colour: Ink)).Concat(GearText.DeckLine(piece) is { } deck ? new[] { (deck, Ink) } : Array.Empty<(string, string)>()))
            .Concat(GearText.Cards(piece, pack).Select(c => (c, Blue))).ToList();
        if (worn is not null) lines.Insert(0, ($"Against {worn.Name}, level {worn.Level}:", Quiet));
        else lines.Add(("You wear nothing in this place yet.", Quiet));
        double size = Math.Min(19, (y + h - 16 - at) / Math.Max(1, lines.Count) / 1.25);
        foreach (var (text, colour) in lines) { at += size * 1.25; Line(text, x + 20, at, size, colour, room: w - 40); }
    }
}
