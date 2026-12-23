using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ArcanaDuel.App.Logic;

namespace ArcanaDuel.App.Ui;

/// <summary>The materials of a card: the brushed frame in its school's colour, the parchment, the stone of the signs. All of it is drawn
/// here by us (the layout of a card follows Wizard101, see PROJECT.md section 1). Every one is painted once for each colour and kept as a small picture.</summary>
internal static class CardStuff
{
    public const string Number = "#ffe94a";       // the yellow of pips, accuracy and levels
    public const string Edge = "#20130b";         // the dark line round letters and signs
    public const string Shade = "#12060a";        // what a colour is mixed with to darken it
    public const string Stone = "#a39d8f", StoneLight = "#d3cdbd", StoneDark = "#6c675b";

    private static readonly Dictionary<(string What, string Colour), Brush> Cache = new();

    private static Brush Once(string what, string colour, Size size, Stretch stretch, Action<DrawingContext> draw)
    {
        if (Cache.TryGetValue((what, colour), out var done)) return done;
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen()) draw(dc);
        // A picture, not the hundreds of shapes it is made of: those would be drawn again for every card in every frame.
        const double sharp = 2;
        var picture = new RenderTargetBitmap((int)(size.Width * sharp), (int)(size.Height * sharp), 96 * sharp, 96 * sharp, PixelFormats.Pbgra32);
        picture.Render(visual);
        picture.Freeze();
        var brush = new ImageBrush(picture) { Stretch = stretch };
        brush.Freeze();
        return Cache[(what, colour)] = brush;
    }

    private static SolidColorBrush See(string hex, double amount)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)) { Opacity = amount };
        b.Freeze();
        return b;
    }

    /// <summary>Paint put on with a dry brush: long streaks, a little lighter and darker than the colour.</summary>
    public static Brush Painted(string colour) => Once("painted", colour, new Size(168, 256), Stretch.Fill, dc =>
    {
        dc.DrawRectangle(Theme.Brush(colour), null, new Rect(0, 0, 168, 256));
        Brush dark = See(Shade, 0.15), light = See("#ffffff", 0.10);
        var rng = new Random(11);
        for (int i = 0; i < 90; i++)
            dc.DrawRectangle(i % 2 == 0 ? dark : light, null,
                new Rect(rng.NextDouble() * 168, rng.NextDouble() * 300 - 60, 1 + rng.NextDouble() * 3.4, 24 + rng.NextDouble() * 110));
    });

    /// <summary>The painted frame of a card that is made out of two: its own colour at the top left, the maker's at the bottom right.</summary>
    public static Brush PaintedTwo(string colour, string maker) => Once("painted with " + maker, colour, new Size(168, 256), Stretch.Fill, dc =>
    {
        dc.DrawRectangle(Painted(colour), null, new Rect(0, 0, 168, 256));
        dc.PushClip(Shape(true, (168, 62), (168, 256), (0, 256), (0, 194)));
        dc.DrawRectangle(Painted(maker), null, new Rect(0, 0, 168, 256));
        dc.Pop();
        dc.DrawLine(DoodlePart.RoundPen(Number, 2), new Point(0, 194), new Point(168, 62));
    });

    private static void DrawParchment(DrawingContext dc, string colour, Size size)
    {
        dc.DrawRectangle(Theme.Brush(colour), null, new Rect(size));
        Brush dark = See("#6b4a1e", 0.055), light = See("#fffbe8", 0.16);
        var rng = new Random(4);
        for (int i = 0; i < 34; i++)
            dc.DrawEllipse(i % 2 == 0 ? dark : light, null, new Point(rng.NextDouble() * size.Width, rng.NextDouble() * size.Height),
                6 + rng.NextDouble() * 26, 3 + rng.NextDouble() * 12);
    }

    /// <summary>Old paper with a few stains, for the words.</summary>
    public static Brush Parchment(string colour) =>
        Once("parchment", colour, new Size(160, 110), Stretch.Fill, dc => DrawParchment(dc, colour, new Size(160, 110)));

    /// <summary>What stands behind every picture: parchment with one big slow swirl.</summary>
    public static Brush Swirl(string paper, string line) => Once("swirl " + paper, line, new Size(156, 112), Stretch.UniformToFill, dc =>
    {
        DrawParchment(dc, paper, new Size(156, 112));
        dc.DrawGeometry(null, DoodlePart.RoundPen(line, 10), Spiral(new Point(78, 56), 7, 92, 3.1));
    });

    public static Geometry Spiral(Point c, double from, double to, double turns)
    {
        const int n = 150;
        var g = new StreamGeometry();
        using (var s = g.Open())
        {
            Point At(int i)
            {
                double f = (double)i / n, a = f * turns * 2 * Math.PI, r = from + (to - from) * f + 1.6 * Math.Sin(a * 2.3);
                return new Point(c.X + r * Math.Cos(a), c.Y + r * 0.86 * Math.Sin(a));
            }
            s.BeginFigure(At(0), false, false);
            for (int i = 1; i <= n; i++) s.LineTo(At(i), true, true);
        }
        g.Freeze();
        return g;
    }

    public static Geometry Shape(bool closed, params (double X, double Y)[] points)
    {
        var g = new StreamGeometry();
        using (var s = g.Open())
        {
            s.BeginFigure(new Point(points[0].X, points[0].Y), closed, closed);
            foreach (var (x, y) in points.Skip(1)) s.LineTo(new Point(x, y), true, true);
        }
        g.Freeze();
        return g;
    }

    /// <summary>Two crossed swords in a box of 100.</summary>
    public static readonly Geometry Swords = Frozen(
        "F1 M12 6 L26 10 L74 62 L82 54 L89 61 L80 70 L94 85 L85 94 L70 80 L61 89 L54 82 L62 74 L10 26 Z "
        + "M88 6 L90 26 L38 74 L46 82 L39 89 L30 80 L15 94 L6 85 L20 70 L11 61 L18 54 L26 62 L74 10 Z");

    private static Geometry Frozen(string path)
    {
        var g = Geometry.Parse(path);
        g.Freeze();
        return g;
    }
}

/// <summary>Letters with a dark line round them, always in the middle of their place.</summary>
internal sealed class OutlineText : FrameworkElement
{
    private string _text = "";
    private double _size = 15;
    private SolidColorBrush _fill = Theme.Paper;

    public OutlineText() => IsHitTestVisible = false;

    public string Text { get => _text; set { _text = value; InvalidateMeasure(); InvalidateVisual(); } }
    public double FontSize { get => _size; set { _size = value; InvalidateMeasure(); InvalidateVisual(); } }
    public SolidColorBrush Foreground { get => _fill; set { _fill = value; InvalidateVisual(); } }
    public double EdgeWidth { get; init; } = 3;
    /// <summary>How many lines the words may take. With one line nothing is ever broken or cut off.</summary>
    public int Lines { get; init; } = 1;

    internal static FormattedText Format(string text, double size, double width, int lines)
    {
        var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(Theme.Heading, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), size, Brushes.Black, 1.0);
        if (lines > 1)
        {
            ft.MaxTextWidth = Math.Max(1, width);
            ft.MaxLineCount = lines;
            ft.LineHeight = size * 1.12;
            ft.TextAlignment = TextAlignment.Center;
            ft.Trimming = TextTrimming.CharacterEllipsis;
        }
        return ft;
    }

    private static readonly Dictionary<(string Text, double Size, double Width, int Lines), (Geometry Letters, Size Size)> Built = new();

    /// <summary>The shape of the words. The same few numbers and names come again and again, so each is worked out once.</summary>
    private (Geometry Letters, Size Size) Letters(double width)
    {
        var key = (_text, _size, Lines > 1 ? width : 0, Lines);
        if (Built.TryGetValue(key, out var known)) return known;
        var ft = Format(_text, _size, width, Lines);
        var letters = ft.BuildGeometry(new Point());
        letters.Freeze();
        return Built[key] = (letters, new Size(ft.Width, ft.Height));
    }

    protected override Size MeasureOverride(Size available)
    {
        var (_, size) = Letters(double.IsInfinity(available.Width) ? 10000 : available.Width);
        return new Size(Math.Min(available.Width, Math.Ceiling(size.Width)), Math.Min(available.Height, Math.Ceiling(size.Height)));
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (_text.Length == 0) return;
        var (letters, size) = Letters(ActualWidth);
        dc.PushTransform(new TranslateTransform(Lines > 1 ? 0 : (ActualWidth - size.Width) / 2, (ActualHeight - size.Height) / 2));
        dc.PushTransform(new TranslateTransform(0.4, 0.7));     // a little thicker below and to the right
        dc.DrawGeometry(null, DoodlePart.RoundPen(CardStuff.Edge, EdgeWidth + 0.8), letters);
        dc.Pop();
        dc.DrawGeometry(_fill, null, letters);
        dc.Pop();
    }
}

/// <summary>The stone signs round a card's picture.</summary>
internal enum CardSignKind
{
    /// <summary>A triangle on its point: the pip cost.</summary>
    Pips,
    /// <summary>A ring, with the school's own mark or a number.</summary>
    Ring,
    /// <summary>A dark disc: the accuracy.</summary>
    Accuracy,
    /// <summary>A square with what kind of card it is.</summary>
    Kind,
    /// <summary>A blue round mark with a shield: the card may be used against the computer (PvE). Dimmed when it may not.</summary>
    PvEMark,
    /// <summary>A hexagon with the wizard level of the card (empty when it has none).</summary>
    LevelBox,
    /// <summary>A red round mark with swords: the card may be used in PvP. Dimmed when it may not.</summary>
    PvPMark,
}

/// <summary>One sign, with its number when it has one.</summary>
internal sealed class CardSign : Grid
{
    private readonly OutlineText _number;
    private Brush _inside = Brushes.Transparent;
    private Geometry? _glyph;
    private Brush _ink = Brushes.Black;
    private Drawing? _picture;

    /// <summary>One of our signs round 0 0, in place of the glyph of a <see cref="CardSignKind.Kind"/>.</summary>
    public Drawing? Picture { get => _picture; set { _picture = value; InvalidateVisual(); } }

    public CardSignKind Kind { get; private set; }

    /// <summary>How the new look draws it, round its middle; null = nothing of its own.</summary>
    public Action<IBoard, double, double>? Look { get; set; }

    public CardSign(CardSignKind kind, double width, double height, double numberSize = 1)
    {
        Kind = kind;
        Width = width;
        Height = height;
        IsHitTestVisible = false;
        _number = new OutlineText
        {
            FontSize = numberSize, EdgeWidth = 3.2, VerticalAlignment = VerticalAlignment.Center,
            // Wide numbers may stand out over the sign. In a triangle the number sits high, where there is room.
            Margin = kind == CardSignKind.Pips ? new Thickness(-8, 0, -8, height * 0.34) : new Thickness(-12, 0, -12, 0),
        };
        Children.Add(_number);
        if (NewLook.On) _number.Visibility = Visibility.Hidden;     // the new look writes it itself
    }

    internal string Number => _number.Text;

    /// <summary>A round mark of a mode the card is not allowed in: dimmed (dark disc, faint drawing), never crossed out.</summary>
    internal bool Muted { get; private set; }
    internal Color NumberColour => _number.Foreground.Color;

    public void Say(string number, string colour = CardStuff.Number)
    {
        _number.Text = number;
        _number.Foreground = Theme.Brush(colour);
    }

    /// <param name="inside">The colour inside the stone edge.</param>
    /// <param name="ink">The glyph, or the red or gold ring of the PvP signs.</param>
    /// <param name="muted">A <see cref="CardSignKind.PvEMark"/> or <see cref="CardSignKind.PvPMark"/> of a mode that is not allowed: only drawn dimmer, see <see cref="Muted"/>.</param>
    public void Paint(CardSignKind kind, Brush inside, Geometry? glyph = null, Brush? ink = null, bool muted = false)
    {
        Kind = kind;
        Muted = muted;
        _inside = inside;
        _glyph = glyph;
        _ink = ink ?? Brushes.Black;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        if (NewLook.On)
        {
            Look?.Invoke(new LookBoard(dc, this), w / 2, h / 2);
            return;
        }
        var edge = DoodlePart.RoundPen(CardStuff.Edge, 1.5);
        var thin = DoodlePart.RoundPen(CardStuff.Edge, 1);
        var light = DoodlePart.RoundPen(CardStuff.StoneLight, 1);
        var mid = new Point(w / 2, h / 2);

        switch (Kind)
        {
            case CardSignKind.Pips:
                dc.DrawGeometry(Theme.Brush(CardStuff.Stone), edge, CardStuff.Shape(true, (1.5, 2), (w - 1.5, 2), (w / 2, h - 1)));
                dc.DrawGeometry(_inside, thin, CardStuff.Shape(true, (7.5, 5.5), (w - 7.5, 5.5), (w / 2, h - 8)));
                dc.DrawGeometry(null, light, CardStuff.Shape(false, (w / 2, h - 4), (4.5, 3.8), (w - 4.5, 3.8)));
                break;

            case CardSignKind.Ring:
            case CardSignKind.Accuracy:
                double r = Math.Min(w, h) / 2 - 1, wall = r * 0.2;
                dc.DrawEllipse(Theme.Brush(CardStuff.Stone), edge, mid, r, r);
                dc.DrawEllipse(null, light, mid, r - wall * 0.45, r - wall * 0.45);
                dc.DrawEllipse(_inside, thin, mid, r - wall, r - wall);
                if (Kind == CardSignKind.Accuracy)
                {
                    dc.DrawEllipse(null, DoodlePart.RoundPen("#7f93b8", 1.8), mid, r * 0.52, r * 0.52);
                    dc.DrawEllipse(Theme.Brush("#7f93b8"), null, mid, r * 0.18, r * 0.18);
                }
                break;

            case CardSignKind.Kind:
                dc.DrawRoundedRectangle(Theme.Brush(CardStuff.Stone), edge, new Rect(1, 1, w - 2, h - 2), 2, 2);
                dc.DrawRoundedRectangle(null, light, new Rect(2.5, 2.5, w - 5, h - 5), 1.5, 1.5);
                dc.DrawRectangle(_inside, thin, new Rect(4.4, 4.4, w - 8.8, h - 8.8));
                if (_picture is { } picture)
                {
                    double s = (Math.Min(w, h) - 11) / (2 * Doodles.SignReach);
                    dc.PushTransform(new MatrixTransform(s, 0, 0, s, mid.X, mid.Y));
                    dc.DrawDrawing(picture);
                    dc.Pop();
                }
                else if (_glyph is { } glyph)
                {
                    var b = glyph.Bounds;
                    double k = (Math.Min(w, h) - 12) / Math.Max(b.Width, b.Height);
                    dc.PushTransform(new MatrixTransform(k, 0, 0, k, mid.X - k * (b.X + b.Width / 2), mid.Y - k * (b.Y + b.Height / 2)));
                    dc.DrawGeometry(_ink, null, glyph);
                    dc.Pop();
                }
                break;

            case CardSignKind.LevelBox:
                // A flat hexagon in a stone rim, the number on a dark field (empty: no number).
                dc.DrawGeometry(Theme.Brush(CardStuff.Stone), edge, Hexagon(mid, w / 2 - 1, h / 2 - 1));
                dc.DrawGeometry(_inside, thin, Hexagon(mid, w / 2 - 4.2, h / 2 - 3.6));
                dc.DrawGeometry(null, light, Hexagon(mid, w / 2 - 2.6, h / 2 - 2.3));
                break;

            case CardSignKind.PvEMark:
            case CardSignKind.PvPMark:
                // A round stone mark: blue with a shield (PvE) or red with swords (PvP). A mode that is not allowed is the same mark dimmed.
                double c = Math.Min(w, h) / 2 - 1.2, rim = c * 0.2;
                dc.DrawEllipse(Theme.Brush(Muted ? CardStuff.StoneDark : CardStuff.Stone), edge, mid, c, c);
                dc.DrawEllipse(_inside, thin, mid, c - rim, c - rim);
                if (Kind == CardSignKind.PvPMark) DrawSwords(dc, mid, c * 1.25, _ink);
                else
                {
                    double s = c * 0.5;
                    dc.DrawGeometry(_ink, DoodlePart.RoundPen(CardStuff.Edge, 0.9), CardStuff.Shape(true,
                        (mid.X - s, mid.Y - s * 1.05), (mid.X + s, mid.Y - s * 1.05), (mid.X + s, mid.Y + s * 0.15), (mid.X, mid.Y + s * 1.1), (mid.X - s, mid.Y + s * 0.15)));
                }
                break;
        }
    }

    private static void DrawSwords(DrawingContext dc, Point mid, double size, Brush fill)
    {
        double k = size / 100;
        dc.PushTransform(new MatrixTransform(k, 0, 0, k, mid.X - size / 2, mid.Y - size / 2));
        dc.DrawGeometry(fill, DoodlePart.RoundPen(CardStuff.Edge, 1.1 / k), CardStuff.Swords);
        dc.Pop();
    }

    /// <summary>A hexagon with a point at the left and right and a flat top and bottom, <paramref name="rx"/> wide and <paramref name="ry"/> high from the middle.</summary>
    private static Geometry Hexagon(Point mid, double rx, double ry) => CardStuff.Shape(true,
        (mid.X - rx, mid.Y), (mid.X - rx * 0.5, mid.Y - ry), (mid.X + rx * 0.5, mid.Y - ry),
        (mid.X + rx, mid.Y), (mid.X + rx * 0.5, mid.Y + ry), (mid.X - rx * 0.5, mid.Y + ry));
}

/// <summary>The place of a card that is not there, in the new look: a dashed line on the ground.</summary>
internal sealed class EmptyPlace : FrameworkElement
{
    protected override void OnRender(DrawingContext dc) => Draw(dc, ActualWidth, ActualHeight);

    internal static void Draw(DrawingContext dc, double w, double h)
    {
        if (w < 12 || h < 12) return;
        var pen = new Pen(Theme.Brush("#c0fff6d6"), 4.5) { DashStyle = new DashStyle(new[] { 3.4, 2.4 }, 0), DashCap = PenLineCap.Round };
        dc.DrawRoundedRectangle(Theme.Brush("#471e0e32"), pen, new Rect(4, 4, w - 8, h - 8), 13, 13);
    }
}

/// <summary>Something small the new look draws round its middle.</summary>
internal sealed class LookSpot(Action<IBoard, double, double> draw) : FrameworkElement
{
    protected override void OnRender(DrawingContext dc) => draw(new LookBoard(dc, this), ActualWidth / 2, ActualHeight / 2);
}

/// <summary>The main deck, face down: a pile that gets thinner, with the number of cards left on it. An empty one is only an outline.</summary>
internal sealed class DeckPile : Grid
{
    private const double Step = 3;
    private const int MostLayers = 5;
    private static Drawing? _back;

    private readonly CardSign _left = new(CardSignKind.Ring, 54, 54, 25)
    {
        HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom,
        Margin = new Thickness((CardControl.CardWidth - 54) / 2, 0, 0, 18),
    };

    public DeckPile()
    {
        Width = CardControl.CardWidth + (MostLayers - 1) * Step;
        Height = CardControl.CardHeight;
        _left.Paint(CardSignKind.Ring, Theme.Brush("#2b2238"));
        _left.Look = (on, x, y) => { if (Cards > 0) CardLook.Count(on, x, y, _left.Number); };
        Children.Add(_left);
    }

    internal int Cards { get; private set; }

    public void Show(int cards)
    {
        Cards = cards;
        _left.Say(cards.ToString(CultureInfo.InvariantCulture));
        InvalidateVisual();
    }

    /// <summary>One card to look at for every twelve in the deck.</summary>
    internal static int Layers(int cards) => cards <= 0 ? 0 : Math.Min(MostLayers, 1 + (cards - 1) / 12);

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));     // the whole place shows the tooltip
        int layers = Layers(Cards);
        const double w = CardControl.CardWidth, h = CardControl.CardHeight;
        if (NewLook.On)
        {
            if (layers == 0) EmptyPlace.Draw(dc, w, h);
            else CardLook.Deck(new LookBoard(dc, this), layers, Step);
            return;
        }
        if (layers == 0)
        {
            dc.DrawRoundedRectangle(null, new Pen(Theme.Brush("#3b7173"), 4), new Rect(2, 2, w - 4, h - 4), 8, 8);
            return;
        }
        // The lower cards stick out to the right.
        for (int i = layers - 1; i >= 1; i--)
            dc.DrawRoundedRectangle(Theme.Brush(i % 2 == 0 ? "#d9c79c" : "#b9a473"), DoodlePart.RoundPen(CardStuff.Edge, 1.2),
                new Rect(i * Step + 0.6, i * 1.5 + 0.6, w - 1.2, h - i * 3 - 1.2), 9, 9);
        dc.DrawDrawing(_back ??= Back(w, h));
    }

    /// <summary>The back of every card: a night-blue field, a swirl, a star with a grin, and the seven schools round it.</summary>
    private static Drawing Back(double w, double h)
    {
        var g = new DrawingGroup();
        using (var dc = g.Open())
        {
            dc.DrawRoundedRectangle(CardStuff.Painted("#7a4a24"), DoodlePart.RoundPen(CardStuff.Edge, 1.6), new Rect(0.8, 0.8, w - 1.6, h - 1.6), 9, 9);
            dc.DrawRoundedRectangle(null, DoodlePart.RoundPen("#e2b64a", 2), new Rect(6, 6, w - 12, h - 12), 6, 6);
            var field = new Rect(12, 12, w - 24, h - 24);
            dc.DrawRoundedRectangle(CardStuff.Painted("#2c2a5e"), DoodlePart.RoundPen(CardStuff.Edge, 1.8), field, 5, 5);

            var mid = new Point(w / 2, h / 2 - 26);
            dc.PushClip(new RectangleGeometry(field, 5, 5));
            dc.DrawGeometry(null, DoodlePart.RoundPen("#3d3a7c", 9), CardStuff.Spiral(mid, 8, 200, 6));
            dc.Pop();

            for (int i = 0; i < Palette.SchoolOrder.Count; i++)
            {
                double a = -Math.PI / 2 + i * 2 * Math.PI / Palette.SchoolOrder.Count;
                var at = new Point(mid.X + 56 * Math.Cos(a), mid.Y + 60 * Math.Sin(a));
                dc.DrawEllipse(Theme.Brush(CardStuff.StoneLight), DoodlePart.RoundPen(CardStuff.Edge, 1.4), at, 10, 10);
                dc.DrawEllipse(Theme.Brush(Palette.SchoolColour(Palette.SchoolOrder[i])), null, at, 7, 7);
            }

            var star = Enumerable.Range(0, 10).Select(i =>
            {
                double a = -Math.PI / 2 + i * Math.PI / 5, r = i % 2 == 0 ? 38 : 19;
                return (mid.X + r * Math.Cos(a), mid.Y + r * Math.Sin(a));
            }).ToArray();
            dc.DrawGeometry(null, DoodlePart.RoundPen(DoodlePart.Halo, 7), CardStuff.Shape(true, star));
            dc.DrawGeometry(Theme.Brush("#f2c14b"), DoodlePart.RoundPen(DoodlePart.Ink, 2.4), CardStuff.Shape(true, star));
            dc.DrawEllipse(Theme.Brush(DoodlePart.Ink), null, new Point(mid.X - 6.5, mid.Y - 4), 2.2, 2.8);
            dc.DrawEllipse(Theme.Brush(DoodlePart.Ink), null, new Point(mid.X + 6.5, mid.Y - 4), 2.2, 2.8);
            dc.DrawGeometry(null, DoodlePart.RoundPen(DoodlePart.Ink, 2),
                Geometry.Parse(FormattableString.Invariant($"M{mid.X - 8} {mid.Y + 4} Q{mid.X + 1} {mid.Y + 13} {mid.X + 9} {mid.Y + 3}")));
        }
        g.Freeze();
        return g;
    }
}
