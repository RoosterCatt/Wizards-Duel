using static ArcanaDuel.Play.Sound.Tape;

namespace ArcanaDuel.Play.Sound;

/// <summary>The recipes that are the same for every school.</summary>
public static partial class SoundBook
{
    /// <summary>The loudness of the clock's beep over its 0.23 s, in dB at points measured from the recording, straight between them.</summary>
    private static double BeepShape(double u)
    {
        double ms = u * 230;
        if (ms < 12) return ms / 12;
        (double Ms, double Db)[] points = { (12, 0), (50, -0.4), (60, -3.2), (120, -6.2), (160, -12.5), (180, -18), (200, -25), (230, -45) };
        for (int i = 1; i < points.Length; i++)
            if (ms <= points[i].Ms)
            {
                var (a, b) = (points[i - 1], points[i]);
                return Math.Pow(10, (a.Db + (b.Db - a.Db) * (ms - a.Ms) / (b.Ms - a.Ms)) / 20);
            }
        return 0;
    }

    private static Clip Other(Sfx what)
    {
        double long_ = what switch
        {
            Sfx.Won or Sfx.Lost => 3.0,
            Sfx.DuelStart or Sfx.Global or Sfx.TotemRest or Sfx.Overtime => 2.2,
            Sfx.Tired or Sfx.Drawn or Sfx.Defeated or Sfx.Revived or Sfx.Stun or Sfx.Beguile or Sfx.YourTurn or Sfx.Critical or Sfx.Shadow or Sfx.Drain or Sfx.Polymorph => 1.7,
            _ => 1.2,
        };
        var t = new Tape(long_, (uint)what + 41);
        void Bells(double from, double apart, double seconds, double gain, double hard, params int[] keys)
        {
            for (int i = 0; i < keys.Length; i++) t.Bell(from + i * apart, N(keys[i]), seconds, gain, hard);
        }
        void Harp(double from, double apart, double gain, params int[] keys)
        {
            for (int i = 0; i < keys.Length; i++) t.Pluck(from + i * apart, N(keys[i]), 1.1, gain, 0.45);
        }
        void Metal(double at, double seconds, double power, params (double F, double Gain)[] tones)
        {
            foreach (var (f, gain) in tones) t.Tone(at, seconds, Still(f), gain, Fade(0.004, power));
        }

        switch (what)
        {
            // ---- pips: a drop of light. The better the pip, the more of it ----
            case Sfx.Pip:
                t.Hiss(0, 0.14, Slide(1800, 5200), 0.25, Swell(0.7), sharp: 3);
                t.Bell(0.04, N(84), 0.6, 0.6, 0.35);
                return t.Done(0.24, 0.11);
            case Sfx.PowerPip:
                t.Hiss(0, 0.2, Slide(1800, 6500), 0.35, Swell(0.7), sharp: 3);
                t.Bell(0.04, N(84), 0.6, 0.5, 0.4);
                t.Bell(0.11, N(91), 1.0, 0.7, 0.5);
                t.Glitter(0.1, 0.35, 2600, 5600, 0.09, 0.5);
                return t.Done(0.32, 0.13);
            case Sfx.SchoolPip:
                t.Hiss(0, 0.2, Slide(1800, 6500), 0.35, Swell(0.7), sharp: 3);
                Bells(0.03, 0.065, 0.9, 0.5, 0.5, 84, 88, 91);
                t.Glitter(0.14, 0.4, 2600, 6000, 0.1, 0.5);
                return t.Done(0.34, 0.13);
            case Sfx.ShadowPip:
                t.Hiss(0, 0.4, Slide(180, 2000, 2), 1.2, u => u * u * Math.Min(1, (1 - u) * 14), sharp: 2);
                t.Voice(0.05, 0.9, Slide(N(39), N(34)), Still(0.3), 0.7, Swell(0.4), 0.8, 0.05);
                Bells(0.38, 0, 0.8, 0.5, 0.6, 58, 64);
                return t.Done(0.36, 0.14);
            case Sfx.PipTurned:
                t.Glitter(0, 0.22, 1500, 3600, 0.16, 0.4);
                t.Bell(0.16, N(91), 0.7, 0.5, 0.5);
                return t.Done(0.28, 0.11);

            // ---- the course of a duel ----
            case Sfx.DuelStart:     // the circle wakes up: stone that turns, the signs light one after the other, and all of it glows
                t.Hiss(0, 1.1, u => 150 + 130 * u, 2, Swell(0.85), Cut.Low, 1.4);
                t.Crackle(0, 1.0, 55, Still(650), 0.6, Swell(0.8), 4);
                for (int i = 0; i < 8; i++) t.Bell(0.12 + i * 0.1, N(new[] { 62, 64, 66, 69, 71, 74, 76, 78 }[i]), 0.8, 0.24, 0.5);
                t.Whoosh(0.3, 0.85, 300, 2800, 0.8, 0.85);
                t.Boom(1.0, 1.1, 1.6);
                t.Chord(0.5, 1.6, 0.8, Swell(0.34), Open(Swell(0.34), 2400), Ns(38, 50, 57, 62, 66));
                t.Cymbal(1.0, 1.1, 0.35);
                return t.Done(0.34, 0.18);
            case Sfx.RoundStart:    // the pointer in the middle swings round and locks
                t.Hiss(0, 0.55, u => 260 + 160 * Math.Sin(u * Math.PI), 1.6, Swell(0.6), Cut.Low, 1.3);
                t.Crackle(0, 0.5, 70, Still(820), 0.6, Swell(0.6), 4);
                t.Whoosh(0.05, 0.5, 500, 1900, 0.35, 0.7);
                t.Thud(0.52, 160, 70, 0.22, 1.3);
                t.Bell(0.52, N(62), 0.8, 0.4, 0.7);
                t.Bell(0.52, N(69), 0.8, 0.3, 0.6);
                return t.Done(0.24, 0.12);
            case Sfx.YourTurn:      // a harp run up to two bells, with a soft drum: nothing else sounds like it
                Harp(0, 0.032, 0.6, 67, 71, 74, 79, 83, 86);
                t.Glitter(0.08, 0.3, 1800, 5200, 0.1, 0.5);
                t.Thud(0.21, 130, 78, 0.45, 0.8);
                t.Bell(0.21, N(91), 1.3, 1.0, 0.5);
                t.Bell(0.33, N(95), 1.3, 0.9, 0.5);
                t.Chord(0.2, 1.0, 0.3, Fade(0.08, 1.4), Still(2200), Ns(67, 74, 79));
                return t.Done(0.34, 0.19);
            case Sfx.Won:           // an orchestra that was sure of it all along
                foreach (var (at, s, keys) in new[]
                {
                    (0.0, 0.16, new[] { 55, 62, 67, 71 }), (0.18, 0.16, new[] { 55, 62, 67, 71 }), (0.36, 0.16, new[] { 57, 64, 69, 72 }),
                    (0.54, 0.5, new[] { 59, 62, 67, 74 }), (1.08, 0.24, new[] { 60, 64, 67, 72 }), (1.34, 1.6, new[] { 43, 55, 62, 67, 71, 79 }),
                })
                {
                    var loud = s > 1 ? Hold(0.04, 0.55) : Hold(0.08, 0.3);
                    t.Chord(at, s, 1, loud, Open(loud, 3400), Ns(keys));
                    t.Thud(at, 125, 72, 0.35, s > 0.4 ? 1.2 : 0.6);
                }
                t.Cymbal(0.54, 0.8, 0.4);
                t.Cymbal(1.34, 1.6, 0.6);
                t.Glitter(1.4, 0.9, 1500, 6000, 0.14, 0.8);
                return t.Done(0.32, 0.18);
            case Sfx.Lost:          // low strings that go down, and a bell far away
                foreach (var (at, s, keys) in new[] { (0.0, 0.75, new[] { 45, 52, 60, 64 }), (0.65, 0.75, new[] { 43, 50, 58, 62 }), (1.3, 1.6, new[] { 38, 45, 53, 57 }) })
                    t.Chord(at, s, 1, Hold(0.15, 0.4), Still(1400), Ns(keys));
                t.Thud(1.3, 95, 45, 0.9, 1.1);
                t.Choir(1.3, 1.6, 0.6, Swell(0.35), Still(0.15), Ns(57, 62));
                t.Bell(1.3, N(50), 1.6, 0.5, 0.6);
                return t.Done(0.4, 0.16);
            case Sfx.Drawn:
                t.Chord(0, 1.5, 0.7, Swell(0.3), Still(1500), Ns(50, 57, 62, 64));
                Bells(0, 0.4, 1.3, 0.6, 0.7, 62, 62);
                return t.Done(0.36, 0.14);
            case Sfx.Defeated:      // the light goes out of somebody, and they go down
                t.Voice(0, 0.6, Slide(N(57), N(45)), u => 0.8 - 0.6 * u, 0.7, Fade(0.08, 1.1), 0.95, 0.02);
                t.Whoosh(0, 0.6, 2200, 300, 0.7, 0.3);
                t.Glitter(0.05, 0.7, 4200, 700, 0.12, 0.5);
                t.Boom(0.52, 0.9, 1.8);
                t.Chord(0.5, 1.2, 0.8, Fade(0.03, 1.4), Slide(1300, 300), Ns(33, 45, 48, 52));
                return t.Done(0.32, 0.18);
            case Sfx.Revived:
                t.Whoosh(0, 0.6, 300, 2600, 0.6, 0.8);
                Harp(0.1, 0.05, 0.5, 60, 64, 67, 72, 76, 79, 84);
                t.Choir(0.2, 1.4, 0.9, Swell(0.35), u => 0.4 + 0.6 * u, Ns(60, 67, 72, 76));
                t.Glitter(0.3, 0.8, 1500, 6000, 0.14, 0.7);
                return t.Done(0.38, 0.16);
            case Sfx.MinionCame:    // a puff of magic, and somebody lands in it
                t.Glitter(0, 0.35, 1400, 4800, 0.16, 0.5);
                t.Whoosh(0, 0.42, 500, 2600, 0.8, 0.8);
                t.Hiss(0.34, 0.6, Slide(2600, 600), 1.2, Fade(0.02, 1.8), sharp: 0.8);
                t.Thud(0.36, 170, 62, 0.35, 1.5);
                t.Chord(0.34, 0.7, 0.5, Fade(0.03, 1.4), Still(1800), Ns(50, 57, 62));
                return t.Done(0.26, 0.16);
            case Sfx.MinionLeft:
                t.Whoosh(0, 0.45, 2400, 400, 0.8, 0.35);
                t.Glitter(0.02, 0.45, 4800, 1400, 0.16, 0.4);
                return t.Done(0.26, 0.13);

            // ---- the hand ----
            case Sfx.CardDealt:
                t.Hiss(0, 0.07, Slide(2200, 5200), 1, Swell(0.5), sharp: 1.2);
                t.Hiss(0.06, 0.03, Still(3400), 1, Fade(0.05, 2), sharp: 0.9);
                return t.Done(0, 0.07);
            case Sfx.CardHover:
                t.Hiss(0, 0.04, Slide(2800, 4600), 0.5, Swell(0.5), sharp: 1.4);
                return t.Done(0, 0.035);
            case Sfx.CardPicked:
                t.Hiss(0, 0.06, Slide(2600, 4800), 0.7, Swell(0.5), sharp: 1.2);
                t.Bell(0.02, N(83), 0.5, 0.5, 0.4);
                t.Bell(0.05, N(90), 0.5, 0.35, 0.4);
                return t.Done(0.2, 0.1);
            case Sfx.CardBack:
                t.Bell(0, N(83), 0.4, 0.4, 0.4);
                t.Hiss(0.02, 0.08, Slide(4200, 2200), 0.7, Fade(0.2, 1.3), sharp: 1.2);
                return t.Done(0.16, 0.085);
            case Sfx.CardThrown:
                t.Whoosh(0, 0.26, 900, 4200, 0.9, 0.5);
                t.Hiss(0.22, 0.05, Still(2600), 0.8, Fade(0.05, 1.8), sharp: 0.9);
                return t.Done(0.1, 0.1);
            case Sfx.Treasure:
                t.Hiss(0, 0.08, Slide(2200, 5200), 0.8, Swell(0.5), sharp: 1.2);
                Bells(0.05, 0.045, 0.8, 0.4, 0.6, 79, 83, 86, 91);
                t.Glitter(0.12, 0.4, 2400, 6000, 0.1, 0.5);
                return t.Done(0.3, 0.13);
            case Sfx.Enchanted:
                t.Whoosh(0, 0.4, 800, 4200, 0.4, 0.7);
                Bells(0, 0.05, 0.9, 0.35, 0.5, 77, 81, 84, 89, 93);
                t.Glitter(0.05, 0.6, 2200, 6500, 0.13, 0.6);
                return t.Done(0.36, 0.14);
            case Sfx.Fused:         // two lights that meet
                t.Tone(0, 0.3, Slide(N(60), N(74)), 0.3, Swell(0.9), Wave.Triangle);
                t.Tone(0, 0.3, Slide(N(88), N(74)), 0.3, Swell(0.9), Wave.Triangle);
                t.Whoosh(0, 0.34, 500, 3600, 0.5, 0.9);
                t.Thud(0.3, 170, 70, 0.3, 1.3);
                Bells(0.3, 0, 1, 0.35, 0.6, 62, 69, 74, 81);
                t.Glitter(0.3, 0.5, 1800, 6000, 0.14, 0.6);
                return t.Done(0.32, 0.16);
            case Sfx.Shuffled:
                for (int i = 0; i < 12; i++) t.Hiss(i * 0.032, 0.03, Still(2600 + 160 * i), 0.8, Fade(0.1, 1.5), sharp: 1.3);
                t.Hiss(0.42, 0.14, Slide(3800, 1600), 0.9, Fade(0.1, 1.5), sharp: 1);
                t.Glitter(0.4, 0.3, 1800, 4200, 0.1, 0.4);
                return t.Done(0.12, 0.1);
            case Sfx.Pass:          // the wand is lowered
                t.Whoosh(0, 0.36, 1500, 420, 0.5, 0.3);
                t.Pluck(0.02, N(62), 0.7, 0.5, 0.3);
                t.Pluck(0.12, N(57), 0.8, 0.5, 0.3);
                return t.Done(0.2, 0.09);

            // ---- what a spell leaves ----
            case Sfx.Heal:
                Harp(0, 0.05, 0.5, 72, 76, 79, 84, 88);
                t.Choir(0.05, 1.0, 0.7, Swell(0.4), u => 0.4 + 0.6 * u, Ns(60, 67, 72, 76));
                t.Glitter(0.05, 0.6, 1700, 5600, 0.13, 0.6);
                return t.Done(0.36, 0.15);
            case Sfx.HealTick:
                Harp(0, 0.07, 0.6, 79, 84);
                t.Glitter(0.02, 0.3, 2200, 4600, 0.09, 0.4);
                return t.Done(0.3, 0.1);
            case Sfx.Drain:         // what is taken comes back as a breath
                t.Hiss(0, 0.9, Slide(300, 2400, 1.6), 1.2, Swell(0.75), sharp: 2.2);
                t.Voice(0, 1.0, Slide(N(52), N(64)), u => 0.2 + 0.6 * u, 0.8, Swell(0.7), 1, 0.02);
                t.Voice(0.04, 1.0, Slide(N(45), N(57)), u => 0.2 + 0.6 * u, 0.7, Swell(0.7), 0.95, 0.02);
                t.Bell(0.72, N(69), 0.8, 0.3, 0.4);
                return t.Done(0.36, 0.14);
            case Sfx.Blade:         // a sword is drawn, and it glows
                t.Hiss(0, 0.26, Slide(2600, 8500), 1, Swell(0.85), sharp: 2.6);
                foreach (double f in new[] { 2350.0, 3140, 4420, 5870 }) t.Tone(0.2, 1.0, Still(f), 0.14, Fade(0.004, 2.4), Wave.Sine, 0.001, 9);
                t.Hiss(0.2, 0.06, Still(4800), 0.9, Fade(0.02, 1.8), sharp: 1);
                t.Glitter(0.22, 0.45, 2000, 5600, 0.1, 0.5);
                return t.Done(0.3, 0.13);
            case Sfx.Weakness:      // the same sword, and its light goes down
                t.Hiss(0, 0.2, Slide(7000, 2400), 0.8, Fade(0.05, 1.2), sharp: 2.4);
                t.Chord(0, 0.8, 0.8, Fade(0.04, 1.2), Slide(2400, 400), Ns(51, 57, 60));
                t.Tone(0, 0.7, Slide(N(79), N(60)), 0.25, Fade(0.02, 1.2), Wave.Triangle, 0.02, 7);
                t.Glitter(0.02, 0.5, 3800, 900, 0.1, 0.4);
                return t.Done(0.28, 0.13);
            case Sfx.Charm:
                Bells(0, 0.07, 1, 0.5, 0.5, 81, 88);
                t.Glitter(0.05, 0.4, 2200, 5200, 0.1, 0.5);
                return t.Done(0.32, 0.12);
            case Sfx.BadCharm:
                Bells(0, 0.09, 1, 0.5, 0.5, 75, 69);
                t.Glitter(0.05, 0.4, 3600, 1100, 0.1, 0.4);
                t.Chord(0.05, 0.7, 0.4, Fade(0.05, 1.3), Still(900), Ns(51, 57));
                return t.Done(0.32, 0.12);
            case Sfx.Shield:        // a wall of light goes up, as hard as iron
                t.Whoosh(0, 0.3, 300, 1500, 0.6, 0.8);
                t.Thud(0.22, 210, 90, 0.25, 1.1);
                Metal(0.22, 1, 2, (294, 0.5), (430, 0.4), (702, 0.3), (1130, 0.2), (1710, 0.12), (2480, 0.07));
                t.Chord(0.2, 0.8, 0.35, Fade(0.04, 1.3), Still(1600), Ns(50, 57));
                return t.Done(0.3, 0.15);
            case Sfx.Trap:          // something is laid under them, and it locks
                t.Chord(0, 0.6, 0.8, Swell(0.5), Still(700), Ns(40, 46));
                t.Hiss(0, 0.28, Slide(2400, 700), 0.6, Swell(0.6), sharp: 2);
                t.Thud(0.26, 230, 80, 0.25, 1.5);
                Metal(0.26, 0.6, 2.6, (880, 0.3), (1310, 0.22), (1870, 0.2), (2960, 0.1));
                t.Glitter(0.28, 0.35, 2600, 1000, 0.1, 0.4);
                return t.Done(0.26, 0.15);
            case Sfx.Prism:
                t.Tone(0, 0.7, u => 900 + 900 * u, 0.22, Swell(0.4), Wave.Sine, 0.02, 9);
                t.Tone(0, 0.7, u => 1800 - 700 * u, 0.22, Swell(0.4), Wave.Sine, 0.02, 8);
                Bells(0.2, 0.06, 0.8, 0.35, 0.8, 81, 86, 90, 93);
                return t.Done(0.36, 0.12);
            case Sfx.Absorb:        // a round wall of water closes
                t.Hiss(0, 0.6, Slide(250, 1300), 1, Swell(0.7), sharp: 2);
                t.Tone(0, 0.6, u => 170 + 260 * u * u, 0.4, Swell(0.75, 1), Wave.Sine, 0.02, 11);
                t.Chord(0.3, 0.8, 0.5, Swell(0.3), Still(1500), Ns(57, 64, 69));
                t.Bell(0.55, N(81), 0.6, 0.3, 0.4);
                return t.Done(0.32, 0.14);
            case Sfx.Dispel:        // the sign is torn in two
                t.Hiss(0, 0.3, Slide(5200, 900), 1.2, Fade(0.02, 1.2), sharp: 1.4);
                t.Chord(0, 0.6, 0.7, Fade(0.01, 1.4), Slide(2600, 300), Ns(51, 57, 62));
                t.Thud(0.04, 180, 65, 0.3, 1.2);
                t.Glitter(0.02, 0.45, 5200, 900, 0.14, 0.4);
                return t.Done(0.26, 0.15);
            case Sfx.Aura:
                t.Chord(0, 1.15, 0.8, Swell(0.5, 1.2), Open(Swell(0.5, 1.2), 2400), Ns(48, 60, 67, 74));
                t.Whoosh(0, 0.9, 400, 2400, 0.4, 0.5);
                t.Glitter(0.1, 0.8, 1500, 5200, 0.11, 0.6);
                return t.Done(0.38, 0.13);
            case Sfx.Global:        // the sky changes over everybody
                t.Bell(0, N(33), 2.1, 1, 0.9);
                t.Boom(0, 1.5, 1.3);
                t.Hiss(0, 1.8, Slide(250, 2400), 0.8, Swell(0.5), sharp: 1.2);
                t.Choir(0.1, 2.0, 1, Swell(0.45), u => 0.2 + 0.6 * u, Ns(45, 52, 57, 64));
                t.Chord(0.1, 2.0, 0.6, Swell(0.45), Still(1500), Ns(33, 45, 57));
                return t.Done(0.4, 0.17);
            case Sfx.Shadow:
                t.Voice(0, 1.4, Slide(N(36), N(30)), u => 0.2 + 0.4 * u, 1.3, Swell(0.5), 0.78, 0.05);
                t.Hiss(0, 1.4, u => 500 + 300 * Math.Sin(u * 12), 0.7, Swell(0.5), sharp: 4);
                t.Chord(0, 1.4, 0.7, Swell(0.5), Still(600), Ns(28, 34));
                return t.Done(0.38, 0.15);
            case Sfx.Removed:       // it blows away
                t.Whoosh(0, 0.4, 2600, 800, 0.6, 0.35);
                t.Glitter(0, 0.4, 4600, 1500, 0.15, 0.35);
                return t.Done(0.24, 0.11);
            case Sfx.Delayed:       // a big clock starts
                for (int i = 0; i < 4; i++)
                {
                    t.Thud(i * 0.2, i % 2 == 0 ? 420 : 340, 240, 0.06, 0.8);
                    t.Tone(i * 0.2, 0.05, Still(i % 2 == 0 ? 1900 : 1500), 0.4, Fade(0.05, 1.6), Wave.Triangle);
                }
                t.Bell(0.02, N(62), 1.1, 0.35, 0.6);
                return t.Done(0.26, 0.11);
            case Sfx.Polymorph:
                t.Whoosh(0, 0.7, 500, 2600, 0.6, 0.85);
                t.Glitter(0, 0.65, 900, 4800, 0.2, 0.4);
                t.Tone(0, 0.65, u => 300 + 500 * u + 90 * Math.Sin(u * 34), 0.25, Swell(0.9), Wave.Triangle);
                t.Boom(0.62, 0.8, 1.3);
                t.Chord(0.62, 0.9, 0.6, Fade(0.02, 1.4), Still(1900), Ns(50, 56, 62, 68));
                return t.Done(0.3, 0.16);
            case Sfx.Taunt:         // a horn that calls them over
            {
                var loud = Hold(0.12, 0.3);
                t.Chord(0, 0.3, 1, loud, Open(loud, 1800), Ns(45, 52));
                t.Chord(0.3, 0.8, 1.2, loud, Open(loud, 2200), Ns(50, 57));
                t.Thud(0.3, 120, 60, 0.4, 1);
                return t.Done(0.32, 0.15);
            }
            case Sfx.Pacify:
                t.Choir(0, 1.1, 0.9, Swell(0.4), u => 0.8 - 0.6 * u, Ns(57, 64, 69));
                Harp(0, 0.12, 0.4, 81, 76, 69, 64);
                return t.Done(0.36, 0.12);
            case Sfx.Beguile:       // round and round, and not quite right
                for (int i = 0; i < 16; i++) t.Bell(i * 0.065, N(84 - i + i % 2 * 6), 0.5, 0.28, 0.3);
                t.Tone(0, 1.3, u => N(69 + 1.5 * Math.Sin(u * 18)), 0.2, Swell(0.4), Wave.Sine, 0.02, 5);
                t.Choir(0, 1.3, 0.4, Swell(0.5), Still(0.2), Ns(57, 63));
                return t.Done(0.38, 0.12);

            // ---- what happens to somebody ----
            case Sfx.Stun:          // a hit on the head, and the world turns
                t.Boom(0, 0.5, 1.6);
                Metal(0, 0.7, 2.2, (392, 0.4), (790, 0.35), (1190, 0.25));
                for (int i = 0; i < 12; i++) t.Bell(0.18 + i * 0.09, N(88 + 4 * Math.Sin(i * 1.1)), 0.4, 0.22 * (1 - i / 14.0), 0.3);
                t.Tone(0.1, 1.2, u => 520 + 60 * Math.Sin(u * 22), 0.18, Fade(0.1, 1.1), Wave.Sine, 0.02, 6);
                return t.Done(0.3, 0.16);
            case Sfx.StunBlocked:
                t.Thud(0, 260, 110, 0.2, 1.1);
                Metal(0, 0.8, 2.2, (523, 0.4), (784, 0.35), (1568, 0.2));
                t.Glitter(0.02, 0.35, 2000, 5200, 0.12, 0.4);
                return t.Done(0.28, 0.14);
            case Sfx.Critical:      // the whole orchestra at once
                t.Boom(0, 1.2, 1.8);
                t.Chord(0, 1.1, 1.5, Fade(0.01, 1.5), Slide(5200, 700), Ns(36, 48, 55, 60, 63, 67, 72));
                t.Cymbal(0, 1.6, 0.8);
                t.Hiss(0, 0.2, Slide(8000, 2000), 1, Fade(0.01, 1.6), sharp: 0.7);
                return t.Done(0.34, 0.19);
            case Sfx.Blocked:       // the hit meets iron
                t.Thud(0, 320, 110, 0.22, 1.7);
                t.Hiss(0, 0.07, Still(4200), 1.4, Fade(0.01, 1.8), sharp: 0.8);
                Metal(0, 1.0, 2.2, (337, 0.4), (610, 0.45), (940, 0.4), (1530, 0.28), (2310, 0.2), (3470, 0.1));
                return t.Done(0.3, 0.18);
            case Sfx.Ouch:          // felt more than heard
                t.Thud(0, 140, 55, 0.28, 1.6);
                t.Hiss(0, 0.16, Slide(1300, 300), 1, Fade(0.02, 1.6), Cut.Low, 0.9);
                t.Voice(0.01, 0.22, Slide(N(52), N(45)), u => 0.7 - 0.4 * u, 0.5, Hold(0.1, 0.5), 0.95, 0.01);
                return t.Done(0.14, 0.12);
            case Sfx.BallCracks:
                t.Hiss(0, 0.03, Still(5200), 1.6, Fade(0.02, 1.5), sharp: 0.8);
                t.Crackle(0.02, 0.4, 55, Slide(5200, 3200), 1, Fade(0.02, 1.2), 9);
                foreach (var (f, at) in new[] { (3100.0, 0.0), (4250, 0.07), (2680, 0.16), (3720, 0.27) }) t.Bell(at, f, 0.22, 0.4, 1.2);
                return t.Done(0.14, 0.15);

            // ---- buttons: wood, with a little gold on it ----
            case Sfx.Click:
                t.Thud(0, 320, 180, 0.05, 0.9);
                t.Hiss(0, 0.02, Still(2600), 0.7, Fade(0.05, 1.8), sharp: 0.9);
                t.Bell(0.005, N(86), 0.25, 0.14, 0.4);
                return t.Done(0.08, 0.085);
            case Sfx.Hover:
                t.Hiss(0, 0.03, Slide(2400, 3600), 0.5, Swell(0.4), sharp: 1.6);
                return t.Done(0, 0.025);
            case Sfx.ClockBeep:
                // Measured on the user's recording of the red timer (2026-12-05): a pure tone of 700 Hz, up in 12 ms, full for 40 ms more,
                // 6 dB down at 120 ms, gone at about 190 ms; a light sound under the music. Made here from those numbers, nothing taken from it.
                t.Tone(0, 0.23, Still(700), 1.0, BeepShape);
                return t.Done(0, 0.06);
            case Sfx.ChatSent:      // a line goes out: two soft bell notes, the second a fourth up, quieter than a click
                t.Bell(0, N(84), 0.22, 0.22, 0.3);
                t.Bell(0.07, N(89), 0.3, 0.2, 0.3);
                return t.Done(0.12, 0.07);

            // ---- career mode ----
            case Sfx.TotemRest:     // the wood wakes with two slow beats, hums, and one breathes out
                t.Thud(0, 150, 72, 0.4, 0.6);
                t.Thud(0.42, 170, 80, 0.4, 0.5);
                t.Choir(0.1, 1.9, 1.0, Swell(0.45), u => 0.15 + 0.5 * u, Ns(45, 52, 57, 61));
                Harp(0.5, 0.13, 0.55, 57, 61, 64, 69, 73);
                t.Hiss(1.1, 1.0, Slide(1500, 500), 0.35, Swell(0.3), sharp: 1.4);
                return t.Done(0.36, 0.13);
            case Sfx.WispCaught:    // health: a small light slips into the hand. One hears many of them, so it is short and soft
                t.Whoosh(0, 0.16, 900, 3400, 0.4, 0.8);
                Bells(0.09, 0.06, 0.45, 0.4, 0.3, 81, 85, 88);
                t.Flute(0.09, 0.22, Slide(N(81), N(88)), 0.14, Swell(0.4));
                return t.Done(0.24, 0.09);
            case Sfx.ManaWispCaught:        // mana: the same light a fifth deeper, rounder, with a drop of water in it
                t.Whoosh(0, 0.18, 600, 2300, 0.4, 0.8);
                Bells(0.09, 0.075, 0.55, 0.42, 0.15, 74, 76, 81);
                t.Tone(0.08, 0.13, Slide(N(62), N(74)), 0.3, Swell(0.5));
                t.Flute(0.1, 0.28, Slide(N(74), N(81)), 0.14, Swell(0.4));
                return t.Done(0.28, 0.09);
            case Sfx.WizardArrived: // running feet, a leap, and there one stands
                for (int i = 0; i < 4; i++)
                {
                    t.Thud(i * 0.11, 210 + 12 * i, 95, 0.09, 0.35 + 0.12 * i);
                    t.Hiss(i * 0.11, 0.06, Still(1900), 0.35 + 0.1 * i, Fade(0.05, 1.8), sharp: 0.9);
                }
                t.Whoosh(0.4, 0.26, 500, 2600, 0.6, 0.8);
                t.Thud(0.63, 170, 60, 0.32, 1.3);
                t.Chord(0.62, 0.16, 0.6, Hold(0.1, 0.4), Still(1900), Ns(50, 57, 62));
                t.Chord(0.78, 0.42, 0.75, Fade(0.06, 1.2), Slide(2600, 900), Ns(55, 62, 67, 71));
                return t.Done(0.26, 0.15);

            // ---- Monster Lanes ----
            case Sfx.Overtime:      // an alarm: a bell hammered without a stop, a clock, strings that swell in a half step, a drum that hurries, one deep stroke
                for (int i = 0; i < 24; i++)
                {
                    double at = i < 9 ? i * 0.05 : 0.7 + (i - 9) * 0.05;
                    t.Bell(at, N(i % 2 == 0 ? 76 : 79), 0.3, i < 9 ? 0.4 : 0.46, 0.8);
                }
                for (int i = 0; i < 13; i++) t.Hiss(0.1 + i * 0.1, 0.03, Still(3800), 0.4, Fade(0.02, 1.8), sharp: 1.6);
                t.Chord(0.3, 1.2, 0.7, u => u, Slide(700, 2200), Ns(50, 51, 62, 63));
                foreach (double at in new[] { 0, 0.35, 0.7, 0.95, 1.15, 1.3 }) t.Thud(at, 130, 70, 0.3, 0.7);
                t.Thud(1.5, 120, 50, 0.6, 1.8);
                t.Chord(1.5, 0.7, 0.9, Fade(0.03, 1.5), Slide(1600, 500), Ns(38, 39, 50));
                return t.Done(0.26, 0.19);
            case Sfx.Tired:         // two low notes, the second one lets itself hang, and a sigh
                t.Voice(0, 0.4, Slide(N(53), N(52.4)), Still(0.3), 0.6, Swell(0.3));
                t.Voice(0.44, 0.95, Slide(N(49), N(45), 2.2), u => 0.4 - 0.3 * u, 0.8, Swell(0.25));
                t.Hiss(0.3, 1.1, Slide(900, 300), 0.3, Swell(0.4), sharp: 1.2);
                return t.Done(0.26, 0.1);
            default:
                throw new ArgumentOutOfRangeException(nameof(what), what, "No recipe for this sound.");
        }
    }
}
