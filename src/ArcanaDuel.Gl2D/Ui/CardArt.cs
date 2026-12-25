using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Render.Draw2D;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>A little picture that draws itself in its own space (a card's doodle in its 120 x 90 frame, a sign round 0 0).</summary>
public sealed class CardDrawing
{
    private readonly Action<DrawingContext> draw;

    public CardDrawing(Action<DrawingContext> draw) => this.draw = draw ?? throw new ArgumentNullException(nameof(draw));

    /// <summary>Draw it in the space now in force.</summary>
    public void Draw(DrawingContext dc) => draw(dc);
}

/// <summary>
/// The card pictures, one for every spell, read from <c>Art/doodles.txt</c> (the file explains its own little language), and the little signs in
/// the words of a card. The GL twin of the WPF <c>Doodles</c>: the same reading of the file, the same fading for a card that cannot be paid for, the
/// same fitting of a picture that pokes out of its frame. (<see cref="DoodleRender"/> reads the same file for the demo, but draws neither of those.)
/// </summary>
public static class CardArt
{
    public const double FrameWidth = 120, FrameHeight = 90;

    /// <summary>How far a sign in the text of a card goes to each side of its middle, its edge with it.</summary>
    public const double SignReach = 21;

    private const double Faded = 0.75, FadedSign = 0.4;

    private static readonly Dictionary<string, string> Named = new(StringComparer.Ordinal)
    {
        ["k"] = DoodleRender.Ink, ["w"] = "#ffffff", ["y"] = "#ffd24a", ["o"] = "#ff9a2e", ["r"] = "#d9463a", ["p"] = "#f2a0a0",
        ["t"] = "#f2cb9b", ["b"] = "#9a6633", ["g"] = "#8fd06a", ["G"] = "#3d7a38", ["s"] = "#c9c4b8", ["S"] = "#8b8678",
        ["i"] = "#c8ecff", ["I"] = "#5c9cc4", ["n"] = "#efe8d4", ["u"] = "#b4bfca", ["U"] = "#66727f",
    };

    private static readonly Lazy<IReadOnlyDictionary<string, string[]>> Entries = new(Load);
    private static readonly Dictionary<(string Id, string Colour, bool Dim), CardDrawing> Cache = new();
    private static readonly Dictionary<(string, bool), CardDrawing> Signs = new();

    /// <summary>True when the file has a picture of this id.</summary>
    public static bool Has(string id) => Entries.Value.ContainsKey(id);

    /// <summary>The picture of a spell, in the 120 x 90 frame. <paramref name="dim"/> = less colour, for a card that cannot be paid for. A spell
    /// without its own picture gets a plain star in its school's colour.</summary>
    /// <param name="wild">The wild picture of the new look, for a damage card with more damage on it.</param>
    /// <remarks>A drawing only the new look has (career mode) is painted in the old look too.</remarks>
    public static CardDrawing For(string spellId, string schoolColour, bool dim = false, bool wild = false)
    {
        if (!PaintedArt.Has(spellId) && (Has(spellId) || !ArcanaDuel.Art.ArtBook.Game.Has(spellId))) return Old(spellId, schoolColour, dim);
        return new CardDrawing(dc =>
        {
            if (!PaintedArt.Draw(dc, spellId, schoolColour, dim, wild, fit: true) && PaintedArt.CannotPaint(spellId)) Old(spellId, schoolColour, dim).Draw(dc);
        });
    }

    /// <summary>Has the picture of a spell painted that is needed soon, at the size the last card was drawn.</summary>
    public static void Ask(string spellId, string schoolColour)
    {
        if (PaintedArt.Has(spellId) && PaintedArt.CardScale > 0) PaintedArt.Ask(new ArcanaDuel.Art.PictureKey(spellId, false, ArcanaDuel.Art.ArtColours.Fresh(schoolColour), PaintedArt.CardScale));
    }

    /// <summary>Has the cards of a duel painted beside it, so none of them stops it when it comes.</summary>
    public static void Ask(IEnumerable<ArcanaDuel.Core.Spell> spells)
    {
        foreach (var spell in spells) Ask(spell.PictureKey, Palette.SchoolColour(spell.SchoolId));
    }

    private static CardDrawing Old(string spellId, string schoolColour, bool dim)
    {
        var key = (spellId, schoolColour, dim);
        lock (Cache)
        {
            if (Cache.TryGetValue(key, out var done)) return done;
            bool own = Has(spellId);
            var parts = new List<DoodlePart>();
            Read(own ? spellId : "star", schoolColour, own ? Matrix2D.Identity : Matrix2D.Scale(3, 3) * Matrix2D.Translate(60, 45), dim ? Faded : 0, parts, 0);
            return Cache[key] = Framed(parts, dim ? "#e9e7e0" : DoodleRender.Halo);
        }
    }

    /// <summary>The parts drawn in the 120 x 90 frame, with one cream edge round them all; a picture that pokes out of the frame is made smaller, so nothing slides under the flags or off the card.</summary>
    private static CardDrawing Framed(List<DoodlePart> parts, string halo)
    {
        var (bx, by, bw, bh) = Bounds(parts);
        double fit = Math.Min(1, Math.Min(FrameWidth / bw, FrameHeight / bh));
        var place = fit < 1
            ? new Matrix2D((float)fit, 0, 0, (float)fit, (float)((FrameWidth - fit * bw) / 2 - fit * bx), (float)((FrameHeight - fit * bh) / 2 - fit * by))
            : Matrix2D.Identity;
        return new CardDrawing(dc =>
        {
            dc.PushTransform(place);
            DrawParts(dc, parts, halo);
            dc.Pop();
        });
    }

    private static readonly Dictionary<ArcanaDuel.Play.GearLookParts, CardDrawing> GearCache = new();

    /// <summary>[P4.2] The picture of a gear piece, in the 120 x 90 frame: its silhouette in its base tone, its trim, its school's emblem (always in the SCHOOL colour) and its gem, placed by
    /// <see cref="GearPictures"/>. The twin of the WPF <c>Doodles.GearFor</c>: the same placements (one shared file), the same draw order, the same fitting.</summary>
    public static CardDrawing GearFor(ArcanaDuel.Play.GearLookParts look)
    {
        if (!NewLook.On) return OldGear(look);
        string name = GearPictures.PaintedName(look);
        return new CardDrawing(dc =>
        {
            if (!PaintedArt.Draw(dc, name, look.BaseColour, fit: true) && PaintedArt.CannotPaint(name)) OldGear(look).Draw(dc);
        });
    }

    private static CardDrawing OldGear(ArcanaDuel.Play.GearLookParts look)
    {
        lock (GearCache)
        {
            if (GearCache.TryGetValue(look, out var done)) return done;
            var at = GearPictures.LayoutOf(look);
            var parts = new List<DoodlePart>();
            Read(look.Base, look.BaseColour, Matrix2D.Identity, 0, parts, 0);
            if (look.Trim is { } trim) Read(trim, look.TrimColour, Put(at.Trim), 0, parts, 0);
            Read(look.Emblem, Palette.SchoolColour(look.School), Put(at.Emblem), 0, parts, 0);
            if (look.Gem is { } gem) Read(gem, look.GemColour, Put(at.Gem), 0, parts, 0);
            return GearCache[look] = Framed(parts, DoodleRender.Halo);
        }
    }

    private static Matrix2D Put(GearPictures.Place at) =>
        Matrix2D.Multiply(Matrix2D.Multiply(Matrix2D.Scale((float)at.Scale, (float)at.Scale), Matrix2D.RotateDegrees((float)at.Turn)), Matrix2D.Translate((float)at.X, (float)at.Y));

    /// <summary>A sign for the text of a card, round the point 0 0: a name of <c>CardSigns.Legend</c>, or a school.</summary>
    public static CardDrawing Sign(string name, bool dim)
    {
        lock (Signs)
        {
            if (Signs.TryGetValue((name, dim), out var done)) return done;
            CardDrawing made;
            if (NewLook.On)
            {
                var (entry, tone, scale) = CardLook.SignOf(name);
                return Signs[(name, dim)] = new CardDrawing(dc => new LookBoard(dc).Piece(entry, tone, 0, 0, scale, new Placed(dim)));
            }
            string halo = dim ? "#e9e7e0" : DoodleRender.Halo;
            if (Has("sign." + name))
            {
                var parts = new List<DoodlePart>();
                Read("sign." + name, Palette.Neutral, Matrix2D.Identity, dim ? FadedSign : 0, parts, 0);
                made = new CardDrawing(dc => DrawParts(dc, parts, halo));
            }
            else if (Palette.IsKnownSchool(name))
            {
                string colour = Tone(Palette.SchoolColour(name), dim ? FadedSign : 0);
                var fill = GlTheme.Brush(colour);
                var mark = GlTheme.Blend("#ffffff", colour, 0.94);
                var pen = CardShapes.RoundPen(Tone(DoodleRender.Ink, dim ? FadedSign : 0), 2);
                made = new CardDrawing(dc =>
                {
                    dc.DrawEllipse(GlTheme.Brush(halo), null, new Point(0, 0), 20, 20);
                    dc.DrawEllipse(fill, null, new Point(0, 0), 17.5, 17.5);
                    CardShapes.Ring(dc, pen, new Point(0, 0), 17.5);
                    SchoolMarkGlyph.Draw(dc, name, mark, new Rect(-12.5, -12.5, 25, 25));
                });
            }
            else throw new FormatException($"There is no sign '{name}'.");
            return Signs[(name, dim)] = made;
        }
    }

    /// <summary>Draws the parts: first the cream edge under everything, then the parts in order. The doodle's 0,0 is the space now in force.</summary>
    public static void DrawParts(DrawingContext dc, IReadOnlyList<DoodlePart> parts, string halo = DoodleRender.Halo)
    {
        var haloBrush = GlTheme.Brush(halo);
        foreach (var p in parts)
        {
            if (p.Detail) continue;
            dc.PushTransform(p.Place);
            // The edge is HaloWidth of frame pixels each side of the pen line; the pen here is in shape units, so divide by the part's size.
            dc.DrawGeometry(p.Fill is null ? null : haloBrush, CardShapes.RoundPen(haloBrush, p.Width + 2 * DoodleRender.HaloWidth / p.Scale), p.Shape);
            dc.Pop();
        }
        foreach (var p in parts)
        {
            dc.PushTransform(p.Place);
            var pen = p.Line is not null && p.Width > 0 ? CardShapes.RoundPen(p.Line, p.Width) : null;
            dc.DrawGeometry(p.Fill is null ? null : GlTheme.Brush(p.Fill), pen, p.Shape);
            dc.Pop();
        }
    }

    /// <summary>The box round the frame and every part with its pen and edge (x, y, width, height), as the WPF drawing group's bounds are.</summary>
    private static (double X, double Y, double W, double H) Bounds(List<DoodlePart> parts)
    {
        double x0 = 0, y0 = 0, x1 = FrameWidth, y1 = FrameHeight;
        foreach (var p in parts)
        {
            if (p.Shape.Path.IsEmpty) continue;
            var b = p.Shape.Path.Bounds(p.Place);
            double pen = p.Detail ? (p.Line is not null ? p.Width * p.Scale / 2 : 0) : (p.Width * p.Scale + 2 * DoodleRender.HaloWidth) / 2;
            x0 = Math.Min(x0, b.X - pen); y0 = Math.Min(y0, b.Y - pen);
            x1 = Math.Max(x1, b.Right + pen); y1 = Math.Max(y1, b.Bottom + pen);
        }
        return (x0, y0, x1 - x0, y1 - y0);
    }

    private static IReadOnlyDictionary<string, string[]> Load()
    {
        using var stream = typeof(CardArt).Assembly.GetManifestResourceStream("doodles.txt")
            ?? throw new InvalidOperationException("The card pictures (doodles.txt) are missing from the program.");
        using var reader = new StreamReader(stream);
        var entries = new Dictionary<string, string[]>(StringComparer.Ordinal);
        string? name = null;
        var lines = new List<string>();
        while (reader.ReadLine() is { } raw)
        {
            string line = raw.Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            if (line.StartsWith("== ", StringComparison.Ordinal))
            {
                if (name is not null) entries.Add(name, lines.ToArray());
                name = line[3..].Trim();
                lines.Clear();
            }
            else lines.Add(line);
        }
        if (name is not null) entries.Add(name, lines.ToArray());
        return entries;
    }

    private static void Read(string name, string school, Matrix2D outer, double grey, List<DoodlePart> parts, int depth)
    {
        if (depth > 6) throw new FormatException($"Doodle '{name}' uses itself.");
        if (!Entries.Value.TryGetValue(name, out var lines)) throw new FormatException($"There is no doodle '{name}'.");

        var m = outer;
        foreach (string line in lines)
        {
            string[] w = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            double scale = Math.Sqrt(Math.Abs(m.Determinant));
            string Colour(string token) => Tone(Resolve(token, school), grey);
            string InkTone() => Tone(DoodleRender.Ink, grey);
            string Rest(int from) => string.Join(' ', w[from..]);
            // `width` is in frame units in the file; the pen here is in shape units and the part's Place scales it, so it stays as written.
            void Add(Geometry g, string? fill, string? pen, double width, bool detail) =>
                parts.Add(new DoodlePart(g, m, scale, fill, pen, width, detail));

            try
            {
                switch (w[0])
                {
                    case "F": Add(Shape(Rest(2)), Colour(w[1]), InkTone(), 2.2, false); break;
                    case "Q": Add(Shape(Rest(2)), Colour(w[1]), InkTone(), 1.9, true); break;
                    case "f": Add(Shape(Rest(2)), Colour(w[1]), null, 0, true); break;
                    case "L": Add(Shape(Rest(3)), null, Colour(w[2]), N(w[1]), false); break;
                    case "l": Add(Shape(Rest(3)), null, Colour(w[2]), N(w[1]), true); break;
                    case "W":
                        Add(Shape(Rest(3)), null, InkTone(), N(w[1]) + 3, false);
                        Add(Shape(Rest(3)), null, Colour(w[2]), N(w[1]), true);
                        break;
                    case "o": Add(Circle(N(w[1]), N(w[2]), N(w[3])), Colour(w[4]), InkTone(), 2, false); break;
                    case ".": Add(Circle(N(w[1]), N(w[2]), N(w[3])), Colour(w[4]), null, 0, true); break;
                    case "E":
                        double x = N(w[1]), y = N(w[2]), r = N(w[3]);
                        Add(Circle(x, y, r, 1.25), InkTone(), null, 0, true);
                        Add(Circle(x + r * 0.3, y - r * 0.5, r * 0.36), Tone("#ffffff", grey), null, 0, true);
                        break;
                    case "g":
                        Add(Shape(FormattableString.Invariant($"M{N(w[1])} {N(w[2])} l0 {N(w[3])} l6 0")), null, InkTone(), 3, false);
                        break;
                    case "T": m = Place(w, 1, outer); break;
                    case "use":
                        Read(w[1], w.Length > 6 ? Resolve(w[6], school) : school, Place(w, 2, m), grey, parts, depth + 1);
                        break;
                    default: throw new FormatException("unknown command");
                }
            }
            catch (Exception ex) when (ex is FormatException or IndexOutOfRangeException)
            {
                throw new FormatException($"Doodle '{name}', line '{line}': {ex.Message}", ex);
            }
        }
    }

    /// <summary>"x y scale [turn]" at <paramref name="from"/>: scale, then turn (degrees), then move, then the outer matrix.</summary>
    private static Matrix2D Place(string[] w, int from, Matrix2D outer)
    {
        float s = (float)N(w[from + 2]);
        float turn = w.Length > from + 3 ? (float)N(w[from + 3]) : 0;
        var m = Matrix2D.Multiply(Matrix2D.Scale(s, s), Matrix2D.RotateDegrees(turn));
        m = Matrix2D.Multiply(m, Matrix2D.Translate((float)N(w[from]), (float)N(w[from + 1])));
        return Matrix2D.Multiply(m, outer);
    }

    private static double N(string s) => double.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);

    private static Geometry Shape(string path)
    {
        var g = PathGeometry.Parse(path);
        // The toolkit skips a shape whose box is flat: give a straight up-down or sideways line a hair-long stub at its start, hidden in the pen's round cap.
        var b = g.Bounds(Matrix2D.Identity);
        if (!g.IsEmpty && b.IsEmpty) g.MoveTo(b.X, b.Y).LineTo(b.X + 0.02, b.Y + 0.02);
        return new Geometry(g);
    }

    private static Geometry Circle(double x, double y, double r, double tall = 1)
    {
        double ry = r * tall;
        var g = new PathGeometry();
        g.MoveTo(x - r, y).ArcTo(r, ry, 0, false, true, x + r, y).ArcTo(r, ry, 0, false, true, x - r, y).Close();
        return new Geometry(g);
    }

    private static string Resolve(string token, string school) => token switch
    {
        "c" => school,
        "d" => Mix(school, "#1a1420", 0.66),
        "l" => Mix(school, "#ffffff", 0.66),
        _ when token[0] == '#' => token,
        _ => Named.TryGetValue(token, out var hex) ? hex : throw new FormatException($"unknown colour '{token}'"),
    };

    /// <summary>Less colour and a little lighter.</summary>
    public static string Tone(string hex, double grey)
    {
        if (grey == 0) return hex;
        var c = Color.Parse(hex);
        double even = 0.30 * c.R + 0.59 * c.G + 0.11 * c.B, lighter = grey * 77;
        byte Pull(byte v) => (byte)Math.Clamp(Math.Round((v * (1 - grey) + even * grey) * (1 - grey * 0.373) + lighter), 0, 255);
        return $"#{Pull(c.R):x2}{Pull(c.G):x2}{Pull(c.B):x2}";
    }

    private static string Mix(string hex, string onto, double amount)
    {
        var a = Color.Parse(hex);
        var b = Color.Parse(onto);
        byte M(byte x, byte y) => (byte)Math.Round(x * amount + y * (1 - amount));
        return $"#{M(a.R, b.R):X2}{M(a.G, b.G):X2}{M(a.B, b.B):X2}";
    }
}

/// <summary>A card's picture: its doodle, as large as the space allows.</summary>
public sealed class CardPicture : Element
{
    private CardDrawing? doodle;

    public CardPicture() => IsHitTestVisible = false;

    /// <summary>A frame round the picture (the kind of a piece of gear); null = none.</summary>
    public Brush? Rim { get; init; }

    public void Set(CardDrawing drawing) => doodle = drawing;

    public CardDrawing? Doodle => doodle;

    public override void OnRender(DrawingContext dc) => Draw(dc, RenderBounds);

    /// <summary>Draws it into <paramref name="room"/>: for something that carries a picture of its own.</summary>
    internal void Draw(DrawingContext dc, Rect room)
    {
        double w = room.Width, h = room.Height;
        if (doodle is null || w <= 0 || h <= 0) return;
        double s = Math.Min(w / CardArt.FrameWidth, h / CardArt.FrameHeight);
        dc.PushTransform(new Matrix2D((float)s, 0, 0, (float)s,
            (float)(room.X + (w - s * CardArt.FrameWidth) / 2), (float)(room.Y + (h - s * CardArt.FrameHeight) / 2)));
        doodle.Draw(dc);
        dc.Pop();
        double t = Math.Max(2, w * 0.045);
        if (Rim is not null) dc.DrawRoundedRectangle(null, new Pen(Rim, t), new Rect(room.X + t / 2, room.Y + t / 2, w - t, h - t), w * 0.09, w * 0.09);
    }
}

/// <summary>Our own small emblem for each school, drawn in a 0 to 100 box and scaled to fit: a flame, a snow crystal, a
/// bolt, a winged orb, a leaf, a crescent, a pair of scales, and a die for Random. Nothing here comes from any other game.</summary>
public sealed class SchoolMarkGlyph : Element
{
    private static readonly Dictionary<string, Geometry> Shapes = new(StringComparer.Ordinal);
    private static readonly Dictionary<(string, string), SolidColorBrush> Dims = new();

    private readonly string id;
    private readonly SolidColorBrush ink;

    public SchoolMarkGlyph(string schoolId, Color ink)
    {
        id = schoolId.ToLowerInvariant();
        this.ink = new SolidColorBrush(ink);
        IsHitTestVisible = false;
    }

    public override void OnRender(DrawingContext dc)
    {
        if (!NewLook.On) { Draw(dc, id, ink, RenderBounds); return; }
        // The medal fills the round patch the mark lies on; the patch itself is not drawn then (Border).
        var b = RenderBounds;
        double r = Math.Min(b.Width, b.Height) / 2;
        if (Parent is Border patch && Math.Abs(patch.Width - patch.Height) < 1 && patch.CornerRadius.TopLeft >= patch.Width * .4) r = patch.Width / 2;
        DuelLook.Mark(new LookBoard(dc, b), id, b.Width / 2, b.Height / 2, r * .94);
    }

    private static Geometry Geo(string path)
    {
        lock (Shapes)
        {
            if (!Shapes.TryGetValue(path, out var g)) Shapes[path] = g = GlTheme.ParseGeometry(path);
            return g;
        }
    }

    /// <summary>The moon: a big disc without a smaller one cut out of it (an exclusion, which the toolkit has no geometry for, so it is cut by the two circles' crossing points).</summary>
    private static Geometry Crescent()
    {
        const double ax = 48, ay = 52, ar = 42, bx = 64, by = 44, br = 34;
        double dx = bx - ax, dy = by - ay, d = Math.Sqrt(dx * dx + dy * dy);
        double a = (ar * ar - br * br + d * d) / (2 * d), h = Math.Sqrt(ar * ar - a * a);
        double mx = ax + a * dx / d, my = ay + a * dy / d;
        double nx = -dy / d, ny = dx / d;
        // The two crossing points, the lower one first: the big circle goes round the far side, the small one back through the inside.
        double p1x = mx - h * nx, p1y = my - h * ny, p2x = mx + h * nx, p2y = my + h * ny;
        if (p1y < p2y) (p1x, p1y, p2x, p2y) = (p2x, p2y, p1x, p1y);
        var g = new PathGeometry();
        g.MoveTo(p1x, p1y).ArcTo(ar, ar, 0, true, true, p2x, p2y).ArcTo(br, br, 0, true, false, p1x, p1y).Close();
        return new Geometry(g);
    }

    private static SolidColorBrush Faint(SolidColorBrush ink)
    {
        lock (Dims)
        {
            var key = (ink.Color.ToString(), "dim");
            if (!Dims.TryGetValue(key, out var b)) Dims[key] = b = new SolidColorBrush(ink.Color) { Opacity = 0.42 };
            return b;
        }
    }

    /// <summary>Draws the mark of a school in the middle of <paramref name="place"/>.</summary>
    public static void Draw(DrawingContext dc, string id, SolidColorBrush ink, Rect place)
    {
        double side = Math.Min(place.Width, place.Height);
        if (side <= 0) return;
        double k = side / 100.0;
        id = id.ToLowerInvariant();
        var inkPen = CardShapes.RoundPen(ink, 7);
        dc.PushTransform(new Matrix2D((float)k, 0, 0, (float)k, (float)(place.X + (place.Width - side) / 2), (float)(place.Y + (place.Height - side) / 2)));

        switch (id)
        {
            case "fire":
                dc.DrawGeometry(ink, null, Geo("M50 3 C58 22 82 34 82 60 C82 80 67 95 50 95 C33 95 18 80 18 60 C18 46 27 38 33 28 C36 38 42 43 46 43 C49 30 44 15 50 3 Z"));
                dc.DrawGeometry(Faint(ink), null, Geo("M50 54 C58 64 63 70 63 78 C63 86 57 90 50 90 C43 90 37 86 37 78 C37 70 42 64 50 54 Z"));
                break;
            case "ice":
                for (int i = 0; i < 3; i++)
                {
                    double a = i * Math.PI / 3;
                    CardShapes.Line(dc, inkPen, CardShapes.Around(50, 50, 44, a), CardShapes.Around(50, 50, 44, a + Math.PI));
                }
                // A small branch pair on each of the six arms.
                var thin = CardShapes.RoundPen(ink, 5);
                for (int i = 0; i < 6; i++)
                {
                    double a = i * Math.PI / 3;
                    var at = CardShapes.Around(50, 50, 27, a);
                    CardShapes.Line(dc, thin, at, CardShapes.Around(at.X, at.Y, 13, a + 0.8));
                    CardShapes.Line(dc, thin, at, CardShapes.Around(at.X, at.Y, 13, a - 0.8));
                }
                break;
            case "star":
                dc.DrawGeometry(ink, null, Geo("M50 4 L61 37 L96 38 L68 59 L78 93 L50 73 L22 93 L32 59 L4 38 L39 37 Z"));
                break;
            case "sun":
                dc.DrawEllipse(ink, null, new Point(50, 50), 23, 23);
                for (int i = 0; i < 8; i++)
                    CardShapes.Line(dc, inkPen, CardShapes.Around(50, 50, 33, i * Math.PI / 4), CardShapes.Around(50, 50, 45, i * Math.PI / 4));
                break;
            case "moon":
                dc.DrawGeometry(ink, null, Geo("M66 6 C30 8 12 36 18 62 C24 90 58 100 84 80 C58 80 44 64 44 44 C44 28 52 14 66 6 Z"));
                break;
            case "shadow":
                dc.DrawGeometry(ink, null, Geo("M50 6 C76 6 84 28 82 50 L90 94 L74 82 L62 95 L50 82 L38 95 L26 82 L10 94 L18 50 C16 28 24 6 50 6 Z"));
                dc.DrawEllipse(Faint(ink), null, new Point(38, 42), 6, 8);
                dc.DrawEllipse(Faint(ink), null, new Point(62, 42), 6, 8);
                break;
            case "storm":
                dc.DrawGeometry(ink, null, Geo("M63 3 L22 55 L45 55 L35 97 L79 40 L55 40 Z"));
                break;
            case "myth":
                dc.DrawGeometry(ink, null, Geo("M36 48 C24 38 12 40 3 30 C6 52 18 64 37 62 Z"));
                dc.DrawGeometry(ink, null, Geo("M64 48 C76 38 88 40 97 30 C94 52 82 64 63 62 Z"));
                dc.DrawGeometry(ink, null, Geo("M37 62 C28 72 20 74 12 74 C24 84 34 80 41 70 Z"));
                dc.DrawGeometry(ink, null, Geo("M63 62 C72 72 80 74 88 74 C76 84 66 80 59 70 Z"));
                dc.DrawEllipse(ink, null, new Point(50, 52), 16, 16);
                dc.DrawEllipse(Faint(ink), null, new Point(45, 47), 5, 5);
                break;
            case "life":
                dc.DrawGeometry(ink, null, Geo("M50 3 C90 28 90 72 50 97 C10 72 10 28 50 3 Z"));
                var vein = CardShapes.RoundPen(Faint(ink), 5);
                CardShapes.Line(dc, vein, new Point(50, 28), new Point(50, 86));
                CardShapes.Line(dc, vein, new Point(50, 52), new Point(34, 38));
                CardShapes.Line(dc, vein, new Point(50, 52), new Point(66, 38));
                CardShapes.Line(dc, vein, new Point(50, 70), new Point(37, 58));
                CardShapes.Line(dc, vein, new Point(50, 70), new Point(63, 58));
                break;
            case "death":
                lock (Shapes)
                {
                    if (!Shapes.TryGetValue("<crescent>", out var moonShape)) Shapes["<crescent>"] = moonShape = Crescent();
                    dc.DrawGeometry(ink, null, moonShape);
                }
                dc.DrawEllipse(ink, null, new Point(76, 24), 5, 5);
                dc.DrawEllipse(ink, null, new Point(86, 48), 3.5, 3.5);
                break;
            case "balance":
                dc.DrawEllipse(ink, null, new Point(50, 14), 8, 8);
                dc.DrawRectangle(ink, null, new Rect(46.5, 18, 7, 72));
                dc.DrawRectangle(ink, null, new Rect(28, 88, 44, 8));
                CardShapes.Line(dc, inkPen, new Point(12, 30), new Point(88, 30));
                dc.DrawGeometry(ink, null, Geo("M12 30 L1 60 L23 60 Z"));
                dc.DrawGeometry(ink, null, Geo("M88 30 L77 60 L99 60 Z"));
                dc.DrawGeometry(ink, null, Geo("M1 60 L23 60 Q12 72 1 60 Z"));
                dc.DrawGeometry(ink, null, Geo("M77 60 L99 60 Q88 72 77 60 Z"));
                break;
            default:   // random: a die
                dc.DrawRoundedRectangle(null, inkPen, new Rect(14, 14, 72, 72), 14, 14);
                foreach (var (x, y) in new[] { (32.0, 32.0), (68.0, 32.0), (50.0, 50.0), (32.0, 68.0), (68.0, 68.0) })
                    dc.DrawEllipse(ink, null, new Point(x, y), 6.5, 6.5);
                break;
        }

        dc.Pop();
    }

    /// <summary>A school's own mark on a round patch of its colour. A school without one gets a plain ring.</summary>
    public static Border Badge(string school, double size)
    {
        string colour = Palette.SchoolColour(school);
        var ink = GlTheme.Blend(colour, Palette.Paper, 0.12);
        Element glyph = Palette.IsKnownSchool(school)
            ? new SchoolMarkGlyph(school, ink.Color)
            : new RingMark(ink, size * 0.1);
        glyph.Margin = new Thickness(size * 0.14);
        return new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), Background = GlTheme.Brush(colour),
            BorderBrush = ink, BorderThickness = new Thickness(1.2), Child = glyph, Margin = new Thickness(0, 0, 6, 0),
            VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false,
        };
    }

    /// <summary>A plain ring that fills its place (a school with no mark of its own).</summary>
    private sealed class RingMark : Element
    {
        private readonly Brush brush;
        private readonly double thickness;

        public RingMark(Brush brush, double thickness)
        {
            this.brush = brush;
            this.thickness = thickness;
            IsHitTestVisible = false;
        }

        public override void OnRender(DrawingContext dc)
        {
            var b = RenderBounds;
            CardShapes.Ring(dc, new Pen(brush, thickness), new Point(b.X + b.Width / 2, b.Y + b.Height / 2), Math.Min(b.Width, b.Height) / 2 - thickness / 2);
        }
    }
}
