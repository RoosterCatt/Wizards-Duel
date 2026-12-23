using ArcanaDuel.Art;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Play;
using ArcanaDuel.Render.Draw2D;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// The player's own health, bottom left, in a crystal ball: the Gl2D twin of the WPF <c>HealthBall</c>. Red and as full as they are healthy, with the number on
/// it, the pips round the top. The ball lives: it has a face that looks as the player feels (a grin, a smile, a worry, crosses when it is empty), it cracks below a
/// quarter of the health and it stands in a pair of yellow slippers. There is no second ball: the mana is a number on the plate.
/// <para>What differs from WPF, for want of a geometry clip and a wobbling circle: the glass is a true circle (WPF's wobbles by 0.4 percent, a quarter of a pixel),
/// and the liquid is cut to the circle by working out where the wave meets it, not clipped; the two waves are kept by their (rounded) level, size and phase so that the
/// toolkit cuts each one out once, which makes the slosh step through 64 phases of a turn.</para>
/// The sound of the cracking is not played here: <see cref="Cracked"/> is raised and the screen plays it.
/// </summary>
public sealed class HealthBall : Element
{
    /// <summary>The frame everything is drawn in.</summary>
    public const double FrameWidth = 200, FrameHeight = 204;
    private const double R = 68, PipR = 88;
    private static readonly Point C = new(100, 106);
    private const int Places = 7;
    private const int PhaseSteps = 64;

    private readonly BallMotion motion = new();
    private IReadOnlyList<PipMark> pips = Array.Empty<PipMark>();
    private readonly Dictionary<int, double> popped = new();       // when the pip at this place came

    public HealthBall() => IsHitTestVisible = true;

    public BallMotion Motion => motion;
    public IReadOnlyList<PipMark> Pips => pips;

    /// <summary>Raised when what was just shown cracks the glass (not when it is shown at once): the screen plays the sound.</summary>
    public event Action? Cracked;

    /// <param name="atOnce">Nothing slides, shakes or cracks with a noise.</param>
    public void Show(WizardView me, bool atOnce)
    {
        ArgumentNullException.ThrowIfNull(me);
        if (motion.Set(me.Health, me.MaxHealth, atOnce) && !atOnce) Cracked?.Invoke();
        var now = DisplayModels.Pips(me.PlainPips, me.PowerPips, me.SchoolPips, me.ShadowPips);
        if (!atOnce)
            for (int i = 0; i < now.Count; i++)
                if (i >= pips.Count || pips[i] != now[i]) popped[i] = motion.Ms;
        pips = now;
        string words = DisplayModels.Chrome(me, 4).PipWords;
        ToolTip = $"Your health: {me.Health} of {me.MaxHealth}.{(me.Mana is { } mana ? $" Your mana: {mana} of {me.MaxMana}." : "")} Your pips: {(words.Length == 0 ? "none" : words)}.";
    }

    public void Tick(double ms) => motion.Tick(ms);

    protected override Size MeasureOverride(Size available) => new(FrameWidth, FrameHeight);

    public override void OnRender(DrawingContext dc)
    {
        double w = RenderBounds.Width, h = RenderBounds.Height;
        if (w <= 0 || h <= 0) return;
        double k = Math.Min(w / FrameWidth, h / FrameHeight), s = motion.Ms / 1000;
        dc.PushTransform(Matrix2D.Multiply(Matrix2D.Scale((float)k, (float)k), Matrix2D.Translate((float)(RenderBounds.X + (w - FrameWidth * k) / 2), (float)(RenderBounds.Y + h - FrameHeight * k))));

        if (NewLook.On)
        {
            var board = new LookBoard(dc);
            DuelLook.BallFeet(board);
            DuelLook.Ball(board, motion);
            PipRing(dc);
            dc.Pop();
            return;
        }
        DoodleRender.Draw(dc, Stand);
        // Only the ball shakes, its feet stay on the ground.
        double turn = motion.Shake * 7 * Math.Sin(s * 46);
        dc.PushTransform(Matrix2D.Multiply(Matrix2D.Multiply(Matrix2D.Translate((float)-C.X, (float)-(C.Y + R)), Matrix2D.RotateDegrees((float)turn)), Matrix2D.Translate((float)C.X, (float)(C.Y + R))));
        Ball(dc, s);
        dc.Pop();
        PipRing(dc);

        dc.Pop();
    }

    // ---- the ball ----

    private static readonly Brush Back = ChromeKit.Radial("#4a2030", 1, "#1a0a12", 1), Liquid = ChromeKit.Down("#ff5a4a", "#b31622"), Light = ChromeKit.Radial("#ffffff", 0.55, "#ffffff", 0);

    private void Ball(DrawingContext dc, double s)
    {
        ChromeKit.Ring(dc, ChromeKit.RoundPen(GlTheme.Brush(DoodleRender.Halo), 11), C, R, R);
        dc.DrawEllipse(Back, null, C, R, R);

        double level = motion.Level;
        if (level > 0)
        {
            double top = C.Y + R - 2 * R * (0.03 + 0.97 * level), high = 2.4 + 9 * motion.Shake;
            dc.DrawGeometry(GlTheme.Brush("#8c0f1c"), null, Wave(top - 3, high, s * 1.7 + 2));
            dc.DrawGeometry(Liquid, null, Wave(top, high, s * 2.3));
            for (int i = 0; i < 7; i++)
            {
                double t = (s * (0.13 + 0.023 * i) + i * 0.37) % 1, y = C.Y + R - t * (C.Y + R - top);
                double x = C.X + (i * 31 % 100 - 50) + 4 * Math.Sin(s * 2 + i), r = 1.8 + i % 3;
                if (Math.Sqrt((x - C.X) * (x - C.X) + (y - C.Y) * (y - C.Y)) + r < R - 1) ChromeKit.Ring(dc, BubblePen, new Point(x, y), r, r);      // one that would leave the glass is left out
            }
        }
        if (motion.Shine > 0) dc.DrawEllipse(ChromeKit.Clear("#b8ffb0", 0.6 * motion.Shine), null, C, R - 1, R - 1);
        Face(dc, s);
        if (motion.IsCracked || motion.IsEmpty)
        {
            foreach (var crack in Cracks) dc.DrawGeometry(null, CrackDark, crack);
            foreach (var crack in Cracks) dc.DrawGeometry(null, CrackLight, crack);
        }
        dc.DrawEllipse(Light, null, new Point(C.X - 25, C.Y - 34), 26, 17);

        ChromeKit.Ring(dc, ChromeKit.RoundPen(GlTheme.Brush(DoodleRender.Ink), 4), C, R, R);
        dc.DrawGeometry(null, ShinePen, ShineLine);
        Number(dc, motion.Health.ToString(CultureInfo.InvariantCulture));
    }

    private static readonly Pen BubblePen = Faded("#ffd0c8", 0.5, 1.3), ShinePen = Faded("#ffffff", 0.75, 4.5),
        CrackDark = Faded("#2a0a10", 0.85, 3.4), CrackLight = Faded("#ffffff", 0.9, 1.4);
    private static readonly Geometry ShineLine = Geometry.Parse("M 152 82 A 58 58 0 0 1 150 136");
    private static readonly Geometry[] Cracks =
    {
        Geometry.Parse("M 148 60 L 132 74 L 136 86 L 119 96 L 121 108 M 132 74 L 118 70 L 111 78 M 136 86 L 150 94 L 151 106"),
        Geometry.Parse("M 42 128 L 57 124 L 63 134 L 78 133 M 57 124 L 60 112"),
    };

    private static readonly Dictionary<(double, double, int), Geometry> Waves = new();

    /// <summary>The liquid: the part of the circle of the glass below a wavy top, as a polygon (kept by the top, the height of the wave and its phase, each rounded).</summary>
    private static Geometry Wave(double top, double high, double phase)
    {
        double tq = Math.Round(top * 2) / 2, hq = Math.Round(high * 2) / 2;
        int pq = (int)Math.Round(phase / (2 * Math.PI) * PhaseSteps) % PhaseSteps;
        if (pq < 0) pq += PhaseSteps;
        lock (Waves)
        {
            if (Waves.TryGetValue((tq, hq, pq), out var kept)) return kept;
            if (Waves.Count > 400) Waves.Clear();
            double ph = pq * 2 * Math.PI / PhaseSteps;
            var g = new PathGeometry();
            var xs = new List<double>();
            for (double x = -R; x <= R + 0.001; x += 2) xs.Add(x);
            double Bottom(double x) => C.Y + Math.Sqrt(Math.Max(0, R * R - x * x));
            double Rim(double x) => C.Y - Math.Sqrt(Math.Max(0, R * R - x * x));
            double Upper(double x) => Math.Min(Bottom(x), Math.Max(Rim(x), tq + hq * Math.Sin(x / 21 + ph)));
            g.MoveTo(C.X + xs[0], Upper(xs[0]));
            foreach (double x in xs.Skip(1)) g.LineTo(C.X + x, Upper(x));
            for (int i = xs.Count - 1; i >= 0; i--) g.LineTo(C.X + xs[i], Bottom(xs[i]));
            g.Close();
            return Waves[(tq, hq, pq)] = new Geometry(g);
        }
    }

    // ---- it looks as they feel ----

    private static readonly Geometry Grin = Geometry.Parse("M 76 134 C 84 153 116 153 124 134 C 110 139 90 139 76 134 Z"), Smile = Geometry.Parse("M 82 138 C 90 146 110 146 118 138"),
        Worry = Geometry.Parse("M 80 144 C 86 136 92 147 98 141 C 104 135 110 147 120 140"), Gone = Geometry.Parse("M 84 145 C 92 135 108 135 116 145"),
        Crosses = Geometry.Parse("M 72 72 L 86 86 M 86 72 L 72 86 M 114 72 L 128 86 M 128 72 L 114 86"),
        Brows = Geometry.Parse("M 68 68 L 84 62 M 132 68 L 116 62");

    private void Face(DrawingContext dc, double s)
    {
        var pen = CardShapes.RoundPen("#2a0a10", 4);
        if (motion.IsEmpty)
        {
            dc.DrawGeometry(null, CardShapes.RoundPen("#e8c9c0", 4), Crosses);
            dc.DrawGeometry(null, CardShapes.RoundPen("#e8c9c0", 4), Gone);
            return;
        }
        double level = motion.Level;
        bool hurt = motion.Shake > 0.15, blink = s % 4.3 > 4.15;
        double look = level < BallMotion.CrackBelow ? 2.5 * Math.Sin(s * 5) : 2 * Math.Sin(s * 0.7);
        foreach (double x in new[] { 79.0, 121 })
        {
            if (hurt || blink) { CardShapes.Line(dc, pen, new Point(x - 8, 79), new Point(x + 8, 79)); continue; }
            double r = level < BallMotion.CrackBelow ? 11 : 9.5;
            dc.DrawEllipse(GlTheme.Brush("#ffffff"), null, new Point(x, 78), r, r + 1);
            ChromeKit.Ring(dc, CardShapes.RoundPen("#2a0a10", 2.6), new Point(x, 78), r, r + 1);
            dc.DrawEllipse(GlTheme.Brush("#2a0a10"), null, new Point(x + look, 79), 4, 4.6);
        }
        if (level < 0.5) dc.DrawGeometry(null, pen, Brows);
        if (hurt) dc.DrawEllipse(GlTheme.Brush("#2a0a10"), null, new Point(100, 142), 8, 7);
        else if (level > 0.65) dc.DrawGeometry(GlTheme.Brush("#ffffff"), CardShapes.RoundPen("#2a0a10", 3), Grin);
        else dc.DrawGeometry(null, pen, level > 0.4 ? Smile : Worry);
    }

    private static void Number(DrawingContext dc, string number)
    {
        var laid = CardLetters.Lay(number, 41, 0, 1);
        if (laid.Letters.Path.IsEmpty) return;
        double fit = Math.Min(1, 122 / laid.Width);
        dc.PushTransform(new Matrix2D((float)fit, 0, 0, (float)fit, (float)(C.X - laid.Width * fit / 2), (float)(C.Y + 2 - laid.Height * fit / 2)));
        dc.DrawGeometry(null, CardShapes.RoundPen(CardStuff.Edge, 8 / fit), laid.Letters);
        dc.DrawGeometry(GlTheme.Brush(CardStuff.Number), null, laid.Letters);
        dc.Pop();
    }

    // ---- the pips ----

    /// <summary>Where the pip at this place is: seven over the top, the shadow pips below them at the right end.</summary>
    public static Point PipPlace(int i, bool shadow)
    {
        double deg = shadow ? 10 + 18 * i : -90 + (i - (Places - 1) / 2.0) * 23.5;
        return new Point(C.X + PipR * Math.Cos(deg * Math.PI / 180), C.Y + PipR * Math.Sin(deg * Math.PI / 180));
    }

    private void PipRing(DrawingContext dc)
    {
        var seven = pips.Select((p, i) => (p, i)).Where(p => p.p.School != "shadow").ToArray();
        var shadow = pips.Select((p, i) => (p, i)).Where(p => p.p.School == "shadow").ToArray();
        var slot = CardShapes.RoundPen("#c99a2e", 2);
        for (int i = 0; i < Places; i++)
        {
            var at = PipPlace(i, false);
            if (!NewLook.On) ChromeKit.Disc(dc, GlTheme.Brush("#0f2a2b"), slot, at, 8.5, 8.5);
            else if (i >= seven.Length) DuelLook.NoPip(new LookBoard(dc), at.X, at.Y, 9.5);
            if (i < seven.Length) Pip(dc, at, seven[i].p, Grown(seven[i].i));
        }
        for (int i = 0; i < shadow.Length; i++) Pip(dc, PipPlace(i, true), shadow[i].p, Grown(shadow[i].i));
    }

    private double Grown(int i)
    {
        if (!popped.TryGetValue(i, out double since)) return 1;
        double t = (motion.Ms - since) / 450;
        return t >= 1 ? 1 : t < 0.35 ? t / 0.35 * 1.7 : 1.7 - 0.7 * (t - 0.35) / 0.65;
    }

    private static void Pip(DrawingContext dc, Point at, PipMark pip, double grown)
    {
        if (grown <= 0) return;
        dc.PushTransform(Matrix2D.Multiply(Matrix2D.Scale((float)grown, (float)grown), Matrix2D.Translate((float)at.X, (float)at.Y)));
        PipOrb.Draw(dc, new Point(), 9.5, pip);
        dc.Pop();
    }

    // ---- what it stands on ----

    private static readonly IReadOnlyList<DoodlePart> Stand = MakeStand();

    private static IReadOnlyList<DoodlePart> MakeStand()
    {
        var parts = new List<DoodlePart>();
        void Part(string path, string? fill, double width = 3, bool detail = false) =>
            parts.Add(new DoodlePart(Geometry.Parse(path), Matrix2D.Identity, 1, fill, DoodleRender.Ink, width, detail));
        // Slippers with a curl and a bobble, one pointing to each side.
        Part("M 82 178 C 70 176 62 182 50 183 C 38 184 30 178 33 170 C 22 174 22 192 36 196 L 84 198 C 90 192 88 184 82 178 Z", "#ffcf33");
        Part("M 118 178 C 130 176 138 182 150 183 C 162 184 170 178 167 170 C 178 174 178 192 164 196 L 116 198 C 110 192 112 184 118 178 Z", "#ffcf33");
        Part("M 33 166 m -6 0 a 6 6 0 1 0 12 0 a 6 6 0 1 0 -12 0", "#e2574a", 2.4);
        Part("M 167 166 m -6 0 a 6 6 0 1 0 12 0 a 6 6 0 1 0 -12 0", "#e2574a", 2.4);
        Part("M 40 191 L 82 192 M 160 191 L 118 192", null, 2, true);
        // The golden ring the ball sits in.
        Part("M 52 152 C 62 178 138 178 148 152 L 154 166 C 140 192 60 192 46 166 Z", "#e0a92e");
        Part("M 52 166 C 70 184 130 184 148 166", null, 2, true);
        return parts;
    }

    private static Pen Faded(string hex, double a, double width) => new(ChromeKit.Clear(hex, a), width, LineCap.Round, LineJoin.Round);
}
