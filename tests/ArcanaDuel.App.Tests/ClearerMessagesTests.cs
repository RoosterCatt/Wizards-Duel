using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Tests;

/// <summary>A boss's words over it (playtest of 0.8.4.4: gone after 2.2 s, too fast to read): they stay as long as <see cref="StepTiming.MessageTime"/> says, wrap, stay
/// inside the circle, and a second one does not cover the first.</summary>
public sealed class ClearerMessagesTests
{
    private const string Long = "I turn a page: a small trap of one school on each of you. When 3 of that school hang anywhere, I read out its big spell instead.",
        Next = "Every wizard has used a creature card: here is Wriggle Free for each of you, it ends your polymorph.";

    [Theory]
    [InlineData(1280, 720)]
    [InlineData(1024, 600)]
    public void A_bosss_words_stay_wrap_and_do_not_cover_each_other(int w, int h) => Sta.Run(() =>
    {
        var shot = ShotStates.Big3v3();
        var view = shot.View;
        var screen = new DuelScreen();
        screen.ShowSnapshot(view, PlaySpeed.Normal, false, null, Array.Empty<Seat>(), null, null);
        Sta.Layout(screen, w, h);
        var circle = Sta.Descendants(screen).OfType<CircleView>().Single();
        var bosses = view.Wizards.Where(x => x.Seat.Team == 1).Select(x => x.Seat).ToArray();
        foreach (var (seat, words) in new[] { (bosses[0], Long), (bosses[0], Next), (bosses[^1], Long) })
            screen.TestStep(new DuelStep.BossSays(seat, words) { Before = view, After = view });
        Sta.Layout(screen, w, h);

        var said = circle.FloatsNow.Select(f => f.Tag).OfType<CircleView.Message>().ToArray();          // in the order they were said
        Assert.Equal(new[] { Long, Next, Long }.Select(t => StepTiming.MessageTime(t, PlaySpeed.Normal).TotalMilliseconds), said.Select(m => m.Lasts));
        if (!ArcanaDuel.Art.NewLook.On) Assert.Equal(new[] { Long, Next, Long }, circle.FloatsNow.Where(f => f.Tag is CircleView.Message).Select(f => ((TextBlock)((Border)f).Child).Text));
        var boxes = said.Select(m => m.Box).ToArray();
        for (int i = 0; i < boxes.Length; i++)
        {
            Assert.True(boxes[i].Left >= 0 && boxes[i].Right <= circle.ActualWidth + 0.5 && boxes[i].Top >= 0 && boxes[i].Bottom <= circle.ActualHeight + 0.5, $"{boxes[i]} in a circle {circle.ActualWidth} x {circle.ActualHeight}");
            Assert.True(boxes[i].Width <= 450, $"wrapped: {boxes[i].Width:0} wide");
            for (int j = i + 1; j < boxes.Length; j++) Assert.False(boxes[i].IntersectsWith(boxes[j]), $"{boxes[i]} and {boxes[j]}");
        }
        if (Environment.GetEnvironmentVariable("WIZARDSDUEL_LOOK") is { Length: > 0 } folder)
        {
            var bitmap = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(screen);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bitmap));
            using var file = System.IO.File.Create(System.IO.Path.Combine(folder, $"messages_{w}x{h}.png"));
            png.Save(file);
        }
        // CONTROL: a number over a place is as before: no message, its own time.
        circle.Float(bosses[0], "-90", "#ff0000");
        Assert.Null(Assert.Single(circle.FloatsNow, f => f.Tag is not CircleView.Message).Tag);
    });
}
