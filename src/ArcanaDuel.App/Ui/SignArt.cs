using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ArcanaDuel.App.Logic;

namespace ArcanaDuel.App.Ui;

/// <summary>The medals that go round a wizard, drawn once and kept as small pictures, because they move all the time. Drawn round 0 0, about 32 to each side.</summary>
internal static class SignArt
{
    public const double Reach = 36;
    private const string ProtectedEdge = "#7fe6ff", TreasureEdge = "#ffc629", BadEdge = "#8f2415";
    private static readonly Dictionary<string, ImageSource> Cache = new();

    /// <summary>The picture of a sign; it is a square that goes <see cref="Reach"/> to each side of the middle.</summary>
    public static ImageSource Picture(ArenaSign sign)
    {
        if (Cache.TryGetValue(sign.Look, out var done)) return done;
        const int pixels = 144;
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(pixels / (2 * Reach), pixels / (2 * Reach)));
            dc.PushTransform(new TranslateTransform(Reach, Reach));
            Draw(dc, sign);
        }
        var bitmap = new RenderTargetBitmap(pixels, pixels, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return Cache[sign.Look] = bitmap;
    }

    private static readonly Geometry Coin = Frozen(new EllipseGeometry(new Point(), 24, 24));
    private static readonly Geometry Shield = Frozen(Geometry.Parse("M-23,-22 C-14,-21 -6,-24 0,-28 C6,-24 14,-21 23,-22 C24,4 16,20 0,29 C-16,20 -24,4 -23,-22 Z"));
    private static readonly Geometry Spikes = Star(9, 31, 20.5);
    private static readonly Geometry Flame = Frozen(Geometry.Parse("M1,-31 C6,-18 24,-12 24,7 C24,21 13,29 0,29 C-13,29 -24,21 -24,7 C-24,-3 -18,-9 -14,-17 C-12,-11 -9,-8 -5,-8 C-2,-15 -4,-24 1,-31 Z"));
    private static readonly Geometry AnyStar = Star(5, 14, 6.2);
    private static readonly Geometry Prism = Frozen(Geometry.Parse("M0,-29 L29,22 L-29,22 Z"));
    private static readonly Geometry BladeHalf = Frozen(Geometry.Parse("M-3.6,12 L-3.6,-20 L0,-29 L3.6,-20 L3.6,12 Z"));
    private static readonly Geometry Guard = Frozen(Geometry.Parse("M-11,11 L11,11 L11,16 L-11,16 Z"));
    private static readonly Geometry Grip = Frozen(Geometry.Parse("M-2.6,16 L2.6,16 L2.6,26 L-2.6,26 Z"));
    private static readonly Geometry Stump = Frozen(Geometry.Parse("M-3.8,12 L-3.8,-4 L-0.6,-8 L1,-3 L3.8,-7 L3.8,12 Z"));
    private static readonly Geometry Tip = Frozen(Geometry.Parse("M-3.8,10 L-1,5 L1,9 L3.8,4 L3.8,-9 L0,-18 L-3.8,-9 Z"));

    private static void Draw(DrawingContext dc, ArenaSign sign)
    {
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
        string ink = DoodlePart.Ink;

        if (sign.IsProtected) dc.DrawGeometry(null, DoodlePart.RoundPen(ProtectedEdge, 11), shape);
        if (sign.IsTreasure) dc.DrawGeometry(null, DoodlePart.RoundPen(TreasureEdge, sign.IsProtected ? 7 : 9), shape);          // gold instead of white; inside the blue of a protected one
        else if (sign.BoostedBy is { } by) dc.DrawGeometry(null, DoodlePart.RoundPen(ArcanaDuel.Art.Look.Pieces.BoostedEdge(by), sign.IsProtected ? 7 : 9), shape);     // the school of the enchant that made it stronger
        else if (!sign.IsProtected) dc.DrawGeometry(null, DoodlePart.RoundPen(DoodlePart.Halo, 7.5), shape);
        if (sign.Frame == SignFrame.Bubble)
        {
            dc.DrawGeometry(Theme.Brush("#8ecbe8"), DoodlePart.RoundPen(ink, 2.6), shape);
            dc.DrawEllipse(Theme.Brush("#c8ecff"), null, new Point(-3, 4), 15, 14);
            dc.DrawGeometry(null, DoodlePart.RoundPen("#ffffff", 4), Frozen(Geometry.Parse("M-15,-6 C-13,-12 -9,-15 -4,-16")));
            return;
        }

        var schools = sign.Schools.Where(Palette.IsKnownSchool).ToArray();
        Fill(dc, shape, schools.Length == 0 ? new[] { sign.Frame switch { SignFrame.Shield => "#7d95a3", SignFrame.Spikes => "#b4502f", SignFrame.BrokenBlade => "#7a6a62", _ => "#c99a2e" } } : schools.Select(Palette.SchoolColour).ToArray());
        dc.DrawGeometry(null, DoodlePart.RoundPen(ink, 3), shape);
        if (charm) dc.DrawEllipse(null, DoodlePart.RoundPen(sign.IsGood ? "#f2cf63" : BadEdge, 2.6), new Point(), 20.6, 20.6);

        if (sign.Sign is { } name)
        {
            dc.PushTransform(new ScaleTransform(0.86, 0.86));
            dc.DrawDrawing(Doodles.Sign(name, false));
            dc.Pop();
        }
        else Marks(dc, sign, schools);

        if (sign.Frame == SignFrame.Blade)
        {
            dc.PushTransform(new RotateTransform(42));
            dc.PushTransform(new ScaleTransform(1.18, 1.18, 0, 0));
            Steel(dc, BladeHalf);
            Hilt(dc);
            dc.Pop();
            dc.Pop();
        }
        else if (sign.Frame == SignFrame.BrokenBlade)
        {
            dc.PushTransform(new RotateTransform(42));
            Steel(dc, Stump);
            Hilt(dc);
            dc.Pop();
            dc.PushTransform(new TranslateTransform(17, -3));
            dc.PushTransform(new RotateTransform(128));
            Steel(dc, Tip);
            dc.Pop();
            dc.Pop();
        }
    }

    /// <summary>The number of a treasure sign on a dark board at its foot: as large as the medal lets it be, for it is small on the screen.</summary>
    private static void Number(DrawingContext dc, string number)
    {
        const double cap = 16, high = 22, middle = 23;
        var text = new Lettering(number, cap, 1.15);
        double wide = Math.Min(2 * Reach - 2, text.Width + 12);
        dc.DrawRoundedRectangle(Theme.Brush("#2a1b10"), DoodlePart.RoundPen(TreasureEdge, 2), new Rect(-wide / 2, middle - high / 2, wide, high), 9, 9);
        text.Draw(dc, -Math.Min(text.Width, wide - 8) / 2, middle - cap / 2, Theme.Brush("#fff3cf"), mostWide: wide - 8);
    }

    private static void Steel(DrawingContext dc, Geometry shape)
    {
        dc.DrawGeometry(null, DoodlePart.RoundPen(DoodlePart.Halo, 5.5), shape);
        dc.DrawGeometry(Theme.Brush("#e6edf2"), DoodlePart.RoundPen(DoodlePart.Ink, 2.2), shape);
    }

    private static void Hilt(DrawingContext dc)
    {
        foreach (var part in new[] { Grip, Guard })
            dc.DrawGeometry(Theme.Brush(part == Grip ? "#9a6633" : "#ffd24a"), DoodlePart.RoundPen(DoodlePart.Ink, 2), part);
    }

    private static void Marks(DrawingContext dc, ArenaSign sign, IReadOnlyList<string> schools)
    {
        bool blade = sign.Frame is SignFrame.Blade or SignFrame.BrokenBlade;
        if (schools.Count == 0 && !blade)        // any school
        {
            dc.DrawGeometry(Theme.Blend("#ffffff", "#7d95a3", 0.9), null, AnyStar);
            return;
        }
        if (schools.Count == 1)
        {
            double r = blade ? 12.5 : sign.Frame == SignFrame.Spikes ? 13.5 : 15;
            double y = sign.Frame switch { SignFrame.Shield => -1, SignFrame.Flame => 6, _ => 0 };
            SchoolMarkGlyph.Draw(dc, schools[0], Theme.Blend("#ffffff", Palette.SchoolColour(schools[0]), blade ? 0.55 : 0.94), new Rect(-r, y - r, 2 * r, 2 * r));
            return;
        }
        if (sign.Frame == SignFrame.Prism && schools.Count == 2)
        {
            SchoolMarkGlyph.Draw(dc, schools[0], Theme.Brush("#ffffff"), new Rect(-17, 2, 15, 15));
            SchoolMarkGlyph.Draw(dc, schools[1], Theme.Brush("#ffffff"), new Rect(2, 2, 15, 15));
            return;
        }
        for (int i = 0; i < schools.Count; i++)
        {
            double a = -Math.PI / 2 + (i + 0.5) * 2 * Math.PI / schools.Count, r = schools.Count > 3 ? 5 : 7;
            SchoolMarkGlyph.Draw(dc, schools[i], Theme.Brush("#ffffff"), new Rect(12.5 * Math.Cos(a) - r, 12.5 * Math.Sin(a) - r, 2 * r, 2 * r));
        }
    }

    /// <summary>One colour, or a slice of each.</summary>
    private static void Fill(DrawingContext dc, Geometry shape, IReadOnlyList<string> colours)
    {
        if (colours.Count == 1) { dc.DrawGeometry(Theme.Brush(colours[0]), null, shape); return; }
        dc.PushClip(shape);
        for (int i = 0; i < colours.Count; i++)
        {
            double from = -Math.PI / 2 + i * 2 * Math.PI / colours.Count, to = from + 2 * Math.PI / colours.Count;
            var points = Enumerable.Range(0, 9).Select(k => from + (to - from) * k / 8).Select(a => (60 * Math.Cos(a), 60 * Math.Sin(a))).Prepend((0.0, 0.0)).ToArray();
            dc.DrawGeometry(Theme.Brush(colours[i]), null, CardStuff.Shape(true, points));
        }
        dc.Pop();
    }

    internal static Geometry Star(int points, double outer, double inner) =>
        CardStuff.Shape(true, Enumerable.Range(0, points * 2).Select(i =>
        {
            double a = i * Math.PI / points - Math.PI / 2, r = i % 2 == 0 ? outer : inner;
            return (r * Math.Cos(a), r * Math.Sin(a));
        }).ToArray());

    private static Geometry Frozen(Geometry g) { g.Freeze(); return g; }
}
