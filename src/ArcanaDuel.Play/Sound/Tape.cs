namespace ArcanaDuel.Play.Sound;

/// <summary>A finished sound: 44,100 samples a second, left and right, each from -1 to 1.</summary>
public sealed record Clip(float[] Left, float[] Right)
{
    public const int Rate = 44100;
    public double Seconds => Left.Length / (double)Rate;
}

/// <summary>
/// A piece of tape that sounds are put on, one over the other: tones, bells, plucked strings, noise through a filter, a voice. Everything we
/// play is made here from nothing but sums, so no sound file of anybody else is in the program. The same recipe always gives the same samples.
/// </summary>
internal sealed class Tape
{
    private const int Rate = Clip.Rate;
    private readonly double[] _d;
    private readonly double[]? _right;      // the other side of a tape with two
    private uint _dice;

    /// <param name="wide">Two sides: what is put on it comes from where <see cref="Pan"/> says.</param>
    public Tape(double seconds, uint seed = 1, bool wide = false)
    {
        _d = new double[(int)(seconds * Rate)];
        if (wide) _right = new double[_d.Length];
        _dice = seed * 2654435761u + 12345;
    }

    public double Seconds => _d.Length / (double)Rate;

    /// <summary>-1 = left, 1 = right. Only for a wide tape.</summary>
    public double Pan { get; set; }

    /// <summary>-1 to 1.</summary>
    private double Noise()
    {
        _dice ^= _dice << 13; _dice ^= _dice >> 17; _dice ^= _dice << 5;
        return _dice / (double)uint.MaxValue * 2 - 1;
    }

    public double Dice(double from, double to) => from + (Noise() * 0.5 + 0.5) * (to - from);

    // ---- how loud, over the time of one tone (u = 0 at its start, 1 at its end) ----

    public static Func<double, double> Fade(double attack = 0.01, double power = 2) => u => u < attack ? u / attack : Math.Pow(1 - (u - attack) / (1 - attack), power);
    public static Func<double, double> Swell(double peak = 0.7, double power = 1.6) => u => u < peak ? Math.Pow(u / peak, power) : Math.Pow((1 - u) / (1 - peak), 1.3);
    public static Func<double, double> Hold(double attack = 0.08, double release = 0.3) => u => Math.Min(1, Math.Min(u / attack, (1 - u) / release));
    public static Func<double, double> Slide(double from, double to, double power = 1) => u => from * Math.Pow(to / from, Math.Pow(u, power));
    public static Func<double, double> Still(double f) => _ => f;

    public enum Wave { Sine, Triangle, Saw, Square }

    /// <summary>One tone whose pitch may slide.</summary>
    /// <param name="wobble">How far the pitch shakes (0.01 = one percent), <paramref name="wobbles"/> times a second.</param>
    public void Tone(double at, double seconds, Func<double, double> pitch, double gain, Func<double, double> loud, Wave wave = Wave.Sine, double wobble = 0, double wobbles = 6)
    {
        double phase = 0;
        Each(at, seconds, (u, t) =>
        {
            double f = pitch(u) * (1 + wobble * Math.Sin(2 * Math.PI * wobbles * t));
            phase += f / Rate;
            double p = phase - Math.Floor(phase);
            double s = wave switch
            {
                Wave.Triangle => 1 - 4 * Math.Abs(p - 0.5),
                Wave.Saw => Edge(p, f) + 2 * p - 1,
                Wave.Square => (p < 0.5 ? 1 : -1) - Edge(p, f) + Edge((p + 0.5) % 1, f),
                _ => Math.Sin(2 * Math.PI * p),
            };
            return s * gain * loud(u);
        });
    }

    /// <summary>Rounds the jump of a saw, so that high tones do not rasp.</summary>
    private static double Edge(double p, double f)
    {
        double d = f / Rate;
        if (p < d) { double x = p / d; return -(x + x - x * x - 1); }
        if (p > 1 - d) { double x = (p - 1) / d; return -(x * x + x + x + 1); }
        return 0;
    }

    /// <summary>A bell or a glass: a few tones that do not quite fit together, the high ones gone first.</summary>
    public void Bell(double at, double f, double seconds, double gain, double hard = 1)
    {
        (double Ratio, double Loud, double Lasts)[] parts = { (1, 1, 1), (2.0, 0.55, 0.7), (2.76, 0.32 * hard, 0.5), (5.40, 0.2 * hard, 0.28), (8.93, 0.1 * hard, 0.16) };
        foreach (var (ratio, loud, lasts) in parts)
            if (f * ratio < Rate * 0.42) Tone(at, seconds * lasts, Still(f * ratio), gain * loud * 0.55, Fade(0.004 / (seconds * lasts), 3));
    }

    /// <summary>A plucked string.</summary>
    public void Pluck(double at, double f, double seconds, double gain, double bright = 0.5)
    {
        // The string is as long as one swing. What is left of it after whole samples and the half that the softening takes goes through a small delay.
        double swing = Rate / f - 0.5;
        int n = Math.Max(2, (int)(swing - 0.1));
        double part = Math.Clamp(swing - n, 0.1, 1.1), c = (1 - part) / (1 + part), was = 0, gave = 0;
        var ring = new double[n];
        double last = 0;
        for (int i = 0; i < n; i++) ring[i] = last += (Noise() - last) * (0.15 + 0.85 * bright);
        int k = 0;
        Each(at, seconds, (u, time) =>
        {
            int next = (k + 1) % n;
            double s = ring[k];
            double soft = (ring[k] * 0.5 + ring[next] * 0.5) * 0.9965;
            gave = c * soft + was - c * gave;
            was = soft;
            ring[k] = gave;
            k = next;
            return s * gain * Math.Pow(1 - u, 1.4) * Math.Min(1, time / 0.0025);      // a finger, not a hammer
        });
    }

    public enum Cut { Low, Band, High }

    /// <summary>Noise through a filter that may slide: wind, flames, sand, steam.</summary>
    public void Hiss(double at, double seconds, Func<double, double> where, double gain, Func<double, double> loud, Cut cut = Cut.Band, double sharp = 1.5) =>
        Through(at, seconds, where, gain, loud, cut, sharp, _ => Noise());

    /// <summary>Little knocks at random times through a filter: crackling, sand, breaking things.</summary>
    /// <param name="knocks">How many a second.</param>
    public void Crackle(double at, double seconds, double knocks, Func<double, double> where, double gain, Func<double, double> loud, double sharp = 5) =>
        Through(at, seconds, where, gain * 6, loud, Cut.Band, sharp, _ => Noise() * 0.5 + 0.5 < knocks / Rate ? Noise() * 4 : 0);

    private void Through(double at, double seconds, Func<double, double> where, double gain, Func<double, double> loud, Cut cut, double sharp, Func<double, double> source)
    {
        double low = 0, band = 0, q = 1 / sharp;
        Each(at, seconds, (u, t) =>
        {
            double g = Math.Tan(Math.PI * Math.Clamp(where(u), 20, Rate * 0.45) / Rate);
            double h = (source(t) - low - (g + q) * band) / (1 + g * (g + q));
            double b = g * h + band, l = g * b + low;
            (band, low) = (g * h + b, g * b + l);
            return (cut switch { Cut.Low => l, Cut.High => h, _ => b * q }) * gain * loud(u);
        });
    }

    /// <summary>Somebody sings a vowel: a buzzing tone through three filters. <paramref name="mouth"/> goes from 0 (oo) over 0.5 (oh) to 1 (ah).</summary>
    public void Voice(double at, double seconds, Func<double, double> pitch, Func<double, double> mouth, double gain, Func<double, double> loud, double size = 1, double wobble = 0.012)
    {
        var buzz = new Tape(seconds);
        buzz.Tone(0, seconds, pitch, 1, _ => 1, Wave.Saw, wobble, 5.5);
        (double Oo, double Oh, double Ah, double Loud)[] parts = { (310, 480, 760, 1), (820, 880, 1180, 0.5), (2300, 2500, 2700, 0.2) };
        foreach (var part in parts)
            Through(at, seconds, u =>
            {
                double m = mouth(u);
                return size * (m < 0.5 ? part.Oo + (part.Oh - part.Oo) * m * 2 : part.Oh + (part.Ah - part.Oh) * (m - 0.5) * 2);
            }, gain * part.Loud, loud, Cut.Band, 7, t => buzz._d[Math.Min(buzz._d.Length - 1, (int)(t * Rate))]);
    }

    /// <summary>A heavy thud: a tone that falls, with a short dull knock.</summary>
    public void Thud(double at, double from, double to, double seconds, double gain)
    {
        Tone(at, seconds, Slide(from, to, 0.35), gain, Fade(0.01, 2.2));
        Tone(at, seconds, Slide(from * 2, to * 2, 0.35), gain * 0.4, Fade(0.01, 2.8));      // small speakers have nothing lower than this
        Tone(at, seconds, Slide(from * 3, to * 3, 0.35), gain * 0.22, Fade(0.01, 3.4));
        Hiss(at, Math.Min(0.12, seconds), Slide(from * 14, from * 3), gain * 0.8, Fade(0.01, 3), Cut.Low, 0.8);
    }

    // ---- whole instruments and the big gestures of a spell ----

    /// <summary>Several strings or horns on the same notes, never quite in tune with each other. <paramref name="bright"/> is the highest that comes through:
    /// the same all the time for strings, rising with the loudness for brass.</summary>
    public void Chord(double at, double seconds, double gain, Func<double, double> loud, Func<double, double> bright, params double[] notes)
    {
        const double skip = 0.3;        // by then the players are no longer in step
        var raw = new Tape(seconds + skip);
        foreach (double f in notes)
            foreach (var (off, shake) in new[] { (-0.0034, 4.7), (0.0008, 5.3), (0.0041, 5.9) })
                raw.Tone(0, seconds + skip, Still(f * (1 + off)), 0.5 / Math.Sqrt(notes.Length), _ => 1, Wave.Saw, 0.003, shake);
        Through(at, seconds, bright, gain, loud, Cut.Low, 0.8, x => raw._d[Math.Min(raw._d.Length - 1, (int)((x + skip) * Rate))]);
    }

    /// <summary>People who sing the same notes together.</summary>
    public void Choir(double at, double seconds, double gain, Func<double, double> loud, Func<double, double> mouth, params double[] notes)
    {
        foreach (double f in notes)
            foreach (double off in new[] { -0.004, 0.0045 })
                Voice(at, seconds, _ => f * (1 + off), mouth, gain / Math.Sqrt(notes.Length * 2), loud, 1 + off * 8, 0.007);
    }

    /// <summary>Glitter: many small bells, one after the other, from low to high or the other way.</summary>
    public void Glitter(double at, double seconds, double from, double to, double gain, double ring = 0.5)
    {
        int n = Math.Max(5, (int)(seconds * 46));
        for (int i = 0; i < n; i++)
            Bell(at + seconds * (i + Dice(-0.3, 0.3)) / n, from * Math.Pow(to / from, i / (n - 1.0)) * Dice(0.98, 1.02), ring * Dice(0.6, 1.1), gain * Dice(0.5, 1), 0.5);
    }

    /// <summary>Something big and fast goes by.</summary>
    public void Whoosh(double at, double seconds, double from, double to, double gain, double peak = 0.6)
    {
        Func<double, double> way = u => from + (to - from) * Math.Sin(Math.PI * Math.Min(1, u / peak * 0.5 + Math.Max(0, u - peak) * 0.3));
        Hiss(at, seconds, way, gain, Swell(peak), sharp: 1.6);
        Hiss(at, seconds, u => way(u) * 0.4, gain * 0.9, Swell(peak), Cut.Low, 1);
    }

    /// <summary>A hit one feels: a deep drum, the air it moves, and what rolls on afterwards.</summary>
    public void Boom(double at, double seconds, double gain)
    {
        Thud(at, 165, 38, seconds * 0.6, gain);
        Hiss(at, seconds, Slide(1500, 90, 0.35), gain * 1.1, Fade(0.006, 2.6), Cut.Low, 0.8);
        Tone(at, seconds, Slide(74, 40, 0.5), gain * 0.5, Fade(0.02, 1.8));
    }

    public void Cymbal(double at, double seconds, double gain)
    {
        Hiss(at, seconds, Slide(9000, 6200), gain, Fade(0.004, 2.8), Cut.High, 0.8);
        Hiss(at, seconds, Still(4100), gain * 0.5, Fade(0.02, 2), sharp: 2);
        foreach (double f in new[] { 2870.0, 3710, 4630, 5980 }) Tone(at, seconds * 0.7, Still(f), gain * 0.05, Fade(0.004, 2));
    }

    /// <summary>One note blown on a flute.</summary>
    public void Flute(double at, double seconds, Func<double, double> pitch, double gain, Func<double, double> loud)
    {
        Tone(at, seconds, pitch, gain, loud, Wave.Sine, 0.006, 5.4);
        Tone(at, seconds, u => pitch(u) * 2, gain * 0.24, loud, Wave.Sine, 0.006, 5.4);
        Tone(at, seconds, u => pitch(u) * 3, gain * 0.07, loud, Wave.Sine, 0.006, 5.4);
        Hiss(at, seconds, u => pitch(u) * 2, gain * 0.16, loud, sharp: 3);
    }

    private void Each(double at, double seconds, Func<double, double, double> sample)
    {
        int from = (int)(at * Rate), n = (int)(seconds * Rate);
        double side = (Math.Clamp(Pan, -1, 1) + 1) * Math.PI / 4, left = Math.Cos(side) * Math.Sqrt(2), right = Math.Sin(side) * Math.Sqrt(2);
        for (int i = 0; i < n && from + i < _d.Length; i++)
        {
            double s = sample(i / (double)n, i / (double)Rate);
            if (from + i < 0) continue;
            if (_right is null) { _d[from + i] += s; continue; }
            _d[from + i] += s * left;
            _right[from + i] += s * right;
        }
    }

    /// <summary>The finished sound: a little room round it, made as loud as asked, never above full.</summary>
    /// <param name="room">0 = none, 0.3 = a hall.</param>
    /// <param name="level">How loud its loudest twentieth of a second is.</param>
    public Clip Done(double room = 0.12, double level = 0.16)
    {
        int tail = room > 0 ? (int)(Rate * (0.18 + room * 1.6)) : 0;
        var left = Room(_d, tail, room, LeftWalls, LeftDoors);
        var right = Room(_right ?? _d, tail, room, RightWalls, RightDoors);

        // The loudness of a sound is that of its loudest stretch, not of its highest spike. The ear hardly counts what is very deep.
        double k = Math.Min(level / Loudest(left, right, 0.975), level * 1.5 / Loudest(left, right, 1));

        // Nobody needs the silence at the end.
        int end = left.Length;
        while (end > Rate / 20 && Math.Max(Math.Abs(left[end - 1]), Math.Abs(right[end - 1])) * k < 0.0006) end--;
        float Out(double[] d, int i) => (float)(Math.Tanh(d[i] * k * 1.1) / 1.1 * 0.97 * Math.Min(1, Math.Min(i / 40.0, (end - 1 - i) / 600.0)));
        return new Clip(Enumerable.Range(0, end).Select(i => Out(left, i)).ToArray(), Enumerable.Range(0, end).Select(i => Out(right, i)).ToArray());
    }

    /// <summary>A piece that goes round and round: what still rings after <paramref name="seconds"/> is heard at its beginning. Left and right by turns.</summary>
    public short[] Round(double seconds, double room, double level)
    {
        int n = (int)(seconds * Rate), tail = (int)(Rate * (0.18 + room * 1.6));
        double[] Side(double[] from, int[] walls, int[] doors)
        {
            var all = Room(from, tail, room, walls, doors);
            for (int i = n; i < all.Length; i++) all[i % n] += all[i];
            return all[..n];
        }
        var left = Side(_d, LeftWalls, LeftDoors);
        var right = Side(_right ?? _d, RightWalls, RightDoors);
        double k = level / Loudest(left, right, 0.975);
        var both = new short[2 * n];
        for (int i = 0; i < n; i++)
        {
            both[2 * i] = (short)(Math.Tanh(left[i] * k) * 32000);
            both[2 * i + 1] = (short)(Math.Tanh(right[i] * k) * 32000);
        }
        return both;
    }

    private static readonly int[] LeftWalls = { 1116, 1277, 1422, 1617 }, LeftDoors = { 556, 225 }, RightWalls = { 1139, 1300, 1445, 1640 }, RightDoors = { 579, 248 };

    /// <summary>The loudest twentieth of a second. <paramref name="keep"/> below 1 leaves out what is deep.</summary>
    private static double Loudest(double[] left, double[] right, double keep)
    {
        int window = Rate / 20;
        double loudest = 1e-9, l = 0, r = 0, wasL = 0, wasR = 0;
        for (int from = 0; from < left.Length; from += window)
        {
            double sum = 0;
            int n = Math.Min(window, left.Length - from);
            for (int i = from; i < from + n; i++)
            {
                (l, r) = keep >= 1 ? (left[i], right[i]) : (keep * (l + left[i] - wasL), keep * (r + right[i] - wasR));
                (wasL, wasR) = (left[i], right[i]);
                sum += l * l + r * r;
            }
            loudest = Math.Max(loudest, Math.Sqrt(sum / (2.0 * window)));
        }
        return loudest;
    }

    private static double[] Room(double[] d, int tail, double wet, int[] combs, int[] passes)
    {
        var all = new double[d.Length + tail];
        double was = 0, dc = 0;
        for (int i = 0; i < d.Length; i++)       // without the part nobody hears and that only moves the speaker
        {
            dc = d[i] - was + 0.996 * dc;
            was = d[i];
            all[i] = dc;
        }
        if (wet <= 0) return all;
        var sum = new double[all.Length];
        foreach (int length in combs)
        {
            var line = new double[length];
            double damp = 0;
            for (int i = 0, k = 0; i < all.Length; i++, k = (k + 1) % length)
            {
                double o = line[k];
                damp = o * 0.7 + damp * 0.3;
                line[k] = all[i] + damp * (0.62 + wet * 0.5);
                sum[i] += o / combs.Length;
            }
        }
        foreach (int length in passes)
        {
            var line = new double[length];
            for (int i = 0, k = 0; i < all.Length; i++, k = (k + 1) % length)
            {
                double o = line[k];
                line[k] = sum[i] + o * 0.5;
                sum[i] = o - sum[i] * 0.5;
            }
        }
        for (int i = 0; i < all.Length; i++) all[i] += sum[i] * wet * 2;
        return all;
    }
}
