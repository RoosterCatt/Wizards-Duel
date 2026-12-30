using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Sound;

namespace ArcanaDuel.Play.Tests;

/// <summary>Nobody can hear these in a test, but a sound that is missing, silent, too loud, endless or that clicks at its ends can be measured.</summary>
public class SoundTests
{
    [Fact]
    public void The_clock_beep_is_a_short_pure_700_hz_tone()
    {
        // Measured on the user's recording of the red timer: 700 Hz, about 0.19 s, nothing else in it.
        var clip = SoundBook.Get(new SoundId(Sfx.ClockBeep));
        Assert.InRange(clip.Seconds, 0.17, 0.24);
        var d = clip.Left.Select(v => (double)v).ToArray();
        double Power(double f)
        {
            double re = 0, im = 0;
            for (int i = 0; i < d.Length; i++) { re += d[i] * Math.Cos(2 * Math.PI * f * i / Clip.Rate); im += d[i] * Math.Sin(2 * Math.PI * f * i / Clip.Rate); }
            return re * re + im * im;
        }
        double at700 = Power(700);
        Assert.All(new[] { 350.0, 1050, 1400, 2100, 2800 }, f => Assert.True(Power(f) < at700 / 1000, $"{f} Hz"));    // control: a pure tone
        Assert.True(Power(700) > Power(640) * 20 && Power(700) > Power(760) * 20);
        // Light: quieter than the "Your turn" sound at its loudest.
        Assert.True(clip.Left.Max(Math.Abs) < SoundBook.Get(new SoundId(Sfx.YourTurn)).Left.Max(Math.Abs));
    }

    [Fact]
    public void The_chat_chime_is_a_short_soft_two_note_sound_and_keeps_its_number()
    {
        // User item 17: a small sound when a chat line is sent. New sounds go at the END of Sfx so older numbers stay the same.
        Assert.Equal((int)Sfx.ClockBeep + 1, (int)Sfx.ChatSent);
        Assert.Contains(new SoundId(Sfx.ChatSent), SoundBook.All());
        var clip = SoundBook.Get(new SoundId(Sfx.ChatSent));
        Assert.InRange(clip.Seconds, 0.2, 0.7);                                             // small: well under a second
        float peak = clip.Left.Max(Math.Abs);
        Assert.True(peak > 0.05f && peak < SoundBook.Get(new SoundId(Sfx.YourTurn)).Left.Max(Math.Abs), $"soft: {peak}");
        // Two notes: the start is the first note (key 84), the later part is the second (key 89), a fourth up.
        var d = clip.Left.Select(v => (double)v).ToArray();
        double Power(double f, int from, int to)
        {
            double re = 0, im = 0;
            for (int i = from; i < to && i < d.Length; i++) { re += d[i] * Math.Cos(2 * Math.PI * f * i / Clip.Rate); im += d[i] * Math.Sin(2 * Math.PI * f * i / Clip.Rate); }
            return re * re + im * im;
        }
        double first = 440 * Math.Pow(2, (84 - 69) / 12.0), second = 440 * Math.Pow(2, (89 - 69) / 12.0);
        int early = (int)(0.06 * Clip.Rate), late = (int)(0.16 * Clip.Rate), end = (int)(0.26 * Clip.Rate);
        Assert.True(Power(first, 0, early) > Power(second, 0, early) * 4, "the first note comes first");
        Assert.True(Power(second, late, end) > Power(first, late, end), "the second note is the one heard later");
    }

    [Fact]
    public void The_newest_sounds_come_last_and_the_wisps_are_the_small_ones()
    {
        Assert.Equal(new[] { Sfx.ChatSent, Sfx.TotemRest, Sfx.WispCaught, Sfx.WizardArrived, Sfx.ManaWispCaught, Sfx.Overtime, Sfx.Tired }, Enum.GetValues<Sfx>()[^7..]);
        Clip Of(Sfx what) => SoundBook.Get(new SoundId(what));
        double Power(Clip c) => Enumerable.Range(0, c.Left.Length / 2205).Max(i => Math.Sqrt(c.Left.Skip(i * 2205).Take(2205).Average(x => x * x)));
        Assert.InRange(Of(Sfx.TotemRest).Seconds, 1.8, 3.2);
        Assert.InRange(Of(Sfx.WizardArrived).Seconds, 1.0, 1.9);
        foreach (var wisp in new[] { Sfx.WispCaught, Sfx.ManaWispCaught })
        {
            Assert.InRange(Of(wisp).Seconds, 0.3, 1.1);
            Assert.True(Power(Of(wisp)) < Power(Of(Sfx.TotemRest)) && Power(Of(wisp)) < Power(Of(Sfx.WizardArrived)));
        }
        // The one of mana is deeper: how often the sound swings through zero in a second.
        double Swings(Clip c) => c.Left.Zip(c.Left.Skip(1)).Take(c.Left.Length / 2).Count(p => p.First < 0 != p.Second < 0) / (c.Seconds / 2);
        Assert.True(Swings(Of(Sfx.ManaWispCaught)) < Swings(Of(Sfx.WispCaught)) * 0.85, $"{Swings(Of(Sfx.ManaWispCaught))} {Swings(Of(Sfx.WispCaught))}");
    }

    [Fact]
    public void Overtime_is_an_alarm_with_a_deep_stroke_at_the_end_and_being_tired_is_the_softer_one()
    {
        double Power(Clip c, double from, double to) => Math.Sqrt(c.Left.Skip((int)(from * Clip.Rate)).Take((int)((to - from) * Clip.Rate)).Average(x => (double)x * x));
        Clip over = SoundBook.Get(new SoundId(Sfx.Overtime)), tired = SoundBook.Get(new SoundId(Sfx.Tired));
        Assert.InRange(over.Seconds, 1.9, 2.9);
        Assert.InRange(tired.Seconds, 1.2, 2.0);
        // The bell rings high from the first moment, the last stroke is deep: how often the sound swings through zero in a second.
        double Swings(double from, double to) { var x = over.Left.Skip((int)(from * Clip.Rate)).Take((int)((to - from) * Clip.Rate)).ToArray(); return x.Zip(x.Skip(1)).Count(p => p.First < 0 != p.Second < 0) / (to - from); }
        Assert.True(Swings(1.6, 1.8) < Swings(0.1, 0.3) * 0.5, $"{Swings(1.6, 1.8)} {Swings(0.1, 0.3)}");
        Assert.True(Power(over, 0, 0.2) > Power(over, 1.5, 1.8) * 0.3, "it is there at once");
        Assert.True(Power(tired, 0.5, 0.8) < Power(over, 1.5, 1.8), "tired is softer");
    }

    [Fact]
    public void Every_sound_is_there_and_none_is_silent_too_loud_or_cut_off()
    {
        var all = SoundBook.All().ToArray();
        Assert.Equal(all.Length, all.Distinct().Count());
        Assert.All(Enum.GetValues<Sfx>(), what => Assert.Contains(all, id => id.What == what));
        Parallel.ForEach(all, id =>
        {
            var clip = SoundBook.Get(id);
            Assert.Equal(clip.Left.Length, clip.Right.Length);
            Assert.InRange(clip.Seconds, 0.02, 4);
            Assert.True(clip.Left.Concat(clip.Right).All(float.IsFinite), id.ToString());
            float most = clip.Left.Concat(clip.Right).Max(Math.Abs);
            Assert.True(most is > 0.05f and < 0.98f, $"{id}: {most}");
            foreach (var side in new[] { clip.Left, clip.Right })
                Assert.True(Math.Abs(side[0]) < 0.01 && Math.Abs(side[^1]) < 0.01, $"{id} clicks at its ends");
        });
    }

    [Fact]
    public void Each_school_sounds_different_and_a_fizzle_is_not_the_cast()
    {
        foreach (bool fast in new[] { false, true })
        {
            var casts = SoundBook.Schools.Select(s => SoundBook.Get(new(Sfx.Cast, s, fast))).ToArray();
            Assert.Equal(casts.Length, casts.Select(c => c.Left.Take(20000).Sum(x => x * x)).Distinct().Count());
            Assert.All(SoundBook.Schools, s => Assert.NotEqual(SoundBook.Get(new(Sfx.Cast, s, fast)).Left.Length, SoundBook.Get(new(Sfx.Fizzle, s, fast)).Left.Length));
        }
        Assert.All(SoundBook.Schools, s => Assert.True(SoundBook.Get(new(Sfx.Cast, s, true)).Seconds < SoundBook.Get(new(Sfx.Cast, s)).Seconds));
    }

    /// <summary>The cast reaches its height as the spell lands, at both speeds.</summary>
    [Theory]
    [InlineData(PlaySpeed.Normal, false)]
    [InlineData(PlaySpeed.Fast, true)]
    public void The_cast_sounds_are_as_long_as_the_way_to_the_landing(PlaySpeed speed, bool fast)
    {
        var view = Views.Duel();
        var step = new DuelStep.Cast(new Seat(0, 0), Views.Spell("fire"), false, CastOutcome.Resolved, Array.Empty<CastHit>(), 0) { Before = view, After = view };
        double landing = StepTiming.Duration(step, speed).TotalSeconds * StepTiming.Contact;
        Assert.InRange(landing, fast ? 0.75 : 1.7, fast ? 0.82 : 1.8);        // 2.9 s casts since 2026-12-25
        var clip = SoundBook.Get(new(Sfx.Cast, "storm", fast));
        int loudest = Enumerable.Range(0, clip.Left.Length / 2205).MaxBy(i => clip.Left.Skip(i * 2205).Take(2205).Sum(x => x * x));
        double waits = DuelSounds.CastWaits(step, speed);
        Assert.Equal(waits, DuelSounds.AtStart(step, speed).Single().After);
        Assert.InRange(waits + loudest * 0.05, landing - 0.22, landing + 0.1);
    }

    [Fact]
    public void An_unknown_school_sounds_like_balance_and_what_makes_no_difference_is_left_out()
    {
        Assert.Equal(new SoundId(Sfx.Cast, "balance", true), SoundBook.Plain(new(Sfx.Cast, "gravy", true)));
        Assert.Equal(new SoundId(Sfx.Impact, "fire"), SoundBook.Plain(new(Sfx.Impact, "Fire", true)));
        Assert.Equal(new SoundId(Sfx.Pip), SoundBook.Plain(new(Sfx.Pip, "fire", true)));
        Assert.Same(SoundBook.Get(new(Sfx.Pip)), SoundBook.Get(new(Sfx.Pip, "ice")));
        Assert.Same(SoundBook.Get(new(Sfx.Pip)), SoundBook.Ready(new(Sfx.Pip)));
    }

    // ---- the mixer ----

    private static Clip Flat(float level, int frames) => new(Enumerable.Repeat(level, frames).ToArray(), Enumerable.Repeat(level, frames).ToArray());

    [Fact]
    public void The_mixer_adds_waits_pans_and_ends()
    {
        var mixer = new Mixer { Volume = 1 };
        var piece = new short[200];
        Assert.False(mixer.Next(piece));
        mixer.Play(Flat(0.1f, 150));
        mixer.Play(Flat(0.2f, 100), after: 50.0 / Clip.Rate);
        Assert.True(mixer.Next(piece));
        Assert.InRange(piece[0], 3200 - 2, 3200 + 2);
        Assert.InRange(piece[99], 3200 - 2, 3200 + 2);
        Assert.InRange(piece[100], 9600 - 2, 9600 + 2);          // frame 50: both
        mixer.Next(piece);
        Assert.InRange(piece[0], 9600 - 2, 9600 + 2);            // frame 100: 50 left of each
        Assert.Equal(0, piece[100]);
        Assert.Equal(0, mixer.Playing);

        mixer.Play(Flat(0.1f, 100), pan: -1);
        mixer.Next(piece);
        Assert.True(piece[0] > 4000 && Math.Abs((int)piece[1]) < 3, $"{piece[0]} {piece[1]}");
    }

    [Fact]
    public void However_much_plays_nothing_is_cut_off_and_off_is_off()
    {
        var mixer = new Mixer { Volume = 1 };
        var piece = new short[200];
        for (int i = 0; i < 60; i++) mixer.Play(Flat(0.5f, 1000));
        Assert.Equal(Mixer.MostAtOnce, mixer.Playing);
        mixer.Next(piece);
        Assert.InRange(piece[0], 25000, 32000);
        mixer.Volume = 0;
        mixer.Next(piece);                                      // it goes down over one piece
        mixer.Next(piece);
        Assert.All(piece, x => Assert.Equal(0, x));
    }

    /// <summary>The biggest step between two samples of the left side, in pieces of 10 ms, from the last sample of the piece before on.</summary>
    private static double BiggestStep(Mixer mixer, short last, int pieces, out short[] piece)
    {
        double most = 0;
        piece = new short[2 * 441];
        for (int p = 0; p < pieces; p++)
        {
            mixer.Next(piece);
            for (int i = 0; i < piece.Length; i += 2) { most = Math.Max(most, Math.Abs(piece[i] - last) / 32000.0); last = piece[i]; }
        }
        return most;
    }

    [Fact]
    public void One_sound_too_many_fades_the_oldest_out_and_does_not_cut_it_off()
    {
        var mixer = new Mixer { Volume = 1 };
        mixer.Play(Flat(0.5f, 44100));
        for (int i = 1; i < Mixer.MostAtOnce; i++) mixer.Play(Flat(0, 44100));
        var piece = new short[2 * 441];
        mixer.Next(piece);
        short before = piece[^2];
        Assert.True(before > 5000);
        mixer.Play(Flat(0, 44100));
        Assert.Equal(Mixer.MostAtOnce, mixer.Playing);          // the one that goes no longer counts
        double step = BiggestStep(mixer, before, 1, out piece);
        Assert.True(step < 0.1, $"a step of {step:0.00}");
        mixer.Next(piece);
        Assert.All(piece, x => Assert.Equal(0, x));             // and after 10 ms it is gone
    }

    [Fact]
    public void Many_sounds_together_are_quieter_not_bent_and_a_few_are_as_loud_as_ever()
    {
        short Loud(int sounds, float level)
        {
            var mixer = new Mixer { Volume = 1 };
            for (int i = 0; i < sounds; i++) mixer.Play(Flat(level, 4410));
            var piece = new short[2 * 441];
            mixer.Next(piece);
            return piece[400];
        }
        Assert.Equal((short)(0.5f * 32000), Loud(1, 0.5f));
        Assert.InRange(Loud(8, 0.07f), 0.56 * 32000 - 2, 0.56 * 32000 + 2);
        Assert.InRange(Loud(24, 0.04f), 0.96 / Math.Sqrt(3) * 32000 - 2, 0.96 / Math.Sqrt(3) * 32000 + 2);     // 0.96 would be bent, this is below 0.6
    }

    [Fact]
    public void Turning_the_sound_down_or_a_crowd_coming_in_makes_no_step()
    {
        var mixer = new Mixer { Volume = 1 };
        mixer.Play(Flat(0.5f, 44100));
        var piece = new short[2 * 441];
        mixer.Next(piece);
        mixer.Volume = 0.25;
        double step = BiggestStep(mixer, piece[^2], 2, out piece);
        Assert.True(step < 0.01, $"a step of {step:0.00}");
        Assert.InRange(piece[^2], 4000 - 2, 4000 + 2);
        for (int i = 0; i < 20; i++) mixer.Play(Flat(0, 44100));
        step = BiggestStep(mixer, piece[^2], 2, out piece);
        Assert.True(step < 0.01, $"a step of {step:0.00}");
        Assert.InRange(piece[^2], 0, 3000);
    }

    [Fact]
    public void A_cast_that_is_skipped_before_it_is_heard_is_never_heard()
    {
        var mixer = new Mixer { Volume = 1 };
        mixer.Play(Flat(0.5f, 4410), after: 0.35, tag: "cast");
        mixer.FadeOut("cast");
        Assert.False(mixer.Next(new short[2 * 441]));
        Assert.Equal(0, mixer.Playing);
    }

    [Fact]
    public void A_skipped_cast_fades_and_the_others_go_on()
    {
        var mixer = new Mixer { Volume = 1 };
        mixer.Play(Flat(0.1f, 44100), tag: "cast");
        mixer.Play(Flat(0.1f, 44100));
        mixer.FadeOut("cast", 0.01);
        var piece = new short[2 * 441];
        mixer.Next(piece);
        Assert.InRange(piece[0], 6400 - 2, 6400 + 2);
        Assert.InRange(piece[440], 4600, 5000);
        mixer.Next(piece);
        Assert.Equal(1, mixer.Playing);
        Assert.InRange(piece[400], 3200 - 2, 3200 + 2);
    }

    // ---- the music ----

    [Fact]
    public void The_music_goes_round_under_the_sounds_with_its_own_volume()
    {
        var mixer = new Mixer { Volume = 1 };
        var piece = new short[2 * 4410];
        mixer.SetMusic(Enumerable.Repeat((short)8192, 2 * 3000).ToArray());
        Assert.True(mixer.Quiet);                       // volume 0: nothing to play
        Assert.False(mixer.Next(piece));
        mixer.MusicVolume = 0.5;
        Assert.False(mixer.Quiet);
        Assert.Equal(0, mixer.Playing);                 // it is not one of the sounds
        Assert.True(mixer.Next(piece));
        Assert.InRange(piece[0], 0, 2);                 // it comes slowly
        Assert.True(piece[^1] > piece[4410]);
        for (int i = 0; i < 12; i++) mixer.Next(piece);
        Assert.All(piece, x => Assert.InRange(x, 3998, 4002));      // a quarter of full, half as loud, over the seam too
        mixer.Play(Flat(0.1f, 4410));
        mixer.Next(piece);
        Assert.InRange(piece[2], 7197, 7203);
        mixer.Volume = 0;                               // the sounds are off, the music is not
        mixer.Play(Flat(0.1f, 4410));
        mixer.Silence();
        mixer.Next(piece);
        Assert.InRange(piece[2], 3998, 4002);
        mixer.Hush(0.5);                                // a fanfare
        for (int i = 0; i < 5; i++) mixer.Next(piece);
        Assert.InRange(piece[^1], 500, 2600);
        for (int i = 0; i < 12; i++) mixer.Next(piece);
        Assert.InRange(piece[^1], 3998, 4002);
        mixer.MusicVolume = 0;
        for (int i = 0; i < 12; i++) mixer.Next(piece);
        Assert.True(mixer.Quiet);
    }

    [Fact]
    public void The_tune_is_whole_never_silent_never_cut_off_and_has_no_seam()
    {
        Assert.Equal(88, Music.Bars);
        foreach (var (name, chords, melody) in Music.Parts)
        {
            Assert.All(chords.Split(' '), c => Assert.InRange(Music.ReadChord(c).Notes.Length, 3, 4));
            if (melody is null) continue;
            var notes = Music.Read(melody);             // throws when a bar is too long or too short
            Assert.True(notes[^1].At + notes[^1].Long <= chords.Split(' ').Length * 6, name);
            Assert.All(notes, n => Assert.InRange(n.Key, 60, 84));
        }
        Assert.Equal("2: 7 11 2", Said("G/D"));
        Assert.Equal("10: 10 2 5", Said("Bb"));

        static string Said(string chord) => Music.ReadChord(chord) is var (bass, notes) ? $"{bass}: {string.Join(' ', notes)}" : "";

        var loop = Music.Loop;
        Assert.Equal(Music.Seconds, loop.Length / 2.0 / Clip.Rate, 2);
        Assert.InRange(Music.Seconds, 100, 130);
        Assert.InRange(loop.Max(x => Math.Abs((int)x)), 8000, 30000);
        for (int second = 0; second < (int)Music.Seconds; second++)
            Assert.InRange(Math.Sqrt(loop.Skip(second * 2 * Clip.Rate).Take(2 * Clip.Rate).Average(x => (double)x * x)), 300, 8000);
        // Where it starts again it goes on as everywhere else.
        Assert.True(Math.Abs(loop[0] - loop[^2]) < 900 && Math.Abs(loop[1] - loop[^1]) < 900, $"{loop[^2]} {loop[0]}, {loop[^1]} {loop[1]}");
    }

    // ---- what is heard when ----

    private static readonly Seat Me = new(0, 0), Foe = new(1, 0), Friend = new(0, 1);

    private static IEnumerable<Sfx> What(IEnumerable<SoundCue> cues) => cues.Select(c => c.Id.What);

    private static CastHit Hit(Seat on, int damage = 0, int healing = 0, int drained = 0, bool crit = false, bool blocked = false, params CombatantEffect[] gained) =>
        new(on, damage, healing, drained, crit, blocked, false, false, false, gained, Array.Empty<CombatantEffect>());

    private static DuelStep.Cast Cast(Seat caster, Spell spell, CastOutcome outcome = CastOutcome.Resolved, params CastHit[] hits)
    {
        var view = Views.Duel();
        return new(caster, spell, false, outcome, hits, 0) { Before = view, After = view };
    }

    [Fact]
    public void My_turn_and_the_end_are_heard_even_at_instant_and_nothing_else_is()
    {
        var view = Views.Duel();
        foreach (var speed in Enum.GetValues<PlaySpeed>())
        {
            Assert.Equal(new[] { Sfx.YourTurn }, What(DuelSounds.AtStart(new DuelStep.ChoosePrompt { Before = view, After = view }, speed)));
            foreach (var (winner, sound) in new[] { ((int?)0, Sfx.Won), (1, Sfx.Lost), (null, Sfx.Drawn) })
                Assert.Equal(new[] { sound }, What(DuelSounds.AtStart(new DuelStep.DuelOver(winner, 3, false) { Before = view, After = view }, speed)));
        }
        Assert.Empty(DuelSounds.AtStart(new DuelStep.DuelOver(null, 3, false) { Before = view, After = view, Ending = DuelEnding.ConnectionLost }, PlaySpeed.Normal));
        Assert.Empty(DuelSounds.AtStart(new DuelStep.PipGained(Me, true) { Before = view, After = view }, PlaySpeed.Instant));
        Assert.Empty(DuelSounds.AtStart(Cast(Me, Views.Spell("fire")), PlaySpeed.Instant));
        Assert.Empty(DuelSounds.AtContact(Cast(Me, Views.Spell("fire"), hits: Hit(Foe, 100)), PlaySpeed.Instant));
    }

    [Fact]
    public void Pips_sound_after_their_kind_and_mine_are_the_loud_ones()
    {
        var view = Views.Duel();
        SoundCue One(DuelStep step) => Assert.Single(DuelSounds.AtStart(step, PlaySpeed.Fast));
        Assert.Equal(Sfx.Pip, One(new DuelStep.PipGained(Me, false) { Before = view, After = view }).Id.What);
        var mine = One(new DuelStep.PipGained(Me, true) { Before = view, After = view });
        var theirs = One(new DuelStep.PipGained(Foe, true) { Before = view, After = view });
        Assert.Equal((Sfx.PowerPip, Sfx.PowerPip), (mine.Id.What, theirs.Id.What));
        Assert.Equal(1, mine.Gain);
        Assert.True(theirs.Gain < 0.3);
        Assert.Equal(Sfx.SchoolPip, One(new DuelStep.PipTurned(Me, "fire") { Before = view, After = view }).Id.What);
        Assert.Equal(Sfx.PipTurned, One(new DuelStep.PipTurned(Me, null) { Before = view, After = view }).Id.What);
        Assert.Equal(Sfx.ShadowPip, One(new DuelStep.ShadowPipGained(Me) { Before = view, After = view }).Id.What);
    }

    [Fact]
    public void A_cast_has_the_sound_of_its_school_and_a_fizzle_its_own()
    {
        Assert.Equal(new SoundId(Sfx.Cast, "ice", true), DuelSounds.AtStart(Cast(Me, Views.Spell("ice")), PlaySpeed.Fast).Single().Id);
        Assert.Equal(new SoundId(Sfx.Cast, "ice"), DuelSounds.AtStart(Cast(Me, Views.Spell("ice")), PlaySpeed.Normal).Single().Id);
        var fizzle = Cast(Foe, Views.Spell("life"), CastOutcome.Fizzled);
        Assert.Equal(new SoundId(Sfx.Fizzle, "life"), DuelSounds.AtStart(fizzle, PlaySpeed.Normal).Single().Id);
        Assert.Empty(DuelSounds.AtContact(fizzle, PlaySpeed.Normal));
        Assert.Equal(new[] { Sfx.Dispel }, What(DuelSounds.AtContact(Cast(Me, Views.Spell("life"), CastOutcome.Countered), PlaySpeed.Normal)));
        Assert.Equal(new[] { Sfx.Delayed }, What(DuelSounds.AtContact(Cast(Me, Views.Spell("life"), CastOutcome.Delayed), PlaySpeed.Normal)));
    }

    [Fact]
    public void A_hit_lands_with_its_school_and_says_critical_blocked_and_ouch()
    {
        var spell = Views.Spell("storm");
        Assert.Equal(new[] { Sfx.Impact }, What(DuelSounds.AtContact(Cast(Me, spell, hits: Hit(Foe, 300)), PlaySpeed.Fast)));
        Assert.Equal(new[] { Sfx.Impact, Sfx.Critical }, What(DuelSounds.AtContact(Cast(Me, spell, hits: Hit(Foe, 600, crit: true)), PlaySpeed.Fast)));
        Assert.Equal(new[] { Sfx.Impact, Sfx.Blocked }, What(DuelSounds.AtContact(Cast(Me, spell, hits: Hit(Foe, 300, crit: true, blocked: true)), PlaySpeed.Fast)));
        Assert.Equal(new[] { Sfx.Impact, Sfx.Ouch }, What(DuelSounds.AtContact(Cast(Foe, spell, hits: Hit(Me, 300)), PlaySpeed.Fast)));
        Assert.Equal(3, DuelSounds.AtContact(Cast(Me, spell, hits: Hit(Foe, 300) with { Strikes = new[] { 100, 100, 100 } }), PlaySpeed.Fast).Count);
    }

    [Fact]
    public void What_a_spell_leaves_is_heard_once_for_each_kind()
    {
        var blade = new CombatantEffect(CombatantEffectKind.Blade, 0.35, new[] { "fire" }, 0, 1);
        var shield = new CombatantEffect(CombatantEffectKind.Shield, -0.5, new[] { "ice" }, 0, 1);
        var spell = Views.Pack.Spells.First(s => !s.IsDamaging && s.Effects.All(e => e is BladeEffect));
        var cues = DuelSounds.AtContact(Cast(Me, spell, hits: new[] { Hit(Me, gained: new[] { blade, blade }), Hit(Friend, gained: new[] { blade, shield }) }), PlaySpeed.Normal);
        Assert.Equal(new[] { Sfx.Blade, Sfx.Shield }, What(cues));
        Assert.True(cues[1].After > cues[0].After);
        Assert.Equal(new[] { Sfx.Heal }, What(DuelSounds.AtContact(Cast(Me, spell, hits: Hit(Me, healing: 200)), PlaySpeed.Normal)));
    }

    /// <summary>Whole duels: every step has an answer, every sound it asks for exists, and nobody is left without a sound when a spell lands.</summary>
    [Theory]
    [InlineData(DuelFormat.PvE, 2)]
    [InlineData(DuelFormat.PvPAlternating, 4)]
    public void Every_step_of_a_duel_has_its_sounds(DuelFormat format, int side)
    {
        for (int seed = 1; seed <= 3; seed++)
        {
            using var session = DuelSession.Start(Views.Pack, new DuelChoices { Seed = seed, Format = format, SideSize = side });
            int turns = 0;
            var auto = new AutoPlayer(session, AutoPlayer.Policy.Sensible, seed);
            auto.Run(TimeSpan.FromSeconds(60), step =>
            {
                foreach (var speed in new[] { PlaySpeed.Normal, PlaySpeed.Fast })
                {
                    var cues = DuelSounds.AtStart(step, speed).Concat(step is DuelStep.Cast c ? DuelSounds.AtContact(c, speed) : Array.Empty<SoundCue>()).ToArray();
                    Assert.All(cues, q => Assert.True(q.Gain is > 0 and <= 1 && q.Pan is >= -1 and <= 1 && q.After is >= 0 and < 1.2, q.ToString()));
                    Assert.All(cues, q => Assert.Contains(SoundBook.Plain(q.Id), SoundBook.All()));
                    if (step is DuelStep.Cast { Outcome: CastOutcome.Resolved } landed) Assert.NotEmpty(DuelSounds.AtContact(landed, speed));
                }
                if (step is DuelStep.ChoosePrompt) turns++;
            });
            Assert.True(turns > 2);
        }
    }
}

/// <summary>A small view to hang steps on.</summary>
internal static class Views
{
    public static ContentPack Pack => SampleContent.StarterPack;

    public static Spell Spell(string school) => Pack.Spells.First(s => s.SchoolId == school && s.IsDamaging && s.Effects.Count == 1);

    public static WizardView Wizard(int team, int place, string school, params CombatantEffect[] effects) =>
        new(new Seat(team, place), $"{school} {team}{place}", school, 50, 1000, 2000, 2, 1, effects, false, team == 0 && place == 0);

    public static DuelView Duel(params WizardView[] wizards)
    {
        if (wizards.Length == 0) wizards = new[] { Wizard(0, 0, "fire"), Wizard(0, 1, "life"), Wizard(1, 0, "ice"), Wizard(1, 1, "storm") };
        return new(2, 0, DuelFormat.PvPAlternating, wizards.Select(w => w.Seat).ToArray(), new Seat(0, 0), wizards, Array.Empty<CardView>(), 20, 4);
    }
}
