using ArcanaDuel.App.Logic;
using ArcanaDuel.Gl2D.Sound;
using ArcanaDuel.Play.Sound;

namespace ArcanaDuel.Gl2D.Tests.Sound;

/// <summary>GlSounds is silent until <c>TurnOn</c> (never called here: a test must make no noise) and still tells a test what would be heard.</summary>
[Collection("GlSounds")]
public class GlSoundsTests
{
    [Fact]
    public void Before_it_is_turned_on_it_plays_nothing_and_says_what_it_would_have_played()
    {
        var heard = new List<SoundCue>();
        GlSounds.Heard = heard.Add;
        try
        {
            GlSounds.Play(Sfx.Click);
            GlSounds.Play(new[] { new SoundCue(new SoundId(Sfx.Hover), 0.5), new SoundCue(new SoundId(Sfx.Won)) });
            GlSounds.EndCast();
        }
        finally { GlSounds.Heard = null; }
        Assert.Equal(new[] { Sfx.Click, Sfx.Hover, Sfx.Won }, heard.Select(c => c.Id.What));
        Assert.Equal(0.5, heard[1].Gain);
    }

    [Fact]
    public void Volumes_stay_between_0_and_1()
    {
        double volume = GlSounds.Volume, music = GlSounds.MusicVolume;
        try
        {
            GlSounds.Volume = 7;
            GlSounds.MusicVolume = -3;
            Assert.Equal(1, GlSounds.Volume);
            Assert.Equal(0, GlSounds.MusicVolume);
        }
        finally { (GlSounds.Volume, GlSounds.MusicVolume) = (volume, music); }
    }

    [Fact]
    public void A_slider_is_heard_at_once_and_kept_when_the_mouse_lets_go()
    {
        double volume = GlSounds.Volume, music = GlSounds.MusicVolume;
        var chosen = new List<double>();
        var heard = new List<Sfx>();
        GlSounds.VolumeChosen = chosen.Add;
        GlSounds.MusicVolumeChosen = v => chosen.Add(100 + v);
        GlSounds.Heard = c => heard.Add(c.Id.What);
        try
        {
            GlSounds.Set(.6, music: false, keep: false);
            Assert.Equal(0.6, GlSounds.Volume);
            Assert.Empty(chosen);
            GlSounds.Set(.25, music: false, keep: true);
            GlSounds.Set(.8, music: true, keep: true);
            Assert.Equal(0.25, GlSounds.Volume);
            Assert.Equal(0.8, GlSounds.MusicVolume);
        }
        finally
        {
            (GlSounds.VolumeChosen, GlSounds.MusicVolumeChosen, GlSounds.Heard) = (null, null, null);
            (GlSounds.Volume, GlSounds.MusicVolume) = (volume, music);
        }
        Assert.Equal(new[] { 0.25, 100.8 }, chosen);
        Assert.Equal(new[] { Sfx.Click }, heard);
    }

    [Fact]
    public void The_sounds_and_songs_of_walking_are_built_into_the_program_and_can_be_read()
    {
        var program = typeof(GlSounds).Assembly;
        var book = WalkBook.In(program);
        Assert.Empty(book.Get("loop fountain"));                         // asked for the first time: it is read beside the game, nobody waits
        Assert.True(SpinWait.SpinUntil(() => book.Get("loop fountain").Count == 1 && book.Get("step snow").Count >= 6, 20_000));
        Assert.Equal(4, Jukebox.Songs(program).Count(s => s.StartsWith("Walk/", StringComparison.Ordinal)));
        Assert.Null(GlSounds.Walk);                                      // tests are silent
    }

    [Fact]
    public void Every_sound_of_a_duel_is_built_into_the_program_as_a_recording_but_the_clocks_beep()
    {
        var program = typeof(GlSounds).Assembly;
        Assert.Equal(new[] { new SoundId(Sfx.ClockBeep) }, SoundBook.All().Where(id => SoundBook.Recorded(program, id) is null));
        Assert.Null(SoundBook.Recorded(typeof(SoundBook).Assembly, new SoundId(Sfx.Pip)));       // control: a program without the folder
    }
}
