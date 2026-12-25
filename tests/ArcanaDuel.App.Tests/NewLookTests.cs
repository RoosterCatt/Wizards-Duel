using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Art;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Tests;

/// <summary>The switch of the new look (user 2026-12-23): off = nothing changes; on = painted pictures, wild only for a damage card with more damage on it.</summary>
public class NewLookTests : IDisposable
{
    public void Dispose() => (NewLook.On, NewLook.Wait) = (false, false);

    private const string Card = "fire.cinder-strike", Fire = "#c8452b";

    private static byte[] Pixels(Drawing d)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen()) { dc.PushTransform(new ScaleTransform(2, 2)); dc.DrawDrawing(d); dc.Pop(); }
        return Pixels(visual, 240, 180);
    }

    private static byte[] Pixels(Visual visual, int w, int h)
    {
        var target = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);
        var px = new byte[w * h * 4];
        target.CopyPixels(px, w * 4, 0);
        return px;
    }

    [Fact]
    public void It_is_off_at_first_and_off_is_the_old_picture() => Sta.Run(() =>
    {
        Assert.False(NewLook.On);
        Assert.True(new Settings().NewLook);
        var old = Pixels(Doodles.For(Card, Fire));
        Assert.Equal(old, Pixels(Doodles.For(Card, Fire, wild: true)));     // wild means nothing to the old look
        (NewLook.On, NewLook.Wait) = (true, true);
        var middle = Pixels(Doodles.For(Card, Fire));
        var wild = Pixels(Doodles.For(Card, Fire, wild: true));
        Assert.NotEqual(old, middle);
        Assert.NotEqual(middle, wild);
        NewLook.On = false;
        Assert.Equal(old, Pixels(Doodles.For(Card, Fire)));
    });

    [Fact]
    public void A_picture_fills_itself_in_when_it_is_painted() => Sta.Run(() =>
    {
        string own = ArtBook.Game.OldNames.First(n => n.StartsWith("ice.", StringComparison.Ordinal) && ArtBook.Game.Pick(n) is { Style: ArtStyle.Middle });
        var old = Pixels(Doodles.For(own, "#123456"));
        NewLook.On = true;
        var drawing = Doodles.For(own, "#123456");      // a colour nobody else asks for: it is not painted yet
        Assert.NotEqual(old, Pixels(drawing));
        Assert.True(Sta.Pump(() => Pixels(drawing).Any(b => b != 0), TimeSpan.FromSeconds(20)));      // the same drawing changes by itself
        NewLook.Wait = true;
        Assert.Equal(Pixels(Doodles.For(own, "#123456")), Pixels(drawing));
    });

    [Fact]
    public void Only_a_damage_card_with_more_damage_on_it_is_wild()
    {
        var pack = SampleContent.StarterPack;
        var enchants = pack.Spells.Where(s => s.IsEnchant).ToArray();
        int wild = 0, plain = 0;
        foreach (var card in pack.Spells.Where(s => !s.IsEnchant))
        {
            Assert.False(DisplayModels.Face(new CardView(0, card, false, true), 170).Wild);
            foreach (var enchant in enchants)
            {
                if (((EnchantEffect)enchant.Effects[0]).On(card) is not { Enchant: not null } made) continue;
                bool more = ((EnchantEffect)enchant.Effects[0]).Damage > 0;
                Assert.Equal(more, DisplayModels.Face(new CardView(0, made, false, true), 170).Wild);
                if (more) wild++; else plain++;
            }
        }
        Assert.True(wild > 100 && plain > 100);
    }

    /// <summary>The pip button speaks in the letters of the other buttons.</summary>
    [Fact]
    public void The_pip_button_says_its_school_in_the_letters_of_the_buttons() => Sta.Run(() =>
    {
        NewLook.On = true;
        var me = new WizardView(new Seat(0, 0), "Aric", "fire", 50, 900, 1000, 1, 1, [], false, true) { PipSchool = "ice", StoredPower = .65 };
        var picker = new PipSchoolPicker();
        picker.Show(me, yourTurn: true);
        Sta.Layout(picker, 300, 60);
        Assert.Equal("Ice pips", Sta.Descendants(picker).OfType<LetteredText>().Single().Text);
        Assert.DoesNotContain(Sta.Descendants(picker).OfType<System.Windows.Controls.TextBlock>(), t => t.Text == "Ice pips");
    });

    [Fact]
    public void Every_school_has_a_painted_wizard_in_every_pose_and_a_monster_stands_as_itself() => Sta.Run(() =>
    {
        byte[] Figure(string school, Pose pose, string? minion = null, params string[] wearing)
        {
            var f = new WizardFigure { Width = 100, Height = 160, Wearing = wearing };
            f.Set(school, Palette.SchoolColour(school), Facing.Away, pose, minion, minion is not null);
            Sta.Layout(f, 100, 160);
            return Pixels(f, 100, 160);
        }
        foreach (string school in Palette.SchoolOrder)
            foreach (var pose in Enum.GetValues<Pose>())
            {
                NewLook.On = false;
                var old = Figure(school, pose);
                (NewLook.On, NewLook.Wait) = (true, true);
                Assert.NotEqual(old, Figure(school, pose));
            }
        Assert.NotEqual(Figure("fire", Pose.Stand), Figure("fire", Pose.Stand, "foe.nutcracker-crab"));
        Assert.NotEqual(Figure("fire", Pose.Stand), Figure("fire", Pose.Stand, null, "gear.hat.ice"));
        Assert.Equal(Figure("fire", Pose.Stand), Figure("fire", Pose.Stand, "foe.nobody-at-all"));     // no drawing: a wizard, as before
    });
}
