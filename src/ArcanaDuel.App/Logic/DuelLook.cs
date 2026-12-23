using System.Globalization;
using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;

namespace ArcanaDuel.App.Logic;

/// <summary>What a place of the ring shows on the floor before it.</summary>
/// <param name="Sign">The sign of the place (<c>sun</c>).</param>
/// <param name="Degrees">Where on the ring it is.</param>
public readonly record struct RingPlace(string Sign, string Colour, double Degrees);

/// <summary>How a plate, a disc or a wizard stands out now.</summary>
public readonly record struct Marked(bool Acting, bool Targetable, bool Picked);

/// <summary>
/// The parts of a duel in the new look, for both versions (linked into the GL one): each draws on an <see cref="IBoard"/> whose 0 0 is the corner of the element that shows it. Only the
/// painting is new: where everything stands, what it says and what a click does is up to the elements.
/// </summary>
internal static class DuelLook
{
    private static string I(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);

    /// <summary>A sign, <paramref name="r"/> from its middle to its edge.</summary>
    public static bool Sign(IBoard on, string name, double x, double y, double r, in Placed how = default) => on.Piece("sign." + name, "#d8432a", x, y, r / 18, how);

    public static bool Place(IBoard on, string sign, string colour, double x, double y, double r, in Placed how = default) => on.Piece("place." + sign, colour, x, y, r / 18, how);

    public static bool Medal(IBoard on, string school, double x, double y, double r, in Placed how = default) =>
        on.Piece("ui/medal/" + school, ArtColours.School(school) ?? "#8d7c84", x, y, r / 20, how);

    /// <summary>A school as a medal; any school at all is a question mark.</summary>
    public static bool Mark(IBoard on, string school, double x, double y, double r)
    {
        bool known = ArtColours.School(school) is not null;
        bool drawn = known ? Medal(on, school, x, y, r) : on.Piece("ui/medal/random", "#6a5a86", x, y, r / 20);
        if (drawn && !known) on.Words("?", x, y - r * .55, r * 1.1, Inked.Gold);
        return drawn;
    }

    // ---- the ring

    /// <summary>The sign of a place on the floor before it.</summary>
    public static RingPlace On(SeatSpot spot, string sign, string colour) =>
        new(sign, colour, Math.Atan2(spot.Y - CircleLayout.CentreY, (spot.X - CircleLayout.CentreX) * CircleLayout.RadiusY / CircleLayout.RadiusX) * 180 / Math.PI);

    /// <summary>The ring in a box of this size. False = it is still being painted.</summary>
    public static bool Ring(IBoard on, double w, double h, string felt, bool wide, IEnumerable<RingPlace> places, bool face)
    {
        double cx = w / 2, cy = h / 2, rx = CircleLayout.RadiusX * w, ry = CircleLayout.RadiusY * h;
        double painted = wide ? 600 : 428, k = rx / painted, high = Math.Max(60, Math.Round(ry / k / 20) * 20);
        if (!on.Piece(I($"ui/ring/{painted}/{high}"), felt, cx, cy, k, new Placed(Taller: ry / k / high))) return false;
        double flat = Math.Clamp(ry / rx * 1.25, .4, 1);
        foreach (var p in places)
        {
            double a = p.Degrees * Math.PI / 180;
            Place(on, p.Sign, p.Colour, cx + rx * .565 * Math.Cos(a), cy + ry * .565 * Math.Sin(a), rx * (wide ? .045 : .068), new Placed(Taller: flat, Lighter: .08));
        }
        double star = rx / 390;
        on.Piece("ui/ringstar", "#ffd21a", cx, cy, star, new Placed(Taller: Math.Min(1, ry / rx * 1.06)));
        if (face) on.Piece("ui/ringface", "#ffd21a", cx, cy - ry * .03, star * .8);
        return true;
    }

    /// <summary>What a wizard stands on, with the pips along its near edge.</summary>
    public static bool Disc(IBoard on, double w, double h, string colour, IReadOnlyList<PipMark> pips, in Marked now, bool defeated)
    {
        double cx = w / 2, cy = h / 2, rx = w / 2 - 2, ry = h / 2 - 2, flat = ry / rx * .9;
        if (now.Acting) on.Glow(cx, cy, rx * 1.7, ry * 1.9, "#ffd646", .75);
        else if (now.Targetable || now.Picked) on.Glow(cx, cy, rx * 1.7, ry * 1.9, now.Picked ? "#ffd646" : "#ff4a32", .7);
        if (!on.Piece(now.Acting ? "ui/disc/1" : "ui/disc/0", colour, cx, cy, rx / 62, new Placed(Taller: flat))) return false;
        if (now.Picked) on.Shape(Oval(cx, cy, rx * 1.04, ry), null, "#ffd21a", Math.Clamp(ry * .16, 3, 8));
        else if (now.Targetable) on.Shape(PaperLook.Dashes(cx, cy, rx * 1.05, ry * 1.02, 14), null, "#ff3a2a", Math.Clamp(ry * .15, 3, 7));
        if (defeated) { on.Shape(Oval(cx, cy, rx, ry * .92), "#1e0e3266"); return true; }
        int n = pips.Count;
        double spread = Math.Min(1.3, .34 * n);
        for (int i = 0; i < n; i++)
        {
            double a = Math.PI / 2 + (n == 1 ? 0 : (i / (double)(n - 1) - .5) * 2) * spread;
            Pip(on, cx + rx * .92 * Math.Cos(a), cy + ry * .9 * Math.Sin(a), Math.Max(4.2, ry * .19), pips[i]);
        }
        return true;
    }

    private static string Oval(double x, double y, double rx, double ry) =>
        I($"M{Math.Round(x - rx, 1)} {Math.Round(y, 1)} A{Math.Round(rx, 1)} {Math.Round(ry, 1)} 0 1 0 {Math.Round(x + rx, 1)} {Math.Round(y, 1)} A{Math.Round(rx, 1)} {Math.Round(ry, 1)} 0 1 0 {Math.Round(x - rx, 1)} {Math.Round(y, 1)} Z");

    // ---- pips

    public static void Pip(IBoard on, double x, double y, double r, PipMark pip)
    {
        if (pip.School == "shadow") Sign(on, "shadowpip", x, y, r * 1.1);
        else if (pip.School is { } school) Medal(on, school, x, y, r);
        else if (pip.IsPower) Sign(on, "powerpip", x, y, r * 1.18);
        else Sign(on, "pip", x, y, r);
    }

    /// <summary>A place where no pip is.</summary>
    public static void NoPip(IBoard on, double x, double y, double r) => PaperLook.Disc(on, x, y, r * .74, "#2a123038", "#2a12308c", 2);

    // ---- a plate

    private const double PlateHigh = 74, PaperHigh = 62, PaperLeft = 50, TextLeft = 61;

    /// <summary>The colours of a plate that stands out: its paper and the light round it.</summary>
    private static (string Paper, string? Light, string? Edge, double Ink) Stands(in Marked now, bool down) =>
        now.Picked ? ("#ffdf52", "#ffd646", "#ffe14a", 4) : now.Targetable ? ("#ffd8c0", "#ff5a3c", null, 4) : now.Acting ? ("#fff0a0", "#ffdc5a", null, 4) : (down ? "#cfc4cc" : "#fff0cc", null, null, 2.8);

    /// <summary>Name, health, mana and pips of somebody, in a box <paramref name="w"/> wide and <paramref name="high"/> high (74, more for a name of several lines).</summary>
    /// <param name="note">What stands beside the health: what a minion has left to do.</param>
    /// <returns>How many letters high the numbers are, for the tests.</returns>
    public static double Plate(IBoard on, double w, double high, WizardChrome who, IReadOnlyList<string> name, string note, string sign, string signColour, in Marked now)
    {
        bool ours = who.Seat.Team == 0;
        double extra = high - PlateHigh, paper = PaperHigh + extra, top = ours ? 1 : 11, right = w - 4, middle = top + paper / 2;
        var (colour, light, edge, ink) = Stands(now, who.IsDefeated);
        if (light is not null) on.Glow(w * .55, middle, w * .62, paper * 1.15, light, .8);
        PaperLook.Sheet(on, PaperLeft, top, right - PaperLeft, paper, new SheetOf(colour, ink, who.Seat.Position * 3 + who.Seat.Team, Edge: edge, Lift: 4, Round: 4));
        Trim(on, PaperLeft, top, right - PaperLeft, paper, who);

        double room = right - 7 - TextLeft, down = ours ? 0 : 2.5;
        // The name, on one line or on several, and under it the health with its bar at the foot of the paper.
        var nameInk = new Inked("#3a1a4a", Edge: "#fff6e0");
        if (name.Count == 1)
        {
            double size = Math.Min(16, 16 * room / Math.Max(1, on.Wide(name[0], 16)));
            on.Words(name[0], TextLeft, top + 6 + down + (16 - size) / 2, size, nameInk, 0);
        }
        else
            for (int i = 0; i < name.Count; i++) on.Words(name[i], TextLeft, top + 5 + down + i * 12, Math.Min(9.6, 9.6 * room / Math.Max(1, on.Wide(name[i], 9.6))), nameInk, 0);

        double foot = top + paper - (ours ? 7.6 : 5), bar = 11, line = foot - bar - 3.4;
        PaperLook.Bar(on, TextLeft, foot - bar, room, bar, who.HealthFraction, who.HealthFraction > .35 ? "#e0392c" : "#ff8a1c");
        double said = Numbers(on, TextLeft, line, room, 13, who.HealthText, who.ManaText, note, colour);

        on.Piece("ui/diamond", signColour, 28, middle, .68);
        Place(on, sign, ArtColours.Mix(signColour, "#ffffff", .3), 28, middle, 13.4);
        Medal(on, who.SchoolId, 13.5, ours ? middle + 19 : middle - 19, 12.6);

        const double r = 8.4;
        double y = ours ? top + paper - .5 : top, apart = Math.Min(17.6, (right - TextLeft - 2 * r) / Math.Max(1, who.Pips.Count - 1));
        for (int i = 0; i < who.Pips.Count; i++) Pip(on, TextLeft + r + i * apart, y, r, who.Pips[i]);
        return said;
    }

    /// <summary>Health in red on the left, mana in blue on the right, a note between them or after them. When they need more room than there is, first the most of the mana goes, then all get smaller.</summary>
    private static double Numbers(IBoard on, double x, double y, double room, double size, string health, string mana, string note, string paper)
    {
        double noteWide = note.Length > 0 ? on.TextWide(note, size * .8) + 9 : 0, gap = 6;
        double Need(string m) => on.TextWide(health, size) + (m.Length > 0 ? on.TextWide(m, size) + gap : 0) + (noteWide > 0 ? noteWide + gap : 0);
        if (mana.Contains('/') && Need(mana) > room / .86) mana = mana.Split('/')[0];
        double k = Math.Min(1, room / Need(mana));
        double z = Math.Floor(size * k * 4) / 4;
        on.Text(health, x, y, z, "#b81f1a");
        double end = x + room;
        if (mana.Length > 0) on.Text(mana, end, y, z, "#1f5ab8", 1);
        if (noteWide > 0)
        {
            double wide = noteWide * k, from = (mana.Length > 0 ? end - on.TextWide(mana, z) - gap * k : end) - wide;
            PaperLook.Box(on, from, y - z * .95, wide, z * 1.25, 3.5, ArtColours.Mix(paper, "#c98a5a", .7), PaperLook.Ink + "a0", 1);
            on.Text(note, from + wide / 2, y - z * .06, z * .8, PaperLook.Ink, .5);
        }
        return z;
    }

    /// <summary>The edge that was earned with a badge, inside the ink of the paper.</summary>
    private static void Trim(IBoard on, double x, double y, double w, double h, WizardChrome who)
    {
        if (who.Trim is not { } trim) return;
        on.Push(x, y);
        string shape = PaperLook.Outline(w, h, who.Seat.Position * 3 + who.Seat.Team, 4);
        on.Shape(shape, null, PaperLook.Ink, 6.4);
        on.Shape(shape, null, trim.Shine ?? trim.Edge, 4.4);
        if (trim.Shine is not null) on.Shape(shape, null, trim.Edge, 2.2);
        on.Pop();
    }

    /// <summary>The plate that lies behind its partner's: only the band at its foot shows, with the health and, for a minion, what it has left to do, for a wizard the pips.</summary>
    public static void Sliver(IBoard on, double w, double high, double band, double reserve, WizardChrome who, string note, in Marked now)
    {
        var (colour, light, edge, ink) = Stands(now, who.IsDefeated);
        if (light is not null) on.Glow(w / 2, high - band / 2, w * .6, band * 1.6, light, .8);
        PaperLook.Sheet(on, 1, 1, w - 3, high - 3, new SheetOf(ArtColours.Mix(colour, "#c98a5a", .86), ink, who.Seat.Position * 3 + who.Seat.Team + 11, Edge: edge, Lift: 3, Round: 4));
        Trim(on, 1, 1, w - 3, high - 3, who);
        double foot = high - 7.5, x = 14, right = w - 6 - reserve;
        bool minion = who.Minion is not null;
        double pips = minion || who.Pips.Count == 0 ? 0 : Math.Min(who.Pips.Count * 13.0, (right - x) * .5);
        Numbers(on, x, foot, right - x - pips - (pips > 0 ? 4 : 0), 12, who.HealthText.Split('/')[0].Trim(), who.ManaText.Split('/')[0].Trim(), minion ? note : "", colour);
        if (pips <= 0) return;
        const double r = 6.4;
        double apart = Math.Min(13, (pips - 2 * r) / Math.Max(1, who.Pips.Count - 1));
        for (int i = 0; i < who.Pips.Count; i++) Pip(on, right - pips + r + i * apart, foot - 4.4, r, who.Pips[i]);
    }

    // ---- the signs round a wizard

    /// <summary>One sign, <paramref name="r"/> from its middle to its edge: what it is, the schools it is for in the corner, gold with its number when a treasure card brought it.</summary>
    public static bool ArenaSign(IBoard on, ArenaSign sign, double x, double y, double r)
    {
        double s = r * .8;
        if (sign.IsTreasure) on.Glow(x, y, r * 1.7, r * 1.7, "#ffd63c", .85);
        if (sign.IsProtected) on.Glow(x, y, r * 1.75, r * 1.75, "#4ad8ff", .95);
        string name = NameOf(sign);
        if (!(name.StartsWith("icon.", StringComparison.Ordinal) ? on.Piece(name, "#d8432a", x, y, s / 15.5) : Sign(on, name, x, y, s))) return false;
        // What a shield or a trap is about when that is no school: healing, hits over time.
        if (Extra(sign) is { } what) Sign(on, what, x + s * .62, y - s * .5, s * .52);
        var schools = sign.Schools.Where(Palette.IsKnownSchool).ToArray();
        if (sign.Frame == SignFrame.Coin && sign.Sign is "hot" or "pact" or "ghost") schools = Array.Empty<string>();       // the sign says it
        double small = s * (schools.Length > 3 ? .34 : schools.Length > 1 ? .44 : .54);
        for (int i = 0; i < schools.Length; i++)
        {
            // One stands in the lower right corner, several along the foot.
            double at = schools.Length == 1 ? .64 : (i - (schools.Length - 1) / 2.0) * Math.Min(1.05, 2.2 / schools.Length);
            Medal(on, schools[i], x + s * at, y + s * (schools.Length == 1 ? .56 : .72), small);
        }
        if (sign.Number.Length > 0)
        {
            double size = Math.Min(r * .5, r * .5 * r * 2.1 / Math.Max(1, on.Wide(sign.Number, r * .5)));
            on.Words(sign.Number, x, y - s - size * .45, size, Inked.Title);
        }
        return true;
    }

    private static string NameOf(ArenaSign sign) => sign.Frame switch
    {
        SignFrame.Blade => "blade",
        SignFrame.BrokenBlade => "weakness",
        SignFrame.Prism => "icon.prism",
        SignFrame.Bubble => "absorb",
        SignFrame.Flame => sign.Sign ?? "dot",
        SignFrame.Shield => sign.Sign is "stunblock" or "block" or "ally" ? sign.Sign : "ward",
        SignFrame.Spikes => "trap",
        _ => sign.Sign ?? "charm",
    };

    private static string? Extra(ArenaSign sign) => sign.Frame is SignFrame.Shield && sign.Sign is "heal" || sign.Frame is SignFrame.Spikes ? sign.Sign : null;

    // ---- the health ball, in a frame 200 wide and 204 high

    private const double BallX = 100, BallY = 106, BallScale = .7;

    public static bool BallFeet(IBoard on) => on.Piece("ui/ballfeet", "#ffcf3f", BallX, BallY, BallScale);

    /// <summary>The ball itself: as full as they are healthy, with a face that looks as they feel and the number on it.</summary>
    public static bool Ball(IBoard on, BallMotion motion)
    {
        double s = motion.Ms / 1000, level = motion.Level;
        int mood = motion.IsEmpty ? 3 : level > .5 ? 0 : level > .33 ? 1 : 2;
        bool shut = mood != 3 && (motion.Shake > .15 || s % 4.3 > 4.15);
        on.Push(BallX, BallY, BallScale, motion.Shake * 7 * Math.Sin(s * 46));
        PaperLook.Disc(on, 0, 0, 100, ArtColours.Halo, ArtColours.Halo, 13);
        PaperLook.Disc(on, 0, 0, 100, "#4a2450>#1e0c26", ArtColours.WildInk, 5.5);
        if (level > 0)
        {
            double y = Math.Round(100 - 200 * level * .93 - 7, 1);
            if (level >= .97) PaperLook.Disc(on, 0, 0, 93, "#f0463a>#a81430");
            else
            {
                double high = 5 + 8 * motion.Shake;
                on.Shape(Liquid(y - 5, high, s * 1.7 + 2), "#8c0f1c");
                on.Shape(Liquid(y, high, s * 2.3), "#f0463a>#a81430");
            }
            for (int i = 0; i < 6; i++)
            {
                double t = (s * (.13 + .023 * i) + i * .37) % 1, by = 88 - t * (88 - y), side = Math.Sqrt(Math.Max(0, 84 * 84 - by * by));
                double bx = Math.Clamp((i * 47 % 150 - 75) + 5 * Math.Sin(s * 2 + i), -side, side);
                on.Push(Math.Round(bx, 1), Math.Round(by, 1), 1 + i % 3 * .4);
                PaperLook.Disc(on, 0, 0, 3.4, null, "#ffc4b880", 1.8);
                on.Pop();
            }
        }
        if (motion.Shine > 0) PaperLook.Disc(on, 0, 0, 93, "#b8ffb0" + Two(.6 * motion.Shine));
        on.Shape("M52 -66 Q84 -34 78 14 Q92 -36 60 -74 Z", "#ffffff8c");
        bool ready = on.Piece(I($"ui/ballface/{mood}/{(shut ? 1 : 0)}"), "#e0262e", 0, 0);
        if (motion.IsCracked)
            foreach (string crack in Cracks) { on.Shape(crack, null, "#1d0b22d8", 4.6); on.Shape(crack, null, "#ffffffd8", 1.8); }
        string number = motion.Health.ToString(CultureInfo.InvariantCulture);
        double size = Math.Min(50, 50 * 150 / Math.Max(1, on.Wide(number, 50)));
        on.Words(number, 0, -12 + (50 - size) / 2, size, Inked.Title);
        on.Pop();
        return ready;
    }

    private static readonly string[] Cracks = { "M70 -66 L48 -46 L53 -28 L28 -14 L32 4 M48 -46 L26 -52 L16 -40 M53 -28 L72 -17 L74 0", "M-84 32 L-62 26 L-54 40 L-32 38 M-62 26 L-58 8" };

    private static string Two(double strength) => ((int)(255 * Math.Clamp(strength, 0, 1))).ToString("x2", CultureInfo.InvariantCulture);

    /// <summary>What is in the ball up to <paramref name="y"/>, with a wave on it.</summary>
    private static string Liquid(double y, double high, double phase)
    {
        const double r = 93;
        double at = Math.Clamp(y, -r + 1, r - 1), half = Math.Sqrt(r * r - at * at);
        var b = new System.Text.StringBuilder(I($"M{-half:0.#} {at:0.#} "));
        for (int i = 1; i < 16; i++)
        {
            double x = -half + i * half / 8, calm = Math.Min(1, Math.Min(i, 16 - i) / 3.0);
            b.Append(I($"L{x:0.#} {at + high * calm * Math.Sin(x / 26 + phase):0.#} "));
        }
        return b.Append(I($"L{half:0.#} {at:0.#} A{r} {r} 0 {(at < 0 ? 1 : 0)} 1 {-half:0.#} {at:0.#} Z")).ToString();
    }

    // ---- the clock and the words beside it

    /// <summary>The time left to choose, <paramref name="r"/> from the middle to the rim; its bells and feet stick out a sixth more.</summary>
    public static bool Clock(IBoard on, double x, double y, double r, int seconds, double part, bool hurry)
    {
        if (hurry) on.Glow(x, y, r * 2.2, r * 2.2, "#ff5028", .75);
        if (!on.Piece("ui/clock", hurry ? "#ff4a2a" : "#8a1f3a", x, y, r / 50)) return false;
        if (part > 0) on.Shape(PaperLook.Arc(x, y, r * .71, Math.Clamp(part, 0, 1)), null, "#fff48a", r * .12);
        on.Words(seconds.ToString(CultureInfo.InvariantCulture), x, y - r * .4, r * .8, new Inked("#ffffff", null, "#fff0c0"));
        return true;
    }

    // ---- buttons

    /// <summary>A board with a gold rim and words. False = it is still being painted.</summary>
    /// <param name="w">Its whole size; sizes are painted in steps of two.</param>
    public static bool Button(IBoard on, string text, double w, double h, string colour, bool enabled, bool over, bool down, double letters = 0, double x = 0, double y = 0)
    {
        double pw = Math.Max(8, Math.Round((w - 6) / 2) * 2), ph = Math.Max(8, Math.Round((h - 6) / 2) * 2), left = x + (w - pw) / 2, top = y + (h - ph) / 2 + (down ? h * .035 : 0);
        string fill = !enabled ? "#8d7c84" : over ? ArtColours.Mix(colour, "#ff8a5a", .72) : colour;
        if (!on.Piece(I($"ui/button/{pw}/{ph}/{(!enabled ? "#c9b98a" : over ? "#fff0a0" : "#ffcf3f")}"), fill, left, top))
        {
            // The same board without the brush, for the moment it takes to paint.
            PaperLook.Box(on, left, top, pw, ph, 5, enabled ? "#ffcf3f" : "#c9b98a", ArtColours.WildInk, 2);
            PaperLook.Box(on, left + ph * .15, top + ph * .15, pw - ph * .3, ph * .7, 4, fill, ArtColours.WildInk, 1.5);
        }
        double z = letters > 0 ? letters : ph * .5;
        z = Math.Min(z, z * (pw - ph * .5) / Math.Max(1, on.Wide(text, z)));
        on.Words(text, left + pw / 2, top + ph / 2 - z / 2, z, !enabled ? Inked.Grey : over ? new Inked("#ffffff", null, "#fff08a") : Inked.Gold);
        return true;
    }

    /// <summary>How wide the arrow before the first <see cref="Aim"/> is.</summary>
    public const double ArrowWide = 28;

    /// <summary>The sign of the place a chosen spell goes to, on a round piece of paper 24 wide; with an arrow before it.</summary>
    public static void Aim(IBoard on, string sign, string colour, bool arrow)
    {
        double x = arrow ? ArrowWide : 0;
        if (arrow) on.Shape("M4 9 L14 9 L13 4 L24 12 L13 20 L14 15 L4 15 Z", PaperLook.Gold, ArtColours.WildInk, 2);
        PaperLook.Disc(on, x + 12, 12, 11, PaperLook.Paper, ArtColours.WildInk, 2);
        Place(on, sign, colour, x + 12, 12, 8);
    }

    /// <summary>A tab of a page: a flap of coloured paper with a face. The one that is not open sleeps, the open one is awake and grins.</summary>
    public static void Tab(IBoard on, double w, double h, string colour, bool open, bool over)
    {
        if (w < 12 || h < 12) return;
        double top = open ? 1 : over ? 2 : 4, foot = h - 1, r = h * .28;
        string flap = I($"M0 {foot} L4 {top + r} Q6 {top + 1} {r + 8} {top + 1} L{w - r - 8} {top} Q{w - 6} {top + 1} {w - 4} {top + r} L{w} {foot} Z");
        string paint = open ? colour : ArtColours.Mix(colour, "#2a1230", over ? .92 : .8);
        on.Push(3, 3);
        on.Shape(flap, "#1a081c50");
        on.Pop();
        on.Shape(flap, null, ArtColours.Halo, 7);
        on.Shape(flap, $"{ArtColours.Mix(paint, "#fff6c0", .76)}>{ArtColours.Mix(paint, "#3a1050", .84)}", ArtColours.WildInk, 2.6);
        double k = h / 88;
        on.Push(h * .1, top + h * .02, k);
        if (open)
        {
            foreach (var (x, y, d) in new[] { (30.0, 36.0, 14.0), (60, 34, 11) })
            {
                PaperLook.Disc(on, x, y, d, "#fffdf4", ArtColours.WildInk, 3.4);
                PaperLook.Disc(on, x + 2, y + 2, d * .52, "#3a8fcb", ArtColours.WildInk, 2.2);
                PaperLook.Disc(on, x + 2, y + 2, d * .22, ArtColours.WildInk);
            }
            on.Shape("M14 18 L42 25 M50 25 L70 15", null, ArtColours.WildInk, 6);
            on.Shape("M20 58 Q44 64 72 54 Q62 82 42 80 Q24 78 20 58 Z", "#6a0a2a", ArtColours.WildInk, 3.2);
            on.Shape("M23 59 L29 69 L35 60 L41 71 L48 60 L55 69 L60 58 L65 65 L69 55 Q44 63 23 59 Z", "#fffdf4", ArtColours.WildInk, 1.6);
        }
        else
        {
            on.Shape("M18 36 Q31 48 44 36 M52 34 Q62 45 72 34", null, ArtColours.WildInk, 5);
            on.Shape("M38 60 Q46 53 55 60", null, ArtColours.WildInk, 4.4);
        }
        on.Pop();
    }

    /// <summary>The words of a tab.</summary>
    public static Inked OnTab(bool open, bool over) => open ? Inked.Gold : over ? new Inked("#ffffff", null, "#fff08a") : new Inked("#fff6e0");

    /// <summary>The button that brings the plate behind to the front: two arrow heads on a small gold disc.</summary>
    public static void Swap(IBoard on, double x, double y, double r, bool over)
    {
        PaperLook.Disc(on, x, y, r * .93, over ? "#fff0a0" : "#ffcf3f", ArtColours.WildInk, r * .12);
        PaperLook.Disc(on, x, y, r * .68, over ? "#d8432a" : PaperLook.Red, ArtColours.WildInk, r * .08);
        on.Push(x, y + r * .06, r * .06);
        on.Shape("M-5 2 A5 5 0 0 1 5 2", null, "#fff48a", 2.2);
        on.Shape("M-8 1 L-2 1 L-5 5.4 Z M2 1 L8 1 L5 5.4 Z", "#fff48a", "#fff48a", .8);
        on.Pop();
    }

    /// <summary>The colour of a combat button by what it does: as on the picture of a duel.</summary>
    public static string ButtonColour(string text) => text switch
    {
        "Draw" => PaperLook.Blue,
        "Flee" or "Cancel" or "Take back" or "Leave" or "Menu" => PaperLook.Purple,
        "Cast" or "Confirm" => PaperLook.Green,
        _ => PaperLook.Red,
    };
}
