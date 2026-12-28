using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;
using Xunit.Abstractions;
using Color = ArcanaDuel.Gl2D.Ui.Color;
using GlSize = ArcanaDuel.Gl2D.Ui.Size;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>
/// The live ring (<see cref="CircleView"/>), built, laid out and drawn for real off screen from crafted <see cref="DuelView"/>s, the same records the duel hands a screen. Every claim has a control
/// that has to come out the other way (a figure hidden, no acting wizard, a cast that is cleared).
/// </summary>
public class CircleViewTests
{
    private const string Felt = "#1f4a4c";
    private readonly ITestOutputHelper output;
    public CircleViewTests(ITestOutputHelper output) => this.output = output;

    // ---- data: the records a screen gets ----

    private static IReadOnlyList<Spell> Spells => SampleContent.StarterPack.Spells;

    private static CombatantEffect Fx(CombatantEffectKind kind, double pct = 0, int amount = 0, int remaining = 1, double incoming = 0, params string[] schools) =>
        new(kind, pct, schools, amount, remaining)
        {
            SpellId = "x",
            Modifiers = kind == CombatantEffectKind.Aura ? new AuraEffect(pct, incoming, remaining).Modifiers : Array.Empty<Modifier>(),
        };

    private static WizardView W(int team, int pos, string name, string school, int hp, int max, int plain, int power, bool player = false, bool down = false, params CombatantEffect[] fx) =>
        new(new Seat(team, pos), name, school, 50, down ? 0 : hp, max, plain, power, fx, down, player);

    private static DuelView Duel(WizardView[] wiz, Seat? acting = null) =>
        new(3, 0, DuelFormat.PvPAlternating, wiz.Select(w => w.Seat).ToArray(), acting ?? new Seat(0, 0), wiz, Array.Empty<CardView>(), 9, 4);

    private static DuelView OneVOne() => Duel(new[]
    {
        W(0, 0, "Aric Emberkin", "fire", 1493, 1493, 1, 0, player: true),
        W(1, 0, "Bryn Frostvar", "ice", 2019, 2019, 1, 0),
    });

    /// <summary>Four a side, as the WPF <c>four-v-four-many-effects</c> shot.</summary>
    private static DuelView FourVFour()
    {
        var wiz = new[]
        {
            W(0, 0, "Aric Emberkin", "fire", 980, 1493, 2, 1, true, false,
                Fx(CombatantEffectKind.Blade, 0.35, schools: "fire"), Fx(CombatantEffectKind.Blade, 0.30, schools: "fire"),
                Fx(CombatantEffectKind.Shield, -0.5, remaining: 1, schools: "ice"), Fx(CombatantEffectKind.Aura, 0.10, incoming: -0.10, remaining: 3),
                Fx(CombatantEffectKind.HealOverTime, amount: 70, remaining: 3)),
            W(0, 1, "Dara Galecrest", "storm", 640, 1200, 1, 0, false, false,
                Fx(CombatantEffectKind.Weakness, -0.25, schools: "storm"), Fx(CombatantEffectKind.DamageOverTime, amount: 95, remaining: 2, schools: "fire"),
                Fx(CombatantEffectKind.Blade, 0.35, schools: "storm")),
            W(0, 2, "Caol Stonewing", "myth", 1500, 1500, 0, 2, false, false,
                Fx(CombatantEffectKind.StunBlock), Fx(CombatantEffectKind.Trap, 0.40, schools: "myth"), Fx(CombatantEffectKind.Shield, -0.8, schools: "myth")),
            W(0, 3, "Ezren Thornbrook", "life", 1200, 1980, 3, 0, false, false,
                Fx(CombatantEffectKind.HealOverTime, amount: 120, remaining: 2), Fx(CombatantEffectKind.Blade, 0.35, schools: "life")),
            W(1, 0, "Bryn Frostvar", "ice", 1400, 2019, 2, 1, false, false,
                Fx(CombatantEffectKind.Shield, -0.8, schools: "fire"), Fx(CombatantEffectKind.Shield, -0.5, schools: "storm"),
                Fx(CombatantEffectKind.Trap, 0.40, schools: "fire"), Fx(CombatantEffectKind.Weakness, -0.35, schools: "ice")),
            W(1, 1, "Fenn Grimmel", "death", 300, 1774, 1, 0, false, false,
                Fx(CombatantEffectKind.DamageOverTime, amount: 110, remaining: 3, schools: "death"), Fx(CombatantEffectKind.Weakness, -0.25, schools: "death")),
            W(1, 2, "Gale Sandoval", "balance", 1853, 1853, 0, 1, false, false,
                Fx(CombatantEffectKind.Aura, incoming: 0.15, remaining: 2), Fx(CombatantEffectKind.Blade, 0.35, schools: "balance"), Fx(CombatantEffectKind.Stun)),
            W(1, 3, "Hale Emberkin", "fire", 760, 1493, 1, 0, false, false,
                Fx(CombatantEffectKind.Trap, 0.25, schools: "fire"), Fx(CombatantEffectKind.Trap, 0.40, schools: "life"), Fx(CombatantEffectKind.Blade, 0.35, schools: "fire")),
        };
        return Duel(wiz);
    }

    /// <summary>Eight a side (a wide circle): the four of <see cref="FourVFour"/> and four more on each side, one of them down.</summary>
    private static DuelView EightVEight()
    {
        string[] schools = { "fire", "ice", "storm", "myth", "life", "death", "balance", "fire" };
        var wiz = new List<WizardView>();
        for (int team = 0; team < 2; team++)
            for (int pos = 0; pos < 8; pos++)
                wiz.Add(W(team, pos, $"{(team == 0 ? "Ally" : "Rival")} {pos + 1}", schools[(pos + team * 3) % 8], 900 + pos * 90, 1500, 1, 0, player: team == 0 && pos == 0, down: team == 1 && pos == 6,
                    pos % 2 == 0 ? new[] { Fx(CombatantEffectKind.Blade, 0.35, schools: schools[pos]) } : Array.Empty<CombatantEffect>()));
        return Duel(wiz.ToArray());
    }

    private static Spell Pick(Func<Spell, bool> test) => Spells.First(test);
    private static Spell Damaging => Pick(s => s.SchoolId == "fire" && s.IsDamaging && s.Mode == TargetMode.SingleEnemy && s.Also.Count == 0);

    private static CastHit Hit(Seat target, int damage = 0, int healing = 0, bool crit = false, bool blocked = false, bool defeated = false) =>
        new(target, damage, healing, 0, crit, blocked, false, defeated, false, Array.Empty<CombatantEffect>(), Array.Empty<CombatantEffect>());

    private static DuelStep.Cast CastOf(Spell spell, DuelView view, Seat caster, CastHit[] hits, CastOutcome outcome = CastOutcome.Resolved, int healing = 0) =>
        new(caster, spell, false, outcome, hits, healing) { Before = view, After = view };

    // ---- the scene: a circle in a host ----

    private sealed class Scene
    {
        public readonly CircleView Circle = new();
        public readonly UiHost Host = new();
        public int W, H;
        public readonly List<Seat> Clicked = new();
        public readonly List<MinionKind> Spells = new();

        public Scene(int w, int h)
        {
            (W, H) = (w, h);
            Host.Root = Circle;
            Circle.SeatClicked += Clicked.Add;
            Circle.MinionSpellsWanted += Spells.Add;
        }

        public Scene Show(DuelView view, int side, IReadOnlyCollection<Seat>? targetable = null, Seat? acting = null, IReadOnlyCollection<Seat>? picked = null)
        {
            Circle.Show(view, side, targetable ?? Array.Empty<Seat>(), acting ?? view.Acting, picked);
            Host.Layout(W, H);
            return this;
        }

        public byte[] Draw()
        {
            Host.Layout(W, H);
            return DuelPartsTests.Render(Host, W, H);
        }

        public void Mouse(WindowEventKind kind, double x, double y) =>
            Host.Dispatch(new WindowEvent(kind, (int)Math.Round(x), (int)Math.Round(y), Button: MouseButton.Left));

        public void Click(double x, double y)
        {
            Mouse(WindowEventKind.MouseMove, x, y);
            Mouse(WindowEventKind.MouseDown, x, y);
            Mouse(WindowEventKind.MouseUp, x, y);
        }
    }

    private static Point Centre(Rect r) => new(r.X + r.Width / 2, r.Y + r.Height / 2);

    /// <summary>How many pixels differ by more than a little between two pictures of the same size, over a box (default: all).</summary>
    private static int Diff(byte[] a, byte[] b, int w, int h, Rect? box = null, int tolerance = 12)
    {
        var r = box ?? new Rect(0, 0, w, h);
        int x0 = Math.Max(0, (int)r.X), y0 = Math.Max(0, (int)r.Y), x1 = Math.Min(w, (int)Math.Ceiling(r.Right)), y1 = Math.Min(h, (int)Math.Ceiling(r.Bottom)), n = 0;
        for (int y = y0; y < y1; y++)
            for (int x = x0; x < x1; x++)
            {
                int i = (y * w + x) * 4;
                if (Math.Abs(a[i] - b[i]) > tolerance || Math.Abs(a[i + 1] - b[i + 1]) > tolerance || Math.Abs(a[i + 2] - b[i + 2]) > tolerance) n++;
            }
        return n;
    }

    private static int Near(byte[] img, int w, int h, string hex, Rect box, int tolerance = 14) =>
        DuelPartsTests.Near(img, w, h, hex, tolerance, (int)box.X, (int)box.Y, (int)Math.Ceiling(box.Right), (int)Math.Ceiling(box.Bottom));

    private static Rect Abs(CircleView c, Rect local) => new(c.RenderBounds.X + local.X, c.RenderBounds.Y + local.Y, local.Width, local.Height);

    // ================================================================ builds and renders

    [Fact]
    public void One_v_one_builds_lays_out_and_draws()
    {
        var s = new Scene(1280, 720).Show(OneVOne(), 1);
        var me = new Seat(0, 0); var rival = new Seat(1, 0);
        Assert.NotNull(s.Circle.PlateOf(me));
        Assert.NotNull(s.Circle.PlateOf(rival));
        Assert.Null(s.Circle.PlateOf(new Seat(0, 1)));
        Assert.Equal("fire", s.Circle.FigureOf(me).School);
        Assert.Equal(Facing.Away, s.Circle.FigureOf(me).Facing);        // your side turns its back
        Assert.Equal(Facing.Toward, s.Circle.FigureOf(rival).Facing);

        // Everything is on the screen, your wizard (nearer) is the larger.
        var bounds = new Rect(0, 0, 1280, 720);
        foreach (var seat in new[] { me, rival })
        {
            foreach (var r in new[] { s.Circle.DiscRect(seat), s.Circle.FigureRect(seat) })
            {
                Assert.True(r.Width > 20 && r.Height > 10, $"{seat} has a box");
                Assert.True(r.X >= 0 && r.Y >= 0 && r.Right <= 1280 && r.Bottom <= 720, $"{seat} {r} stays on the screen");
            }
        }
        Assert.True(s.Circle.FigureRect(me).Height > s.Circle.FigureRect(rival).Height, "the near wizard is larger");

        var img = s.Draw();
        Assert.True(Seen.New || Near(img, 1280, 720, "#e9b93f", s.Circle.RingBox) > 400, "the gold hoop of the ring is drawn");

        // Control: with the rival's figure hidden its box changes a lot (so the pixels there are the figure's).
        var box = Abs(s.Circle, s.Circle.FigureRect(rival));
        s.Circle.FigureOf(rival).Visibility = Visibility.Hidden;
        var without = s.Draw();
        int changed = Diff(img, without, 1280, 720, box);
        output.WriteLine($"rival figure box pixels that change when it is hidden: {changed}");
        Assert.True(changed > 1500, "the figure is what is drawn there");
        s.Circle.FigureOf(rival).Visibility = Visibility.Visible;
        Assert.Equal(0, Diff(img, s.Draw(), 1280, 720));        // and shown again it is the same picture
    }

    [Fact]
    public void Four_v_four_puts_plates_in_the_gutters_and_everyone_on_the_screen()
    {
        var s = new Scene(1280, 720).Show(FourVFour(), 4);
        var seats = FourVFour().Wizards.Select(w => w.Seat).ToArray();
        var ringBox = Abs(s.Circle, s.Circle.RingBox);
        var plates = new List<(Seat Seat, Rect Box)>();
        foreach (var seat in seats)
        {
            var plate = s.Circle.PlateOf(seat)!;
            Assert.NotNull(plate);
            var box = plate.Parent!.RenderBounds;                      // the box that holds it (a scaled plate is smaller than it is laid out)
            plates.Add((seat, box));
            Assert.True(box.X >= 0 && box.Right <= 1280 && box.Y >= 0 && box.Y < 720, $"plate {seat} is on the screen {box}");
            if (seat.Team == 0) Assert.True(box.Right <= ringBox.X + 1, $"your plate {seat} stands left of the ring ({box.Right} <= {ringBox.X})");
            else Assert.True(box.X >= ringBox.Right - 1, $"their plate {seat} stands right of the ring");
            var d = s.Circle.DiscRect(seat);
            Assert.True(d.X >= 0 && d.Right <= 1280 && d.Y >= 0 && d.Bottom <= 720, $"disc of {seat} is on the screen");
            Assert.True(Abs(s.Circle, s.Circle.FigureRect(seat)).Y >= 0, $"the hat of {seat} clears the top");
        }
        for (int i = 0; i < plates.Count; i++)
            for (int j = i + 1; j < plates.Count; j++)
                Assert.False(Overlap(plates[i].Box, plates[j].Box), $"plates {plates[i].Seat} and {plates[j].Seat} do not overlap");

        // The places follow the reference order: your places 1 to 4 go round the bottom and left.
        double RingX(Seat q) => Centre(s.Circle.DiscRect(q)).X;
        Assert.True(RingX(new Seat(0, 2)) < RingX(new Seat(0, 0)), "place 3 is on the left of place 1");
        Assert.True(RingX(new Seat(1, 2)) > RingX(new Seat(1, 0)), "their place 3 is on the right");
        // Nearer wizards are drawn in front: the figures come in the tree in the order of their depth.
        var order = TreeOrder(s.Circle);
        Assert.True(order.IndexOf(s.Circle.FigureOf(new Seat(1, 0))) < order.IndexOf(s.Circle.FigureOf(new Seat(0, 0))), "the far wizard is drawn before the near one");
        Assert.True(order.IndexOf(s.Circle.SignsOf(new Seat(0, 0)).Back) < order.IndexOf(s.Circle.FigureOf(new Seat(0, 0))), "the back of the signs is behind the wizard");
        Assert.True(order.IndexOf(s.Circle.SignsOf(new Seat(0, 0)).Front) > order.IndexOf(s.Circle.FigureOf(new Seat(0, 0))), "the front of the signs is before the wizard");
        Assert.True(order.IndexOf(s.Circle.DiscOf(new Seat(0, 0))) < order.IndexOf(s.Circle.FigureOf(new Seat(1, 0))), "every disc is under every figure");

        // The effects of a wizard go round it as signs.
        Assert.True(s.Circle.SignsOf(new Seat(0, 0)).Look.Signs.Count >= 3, "Aric has signs round him");
        Assert.True(s.Circle.SignsOf(new Seat(1, 2)).Look.IsStunned, "Gale is stunned");
        var img = s.Draw();
        Assert.True(Seen.New || Near(img, 1280, 720, "#e9b93f", ringBox) > 800);          // the ring of the new look: NewLookPaintGlTests
    }

    private static bool Overlap(Rect a, Rect b) => a.X < b.Right - 0.5 && b.X < a.Right - 0.5 && a.Y < b.Bottom - 0.5 && b.Y < a.Bottom - 0.5;

    private static List<Element> TreeOrder(CircleView c) => c.VisualChildren.ToList();

    [Fact]
    public void Eight_a_side_is_a_wide_circle_with_plates_in_rows_above_and_below()
    {
        var s = new Scene(1600, 900).Show(EightVEight(), 8);
        var view = EightVEight();
        var ring = Abs(s.Circle, s.Circle.RingBox);
        Assert.True(CircleLayout.IsWide(8));
        var theirs = new List<Rect>(); var ours = new List<Rect>();
        foreach (var w in view.Wizards)
        {
            var box = s.Circle.PlateOf(w.Seat)!.Parent!.RenderBounds;
            Assert.True(box.X >= 0 && box.Right <= 1600 && box.Y >= 0 && box.Bottom <= 900, $"plate {w.Seat} {box} is on the screen");
            (w.Seat.Team == 0 ? ours : theirs).Add(box);
            var f = Abs(s.Circle, s.Circle.FigureRect(w.Seat));
            Assert.True(f.Y >= 0 && s.Circle.DiscRect(w.Seat).Bottom <= 900, $"figure {w.Seat} is on the screen");
        }
        Assert.True(theirs.All(b => b.Bottom <= ring.Y + ring.Height * 0.5), "their plates are in a row above");
        Assert.True(ours.All(b => b.Y >= ring.Y + ring.Height * 0.5), "your plates are in a row below");
        Assert.True(theirs.Select(b => b.Y).Distinct().Count() == 1 && ours.Select(b => b.Y).Distinct().Count() == 1, "each row is level");
        foreach (var row in new[] { theirs, ours })
        {
            var sorted = row.OrderBy(b => b.X).ToList();
            for (int i = 1; i < sorted.Count; i++) Assert.True(sorted[i].X >= sorted[i - 1].Right - 0.5, "the plates of a row do not overlap");
        }
        // Your row is in the order of the places, left to right.
        var mine = view.Wizards.Where(w => w.Seat.Team == 0).OrderBy(w => w.Seat.Position).Select(w => s.Circle.PlateOf(w.Seat)!.Parent!.RenderBounds.X).ToList();
        Assert.Equal(mine.OrderBy(x => x), mine);
        // Two rows of wizards: yours along the front, theirs along the back.
        Assert.True(s.Circle.DiscRect(new Seat(0, 3)).Y > s.Circle.DiscRect(new Seat(1, 3)).Y, "your row is in front of theirs");
        // The defeated one is down.
        Assert.Equal(Pose.Down, s.Circle.FigureOf(new Seat(1, 6)).Pose);
        var img = s.Draw();
        Assert.True(Near(img, 1600, 900, "#e9b93f", ring) > 800);
    }

    [Fact]
    public void Wide_inset_leaves_room_on_each_side_of_a_wide_circle_and_a_narrow_one_ignores_it()
    {
        var wide = new Scene(1600, 900).Show(EightVEight(), 8);
        double before = wide.Circle.RingBox.X, beforeW = wide.Circle.RingBox.Width;
        wide.Circle.WideInset = 240;
        wide.Host.Layout(1600, 900);
        Assert.True(wide.Circle.RingBox.X > before + 200, $"the ring moved in ({before} -> {wide.Circle.RingBox.X})");
        Assert.True(wide.Circle.RingBox.Width < beforeW - 300, "and is narrower");
        Assert.True(wide.Circle.RingBox.Right <= 1600 - 200);
        var narrow = new Scene(1280, 720).Show(FourVFour(), 4);
        double x = narrow.Circle.RingBox.X;
        narrow.Circle.WideInset = 240;
        Assert.Equal(x, narrow.Circle.RingBox.X);
    }

    // ================================================================ targeting, acting, picked

    [Fact]
    public void The_acting_wizard_is_lit_and_a_needle_points_to_it()
    {
        var view = FourVFour();
        var rival = new Seat(1, 1); var me = new Seat(0, 0);
        var s = new Scene(1280, 720).Show(view, 4, acting: rival);
        Assert.True(s.Circle.PointerShown, "the needle is there");
        var lit = s.Draw();
        var disc = Abs(s.Circle, s.Circle.DiscRect(rival));
        int gold = Near(lit, 1280, 720, "#f2cf63", disc, 10);

        var s2 = new Scene(1280, 720).Show(view, 4, acting: me);          // control: somebody else is lit
        var other = s2.Draw();
        int goldOther = Near(other, 1280, 720, "#f2cf63", Abs(s2.Circle, s2.Circle.DiscRect(rival)), 10);
        output.WriteLine($"gold on their place 2's disc: lit {gold}, not lit {goldOther}");
        Assert.True(Seen.New ? Diff(lit, other, 1280, 720, disc) > 150 : gold > goldOther + 150, "the lit disc has the gold rim");

        // The needle: no acting wizard, no needle; and the picture changes where it lay.
        s.Circle.Show(view, 4, Array.Empty<Seat>(), null);
        Assert.False(s.Circle.PointerShown);
        var dark = s.Draw();
        Assert.True(Diff(lit, dark, 1280, 720) > 600, "the picture without a lit disc and needle differs");
        Assert.True(Seen.New || Near(lit, 1280, 720, "#f2cf63", s.Circle.RingBox, 6) > Near(dark, 1280, 720, "#f2cf63", s.Circle.RingBox, 6) + 200, "more gold on the ring when a disc is lit");
    }

    [Fact]
    public void Targetable_and_picked_places_glow_and_their_plates_light_up()
    {
        var view = FourVFour();
        var target = new Seat(1, 0); var plain = new Seat(1, 3);
        var none = new Scene(1280, 720).Show(view, 4, acting: new Seat(0, 0));
        var quiet = none.Draw();
        var s = new Scene(1280, 720).Show(view, 4, new[] { target, new Seat(1, 1) }, new Seat(0, 0));
        var lit = s.Draw();
        var disc = Abs(s.Circle, s.Circle.DiscRect(target));
        Assert.True(Diff(quiet, lit, 1280, 720, disc.Inflate(8)) > 150, "a targetable disc is ringed with dashes");
        Assert.True(Diff(quiet, lit, 1280, 720, s.Circle.PlateOf(target)!.Parent!.RenderBounds) > 150, "a targetable plate is outlined");
        Assert.True(Diff(quiet, lit, 1280, 720, Abs(s.Circle, s.Circle.DiscRect(plain)).Inflate(8)) < 20, "a place that cannot be picked is as before");
        Assert.True(Diff(quiet, lit, 1280, 720, s.Circle.PlateOf(plain)!.Parent!.RenderBounds) < 20, "and so is its plate");

        // Picked: a gold glow and ring, different again from just targetable.
        var p = new Scene(1280, 720).Show(view, 4, new[] { target }, new Seat(0, 0), new[] { target });
        var picked = p.Draw();
        Assert.True(Diff(lit, picked, 1280, 720, disc.Inflate(8)) > 400, "a picked disc is lit gold");
        Assert.True(p.Circle.PlateOf(target)!.IsPicked);
        Assert.True(Diff(lit, picked, 1280, 720, p.Circle.PlateOf(target)!.Parent!.RenderBounds) > 2500, "a picked plate has a yellow paper and a thicker edge");
        var plateBox = p.Circle.PlateOf(target)!.Parent!.RenderBounds;
        Assert.True(Seen.New || Near(picked, 1280, 720, "#ffd83a", plateBox, 24) > Near(lit, 1280, 720, "#ffd83a", plateBox, 24) + 1500, "yellow, as the picked plate is in WPF, and more than a plate that may only be picked");
    }

    // ================================================================ the mouse

    [Fact]
    public void A_click_on_a_wizard_a_disc_or_a_plate_says_whose_it_is()
    {
        var s = new Scene(1280, 720).Show(OneVOne(), 1);
        var me = new Seat(0, 0); var rival = new Seat(1, 0);

        // The body of a figure.
        var fig = Abs(s.Circle, s.Circle.FigureRect(rival));
        s.Click(fig.X + fig.Width / 2, fig.Y + fig.Height * 0.5);
        Assert.Equal(new[] { rival }, s.Clicked);
        Assert.Same(s.Circle, s.Host.HitAt(new Point(fig.X + fig.Width / 2, fig.Y + fig.Height * 0.5)));

        // The front rim of a disc, under the feet (the disc takes this one).
        var disc = Abs(s.Circle, s.Circle.DiscRect(me));
        double dx = disc.X + disc.Width / 2, dy = disc.Y + disc.Height * 0.85;
        Assert.IsType<SigilDisc>(s.Host.HitAt(new Point(dx, dy)));
        s.Click(dx, dy);
        Assert.Equal(new[] { rival, me }, s.Clicked);

        // A plate.
        var plate = s.Circle.PlateOf(rival)!;
        var pb = plate.RenderBounds;
        s.Click(pb.X + pb.Width / 2, pb.Y + 8);
        Assert.Equal(new[] { rival, me, rival }, s.Clicked);

        // Nothing: the felt in a corner, and the corner of a figure's box beside its body.
        s.Click(3, 3);
        s.Click(fig.X + fig.Width * 0.05, fig.Y + fig.Height * 0.3);
        Assert.Equal(3, s.Clicked.Count);

        // The right button picks nothing.
        s.Mouse(WindowEventKind.MouseDown, fig.X + fig.Width / 2, fig.Y + fig.Height * 0.5);
        s.Host.Dispatch(new WindowEvent(WindowEventKind.MouseDown, (int)(fig.X + fig.Width / 2), (int)(fig.Y + fig.Height * 0.5), Button: MouseButton.Right));
        Assert.Equal(4, s.Clicked.Count);       // (the first of these two was the left button)
    }

    [Fact]
    public void Every_plate_and_every_disc_of_four_a_side_maps_to_its_own_seat()
    {
        var view = FourVFour();
        var s = new Scene(1280, 720).Show(view, 4);
        foreach (var w in view.Wizards)
        {
            s.Clicked.Clear();
            var pb = s.Circle.PlateOf(w.Seat)!.RenderBounds;
            s.Click(pb.X + pb.Width / 2, pb.Y + 6);
            Assert.Equal(new[] { w.Seat }, s.Clicked);
        }
        // The front rim of each disc that is in the open (no wizard's body in front of it).
        int tried = 0;
        foreach (var w in view.Wizards)
        {
            var d = Abs(s.Circle, s.Circle.DiscRect(w.Seat));
            double x = d.X + d.Width / 2, y = d.Y + d.Height * 0.88;
            if (s.Circle.SeatAt(new Point(x, y)) != w.Seat || s.Host.HitAt(new Point(x, y)) is not SigilDisc) continue;
            tried++;
            s.Clicked.Clear();
            s.Click(x, y);
            Assert.Equal(new[] { w.Seat }, s.Clicked);
        }
        Assert.True(tried >= 4, $"at least four discs were clicked on their rim ({tried})");
        // Where two wizards' boxes meet, the nearer one gets the click.
        var a = Abs(s.Circle, s.Circle.FigureRect(new Seat(0, 0)));
        Assert.Equal(new Seat(0, 0), s.Circle.SeatAt(new Point(a.X + a.Width / 2, a.Y + a.Height * 0.6)));
    }

    [Fact]
    public void The_mouse_on_a_minion_shows_its_spells_button_and_the_button_is_forwarded()
    {
        var pack = SampleContent.StarterPack;
        var kind = pack.Minions.First();
        int full = kind.HealthAt(50);
        var me = W(0, 0, "Aric Emberkin", "fire", 1493, 1493, 1, 0, player: true);
        var pet = W(0, 1, kind.Name, kind.SchoolId, full, full, 0, 0) with { Minion = new MinionView(kind, new Seat(0, 0), kind.Rank, 3, full, false, 0) };
        var view = Duel(new[] { me, pet, W(1, 0, "Bryn Frostvar", "ice", 2019, 2019, 1, 0) });
        var s = new Scene(1280, 720).Show(view, 2);
        var plate = s.Circle.PlateOf(pet.Seat)!;
        Assert.False(plate.SpellsShown);
        var fig = Abs(s.Circle, s.Circle.FigureRect(pet.Seat));
        s.Mouse(WindowEventKind.MouseMove, fig.X + fig.Width / 2, fig.Y + fig.Height * 0.6);
        Assert.True(plate.SpellsShown, "the mouse on the minion shows the button");
        s.Mouse(WindowEventKind.MouseMove, 640, 4);
        Assert.False(plate.SpellsShown, "and away from it hides it again");
        plate.AskSpells();
        Assert.Equal(new[] { kind }, s.Spells);
        Assert.True(s.Circle.SignsOf(pet.Seat).IsSmall, "a minion's signs are in the small form");
        Assert.NotNull(s.Draw());
    }

    // ================================================================ the plan of a wizard of the own side, the preview

    [Fact]
    public void A_chosen_spell_shows_as_a_small_card_on_the_plate()
    {
        var spell = Damaging;
        var view = FourVFour() with { Plans = new[] { new PlanView(new Seat(0, 1), spell, new[] { new Seat(1, 0) }) } };
        var s = new Scene(1280, 720).Show(view, 4);
        var plate = s.Circle.PlateOf(new Seat(0, 1))!;
        Assert.NotNull(plate.ChosenShown);
        Assert.Equal(spell.Id, plate.ChosenShown!.Spell.Id);
        Assert.Null(s.Circle.PlateOf(new Seat(0, 0))!.ChosenShown);
        s.Host.Layout(1280, 720);
        Assert.True(Walk(plate).OfType<SignDot>().Any(), "the sign of where it goes is beside the card");
        Assert.True(Walk(plate).OfType<CardControl>().Any(), "the small card is there");
        Assert.True(plate.RenderBounds.Height > s.Circle.PlateOf(new Seat(0, 0))!.RenderBounds.Height - 40, "the plate holds it");
    }

    private static IEnumerable<Element> Walk(Element e)
    {
        yield return e;
        foreach (var c in e.VisualChildren)
            foreach (var d in Walk(c)) yield return d;
    }

    [Fact]
    public void The_preview_stands_in_the_middle_clear_of_every_wizard_and_goes_away()
    {
        var s = new Scene(1280, 720).Show(FourVFour(), 4);
        Assert.Null(s.Circle.PreviewRect);
        var before = s.Draw();
        s.Circle.SetPreview("Cinder Strike", new[] { "Hits Bryn for about 410 Fire.", "Bryn's Fire shield takes 80% of it." });
        s.Host.Layout(1280, 720);
        var spot = s.Circle.PreviewRect;
        Assert.NotNull(spot);
        foreach (var w in FourVFour().Wizards)
        {
            var f = s.Circle.FigureRect(w.Seat);
            double side = f.Width * 0.2;
            Assert.False(Overlap(spot!.Value, new Rect(f.X + side, f.Y, f.Width - 2 * side, f.Height)), $"the preview does not cover {w.Name}");
        }
        var ring = s.Circle.RingBox;
        Assert.True(Math.Abs(Centre(spot!.Value).X - (ring.X + ring.Width / 2)) < 330, "it is near the middle");
        var shown = s.Draw();
        Assert.True(Diff(before, shown, 1280, 720, Abs(s.Circle, spot.Value)) > 3000, "the panel is drawn");
        Assert.True(Seen.New || Near(shown, 1280, 720, Palette.Gold, Abs(s.Circle, spot.Value).Inflate(3), 10) > 100, "with a gold edge");
        s.Circle.ClearPreview();
        Assert.Null(s.Circle.PreviewRect);
        Assert.Equal(0, Diff(before, s.Draw(), 1280, 720, tolerance: 20));
    }

    [Fact]
    public void A_global_spell_lies_on_the_star_of_the_ring()
    {
        var spell = Pick(s => s.Effects.Any(e => e is GlobalEffect));
        var plain = new Scene(1280, 720).Show(OneVOne(), 1);
        var a = plain.Draw();
        var withGlobal = new Scene(1280, 720).Show(OneVOne() with { Global = spell }, 1);
        var b = withGlobal.Draw();
        var star = Abs(withGlobal.Circle, withGlobal.Circle.RingBox);
        Assert.True(Diff(a, b, 1280, 720, new Rect(star.X + star.Width * 0.35, star.Y + star.Height * 0.3, star.Width * 0.3, star.Height * 0.4)) > 800, "the picture of the global spell is on the star");
    }

    // ================================================================ floating numbers

    [Fact]
    public void A_float_rises_fades_and_goes()
    {
        var s = new Scene(1280, 720).Show(OneVOne(), 1);
        var rival = new Seat(1, 0);
        s.Circle.Float(new Seat(7, 7), "-1", "#ffffff");        // no such place: nothing
        Assert.Empty(s.Circle.FloatingNow);
        var empty = s.Draw();
        s.Circle.Float(rival, "−418", "#c8452b", 34, linger: true);
        Assert.Single(s.Circle.FloatingNow);
        var disc = s.Circle.DiscRect(rival);
        var f = s.Circle.FloatingNow[0];
        Assert.Equal(disc.X + disc.Width / 2, f.X, 3);
        Assert.Equal(disc.Y - disc.Height * 0.2, f.Y, 3);

        var t0 = s.Draw();
        var area = new Rect(Abs(s.Circle, disc).X - 80, Abs(s.Circle, disc).Y - 140, disc.Width + 160, 160);
        int atOnce = Diff(empty, t0, 1280, 720, area);
        Assert.True(atOnce > 1500, $"the number is drawn at once ({atOnce})");

        // After a second it has risen (the chip is higher) and is still full; a lingering one is slower than a plain one.
        s.Circle.Tick(1000);
        var t1 = s.Draw();
        Assert.True(Diff(t0, t1, 1280, 720, area) > 1500, "it moved");
        Assert.True(Seen.New ? Diff(empty, t1, 1280, 720, area) > 1500 : Near(t1, 1280, 720, "#c8452b", area, 20) > 80, "its colour is still strong");
        s.Circle.Tick(1000);       // age 2000 of 2200: fading
        var t2 = s.Draw();
        Assert.True(Seen.New ? Diff(empty, t2, 1280, 720, area, 60) < Diff(empty, t1, 1280, 720, area, 60) : Near(t2, 1280, 720, "#c8452b", area, 20) < Near(t1, 1280, 720, "#c8452b", area, 20), "it fades");
        s.Circle.Tick(300);
        Assert.Empty(s.Circle.FloatingNow);
        Assert.Equal(0, Diff(empty, s.Draw(), 1280, 720, tolerance: 6));

        // A plain one is gone sooner, and ClearFloats clears at once.
        s.Circle.Float(rival, "+90", "#63d94f");
        s.Circle.Tick(1399);
        Assert.Single(s.Circle.FloatingNow);
        s.Circle.Tick(2);
        Assert.Empty(s.Circle.FloatingNow);
        s.Circle.Float(rival, "a", "#fff"); s.Circle.Float(new Seat(0, 0), "b", "#fff");
        Assert.Equal(2, s.Circle.FloatingNow.Count);
        s.Circle.ClearFloats();
        Assert.Empty(s.Circle.FloatingNow);
    }

    /// <summary>The twin of the WPF <c>ClearerMessagesTests</c>: a boss's words stay as long as told, wrap, stay inside the circle and do not cover each other.</summary>
    [Theory]
    [InlineData(1280, 720)]
    [InlineData(1024, 600)]
    public void A_bosss_words_stay_wrap_and_do_not_cover_each_other(int w, int h)
    {
        const string words = "I turn a page: a small trap of one school on each of you. When 3 of that school hang anywhere, I read out its big spell instead.";
        var s = new Scene(w, h).Show(OneVOne(), 1);
        var rival = new Seat(1, 0);
        for (int i = 0; i < 3; i++) s.Circle.Float(rival, words, "#c8452b", 18, linger: true, lasts: 8000);
        var img = s.Draw();
        if (Environment.GetEnvironmentVariable("WIZARDSDUEL_LOOK") is { Length: > 0 } folder)
            ArcanaDuel.Render.Png.PngWriter.WriteFile(System.IO.Path.Combine(folder, $"gl-messages_{w}x{h}.png"), img, w, h);
        var boxes = s.Circle.FloatingNow.Select(f => f.Box!.Value).ToArray();
        for (int i = 0; i < boxes.Length; i++)
        {
            Assert.True(boxes[i].Width <= 450, $"wrapped: {boxes[i].Width:0} wide");
            Assert.True(boxes[i].X >= 0 && boxes[i].Right <= w && boxes[i].Y >= 0 && boxes[i].Bottom <= h, $"inside the circle: {boxes[i]}");
            for (int j = i + 1; j < boxes.Length; j++)
                Assert.True(boxes[i].Right <= boxes[j].X || boxes[j].Right <= boxes[i].X || boxes[i].Bottom <= boxes[j].Y || boxes[j].Bottom <= boxes[i].Y, $"{boxes[i]} and {boxes[j]}");
        }
        s.Circle.Tick(7999);
        Assert.Equal(3, s.Circle.FloatingNow.Count);
        s.Circle.Tick(2);
        Assert.Empty(s.Circle.FloatingNow);
    }

    [Fact]
    public void The_duel_screen_gives_a_bosss_words_and_its_cheat_tag_their_time()
    {
        var view = OneVOne();
        var screen = new DuelScreen();
        screen.ShowSnapshot(view, PlaySpeed.Fast, false, null, Array.Empty<Seat>(), null, null);
        var host = new UiHost { Root = screen };
        host.Layout(1280, 720);
        screen.TestStep(new DuelStep.BossSays(new Seat(1, 0), "Here it comes.") { Before = view, After = view });
        var said = Assert.Single(screen.Circle.FloatingNow);
        Assert.Equal(StepTiming.MessageTime("Here it comes.", PlaySpeed.Fast).TotalMilliseconds, said.Lasts);
    }

    [Fact]
    public void The_minus_sign_of_a_number_is_in_the_font()
    {
        var face = TrueType.Read(Fonts.Bold());
        Assert.True(face.GlyphIndex(0x2212) > 0, "U+2212 has a glyph in Lato Bold");
        Assert.True(face.GlyphIndex(0x2192) >= 0);
    }

    // ================================================================ the cast

    private static (Scene Scene, DuelStep.Cast Step) Casting(Spell spell, CastHit[] hits, CastOutcome outcome = CastOutcome.Resolved, int healing = 0, int w = 1280, int h = 720)
    {
        var view = FourVFour();
        var s = new Scene(w, h).Show(view, 4);
        return (s, CastOf(spell, view, new Seat(0, 0), hits, outcome, healing));
    }

    [Fact]
    public void A_cast_is_drawn_at_each_point_of_its_progress()
    {
        var spell = Damaging;
        var target = new Seat(1, 0);
        var (s, step) = Casting(spell, new[] { Hit(target, 418, crit: true) });
        var rest = s.Draw();

        s.Circle.BeginCast(step);
        Assert.Equal(CastShape.Bolt, s.Circle.CastShapeNow);
        Assert.Equal(Pose.Cast, s.Circle.FigureOf(new Seat(0, 0)).Pose);
        Assert.Equal(Pose.Stand, s.Circle.FigureOf(target).Pose);
        var ring = Abs(s.Circle, s.Circle.RingBox);

        var frames = new Dictionary<double, byte[]>();
        var cardShown = new Dictionary<double, bool>();
        foreach (double t in new[] { 0.0, 0.2, 0.38, 0.5, 0.58, 0.68, 0.9, 1.0 })
        {
            s.Circle.SetCastProgress(t);
            cardShown[t] = s.Circle.CardLayer.Visibility == Visibility.Visible;
            frames[t] = s.Draw();
            output.WriteLine($"t={t:0.00}: {Diff(rest, frames[t], 1280, 720)} pixels differ from the ring at rest");
        }

        // t = 0: the card has only begun to come up from the caster and nothing else yet.
        Assert.True(cardShown[0.0] && cardShown[0.2] && cardShown[0.38], "the card layer is up until 0.41");
        Assert.False(cardShown[0.5] || cardShown[0.68] || cardShown[1.0], "and is gone after it");
        Assert.True(Diff(rest, frames[0.2], 1280, 720, ring) > 15000, "the card is shown large in the middle at 0.2");
        // At 0.2 it is full size, at 0.38 it is going (smaller and fainter), at 0.5 it is gone.
        int card02 = Diff(rest, frames[0.2], 1280, 720, ring), card038 = Diff(rest, frames[0.38], 1280, 720, ring), card05 = Diff(rest, frames[0.5], 1280, 720, ring);
        Assert.True(card038 < card02, "the card is leaving at 0.38");
        Assert.True(card05 < card038, "and is gone by 0.5 (only the spell on its way is left)");
        // The spell on its way: at 0.5 something is between the caster and the target and nothing is at the target yet.
        Assert.True(card05 > 800, "the bolt is in the air");
        // Contact: the number and the flash are at the target; the number chip is paper-coloured with the school colour in it.
        var tp = Abs(s.Circle, s.Circle.RingBox);      // the chip is kept inside the ring box (pushed down from the head of a far wizard)
        Assert.True(Diff(frames[0.5], frames[0.68], 1280, 720, tp) > 3000, "the number pops up at the target after contact");
        Assert.True(Seen.New || Near(frames[0.68], 1280, 720, Palette.Paper, tp, 6) > Near(frames[0.5], 1280, 720, Palette.Paper, tp, 6) + 3000, "as a paper chip");
        var above = tp.Inflate(0, 80);      // the word sits over the chip, which can be at the top of the ring box
        Assert.True(Seen.New ? Diff(rest, frames[0.9], 1280, 720, above) > 100 : Near(frames[0.9], 1280, 720, Palette.Gold, above, 14) > Near(rest, 1280, 720, Palette.Gold, above, 14) + 100, "with the word Critical! in gold above it");
        // The struck target recoils from contact on, the caster stays posed to cast.
        Assert.Equal(Pose.Hit, s.Circle.FigureOf(target).Pose);
        Assert.Equal(Pose.Cast, s.Circle.FigureOf(new Seat(0, 0)).Pose);

        // The frames are all different from each other where it matters (a still picture would fail this).
        Assert.True(Diff(frames[0.2], frames[0.5], 1280, 720) > 5000);
        Assert.True(Diff(frames[0.58], frames[0.9], 1280, 720) > 3000);

        // End: the cast goes and the ring is as it was.
        s.Circle.ClearCast();
        Assert.Null(s.Circle.CastShapeNow);
        Assert.Equal(Pose.Stand, s.Circle.FigureOf(target).Pose);
        Assert.Equal(Pose.Stand, s.Circle.FigureOf(new Seat(0, 0)).Pose);
        Assert.Equal(0, Diff(rest, s.Draw(), 1280, 720, tolerance: 6));
    }

    [Fact]
    public void Each_kind_of_spell_takes_its_own_shape()
    {
        var me = new Seat(0, 0);
        Spell? Find(Func<Spell, bool> t) => Spells.FirstOrDefault(t);
        var heal = Find(sp => !sp.IsDamaging && sp.Effects.Any(e => e is HealEffect) && sp.Mode != TargetMode.AllEnemies);
        var blade = Find(sp => sp.Effects.Any(e => e is BladeEffect) && !sp.IsDamaging);
        var shield = Find(sp => sp.Effects.Any(e => e is ShieldEffect) && !sp.IsDamaging);
        var trap = Find(sp => sp.Effects.Any(e => e is TrapEffect) && !sp.IsDamaging);
        var weak = Find(sp => sp.Effects.Any(e => e is WeaknessEffect) && !sp.IsDamaging);
        var all = Find(sp => sp.IsDamaging && sp.Mode == TargetMode.AllEnemies);
        var dot = Find(sp => sp.Effects.Any(e => e is DotEffect) && !sp.IsDamaging);
        Assert.NotNull(heal); Assert.NotNull(blade); Assert.NotNull(shield); Assert.NotNull(trap); Assert.NotNull(weak); Assert.NotNull(all); Assert.NotNull(dot);

        CastShape ShapeOf(Spell spell, CastHit[] hits, CastOutcome outcome = CastOutcome.Resolved, int healing = 0)
        {
            var (s, step) = Casting(spell, hits, outcome, healing);
            s.Circle.BeginCast(step);
            return s.Circle.CastShapeNow!.Value;
        }
        Assert.Equal(CastShape.Bolt, ShapeOf(Damaging, new[] { Hit(new Seat(1, 0), 300) }));
        Assert.Equal(CastShape.Spread, ShapeOf(all!, new[] { Hit(new Seat(1, 0), 200), Hit(new Seat(1, 1), 200) }));
        Assert.Equal(CastShape.Drain, ShapeOf(Damaging, new[] { Hit(new Seat(1, 0), 300) }, healing: 90));
        Assert.Equal(CastShape.Heal, ShapeOf(heal!, new[] { Hit(me, healing: 400) }));
        Assert.Equal(CastShape.Blade, ShapeOf(blade!, new[] { Hit(me) }));
        Assert.Equal(CastShape.Shield, ShapeOf(shield!, new[] { Hit(me) }));
        Assert.Equal(CastShape.Trap, ShapeOf(trap!, new[] { Hit(me) }));
        Assert.Equal(CastShape.Weakness, ShapeOf(weak!, new[] { Hit(new Seat(1, 0)) }));
        Assert.Equal(CastShape.OverTime, ShapeOf(dot!, new[] { Hit(new Seat(1, 0)) }));
        Assert.Equal(CastShape.Fizzle, ShapeOf(Damaging, Array.Empty<CastHit>(), CastOutcome.Fizzled));
        Assert.Equal(CastShape.Settle, ShapeOf(Damaging, Array.Empty<CastHit>(), CastOutcome.Delayed));
    }

    /// <summary>One cast of each kind.</summary>
    private static List<(string Name, Spell Spell, CastHit[] Hits, CastOutcome Outcome, int Healing)> EveryKind()
    {
        var me = new Seat(0, 0); var rival = new Seat(1, 0);
        var all = Spells.First(sp => sp.IsDamaging && sp.Mode == TargetMode.AllEnemies);
        return new()
        {
            ("bolt", Damaging, new[] { Hit(rival, 300) }, CastOutcome.Resolved, 0),
            ("spread", all, new[] { Hit(rival, 200), Hit(new Seat(1, 1), 200), Hit(new Seat(1, 2), 200) }, CastOutcome.Resolved, 0),
            ("drain", Damaging, new[] { Hit(rival, 300) }, CastOutcome.Resolved, 90),
            ("heal", Spells.First(sp => !sp.IsDamaging && sp.Effects.Any(e => e is HealEffect) && sp.Mode != TargetMode.AllEnemies), new[] { Hit(me, healing: 400) }, CastOutcome.Resolved, 0),
            ("blade", Spells.First(sp => sp.Effects.Any(e => e is BladeEffect) && !sp.IsDamaging), new[] { Hit(me) }, CastOutcome.Resolved, 0),
            ("shield", Spells.First(sp => sp.Effects.Any(e => e is ShieldEffect) && !sp.IsDamaging), new[] { Hit(me) }, CastOutcome.Resolved, 0),
            ("trap", Spells.First(sp => sp.Effects.Any(e => e is TrapEffect) && !sp.IsDamaging), new[] { Hit(me) }, CastOutcome.Resolved, 0),
            ("weakness", Spells.First(sp => sp.Effects.Any(e => e is WeaknessEffect) && !sp.IsDamaging), new[] { Hit(rival) }, CastOutcome.Resolved, 0),
            ("over time", Spells.First(sp => sp.Effects.Any(e => e is DotEffect) && !sp.IsDamaging), new[] { Hit(rival) }, CastOutcome.Resolved, 0),
            ("fizzle", Damaging, Array.Empty<CastHit>(), CastOutcome.Fizzled, 0),
            ("settle", Damaging, Array.Empty<CastHit>(), CastOutcome.Delayed, 0),
        };
    }

    /// <summary>The new look: every kind is drawn anew, and no number stands on a paper chip (the twin of the App's <c>SpellLookTests</c>).</summary>
    [Fact]
    public void In_the_new_look_every_kind_of_cast_is_painted()
    {
        try
        {
            (ArcanaDuel.Art.NewLook.On, ArcanaDuel.Art.NewLook.Wait) = (true, true);
            var pictures = new Dictionary<string, byte[]>();
            foreach (var (name, spell, hits, outcome, healing) in EveryKind())
            {
                var (s, step) = Casting(spell, hits, outcome, healing);
                var rest = s.Draw();
                s.Circle.BeginCast(step);
                foreach (double t in new[] { 0.45, 0.55, 0.7 })
                {
                    s.Circle.SetCastProgress(t);
                    var img = s.Draw();
                    Look($"cast_{name}_{t * 100:0}", img);
                    if (t == 0.55) pictures[name] = img;
                    if (t != 0.7 || !hits.Any(h => h.Damage > 0)) continue;
                    Assert.True(Orange(img) > Orange(rest) + 300, $"{name}: {Orange(img)} orange against {Orange(rest)}");
                    Assert.True(Near(img, 1280, 720, Palette.Paper, new Rect(0, 0, 1280, 720), 1) < Near(rest, 1280, 720, Palette.Paper, new Rect(0, 0, 1280, 720), 1) + 500, $"{name}: a paper chip");
                }
                s.Circle.ClearCast();
                Assert.Equal(0, Diff(rest, s.Draw(), 1280, 720, tolerance: 6));
            }
            var names = pictures.Keys.ToArray();
            for (int i = 0; i < names.Length; i++)
                for (int j = i + 1; j < names.Length; j++)
                    if (names[i] != "bolt" || names[j] != "drain") Assert.True(Diff(pictures[names[i]], pictures[names[j]], 1280, 720) > 150, $"{names[i]} and {names[j]} are the same picture");
        }
        finally { Seen.AsStarted(); }
    }

    /// <summary>A word is painted once and kept as one picture. Letter by letter and layer by layer, the words of a big duel took more than half of every frame.</summary>
    [Theory]
    [InlineData(14), InlineData(23.5), InlineData(40)]
    public void A_word_of_the_new_look_is_one_picture_and_looks_as_its_letters_did(double size)
    {
        var resources = new DrawResources();
        byte[] Draw(bool letterByLetter) => Draw2DSurface.RenderRgba(260, 90, canvas =>
        {
            canvas.Clear(new ColorF(.2f, .5f, .4f, 1));
            var dc = new DrawingContext(canvas, UiFonts.Lato(), letterByLetter ? new DrawResources() : resources);
            if (letterByLetter) dc.PushClip(new Rect(0, 0, 260, 90), .01);       // a picture can not be cut round, so under a round clip the letters are drawn one by one
            new LookBoard(dc).Words("Ab 35%", 130, 30, size, ArcanaDuel.Art.Look.Inked.Title);
        });
        ArcanaDuel.Art.NewLook.On = true;       // its letters have round ends
        byte[] one, letters;
        try { (one, letters) = (Draw(false), Draw(true)); }
        finally { Seen.AsStarted(); }
        Assert.Equal(1, resources.TexturesCreated);
        // The letters lay between the pixels, the picture lies on them: up to half a pixel apart, so a pixel is compared with the ones round it.
        int far = 0;
        for (int y = 1; y < 89; y++)
            for (int x = 1; x < 259; x++)
            {
                int best = 999;
                for (int by = -1; by <= 1; by++)
                    for (int bx = -1; bx <= 1; bx++)
                        best = Math.Min(best, Enumerable.Range(0, 3).Max(c => Math.Abs(one[(y * 260 + x) * 4 + c] - letters[((y + by) * 260 + x + bx) * 4 + c])));
                if (best > 60) far++;
            }
        output.WriteLine($"{size}: {far} pixels are other ones");
        Assert.InRange(far, 0, 60);
        Assert.InRange(Diff(one, new byte[one.Length], 260, 90, tolerance: 250), 200, 260 * 90);       // there is something bright
    }

    /// <summary>What turns and grows is cut out at a few sizes only. When each size on the way was cut out anew, a spell took up to 200 ms for a frame (user 2026-12-24: 60 frames a second).</summary>
    [Fact]
    public void In_the_new_look_nothing_is_cut_out_anew_because_it_moves()
    {
        try
        {
            (ArcanaDuel.Art.NewLook.On, ArcanaDuel.Art.NewLook.Wait) = (true, true);
            int signs = 0;
            var casts = new List<(string, int)>();
            var turning = new Scene(1280, 720).Show(FourVFour(), 4);
            Draw2DSurface.RenderRgba(1280, 720, canvas =>
            {
                int Frames(int n)
                {
                    int before = turning.Host.Resources.TexturesCreated;
                    for (int i = 0; i < n; i++) { turning.Circle.Tick(170); turning.Host.Render(canvas); canvas.Flush(); }
                    return turning.Host.Resources.TexturesCreated - before;
                }
                Frames(40);
                signs = Frames(40);
            });
            foreach (var (name, spell, hits, outcome, healing) in EveryKind())
            {
                var (s, step) = Casting(spell, hits, outcome, healing);
                Draw2DSurface.RenderRgba(1280, 720, canvas =>
                {
                    int Cast(double from)
                    {
                        int before = s.Host.Resources.TexturesCreated;
                        s.Circle.BeginCast(step);
                        for (int i = 0; i < 50; i++) { s.Circle.SetCastProgress((i + from) / 50); s.Host.Render(canvas); canvas.Flush(); }
                        s.Circle.ClearCast();
                        return s.Host.Resources.TexturesCreated - before;
                    }
                    Cast(0);
                    casts.Add((name, Cast(.5)));
                });
            }
            output.WriteLine($"signs {signs}; {string.Join(", ", casts)}");
            Assert.InRange(signs, 0, 10);
            Assert.All(casts, c => Assert.InRange(c.Item2, 0, c.Item1 is "bolt" or "spread" or "drain" ? 300 : 40));       // a beam has another shape in every frame
        }
        finally { Seen.AsStarted(); }
    }

    [Fact]
    public void In_the_new_look_words_over_a_wizard_are_cut_out_or_on_a_sheet()
    {
        try
        {
            (ArcanaDuel.Art.NewLook.On, ArcanaDuel.Art.NewLook.Wait) = (true, true);
            var s = new Scene(1280, 720).Show(FourVFour(), 4);
            var rest = s.Draw();
            s.Circle.Float(new Seat(1, 0), "−415", "#c8452b", 34, linger: true);
            s.Circle.Float(new Seat(0, 0), "+300", "#63d94f", 34, linger: true);
            s.Circle.Float(new Seat(1, 1), "Cheat!", "#c8452b", 20, linger: true, lasts: 4000);
            s.Circle.Float(new Seat(1, 2), "You brought a sword to my tea party? How very rude of you, dear guest!", "#c8452b", 18, linger: true, lasts: 4000);
            s.Circle.Float(new Seat(0, 1), "Back to normal", Palette.Muted, 18);
            var img = s.Draw();
            Look("words", img);
            Assert.True(Orange(img) > Orange(rest) + 150);
            var boxes = s.Circle.FloatingNow.Where(f => f.Box is not null).Select(f => f.Box!.Value).ToArray();
            Assert.Equal(2, boxes.Length);
            Assert.All(boxes, b => Assert.True(b.X >= 0 && b.Y >= 0 && b.Right <= 1280 && b.Bottom <= 720, $"{b}"));
            Assert.False(Overlap(boxes[0], boxes[1]));
            s.Circle.ClearFloats();
            Assert.Equal(0, Diff(rest, s.Draw(), 1280, 720, tolerance: 6));
        }
        finally { Seen.AsStarted(); }
    }

    /// <summary>How many points have the orange in the middle of a damage number.</summary>
    private static int Orange(byte[] px)
    {
        int n = 0;
        for (int i = 0; i < px.Length; i += 4) if (px[i] > 235 && px[i + 1] is > 110 and < 160 && px[i + 2] is > 25 and < 60) n++;
        return n;
    }

    /// <summary>Saves a picture into the folder WIZARDSDUEL_LOOK names, to look at.</summary>
    private static void Look(string name, byte[] rgba)
    {
        if (Environment.GetEnvironmentVariable("WIZARDSDUEL_LOOK") is { Length: > 0 } folder) ArcanaDuel.Render.Png.PngWriter.WriteFile(Path.Combine(folder, name + ".png"), rgba, 1280, 720);
    }

    [Fact]
    public void Every_shape_draws_something_and_each_looks_different()
    {
        var pictures = new Dictionary<string, byte[]>();
        foreach (var (name, spell, hits, outcome, healing) in EveryKind())
        {
            var (s, step) = Casting(spell, hits, outcome, healing);
            var rest = s.Draw();
            s.Circle.BeginCast(step);
            s.Circle.SetCastProgress(0.55);
            var img = s.Draw();
            int n = Diff(rest, img, 1280, 720, Abs(s.Circle, s.Circle.RingBox).Inflate(40));
            output.WriteLine($"{name,-10} {s.Circle.CastShapeNow,-9} {n,6} pixels over the ring at 0.55");
            Assert.True(n > 400, $"{name} draws something at 0.55");
            pictures[name] = img;
        }
        // Different shapes are different pictures (the same view, the same moment).
        var names = pictures.Keys.ToArray();
        for (int i = 0; i < names.Length; i++)
            for (int j = i + 1; j < names.Length; j++)
            {
                if (names[i] == "bolt" && names[j] == "drain") continue;   // the drain is a bolt with a return arc that only starts at 0.64
                Assert.True(Diff(pictures[names[i]], pictures[names[j]], 1280, 720) > 150, $"{names[i]} and {names[j]} are not the same picture");
            }
    }

    [Fact]
    public void A_fizzle_says_so_and_nobody_recoils_while_stun_block_and_healing_show_in_words()
    {
        var rival = new Seat(1, 0);
        var (s, step) = Casting(Damaging, Array.Empty<CastHit>(), CastOutcome.Fizzled);
        var rest = s.Draw();
        s.Circle.BeginCast(step);
        s.Circle.SetCastProgress(0.9);
        Assert.Equal(Pose.Cast, s.Circle.FigureOf(new Seat(0, 0)).Pose);
        var img = s.Draw();
        var caster = s.Circle.CastPointOf(new Seat(0, 0));
        var words = Abs(s.Circle, new Rect(caster.X - 130, caster.Y - 150, 260, 150));
        Assert.True(Diff(rest, img, 1280, 720, words) > 800, "the word Fizzle rises over the caster");
        foreach (var w in FourVFour().Wizards) if (w.Seat != new Seat(0, 0)) Assert.Equal(Pose.Stand, s.Circle.FigureOf(w.Seat).Pose);

        // A blocked hit says Blocked in the paper colour; a stunning spell says Stunned!; a draining spell shows the healing over the caster.
        var stun = Spells.FirstOrDefault(sp => sp.IsDamaging && sp.Effects.Any(e => e is StunEffect));
        var (b, bs) = Casting(stun ?? Damaging, new[] { Hit(rival, 150, blocked: true) });
        var brest = b.Draw();
        b.Circle.BeginCast(bs);
        b.Circle.SetCastProgress(0.7);
        var tp = b.Circle.CastPointOf(rival);
        var at = Abs(b.Circle, b.Circle.RingBox);       // the chip is kept inside the ring, so it may be pushed down from the head of a far wizard
        Assert.True(Diff(brest, b.Draw(), 1280, 720, at) > 6000, "a blocked hit has its number and its word");
        Assert.True(tp.Y > 0);

        var (d, ds) = Casting(Damaging, new[] { Hit(rival, 300) }, healing: 120);
        var drest = d.Draw();
        d.Circle.BeginCast(ds);
        d.Circle.SetCastProgress(0.7);
        var cp = d.Circle.CastPointOf(new Seat(0, 0));
        Assert.True(Diff(drest, d.Draw(), 1280, 720, Abs(d.Circle, new Rect(cp.X - 100, cp.Y - 70, 200, 70))) > 1500, "+120 over the caster");
    }

    [Fact]
    public void Several_targets_each_get_their_number_and_a_second_cast_replaces_the_first()
    {
        var all = Spells.First(sp => sp.IsDamaging && sp.Mode == TargetMode.AllEnemies);
        var hits = new[] { Hit(new Seat(1, 0), 200), Hit(new Seat(1, 1), 210), Hit(new Seat(1, 2), 220, defeated: false), Hit(new Seat(1, 3), 230) };
        var (s, step) = Casting(all, hits);
        s.Circle.BeginCast(step);
        s.Circle.SetCastProgress(0.7);
        foreach (var h in hits) Assert.Equal(Pose.Hit, s.Circle.FigureOf(h.Target).Pose);
        var withNumbers = s.Draw();

        // A second cast clears the poses of the first.
        var step2 = CastOf(Damaging, FourVFour(), new Seat(0, 1), new[] { Hit(new Seat(1, 0), 99) });
        s.Circle.BeginCast(step2);
        Assert.Equal(Pose.Stand, s.Circle.FigureOf(new Seat(1, 1)).Pose);
        Assert.Equal(Pose.Stand, s.Circle.FigureOf(new Seat(0, 0)).Pose);
        Assert.Equal(Pose.Cast, s.Circle.FigureOf(new Seat(0, 1)).Pose);
        Assert.Equal(CastShape.Bolt, s.Circle.CastShapeNow);

        // A defeated target does not recoil (it is down already).
        var down = FourVFour();
        down = down with { Wizards = down.Wizards.Select(w => w.Seat == new Seat(1, 1) ? w with { Health = 0, IsDefeated = true } : w).ToArray() };
        s.Circle.Show(down, 4, Array.Empty<Seat>(), null);
        s.Circle.BeginCast(CastOf(all, down, new Seat(0, 0), hits));
        s.Circle.SetCastProgress(0.7);
        Assert.Equal(Pose.Down, s.Circle.FigureOf(new Seat(1, 1)).Pose);
        Assert.Equal(Pose.Hit, s.Circle.FigureOf(new Seat(1, 0)).Pose);
        s.Circle.ClearCast();
        Assert.Equal(Pose.Down, s.Circle.FigureOf(new Seat(1, 1)).Pose);
        Assert.Equal(Pose.Stand, s.Circle.FigureOf(new Seat(1, 0)).Pose);
        Assert.NotNull(withNumbers);
    }

    [Fact]
    public void A_cast_follows_the_ring_when_the_window_is_resized()
    {
        var (s, step) = Casting(Damaging, new[] { Hit(new Seat(1, 0), 418) });
        s.Circle.BeginCast(step);
        s.Circle.SetCastProgress(0.68);
        var before = s.Circle.CastPointOf(new Seat(1, 0));
        s.W = 1600; s.H = 900;
        var img = s.Draw();
        var after = s.Circle.CastPointOf(new Seat(1, 0));
        Assert.NotEqual(before, after);
        // The chip is kept inside the ring box: where the number stands is the target's point, a little up, then clamped (as in WPF).
        double vs = Math.Max(0.6, 900 / 720.0);
        var ring = s.Circle.RingBox;
        double cx = Math.Clamp(after.X, ring.Left + 90 * vs, ring.Right - 90 * vs), cy = Math.Clamp(after.Y - 16 * vs, ring.Top + 40 * vs, ring.Bottom - 40 * vs);
        var chip = new Rect(cx - 70, cy - 30, 140, 60);
        if (Seen.New)          // big letters in the air there, and no chip: what goes when the cast is over
        {
            s.Circle.ClearCast();
            Assert.True(Diff(img, s.Draw(), 1600, 900, chip) > 1500, "the number is over the target's new place");
            return;
        }
        Assert.True(Near(img, 1600, 900, Palette.Paper, chip, 6) > 2000, "the number chip is over the target's new place");
        double oldCx = Math.Clamp(before.X, ring.Left + 90 * vs, ring.Right - 90 * vs), oldCy = Math.Clamp(before.Y - 16 * vs, ring.Top + 40 * vs, ring.Bottom - 40 * vs);
        if (Math.Abs(oldCx - cx) > 150 || Math.Abs(oldCy - cy) > 80)
            Assert.True(Near(img, 1600, 900, Palette.Paper, new Rect(oldCx - 70, oldCy - 30, 140, 60), 6) < 400, "and not where it was");
    }

    [Fact]
    public void The_signs_of_a_wizard_move_on_a_tick_and_come_at_once_when_asked()
    {
        var view = FourVFour();
        var s = new Scene(1280, 720).Show(view, 4);
        var a = s.Draw();
        s.Circle.Tick(700);
        var b = s.Draw();
        var seat = new Seat(0, 0);
        Assert.True(Diff(a, b, 1280, 720, Abs(s.Circle, s.Circle.FigureRect(seat))) > 100, "the signs round Aric have gone round");

        // A new sign on Aric: it pops in on the next show, unless the circle was told to bring them at once.
        var more = view with { Wizards = view.Wizards.Select(w => w.Seat == seat ? w with { Effects = w.Effects.Append(Fx(CombatantEffectKind.Trap, 0.4, schools: "fire")).ToArray() } : w).ToArray() };
        bool Busy(CircleView c) => c.SignsOf(seat).Rings.Any(r => r.Orbit.IsBusy);
        var fresh = new CircleView { AtOnce = true };
        fresh.Show(view, 4, Array.Empty<Seat>(), null);
        fresh.Show(more, 4, Array.Empty<Seat>(), null);
        Assert.False(Busy(fresh), "at once: no sign is arriving");
        var slow = new CircleView();
        slow.Show(view, 4, Array.Empty<Seat>(), null);
        Assert.False(Busy(slow), "(what was there at the start is just there)");
        slow.Show(more, 4, Array.Empty<Seat>(), null);
        Assert.True(Busy(slow), "otherwise a new one comes in");
        Assert.Equal(slow.SignsOf(seat).Look.Signs.Count, fresh.SignsOf(seat).Look.Signs.Count);
    }

    [Fact]
    public void Show_again_keeps_the_wizards_and_drops_the_ones_that_left()
    {
        var s = new Scene(1280, 720).Show(FourVFour(), 4);
        var fig = s.Circle.FigureOf(new Seat(1, 3));
        var fewer = OneVOne();
        s.Circle.Show(fewer, 1, Array.Empty<Seat>(), new Seat(0, 0));
        s.Host.Layout(1280, 720);
        Assert.Throws<KeyNotFoundException>(() => s.Circle.FigureOf(new Seat(1, 3)));
        Assert.Null(s.Circle.PlateOf(new Seat(1, 3)));
        var again = s.Circle.FigureOf(new Seat(1, 0));
        s.Circle.Show(fewer, 1, Array.Empty<Seat>(), new Seat(1, 0));
        Assert.Same(again, s.Circle.FigureOf(new Seat(1, 0)));       // the same figure is kept
        Assert.NotNull(fig);
        // SetPose changes the figure at once and null goes back.
        s.Circle.SetPose(new Seat(1, 0), Pose.Hit);
        Assert.Equal(Pose.Hit, s.Circle.FigureOf(new Seat(1, 0)).Pose);
        s.Circle.SetPose(new Seat(1, 0), null);
        Assert.Equal(Pose.Stand, s.Circle.FigureOf(new Seat(1, 0)).Pose);
    }

    // ================================================================ proof pictures

    [Fact]
    public void Proof_pictures()
    {
        string? path = Environment.GetEnvironmentVariable("WD_LANED1A_PNG");
        // The mid-duel ring: four a side with many effects, Aric's turn, the enemy places that can be picked, one picked, a teammate's chosen spell, a preview,
        // a cast on its way (a bolt at contact), and floating numbers.
        var view = FourVFour() with { Plans = new[] { new PlanView(new Seat(0, 1), Damaging, new[] { new Seat(1, 0) }) } };
        var s = new Scene(1600, 900).Show(view, 4, new[] { new Seat(1, 0), new Seat(1, 1), new Seat(1, 2), new Seat(1, 3) }, new Seat(0, 0), new[] { new Seat(1, 1) });
        s.Circle.SetPreview("Cinder Strike", new[] { "Hits Fenn for about 410 Fire.", "His Death weakness adds 25%." });
        s.Circle.Float(new Seat(1, 3), "−250", "#c8452b", 34, linger: true);
        s.Circle.Float(new Seat(0, 3), "+120", "#63d94f", 34, linger: true);
        s.Circle.Tick(500);
        var spell = Damaging;
        var step = CastOf(spell, view, new Seat(0, 0), new[] { Hit(new Seat(1, 0), 418, crit: true), Hit(new Seat(1, 1), 418) });
        s.Circle.ClearPreview();
        s.Circle.BeginCast(step);
        s.Circle.SetCastProgress(0.66);
        var img = s.Draw();
        Assert.NotNull(img);
        if (string.IsNullOrEmpty(path)) return;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        Draw2DSurface.RenderPng(path, 1600, 900, c => { c.Clear(Color.Parse(Felt).ToColorF()); s.Host.Render(c); });
        output.WriteLine("wrote " + path);

        // The same cast at several moments, and the wide circle, beside it.
        string dir = Path.GetDirectoryName(path)!;
        var strip = new Scene(800, 450).Show(FourVFour(), 4, acting: new Seat(0, 0));
        strip.Circle.BeginCast(CastOf(Damaging, FourVFour(), new Seat(0, 0), new[] { Hit(new Seat(1, 0), 418, crit: true) }));
        var frames = new List<byte[]>();
        foreach (double t in new[] { 0.12, 0.25, 0.45, 0.58, 0.68, 0.9 })
        {
            strip.Circle.SetCastProgress(t);
            frames.Add(strip.Draw());
        }
        WriteSheet(Path.Combine(dir, "laneD1a-cast-strip.png"), frames, 800, 450, 3);
        var wide = new Scene(1600, 900).Show(EightVEight(), 8, acting: new Seat(0, 2));
        Draw2DSurface.RenderPng(Path.Combine(dir, "laneD1a-wide.png"), 1600, 900, c => { c.Clear(Color.Parse(Felt).ToColorF()); wide.Host.Render(c); });
    }

    private static void WriteSheet(string file, List<byte[]> frames, int w, int h, int columns)
    {
        int rows = (frames.Count + columns - 1) / columns, sw = w * columns, sh = h * rows;
        var sheet = new byte[sw * sh * 4];
        for (int i = 0; i < frames.Count; i++)
            for (int y = 0; y < h; y++)
                Buffer.BlockCopy(frames[i], y * w * 4, sheet, ((i / columns * h + y) * sw + i % columns * w) * 4, w * 4);
        Draw2DSurface.RenderPng(file, sw, sh, c =>
        {
            int tex = c.CreateTexture(sheet, sw, sh, alphaOnly: false);
            c.DrawTexturedQuad(new RectF(0, 0, sw, sh), new RectF(0, 0, 1, 1), tex, ColorF.White);
        });
    }
}

internal static class CircleViewTestRects
{
    public static Rect Inflate(this Rect r, double by) => r.Inflate(by, by);
    public static Rect Inflate(this Rect r, double dx, double dy) => new(r.X - dx, r.Y - dy, r.Width + 2 * dx, r.Height + 2 * dy);
}
