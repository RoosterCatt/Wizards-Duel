using ArcanaDuel.App.Logic;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using Xunit.Abstractions;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>
/// The Gl2D wizard figure, badge and name tip, drawn for real off screen (GL through <see cref="FigureSheet.Render"/>, which clears to #12302f):
/// every school in both facings and every pose (and a minion, a shape and a picture that is missing) builds, measures and paints; the sides are
/// mirror images; the robe is the school colour (Death's is its own grey) and every pixel claim has a control that must fail the other way.
/// </summary>
public class WizardFigureTests
{
    private const int Bg = 0x12 << 16 | 0x30 << 8 | 0x2f;
    private readonly ITestOutputHelper output;
    public WizardFigureTests(ITestOutputHelper output) => this.output = output;

    private static readonly Pose[] Poses = { Pose.Stand, Pose.Cast, Pose.Hit, Pose.Down };
    private static readonly Facing[] Facings = { Facing.Toward, Facing.Away };

    private static (int R, int G, int B) Pixel(byte[] img, int w, int x, int y)
    {
        int i = (y * w + x) * 4;
        return (img[i], img[i + 1], img[i + 2]);
    }

    private static bool IsBackground(byte[] img, int w, int x, int y)
    {
        var (r, g, b) = Pixel(img, w, x, y);
        return Math.Abs(r - 0x12) + Math.Abs(g - 0x30) + Math.Abs(b - 0x2f) < 12;
    }

    /// <summary>How many pixels of a box are not the field.</summary>
    private static int Painted(byte[] img, int w, int x0, int y0, int x1, int y1)
    {
        int n = 0;
        for (int y = y0; y < y1; y++)
            for (int x = x0; x < x1; x++)
                if (!IsBackground(img, w, x, y)) n++;
        return n;
    }

    private static byte[] OneFigure(string school, Facing facing, Pose pose, int w = 200, int h = 320, string? minion = null, bool shape = false)
    {
        var fig = new WizardFigure { Width = w, Height = h };
        fig.Set(school, Palette.SchoolColour(school), facing, pose, minion, shape);
        var root = new Canvas { Width = w, Height = h };
        root.Children.Add(fig);
        return FigureSheet.Render(root, w, h);
    }

    [Fact]
    public void Every_school_facing_and_pose_builds_measures_and_paints()
    {
        const int cw = 60, ch = 96;
        var root = new Canvas { Width = 8 * cw, Height = 8 * ch };
        var cells = new List<(string What, int X, int Y)>();
        int row = 0;
        foreach (string school in Palette.SchoolOrder)
        {
            int col = 0;
            foreach (var facing in Facings)
                foreach (var pose in Poses)
                {
                    var fig = new WizardFigure { Width = cw - 4, Height = ch - 4 };
                    fig.Set(school, Palette.SchoolColour(school), facing, pose);
                    Canvas.SetLeft(fig, col * cw + 2); Canvas.SetTop(fig, row * ch + 2);
                    root.Children.Add(fig);
                    cells.Add(($"{school} {facing} {pose}", col, row));
                    col++;
                }
            row++;
        }
        // The last row: a minion in each pose, a shape, and a picture the file does not have (a plain star).
        int c = 0;
        foreach (var pose in Poses)
        {
            var fig = new WizardFigure { Width = cw - 4, Height = ch - 4 };
            fig.Set("fire", Palette.SchoolColour("fire"), Facing.Away, pose, "minion.campfire");
            Canvas.SetLeft(fig, c * cw + 2); Canvas.SetTop(fig, row * ch + 2);
            root.Children.Add(fig);
            cells.Add(($"minion {pose}", c++, row));
        }
        foreach (var (id, shape) in new[] { ("boss.fire", true), ("minion.no-such-picture", false) })
        {
            var fig = new WizardFigure { Width = cw - 4, Height = ch - 4 };
            fig.Set("fire", Palette.SchoolColour("fire"), Facing.Toward, Pose.Stand, id, shape);
            Canvas.SetLeft(fig, c * cw + 2); Canvas.SetTop(fig, row * ch + 2);
            root.Children.Add(fig);
            cells.Add(($"{id} shape={shape}", c++, row));
        }

        byte[] img = FigureSheet.Render(root, 8 * cw, 8 * ch);   // throws if anything fails to build, measure or draw
        Assert.Equal(7 * 8 + 6, cells.Count);
        foreach (var (what, x, y) in cells)
        {
            int painted = Painted(img, 8 * cw, x * cw, y * ch, (x + 1) * cw, (y + 1) * ch);
            output.WriteLine($"{what}: {painted} painted px");
            Assert.True(painted > 150, $"{what} painted only {painted} pixels");
        }
        // Control: the last cell was given no figure and is the bare field (but for the top few rows, where the ground shadow of the figure above lies a little past its frame).
        Assert.Equal(0, Painted(img, 8 * cw, 7 * cw, row * ch + 10, 8 * cw, (row + 1) * ch));
    }

    [Fact]
    public void Facing_toward_is_the_mirror_of_facing_away_and_the_staff_sign_swaps_sides()
    {
        using var look = Seen.OldLook();          // the paint of the old look; NewLookPaintGlTests has the new one
        const int w = 200, h = 320;
        var away = OneFigure("fire", Facing.Away, Pose.Stand);
        var toward = OneFigure("fire", Facing.Toward, Pose.Stand);

        // The fire school's staff sign is orange (#ff9a2e) and sits at the top of the staff in the hand nearest the ring (to the right when looking right).
        (double X, int N) Orange(byte[] img)
        {
            double sum = 0; int n = 0;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    var (r, g, b) = Pixel(img, w, x, y);
                    if (Math.Abs(r - 0xff) < 14 && Math.Abs(g - 0x9a) < 22 && Math.Abs(b - 0x2e) < 30) { sum += x; n++; }
                }
            return (n == 0 ? double.NaN : sum / n, n);
        }
        var (ax, an) = Orange(away);
        var (tx, tn) = Orange(toward);
        output.WriteLine($"orange sign: away centroid x {ax:F1} ({an} px), toward {tx:F1} ({tn} px)");
        Assert.True(an > 30 && tn > 30, "the sign must be painted in both");
        Assert.True(ax > 130, $"away: the sign is on the right, was {ax}");
        Assert.True(tx < 70, $"toward: the sign is on the left, was {tx}");

        // The whole picture is the mirror image (to the antialiasing); the control, the same picture not mirrored, is far from it.
        double mirrored = 0, plain = 0;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                var a = Pixel(away, w, x, y);
                var m = Pixel(toward, w, w - 1 - x, y);
                var p = Pixel(toward, w, x, y);
                mirrored += Math.Abs(a.R - m.R) + Math.Abs(a.G - m.G) + Math.Abs(a.B - m.B);
                plain += Math.Abs(a.R - p.R) + Math.Abs(a.G - p.G) + Math.Abs(a.B - p.B);
            }
        mirrored /= w * h * 3; plain /= w * h * 3;
        output.WriteLine($"mean abs diff per channel: away vs mirrored toward {mirrored:F3}, away vs unmirrored toward {plain:F3}");
        Assert.True(mirrored < 1.0, $"mirror difference {mirrored}");
        Assert.True(plain > 8 * Math.Max(mirrored, 0.1), $"control: unmirrored difference {plain} should be far above {mirrored}");
    }

    [Fact]
    public void The_robe_is_the_school_colour_and_deaths_is_its_own_grey()
    {
        using var look = Seen.OldLook();          // the paint of the old look; NewLookPaintGlTests has the new one
        const int w = 200;
        // The robe at frame point (55, 110): the figure is drawn at 0.92 about (50, 157), and the image is 2 pixels to a frame unit.
        int x = (int)((50 + 0.92 * 5) * 2), y = (int)((157 + 0.92 * (110 - 157)) * 3.2 / 1.0 * 1.0 / 1.0 * 1.0 / 1.0) ;
        y = (int)((157 + 0.92 * (110 - 157)) * 2);     // the frame is 100 x 160 over 200 x 320
        (double R, double G, double B) Avg(byte[] img)
        {
            double r = 0, g = 0, b = 0; int n = 0;
            for (int dy = -2; dy <= 2; dy++)
                for (int dx = -2; dx <= 2; dx++) { var p = Pixel(img, w, x + dx, y + dy); r += p.R; g += p.G; b += p.B; n++; }
            return (r / n, g / n, b / n);
        }
        static bool Near((double R, double G, double B) a, string hex, double tol)
        {
            var c = Color.Parse(hex);
            return Math.Abs(a.R - c.R) < tol && Math.Abs(a.G - c.G) < tol && Math.Abs(a.B - c.B) < tol;
        }

        var fire = Avg(OneFigure("fire", Facing.Away, Pose.Stand));
        var ice = Avg(OneFigure("ice", Facing.Away, Pose.Stand));
        var death = Avg(OneFigure("death", Facing.Away, Pose.Stand));
        output.WriteLine($"robe: fire {fire}, ice {ice}, death {death}");
        Assert.True(Near(fire, Palette.SchoolColour("fire"), 14), $"fire robe {fire}");
        Assert.True(Near(ice, Palette.SchoolColour("ice"), 14), $"ice robe {ice}");
        Assert.True(Near(death, "#6b6f8a", 14), $"death robe {death}");
        // Controls: each is not the other's colour.
        Assert.False(Near(fire, Palette.SchoolColour("ice"), 40));
        Assert.False(Near(ice, Palette.SchoolColour("fire"), 40));
        Assert.False(Near(death, Palette.SchoolColour("death"), 4) && Palette.SchoolColour("death") != "#6b6f8a");
    }

    [Fact]
    public void A_figure_that_is_down_lies_in_the_lower_part_of_the_frame_and_one_that_stands_does_not()
    {
        const int w = 200, h = 320;
        var down = OneFigure("storm", Facing.Away, Pose.Down);
        var stand = OneFigure("storm", Facing.Away, Pose.Stand);
        int downTop = Painted(down, w, 0, 0, w, h * 4 / 10), standTop = Painted(stand, w, 0, 0, w, h * 4 / 10);
        int downBottom = Painted(down, w, 0, h * 6 / 10, w, h);
        output.WriteLine($"top 40%: down {downTop}, stand {standTop}; bottom 40% down {downBottom}");
        Assert.Equal(0, downTop);            // flat on the ground, hat off
        Assert.True(standTop > 2000);        // control: the standing wizard's hat and head are up there
        Assert.True(downBottom > 3000);
    }

    [Fact]
    public void A_figure_with_no_room_draws_nothing_and_nothing_outside_its_box()
    {
        const int w = 200, h = 320;
        var fig = new WizardFigure { Width = 60, Height = 96 };
        fig.Set("fire", Palette.SchoolColour("fire"), Facing.Away, Pose.Stand);
        var root = new Canvas { Width = w, Height = h };
        Canvas.SetLeft(fig, 70); Canvas.SetTop(fig, 100);
        root.Children.Add(fig);
        var img = FigureSheet.Render(root, w, h);
        int inside = Painted(img, w, 70, 100, 130, 196);
        // The sticker edge and a raised staff stay inside the frame, so the field round the box is bare.
        int outside = Painted(img, w, 0, 0, w, 100) + Painted(img, w, 0, 197, w, h) + Painted(img, w, 0, 100, 69, 197) + Painted(img, w, 131, 100, w, 197);
        output.WriteLine($"inside {inside}, outside {outside}");
        Assert.True(inside > 800);
        Assert.Equal(0, outside);

        var empty = new WizardFigure { Width = 0, Height = 96 };
        var root2 = new Canvas { Width = w, Height = h };
        root2.Children.Add(empty);
        Assert.Equal(0, Painted(FigureSheet.Render(root2, w, h), w, 0, 0, w, h));
    }

    // ---- the badge and the name tip ----

    private static EffectChip Chip(string label, bool buff = true) =>
        new(label, $"{label} for a while.", IconKind.Blade, "#c8452b", buff, !buff);

    private static WizardChrome Chrome(IReadOnlyList<EffectChip> effects, bool defeated = false) =>
        new(new Seat(0, 1), "Ember Quill", "fire", "Fire", "#c8452b", 4000, 5000, 0.8, "4,000/5,000", new List<PipMark>(), effects, defeated, true, 1, 50);

    [Fact]
    public void A_badge_hangs_no_chips_under_its_plate_and_its_hover_lists_every_effect()
    {
        // No chips under a plate (user, 2026-12-07): blades, shields and the rest are in the hover (NameTip) and round the wizard. Control: the same badge with no
        // effects has none of them in its hover, so the hover is really made from the effects.
        var badge = new WizardBadge();
        var two = Chip("+35% Fire dealt");
        badge.Update(Chrome(new[] { two, two, Chip("Shield"), Chip("Trap"), Chip("Blade"), Chip("Heal over time", buff: false) }), acting: false, targetable: false);

        Assert.Equal(new Seat(0, 1), badge.Seat);
        Assert.Empty(badge.Chips);
        badge.Measure(new Size(500, 500));
        badge.Arrange(new Rect(0, 0, 200, badge.DesiredSize.Height));
        Assert.Equal(200, badge.DesiredSize.Width);
        Assert.Equal(badge.Plate.View.DesiredSize.Height, badge.DesiredSize.Height, 1);   // the plate alone: nothing hangs under it
        badge.SetSize(0.8, lines: 1, width: 200);
        Assert.Empty(badge.Chips);

        static string Words(WizardBadge b) => Assert.IsType<NameTipCard>(b.ToolTip).ToString();
        Assert.Contains("+35% Fire dealt, x2", Words(badge));
        Assert.Contains("Heal over time", Words(badge));
        var bare = new WizardBadge();
        bare.Update(Chrome(Array.Empty<EffectChip>()), acting: false, targetable: false);
        Assert.DoesNotContain("Fire dealt", Words(bare));
    }

    [Fact]
    public void A_name_tip_says_what_the_wizard_is_weak_to()
    {
        var card = NameTip.For(Chrome(Array.Empty<EffectChip>()) with { Weaknesses = new[] { "Takes 45% more from storm", "Takes 20% more from fire and death" } }, "Ember Quill, Fire wizard, level 50: no pips");
        Assert.Contains("Takes 45% more from storm", card.ToString());
        Assert.Contains("Takes 20% more from fire and death", card.ToString());
        Assert.DoesNotContain("Takes", NameTip.For(Chrome(Array.Empty<EffectChip>()), "Ember Quill").ToString());      // control
        if (Environment.GetEnvironmentVariable("WIZARDSDUEL_LOOK") is not { Length: > 0 } folder) return;
        var page = new Canvas { Width = 440, Height = 200 };
        Canvas.SetLeft(card, 20); Canvas.SetTop(card, 20);
        page.Children.Add(card);
        ArcanaDuel.Render.Png.PngWriter.WriteFile(Path.Combine(folder, "gl-enemy-tip-weakness.png"), FigureSheet.Render(page, 440, 200), 440, 200);
    }

    [Fact]
    public void A_name_tip_lists_helping_then_against_and_is_one_line_as_a_tooltip_text()
    {
        var card = NameTip.For(Chrome(new[] { Chip("Shield"), Chip("Shield"), Chip("Poison", buff: false) }), "Ember Quill, Fire wizard, level 50: no pips");
        string text = card.ToString();
        output.WriteLine(text);
        Assert.StartsWith("Ember Quill, Fire wizard, level 50: no pips", text);
        Assert.Contains("Shield, x2: Shield for a while.", text);
        Assert.Contains("Poison: Poison for a while.", text);
        Assert.DoesNotContain("\n", text);

        card.Measure(new Size(2000, 2000));
        Assert.InRange(card.DesiredSize.Width, 100, 360 + 28);           // the 360 wide column, the padding and the edge
        Assert.True(card.DesiredSize.Height > 90);

        // Painted: parchment in the middle (the streaks only shade it a little), the field outside the rounded corner.
        const int w = 400, h = 300;
        var holder = new Canvas { Width = w, Height = h };
        Canvas.SetLeft(card, 20); Canvas.SetTop(card, 20);
        holder.Children.Add(card);
        var img = FigureSheet.Render(holder, w, h);
        int mx = 20 + (int)card.DesiredSize.Width - 6, my = 20 + (int)card.DesiredSize.Height - 6;      // inside the bottom right, clear of text
        var p = Pixel(img, w, mx, my);
        output.WriteLine($"parchment pixel {p}");
        Assert.InRange(p.R, 190, 250);
        Assert.InRange(p.G, 170, 235);
        Assert.InRange(p.B, 110, 190);
        Assert.True(IsBackground(img, w, 20, 20), "the rounded corner leaves the field showing");   // control: not everything under the box is painted
        Assert.True(IsBackground(img, w, 5, 5));
    }
}
