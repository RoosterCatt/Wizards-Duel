using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Tests;

/// <summary>Spells, numbers and words of a fight in the new look (user 2026-12-24: "some of the pages are still missing and look like the old game").</summary>
public class SpellLookTests : IDisposable
{
    public SpellLookTests() => (NewLook.On, NewLook.Wait) = (false, false);
    public void Dispose() => Sta.AsStarted();

    /// <summary>Writes down what is drawn on it.</summary>
    private sealed class Notes : IBoard
    {
        public readonly List<string> All = new();
        public readonly HashSet<string> Drawn = new(), Asked = new();
        public readonly List<(string Text, double Left, double Right, double Top, double Bottom)> Written = new();
        private readonly Stack<(double X, double Y, double Scale)> _where = new(new[] { (0.0, 0.0, 1.0) });
        public int Open => _where.Count - 1;
        private (double X, double Y) Here(double x, double y) => (_where.Peek().X + x * _where.Peek().Scale, _where.Peek().Y + y * _where.Peek().Scale);

        private static string Key(string name, string colour, double scale) => FormattableString.Invariant($"{name} {colour} {scale:0.###}");
        public bool Piece(string name, string colour, double x, double y, double scale = 1, in Placed how = default)
        {
            (x, y) = Here(x, y);
            Drawn.Add(Key(name, colour, scale * (how.Grows > 0 ? how.Grows : 1)));
            All.Add(FormattableString.Invariant($"{name} {x:0} {y:0} {scale:0.##} {how.Turn:0}"));
            return true;
        }
        public void Ask(string name, string colour, double scale) => Asked.Add(Key(name, colour, scale));
        public double Wide(string text, double size)
        {
            Assert.True(Letters.CanWrite(text), text);
            return Letters.Set(text).Width * size / 10;
        }
        public void Words(string text, double x, double y, double size, in Inked ink, double align = 0.5)
        {
            double wide = Wide(text, size);
            (x, y) = Here(x, y);
            Written.Add((text, x - wide * align, x + wide * (1 - align), y, y + size));
            All.Add(FormattableString.Invariant($"words {text} {x:0} {y:0}"));
        }
        public void Shape(string path, string? fill, string? line = null, double width = 0) => All.Add("shape " + path);
        public void Glow(double x, double y, double rx, double ry, string colour, double strength) => All.Add("glow");
        public double TextWide(string text, double size, bool bold = true) => text.Length * size * .55;
        public void Text(string text, double x, double y, double size, string colour, double align = 0, bool bold = true) => All.Add("text " + text);
        public void Push(double x, double y, double scale = 1, double turn = 0, double strength = 1) => _where.Push((Here(x, y).X, Here(x, y).Y, _where.Peek().Scale * scale));
        public void Pop() => _where.Pop();
    }

    private static SpellStage Stage(CastShape shape, bool stun = false) =>
        new(shape, Palette.SchoolColour("fire"), stun, (200, 400), 640, new[] { (900.0, 300.0, true), (1000.0, 450.0, true) });

    private static Notes At(CastShape shape, double t, bool stun = false)
    {
        var on = new Notes();
        SpellLook.Draw(on, Stage(shape, stun), t, 1, (x, y, wide, opacity, left, turn) => on.All.Add(FormattableString.Invariant($"card {x:0} {y:0}")));
        Assert.Equal(0, on.Open);
        return on;
    }

    public static TheoryData<string> Every() => new(Enum.GetNames<CastShape>());

    [Theory, MemberData(nameof(Every))]
    public void A_picture_is_asked_for_while_the_card_flies_and_is_painted_at_one_size(string kind)
    {
        var shape = Enum.Parse<CastShape>(kind);
        var asked = At(shape, .1, stun: true);
        Assert.Empty(asked.All);                 // the card is still being shown
        var drawn = new HashSet<string>();
        for (int i = 0; i <= 200; i++) drawn.UnionWith(At(shape, i / 200.0, stun: true).Drawn);
        Assert.NotEmpty(drawn);
        Assert.Empty(drawn.Except(asked.Asked));
    }

    [Fact]
    public void Every_kind_of_spell_looks_different()
    {
        var seen = Enum.GetValues<CastShape>().Select(s => string.Join("\n", new[] { .5, .6, .7 }.SelectMany(t => At(s, t).All))).ToArray();
        Assert.Equal(seen.Length, seen.Distinct().Count());
        Assert.All(seen, s => Assert.Contains("card ", s));
    }

    [Theory, MemberData(nameof(Every))]
    public void Nothing_stands_there_when_the_cast_ends(string kind)
    {
        var shape = Enum.Parse<CastShape>(kind);
        if (shape is CastShape.Bolt or CastShape.Spread or CastShape.Drain or CastShape.Fizzle) Assert.Empty(At(shape, 1).All);
    }

    [Fact]
    public void Rings_go_round_the_wizard_and_not_round_the_card()
    {
        // The arc of the rings, worked out: its ellipse has to have its middle at 0 0.
        var loop = PathGeometry.CreateFromGeometry(Geometry.Parse(SpellLook.Loop)).Bounds;
        Assert.InRange(loop.X + loop.Width / 2, -4, 4);
        Assert.InRange(loop.Y + loop.Height / 2, -4, 4);
    }

    [Theory]
    [InlineData("−415", false, false), InlineData("−1230", false, true), InlineData("+400", true, false), InlineData("−120 −135", false, false)]
    public void A_number_is_cut_out_and_stands_where_it_did(string number, bool heal, bool crit)
    {
        var on = new Notes();
        SpellLook.Number(on, 500, 300, number, heal, false, crit, 1, 1);
        var said = Assert.Single(on.Written);
        Assert.Equal(number.Replace('−', '-'), said.Text);
        Assert.Equal(500, (said.Left + said.Right) / 2, 1);
        Assert.Equal(300, (said.Top + said.Bottom) / 2, 1);
        Assert.InRange(said.Bottom - said.Top, 20, 48);
        Assert.InRange(said.Right - said.Left, 40, 180);       // what the ring keeps free for it
        Assert.DoesNotContain(on.All, a => a.StartsWith("shape", StringComparison.Ordinal));       // no paper behind it
        Assert.Equal(crit, on.Drawn.Count > 0);
        Assert.Equal(0, on.Open);
    }

    [Fact]
    public void Words_over_a_number_do_not_lie_on_it()
    {
        var on = new Notes();
        SpellLook.Number(on, 500, 300, "−1230", false, false, true, 1, 1);
        SpellLook.Word(on, 500, 300, "Critical!", 0, 1, 1);
        SpellLook.Word(on, 500, 300, "Stunned!", 1, 1, 1);
        var (number, low, high) = (on.Written[0], on.Written[1], on.Written[2]);
        Assert.True(low.Bottom < number.Top, $"{low} {number}");
        Assert.True(high.Bottom < low.Top, $"{high} {low}");
    }

    [Theory]
    [InlineData("−90", 0, true), InlineData("Pact: grows", 0, true), InlineData("Cheat!", 4000, true), InlineData("Back to normal", 0, true)]
    [InlineData("You brought a sword to my tea party, how very rude of you, dear guest!", 4000, false)]
    public void Short_words_are_cut_out_and_what_a_boss_says_is_on_paper(string text, double lasts, bool cut)
    {
        var on = new Notes();
        var said = SpellLook.Say(on, text, 18, lasts, 300);
        SpellLook.Say(on, said, "#c8452b");
        Assert.Equal(cut, on.Written.Count == 1);
        Assert.InRange(said.Wide, 10, 340);
        if (cut) Assert.All(on.Written, w => Assert.True(w.Left >= 0 && w.Right <= said.Wide && w.Top >= 0 && w.Bottom <= said.High));
        else Assert.Equal(text, string.Join(" ", on.All.Where(a => a.StartsWith("text ", StringComparison.Ordinal)).Select(a => a[5..])));
    }

    [Fact]
    public void A_name_with_letters_we_can_not_cut_is_on_paper()
    {
        var on = new Notes();
        SpellLook.Say(on, SpellLook.Say(on, "Zoë", 18, 0, 300), "#c8452b");
        Assert.Contains("text Zoë", on.All);
    }

    // ---- in the circle

    private static int Count(byte[] px, Func<int, int, int, bool> which)
    {
        int n = 0;
        for (int i = 0; i < px.Length; i += 4) if (which(px[i + 2], px[i + 1], px[i])) n++;
        return n;
    }

    private static byte[] Circle(Action<CircleView> what)
    {
        var view = ShotStates.Big4v4().View;
        var circle = new CircleView { Width = 900, Height = 560 };
        circle.Show(view, 4, Array.Empty<Seat>(), new Seat(0, 0));
        circle.Measure(new Size(900, 560));
        circle.Arrange(new Rect(0, 0, 900, 560));
        circle.UpdateLayout();
        what(circle);
        circle.UpdateLayout();
        var target = new RenderTargetBitmap(900, 560, 96, 96, PixelFormats.Pbgra32);
        target.Render(circle);
        var px = new byte[900 * 560 * 4];
        target.CopyPixels(px, 900 * 4, 0);
        return px;
    }

    [Fact]
    public void A_number_over_a_wizard_has_no_paper_box_in_the_new_look() => Sta.Run(() =>
    {
        (NewLook.On, NewLook.Wait) = (true, true);
        var seat = new Seat(1, 1);
        FrameworkElement? box = null;
        var with = Circle(c => { c.Float(seat, "−415", "#c8452b", 34); box = c.FloatsNow.Single(); });
        var without = Circle(_ => { });
        Assert.IsNotType<Border>(box);
        static bool Orange(int r, int g, int b) => r > 220 && g is > 60 and < 170 && b < 70;
        Assert.True(Count(with, Orange) > Count(without, Orange) + 150);
    });
}
