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
    public void Volumes_stay_between_0_and_1_and_the_levels_match_the_WPF_sound_button()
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

        Assert.Equal(new[] { "off", "quiet", "medium", "loud" }, GlSounds.Levels.Select(l => l.Name));
        Assert.Equal(new[] { 0.0, 0.25, 0.5, 0.8 }, GlSounds.Levels.Select(l => l.Volume));
        Assert.Equal(0, GlSounds.LevelOf(0.05));
        Assert.Equal(2, GlSounds.LevelOf(0.5));
        Assert.Equal(3, GlSounds.LevelOf(1));
    }

    [Fact]
    public void Choosing_a_level_sets_the_volume_tells_the_settings_and_clicks()
    {
        double volume = GlSounds.Volume, music = GlSounds.MusicVolume;
        var chosen = new List<double>();
        var heard = new List<Sfx>();
        GlSounds.VolumeChosen = chosen.Add;
        GlSounds.MusicVolumeChosen = v => chosen.Add(100 + v);
        GlSounds.Heard = c => heard.Add(c.Id.What);
        try
        {
            GlSounds.Choose(1);
            GlSounds.Choose(3, music: true);
            Assert.Equal(0.25, GlSounds.Volume);
            Assert.Equal(0.8, GlSounds.MusicVolume);
        }
        finally
        {
            (GlSounds.VolumeChosen, GlSounds.MusicVolumeChosen, GlSounds.Heard) = (null, null, null);
            (GlSounds.Volume, GlSounds.MusicVolume) = (volume, music);
        }
        Assert.Equal(new[] { 0.25, 100.8 }, chosen);
        Assert.Equal(new[] { Sfx.Click, Sfx.Click }, heard);
    }
}
