using ArcanaDuel.Art;
using System;
using System.Collections.Generic;
using ArcanaDuel.App.Logic;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>A pip as Wizard101 shows it, everywhere in a duel: a white pearl, a yellow one that is a power pip, one in the colour and with the sign of its
/// school, a dark one that is a shadow pip. A power pip is a little larger, so that it is not told by its colour alone.
/// The pearls are radial gradients: the toolkit's has no separate gradient origin (WPF's pearl has its light spot off to the top left), so the
/// whole gradient is centred a little up and to the left instead, which gives the same bright spot and dark rim.</summary>
public static class PipOrb
{
    private static readonly Brush White = Pearl("#ffffff", "#f6f1dc", "#b9ae8c"), Yellow = Pearl("#fffbc4", "#ffe414", "#c79a00"),
        WhiteGlow = Glow("#ffffff", 0.55), YellowGlow = Glow("#fff27a", 0.8);
    private static readonly Dictionary<string, Brush> Schools = new();

    public static void Draw(DrawingContext dc, Point at, double r, PipMark pip)
    {
        ArgumentNullException.ThrowIfNull(dc);
        if (NewLook.On)
        {
            DuelLook.Pip(new LookBoard(dc), at.X, at.Y, r, pip);
            return;
        }
        var edge = CardShapes.RoundPen("#3a2c14", r * 0.13);
        if (pip.School is { } school)
        {
            Brush brush;
            lock (Schools)
            {
                if (!Schools.TryGetValue(school, out brush!))
                    Schools[school] = brush = school == "shadow" ? Pearl("#a08cc8", "#3a2a52", "#0d0716") : Pearl("#ffffff", Palette.SchoolColour(school), Palette.SchoolColour(school));
            }
            dc.DrawEllipse(WhiteGlow, null, at, r * 1.45, r * 1.45);
            dc.DrawEllipse(brush, null, at, r * 1.08, r * 1.08);
            CardShapes.Ring(dc, edge, at, r * 1.08);
            SchoolMarkGlyph.Draw(dc, school, GlTheme.Brush("#ffffff"), new Rect(at.X - r * 0.74, at.Y - r * 0.74, r * 1.48, r * 1.48));
            return;
        }
        double big = pip.IsPower ? r * 1.08 : r * 0.92;
        dc.DrawEllipse(pip.IsPower ? YellowGlow : WhiteGlow, null, at, r * 1.5, r * 1.5);
        dc.DrawEllipse(pip.IsPower ? Yellow : White, null, at, big, big);
        CardShapes.Ring(dc, edge, at, big);
    }

    private static Brush Pearl(string light, string body, string dark)
    {
        var b = new RadialGradientBrush { Center = new Point(0.40, 0.37), RadiusX = 0.71, RadiusY = 0.71 };
        b.GradientStops.Add(new GradientStop(Color.Parse(light), 0));
        b.GradientStops.Add(new GradientStop(Color.Parse(body), 0.45));
        b.GradientStops.Add(new GradientStop(Color.Parse(body), 0.78));
        b.GradientStops.Add(new GradientStop(Color.Parse(dark), 1));
        return b;
    }

    private static Brush Glow(string hex, double most)
    {
        var c = Color.Parse(hex);
        var b = new RadialGradientBrush();
        b.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(255 * most), c.R, c.G, c.B), 0.6));
        b.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1));
        return b;
    }
}
