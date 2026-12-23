namespace ArcanaDuel.Art.Look;

/// <summary>What stands on a card that is no element of its own.</summary>
/// <param name="Colour">The school's colour (or that of an item card).</param>
/// <param name="Maker">The colour of the school that makes it out of two others, or null.</param>
/// <param name="SunDamage">The damage of the sun card on it, 0 when there is none.</param>
/// <param name="WordsHigh">How high the sheet for the words is, in the card's units of 176 x 264.</param>
public readonly record struct CardLookOf(string Title, string Colour, string? Maker, bool Treasure, int SunDamage, bool Selected, bool Fits, bool Dim, double WordsHigh)
{
    /// <summary>The spikes are drawn by whoever holds the cards, under all of them: two enchanted cards side by side do not cover each other's signs.</summary>
    public bool SpikesBelow { get; init; }
}

/// <summary>The new look of a card, for both versions. Sizes are those of the card control (176 x 264); the pieces are drawn on a card 132 wide.</summary>
public static class CardLook
{
    public const double Width = 176, Height = 264, Unit = Width / Pieces.CardW;

    /// <summary>What the signs of a card go out over its edge, so that nothing may cut them off there.</summary>
    public const double Out = 18;

    /// <summary>The number of the sheet's height as a piece has it: whole units, so there are few of them.</summary>
    private static int Sheet(double high) => (int)Math.Round(high / Unit);

    /// <summary>Everything under the signs. False = something is still being painted.</summary>
    public static bool Frame(IBoard on, in CardLookOf c)
    {
        string frame = FormattableString.Invariant($"ui/card/{Sheet(c.WordsHigh)}/{(c.Maker is null || c.Treasure ? "" : ArtColours.Fresh(c.Maker))}/{(c.Selected ? "#fff200" : c.Fits ? "#4dff7c" : c.Treasure ? "#ffc61a" : "")}");
        var dim = new Placed(c.Dim);
        // The board first, to know whether it is there: without it none of the rest makes sense.
        bool ready = c.SpikesBelow || Spikes(on, c.SunDamage, 0, 0, c.Dim);
        ready &= on.Piece(frame, c.Colour, 0, 0, Unit, dim);
        if (c.Treasure) on.Piece("ui/knobs", "#ffd84a", 0, 0, Unit, dim);
        if (ready) Name(on, c.Title, c.Dim);
        return ready;
    }

    /// <summary>The sun edge of a card with its corner there. Nothing for a card without a sun card on it.</summary>
    public static bool Spikes(IBoard on, int sunDamage, double x, double y, bool dim) =>
        sunDamage <= 0 || on.Piece(FormattableString.Invariant($"ui/sun/{SunEdge.Size(sunDamage):0.##}"), "#e8791a", x, y, Unit, new Placed(dim));

    /// <summary>The name on its band: one line, or two smaller ones when it is long.</summary>
    private static void Name(IBoard on, string title, bool dim)
    {
        var ink = dim ? Inked.Grey : Inked.Cream;
        foreach (var (text, y, size) in NameLines(on, title)) on.Words(text, Width / 2, y, size, ink);
    }

    private const double Room = 160;

    /// <summary>The lines of a name, where each starts and how high its capitals are.</summary>
    public static IReadOnlyList<(string Text, double Y, double Size)> NameLines(IBoard on, string title)
    {
        double one = Math.Min(15, 15 * Room / Math.Max(1, on.Wide(title, 15)));
        string[] words = title.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (one >= 11 || words.Length < 2) return new[] { (title, 3 + (17 - one) / 2, one) };
        // The break that makes the longer line shortest.
        var best = Enumerable.Range(1, words.Length - 1).Select(i => (A: string.Join(' ', words[..i]), B: string.Join(' ', words[i..])))
            .MinBy(l => Math.Max(on.Wide(l.A, 10), on.Wide(l.B, 10)));
        double two = Math.Min(10.5, 10.5 * Room / Math.Max(on.Wide(best.A, 10.5), on.Wide(best.B, 10.5)));
        if (two <= one) return new[] { (title, 3 + (17 - one) / 2, one) };
        return new[] { (best.A, -1.0, two), (best.B, 1.5 + two, two) };
    }

    // ---- the signs, each round the middle of its own box

    public static void Pips(IBoard on, double x, double y, string number, bool dim)
    {
        on.Piece("ui/pips", dim ? "#cfc7b4" : "#ffe27a", x, y, Unit);
        double size = number.Length > 1 ? 17 : 21;
        on.Words(number, x, y - 18, size, dim ? Inked.Red : Inked.Gold);
    }

    public static void School(IBoard on, double x, double y, string school, string colour, bool dim, double r = 18) =>
        on.Piece("ui/medal/" + school, colour, x, y, r / 20, new Placed(dim));

    public static void Accuracy(IBoard on, double x, double y, string number, bool dim)
    {
        on.Piece("ui/accuracy", "#2c2550", x, y, Unit, new Placed(dim));
        on.Words(number, x, y - 4.7, 9.4, dim ? Inked.Grey : Inked.Gold);
    }

    /// <param name="sign">A sign of the drawings (<c>sign.damage</c>, <c>icon.prism</c>).</param>
    public static void Kind(IBoard on, double x, double y, string sign, bool dim)
    {
        on.Piece("ui/kind", "#fff0cc", x, y, Unit, new Placed(dim));
        on.Piece(sign, "#d8432a", x, y, .78, new Placed(dim));
    }

    public static void Letter(IBoard on, double x, double y, string letter)
    {
        on.Piece("ui/letter", "#2c2550", x, y, Unit);
        on.Words(letter, x, y - 7, 14, Inked.Gold);
    }

    /// <summary>The bar on the lower edge: may it be used against the computer, the level, may it be used in PvP.</summary>
    public static void Modes(IBoard on, double x, double y, bool pve, string level, bool pvp, bool dim)
    {
        on.Piece(FormattableString.Invariant($"ui/modes/{(pve ? 1 : 0)}/{(pvp ? 1 : 0)}"), "#2c2550", x, y, Unit, new Placed(dim));
        on.Piece("sign.plate", "#d8432a", x - 23, y, .4, new Placed(dim, pve ? 0 : .7));
        on.Piece("sign.sword", "#d8432a", x + 23, y, .43, new Placed(dim, pvp ? 0 : .7));
        if (level.Length > 0) on.Words(level, x, y - 6, 12, dim ? Inked.Grey : Inked.Gold);
    }

    /// <summary>The drawing of a sign in a line of words, or of a school's mark there, its colour, and its scale for a sign that goes 20 to each side.</summary>
    public static (string Name, string Colour, double Scale) SignOf(string name) => ArtColours.School(name) is { } colour ? ("ui/medal/" + name, colour, .94) : ("sign." + name, "#d8432a", 1.02);

    // ---- the deck

    /// <summary>The main deck face down with the number of cards left, and the cards under it.</summary>
    public static bool Deck(IBoard on, int layers, double step)
    {
        for (int i = layers - 1; i >= 1; i--) on.Piece("ui/back", "#3a2a8a", i * step, i * 1.5, Unit);
        return on.Piece("ui/back", "#3a2a8a", 0, 0, Unit);
    }

    public static void Count(IBoard on, double x, double y, string number)
    {
        on.Piece("ui/count", "#2c2550", x, y, Unit);
        on.Words(number, x, y - 11.5, number.Length > 2 ? 18 : 23, Inked.Gold);
    }
}
