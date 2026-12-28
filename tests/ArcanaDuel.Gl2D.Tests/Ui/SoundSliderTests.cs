using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Gl2D.Sound;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Tests.Ui;

[Collection("GlSounds")]
public class SoundSliderTests
{
    [Fact]
    public void Dragging_goes_through_every_percent_and_is_saved_once()
    {
        var (sound, music) = (GlSounds.Volume, GlSounds.MusicVolume);
        var (chose, musicChose) = (GlSounds.VolumeChosen, GlSounds.MusicVolumeChosen);
        try
        {
            var kept = new List<double>();
            GlSounds.VolumeChosen = _ => Assert.Fail("the music slider was moved");
            GlSounds.MusicVolumeChosen = kept.Add;
            GlSounds.MusicVolume = .5;
            var slider = new SoundButton(music: true) { Width = 196, Height = 60, Margin = new Thickness(0) };
            // drawn twice as large, as a page on a large window is: the mouse has to be measured on what is seen
            var host = new UiHost { Root = new PartScale(slider, PartScale.Fixed(2)) };
            host.Layout(800, 300);
            int let = 0;
            slider.LetGo += () => let++;
            void Mouse(WindowEventKind kind, double at) => host.Dispatch(new WindowEvent(kind, X: (int)(2 * VolumeSlide.Knob(at, 196, 60)), Y: 80, Button: MouseButton.Left));
            Mouse(WindowEventKind.MouseDown, .3);
            Assert.InRange(GlSounds.MusicVolume, .29, .31);
            Mouse(WindowEventKind.MouseMove, .67);
            Assert.InRange(GlSounds.MusicVolume, .66, .68);
            Assert.Empty(kept);
            host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, X: 790, Y: 290, Button: MouseButton.Left));       // past the end, the knob stays in the hand
            Assert.Equal(1, GlSounds.MusicVolume);
            Mouse(WindowEventKind.MouseUp, 1);
            Assert.Equal(new[] { 1.0 }, kept);
            Assert.Equal(("Music: 100%", 1), (slider.Text, let));
            Mouse(WindowEventKind.MouseMove, .2);                                                                       // let go: nothing more happens
            Assert.Equal(1, GlSounds.MusicVolume);
            slider.OffOrOn();
            Assert.Equal("Music: 0%", slider.Text);
            slider.OffOrOn();
            Assert.Equal("Music: 100%", slider.Text);
        }
        finally { (GlSounds.Volume, GlSounds.MusicVolume, GlSounds.VolumeChosen, GlSounds.MusicVolumeChosen) = (sound, music, chose, musicChose); }
    }

    [Fact]
    public void The_ends_can_be_reached_and_the_wheel_goes_in_steps_of_five()
    {
        foreach (var (w, h) in new[] { (126.0, 36.0), (131, 40), (250, 74) })
        {
            Assert.Equal((0, 1), (VolumeSlide.At(0, w, h), VolumeSlide.At(w, w, h)));
            for (int p = 0; p <= 100; p++) Assert.InRange(VolumeSlide.At(VolumeSlide.Knob(p / 100.0, w, h), w, h), p / 100.0 - .0101, p / 100.0 + .0101);
        }
        Assert.Equal(.85, VolumeSlide.Turn(.8, 1), 6);
        Assert.Equal(.75, VolumeSlide.Turn(.8, -1), 6);
        Assert.Equal((0, 1), (VolumeSlide.Turn(.02, -1), VolumeSlide.Turn(1, 1)));
        Assert.Equal("Sound: 37%", VolumeSlide.Words(.37, false));
    }
}
