using System.Collections.Concurrent;
using System.Reflection;
using static ArcanaDuel.Play.Sound.Tape;

namespace ArcanaDuel.Play.Sound;

/// <summary>Everything that makes a noise in a duel.</summary>
public enum Sfx
{
    // pips
    Pip, PowerPip, SchoolPip, ShadowPip, PipTurned,
    // the course of a duel
    DuelStart, RoundStart, YourTurn, Won, Lost, Drawn, Defeated, Revived, MinionCame, MinionLeft,
    // the hand
    CardDealt, CardHover, CardPicked, CardBack, CardThrown, Treasure, Enchanted, Fused, Shuffled, Pass,
    // a spell, for each school: its sign is drawn, it goes wrong, it lands
    Cast, Fizzle, Impact,
    // what it leaves
    Heal, HealTick, Drain, Blade, Weakness, Charm, BadCharm, Shield, Trap, Prism, Absorb, Dispel, Aura, Global, Shadow, Removed, Delayed, Polymorph, Taunt, Pacify, Beguile,
    Stun, StunBlocked, Critical, Blocked, Ouch,
    // the health ball
    BallCracks,
    // buttons
    Click, Hover,
    // the time to choose: a light beep each second while the clock is red (0.8.3, so it comes last)
    ClockBeep,
    // a chat line goes out (user item 17, so it comes last): a soft two-note chime
    ChatSent,
    // career mode (0.8.5): a rest at a totem, a wisp of health is caught, a wizard runs into a duel that goes on, a wisp of mana is caught
    TotemRest, WispCaught, WizardArrived, ManaWispCaught,
    // Monster Lanes: the time is up and it goes on until somebody wins; everybody gets tired and slowly loses health
    Overtime, Tired,
}

/// <summary>One sound: what it is, of which school where there is one for each, and short when the duel runs fast.</summary>
public readonly record struct SoundId(Sfx What, string? School = null, bool Short = false);

/// <summary>
/// All sounds of a duel. The game plays the ones of the folder SoundsDuel (<see cref="UseRecordings"/>): these recipes, played with real recordings and
/// recorded instruments. A sound that has no file there is made from nothing (<see cref="Tape"/>). What Wizard101 gives is how they are built: a wizard draws the
/// sign of the spell in the air, stroke by stroke, with the sound of the school, the sign flares up, and then the spell comes. When it fizzles the sign
/// falls apart. What players wrote about the schools (Wizard101 Central, "How you know when you will fizzle", and the official boards): fire is a blazing
/// flame, ice goes slow and steady and breaks like a window, storm is a lightning bolt, life plays music, myth builds up with something that roars, death
/// whispers and screams, balance ends with a bing.
/// </summary>
public static partial class SoundBook
{
    /// <summary>The schools that have sounds of their own.</summary>
    public static readonly IReadOnlyList<string> Schools = new[] { "fire", "ice", "storm", "myth", "life", "death", "balance", "star", "sun", "moon", "shadow" };

    private static readonly ConcurrentDictionary<SoundId, Clip> Made = new();
    private const string Prefix = "duel-sound/";
    private static Assembly? _recordings;

    /// <summary>From now on the recordings that are built into this program go before the recipes. null = only the recipes.</summary>
    public static void UseRecordings(Assembly? program)
    {
        _recordings = program;
        Made.Clear();
    }

    /// <summary>What the file of a sound is called: <c>Pip</c>, <c>Cast fire</c>, <c>Cast fire fast</c>.</summary>
    public static string FileOf(SoundId id)
    {
        id = Plain(id);
        return $"{id.What}{(id.School is null ? "" : " " + id.School)}{(id.Short ? " fast" : "")}";
    }

    /// <summary>The recording of a sound in a program, null when it has none or it can not be read.</summary>
    public static Clip? Recorded(Assembly program, SoundId id)
    {
        ArgumentNullException.ThrowIfNull(program);
        using var stream = program.GetManifestResourceStream(Prefix + FileOf(id) + ".ogg");
        if (stream is null) return null;
        var all = new byte[stream.Length];
        stream.ReadExactly(all);
        try { return WalkBook.From(Vorbis.Decode(all)); }
        catch (InvalidDataException) { return null; }
    }

    public static bool HasSchools(Sfx what) => what is Sfx.Cast or Sfx.Fizzle or Sfx.Impact;
    private static bool HasShort(Sfx what) => what is Sfx.Cast or Sfx.Fizzle;

    /// <summary>Every sound there is.</summary>
    public static IEnumerable<SoundId> All() => Enum.GetValues<Sfx>().SelectMany(what =>
        (HasSchools(what) ? Schools.ToArray<string?>() : new string?[] { null }).SelectMany(school => HasShort(what)
            ? new[] { new SoundId(what, school), new SoundId(what, school, true) } : new[] { new SoundId(what, school) }));

    /// <summary>The same sound without what makes no difference to it. An unknown school sounds like balance.</summary>
    public static SoundId Plain(SoundId id) => new(id.What,
        !HasSchools(id.What) ? null : Schools.FirstOrDefault(s => string.Equals(s, id.School, StringComparison.OrdinalIgnoreCase)) ?? "balance", id.Short && HasShort(id.What));

    /// <summary>The finished sound. Made the first time it is asked for.</summary>
    public static Clip Get(SoundId id) => Made.GetOrAdd(Plain(id), id => (_recordings is { } program ? Recorded(program, id) : null) ?? Make(id));

    /// <summary>The finished sound if it has been made already.</summary>
    public static Clip? Ready(SoundId id) => Made.GetValueOrDefault(Plain(id));

    /// <summary>Makes all of them, so that none has to be waited for.</summary>
    public static void MakeAll(CancellationToken stop = default)
    {
        foreach (var id in All())
        {
            if (stop.IsCancellationRequested) return;
            Get(id);
        }
    }

    // Notes by their number on a piano (69 = 440).
    private static double N(double key) => 440 * Math.Pow(2, (key - 69) / 12);

    internal static Clip Make(SoundId id) => id.What switch
    {
        Sfx.Cast => Cast(id.School!, id.Short ? 0.42 : 1.2),
        Sfx.Fizzle => Fizzle(id.School!, id.Short ? 0.36 : 0.95),
        Sfx.Impact => Impact(id.School!),
        _ => Other(id.What),
    };

    private static double[] Ns(params int[] keys) => keys.Select(k => N(k)).ToArray();

    /// <summary>Brass opens up as it gets louder.</summary>
    private static Func<double, double> Open(Func<double, double> loud, double to) => u => 220 + to * loud(u);

    // ---- a school's sign is drawn in the air, stroke by stroke ----

    /// <summary>One stroke of the wand. They go up, so that one hears the sign grow.</summary>
    private static void Stroke(Tape t, string school, double at, double s, int i)
    {
        double up = Math.Pow(1.26, i);
        // What all of them have: light that is pulled through the air.
        t.Hiss(at, s, u => (1500 + 2600 * u) * up, 0.22, Swell(0.6), sharp: 5);
        t.Glitter(at + s * 0.1, s * 0.7, 1900 * up, 3900 * up, 0.045, 0.3);
        switch (school)
        {
            case "fire":
                t.Hiss(at, s * 1.2, u => (320 + 1250 * Math.Sin(u * Math.PI)) * up, 1.25, Swell(0.45), sharp: 1);
                t.Hiss(at, s * 1.2, Still(230), 0.8, Swell(0.5), Cut.Low, 1);
                t.Crackle(at, s * 1.2, 55, Still(2300), 0.35, Swell(0.5));
                break;
            case "ice":
                t.Tone(at, s * 1.1, Slide(N(79) * up, N(84) * up), 0.16, Swell(0.5), Wave.Sine, 0.004, 7);
                foreach (int k in new[] { 0, 5, 9 }) t.Bell(at + s * k * 0.07, N(79 + k + 3 * i), 0.9, 0.22, 0.6);
                t.Crackle(at, s, 34, Still(5600), 0.2, Swell(0.6), 9);
                break;
            case "storm":
                t.Tone(at, s, u => (88 + 60 * u) * up, 0.42, u => Swell(0.7)(u) * (0.4 + 0.6 * Math.Abs(Math.Sin(u * 37))), Wave.Saw, 0.05, 31);
                t.Hiss(at, s * 1.1, u => (600 + 2400 * u * u) * up, 0.8, Swell(0.8), sharp: 1.8);
                t.Crackle(at, s, 120, Slide(2400, 6000), 0.45, Swell(0.8), 3);
                break;
            case "myth":
                t.Thud(at, 118 * up, 50, 0.34, 0.95);
                t.Chord(at, s * 1.15, 0.5, Swell(0.6), Still(900), Ns(38 + i, 45 + i));
                t.Pluck(at, N(50 + 3 * i), 0.7, 0.7, 0.6);
                break;
            case "life":
                for (int k = 0; k < 5; k++) t.Pluck(at + s * k * 0.17, N(new[] { 60, 64, 67, 72, 76 }[k] + new[] { 0, 5, 7 }[i % 3]), 1.2, 0.55, 0.4);
                t.Flute(at, s, Still(N(72 + new[] { 0, 5, 7 }[i % 3])), 0.1, Swell(0.5));
                break;
            case "death":       // a whisper that says nothing
                for (int k = 0; k < 4; k++) t.Hiss(at + s * k * 0.22, s * 0.28, Slide(t.Dice(1300, 3200), t.Dice(1300, 3200)), 0.6, Swell(0.4), sharp: 4);
                t.Choir(at, s * 1.2, 0.6, Swell(0.6), Still(0.1), Ns(45 + i, 52 + i));
                break;
            case "balance":
                t.Hiss(at, s * 0.9, Slide(3200 * up, 5200 * up), 0.8, Fade(0.3, 1.3), sharp: 1.3);
                t.Crackle(at, s * 0.9, 220, Still(4200), 0.14, Swell(0.4), 4);
                t.Thud(at, 190, 120, 0.16, 0.6);
                t.Pluck(at, N(57 + 5 * i), 0.8, 0.5, 0.35);
                break;
            case "star":
                t.Glitter(at, s, 1500 * up, 5200 * up, 0.16, 0.6);
                break;
            case "sun":
                t.Chord(at, s * 1.2, 0.5, Swell(0.6), Still(1500), Ns(53 + new[] { 0, 4, 7 }[i % 3], 60 + new[] { 0, 5, 9 }[i % 3]));
                t.Hiss(at, s, Slide(500, 2200), 0.3, Swell(0.6), sharp: 1);
                break;
            case "moon":
                t.Bell(at, N(69 + new[] { 0, 3, 7 }[i % 3]), 1.2, 0.4, 0.3);
                t.Tone(at, s * 1.3, Slide(N(81 - i), N(76 + i)), 0.16, Swell(0.5), Wave.Sine, 0.014, 6);
                break;
            default:            // shadow
                t.Hiss(at, s, Slide(140, 900 * up, 2), 1.3, u => u * u * Math.Min(1, (1 - u) * 12), sharp: 2);
                t.Voice(at, s * 1.1, Slide(N(34 + i), N(31 + i)), u => 0.4 - 0.2 * u, 0.9, Swell(0.7), 0.8, 0.05);
                break;
        }
    }

    /// <summary>The wand, the strokes, and then the finished sign flares up and carries the sound to where the spell lands.</summary>
    private static Clip Cast(string school, double s)
    {
        var t = new Tape(s + 0.5, 7);
        bool slow = s > 0.8;
        int strokes = slow ? 3 : 2;
        double drawn = s * (slow ? 0.62 : 0.55), each = drawn / strokes, rest = s - drawn;
        t.Bell(0, N(93), 0.4, 0.14, 0.4);
        for (int i = 0; i < strokes; i++) Stroke(t, school, i * each, each, i);

        // The flare, the same in every school: glitter that rises, and air.
        t.Glitter(drawn, rest * 0.9, 1700, 5600, 0.09, 0.6);
        t.Whoosh(drawn, rest + 0.12, 350, 2600, 0.35, 0.8);
        Func<double, double> rise = Swell(rest / (rest + 0.35), 1.1);
        switch (school)
        {
            case "fire":
                t.Thud(drawn, 130, 60, 0.3, 0.6);
                t.Hiss(drawn, rest + 0.3, Slide(300, 1900, 1.4), 1.7, rise, sharp: 0.9);
                t.Hiss(drawn, rest + 0.3, u => 200 + 70 * Math.Sin(u * 30), 1.5, rise, Cut.Low, 1);
                t.Crackle(drawn, rest + 0.3, 60, Still(2200), 0.5, rise);
                t.Chord(drawn, rest + 0.3, 0.5, rise, Open(rise, 1500), Ns(38, 50, 57, 62));
                return t.Done(0.2, 0.18);
            case "ice":
                foreach (int key in new[] { 76, 83, 86, 91, 95 }) t.Bell(drawn + (key - 76) * 0.004 * s, N(key), 1.3, 0.34, 0.7);
                t.Hiss(drawn, rest + 0.3, Slide(3500, 8500), 0.4, rise, sharp: 3);
                t.Chord(drawn, rest + 0.35, 0.34, rise, Still(2600), Ns(64, 71, 76, 78));
                return t.Done(0.34, 0.15);
            case "storm":
                t.Hiss(drawn, rest, u => 160 + 160 * u, 1.6, u => u * (0.7 + 0.3 * Math.Sin(u * 21)), Cut.Low, 1.1);
                t.Crackle(drawn, rest, 160, Slide(2600, 7000), 0.6, u => 0.3 + 0.7 * u, 3);
                t.Chord(drawn, rest, 0.35, u => u * Math.Min(1, (1 - u) * 20), Still(1800), Ns(40, 47, 53));
                t.Hiss(s * 0.96, 0.42, Slide(8200, 700, 0.35), 2.4, Fade(0.008, 2.4), sharp: 0.6);
                t.Thud(s * 0.96, 190, 45, 0.4, 1.5);
                return t.Done(0.24, 0.18);
            case "myth":
                t.Boom(drawn, 0.6, 1.1);
                t.Voice(drawn, rest + 0.25, u => 74 * (1 - 0.2 * u) * (1 + 0.07 * Math.Sin(u * 75)), u => 0.3 + 0.6 * u, 1.3, rise, 0.72, 0.06);
                t.Chord(drawn, rest + 0.3, 0.8, rise, Open(rise, 1700), Ns(38, 45, 50, 53, 56));
                return t.Done(0.28, 0.18);
            case "life":
                for (int k = 0; k < 6; k++) t.Pluck(drawn + rest * k * 0.12, N(new[] { 67, 72, 76, 79, 84, 88 }[k]), 1.2, 0.55, 0.45);
                t.Chord(drawn, rest + 0.35, 0.42, rise, Still(2300), Ns(60, 67, 72, 76));
                t.Flute(drawn, rest * 0.5, Still(N(84)), 0.2, Swell(0.5));
                t.Flute(drawn + rest * 0.45, rest * 0.55 + 0.25, u => N(88) * (1 + (u < 0.4 ? 0.03 * Math.Sign(Math.Sin(u * 80)) : 0)), 0.2, Swell(0.5));
                return t.Done(0.32, 0.15);
            case "death":
                t.Choir(drawn, rest + 0.4, 1.5, rise, u => 0.15 + 0.6 * u, Ns(45, 52, 57, 60, 63));
                t.Voice(drawn, rest + 0.3, Slide(N(69), N(76)), u => 0.3 + 0.4 * u, 0.3, rise, 1.15, 0.03);
                t.Bell(drawn, N(33), 1.6, 0.7, 0.8);
                t.Hiss(drawn, rest + 0.35, u => 500 + 300 * Math.Sin(u * 7), 0.6, rise, sharp: 4);
                return t.Done(0.4, 0.17);
            case "balance":
                t.Chord(drawn, rest + 0.3, 0.5, rise, Still(1900), Ns(45, 52, 57, 64));
                t.Hiss(drawn, rest + 0.1, Slide(2200, 5600), 0.8, rise, sharp: 1.4);
                t.Bell(s * 0.92, N(81), 1.4, 1, 0.6);
                t.Bell(s * 0.92, N(69), 1.4, 0.5, 0.5);
                return t.Done(0.28, 0.15);
            case "star":
                t.Chord(drawn, rest + 0.35, 0.34, rise, Still(3000), Ns(68, 75, 80, 84));
                t.Glitter(drawn, rest, 2400, 7000, 0.16, 0.8);
                return t.Done(0.36, 0.14);
            case "sun":
                t.Chord(drawn, rest + 0.35, 1, rise, Open(rise, 3000), Ns(53, 60, 65, 69, 72));
                t.Cymbal(s * 0.95, 0.7, 0.35);
                return t.Done(0.28, 0.16);
            case "moon":
                t.Choir(drawn, rest + 0.4, 0.7, rise, Still(0.3), Ns(69, 72, 76));
                t.Tone(drawn, rest + 0.35, Slide(N(76), N(81)), 0.25, rise, Wave.Sine, 0.014, 6);
                return t.Done(0.4, 0.14);
            default:
                t.Hiss(drawn, rest, Slide(160, 1900, 2), 1.8, u => Math.Pow(u, 2), sharp: 1.6);
                t.Voice(drawn, rest + 0.2, Slide(N(33), N(28)), u => 0.6 - 0.3 * u, 1.5, rise, 0.78, 0.06);
                t.Chord(drawn, rest + 0.3, 0.6, rise, Still(700), Ns(28, 34, 40));
                return t.Done(0.32, 0.18);
        }
    }

    // ---- the spell goes wrong: the sign is begun, flickers and falls apart ----

    private static Clip Fizzle(string school, double s)
    {
        var t = new Tape(s + 0.8, 11);
        bool slow = s > 0.8;
        int strokes = slow ? 2 : 1;
        for (int i = 0; i < strokes; i++) Stroke(t, school, i * s * 0.42, s * 0.42, i);
        double at = slow ? s * 0.86 : s * 0.8;
        switch (school)
        {
            case "fire":        // water on embers
                t.Hiss(at, 0.6, Slide(7500, 2400), 0.9, Fade(0.04, 1.8), sharp: 1);
                break;
            case "ice":         // it breaks like a window
                t.Hiss(at, 0.12, Still(3400), 1.5, Fade(0.02, 2), sharp: 0.7);
                for (int i = 0; i < 18; i++) t.Bell(at + t.Dice(0, 1) * t.Dice(0, 1) * 0.5, t.Dice(2100, 6200), t.Dice(0.08, 0.3), t.Dice(0.12, 0.35), 1.2);
                break;
            case "storm":       // the current dies
                t.Tone(at, 0.45, Slide(120, 38), 0.6, u => Math.Sin(u * 60) > -0.2 + u * 1.2 ? 1 : 0.05, Wave.Saw, 0.04, 23);
                t.Crackle(at, 0.5, 90, Slide(5000, 1500), 0.6, Fade(0.02, 1), 3);
                break;
            case "myth":
                t.Voice(at, 0.6, u => 84 * (1 - 0.4 * u) * (1 + 0.08 * Math.Sin(u * 70)), u => 0.6 - 0.5 * u, 1.2, Fade(0.08, 1.1), 0.72, 0.07);
                break;
            case "life":        // the harp loses the tune
                foreach (int key in new[] { 76, 73, 70, 64, 61 }) t.Pluck(at + (76 - key) * 0.022, N(key) * 0.99, 0.7, 0.6, 0.5);
                break;
            case "death":
                t.Voice(at, 0.7, Slide(N(72), N(57)), u => 0.6 - 0.5 * u, 0.9, Fade(0.1, 1), 1.1, 0.03);
                break;
            case "balance":     // no bing
                t.Hiss(at, 0.6, Slide(4800, 900), 0.9, Fade(0.05, 1.4), sharp: 1.3);
                t.Bell(at, N(62) * 0.97, 0.5, 0.4, 1.3);
                break;
            default:
                t.Tone(at, 0.6, Slide(N(79), N(62)), 0.3, Fade(0.05, 1.2), Wave.Sine, 0.03, 8);
                break;
        }
        // What all of them have: the light rains down, the air goes out, and something dull.
        t.Glitter(at, 0.42, 4600, 900, 0.12, 0.35);
        t.Hiss(at, 0.5, Slide(3800, 260, 0.6), 0.75, Fade(0.03, 1.5), sharp: 1.3);
        t.Chord(at, 0.5, 0.4, Fade(0.04, 1.3), Slide(1600, 300), N(51), N(57) * 0.98);
        t.Thud(at + 0.2, 125, 52, 0.35, 0.6);
        return t.Done(0.22, 0.15);
    }

    // ---- it lands ----

    private static Clip Impact(string school)
    {
        var t = new Tape(1.7, 23);
        switch (school)
        {
            case "fire":        // an explosion, and what burns on
                t.Boom(0, 1.3, 1.9);
                t.Hiss(0, 1.2, Slide(3200, 260, 0.45), 2, Fade(0.008, 2.2), sharp: 0.7);
                t.Hiss(0.1, 1.3, u => 420 + 160 * Math.Sin(u * 40), 0.9, Swell(0.15), sharp: 0.9);
                t.Crackle(0.08, 1.4, 60, Slide(2600, 1200), 0.6, Fade(0.05, 1.2));
                return t.Done(0.24, 0.2);
            case "ice":         // a block of it comes down and shatters
                t.Thud(0, 200, 60, 0.4, 1.7);
                t.Hiss(0, 0.2, Still(4100), 1.6, Fade(0.01, 2), sharp: 0.7);
                t.Crackle(0, 0.5, 130, Slide(2600, 5200), 0.8, Fade(0.02, 1.4), 5);
                for (int i = 0; i < 26; i++) t.Bell(t.Dice(0, 1) * t.Dice(0, 1) * 0.8, t.Dice(1700, 6000), t.Dice(0.15, 0.6), t.Dice(0.12, 0.4));
                t.Hiss(0.05, 1.2, Slide(7000, 3200), 0.25, Fade(0.05, 1.5), sharp: 3);
                return t.Done(0.3, 0.18);
            case "storm":       // the lightning, then the thunder
                t.Hiss(0, 0.2, Slide(10000, 1300), 2.6, Fade(0.005, 1.5), sharp: 0.6);
                t.Crackle(0, 0.3, 220, Slide(7000, 2500), 0.9, Fade(0.01, 1.2), 3);
                t.Boom(0.02, 1.5, 1.7);
                t.Hiss(0.05, 1.6, u => 430 - 320 * u, 2.6, u => Math.Pow(1 - u, 1.5) * (0.55 + 0.45 * Math.Sin(u * 31 + 3 * Math.Sin(u * 13))), Cut.Low, 0.9);
                return t.Done(0.3, 0.2);
            case "myth":        // a big foot
                t.Boom(0, 1.2, 2.2);
                t.Crackle(0.03, 0.9, 80, Slide(950, 340), 1.1, Fade(0.02, 1.4), 4);
                t.Chord(0, 0.9, 1, Fade(0.01, 1.8), Slide(2200, 300), Ns(26, 38, 45, 50));
                return t.Done(0.28, 0.2);
            case "life":        // roots out of the ground, and a chord of the harp
                t.Hiss(0, 0.12, Still(2600), 1.2, Fade(0.02, 2), sharp: 0.8);
                t.Boom(0, 0.7, 1.2);
                t.Crackle(0.02, 0.45, 70, Slide(700, 1700), 0.8, Fade(0.05, 1.3), 5);
                foreach (int key in new[] { 48, 60, 67, 72, 76 }) t.Pluck(0.02 + (key - 48) * 0.002, N(key), 1.5, 0.7, 0.6);
                t.Glitter(0.1, 0.6, 1500, 4200, 0.1, 0.6);
                return t.Done(0.3, 0.18);
            case "death":
                t.Boom(0, 1.4, 1.7);
                t.Choir(0.02, 1.4, 1.6, Fade(0.05, 1.2), u => 0.8 - 0.7 * u, Ns(38, 45, 50, 53));
                t.Voice(0.04, 1.1, Slide(N(74), N(55)), u => 0.8 - 0.7 * u, 0.5, Fade(0.08, 1.2), 1.15, 0.04);
                t.Bell(0, N(33), 1.5, 0.7, 0.8);
                return t.Done(0.4, 0.19);
            case "balance":
                t.Boom(0, 0.9, 1.4);
                t.Hiss(0, 1.0, Slide(5600, 1200), 1.3, Fade(0.01, 1.9), sharp: 1);
                t.Crackle(0.02, 0.9, 260, Slide(5200, 2600), 0.25, Fade(0.02, 1.3), 4);
                t.Bell(0, N(45), 1.6, 0.8, 0.9);
                t.Bell(0, N(57), 1.4, 0.6, 0.8);
                return t.Done(0.3, 0.18);
            case "star":
                t.Boom(0, 0.7, 1);
                t.Glitter(0.01, 0.7, 5600, 1300, 0.28, 0.6);
                t.Chord(0, 1, 0.5, Fade(0.01, 1.6), Still(3000), Ns(68, 75, 80));
                return t.Done(0.36, 0.16);
            case "sun":
                t.Boom(0, 1, 1.4);
                t.Chord(0, 1.2, 1.2, Fade(0.01, 1.8), Slide(4200, 700), Ns(41, 53, 60, 65, 69, 77));
                t.Cymbal(0, 1.3, 0.6);
                return t.Done(0.3, 0.17);
            case "moon":
                t.Boom(0, 0.8, 1);
                t.Choir(0, 1.2, 1, Fade(0.02, 1.4), Still(0.4), Ns(57, 64, 69));
                t.Bell(0, N(69), 1.4, 0.6, 0.5);
                t.Bell(0.04, N(76), 1.4, 0.4, 0.5);
                return t.Done(0.4, 0.16);
            default:            // shadow
                t.Boom(0, 1.5, 2);
                t.Voice(0, 1.1, Slide(N(36), N(26)), u => 0.9 - 0.7 * u, 1.8, Fade(0.03, 1.3), 0.75, 0.07);
                t.Hiss(0, 1.0, Slide(1800, 120), 1.3, Fade(0.01, 1.6), sharp: 1);
                t.Chord(0, 1.2, 0.8, Fade(0.02, 1.5), Slide(1300, 200), Ns(28, 34, 40));
                return t.Done(0.32, 0.2);
        }
    }
}
