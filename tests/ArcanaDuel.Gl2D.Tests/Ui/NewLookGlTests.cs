using ArcanaDuel.App.Logic;
using ArcanaDuel.Art;
using ArcanaDuel.Gl2D.Ui;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>The GL twin of the App's <c>NewLookTests</c>.</summary>
public class NewLookGlTests : IDisposable
{
    public void Dispose() => (NewLook.On, NewLook.Wait) = (false, false);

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

    [Fact]
    public void A_picture_is_painted_at_the_size_it_is_seen_or_a_little_larger()
    {
        foreach (double s in new[] { 0.6, 0.97, 1, 1.4142, 1.5, 2.9, 4, 7.9 }) Assert.InRange(PaintedArt.StepAbove(s) / s, 0.98, 1.4143);
        Assert.Equal((0.5, 8), (PaintedArt.StepAbove(0.001), PaintedArt.StepAbove(1000)));
    }
}
