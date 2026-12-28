using ArcanaDuel.App.Logic;
using ArcanaDuel.Art;
using ArcanaDuel.Gl2D.Ui;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>The GL twin of the App's <c>NewLookTests</c>.</summary>
public class NewLookGlTests : IDisposable
{
    public NewLookGlTests() => (NewLook.On, NewLook.Wait, PaintedArt.Moving) = (false, false, false);       // a page of a test before may have left it on
    public void Dispose() => Seen.AsStarted();

    private static byte[] Figure(string? minion, Facing facing = Facing.Away, Pose pose = Pose.Stand)
    {
        var figure = new WizardFigure { Width = 100, Height = 160 };
        figure.Set("fire", Palette.SchoolColour("fire"), facing, pose, minion, minion is not null);
        var root = new Canvas { Width = 100, Height = 160 };
        root.Children.Add(figure);
        return FigureSheet.Render(root, 100, 160);
    }

    private static byte[] Card(bool wild)
    {
        var picture = new CardPicture { Width = 120, Height = 90 };
        picture.Set(CardArt.For("fire.cinder-strike", "#c8452b", wild: wild));
        var root = new Canvas { Width = 120, Height = 90 };
        root.Children.Add(picture);
        return FigureSheet.Render(root, 120, 90);
    }

    [Fact]
    public void Off_is_the_old_look_and_on_paints_cards_wizards_and_monsters()
    {
        byte[] card = Card(false), wizard = Figure(null), crab = Figure("foe.nutcracker-crab");
        Assert.Equal(card, Card(true));
        (NewLook.On, NewLook.Wait) = (true, true);
        Assert.NotEqual(card, Card(false));
        Assert.NotEqual(Card(false), Card(true));
        foreach (var pose in Enum.GetValues<Pose>()) Assert.NotEqual(Figure(null, Facing.Away, pose), Figure(null, Facing.Toward, pose));     // mirrored, and drawn both ways
        Assert.NotEqual(wizard, Figure(null));
        Assert.NotEqual(crab, Figure("foe.nutcracker-crab"));
        NewLook.On = false;
        Assert.Equal((card, wizard, crab), (Card(false), Figure(null), Figure("foe.nutcracker-crab")), Same);
    }

    private static readonly IEqualityComparer<(byte[], byte[], byte[])> Same =
        EqualityComparer<(byte[], byte[], byte[])>.Create((a, b) => a.Item1.SequenceEqual(b.Item1) && a.Item2.SequenceEqual(b.Item2) && a.Item3.SequenceEqual(b.Item3), _ => 0);

    /// <summary>A button with room for a sign on its left keeps that room free of letters (the sign lay over the I of "Ice pips").</summary>
    [Fact]
    public void Words_on_a_button_stay_out_of_the_room_for_its_sign()
    {
        (NewLook.On, NewLook.Wait) = (true, true);
        byte[] Button(string words)
        {
            var root = new Canvas { Width = 130, Height = 44 };
            root.Children.Add(new ActionButton(words) { Width = 118, Height = 40, Margin = new Thickness(0), Padding = new Thickness(39, 6, 14, 7) });
            return FigureSheet.Render(root, 130, 44);
        }
        byte[] with = Button("Ice pips"), without = Button("");
        int Changed(int from, int to) => Enumerable.Range(0, with.Length / 4).Count(i => i % 130 >= from && i % 130 < to && Math.Abs(with[i * 4] - without[i * 4]) > 12);
        Assert.Equal(0, Changed(0, 36));
        Assert.True(Changed(36, 108) > 100);
        Assert.Equal(0, Changed(110, 130));
    }

    /// <summary>The log lies on paper in the new look; its words kept the pale colours for the dark box and could hardly be read (seen 2026-12-24).</summary>
    [Fact]
    public void The_words_of_the_log_are_dark_on_its_paper()
    {
        (NewLook.On, NewLook.Wait) = (true, true);
        byte[] Log(string words)
        {
            var log = new LogPanel { Width = 240, Height = 160 };
            log.Append([new ArcanaDuel.Play.LogLine([new(words, ArcanaDuel.Play.LogRole.Plain)])]);
            var root = new Canvas { Width = 240, Height = 160 };
            root.Children.Add(log);
            return FigureSheet.Render(root, 240, 160);
        }
        byte[] with = Log("Round three begins now"), without = Log("");
        var changed = Enumerable.Range(0, with.Length / 4).Where(i => with[i * 4] != without[i * 4]).ToList();
        Assert.True(changed.Count > 100);
        Assert.True(changed.Min(i => with[i * 4 + 1]) < 110, $"the darkest is {changed.Min(i => with[i * 4 + 1])}");
    }

    [Fact]
    public void The_spells_button_of_a_minion_is_a_board_like_the_others()
    {
        var badge = new WizardBadge();
        IEnumerable<Element> All(Element e) => e.VisualChildren.SelectMany(All).Prepend(e);
        Assert.Contains(All(badge), e => e is ActionButton { Text: "Spells" });
    }

    [Fact]
    public void A_picture_is_painted_at_the_size_it_is_seen_or_a_little_larger()
    {
        foreach (double s in new[] { 0.6, 0.97, 1, 1.4142, 1.5, 2.9, 4, 7.9 }) Assert.InRange(PaintedArt.StepAbove(s) / s, 0.98, 1.4143);
        Assert.Equal((0.5, 8), (PaintedArt.StepAbove(0.001), PaintedArt.StepAbove(1000)));
    }

    /// <summary>The first frame is the right one: the old drawings are never seen while the new ones are painted (user 2026-12-24).</summary>
    [Fact]
    public void A_page_never_shows_the_old_drawings_first()
    {
        string folder = Directory.CreateTempSubdirectory("arcana-first-picture").FullName;
        try
        {
            NewLook.On = true;
            byte[] Frame()
            {
                var router = new AppRouter(folder, title: true);
                var row = new Canvas { Width = 640, Height = 200 };
                double x = 0;
                void Add(Element e, double w, double h) { (e.Width, e.Height) = (w, h); Canvas.SetLeft(e, x); x += w; row.Children.Add(e); }
                foreach (var (minion, school) in new (string?, string)[] { (null, "fire"), (null, "nobody"), ("foe.nutcracker-crab", "fire") })
                {
                    var figure = new WizardFigure();
                    figure.Set(school, "#13579b", Facing.Away, Pose.Stand, minion, minion is not null);
                    Add(figure, 100, 160);
                }
                var picture = new CardPicture();
                picture.Set(CardArt.For("fire.cinder-strike", "#13579b"));
                Add(picture, 120, 90);
                router.Host.Root = row;
                return ArcanaDuel.Render.Draw2D.Draw2DSurface.RenderRgba(640, 200, router.Render);
            }
            var first = Frame();
            NewLook.Wait = true;
            Assert.Equal(Frame(), first);
        }
        finally { Directory.Delete(folder, true); }
    }
}
