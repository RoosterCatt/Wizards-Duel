using System.Globalization;
using static ArcanaDuel.Play.Sound.Tape;

namespace ArcanaDuel.Play.Sound;

/// <summary>
/// The music in the background, written for this game and played by the same sums as the sounds. The order was the theme of Wizard City; that one belongs
/// to its owners, so this is a tune of our own with what people say about theirs: an old comfortable village, light, bright and airy, a waltz that is a
/// little mischievous, a few players instead of a big orchestra. Not one note of the original was looked up.
/// It goes round without a seam: what still rings at the end is heard at the beginning.
/// </summary>
public static class Music
{
    public const double BeatsAMinute = 138;

    /// <summary>One eighth.</summary>
    private const double Step = 60 / BeatsAMinute / 2;
    private const int StepsABar = 6;

    // Melodies: a note and how many eighths it lasts, R is a rest. Six eighths are a bar.
    private const string Village =
        "D5 2 B4 1 D5 1 G5 2 | F#5 1 E5 1 D5 4 | E5 2 C5 1 E5 1 A5 2 | G5 1 F#5 1 D5 4 | G5 2 F#5 1 E5 1 B4 2 | C5 1 D5 1 E5 2 G5 2 | F#5 1 E5 1 D5 2 C5 2 | A4 4 D5 2 | " +
        "D5 2 B4 1 D5 1 G5 2 | F#5 1 E5 1 D5 2 B4 2 | E5 2 G5 1 E5 1 C5 2 | Eb5 2 G5 1 Eb5 1 C5 2 | D5 2 G5 2 B5 2 | A5 1 G5 1 F#5 2 A5 2 | G5 6 | R 4 D5 2";
    private const string VillageChords = "G G C D Em C Am7 D G G C Cm G/D D7 G G";

    private const string Mischief =
        "E4 1 G4 1 B4 1 A#4 1 B4 2 | E5 2 D5 1 B4 1 G4 2 | A4 1 C5 1 E5 1 D#5 1 E5 2 | D#5 2 B4 2 F#4 2 | E4 1 G4 1 B4 1 A#4 1 B4 2 | G5 2 E5 1 C5 1 G4 2 | A4 1 C5 1 B4 1 A4 1 F#4 2 | E4 4 R 2 | " +
        "E5 3 D5 1 C5 2 | B4 2 D5 2 G5 2 | A5 3 G5 1 E5 2 | F#5 4 D5 2 | E5 2 G5 2 C6 2 | B5 2 A5 1 F#5 1 D#5 2 | E5 2 G5 2 C#5 2 | D5 3 E5 1 F#5 2";
    private const string MischiefChords = "Em Em Am B7 Em C B7 Em C G Am D C B7 A7 D";

    private const string Sky =
        "G4 4 C5 2 | B4 4 E5 2 | A4 3 B4 1 C5 2 | D5 6 | E5 4 C5 2 | B4 4 G4 2 | A4 2 C5 2 F5 2 | E5 2 D5 4 | " +
        "C5 3 Eb5 1 Ab5 2 | F5 4 D5 2 | E5 3 G5 1 C6 2 | G5 6 | A5 2 G5 2 F5 2 | F#5 2 E5 2 D5 2 | D5 3 E5 1 F#5 2 | A4 2 D5 2 F#5 2";
    private const string SkyChords = "C Em F G Am Em F G Ab Bb C C F D7 G D7";

    private const string IntroChords = "G Em C D", OutChords = "G Em7 Am7 D7";

    /// <summary>The parts in their order, each with its chords and melody.</summary>
    internal static readonly (string Name, string Chords, string? Melody)[] Parts =
    {
        ("intro", IntroChords, null), ("village", VillageChords, Village), ("village with a fiddle", VillageChords, Village), ("mischief", MischiefChords, Mischief),
        ("sky", SkyChords, Sky), ("village with everybody", VillageChords, Village), ("out", OutChords, null),
    };

    public static int Bars => Parts.Sum(p => p.Chords.Split(' ').Length);
    public static double Seconds => Bars * StepsABar * Step;

    private static readonly Lazy<short[]> Played = new(Play, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>The whole piece, left and right by turns. Takes some seconds the first time.</summary>
    public static short[] Loop => Played.Value;

    /// <summary>A melody as notes: where each begins, how long it is (both in eighths) and which key of the piano.</summary>
    internal static IReadOnlyList<(int At, int Long, int Key)> Read(string melody)
    {
        var notes = new List<(int, int, int)>();
        int at = 0;
        foreach (string bar in melody.Split('|'))
        {
            var words = bar.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            int begin = at;
            for (int i = 0; i < words.Length; i += 2)
            {
                int length = int.Parse(words[i + 1], CultureInfo.InvariantCulture);
                if (words[i] != "R") notes.Add((at, length, Key(words[i])));
                at += length;
            }
            if (at - begin != StepsABar) throw new FormatException($"This bar has {at - begin} eighths: {bar}");
        }
        return notes;
    }

    private static int Pitch(string name) => ("C D EF G A B".IndexOf(name[0], StringComparison.Ordinal) + (name.Length > 1 ? name[1] switch { '#' => 1, 'b' => -1, _ => 0 } : 0) + 12) % 12;

    private static int Key(string note)
    {
        int octave = note[^1] - '0';
        int key = Pitch(note[..^1]) + 12 * (octave + 1);
        return key;
    }

    /// <summary>The notes of a chord, its lowest first. After a slash stands another lowest one.</summary>
    internal static (int Bass, int[] Notes) ReadChord(string chord)
    {
        string[] parts = chord.Split('/');
        int length = parts[0].Length > 1 && parts[0][1] is '#' or 'b' ? 2 : 1;
        int root = Pitch(parts[0][..length]);
        string kind = parts[0][length..];
        int[] steps = kind switch { "" => new[] { 0, 4, 7 }, "m" => new[] { 0, 3, 7 }, "7" => new[] { 0, 4, 7, 10 }, "m7" => new[] { 0, 3, 7, 10 }, _ => throw new FormatException(chord) };
        return (parts.Length > 1 ? Pitch(parts[1]) : root, steps.Select(s => (root + s) % 12).ToArray());
    }

    private static double F(double key) => 440 * Math.Pow(2, (key - 69) / 12);

    /// <summary>The first key from here up that has this name.</summary>
    private static int From(int low, int pitch) => low + ((pitch - low) % 12 + 12) % 12;

    private static short[] Play()
    {
        var t = new Tape(Seconds + 3, 77, wide: true);
        int bar = 0;
        foreach (var (name, chords, melody) in Parts)
        {
            var all = chords.Split(' ').Select(ReadChord).ToArray();
            double begin = bar * StepsABar * Step;
            double At(double steps) => begin + steps * Step + t.Dice(-0.006, 0.006);        // nobody plays like a clock
            for (int b = 0; b < all.Length; b++)
            {
                var (bass, notes) = all[b];
                int s = b * StepsABar;
                bool late = b >= all.Length / 2;
                switch (name)
                {
                    case "intro" or "out": Harp(s, notes, bass, 0.85, wide: true); Glitter(s, notes, b); if (name == "out") { Bass(s, bass, 0.8); Strings(s, notes, 0.16); } break;
                    case "village": Harp(s, notes, bass, 0.5); if (b >= 4) Bass(s, bass, 0.85); if (late) Drum(s, 0.5, b); break;
                    case "village with a fiddle": Harp(s, notes, bass, 0.36); Bass(s, bass, 0.85); Drum(s, 0.75, b); Strings(s, notes, 0.16); break;
                    case "mischief": Tiptoe(s, notes, bass); if (late) { Strings(s, notes, 0.24); Drum(s, 0.6, b); } break;
                    case "sky": Harp(s, notes, bass, 0.42, wide: true); Strings(s, notes, 0.34); Bass(s, bass, 0.5); if (b % 2 == 0) Glitter(s, notes, b); break;
                    default: Harp(s, notes, bass, 0.34); Bass(s, bass, 0.95); Drum(s, 1, b); Strings(s, notes, 0.28); break;
                }
            }
            if (melody is not null)
                foreach (var (at, length, key) in Read(melody))
                    switch (name)
                    {
                        case "village": Whistle(at, length, key, 0.34); break;
                        case "village with a fiddle": Fiddle(at, length, key - 12, 0.62); if (at >= 48) Whistle(at, length, key, 0.2); break;
                        case "mischief": if (at < 48) Clarinet(at, length, key, 0.34); else { Clarinet(at, length, key, 0.2); Fiddle(at, length, key, 0.42); } break;
                        case "sky": Whistle(at, length, key + (at < 48 ? 12 : 0), 0.27); if (at >= 48) Fiddle(at, length, key - 12, 0.36); break;
                        default: Whistle(at, length, key, 0.3); Whistle(at, length, key + 12, 0.07); Fiddle(at, length, key - 12, 0.5); if (at % StepsABar == 0) { t.Pan = 0.45; t.Bell(At(at), F(key + 12), 1.1, 0.12, 0.3); } break;
                    }
            bar += all.Length;

            // ---- who plays ----

            void Whistle(int at, int length, int key, double gain)
            {
                t.Pan = -0.22;
                double s = length * Step, from = At(at);
                bool grace = length >= 4 && at % 12 == 0;      // the little note before a long one
                if (grace) t.Flute(from - 0.05, 0.07, Still(F(key + 2)), gain * 0.8, Hold(0.2, 0.3));
                t.Flute(from, s * 0.98 + 0.03, Still(F(key)), gain * t.Dice(0.9, 1.05), u => Hold(0.03 / s, 0.07 / s)(u) * (0.82 + 0.18 * Math.Sin(Math.PI * u)));
            }
            void Fiddle(int at, int length, int key, double gain)
            {
                t.Pan = 0.28;
                double s = length * Step + 0.05;
                t.Chord(At(at), s, gain * t.Dice(0.9, 1.05), u => Hold(0.045 / s, 0.09 / s)(u) * (0.75 + 0.25 * Math.Sin(Math.PI * Math.Min(1, u * 1.3))), Still(Math.Max(2600, F(key) * 4)), F(key));
            }
            void Clarinet(int at, int length, int key, double gain)
            {
                t.Pan = -0.1;
                double s = length == 1 ? Step * 0.7 : length * Step * 0.95, from = At(at);     // short notes on tiptoe
                var loud = Hold(0.025 / s, 0.06 / s);
                foreach (var (times, part) in new[] { (1, 1.0), (2, 0.05), (3, 0.42), (5, 0.2), (7, 0.08) }) t.Tone(from, s, Still(F(key) * times), gain * part, loud, Wave.Sine, 0.003, 5);
            }
            void Harp(int at, int[] notes, int bass, double gain, bool wide = false)
            {
                // Up over two octaves and back, one string for each eighth.
                int low = From(48, notes[0]);
                int third = From(low, notes[1]), fifth = From(low, notes[2]);
                int[] run = wide ? new[] { low, fifth, low + 12, third + 12, fifth + 12, low + 24 } : new[] { low, fifth, third + 12, low + 12, fifth, third + 12 };
                for (int i = 0; i < StepsABar; i++)
                {
                    t.Pan = -0.5 + 0.12 * i;
                    t.Pluck(At(at + i), F(run[i]), 1.7, gain * (i == 0 ? 1.1 : i % 2 == 0 ? 0.85 : 0.65) * t.Dice(0.9, 1.1), 0.4);
                }
            }
            void Bass(int at, int bass, double gain)
            {
                t.Pan = 0.08;
                int key = From(36, bass);
                t.Pluck(At(at), F(key), 1.1, gain, 0.22);
                t.Tone(At(at), 0.5, Still(F(key)), gain * 0.6, Fade(0.02, 1.6), Wave.Triangle);
            }
            void Tiptoe(int at, int[] notes, int bass)      // low, high, high, all of it plucked
            {
                Bass(at, bass, 0.85);
                foreach (int beat in new[] { 2, 4 })
                    for (int i = 0; i < 3; i++)
                    {
                        t.Pan = 0.25 + 0.15 * i;
                        t.Pluck(At(at + beat), F(From(55, notes[i])), 0.42, 0.42, 0.35);
                    }
            }
            void Strings(int at, int[] notes, double gain)
            {
                double s = StepsABar * Step + 0.35;
                for (int i = 0; i < 3; i++)
                {
                    t.Pan = -0.6 + 0.6 * i;
                    t.Chord(begin + at * Step - 0.08, s, gain, Hold(0.22, 0.28), Still(1900), F(From(55, notes[i])));
                }
                if (notes.Length > 3) { t.Pan = 0.2; t.Chord(begin + at * Step - 0.08, s, gain * 0.7, Hold(0.22, 0.28), Still(1900), F(From(55, notes[3]))); }
            }
            void Drum(int at, double gain, int b)
            {
                t.Pan = 0.15;
                t.Thud(At(at), 128, 78, 0.22, 0.34 * gain);
                t.Thud(At(at + 4), 190, 130, 0.1, 0.12 * gain);
                t.Hiss(At(at + 2), 0.05, Still(2600), 0.12 * gain, Fade(0.04, 2), sharp: 1);
                if (b % 2 == 1) t.Thud(At(at + 5), 170, 120, 0.1, 0.12 * gain);
                t.Pan = 0.5;
                foreach (int beat in new[] { 2, 4 }) t.Hiss(At(at + beat), 0.11, Still(8200), 0.07 * gain, Fade(0.03, 2.4), Cut.High, 1);
            }
            void Glitter(int at, int[] notes, int b)
            {
                t.Pan = 0.45;
                int[] order = b % 2 == 0 ? new[] { 0, 2, 1 } : new[] { 2, 1, 0 };
                for (int i = 0; i < 3; i++) t.Bell(At(at + 2 * i), F(From(84, notes[order[i]])), 1.2, 0.1, 0.3);
            }
        }
        return t.Round(Seconds, 0.2, 0.16);
    }
}
