using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Render.Draw2D;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// The Gl2D twin of the WPF <c>SignArt</c>: the medals that go round a wizard (a round coin or a blade for a charm, a shield, spikes or a bubble for a ward,
/// a prism, a flame), each in the colours of its schools, with the light blue edge of a protected one. Drawn round 0 0, about 32 to each side
/// (<see cref="Reach"/> 36 with its edge).
/// <para>The WPF game bakes each sign into a 144 pixel picture. Here there is nowhere to bake one while a window is painting (the off-screen surface makes
/// its own GL context), so a sign is drawn as shapes every time: every shape is kept (cut once), and <see cref="DrawAt"/> rounds the size to half a pixel,
/// so the toolkit's cut-out shapes are reused instead of a new set being cut for every size a sign passes through while it pops in and turns.
/// A sign of several schools is cut into one slice of the shape for each (WPF clips to the shape; the toolkit clips to a rectangle only).</para>
/// </summary>
public static class SignArt
{
    public const double Reach = 36;
    private const string ProtectedEdge = "#7fe6ff", TreasureEdge = "#ffc629", BadEdge = "#8f2415";

    private static readonly Geometry Coin = RingPieces.Circle(24);
    private static readonly Geometry Shield = Cut("M-23,-22 C-14,-21 -6,-24 0,-28 C6,-24 14,-21 23,-22 C24,4 16,20 0,29 C-16,20 -24,4 -23,-22 Z");
    private static readonly Geometry Spikes = Star(9, 31, 20.5);
    private static readonly Geometry Flame = Cut("M1,-31 C6,-18 24,-12 24,7 C24,21 13,29 0,29 C-13,29 -24,21 -24,7 C-24,-3 -18,-9 -14,-17 C-12,-11 -9,-8 -5,-8 C-2,-15 -4,-24 1,-31 Z");
    private static readonly Geometry AnyStar = Star(5, 14, 6.2);
    private static readonly Geometry Prism = Cut("M0,-29 L29,22 L-29,22 Z");
    private static readonly Geometry BladeHalf = Cut("M-3.6,12 L-3.6,-20 L0,-29 L3.6,-20 L3.6,12 Z");
    private static readonly Geometry Guard = Cut("M-11,11 L11,11 L11,16 L-11,16 Z");
    private static readonly Geometry Grip = Cut("M-2.6,16 L2.6,16 L2.6,26 L-2.6,26 Z");
    private static readonly Geometry Stump = Cut("M-3.8,12 L-3.8,-4 L-0.6,-8 L1,-3 L3.8,-7 L3.8,12 Z");
    private static readonly Geometry Tip = Cut("M-3.8,10 L-1,5 L1,9 L3.8,4 L3.8,-9 L0,-18 L-3.8,-9 Z");
    private static readonly Geometry BubbleShine = Cut("M-15,-6 C-13,-12 -9,-15 -4,-16");
    private static readonly Geometry CharmRing = RingPieces.Circle(20.6);

    private static readonly Dictionary<(string Colour, double Width), Pen> Pens = new();
    private static readonly Dictionary<string, (SolidColorBrush Brush, Geometry Slice)[]> Slices = new();

    /// <summary>The sign drawn round the point 0 0 of the space now in force, 36 to each side at most.</summary>
    public static void Draw(DrawingContext dc, ArenaSign sign)
    {
        ArgumentNullException.ThrowIfNull(dc);
        ArgumentNullException.ThrowIfNull(sign);
        Medal(dc, sign);
        if (sign.Number.Length > 0) Number(dc, sign.Number);
    }

    private static void Medal(DrawingContext dc, ArenaSign sign)
    {
        var shape = sign.Frame switch
        {
            SignFrame.Shield => Shield, SignFrame.Spikes => Spikes, SignFrame.Flame => Flame, SignFrame.Prism => Prism, _ => Coin,
        };
        bool charm = sign.Frame is SignFrame.Blade or SignFrame.BrokenBlade or SignFrame.Coin;

        if (sign.IsProtected) dc.DrawGeometry(null, Round(ProtectedEdge, 11), shape);
        if (sign.IsTreasure) dc.DrawGeometry(null, Round(TreasureEdge, sign.IsProtected ? 7 : 9), shape);          // gold instead of white; inside the blue of a protected one
        else if (sign.BoostedBy is { } by) dc.DrawGeometry(null, Round(ArcanaDuel.Art.Look.Pieces.BoostedEdge(by), sign.IsProtected ? 7 : 9), shape);     // the school of the enchant that made it stronger
        else if (!sign.IsProtected) dc.DrawGeometry(null, Round(DoodleRender.Halo, 7.5), shape);
        if (sign.Frame == SignFrame.Bubble)
        {
            dc.DrawGeometry(GlTheme.Brush("#8ecbe8"), Round(DoodleRender.Ink, 2.6), shape);
            dc.DrawEllipse(GlTheme.Brush("#c8ecff"), null, new Point(-3, 4), 15, 14);
            dc.DrawGeometry(null, Round("#ffffff", 4), BubbleShine);
            return;
        }

        var schools = sign.Schools.Where(Palette.IsKnownSchool).ToArray();
        string[] colours = schools.Length == 0
            ? new[] { sign.Frame switch { SignFrame.Shield => "#7d95a3", SignFrame.Spikes => "#b4502f", SignFrame.BrokenBlade => "#7a6a62", _ => "#c99a2e" } }
            : schools.Select(Palette.SchoolColour).ToArray();
        Fill(dc, sign.Frame, shape, colours);
        dc.DrawGeometry(null, Round(DoodleRender.Ink, 3), shape);
        if (charm) dc.DrawGeometry(null, Round(sign.IsGood ? "#f2cf63" : BadEdge, 2.6), CharmRing);

        if (sign.Sign is { } name)
        {
            dc.PushTransform(Matrix2D.Scale(0.86f, 0.86f));
            CardArt.Sign(name, false).Draw(dc);
            dc.Pop();
        }
        else Marks(dc, sign, schools);

        if (sign.Frame == SignFrame.Blade)
        {
            dc.PushTransform(Matrix2D.RotateDegrees(42));
            dc.PushTransform(Matrix2D.Scale(1.18f, 1.18f));
            Steel(dc, BladeHalf);
            Hilt(dc);
            dc.Pop();
            dc.Pop();
        }
        else if (sign.Frame == SignFrame.BrokenBlade)
        {
            dc.PushTransform(Matrix2D.RotateDegrees(42));
            Steel(dc, Stump);
            Hilt(dc);
            dc.Pop();
            dc.PushTransform(Matrix2D.Translate(17, -3));
            dc.PushTransform(Matrix2D.RotateDegrees(128));
            Steel(dc, Tip);
            dc.Pop();
            dc.Pop();
        }
    }

    /// <summary>
    /// The sign in a square of <paramref name="r"/> to each side of <paramref name="at"/> (the WPF picture drawn into a rectangle of 2 r): its 72 units are
    /// stretched to that. The size is rounded to half a pixel (see the class text), which is never seen.
    /// </summary>
    public static void DrawAt(DrawingContext dc, ArenaSign sign, Point at, double r)
    {
        ArgumentNullException.ThrowIfNull(dc);
        double size = Math.Round(r * 2) / 2;
        if (!(size > 0)) return;
        float k = (float)(size / Reach);
        dc.PushTransform(Matrix2D.Translate((float)at.X, (float)at.Y));
        dc.PushTransform(Matrix2D.Scale(k, k));
        Draw(dc, sign);
        dc.Pop();
        dc.Pop();
    }

    /// <summary>The number of a treasure sign on a dark board at its foot: as large as the medal lets it be, for it is small on the screen.</summary>
    private static void Number(DrawingContext dc, string number)
    {
        const double cap = 16, high = 22, middle = 23;
        var text = Lettering.Of(number, cap, 1.15);
        double wide = Math.Min(2 * Reach - 2, text.Width + 12);
        dc.DrawRoundedRectangle(GlTheme.Brush("#2a1b10"), Round(TreasureEdge, 2), new Rect(-wide / 2, middle - high / 2, wide, high), 9, 9);
        text.Draw(dc, -Math.Min(text.Width, wide - 8) / 2, middle - cap / 2, GlTheme.Brush("#fff3cf"), mostWide: wide - 8);
    }

    private static void Steel(DrawingContext dc, Geometry shape)
    {
        dc.DrawGeometry(null, Round(DoodleRender.Halo, 5.5), shape);
        dc.DrawGeometry(GlTheme.Brush("#e6edf2"), Round(DoodleRender.Ink, 2.2), shape);
    }

    private static void Hilt(DrawingContext dc)
    {
        foreach (var part in new[] { Grip, Guard })
            dc.DrawGeometry(GlTheme.Brush(part == Grip ? "#9a6633" : "#ffd24a"), Round(DoodleRender.Ink, 2), part);
    }

    private static void Marks(DrawingContext dc, ArenaSign sign, IReadOnlyList<string> schools)
    {
        bool blade = sign.Frame is SignFrame.Blade or SignFrame.BrokenBlade;
        if (schools.Count == 0 && !blade)        // any school
        {
            dc.DrawGeometry(GlTheme.Blend("#ffffff", "#7d95a3", 0.9), null, AnyStar);
            return;
        }
        if (schools.Count == 1)
        {
            double r = blade ? 12.5 : sign.Frame == SignFrame.Spikes ? 13.5 : 15;
            double y = sign.Frame switch { SignFrame.Shield => -1, SignFrame.Flame => 6, _ => 0 };
            SchoolMarkGlyph.Draw(dc, schools[0], GlTheme.Blend("#ffffff", Palette.SchoolColour(schools[0]), blade ? 0.55 : 0.94), new Rect(-r, y - r, 2 * r, 2 * r));
            return;
        }
        if (sign.Frame == SignFrame.Prism && schools.Count == 2)
        {
            SchoolMarkGlyph.Draw(dc, schools[0], GlTheme.Brush("#ffffff"), new Rect(-17, 2, 15, 15));
            SchoolMarkGlyph.Draw(dc, schools[1], GlTheme.Brush("#ffffff"), new Rect(2, 2, 15, 15));
            return;
        }
        for (int i = 0; i < schools.Count; i++)
        {
            double a = -Math.PI / 2 + (i + 0.5) * 2 * Math.PI / schools.Count, r = schools.Count > 3 ? 5 : 7;
            SchoolMarkGlyph.Draw(dc, schools[i], GlTheme.Brush("#ffffff"), new Rect(12.5 * Math.Cos(a) - r, 12.5 * Math.Sin(a) - r, 2 * r, 2 * r));
        }
    }

    /// <summary>One colour, or a slice of each: the shape cut into as many slices of a circle as there are colours, the first from straight up, going clockwise.</summary>
    private static void Fill(DrawingContext dc, SignFrame frame, Geometry shape, string[] colours)
    {
        if (colours.Length == 1) { dc.DrawGeometry(GlTheme.Brush(colours[0]), null, shape); return; }
        string key = $"{frame}|{string.Join('/', colours)}";
        (SolidColorBrush Brush, Geometry Slice)[] slices;
        lock (Slices)
        {
            if (!Slices.TryGetValue(key, out slices!)) Slices[key] = slices = SliceUp(shape, colours);
        }
        foreach (var (brush, slice) in slices) dc.DrawGeometry(brush, null, slice);
    }

    private static (SolidColorBrush, Geometry)[] SliceUp(Geometry shape, string[] colours)
    {
        var pieces = RingPieces.Corners(shape);
        var list = new List<(SolidColorBrush, Geometry)>();
        for (int i = 0; i < colours.Length; i++)
        {
            double from = -Math.PI / 2 + i * 2 * Math.PI / colours.Length, to = from + 2 * Math.PI / colours.Length;
            var wedge = new List<PointD> { new(0, 0) };
            for (int k = 0; k <= 8; k++)
            {
                double a = from + (to - from) * k / 8;
                wedge.Add(new PointD(60 * Math.Cos(a), 60 * Math.Sin(a)));
            }
            var path = new PathGeometry();
            foreach (var piece in pieces)
            {
                var part = RingPieces.ClipConvex(piece, wedge);
                if (part.Count < 3) continue;
                for (int p = 0; p < part.Count; p++)
                {
                    if (p == 0) path.MoveTo(part[p].X, part[p].Y); else path.LineTo(part[p].X, part[p].Y);
                }
                path.Close();
            }
            list.Add((GlTheme.Brush(colours[i]), new Geometry(path)));
        }
        return list.ToArray();
    }

    /// <summary>A star of <paramref name="points"/> points round 0 0, the first straight up.</summary>
    public static Geometry Star(int points, double outer, double inner) =>
        CardStuff.Shape(true, Enumerable.Range(0, points * 2).Select(i =>
        {
            double a = i * Math.PI / points - Math.PI / 2, r = i % 2 == 0 ? outer : inner;
            return (r * Math.Cos(a), r * Math.Sin(a));
        }).ToArray());

    private static Geometry Cut(string path) => GlTheme.ParseGeometry(path);

    /// <summary>A pen with round ends and corners, kept (a pen is the key of the cut-out line, so it must come out the same each time).</summary>
    private static Pen Round(string colour, double width)
    {
        lock (Pens)
        {
            if (!Pens.TryGetValue((colour, width), out var pen)) Pens[(colour, width)] = pen = CardShapes.RoundPen(colour, width);
            return pen;
        }
    }
}
