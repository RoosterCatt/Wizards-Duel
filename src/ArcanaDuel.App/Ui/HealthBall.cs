using ArcanaDuel.Art;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Sound;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Sound;

namespace ArcanaDuel.App.Ui;

/// <summary>
/// The player's own health, bottom left, in a crystal ball as in Wizard101: red and as full as they are healthy, with the number on it. The pips go round the top.
/// Ours is a parody, drawn here: the ball lives. It has a face that looks as the player feels, and it stands in a pair of yellow slippers.
/// There is no second ball: the mana is a number on the plate.
/// </summary>
internal sealed class HealthBall : FrameworkElement
{
    /// <summary>The frame everything is drawn in.</summary>
    public const double FrameWidth = 200, FrameHeight = 204;
    private const double R = 68, PipR = 88;
    private static readonly Point C = new(100, 106);
    private const int Places = 7;

    private readonly BallMotion _motion = new();
    private IReadOnlyList<PipMark> _pips = Array.Empty<PipMark>();
    private readonly Dictionary<int, double> _popped = new();       // when the pip at this place came

    public BallMotion Motion => _motion;
    internal IReadOnlyList<PipMark> Pips => _pips;

    /// <param name="atOnce">Nothing slides, shakes or cracks with a noise.</param>
    public void Show(WizardView me, bool atOnce)
    {
        ArgumentNullException.ThrowIfNull(me);
        if (_motion.Set(me.Health, me.MaxHealth, atOnce) && !atOnce) Sounds.Play(Sfx.BallCracks);
        var pips = DisplayModels.Pips(me.PlainPips, me.PowerPips, me.SchoolPips, me.ShadowPips);
        if (!atOnce)
            for (int i = 0; i < pips.Count; i++)
                if (i >= _pips.Count || _pips[i] != pips[i]) _popped[i] = _motion.Ms;
        _pips = pips;
        string words = DisplayModels.Chrome(me, 4).PipWords;
        string tip = $"Your health: {me.Health} of {me.MaxHealth}.{(me.Mana is { } mana ? $" Your mana: {mana} of {me.MaxMana}." : "")} Your pips: {(words.Length == 0 ? "none" : words)}.";
        if (!Equals(ToolTip, tip)) ToolTip = tip;
        InvalidateVisual();
    }

    public void Tick(double ms)
    {
        _motion.Tick(ms);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        double k = Math.Min(w / FrameWidth, h / FrameHeight), s = _motion.Ms / 1000;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));      // the whole of it has the hover
        dc.PushTransform(new TranslateTransform((w - FrameWidth * k) / 2, h - FrameHeight * k));
        dc.PushTransform(new ScaleTransform(k, k));

        if (NewLook.On)
        {
            var board = new LookBoard(dc, this);
            DuelLook.BallFeet(board);
            DuelLook.Ball(board, _motion);
            PipRing(dc);
            dc.Pop();
            dc.Pop();
            return;
        }
        dc.DrawDrawing(Stand);
        // Only the ball shakes, its feet stay on the ground.
        dc.PushTransform(new RotateTransform(_motion.Shake * 7 * Math.Sin(s * 46), C.X, C.Y + R));
        Ball(dc, s);
        dc.Pop();
        PipRing(dc);

        dc.Pop();
        dc.Pop();
    }

    // ---- the ball ----

    private static readonly Geometry Glass = DoodlePart.Wobbly(C, R, R, 3, 0.004);
    private static readonly Brush Back = Radial("#4a2030", "#1a0a12"), Liquid = Down("#ff5a4a", "#b31622"), Light = Radial("#ffffff", "#ffffff", 0.55, 0);

    private void Ball(DrawingContext dc, double s)
    {
        dc.DrawGeometry(null, DoodlePart.RoundPen(DoodlePart.Halo, 11), Glass);
        dc.DrawGeometry(Back, null, Glass);

        dc.PushClip(Glass);
        double level = _motion.Level;
        if (level > 0)
        {
            double top = C.Y + R - 2 * R * (0.03 + 0.97 * level), high = 2.4 + 9 * _motion.Shake;
            dc.DrawGeometry(Theme.Brush("#8c0f1c"), null, Wave(top - 3, high, s * 1.7 + 2));
            dc.DrawGeometry(Liquid, null, Wave(top, high, s * 2.3));
            for (int i = 0; i < 7; i++)
            {
                double t = (s * (0.13 + 0.023 * i) + i * 0.37) % 1, y = C.Y + R - t * (C.Y + R - top);
                double x = C.X + (i * 31 % 100 - 50) + 4 * Math.Sin(s * 2 + i);
                dc.DrawEllipse(null, BubblePen, new Point(x, y), 1.8 + i % 3, 1.8 + i % 3);
            }
        }
        if (_motion.Shine > 0)
        {
            dc.PushOpacity(0.6 * _motion.Shine);
            dc.DrawEllipse(Theme.Brush("#b8ffb0"), null, C, R, R);
            dc.Pop();
        }
        Face(dc, s);
        if (_motion.IsCracked || _motion.IsEmpty)
        {
            foreach (var crack in Cracks) dc.DrawGeometry(null, CrackDark, crack);
            foreach (var crack in Cracks) dc.DrawGeometry(null, CrackLight, crack);
        }
        dc.DrawEllipse(Light, null, new Point(C.X - 25, C.Y - 34), 26, 17);
        dc.Pop();

        dc.DrawGeometry(null, DoodlePart.RoundPen(DoodlePart.Ink, 4), Glass);
        dc.DrawGeometry(null, ShinePen, ShineLine);
        Number(dc, _motion.Health.ToString(CultureInfo.InvariantCulture));
    }

    private static readonly Pen BubblePen = Faded("#ffd0c8", 0.5, 1.3), ShinePen = Faded("#ffffff", 0.75, 4.5),
        CrackDark = Faded("#2a0a10", 0.85, 3.4), CrackLight = Faded("#ffffff", 0.9, 1.4);
    private static readonly Geometry ShineLine = Parse("M 152 82 A 58 58 0 0 1 150 136");
    private static readonly Geometry[] Cracks =
    {
        Parse("M 148 60 L 132 74 L 136 86 L 119 96 L 121 108 M 132 74 L 118 70 L 111 78 M 136 86 L 150 94 L 151 106"),
        Parse("M 42 128 L 57 124 L 63 134 L 78 133 M 57 124 L 60 112"),
    };

    private static Geometry Wave(double top, double high, double phase)
    {
        var g = new StreamGeometry();
        using (var s = g.Open())
        {
            s.BeginFigure(new Point(C.X - R - 4, C.Y + R + 4), true, true);
            for (double x = -R - 4; x <= R + 4; x += 8) s.LineTo(new Point(C.X + x, top + high * Math.Sin(x / 21 + phase)), true, true);
            s.LineTo(new Point(C.X + R + 4, C.Y + R + 4), true, true);
        }
        g.Freeze();
        return g;
    }

    // ---- it looks as they feel ----

    private static readonly Geometry Grin = Parse("M 76 134 C 84 153 116 153 124 134 C 110 139 90 139 76 134 Z"), Smile = Parse("M 82 138 C 90 146 110 146 118 138"),
        Worry = Parse("M 80 144 C 86 136 92 147 98 141 C 104 135 110 147 120 140"), Gone = Parse("M 84 145 C 92 135 108 135 116 145"),
        Crosses = Parse("M 72 72 L 86 86 M 86 72 L 72 86 M 114 72 L 128 86 M 128 72 L 114 86"),
        Brows = Parse("M 68 68 L 84 62 M 132 68 L 116 62");

    private void Face(DrawingContext dc, double s)
    {
        var pen = DoodlePart.RoundPen("#2a0a10", 4);
        if (_motion.IsEmpty)
        {
            dc.DrawGeometry(null, DoodlePart.RoundPen("#e8c9c0", 4), Crosses);
            dc.DrawGeometry(null, DoodlePart.RoundPen("#e8c9c0", 4), Gone);
            return;
        }
        double level = _motion.Level;
        bool hurt = _motion.Shake > 0.15, blink = s % 4.3 > 4.15;
        double look = level < BallMotion.CrackBelow ? 2.5 * Math.Sin(s * 5) : 2 * Math.Sin(s * 0.7);
        foreach (double x in new[] { 79.0, 121 })
        {
            if (hurt || blink) { dc.DrawLine(pen, new Point(x - 8, 79), new Point(x + 8, 79)); continue; }
            double r = level < BallMotion.CrackBelow ? 11 : 9.5;
            dc.DrawEllipse(Brushes.White, DoodlePart.RoundPen("#2a0a10", 2.6), new Point(x, 78), r, r + 1);
            dc.DrawEllipse(Theme.Brush("#2a0a10"), null, new Point(x + look, 79), 4, 4.6);
        }
        if (level < 0.5) dc.DrawGeometry(null, pen, Brows);
        if (hurt) dc.DrawEllipse(Theme.Brush("#2a0a10"), null, new Point(100, 142), 8, 7);
        else if (level > 0.65) dc.DrawGeometry(Brushes.White, DoodlePart.RoundPen("#2a0a10", 3), Grin);
        else dc.DrawGeometry(null, pen, level > 0.4 ? Smile : Worry);
    }

    private string _drawn = "";
    private Geometry? _digits;

    private void Number(DrawingContext dc, string number)
    {
        if (_digits is null || _drawn != number)
        {
            var text = new FormattedText(number, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(Theme.Heading, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), 41, Brushes.Black, 1.0);
            double fit = Math.Min(1, 122 / text.Width);
            _digits = text.BuildGeometry(new Point());
            _digits.Transform = new MatrixTransform(fit, 0, 0, fit, C.X - text.Width * fit / 2, C.Y + 2 - text.Height * fit / 2);
            _digits.Freeze();
            _drawn = number;
        }
        dc.DrawGeometry(null, DoodlePart.RoundPen(CardStuff.Edge, 8), _digits);
        dc.DrawGeometry(Theme.Brush(CardStuff.Number), null, _digits);
    }

    // ---- the pips ----

    /// <summary>Where the pip at this place is: seven over the top, the shadow pips below them at the right end.</summary>
    internal static Point PipPlace(int i, bool shadow)
    {
        double deg = shadow ? 10 + 18 * i : -90 + (i - (Places - 1) / 2.0) * 23.5;
        return new Point(C.X + PipR * Math.Cos(deg * Math.PI / 180), C.Y + PipR * Math.Sin(deg * Math.PI / 180));
    }

    private void PipRing(DrawingContext dc)
    {
        var seven = _pips.Select((p, i) => (p, i)).Where(p => p.p.School != "shadow").ToArray();
        var shadow = _pips.Select((p, i) => (p, i)).Where(p => p.p.School == "shadow").ToArray();
        for (int i = 0; i < Places; i++)
        {
            var at = PipPlace(i, false);
            if (!NewLook.On) dc.DrawEllipse(Theme.Brush("#0f2a2b"), DoodlePart.RoundPen("#c99a2e", 2), at, 8.5, 8.5);
            else if (i >= seven.Length) DuelLook.NoPip(new LookBoard(dc, this), at.X, at.Y, 9.5);
            if (i < seven.Length) Pip(dc, at, seven[i].p, Grown(seven[i].i));
        }
        for (int i = 0; i < shadow.Length; i++) Pip(dc, PipPlace(i, true), shadow[i].p, Grown(shadow[i].i));
    }

    private double Grown(int i)
    {
        if (!_popped.TryGetValue(i, out double since)) return 1;
        double t = (_motion.Ms - since) / 450;
        return t >= 1 ? 1 : t < 0.35 ? t / 0.35 * 1.7 : 1.7 - 0.7 * (t - 0.35) / 0.65;
    }

    private static void Pip(DrawingContext dc, Point at, PipMark pip, double grown)
    {
        if (grown <= 0) return;
        dc.PushTransform(new TranslateTransform(at.X, at.Y));
        dc.PushTransform(new ScaleTransform(grown, grown));
        PipOrb.Draw(dc, new Point(), 9.5, pip);
        dc.Pop();
        dc.Pop();
    }

    // ---- what it stands on ----

    private static readonly Drawing Stand = MakeStand();

    private static Drawing MakeStand()
    {
        var parts = new List<DoodlePart>();
        void Part(string path, string? fill, double width = 3, bool detail = false) => parts.Add(new DoodlePart(Parse(path), fill is null ? null : Theme.Brush(fill), DoodlePart.Ink, width, detail));
        // Slippers with a curl and a bobble, one pointing to each side.
        Part("M 82 178 C 70 176 62 182 50 183 C 38 184 30 178 33 170 C 22 174 22 192 36 196 L 84 198 C 90 192 88 184 82 178 Z", "#ffcf33");
        Part("M 118 178 C 130 176 138 182 150 183 C 162 184 170 178 167 170 C 178 174 178 192 164 196 L 116 198 C 110 192 112 184 118 178 Z", "#ffcf33");
        Part("M 33 166 m -6 0 a 6 6 0 1 0 12 0 a 6 6 0 1 0 -12 0", "#e2574a", 2.4);
        Part("M 167 166 m -6 0 a 6 6 0 1 0 12 0 a 6 6 0 1 0 -12 0", "#e2574a", 2.4);
        Part("M 40 191 L 82 192 M 160 191 L 118 192", null, 2, true);
        // The golden ring the ball sits in.
        Part("M 52 152 C 62 178 138 178 148 152 L 154 166 C 140 192 60 192 46 166 Z", "#e0a92e");
        Part("M 52 166 C 70 184 130 184 148 166", null, 2, true);
        var group = new DrawingGroup();
        using (var dc = group.Open()) DoodlePart.Draw(dc, parts);
        group.Freeze();
        return group;
    }

    // ---- brushes ----

    private static Geometry Parse(string path) { var g = Geometry.Parse(path); g.Freeze(); return g; }

    private static Color Of(string hex, double a = 1) { var c = (Color)ColorConverter.ConvertFromString(hex); return Color.FromArgb((byte)(255 * a), c.R, c.G, c.B); }

    private static Brush Radial(string inside, string outside, double a = 1, double b = 1) { var g = new RadialGradientBrush(Of(inside, a), Of(outside, b)); g.Freeze(); return g; }

    private static Brush Down(string top, string bottom) { var g = new LinearGradientBrush(Of(top), Of(bottom), 90); g.Freeze(); return g; }

    private static Pen Faded(string hex, double a, double width)
    {
        var brush = new SolidColorBrush(Of(hex, a));
        brush.Freeze();
        var pen = new Pen(brush, width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        pen.Freeze();
        return pen;
    }
}
