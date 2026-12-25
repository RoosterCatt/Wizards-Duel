using ArcanaDuel.Art;
using System.Windows;
using System.Windows.Media;
using ArcanaDuel.App.Logic;

namespace ArcanaDuel.App.Ui;

/// <summary>A pip as Wizard101 shows it, everywhere in a duel: a white pearl, a yellow one that is a power pip, one in the colour and with the sign of its
/// school, a dark one that is a shadow pip. A power pip is a little larger, so that it is not told by its colour alone.</summary>
internal static class PipOrb
{
    private static readonly Brush White = Pearl("#ffffff", "#f6f1dc", "#b9ae8c"), Yellow = Pearl("#fffbc4", "#ffe414", "#c79a00"),
        WhiteGlow = Glow("#ffffff", 0.55), YellowGlow = Glow("#fff27a", 0.8);
    private static readonly Dictionary<string, Brush> Schools = new();

    /// <param name="owner">What draws it: it is drawn again when the pip of the new look is painted.</param>
    public static void Draw(DrawingContext dc, UIElement owner, Point at, double r, PipMark pip)
    {
        if (NewLook.On)
        {
            DuelLook.Pip(new LookBoard(dc, owner), at.X, at.Y, r, pip);
            return;
        }
        var edge = new Pen(Theme.Brush("#3a2c14"), r * 0.13);
        edge.Freeze();
        if (pip.School is { } school)
        {
            if (!Schools.TryGetValue(school, out var brush))
                Schools[school] = brush = school == "shadow" ? Pearl("#a08cc8", "#3a2a52", "#0d0716") : Pearl("#ffffff", Palette.SchoolColour(school), Palette.SchoolColour(school));
            dc.DrawEllipse(WhiteGlow, null, at, r * 1.45, r * 1.45);
            dc.DrawEllipse(brush, edge, at, r * 1.08, r * 1.08);
            SchoolMarkGlyph.Draw(dc, school, Theme.Brush("#ffffff"), new Rect(at.X - r * 0.74, at.Y - r * 0.74, r * 1.48, r * 1.48));
            return;
        }
        double big = pip.IsPower ? r * 1.08 : r * 0.92;
        dc.DrawEllipse(pip.IsPower ? YellowGlow : WhiteGlow, null, at, r * 1.5, r * 1.5);
        dc.DrawEllipse(pip.IsPower ? Yellow : White, edge, at, big, big);
    }

    private static Brush Pearl(string light, string body, string dark)
    {
        Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);
        var b = new RadialGradientBrush { GradientOrigin = new Point(0.36, 0.3), Center = new Point(0.46, 0.44), RadiusX = 0.62, RadiusY = 0.62 };
        b.GradientStops.Add(new GradientStop(C(light), 0));
        b.GradientStops.Add(new GradientStop(C(body), 0.45));
        b.GradientStops.Add(new GradientStop(C(body), 0.78));
        b.GradientStops.Add(new GradientStop(C(dark), 1));
        b.Freeze();
        return b;
    }

    private static Brush Glow(string hex, double most)
    {
        var c = (Color)ColorConverter.ConvertFromString(hex);
        var b = new RadialGradientBrush();
        b.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(255 * most), c.R, c.G, c.B), 0.6));
        b.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1));
        b.Freeze();
        return b;
    }
}
