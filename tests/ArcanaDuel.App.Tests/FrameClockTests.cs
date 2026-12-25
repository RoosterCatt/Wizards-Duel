using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using ArcanaDuel.App.Ui;

namespace ArcanaDuel.App.Tests;

/// <summary>A duel moves with every picture the screen shows (user 2026-12-24: 60 a second). A timer of 16 ms came only 20 to 40 times a second.</summary>
public class FrameClockTests
{
    [Fact]
    public void It_ticks_once_in_every_frame_and_not_after_a_stop() => Sta.Run(() =>
    {
        var clock = new FrameClock();
        int ticks = 0, frames = 0, late = 0, before = 0;
        clock.Tick += () => ticks++;
        // A frame that begins without a tick since the last one is a picture on which nothing moved.
        void Frame(object? sender, EventArgs e) { if (frames++ > 0 && ticks == before) late++; before = ticks; }
        clock.Start();
        CompositionTarget.Rendering += Frame;
        try
        {
            Assert.True(clock.IsEnabled);
            Assert.True(Sta.Pump(() => frames >= 40, TimeSpan.FromSeconds(20)));
            Assert.Equal(0, late);
            Assert.InRange(ticks, 39, 42);
            clock.Stop();
            int then = ticks;
            Assert.True(Sta.Pump(() => frames >= 60, TimeSpan.FromSeconds(20)));
            Assert.Equal((then, false), (ticks, clock.IsEnabled));
        }
        finally { CompositionTarget.Rendering -= Frame; clock.Stop(); }
    });

    [Fact]
    public void It_goes_on_when_no_frames_come() => Sta.Run(() =>
    {
        // A window that is put away gets none, and the duel of the others does not wait for it.
        var clock = new FrameClock { Frames = false };
        int ticks = 0;
        clock.Tick += () => ticks++;
        clock.Start();
        try { Assert.True(Sta.Pump(() => ticks >= 5, TimeSpan.FromSeconds(10))); }
        finally { clock.Stop(); }
    });
}
