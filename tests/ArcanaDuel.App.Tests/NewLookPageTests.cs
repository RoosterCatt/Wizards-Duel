using System.Windows.Media;
using System.Windows.Media.Imaging;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;

namespace ArcanaDuel.App.Tests;

/// <summary>The places behind a duel and the paper of the pages.</summary>
public class NewLookPageTests : IDisposable
{
    public NewLookPageTests() => (NewLook.On, NewLook.Wait) = (false, false);
    public void Dispose() => Sta.AsStarted();

    [Fact]
    public void Our_reader_sees_every_place_as_Windows_does() => Sta.Run(() =>
    {
        Parallel.ForEach(Places.All, place =>
        {
            using var ours = place.Open();
            var (w, h, pixels) = Jpeg.Read(ours);
            using var theirs = place.Open();
            var frame = new FormatConvertedBitmap(BitmapFrame.Create(theirs, BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad), PixelFormats.Bgra32, null, 0);
            Assert.Equal((frame.PixelWidth, frame.PixelHeight), (w, h));
            Assert.Equal((1920, 1080), (w, h));
            var known = new byte[w * h * 4];
            frame.CopyPixels(known, w * 4, 0);
            long off = 0;
            for (int i = 0; i < known.Length; i++) off += Math.Abs(known[i] - pixels[i]);
            Assert.True(off / (double)known.Length < 1.5, $"{place.Id}: {off / (double)known.Length:0.00} steps off on average");
        });
    });

    [Fact]
    public void A_duel_stands_in_the_same_place_for_everybody_and_every_place_is_used()
    {
        Assert.Equal(18, Places.All.Count);
        Assert.Equal(Places.All.Count, Places.All.Select(p => p.Id).Distinct().Count());
        for (int seed = -50; seed < 50; seed++) Assert.Same(Places.For(seed), Places.For(seed));
        var seen = Enumerable.Range(0, 4000).GroupBy(s => Places.For(s).Id).ToDictionary(g => g.Key, g => g.Count());
        Assert.Equal(Places.All.Count, seen.Count);
        Assert.All(seen.Values, n => Assert.InRange(n, 120, 340));       // 222 each on average
    }

    [Theory]
    [InlineData(Palette.Paper)]
    [InlineData(PageParts.Bad)]
    [InlineData(PageParts.Quiet)]
    [InlineData(Palette.Gold)]
    [InlineData(Sketch.Letters)]
    [InlineData("#8fd18f")]
    public void Words_can_be_read_on_every_sheet(string colour)
    {
        string ink = PageLook.OnPaper(colour);
        foreach (string sheet in new[] { PaperLook.Paper, PageLook.Pale }) Assert.True(PageLook.Between(ink, sheet) >= 4.4, $"{colour} became {ink}: {PageLook.Between(ink, sheet):0.0}");
    }

    [Fact]
    public void Off_leaves_the_boxes_as_they_were() => Sta.Run(() =>
    {
        Assert.False(NewLook.On);
        var felt = Theme.Brush(Palette.Paper);
        Assert.Same(felt, new Words { Foreground = felt }.Foreground);
    });

    [Fact]
    public void Words_take_ink_on_paper_and_go_back_on_felt() => Sta.Run(() =>
    {
        NewLook.On = true;
        var words = new Words { Foreground = Theme.Brush(Palette.Paper) };
        var box = new Box { Background = Theme.Blend(Palette.FeltDeep, Palette.Felt, 0.9), Child = words };
        string on = ((SolidColorBrush)words.Foreground).Color.ToString();
        Assert.True(PageLook.Between(on.ToLowerInvariant(), PaperLook.Paper) >= 4.4, on);
        box.Child = null;
        Assert.Equal(Theme.Brush(Palette.Paper).Color, ((SolidColorBrush)words.Foreground).Color);
    });
}
