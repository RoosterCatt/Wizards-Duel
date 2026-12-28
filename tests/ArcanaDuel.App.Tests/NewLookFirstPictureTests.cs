using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Art;
using ArcanaDuel.Content;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Tests;

/// <summary>The first picture of a page is the right one: the old drawings are never seen while the new ones are painted (user 2026-12-24).</summary>
public class NewLookFirstPictureTests : IDisposable
{
    public NewLookFirstPictureTests() => (NewLook.On, NewLook.Wait) = (false, false);
    public void Dispose() => Sta.AsStarted();

    private static byte[] Pixels(FrameworkElement e)
    {
        var target = new RenderTargetBitmap((int)e.ActualWidth, (int)e.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        target.Render(e);
        var px = new byte[target.PixelWidth * target.PixelHeight * 4];
        target.CopyPixels(px, target.PixelWidth * 4, 0);
        return px;
    }

    /// <summary>One of everything that is painted, in a colour nobody else uses, so none of it can be there already.</summary>
    private static Grid Page(string colour)
    {
        var page = new Grid { Background = Brushes.White };
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        page.Children.Add(row);
        foreach (var (minion, school) in new (string?, string)[] { (null, "fire"), (null, "nobody"), ("foe.nutcracker-crab", "fire") })
        {
            var f = new WizardFigure { Width = 100, Height = 160 };
            f.Set(school, colour, Facing.Away, Pose.Stand, minion, minion is not null);
            row.Children.Add(f);
        }
        var card = new CardPicture { Width = 120, Height = 90 };
        card.Set(Doodles.For("fire.cinder-strike", colour));
        row.Children.Add(card);
        row.Children.Add(new Drawn((on, w, h) => DuelLook.Disc(on, w, h, colour, Array.Empty<PipMark>(), default, false)) { Width = 120, Height = 60 });
        row.Children.Add(new Drawn((on, w, h) => DuelLook.Button(on, "Pass", w, h, colour, true, false, false)) { Width = 100, Height = 40 });
        return page;
    }

    private sealed class Drawn(Action<LookBoard, double, double> draw) : FrameworkElement
    {
        protected override void OnRender(DrawingContext dc) => draw(new LookBoard(dc, this), ActualWidth, ActualHeight);
    }

    [Fact]
    public void A_page_never_shows_the_old_drawings_first() => Sta.Run(() =>
    {
        string folder = Directory.CreateTempSubdirectory("arcana-first-picture").FullName;
        try
        {
            NewLook.On = true;
            var window = new MainWindow(folder, title: true) { Width = 1000, Height = 640, ShowInTaskbar = false };
            window.Show();
            try
            {
                var page = Page("#13579b");
                window.Content = page;
                window.UpdateLayout();
                var first = Pixels(page);
                NewLook.Wait = true;
                var again = Page("#13579b");
                window.Content = again;
                window.UpdateLayout();
                Assert.Equal(Pixels(again), first);
            }
            finally { window.Close(); }
        }
        finally { Directory.Delete(folder, true); }
    });

    /// <summary>A page that moves goes on without a picture that is not painted yet; it comes in one or two frames later. Else a new card stops the whole duel for a moment (60 a second).</summary>
    [Fact]
    public void While_a_duel_moves_no_frame_waits_for_a_picture() => Sta.Run(() =>
    {
        string folder = Directory.CreateTempSubdirectory("arcana-moving").FullName;
        try
        {
            NewLook.On = true;
            var window = new MainWindow(folder, title: true) { Width = 1000, Height = 640, ShowInTaskbar = false };
            window.Show();
            try
            {
                Doodles.Moving = true;
                window.Content = Page("#24689a");
                window.UpdateLayout();
                Assert.True(Doodles.IsMissing);
                Assert.True(Sta.Pump(() => !Doodles.IsMissing, TimeSpan.FromSeconds(30)));
                Doodles.Moving = false;
                window.Content = Page("#24689b");
                window.UpdateLayout();
                Assert.False(Doodles.IsMissing);
            }
            finally { Doodles.Moving = false; window.Close(); }
        }
        finally { Directory.Delete(folder, true); }
    });

    /// <summary>The cards of a duel are painted beside it from its start, before anybody casts them.</summary>
    [Fact]
    public void The_cards_of_a_duel_are_painted_before_they_come() => Sta.Run(() =>
    {
        NewLook.On = true;
        using var session = DuelSession.Start(SampleContent.StarterPack, new DuelChoices { Seed = 21, SideSize = 1, PlayerSchool = "fire" });
        var screen = new DuelScreen();
        screen.Begin(session, PlaySpeed.Normal);
        try
        {
            Assert.True(session.SpellsInDuel.Count > 10);
            Assert.True(Sta.Pump(() => session.SpellsInDuel.All(s => Doodles.IsPainted(s.PictureKey, Palette.SchoolColour(s.SchoolId))), TimeSpan.FromSeconds(60)));
        }
        finally { screen.Stop(); }
        Assert.False(Doodles.Moving);
    });

    [Fact]
    public void Until_it_is_painted_a_picture_is_empty_and_not_the_old_one() => Sta.Run(() =>
    {
        NewLook.On = true;
        var card = new CardPicture { Width = 120, Height = 90 };
        card.Set(Doodles.For("fire.cinder-strike", "#13579d"));
        var wizard = new WizardFigure { Width = 100, Height = 160 };
        wizard.Set("fire", "#13579d", Facing.Away, Pose.Stand);
        Sta.Layout(card, 120, 90);
        Sta.Layout(wizard, 100, 160);
        Assert.All(Pixels(card), b => Assert.Equal(0, b));
        Assert.True(Pixels(wizard).Take(100 * 4 * 120).All(b => b == 0));      // only the shadow on the ground
    });
}
