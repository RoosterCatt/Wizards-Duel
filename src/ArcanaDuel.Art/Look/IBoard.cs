namespace ArcanaDuel.Art.Look;

/// <summary>What the new look draws on. WPF and OpenGL each have one, so every frame, plate and button is written once.</summary>
public interface IBoard
{
    /// <summary>A painted drawing or piece with its own 0 0 at that place. False = it is still being painted and nothing was drawn.</summary>
    /// <param name="scale">How large one unit of the drawing is.</param>
    bool Piece(string name, string colour, double x, double y, double scale = 1, in Placed how = default);

    /// <summary>Has a piece painted that is needed soon at <paramref name="scale"/>.</summary>
    void Ask(string name, string colour, double scale) { }

    /// <summary>How wide words in our own capitals are, <paramref name="size"/> high.</summary>
    double Wide(string text, double size);

    /// <summary>Words in our own capitals.</summary>
    /// <param name="x">Their left edge, their middle or their right edge (<paramref name="align"/> 0, 0.5, 1).</param>
    /// <param name="y">The top of a capital.</param>
    void Words(string text, double x, double y, double size, in Inked ink, double align = 0.5);

    /// <summary>A shape that is not painted: a bar, a liquid, a line of dashes. Colours are <c>#rrggbb</c> or <c>#rrggbbaa</c>; <c>#a>#b</c> runs from the top left to the bottom right corner.</summary>
    void Shape(string path, string? fill, string? line = null, double width = 0);

    /// <summary>A soft light round a point.</summary>
    void Glow(double x, double y, double rx, double ry, string colour, double strength);

    /// <summary>How wide printed words are.</summary>
    double TextWide(string text, double size, bool bold = true);

    /// <summary>Printed words in one line, <paramref name="y"/> is the line they stand on.</summary>
    void Text(string text, double x, double y, double size, string colour, double align = 0, bool bold = true);

    /// <summary>Until <see cref="Pop"/> everything is moved, made larger and turned, and shows only so much.</summary>
    void Push(double x, double y, double scale = 1, double turn = 0, double strength = 1);
    void Pop();
}

/// <summary>A board that also shows the long pictures of career mode, and cuts off what goes past an edge.</summary>
public interface IWideBoard : IBoard
{
    /// <summary>A picture of <see cref="WalkScene"/> in this box.</summary>
    void Photo(Picture picture, double x, double y, double w, double h, double strength = 1);

    /// <summary>A picture that is new every time, without holes: <paramref name="wide"/> x <paramref name="high"/> points, blue green red and one that is not looked at. The same array for the same picture.</summary>
    void Moving(byte[] points, int wide, int high, double x, double y, double w, double h);

    /// <summary>Until <see cref="Pop"/> nothing outside this box is drawn.</summary>
    void Clip(double x, double y, double w, double h);
}

/// <summary>How a piece is put down.</summary>
/// <param name="Dim">Less colour, for what cannot be used now.</param>
/// <param name="Lighter">0 = as it is, 1 = not there.</param>
/// <param name="Turn">Degrees.</param>
/// <param name="Wear">The gear a wizard's figure has on, as in <see cref="PictureKey.Wear"/>.</param>
/// <param name="Taller">0 = as it is; else its height against its width.</param>
/// <param name="Grows">How many times larger it will still get: it is painted for that size once, and not again at every step. 0 = it stays as it is.</param>
public readonly record struct Placed(bool Dim = false, double Lighter = 0, double Turn = 0, double Taller = 0, bool Flip = false, string Wear = "", double Grows = 0);

/// <summary>The colours of words: one colour or a run from top to bottom, the dark edge and, on boards and titles, the paper edge round that.</summary>
/// <param name="Rim">How wide the paper edge is, 1 = as on a title.</param>
public readonly record struct Inked(string Top, string? Middle = null, string? Bottom = null, string Edge = "#2a0f08", string? Halo = null, double Rim = 1)
{
    /// <summary>The yellow of the numbers and headings.</summary>
    public static readonly Inked Gold = new("#fff48a", "#ffd021", "#ff9d1c");
    public static readonly Inked Title = Gold with { Halo = "#fff4da" };
    public static readonly Inked Cream = new("#fffdf0");
    public static readonly Inked Red = new("#ff5a4a", null, "#d8261c");
    public static readonly Inked Grey = new("#e8e0e4");
}
