using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;

namespace ArcanaDuel.App.Logic.Pages;

/// <summary>The slider for the sound and the music (user, 2026-12-25): "Sound: 80%" over a line with a knob. Both versions of the game draw and measure it here.</summary>
internal static class VolumeSlide
{
    /// <summary>One notch of the mouse wheel, or one press of an arrow key.</summary>
    public const double Step = .05;

    public static string Words(double volume, bool music) => $"{(music ? "Music" : "Sound")}: {Percent(volume)}%";

    public static int Percent(double volume) => (int)Math.Round(Math.Clamp(volume, 0, 1) * 100);

    /// <summary>What a mouse at <paramref name="x"/> means on a slider <paramref name="w"/> x <paramref name="h"/>, in whole percents.</summary>
    public static double At(double x, double w, double h)
    {
        double end = End(h), room = w - 2 * end;
        return room <= 0 ? 0 : Math.Round(Math.Clamp((x - end) / room, 0, 1), 2);
    }

    /// <summary>One notch up or down, on whole steps.</summary>
    public static double Turn(double volume, int notches) => Math.Clamp(Math.Round(volume / Step + notches) * Step, 0, 1);

    /// <summary>Where the knob stands.</summary>
    public static double Knob(double volume, double w, double h) => End(h) + Math.Clamp(volume, 0, 1) * (w - 2 * End(h));

    private static double End(double h) => 8 + h * .17;

    /// <summary>What stands on the board of the button. <paramref name="letters"/> = how high the words are.</summary>
    public static void Draw(IBoard on, double w, double h, double letters, double volume, bool music, bool over)
    {
        string words = Words(volume, music);
        double size = Math.Min(letters, letters * (w - 18) / Math.Max(1, on.Wide(words, letters)));
        on.Words(words, w / 2, h * .36 - size / 2, size, NewLook.On ? PageLook.OnButton(false, over) : new Inked(over ? "#ffffff" : "#fbeed2"));
        double y = h * .71, thick = h * .135, left = End(h), right = w - End(h), knob = Knob(volume, w, h), round = h * .14;
        on.Shape(Line(left, right, y, thick), "#2a0a0a");
        on.Shape(Line(left, right, y, thick * .55), "#6b2a30");
        if (volume > 0) on.Shape(Line(left, knob, y, thick * .55), "#ffd021");
        on.Shape(Dot(knob, y, round), "#2a0a0a");
        on.Shape(Dot(knob, y, round * .76), over ? "#ffffff" : "#fff4da");
    }

    private static string Line(double a, double b, double y, double thick)
    {
        double r = thick / 2;
        return FormattableString.Invariant($"M{a:0.##},{y - r:0.##} L{b:0.##},{y - r:0.##} A{r:0.##},{r:0.##} 0 0 1 {b:0.##},{y + r:0.##} L{a:0.##},{y + r:0.##} A{r:0.##},{r:0.##} 0 0 1 {a:0.##},{y - r:0.##} Z");
    }

    private static string Dot(double x, double y, double r) =>
        FormattableString.Invariant($"M{x - r:0.##},{y:0.##} A{r:0.##},{r:0.##} 0 1 1 {x + r:0.##},{y:0.##} A{r:0.##},{r:0.##} 0 1 1 {x - r:0.##},{y:0.##} Z");
}
