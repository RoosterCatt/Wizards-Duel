using System.Globalization;
using System.Text;
using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;

namespace ArcanaDuel.App.Logic;

/// <summary>Which shape a cast throws, chosen from what the spell did, so each kind reads differently: a bolt to one enemy, a spread to every enemy, a rise over a healed subject, a settle
/// over a blade/shield/trap/weakness subject, a drain out and back, or a sputtering fizzle.</summary>
internal enum CastShape { Bolt, Spread, Heal, Blade, Shield, Trap, Weakness, Drain, OverTime, Settle, Fizzle }

/// <summary>Where a cast is drawn.</summary>
/// <param name="Middle">The middle of the ring: a card's picture stands on that side of a wizard, so it hides no face.</param>
/// <param name="Targets">Where it lands, and whether it hurts there.</param>
internal readonly record struct SpellStage(CastShape Shape, string Colour, bool Stun, (double X, double Y) Caster, double Middle, IReadOnlyList<(double X, double Y, bool Hit)> Targets);

/// <summary>Draws the card's own picture with its middle there.</summary>
internal delegate void CardPictureAt(double x, double y, double wide, double opacity, bool left, double turn);

/// <summary>Words over a wizard: how large they are, cut out by us or (<see cref="Lines"/>) printed on a sheet of paper.</summary>
internal readonly record struct Said(string Text, double Wide, double High, double Size, IReadOnlyList<string>? Lines);

/// <summary>
/// Spells, numbers and words of a fight in the new look, for both versions (linked into the GL one). When and where something happens is as in the old look; only the painting is new. A painted
/// piece is asked for while the card is still shown, and painted at the size it grows to (<see cref="Placed.Grows"/>), so a cast never waits for it.
/// </summary>
internal static class SpellLook
{
    private const double Launch = .34, Contact = StepTiming.Contact, PopEnd = .72, Rise = .34;
    /// <summary>The places of a cast are at a wizard's head. From there down to the body, and to the feet, in units.</summary>
    private const double Body = .58, Feet = 1.24;
    private const string Gold = "#ffd24a", Heart = "#e8323c", Core = "#fffbe8";

    private static readonly Inked Hurt = new("#ffd84a", "#ff8f2a", "#e8401c", Halo: ArtColours.Halo, Rim: .62), Healed = new("#d8f7a0", "#74d254", "#2f9a3c", Halo: ArtColours.Halo, Rim: .62),
        Silver = new("#fbfcff", "#c9d1ee", "#8f9ccc", Halo: ArtColours.Halo, Rim: .7), Purple = new("#efe6ff", "#b79cf0", "#7a5ac8", Halo: ArtColours.Halo, Rim: .7), Loud = new("#ffb04a", "#f4602a", "#cf2a1c", Halo: ArtColours.Halo, Rim: .7);

    // ---- pieces

    /// <summary>A painted piece at its full size.</summary>
    private readonly record struct Part(string Name, string Colour, double Size)
    {
        public void Ask(IBoard on) => on.Ask(Name, Colour, Size);

        /// <summary>Puts it there, <paramref name="grown"/> of its full size.</summary>
        public void Put(IBoard on, double x, double y, double grown, double turn = 0, double strength = 1)
        {
            if (grown > .02 && strength > .01) on.Piece(Name, Colour, x, y, Size * grown, new Placed(Grows: 1 / grown, Turn: turn, Lighter: 1 - Math.Min(1, strength)));
        }
    }

    private static Part Piece(string what, string colour, double radius) => new("ui/fx/" + what, colour, radius / 100);

    /// <summary>Everything a cast shows, in the order: what is behind the card's picture, the picture, what is before it.</summary>
    /// <param name="t">How far the cast is, 0 to 1.</param>
    /// <param name="vs">How large the circle is against 720 high.</param>
    public static void Draw(IBoard on, in SpellStage s, double t, double vs, CardPictureAt card)
    {
        double unit = Math.Max(78, 72 * vs), share = s.Targets.Count > 2 ? .75 : 1;
        string colour = ArtColours.Fresh(s.Colour);
        var burst = Piece("burst", colour, unit * .95 * share);
        var spark = Piece("spark", colour, unit * .17);
        var heart = Piece("heart", Heart, unit * .2);
        var shine = Piece("spark", Gold, unit * .19);
        var flash = Piece("burst", Gold, unit * .85);
        var glint = Piece("spark", "#9fb4ea", unit * .19);
        var teeth = Piece("teeth", colour, unit * .8);
        var rain = Piece("cloud", ArtColours.Mix(colour, "#6a45b4", .35), unit * .95);
        var puff = Piece("cloud", "#cdc6e4", unit * 1.05);
        if (t < Launch - .06)
        {
            foreach (var part in s.Shape switch
            {
                CastShape.Bolt or CastShape.Spread => new[] { burst, spark },
                CastShape.Drain => new[] { burst, spark, heart },
                CastShape.Heal => new[] { heart },
                CastShape.Blade => new[] { flash, shine },
                CastShape.Shield => new[] { glint },
                CastShape.Trap => new[] { teeth },
                CastShape.Weakness => new[] { rain },
                CastShape.Fizzle => new[] { puff },
                _ => Array.Empty<Part>(),
            }) part.Ask(on);
            if (s.Stun) shine.Ask(on);
            return;
        }

        var at = s.Targets.Count > 0 ? (s.Targets[0].X, s.Targets[0].Y) : s.Caster;
        double grown = Back((t - Launch) / Rise), here = Math.Min(1, Math.Max(0, grown));
        double side = at.X <= s.Middle ? unit * 1.12 : -unit * 1.12;       // the card's picture stands beside the wizard
        double low = unit * Body, feet = at.Y + unit * Feet;
        var wand = (s.Caster.X, Y: s.Caster.Y + low);
        switch (s.Shape)
        {
            case CastShape.Bolt:
            case CastShape.Spread:
            case CastShape.Drain:
                if (s.Shape == CastShape.Spread && t < Contact) Rays(on, wand.X, wand.Y, unit * (.75 + .5 * Smooth((t - Launch) / (Contact - Launch))), 10, 1 - Smooth((t - Launch) / (Contact - Launch)));
                foreach (var target in s.Targets) if (target.Hit) Beam(on, wand, (target.X, target.Y + low), t, vs, unit * share, colour);
                foreach (var target in s.Targets) if (target.Hit) Hit(on, wand, (target.X, target.Y + low), t, vs, unit, share, burst, spark, card);
                if (s.Shape == CastShape.Drain)
                    foreach (var target in s.Targets) if (target.Hit) Back(on, (target.X, target.Y + low), wand, t, vs, unit, heart);
                break;
            case CastShape.Heal:
                foreach (var target in s.Targets)
                {
                    Coil(on, target.X, target.Y + unit * Feet, unit * .72, t, here, "#6fcf3f", "#bdf08a");
                    card(target.X + (target.X <= s.Middle ? unit * 1.12 : -unit * 1.12), target.Y - 6 * vs, unit * grown * 1.7, here, false, 0);
                    for (int i = 0; i < 6; i++)
                    {
                        double up = (t * 1.5 + i * .17) % 1, sway = Math.Sin(i * 2.4 + t * 5) * unit * (.42 + .12 * (i % 3));
                        heart.Put(on, target.X + sway, target.Y + unit * (1.15 - 1.5 * up), here * (.6 + .4 * Roll(i)), Math.Sin(i + t * 7) * 14, Math.Min(1, 3.2 * (1 - up)));
                    }
                }
                break;
            case CastShape.Blade:
                flash.Put(on, at.X + side, at.Y - 6 * vs, grown, 20 * (1 - here));
                card(at.X + side, at.Y - 6 * vs, unit * grown * 1.7, here, false, -58 * (1 - Clamp01((t - Launch) / .28)));
                Around(on, shine, at.X + side, at.Y - 6 * vs, unit * 1.12, 7, here, t);
                break;
            case CastShape.Shield:
                Coil(on, at.X, feet, unit * .72, t, here, "#5a8fe0", "#a9d2ff");
                card(at.X + side, at.Y - unit * .2, unit * .85 * grown * 1.7, here, false, 0);
                Around(on, glint, at.X + side, at.Y - unit * .2, unit * .98, 6, here, t);
                break;
            case CastShape.Trap:
                // It is wide open and snaps shut.
                double open = 1.45 - .45 * Back((t - Launch) / .26);
                teeth.Put(on, at.X, feet, open, 0, Clamp01((t - Launch + .05) / .06));
                if (t > .5) Ticks(on, at.X, feet, unit * (1 + .3 * Smooth((t - .5) / .3)), 1 - Smooth((t - .6) / .3));
                card(at.X + side, at.Y - 4 * vs, unit * .85 * grown * 1.7, here, false, 0);
                break;
            case CastShape.Weakness:
            {
                double y = Math.Max(unit * .55, at.Y - unit * .5) - (1 - grown) * unit * .5;
                Rain(on, at.X, y + unit * .4, unit, t, here);
                rain.Put(on, at.X, y, .6 + .4 * grown, 0, here);
                card(at.X, y, unit * .8 * grown * 1.7, here, false, 0);
                break;
            }
            case CastShape.OverTime:
                Coil(on, at.X, feet, unit * .72, t, here, colour, ArtColours.Mix(colour, "#ffffff", .5));
                card(at.X + side, at.Y - 4 * vs, unit * .85 * grown * 1.7, here, false, 0);
                break;
            case CastShape.Settle:
                Coil(on, at.X, feet, unit * .72, t, here, "#f2b21c", colour);
                Rays(on, at.X + side, at.Y - 4 * vs, unit * .95, 12, here);
                card(at.X + side, at.Y - 4 * vs, unit * .9 * grown * (1 + .04 * Math.Sin(t * 10)) * 1.7, here, false, 0);
                break;
            case CastShape.Fizzle:
            {
                double f = Clamp01((t - .4) / .5), come = Back((t - .36) / .16), shake = Math.Sin(t * 40) * 5 * f * vs;
                double x = s.Caster.X + (s.Caster.X <= s.Middle ? unit * 1.12 : -unit * 1.12) + shake, y = s.Caster.Y - 6 * vs;
                puff.Put(on, x, y, come * (1 - .35 * f), 0, 1.6 * (1 - f));
                if (f < 1) card(x, y - unit * .05, unit * (1 - .55 * f) * 1.35 * Math.Min(1, come), Clamp01(1.3 * (1 - f)) * Clamp01((t - .36) / .1), false, 50 * f);
                break;
            }
        }

        if (s.Stun && t >= Contact)
            foreach (var target in s.Targets)
                for (int i = 0; i < 5; i++)
                {
                    double a = t * 5 + i * Math.PI * .4;
                    shine.Put(on, target.X + Math.Cos(a) * unit * .5, target.Y - unit * .02 + Math.Sin(a) * unit * .16, .8 * Clamp01((t - Contact) / .1), a * 30);
                }
    }

    // ---- a hit

    private static (double X, double Y) On((double X, double Y) a, (double X, double Y) b, double u, double lift) => (a.X + (b.X - a.X) * u, a.Y + (b.Y - a.Y) * u - lift * Math.Sin(Math.PI * u));

    /// <summary>The beam out of the wand: thin where it starts, wide where it lands; after the hit its tail runs into the target.</summary>
    private static void Beam(IBoard on, (double X, double Y) from, (double X, double Y) to, double t, double vs, double unit, string colour)
    {
        double head = Smooth((t - Launch) / (Contact - Launch)), tail = Smooth((t - Contact) / (PopEnd - Contact));
        if (head < .04 || tail > .97) return;
        Beam(on, from, to, tail, head, 56 * vs, unit * .3, colour);
    }

    private static void Beam(IBoard on, (double X, double Y) from, (double X, double Y) to, double tail, double head, double lift, double wide, string colour)
    {
        const int Steps = 14;
        string Ribbon(double share)
        {
            var one = new List<(double X, double Y)>();
            var other = new List<(double X, double Y)>();
            for (int i = 0; i <= Steps; i++)
            {
                double at = (double)i / Steps;
                if (at < tail - 1.0 / Steps || at > head + 1.0 / Steps) continue;
                double u = Math.Clamp(at, tail, head);
                var (x, y) = On(from, to, u, lift);
                var (nx, ny) = On(from, to, u + .01, lift);
                double l = Math.Max(1e-6, Math.Sqrt((nx - x) * (nx - x) + (ny - y) * (ny - y))), ax = -(ny - y) / l, ay = (nx - x) / l;
                double half = wide * share * (.18 + .82 * u) * (u <= tail ? .3 : 1), bend = (Roll(i * 3.1) - .5) * wide * .45 * u;       // the kinks belong to the way, not to the moment
                one.Add((x + ax * (bend + half * (.8 + .35 * Roll(i))), y + ay * (bend + half * (.8 + .35 * Roll(i)))));
                other.Add((x + ax * (bend - half * (.8 + .35 * Roll(i + 40))), y + ay * (bend - half * (.8 + .35 * Roll(i + 40)))));
            }
            other.Reverse();
            var b = new StringBuilder();
            foreach (var (x, y) in one.Concat(other)) b.Append(b.Length == 0 ? 'M' : 'L').Append(N(x)).Append(' ').Append(N(y)).Append(' ');
            return b.Append('Z').ToString();
        }
        string whole = Ribbon(1);
        on.Shape(whole, ArtColours.Halo, ArtColours.Halo, 10);
        on.Shape(whole, colour, ArtColours.WildInk, 4);
        on.Shape(Ribbon(.62), ArtColours.Mix(colour, "#ffffff", .55));
        on.Shape(Ribbon(.28), Core);
    }

    /// <summary>The card's picture hops along the beam, and where it lands it bursts.</summary>
    private static void Hit(IBoard on, (double X, double Y) from, (double X, double Y) to, double t, double vs, double unit, double share, Part burst, Part spark, CardPictureAt card)
    {
        double f = Smooth((t - Launch) / (Contact - Launch));
        if (f < 1)
        {
            var (x, y) = On(from, to, f, 56 * vs);
            card(x, y - Math.Abs(Math.Sin(f * 3 * Math.PI)) * 14 * vs, unit * 1.9 * share, 1, to.X < from.X, Math.Cos(f * 3 * Math.PI) * 9);
        }
        if (t < Contact) return;
        double pop = Back((t - Contact) / .1), gone = Smooth((t - .8) / .14), fly = 1 - Math.Pow(1 - Clamp01((t - Contact) / .3), 3);
        burst.Put(on, to.X, to.Y, pop * (1 + .06 * Math.Sin(t * 30)) * (1 - .3 * gone), 0, 1 - gone);
        for (int i = 0; i < 7; i++)
        {
            double a = i * 2 * Math.PI / 7 + Roll(i) * .7, r = unit * share * (.5 + (.55 + .5 * Roll(i + 5)) * fly);
            spark.Put(on, to.X + Math.Cos(a) * r, to.Y + Math.Sin(a) * r, .6 + .4 * Roll(i + 2), i * 40 + 60 * fly, 1 - gone);
        }
    }

    /// <summary>What a drain brings back: a pink beam with hearts on it.</summary>
    private static void Back(IBoard on, (double X, double Y) from, (double X, double Y) to, double t, double vs, double unit, Part heart)
    {
        double head = Smooth((t - .62) / .16), tail = Smooth((t - .78) / .18);
        if (head < .04 || tail > .97) return;
        Beam(on, from, to, tail, head, 84 * vs, unit * .2, "#e8658c");
        for (int i = 0; i < 4; i++)
        {
            double u = Smooth((t - .62 - i * .03) / .24);
            if (u is <= 0 or >= 1) continue;
            var (x, y) = On(from, to, u, 84 * vs);
            heart.Put(on, x, y, .9, Math.Sin(i * 2 + t * 9) * 16);
        }
    }

    // ---- round a wizard

    internal const string Loop = "M82 -17 A100 30 0 1 0 94 10";

    /// <summary>Rings that climb round a wizard, open behind.</summary>
    private static void Coil(IBoard on, double x, double foot, double r, double t, double here, string one, string other)
    {
        const int Rings = 4;
        double step = r * .5, climb = t * 3 % 1;
        for (int i = 0; i < Rings; i++)
        {
            double up = i + climb, strength = here * Clamp01(up * 1.6) * Clamp01((Rings - up) * .7);
            if (strength <= .02) continue;
            on.Push(x, foot - up * step, r / 100 * (.75 + .25 * here), 0, strength);
            on.Shape(Loop, null, ArtColours.WildInk, 15);
            on.Shape(Loop, null, (i + (int)(t * 3)) % 2 == 0 ? one : other, 8);
            on.Pop();
        }
    }

    private static readonly Dictionary<int, string> RayPaths = new();

    /// <summary>Short gold strokes all round something that shines.</summary>
    private static void Rays(IBoard on, double x, double y, double r, int count, double strength)
    {
        if (strength <= .02) return;
        string path;
        lock (RayPaths)
            if (!RayPaths.TryGetValue(count, out path!))
            {
                var b = new StringBuilder();
                for (int i = 0; i < count; i++)
                {
                    double a = (i + .5) * 2 * Math.PI / count, near = 82 + 6 * Roll(i), far = 100 + 14 * Roll(i + 3);
                    b.Append(CultureInfo.InvariantCulture, $"M{N(Math.Cos(a) * near)} {N(Math.Sin(a) * near)} L{N(Math.Cos(a) * far)} {N(Math.Sin(a) * far)} ");
                }
                RayPaths[count] = path = b.ToString();
            }
        on.Push(x, y, r / 100, 0, strength);
        on.Shape(path, null, ArtColours.WildInk, 12);
        on.Shape(path, null, Gold, 6.5);
        on.Pop();
    }

    /// <summary>Sparks that stand round a card's picture and twinkle.</summary>
    private static void Around(IBoard on, Part spark, double x, double y, double r, int count, double here, double t)
    {
        for (int i = 0; i < count; i++)
        {
            double a = i * 2 * Math.PI / count - .5 + Roll(i) * .4, far = r * (.86 + .28 * Roll(i + 7)) * (.6 + .4 * here);
            spark.Put(on, x + Math.Cos(a) * far, y + Math.Sin(a) * far * .9, here * (.72 + .28 * Math.Sin(t * 16 + i * 2)), i * 25, here);
        }
    }

    /// <summary>Strokes left and right of a trap that has just shut.</summary>
    private static void Ticks(IBoard on, double x, double y, double r, double strength)
    {
        if (strength <= .02) return;
        const string Three = "M84 -30 L104 -50 M96 -8 L122 -14 M92 14 L114 26 M-84 -30 L-104 -50 M-96 -8 L-122 -14 M-92 14 L-114 26";
        on.Push(x, y, r / 100, 0, strength);
        on.Shape(Three, null, ArtColours.Halo, 13);
        on.Shape(Three, null, ArtColours.WildInk, 7);
        on.Pop();
    }

    private static void Rain(IBoard on, double x, double y, double unit, double t, double here)
    {
        for (int i = 0; i < 7; i++)
        {
            double down = (t * 4 + Roll(i)) % 1;
            on.Push(x + (i - 3) * unit * .21, y + down * unit * .95, unit / 100, 0, here * Clamp01(3 * (1 - down)));
            on.Shape("M3 -13 L-3 13", null, ArtColours.WildInk, 9);
            on.Shape("M3 -13 L-3 13", null, "#a884ee", 4.5);
            on.Pop();
        }
    }

    // ---- numbers and words

    private static double High(double vs) => Math.Max(48, 42 * vs) * .86;

    /// <summary>Asks for what a critical hit shows behind its number.</summary>
    public static void AskCritical(IBoard on, double vs) => Behind(vs).Ask(on);

    private static Part Behind(double vs) => Piece("blast", "#f0402c", Math.Max(78, 72 * vs) * .95);

    /// <summary>The number of a cast with its middle there.</summary>
    /// <param name="pop">0 to 1 (and a little past it): how far it has popped up.</param>
    public static void Number(IBoard on, double x, double y, string text, bool heal, bool blocked, bool critical, double pop, double vs)
    {
        if (pop <= .02) return;
        text = text.Replace('−', '-');
        double size = High(vs), wide = on.Wide(text, size);
        size *= Math.Min(1, Math.Max(150, 176 * vs) / wide);
        if (critical) Behind(vs).Put(on, x, y - 6 * vs, pop, 0, pop * 1.4);
        on.Push(x, y, 1, 0, Math.Min(1, pop * 1.4));
        double k = .3 + .7 * pop;
        on.Words(text, 0, -size * k / 2, size * k, heal ? Healed : blocked ? Silver : Hurt);
        on.Pop();
    }

    /// <summary>A word over a number.</summary>
    /// <param name="place">0 = right over it, 1 = over that.</param>
    public static void Word(IBoard on, double x, double y, string text, int place, double pop, double vs)
    {
        if (pop <= .02) return;
        double size = 19 * vs;
        on.Push(x, y - High(vs) / 2 - (24 + place * 27) * vs, 1, 0, Math.Min(1, pop * 1.4));
        on.Words(text, 0, -size / 2, size, InkOf(text, null));
        on.Pop();
    }

    /// <summary>The word of a spell that came to nothing, rising from there.</summary>
    public static void Rising(IBoard on, double x, double y, string text, double t, double vs)
    {
        double f = Clamp01((t - .5) / .5), size = 30 * vs;
        on.Push(x, y - (10 + f * 34) * vs, 1, 0, Math.Min(1, (.3 + 3 * f) * (1 - f * .3)));
        on.Words(text, 0, -size / 2, size, Silver);
        on.Pop();
    }

    private static Inked InkOf(string text, string? colour) => text switch
    {
        _ when text.StartsWith('-') => Hurt,
        _ when text.StartsWith('+') => Healed,
        "Cheat!" or "Mine now!" => Loud,
        "Blocked" or "Defeated" => Silver,
        "Stunned!" => Purple,
        _ when text.StartsWith("Pact", StringComparison.Ordinal) => Purple,
        _ when colour is null || colour == Palette.Muted => Inked.Title,
        _ => new(ArtColours.Mix(ArtColours.Fresh(colour), "#ffffff", .3), ArtColours.Mix(ArtColours.Fresh(colour), "#ffffff", .65), ArtColours.Fresh(colour), Halo: ArtColours.Halo),
    };

    /// <summary>From line to line of words to be read, in letter sizes: tight, so that three of them fit above each other in the smallest window.</summary>
    private const double SayPitch = 1.2;

    /// <summary>How words over a wizard are shown: short ones are cut out, what somebody says (or a name we have no letters for) is printed on paper.</summary>
    /// <param name="lasts">Above 0: they are there to be read.</param>
    /// <param name="most">How wide a line on paper may be.</param>
    public static Said Say(IBoard on, string text, double size, double lasts, double most)
    {
        text = text.Replace('−', '-');
        if (Letters.CanWrite(text) && (lasts <= 0 || text.Length <= 12))
        {
            double high = char.IsAsciiDigit(text.Length > 1 ? text[1] : ' ') ? size * .95 : size * 1.2;
            return new(text, on.Wide(text, high) + high * .9, high * 1.9, high, null);
        }
        var lines = new List<string>();
        foreach (string word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            if (lines.Count > 0 && on.TextWide(lines[^1] + " " + word, size) <= most) lines[^1] += " " + word;
            else lines.Add(word);
        return new(text, (lines.Count == 0 ? 0 : lines.Max(l => on.TextWide(l, size))) + 30, lines.Count * size * SayPitch + 15, size, lines);
    }

    /// <summary>Draws them with their corner at 0 0.</summary>
    public static void Say(IBoard on, in Said said, string colour)
    {
        if (said.Lines is not { } lines)
        {
            on.Words(said.Text, said.Wide / 2, said.High * .24, said.Size, InkOf(said.Text, colour));
            return;
        }
        PaperLook.Sheet(on, 3, 3, said.Wide - 9, said.High - 9, new SheetOf(PaperLook.Pale, Ink: 2.6, Edge: ArtColours.Fresh(colour), Lift: 4));
        for (int i = 0; i < lines.Count; i++) on.Text(lines[i], said.Wide / 2 - 1, 5 + said.Size * (1.02 + i * SayPitch), said.Size, PaperLook.Ink, .5);
    }

    /// <summary>The words of Fast PvP over the ring, their middle at 0 0.</summary>
    public static void Surge(IBoard on, string words, double high, double small)
    {
        on.Glow(0, 4, on.Wide(words, high) * .68, high * 1.25, "#140602", .59);
        on.Words(words, 0, -high * .5, high, Inked.Title);
        on.Words("Fast PvP", 0, high * .5 + small * .75, small, Inked.Cream with { Halo = ArtColours.Halo });
    }

    // ---- small things

    private static string N(double v) => Math.Round(v, 1).ToString(CultureInfo.InvariantCulture);

    /// <summary>0 to 1, always the same for the same number.</summary>
    private static double Roll(double s)
    {
        double v = Math.Sin(s * 127.1 + 311.7) * 43758.5453;
        return v - Math.Floor(v);
    }

    private static double Clamp01(double x) => Math.Clamp(x, 0, 1);
    private static double Smooth(double x) { x = Clamp01(x); return x * x * (3 - 2 * x); }

    /// <summary>Runs a little past 1 and settles.</summary>
    private static double Back(double x)
    {
        x = Clamp01(x) - 1;
        return 1 + 2.70158 * x * x * x + 1.70158 * x * x;
    }
}
