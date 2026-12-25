using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;

namespace ArcanaDuel.App.Ui;

/// <summary>One thing in a doodle: a filled shape with a pen line round it, or a line alone (no fill). Details get no sticker
/// edge. The wizards, the card pictures and the ring are all drawn from these.</summary>
internal readonly record struct DoodlePart(Geometry Shape, Brush? Fill, string Line, double Width, bool Detail)
{
    public const string Ink = "#4a2c17";      // brown pen
    public const string Halo = "#f7ead0";     // the sticker edge
    public const double HaloWidth = 2.2;

    /// <summary>Draws the parts: first the cream edge under everything, then the parts in order.</summary>
    public static void Draw(DrawingContext dc, IReadOnlyList<DoodlePart> parts, string halo = Halo)
    {
        foreach (var p in parts)
            if (!p.Detail) dc.DrawGeometry(p.Fill is null ? null : Theme.Brush(halo), RoundPen(halo, p.Width + 2 * HaloWidth), p.Shape);
        foreach (var p in parts)
            dc.DrawGeometry(p.Fill, p.Width > 0 ? RoundPen(p.Line, p.Width) : null, p.Shape);
    }

    public static Pen RoundPen(string colour, double width)
    {
        var pen = new Pen(Theme.Brush(colour), width)
        {
            StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round,
        };
        pen.Freeze();
        return pen;
    }

    /// <summary>An ellipse drawn by a hand that is not quite steady. The same seed always wobbles the same way.</summary>
    public static Geometry Wobbly(Point c, double rx, double ry, double seed, double amount = 0.008)
    {
        const int n = 72;
        var g = new StreamGeometry();
        using (var s = g.Open())
        {
            Point At(int i)
            {
                double a = i * 2 * Math.PI / n;
                double k = 1 + amount * (Math.Sin(3 * a + seed) + 0.7 * Math.Sin(5 * a + seed * 2.3) + 0.5 * Math.Sin(11 * a + seed * 4.1));
                return new Point(c.X + rx * k * Math.Cos(a), c.Y + ry * k * Math.Sin(a));
            }
            s.BeginFigure(At(0), true, true);
            for (int i = 1; i < n; i++) s.LineTo(At(i), true, true);
        }
        g.Freeze();
        return g;
    }
}

/// <summary>
/// The card pictures, one for every spell, read from <c>Art/doodles.txt</c> (the file explains its own little language).
/// Every picture is our own drawing in a 120 x 90 frame, facing right.
/// </summary>
internal static class Doodles
{
    public const double FrameWidth = 120, FrameHeight = 90;

    private static readonly Dictionary<string, string> Named = new(StringComparer.Ordinal)
    {
        ["k"] = DoodlePart.Ink, ["w"] = "#ffffff", ["y"] = "#ffd24a", ["o"] = "#ff9a2e", ["r"] = "#d9463a", ["p"] = "#f2a0a0",
        ["t"] = "#f2cb9b", ["b"] = "#9a6633", ["g"] = "#8fd06a", ["G"] = "#3d7a38", ["s"] = "#c9c4b8", ["S"] = "#8b8678",
        ["i"] = "#c8ecff", ["I"] = "#5c9cc4", ["n"] = "#efe8d4", ["u"] = "#b4bfca", ["U"] = "#66727f",
    };

    private static readonly Lazy<IReadOnlyDictionary<string, string[]>> Entries = new(Load);
    private static readonly Dictionary<(string Id, string Colour, bool Dim), Drawing> Cache = new();

    public static bool Has(string spellId) => Entries.Value.ContainsKey(spellId);

    /// <summary>The picture of a spell. <paramref name="dim"/> = less colour, for a card that cannot be paid for. A spell
    /// without its own picture gets a plain star in its school's colour.</summary>
    /// <param name="wild">The wild picture of the new look, for a damage card with more damage on it.</param>
    /// <remarks>A drawing only the new look has (career mode) is painted in the old look too.</remarks>
    public static Drawing For(string spellId, string schoolColour, bool dim = false, bool wild = false) =>
        (NewLook.On || !Has(spellId)) && ArtBook.Game.Has(spellId) ? Painted(new PictureKey(spellId, wild, ArtColours.Fresh(schoolColour), PaintedScale, dim), () => Old(spellId, schoolColour, dim)) : Old(spellId, schoolColour, dim);

    /// <summary>Has the picture of a spell painted that is needed soon.</summary>
    public static void Ask(string spellId, string schoolColour)
    {
        if (HasFigure(spellId)) Store.Ask(new PictureKey(spellId, false, ArtColours.Fresh(schoolColour), PaintedScale));
    }

    /// <summary>Has the cards of a duel painted beside it, so none of them stops it when it comes.</summary>
    public static void Ask(IEnumerable<Core.Spell> spells)
    {
        foreach (var spell in spells) Ask(spell.PictureKey, Palette.SchoolColour(spell.SchoolId));
    }

    /// <summary>Test seams: whether the card's picture is there, and whether the page has pictures that are not.</summary>
    internal static bool IsPainted(string spellId, string schoolColour) => !HasFigure(spellId) || Store.Has(new PictureKey(spellId, false, ArtColours.Fresh(schoolColour), PaintedScale));
    internal static bool IsMissing => Store.IsWanted;

    /// <summary>Has a piece made by code painted that is needed soon.</summary>
    public static void Ask(PictureKey key) => Store.Ask(key);

    /// <summary>Whether a figure has a picture in the new look, and the new look is on.</summary>
    public static bool HasFigure(string name) => NewLook.On && ArtBook.Game.Has(name);

    /// <summary>A drawing that could not be painted: the old one stands in for it.</summary>
    public static bool CannotPaint(string name) => Store.CannotPaint(name);

    /// <summary>Has a figure painted that is needed soon.</summary>
    public static void AskFigure(string name, string schoolColour, string wear)
    {
        if (HasFigure(name)) Store.Ask(new PictureKey(name, false, ArtColours.Fresh(schoolColour), PaintedScale, Wear: wear));
    }

    /// <summary>What to do on this thread when a picture is painted. One list for each thread, so <see cref="Settle"/> can do it before the frame and not after.</summary>
    private sealed class Mail(Dispatcher here)
    {
        private readonly System.Collections.Concurrent.ConcurrentQueue<Action> _todo = new();

        public void Add(Action what)
        {
            _todo.Enqueue(what);
            here.BeginInvoke(Do);
        }

        public void Do() { while (_todo.TryDequeue(out var what)) what(); }
    }

    [ThreadStatic] private static Mail? _mail;

    private static Action<ImageDrawing> Told(Action<ImageDrawing> what)
    {
        var mail = _mail ??= new Mail(Dispatcher.CurrentDispatcher);
        return made => mail.Add(() => what(made));
    }

    /// <summary>The longest a frame waits for its pictures; on a slow computer the rest comes in later.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(3);

    /// <summary>A page that moves is on the screen (<see cref="FrameClock"/>): it goes on without what is not painted yet, that comes in one or two frames later.</summary>
    [ThreadStatic] internal static bool Moving;

    /// <summary>From now on this window shows no frame before everything on it is painted: when its layout is done and pictures are missing it waits for them, and what they belong to is drawn again
    /// in the same go.</summary>
    public static void PaintBeforeShowing(UIElement window) => window.LayoutUpdated += (_, _) => Settle();

    private static void Settle()
    {
        if (!NewLook.On || Moving || !Store.IsWanted) return;
        using (Dispatcher.CurrentDispatcher.DisableProcessing()) Store.WaitForWanted(Patience);      // nothing else may start on this thread meanwhile
        _mail?.Do();
    }

    /// <summary>A figure of the new look with its feet where its drawing puts them, never made smaller. Null while it is painted: <paramref name="ready"/> is then called on this thread.</summary>
    public static Drawing? Figure(string name, string schoolColour, string wear, Action ready)
    {
        if (Store.Take(new PictureKey(name, false, ArtColours.Fresh(schoolColour), PaintedScale, Wear: wear), Told(_ => ready())) is not { } made) return null;
        var group = new DrawingGroup();
        RenderOptions.SetBitmapScalingMode(group, BitmapScalingMode.HighQuality);
        group.Children.Add(made);
        group.Freeze();
        return group;
    }

    /// <summary>A drawing or a piece made by code, with its own 0 0 at 0 0. Null while it is painted: <paramref name="ready"/> is then called on this thread.</summary>
    public static Drawing? Piece(PictureKey key, Action? ready)
    {
        if (Store.Take(key, ready is null ? null : Told(_ => ready())) is not { } made) return null;
        return Smooth.GetValue(made, m =>
        {
            var group = new DrawingGroup();
            RenderOptions.SetBitmapScalingMode(group, BitmapScalingMode.HighQuality);
            group.Children.Add(m);
            group.Freeze();
            return group;
        });
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ImageDrawing, Drawing> Smooth = new();

    /// <summary>Pixels for one unit of the frame: enough for a card shown large.</summary>
    private const double PaintedScale = 4;

    /// <summary>The painted pictures of the new look, up to about three hundred cards.</summary>
    private static readonly PictureStore<ImageDrawing> Store = new(ArtBook.Game, Bitmap, 256L << 20) { Failed = (name, ex) => AppPaths.LogError($"painting {name}", ex) };

    private static ImageDrawing Bitmap(Picture p)
    {
        var bitmap = BitmapSource.Create(p.Width, p.Height, 96, 96, PixelFormats.Pbgra32, null, p.Pixels, p.Width * 4);
        bitmap.Freeze();
        var (x, y, w, h) = p.Place;
        var drawing = new ImageDrawing(bitmap, new Rect(x, y, w, h));
        drawing.Freeze();
        return drawing;
    }

    /// <summary>The painted picture. While it is painted the drawing is empty, and it fills itself in when it is ready. The old one is only for a drawing that can not be painted.</summary>
    private static Drawing Painted(PictureKey key, Func<Drawing> old)
    {
        if (Store.CannotPaint(key.Name)) return old();
        var group = new DrawingGroup();
        RenderOptions.SetBitmapScalingMode(group, BitmapScalingMode.HighQuality);
        if (Store.Take(key, Told(made => Fill(group, made))) is { } done)
        {
            Fill(group, done);
            group.Freeze();
        }
        else group.Children.Add(Frame);
        return group;
    }

    /// <summary>Nothing, as large as the frame: it keeps the size of a picture.</summary>
    private static readonly Drawing Frame = Empty();

    private static Drawing Empty()
    {
        var nothing = new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, FrameWidth, FrameHeight)));
        nothing.Freeze();
        return nothing;
    }

    private static void Fill(DrawingGroup group, ImageDrawing made)
    {
        var all = new DrawingCollection();
        all.Add(Frame);
        var b = Rect.Union(made.Rect, new Rect(0, 0, FrameWidth, FrameHeight));
        double k = Math.Min(1, Math.Min(FrameWidth / b.Width, FrameHeight / b.Height));
        if (k < 1) group.Transform = new MatrixTransform(k, 0, 0, k, (FrameWidth - k * b.Width) / 2 - k * b.X, (FrameHeight - k * b.Height) / 2 - k * b.Y);
        all.Add(made);
        group.Children = all;
    }

    private static Drawing Old(string spellId, string schoolColour, bool dim)
    {
        var key = (spellId, schoolColour, dim);
        if (Cache.TryGetValue(key, out var done)) return done;
        var parts = new List<DoodlePart>();
        Read(Has(spellId) ? spellId : "star", schoolColour, Has(spellId) ? Matrix.Identity : new Matrix(3, 0, 0, 3, 60, 45), dim ? Faded : 0, parts, 0);
        return Cache[key] = Framed(parts, dim ? "#e9e7e0" : DoodlePart.Halo);
    }

    /// <summary>The parts drawn in the 120 x 90 frame, with one cream edge round them all; a picture that pokes out of the frame is made smaller, so nothing slides under the flags or off the card.</summary>
    private static Drawing Framed(List<DoodlePart> parts, string halo)
    {
        var group = new DrawingGroup();
        using (var dc = group.Open())
        {
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, FrameWidth, FrameHeight));   // keeps the frame's size
            DoodlePart.Draw(dc, parts, halo);
        }
        var b = group.Bounds;
        double fit = Math.Min(1, Math.Min(FrameWidth / b.Width, FrameHeight / b.Height));
        if (fit < 1)
            group.Transform = new MatrixTransform(fit, 0, 0, fit,
                (FrameWidth - fit * b.Width) / 2 - fit * b.X, (FrameHeight - fit * b.Height) / 2 - fit * b.Y);
        group.Freeze();
        return group;
    }

    private static readonly Dictionary<ArcanaDuel.Play.GearLookParts, Drawing> GearCache = new();

    /// <summary>[P4.2] The picture of a gear piece, in the 120 x 90 frame: its silhouette in its base tone, its trim, its school's emblem (always in the SCHOOL colour, so the school reads at tile
    /// size) and its gem, placed by <see cref="GearPictures"/> (shared with the GL screen, so the two compose a piece the same way).</summary>
    public static Drawing GearFor(ArcanaDuel.Play.GearLookParts look) =>
        NewLook.On ? Painted(new PictureKey(GearPictures.PaintedName(look), false, look.BaseColour, PaintedScale), () => OldGear(look)) : OldGear(look);

    private static Drawing OldGear(ArcanaDuel.Play.GearLookParts look)
    {
        if (GearCache.TryGetValue(look, out var done)) return done;
        var at = GearPictures.LayoutOf(look);
        var parts = new List<DoodlePart>();
        Read(look.Base, look.BaseColour, Matrix.Identity, 0, parts, 0);
        if (look.Trim is { } trim) Read(trim, look.TrimColour, Put(at.Trim), 0, parts, 0);
        Read(look.Emblem, Palette.SchoolColour(look.School), Put(at.Emblem), 0, parts, 0);
        if (look.Gem is { } gem) Read(gem, look.GemColour, Put(at.Gem), 0, parts, 0);
        return GearCache[look] = Framed(parts, DoodlePart.Halo);
    }

    private static Matrix Put(GearPictures.Place at)
    {
        var m = Matrix.Identity;
        m.Scale(at.Scale, at.Scale);
        m.Rotate(at.Turn);
        m.Translate(at.X, at.Y);
        return m;
    }

    private static readonly Dictionary<(string Id, string Colour, Matrix Place), IReadOnlyList<DoodlePart>> PartCache = new();

    /// <summary>The parts of a doodle as they are, moved by <paramref name="place"/> and not fitted to the card frame: for a drawing that draws them itself (the gear a
    /// wizard wears, in the wizard's own frame). Null when there is no such doodle.</summary>
    public static IReadOnlyList<DoodlePart>? Parts(string name, string schoolColour, Matrix place)
    {
        if (!Has(name)) return null;
        var key = (name, schoolColour, place);
        if (PartCache.TryGetValue(key, out var done)) return done;
        var parts = new List<DoodlePart>();
        Read(name, schoolColour, place, 0, parts, 0);
        return PartCache[key] = parts;
    }

    /// <summary>How far a sign in the text of a card goes to each side of its middle, its edge with it.</summary>
    public const double SignReach = 21;

    private static readonly Dictionary<(string, bool), Drawing> Signs = new();
    [ThreadStatic] private static Dictionary<(string, bool), Drawing>? _painted;       // a sign that is still being painted belongs to its thread

    /// <summary>A sign for the text of a card, round the point 0 0: a name of <see cref="ArcanaDuel.Play.CardSigns.Legend"/>, or a school.</summary>
    public static Drawing Sign(string name, bool dim)
    {
        if (NewLook.On)
        {
            if ((_painted ??= new()).TryGetValue((name, dim), out var kept)) return kept;
            var (entry, colour, scale) = CardLook.SignOf(name);
            var painted = new DrawingGroup { Transform = new ScaleTransform(scale, scale) };
            RenderOptions.SetBitmapScalingMode(painted, BitmapScalingMode.HighQuality);
            if (Store.Take(new PictureKey(entry, false, colour, 2.8, dim), Told(painted.Children.Add)) is { } ready) painted.Children.Add(ready);
            return _painted[(name, dim)] = painted;
        }
        if (Signs.TryGetValue((name, dim), out var done)) return done;
        var group = new DrawingGroup();
        using (var dc = group.Open())
        {
            if (Has("sign." + name))
            {
                var parts = new List<DoodlePart>();
                Read("sign." + name, Palette.Neutral, Matrix.Identity, dim ? FadedSign : 0, parts, 0);
                DoodlePart.Draw(dc, parts, dim ? "#e9e7e0" : DoodlePart.Halo);
            }
            else if (Palette.IsKnownSchool(name))
            {
                string colour = Tone(Palette.SchoolColour(name), dim ? FadedSign : 0);
                dc.DrawEllipse(Theme.Brush(dim ? "#e9e7e0" : DoodlePart.Halo), null, new Point(), 20, 20);
                dc.DrawEllipse(Theme.Brush(colour), DoodlePart.RoundPen(Tone(DoodlePart.Ink, dim ? FadedSign : 0), 2), new Point(), 17.5, 17.5);
                SchoolMarkGlyph.Draw(dc, name, Theme.Blend("#ffffff", colour, 0.94), new Rect(-12.5, -12.5, 25, 25));
            }
            else throw new FormatException($"There is no sign '{name}'.");
        }
        group.Freeze();
        return Signs[(name, dim)] = group;
    }

    private static IReadOnlyDictionary<string, string[]> Load()
    {
        using var stream = typeof(Doodles).Assembly.GetManifestResourceStream("doodles.txt")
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

    private static void Read(string name, string school, Matrix outer, double grey, List<DoodlePart> parts, int depth)
    {
        if (depth > 6) throw new FormatException($"Doodle '{name}' uses itself.");
        if (!Entries.Value.TryGetValue(name, out var lines)) throw new FormatException($"There is no doodle '{name}'.");

        var m = outer;
        foreach (string line in lines)
        {
            string[] w = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            double scale = Math.Sqrt(Math.Abs(m.Determinant));
            string Colour(string token) => Tone(Resolve(token, school), grey);
            string Ink() => Tone(DoodlePart.Ink, grey);
            string Rest(int from) => string.Join(' ', w[from..]);
            void Add(Geometry g, string? fill, string pen, double width, bool detail) =>
                parts.Add(new DoodlePart(g, fill is null ? null : Theme.Brush(fill), pen, width * scale, detail));

            try
            {
                switch (w[0])
                {
                    case "F": Add(Shape(Rest(2), m), Colour(w[1]), Ink(), 2.2, false); break;
                    case "Q": Add(Shape(Rest(2), m), Colour(w[1]), Ink(), 1.9, true); break;
                    case "f": Add(Shape(Rest(2), m), Colour(w[1]), "", 0, true); break;
                    case "L": Add(Shape(Rest(3), m), null, Colour(w[2]), N(w[1]), false); break;
                    case "l": Add(Shape(Rest(3), m), null, Colour(w[2]), N(w[1]), true); break;
                    case "W":
                        Add(Shape(Rest(3), m), null, Ink(), N(w[1]) + 3, false);
                        Add(Shape(Rest(3), m), null, Colour(w[2]), N(w[1]), true);
                        break;
                    case "o": Add(Circle(N(w[1]), N(w[2]), N(w[3]), m), Colour(w[4]), Ink(), 2, false); break;
                    case ".": Add(Circle(N(w[1]), N(w[2]), N(w[3]), m), Colour(w[4]), "", 0, true); break;
                    case "E":
                        double x = N(w[1]), y = N(w[2]), r = N(w[3]);
                        Add(Circle(x, y, r, m, 1.25), Ink(), "", 0, true);
                        Add(Circle(x + r * 0.3, y - r * 0.5, r * 0.36, m), Tone("#ffffff", grey), "", 0, true);
                        break;
                    case "g":
                        Add(Shape(FormattableString.Invariant($"M{N(w[1])} {N(w[2])} l0 {N(w[3])} l6 0"), m), null, Ink(), 3, false);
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

    private static Matrix Place(string[] w, int from, Matrix outer)
    {
        double s = N(w[from + 2]);
        double turn = w.Length > from + 3 ? N(w[from + 3]) : 0;
        var m = Matrix.Identity;
        m.Scale(s, s);
        m.Rotate(turn);
        m.Translate(N(w[from]), N(w[from + 1]));
        m.Append(outer);
        return m;
    }

    private static double N(string s) => double.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);

    private static Geometry Shape(string path, Matrix m)
    {
        var g = Geometry.Parse(path).Clone();
        g.Transform = new MatrixTransform(m);
        g.Freeze();
        return g;
    }

    private static Geometry Circle(double x, double y, double r, Matrix m, double tall = 1)
    {
        var g = new EllipseGeometry(new Point(x, y), r, r * tall, new MatrixTransform(m));
        g.Freeze();
        return g;
    }

    private static string Resolve(string token, string school) => token switch
    {
        "c" => school,
        "d" => Mix(school, "#1a1420", 0.66),
        "l" => Mix(school, "#ffffff", 0.66),
        _ when token[0] == '#' => token,
        _ => Named.TryGetValue(token, out var hex) ? hex : throw new FormatException($"unknown colour '{token}'"),
    };

    /// <summary>How much colour a picture loses on a card that cannot be paid for. The small signs lose less: their colour says the school.</summary>
    private const double Faded = 0.75, FadedSign = 0.4;

    /// <summary>Less colour and a little lighter.</summary>
    private static string Tone(string hex, double grey)
    {
        if (grey == 0) return hex;
        var c = (Color)ColorConverter.ConvertFromString(hex);
        double even = 0.30 * c.R + 0.59 * c.G + 0.11 * c.B, lighter = grey * 77;
        byte Pull(byte v) => (byte)Math.Clamp(Math.Round((v * (1 - grey) + even * grey) * (1 - grey * 0.373) + lighter), 0, 255);
        return $"#{Pull(c.R):x2}{Pull(c.G):x2}{Pull(c.B):x2}";
    }

    private static string Mix(string hex, string onto, double amount)
    {
        var a = (Color)ColorConverter.ConvertFromString(hex);
        var b = (Color)ColorConverter.ConvertFromString(onto);
        byte M(byte x, byte y) => (byte)Math.Round(x * amount + y * (1 - amount));
        return $"#{M(a.R, b.R):X2}{M(a.G, b.G):X2}{M(a.B, b.B):X2}";
    }
}

/// <summary>A card's picture: its doodle, as large as the space allows.</summary>
internal sealed class CardPicture : FrameworkElement
{
    private Drawing? _doodle;

    public CardPicture() => IsHitTestVisible = false;

    /// <summary>A frame round the picture (the kind of a piece of gear); null = none. Set before it is shown.</summary>
    public Brush? Rim { get; init; }

    public void Set(Drawing doodle)
    {
        _doodle = doodle;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (_doodle is null || w <= 0 || h <= 0) return;
        double s = Math.Min(w / Doodles.FrameWidth, h / Doodles.FrameHeight);
        dc.PushTransform(new MatrixTransform(s, 0, 0, s, (w - s * Doodles.FrameWidth) / 2, (h - s * Doodles.FrameHeight) / 2));
        dc.DrawDrawing(_doodle);
        dc.Pop();
        double t = Math.Max(2, w * 0.045);
        if (Rim is not null) dc.DrawRoundedRectangle(null, new Pen(Rim, t), new Rect(t / 2, t / 2, w - t, h - t), w * 0.09, w * 0.09);
    }
}
