using ArcanaDuel.Play.Careers;
using ArcanaDuel.Play.Sound;

namespace ArcanaDuel.Play.Tests;

/// <summary>The sound of walking in the 3D career mode: which steps, from which side, how loud, and that nothing clicks, piles up or goes on after it should be quiet.</summary>
public class WalkSoundsTests
{
    private const double Tick = 1 / 60.0;
    private static readonly WalkSource[] Nothing = Array.Empty<WalkSource>();
    private static readonly string Folder = Path.Combine(Root(), "SoundsWalk");

    private static string Root()
    {
        var at = new DirectoryInfo(AppContext.BaseDirectory);
        while (at is not null && !Directory.Exists(Path.Combine(at.FullName, "SoundsWalk"))) at = at.Parent;
        return at?.FullName ?? throw new InvalidOperationException("The folder SoundsWalk is missing.");
    }

    private static WalkBook Real() => new(Directory.GetFiles(Folder, "*.ogg").Select(f => Path.GetFileNameWithoutExtension(f)!), n => File.ReadAllBytes(Path.Combine(Folder, n + ".ogg")), wait: true);

    private static Clip Tone(double hz, double seconds, float loud = 0.3f)
    {
        var d = Enumerable.Range(0, (int)(seconds * Clip.Rate)).Select(i => loud * (float)Math.Sin(2 * Math.PI * hz * i / Clip.Rate)).ToArray();
        return new Clip(d, d);
    }

    /// <summary>Ears that hear a tone for each sound that is asked for, and write down which.</summary>
    private sealed class Ears
    {
        public readonly Mixer Mixer = new() { Volume = 1 };
        public readonly List<string> Asked = new();
        public readonly WalkSounds Walk;
        public double Way;
        private readonly HashSet<string> _silent;

        public Ears(params string[] silent)
        {
            _silent = new(silent);
            Walk = new WalkSounds(Mixer, n => { Asked.Add(n); return _silent.Any(s => n.StartsWith(s, StringComparison.Ordinal)) ? Array.Empty<Clip>() : new[] { Tone(441, n.StartsWith("loop", StringComparison.Ordinal) || n.StartsWith("air", StringComparison.Ordinal) ? 1 : 0.2), Tone(300, 0.2) }; }, () => { }, 5);
        }

        /// <summary>Goes on for so long, and gives how loud left and right were in the last part of it.</summary>
        public (double Left, double Right) Go(double seconds, string place = "arc-1", string ground = "stones", double x = 0, double z = 0, double turn = 0, double speed = 0, params WalkSource[] around)
        {
            double left = 0, right = 0;
            int all = (int)Math.Round(seconds / Tick), n = 0;
            var piece = new short[735 * 2];
            for (int i = 0; i < all; i++)
            {
                Way += speed * Tick;
                Walk.Tick(new WalkHeard(place, ground, x, z, turn, Way, speed > 0, around), Tick);
                Mixer.Next(piece);
                if (i < all / 2) continue;
                n += 735;
                for (int k = 0; k < piece.Length; k += 2) (left, right) = (left + (double)piece[k] * piece[k], right + (double)piece[k + 1] * piece[k + 1]);
            }
            return (Math.Sqrt(left / n), Math.Sqrt(right / n));
        }
    }

    [Theory]
    [InlineData(0, 0, 500, 1), InlineData(0, 0, -500, -1), InlineData(90, 500, 0, -1), InlineData(90, -500, 0, 1), InlineData(180, 0, 500, -1), InlineData(270, 500, 0, 1)]
    public void What_is_on_the_right_is_heard_on_the_right_whichever_way_one_looks(double turn, double x, double z, int side)
    {
        var (gain, pan, _) = WalkSounds.Ear(0, 0, turn, x, z, 2000);
        Assert.True(gain > 0);
        Assert.Equal(side, Math.Sign(pan));
        Assert.True(Math.Abs(pan) > .7);
    }

    [Fact]
    public void Near_is_louder_than_far_and_behind_is_duller_and_the_end_of_the_range_is_silent()
    {
        double[] gains = new[] { 0.0, 200, 600, 1200, 1900 }.Select(d => WalkSounds.Ear(0, 0, 0, d, 0, 2000).Gain).ToArray();
        Assert.Equal(gains.OrderDescending(), gains);
        Assert.Equal(1, gains[0], 3);
        Assert.True(gains[^1] < .03);
        Assert.Equal(0, WalkSounds.Ear(0, 0, 0, 2000, 0, 2000).Gain);
        var (ahead, _, open) = WalkSounds.Ear(0, 0, 0, 800, 0, 2000);
        var (behind, pan, dull) = WalkSounds.Ear(0, 0, 0, -800, 0, 2000);
        Assert.True(behind < ahead && dull < open);
        Assert.Equal(0, pan, 6);
        Assert.InRange(Math.Abs(WalkSounds.Ear(0, 0, 0, 0, 5, 2000).Pan), 0, .05);        // to walk right past something is no jump from ear to ear
    }

    [Fact]
    public void A_step_comes_every_three_hundred_units_and_none_while_standing()
    {
        var ears = new Ears("air");
        ears.Go(1);
        Assert.DoesNotContain(ears.Asked, n => n.StartsWith("step", StringComparison.Ordinal));
        ears.Go(4, speed: 900);
        Assert.InRange(ears.Asked.Count(n => n == "step stones"), 12, 13);        // three a second, and the first one soon
        int before = ears.Asked.Count;
        ears.Go(1);
        Assert.Equal(before, ears.Asked.Count);
    }

    [Fact]
    public void A_step_is_heard_when_the_drawn_foot_is_down()
    {
        var ears = new Ears("air");
        var at = new List<double>();
        ears.Way = 70;
        for (int i = 0; i < 200; i++)
        {
            int before = ears.Asked.Count;
            ears.Go(Tick, speed: i is > 80 and < 100 ? 0 : 900);
            if (ears.Asked.Skip(before).Any(n => n.StartsWith("step", StringComparison.Ordinal))) at.Add(ears.Way);
        }
        Assert.InRange(at.Count, 7, 9);
        Assert.All(at, way => Assert.True(way % 300 < 15.01, $"{way}"));        // at most one picture late
    }

    [Fact]
    public void A_sound_that_comes_once_moves_with_the_turning_head_and_ends_by_itself()
    {
        var mixer = new Mixer { Volume = 1 };
        var stay = mixer.Keep(Tone(441, 1), once: true);
        (double, double) Next()
        {
            var piece = new short[8820 * 2];
            mixer.Next(piece);
            return (piece.Where((_, i) => i % 2 == 0).Max(v => (int)v), piece.Where((_, i) => i % 2 == 1).Max(v => (int)v));
        }
        stay.To(1, -.85);
        var (left, right) = Next();
        Assert.True(left > right * 3);
        stay.To(1, .85);
        for (int i = 0; i < 3; i++) (left, right) = Next();
        Assert.True(right > left * 3, $"{left} {right}");
        Assert.False(stay.Done);
        Next(); Next();
        Assert.True(stay.Done && mixer.Quiet);
        stay.To(1);
        Assert.True(mixer.Quiet);
    }

    [Fact]
    public void The_music_makes_room_while_one_walks_and_is_full_again_after()
    {
        var ears = new Ears("air", "step");
        ears.Mixer.MusicVolume = 1;
        ears.Mixer.ChangeMusic(Enumerable.Repeat((short)8000, 88200).ToArray());
        short Now() { var piece = new short[88200 * 2]; ears.Mixer.Next(piece); return piece[^1]; }
        int full = Now();
        ears.Go(.1);
        Assert.InRange(Now() / (double)full, .68, .72);
        ears.Walk.Stop();
        Assert.Equal(full, Now());
    }

    [Fact]
    public void Every_house_has_an_air_of_its_own_and_the_music_is_quieter_in_it()
    {
        var book = Real();
        foreach (var (room, air) in new[] { ("in-hat", "in hat"), ("in-books", "in books"), ("in-castle", "in castle"), ("in-manor", "in manor"), ("in-barn", "in barn"), ("in-tent", "in tent"), ("in-teapot", "in tea"), ("in-world", "in laundry"), ("in-something-new", "in hat") })
        {
            Assert.Equal(air, WalkSounds.AirOf(room));
            Assert.Single(book.Get(air));
        }
        var ears = new Ears();
        ears.Go(.1, place: "toaster-peak");
        double outside = ears.Mixer.MusicShare;
        ears.Go(.1, place: "in-hat");
        Assert.True(ears.Mixer.MusicShare < outside);
        ears.Go(.1, place: "toaster-peak");
        Assert.Equal(outside, ears.Mixer.MusicShare);
    }

    [Fact]
    public void A_door_is_heard_through_the_change_of_the_place()
    {
        var ears = new Ears("air", "in ");
        ears.Go(.1, place: "toaster-peak");
        Assert.True(ears.Walk.Once("door open"));
        Assert.True(ears.Go(.1, place: "in-hat").Left > 500);
    }

    [Fact]
    public void Everybody_says_hello_in_a_voice_of_their_own()
    {
        var voices = Enumerable.Range(1, 5).Select(i => Tone(i * 50, .5)).ToArray();
        int Voice(string who)
        {
            var mixer = new Mixer { Volume = 1 };
            Assert.True(new WalkSounds(mixer, n => n == "once hello" ? voices : Array.Empty<Clip>(), () => { }, 1).Once("hello:" + who));
            var piece = new short[2 * Clip.Rate / 5];
            mixer.Next(piece);
            return Enumerable.Range(1, piece.Length / 2 - 1).Count(i => piece[2 * i] >= 0 && piece[2 * i - 2] < 0);
        }
        var heard = new[] { "fire", "ice", "storm", "myth", "life", "death", "balance" }.Select(s => Voice("trainer-" + s)).ToArray();
        Assert.Equal(heard[0], Voice("trainer-fire"));
        Assert.True(heard.Distinct().Count() >= 3, string.Join(" ", heard));
    }

    [Fact]
    public void A_sound_that_is_still_being_read_comes_a_moment_later_but_not_much_later()
    {
        bool there = false;
        var mixer = new Mixer();
        var walk = new WalkSounds(mixer, n => there && n == "once colour" ? new[] { Tone(441, .2) } : Array.Empty<Clip>(), () => { }, 1);
        var here = new WalkHeard("arc-1", "stones", 0, 0, 0, 0, false, Nothing);
        Assert.False(walk.Once("colour"));
        walk.Tick(here, Tick);
        Assert.Equal(0, mixer.Playing);
        there = true;
        walk.Tick(here, Tick);
        walk.Tick(here, Tick);
        Assert.Equal(1, mixer.Playing);
        there = false;
        walk.Once("colour");
        Thread.Sleep(300);
        there = true;
        walk.Tick(here, Tick);
        Assert.Equal(1, mixer.Playing);
    }

    [Fact]
    public void The_colouring_spell_swells_and_is_brightest_when_the_colour_is_there()
    {
        var takes = Real().Get("once colour");
        Assert.Equal(3, takes.Count);
        foreach (var c in takes)
        {
            double Loud(double from, double to) => Math.Sqrt(c.Left[(int)(from * Clip.Rate)..(int)(to * Clip.Rate)].Average(v => (double)v * v));
            Assert.True(Loud(.1, .4) < Loud(.8, 1.1) && Loud(.8, 1.1) < Loud(1.5, 1.9), $"{Loud(.1, .4)} {Loud(.8, 1.1)} {Loud(1.5, 1.9)}");
            Assert.True(Loud(c.Seconds - .3, c.Seconds - .05) < Loud(1.5, 1.9) * .2);
        }
        Assert.Single(Real().Get("once door open"));
        Assert.Single(Real().Get("once door locked"));
        Assert.Single(Real().Get("once world door"));
        Assert.Equal(5, Real().Get("once hello").Count);
        Assert.Single(Real().Get("once door shut"));
    }

    [Fact]
    public void The_recall_goes_away_and_comes_out_again_and_the_mark_is_short_and_softer()
    {
        var recall = Assert.Single(Real().Get("once recall"));
        var mark = Assert.Single(Real().Get("once mark"));
        static double Loud(Clip c, double from, double to) => Math.Sqrt(c.Left[(int)(from * Clip.Rate)..(int)(to * Clip.Rate)].Average(v => (double)v * v));
        Assert.True(Loud(recall, .6, .7) < Loud(recall, .1, .4) * .5 && Loud(recall, .6, .7) < Loud(recall, .72, .9) * .5, "gone in between");
        Assert.InRange(recall.Seconds, 1, 2.2);
        Assert.InRange(mark.Seconds, .5, 1.5);
        Assert.True(mark.Left.Max(Math.Abs) < recall.Left.Max(Math.Abs));
        foreach (var c in new[] { mark, recall }) Assert.True(Math.Abs(c.Left[0]) < .01 && Math.Abs(c.Left[^1]) < .01, "no click");
    }

    [Fact]
    public void After_a_long_stumble_there_is_one_step_and_not_ten()
    {
        var ears = new Ears("air");
        ears.Go(.5, speed: 900);
        int before = ears.Asked.Count;
        ears.Way += 3000;
        ears.Go(Tick, speed: 900);
        Assert.Equal(before + 1, ears.Asked.Count);
    }

    [Theory]
    [InlineData("toaster-peak", "stones", "stones"), InlineData("freezer-fjord", "grass", "snow"), InlineData("sandbox-desert", "grass", "sand"), InlineData("salad-garden", "grass", "grass")]
    [InlineData("in-hat", "wood", "wood"), InlineData("in-hat", "carpet", "carpet"), InlineData("in-books", "grass", "wood"), InlineData("in-castle", "grass", "stones"), InlineData("in-world", "grass", "stones"), InlineData("in-barn", "grass", "sand"), InlineData("in-bigtop", "grass", "sand")]
    [InlineData("arc-5", "paper", "paper"), InlineData("bathtub-bay", "wood", "wood"), InlineData("rusty-fairground", "earth", "earth"), InlineData("nowhere", "something new", "earth"), InlineData("nowhere", "grass", "grass")]
    public void Every_ground_has_its_step(string place, string ground, string step) => Assert.Equal(step, WalkSounds.StepFor(place, ground));

    [Fact]
    public void A_fountain_is_heard_from_its_side_and_moves_to_the_other_when_one_turns_round()
    {
        var ears = new Ears("air");
        var fountain = new WalkSource("fountain", 0, 700);
        var (left, right) = ears.Go(1.5, around: fountain);
        Assert.True(right > left * 3 && right > 200, $"{left} {right}");
        (left, right) = ears.Go(1.5, turn: 180, around: fountain);
        Assert.True(left > right * 3, $"{left} {right}");
        double near = left;
        (left, _) = ears.Go(1.5, z: -1000, turn: 180, around: fountain);
        Assert.InRange(left, 1, near * .6);
        Assert.Equal((0, 0), ears.Go(1.5, z: -3000, around: fountain));
    }

    [Fact]
    public void A_pond_is_heard_at_its_edge_and_nowhere_else()
    {
        var ponds = PlaceLayout.Of(CareerMap.Square).Things.Where(t => t.Name.StartsWith("pond_", StringComparison.Ordinal)).ToArray();
        Assert.Equal(7, ponds.Length);      // one for each trainer
        foreach (var p in ponds)
        {
            var voice = WalkSounds.VoiceOf(p.Name, CareerMap.Square);
            Assert.Equal("loop pond", voice?.Sound);
            double edge = WalkSounds.Ear(p.X - 320, p.Z, 0, p.X, p.Z, voice!.Range).Gain * voice.Loud, street = WalkSounds.Ear(p.X - 1300, p.Z, 0, p.X, p.Z, voice.Range).Gain;
            Assert.InRange(edge, .08, .2);      // softer than the steps
            Assert.Equal(0, street);
        }
    }

    [Fact]
    public void A_whole_wood_of_the_same_thing_is_not_louder_than_two_of_them()
    {
        var two = new Ears("air").Go(1.5, around: new[] { new WalkSource("fountain", 500, 0), new WalkSource("fountain", 500, 1) });
        var many = new Ears("air").Go(1.5, around: Enumerable.Range(0, 60).Select(i => new WalkSource("fountain", 500, i)).ToArray());
        Assert.InRange(many.Left, two.Left * .3, two.Left * 1.8);        // they do not run in step, so a little more or less
    }

    [Fact]
    public void Leaving_the_screen_ends_everything_and_coming_back_brings_it_again()
    {
        var ears = new Ears();
        var fountain = new WalkSource("fountain", 300, 0);
        Assert.True(ears.Go(1.5, place: "bathtub-bay", around: fountain).Left > 100);
        ears.Walk.Stop();
        var piece = new short[44100 * 4];
        ears.Mixer.Next(piece);
        Assert.True(ears.Mixer.Quiet);
        Assert.False(ears.Mixer.Next(piece));
        Assert.True(ears.Go(1.5, place: "bathtub-bay", around: fountain).Left > 100);
    }

    [Fact]
    public void Turning_quickly_and_crossing_into_another_place_make_no_click()
    {
        var ears = new Ears("step");
        var heard = new List<short>();
        var piece = new short[735 * 2];
        for (int i = 0; i < 240; i++)
        {
            ears.Walk.Tick(new WalkHeard(i < 160 ? "bathtub-bay" : "freezer-fjord", "wood", 0, 0, i * 45, 0, false, new[] { new WalkSource("fountain", 300, 300) }), Tick);
            ears.Mixer.Next(piece);
            heard.AddRange(piece.Where((_, k) => k % 2 == 0));
        }
        Assert.True(heard.Max(v => Math.Abs((int)v)) > 1500);
        // The tones themselves move by 0.063 of their height from one sample to the next; a click would be a jump far beyond that.
        Assert.True(heard.Zip(heard.Skip(1)).Max(p => Math.Abs(p.First - p.Second)) < heard.Max(v => Math.Abs((int)v)) * .1);
    }

    [Fact]
    public void All_places_and_all_things_that_sound_have_their_recordings()
    {
        var book = Real();
        foreach (var place in CareerMap.All)
        {
            var asked = new HashSet<string>();
            var walk = new WalkSounds(new Mixer(), n => { if (!n.StartsWith("once ", StringComparison.Ordinal)) asked.Add(n); return Array.Empty<Clip>(); }, () => { }, 1);
            foreach (string ground in new[] { "stones", "wood", "earth", "paper", "grass", "water", "carpet" })
                Assert.True(book.Get("step " + WalkSounds.StepFor(place.Id, ground)).Count >= 6, ground);
            walk.Tick(new WalkHeard(place.Id, "stones", 0, 0, 0, 0, false, Nothing), 1);
            Assert.Equal(place.Kind == PlaceKind.Arc ? 0 : 1, asked.Count);       // an arc has the air of its house from the jukebox
            Assert.All(asked, n => Assert.Single(book.Get(n)));
        }
        foreach (string kind in new[] { "fountain", "wishfount", "bathtub", "bubble1", "toaster", "stove", "teapote88aa8", "fridge", "socket", "wheel", "barrel7a4a6a", "bigpencil7348c4", "totem", "castle", "bigtop", "stall3f9e49", "bigbook", "books", "enemy", "boss", "chest", "crystal1_9fe0ff", "ferris", "stage", "barn", "door", "hearth.wall", "kettle", "deadtree", "tree1_58b34a", "clock" })
            Assert.True(WalkSounds.VoiceOf(kind, CareerMap.Square) is { } v && v.Range <= WalkSounds.Farthest && book.Get(v.Sound).Count > 0, kind);
        Assert.NotNull(WalkSounds.VoiceOf("mush2_8f6bff", "snoozing-hollow"));
        Assert.True(book.Get("now frog").Count > 0);
        Assert.Null(WalkSounds.VoiceOf("castle", "sandbox-desert"));
        Assert.Null(WalkSounds.VoiceOf("tuft1", "arc-1"));
    }

    [Fact]
    public void The_recordings_are_neither_silent_nor_too_loud_and_go_round_without_a_click()
    {
        var book = Real();
        foreach (string name in Directory.GetFiles(Folder, "*.ogg").Select(f => Path.GetFileNameWithoutExtension(f)!))
        {
            var clips = book.Get(name);
            Assert.NotEmpty(clips);
            foreach (var c in clips)
            {
                Assert.InRange(c.Left.Max(Math.Abs), .05f, 1f);
                // What goes round: the seam is no bigger a step than others in it. What does not: it begins and ends with nothing.
                float seam = Math.Abs(c.Left[0] - c.Left[^1]), usual = c.Left.Zip(c.Left.Skip(1)).Max(p => Math.Abs(p.First - p.Second));
                if (name.StartsWith("loop", StringComparison.Ordinal) || name.StartsWith("air", StringComparison.Ordinal) || name.StartsWith("in ", StringComparison.Ordinal)) Assert.True(seam <= usual + .003, $"{name}: {seam} {usual}");
                else Assert.True(Math.Abs(c.Left[0]) < .02 && Math.Abs(c.Left[^1]) < .02, $"{name}: {c.Left[0]} {c.Left[^1]}");
            }
        }
    }

    [Fact]
    public void The_square_and_the_islands_have_songs_to_walk_to_and_nothing_else_changes()
    {
        string[] plain = { "Arc 1 - Manor/Combat 1 - One.ogg", "Arc 1 - Manor/Explore 1 - A.ogg", "Menu/1 - Main.ogg", "Menu/4 - Friends by the Fire.ogg" };
        string[] songs = plain.Concat(new[] { "Walk/Island 1 - I.ogg", "Walk/Square 1 - S.ogg" }).ToArray();
        SongScene square = new(SongPlace.Lobby, At: CareerMap.Square), island = new(SongPlace.Explore, 1, At: "toaster-peak"), arc = new(SongPlace.Explore, 1, At: "arc-1");
        Assert.Equal(new[] { "Walk/Square 1 - S.ogg", "Menu/1 - Main.ogg", "Menu/4 - Friends by the Fire.ogg" }, Jukebox.Fitting(songs, square));
        Assert.Equal(new[] { "Walk/Island 1 - I.ogg", "Arc 1 - Manor/Explore 1 - A.ogg" }, Jukebox.Fitting(songs, island));
        foreach (var scene in new[] { arc, new SongScene(SongPlace.Explore, 1), new SongScene(SongPlace.Lobby), new SongScene(SongPlace.Menu), new SongScene(SongPlace.Fight, 1, At: "toaster-peak") })
            Assert.Equal(Jukebox.Fitting(plain, scene), Jukebox.Fitting(songs, scene));
    }

    [Fact]
    public void Steps_stay_below_the_music_and_the_air_below_the_steps()
    {
        // Measured with the real recordings, as the game mixes them.
        var book = Real();
        double Loud(string place, string ground, double speed)
        {
            var mixer = new Mixer { Volume = 1 };
            var walk = new WalkSounds(mixer, book.Get, () => { }, 3);
            var piece = new short[735 * 2];
            double sum = 0, way = 0;
            for (int i = 0; i < 480; i++)
            {
                way += speed * Tick;
                walk.Tick(new WalkHeard(place, ground, 0, 0, 0, way, speed > 0, Nothing), Tick);
                mixer.Next(piece);
                if (i >= 120) sum += piece.Sum(v => (double)v * v);
            }
            return 10 * Math.Log10(sum / (360 * 1470) / (32768.0 * 32768) + 1e-12);
        }
        foreach (string ground in new[] { "stones", "earth", "leaves", "sand", "snow", "wood", "carpet", "paper", "water" }) Assert.InRange(Loud("arc-1", ground, 900), -42, -23);        // evened out for the ear: the low ones (wood, carpet) measure more here than they sound
        foreach (var place in CareerMap.All.Where(p => p.Kind != PlaceKind.Arc)) Assert.InRange(Loud(place.Id, "stones", 0), -46, -30);
    }
}
