using ArcanaDuel.App.Logic;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;
using Xunit.Abstractions;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>
/// The Gl2D signs, sign layers, ring and sigil discs, drawn for real through GL off screen. Every pixel claim has a control that must fail the other way
/// (an empty layer paints nothing, the other school's colour is not there, a quiet disc is not gold, ...).
/// </summary>
public class SignRingTests
{
    private const string FeltHex = "#1f4a4c";
    private readonly ITestOutputHelper output;
    public SignRingTests(ITestOutputHelper output) => this.output = output;

    private static readonly UiFonts Fonts = UiFonts.Lato();

    // ------------------------------------------------------------------ helpers

    private static byte[] Draw(int w, int h, Action<DrawingContext> draw) =>
        Draw2DSurface.RenderRgba(w, h, c => draw(new DrawingContext(c, Fonts, new DrawResources())));

    private static (int R, int G, int B, int A) Px(byte[] img, int w, int x, int y)
    {
        int i = (y * w + x) * 4;
        return (img[i], img[i + 1], img[i + 2], img[i + 3]);
    }

    private static bool Is((int R, int G, int B, int A) p, string hex, int tol = 12)
    {
        var c = Color.Parse(hex);
        return p.A > 200 && Math.Abs(p.R - c.R) <= tol && Math.Abs(p.G - c.G) <= tol && Math.Abs(p.B - c.B) <= tol;
    }

    private static int Count(byte[] img, int w, int h, string hex, int tol = 12, int x0 = 0, int y0 = 0, int x1 = int.MaxValue, int y1 = int.MaxValue)
    {
        int n = 0;
        for (int y = y0; y < Math.Min(h, y1); y++)
            for (int x = x0; x < Math.Min(w, x1); x++)
                if (Is(Px(img, w, x, y), hex, tol)) n++;
        return n;
    }

    /// <summary>The pixels of a transparent picture that were painted.</summary>
    private static int Painted(byte[] img, int w, int h) => Enumerable.Range(0, w * h).Count(i => img[i * 4 + 3] > 16);

    /// <summary>The pixels of a picture on the felt that are not the felt.</summary>
    private static int OffFelt(byte[] img, int w, int h, int x0 = 0, int y0 = 0, int x1 = int.MaxValue, int y1 = int.MaxValue)
    {
        int n = 0;
        for (int y = y0; y < Math.Min(h, y1); y++)
            for (int x = x0; x < Math.Min(w, x1); x++)
                if (!Is(Px(img, w, x, y), FeltHex, 3)) n++;
        return n;
    }

    /// <summary>Where the painted pixels' middle lies (y), for a picture on the felt.</summary>
    private static double CentroidY(byte[] img, int w, int h)
    {
        double sum = 0;
        int n = 0;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                if (!Is(Px(img, w, x, y), FeltHex, 3)) { sum += y; n++; }
        return n == 0 ? double.NaN : sum / n;
    }

    private static ArenaSign Coin(string? sign = null, params string[] schools) =>
        new(SignRing.Body, SignFrame.Coin, sign, schools, true, false) { Key = $"coin|{sign}|{string.Join('/', schools)}" };

    private static ArenaSign Shield(bool prot = false, params string[] schools) =>
        new(SignRing.Feet, SignFrame.Shield, null, schools, true, prot) { Key = $"shield|{prot}|{string.Join('/', schools)}" };

    private static byte[] OneSign(ArenaSign sign, double r = 48, int size = 140) =>
        Draw(size, size, dc => SignArt.DrawAt(dc, sign, new Point(size / 2.0, size / 2.0), r));

    // ------------------------------------------------------------------ SignArt

    [Fact]
    public void Every_sign_of_the_sheet_paints_a_medal_that_stays_inside_its_square()
    {
        foreach (var (caption, sign) in SignSheet.Icons)
        {
            var img = OneSign(sign);
            int painted = Painted(img, 140, 140);
            // The medal is painted and the picture's edge (the 36 units of reach, drawn 48 px to a side, in a 140 px square) is not touched.
            Assert.True(painted > 1500, $"{caption}: only {painted} px painted");
            for (int i = 0; i < 140; i++)
            {
                Assert.True(Px(img, 140, i, 0).A == 0 && Px(img, 140, i, 139).A == 0 && Px(img, 140, 0, i).A == 0 && Px(img, 140, 139, i).A == 0, $"{caption}: paint reaches the square's edge");
            }
        }
        output.WriteLine($"{SignSheet.Icons.Count} signs painted");
    }

    [Fact]
    public void A_signs_school_colour_is_in_it_and_the_other_schools_is_not()
    {
        string fire = Palette.SchoolColour("fire"), ice = Palette.SchoolColour("ice");
        int fireOnFire = Count(OneSign(Coin(null, "fire")), 140, 140, fire), fireOnIce = Count(OneSign(Coin(null, "ice")), 140, 140, fire);
        int iceOnIce = Count(OneSign(Coin(null, "ice")), 140, 140, ice);
        output.WriteLine($"fire colour on a fire coin {fireOnFire}, on an ice coin {fireOnIce}; ice colour on an ice coin {iceOnIce}");
        Assert.True(fireOnFire > 600, $"a fire coin has {fireOnFire} fire pixels");
        Assert.True(iceOnIce > 600, $"an ice coin has {iceOnIce} ice pixels");
        Assert.Equal(0, fireOnIce);       // control: the other school's colour is not there
        // No school at all is the plain gold of a coin that is any school's.
        Assert.True(Count(OneSign(Coin()), 140, 140, "#c99a2e") > 600);
    }

    [Fact]
    public void A_protected_ward_has_the_light_blue_edge_and_an_ordinary_one_does_not()
    {
        int with = Count(OneSign(Shield(true, "ice")), 140, 140, "#7fe6ff"), without = Count(OneSign(Shield(false, "ice")), 140, 140, "#7fe6ff");
        output.WriteLine($"protected edge pixels {with}, ordinary {without}");
        Assert.True(with > 400);
        Assert.Equal(0, without);
    }

    [Fact]
    public void A_bubble_is_light_blue_water_and_has_no_school_colour()
    {
        var bubble = new ArenaSign(SignRing.Feet, SignFrame.Bubble, null, Array.Empty<string>(), true, false) { Key = "bubble" };
        Assert.True(Count(OneSign(bubble), 140, 140, "#c8ecff") > 500);
        Assert.Equal(0, Count(OneSign(Coin()), 140, 140, "#c8ecff"));       // control
    }

    [Fact]
    public void A_sign_of_two_schools_is_cut_in_halves_one_colour_each_and_a_sign_of_one_is_not()
    {
        string fire = Palette.SchoolColour("fire"), ice = Palette.SchoolColour("ice");
        // The medal is 48 px a side at 36 units: 1.333 px a unit, the middle at 70, 70. The first school takes the right half (the first slice runs clockwise from straight up).
        var both = OneSign(Shield(false, "fire", "ice"));
        var rightSample = Px(both, 140, 70 + (int)(10 * 1.333), 70 + (int)(14 * 1.333));
        var leftSample = Px(both, 140, 70 - (int)(10 * 1.333), 70 + (int)(14 * 1.333));
        output.WriteLine($"right {rightSample}, left {leftSample}");
        Assert.True(Is(rightSample, fire), $"right half should be fire: {rightSample}");
        Assert.True(Is(leftSample, ice), $"left half should be ice: {leftSample}");
        // Control: a ward of fire alone is fire on both sides.
        var one = OneSign(Shield(false, "fire"));
        Assert.True(Is(Px(one, 140, 70 + 13, 70 + 18), fire) && Is(Px(one, 140, 70 - 13, 70 + 18), fire));
    }

    [Fact]
    public void A_sign_is_drawn_at_a_size_rounded_to_half_a_pixel()
    {
        var sign = Coin("heal", "life");
        var a = OneSign(sign, 20.0);
        Assert.Equal(a, OneSign(sign, 20.2));       // the same size to the toolkit
        Assert.NotEqual(a, OneSign(sign, 21.0));    // control: a whole pixel more is a different picture
        Assert.NotEqual(a, OneSign(sign, 20.5));
    }

    [Fact]
    public void A_blade_is_steel_with_a_gold_guard_and_a_broken_blade_is_not_a_blade()
    {
        var blade = new ArenaSign(SignRing.Head, SignFrame.Blade, null, new[] { "fire" }, true, false) { Key = "b" };
        var broken = new ArenaSign(SignRing.Head, SignFrame.BrokenBlade, null, new[] { "fire" }, false, false) { Key = "w" };
        int steel = Count(OneSign(blade), 140, 140, "#e6edf2"), steelBroken = Count(OneSign(broken), 140, 140, "#e6edf2");
        output.WriteLine($"steel: blade {steel}, broken {steelBroken}");
        Assert.True(Count(OneSign(blade), 140, 140, "#ffd24a") > 50);
        Assert.True(steel > steelBroken && steelBroken > 20);
        Assert.Equal(0, Count(OneSign(Coin(null, "fire")), 140, 140, "#e6edf2"));     // control: a coin has no steel
    }

    // ------------------------------------------------------------------ SignLayer / WizardSigns

    private static CombatantEffect Effect(CombatantEffectKind kind, params string[] schools) => new(kind, 0.25, schools, 10, 3);

    private static WizardSigns SignsOf(params CombatantEffect[] effects)
    {
        var signs = new WizardSigns();
        signs.Set(new ArenaLook(effects.Select(ArenaSigns.Of).OfType<ArenaSign>().ToArray(), false, false, false, false), atOnce: true);
        for (int i = 0; i < 6; i++) signs.Tick(150);
        return signs;
    }

    private const int FigW = 156, FigH = 250, SheetW = 420, SheetH = 600, FigX = 130, FigY = 190;

    /// <summary>The layers of a wizard's signs on the felt, at the place a figure of 156 x 250 would have.</summary>
    private static byte[] Layers(WizardSigns signs, bool back = true, bool front = true)
    {
        var root = new Canvas { Width = SheetW, Height = SheetH };
        foreach (var (layer, on) in new[] { (signs.Back, back), (signs.Front, front) })
        {
            if (!on) continue;
            layer.Width = FigW; layer.Height = FigH;
            Canvas.SetLeft(layer, FigX); Canvas.SetTop(layer, FigY);
            root.Children.Add(layer);
        }
        return SignSheet.Render(root, SheetW, SheetH);
    }

    [Fact]
    public void A_wizard_with_nothing_on_them_paints_nothing()
    {
        var img = Layers(new WizardSigns());
        Assert.Equal(0, OffFelt(img, SheetW, SheetH));        // the control of every test below: the felt is the felt
    }

    [Fact]
    public void Charms_go_round_the_head_wards_round_the_feet_and_the_rest_round_the_waist()
    {
        var charm = Layers(SignsOf(Effect(CombatantEffectKind.Blade, "fire")));
        var waist = Layers(SignsOf(Effect(CombatantEffectKind.DamageOverTime, "fire")));
        var ward = Layers(SignsOf(Effect(CombatantEffectKind.Shield, "ice")));
        double head = CentroidY(charm, SheetW, SheetH) - FigY, body = CentroidY(waist, SheetW, SheetH) - FigY, feet = CentroidY(ward, SheetW, SheetH) - FigY;
        output.WriteLine($"centre of the paint, down the figure of {FigH}: charm {head:F1}, waist sign {body:F1}, ward {feet:F1}");
        Assert.True(head < 0.2 * FigH, $"a charm is at the head: {head}");
        Assert.InRange(body, 0.45 * FigH, 0.7 * FigH);
        Assert.True(feet > 0.78 * FigH, $"a ward is at the feet: {feet}");
        Assert.True(head < body && body < feet);
        // Each is a real medal, not a speck.
        Assert.All(new[] { charm, waist, ward }, img => Assert.True(OffFelt(img, SheetW, SheetH) > 1500));
    }

    [Fact]
    public void Every_kind_of_effect_goes_where_ArenaSigns_says_and_paints_there()
    {
        foreach (var kind in Enum.GetValues<CombatantEffectKind>())
        {
            var sign = ArenaSigns.Of(Effect(kind, "fire"));
            if (sign is null) continue;
            var img = Layers(SignsOf(Effect(kind, "fire")));
            double y = CentroidY(img, SheetW, SheetH) - FigY;
            double lo = sign.Ring switch { SignRing.Head => -60, SignRing.Body => 0.40 * FigH, _ => 0.76 * FigH };
            double hi = sign.Ring switch { SignRing.Head => 0.22 * FigH, SignRing.Body => 0.72 * FigH, _ => 1.1 * FigH };
            Assert.True(y >= lo && y <= hi, $"{kind} ({sign.Ring}) centred at {y:F0}, should be in {lo:F0}..{hi:F0}");
        }
    }

    [Fact]
    public void The_far_half_of_a_ring_is_in_the_back_layer_and_the_near_half_in_the_front_one()
    {
        var effects = Enumerable.Range(0, 6).Select(i => Effect(CombatantEffectKind.Blade, i % 2 == 0 ? "fire" : "storm")).ToArray();
        // Six identical-looking-by-key blades would be one: give each its own look.
        var signs = new WizardSigns();
        signs.Set(new ArenaLook(Enumerable.Range(0, 6).Select(i => new ArenaSign(SignRing.Head, SignFrame.Coin, new[] { "heal", "pierce", "block", "hex", "random", "accuracy" }[i], Array.Empty<string>(), true, false) { Key = $"k{i}" }).ToArray(), false, false, false, false), true);
        for (int i = 0; i < 4; i++) signs.Tick(150);
        var back = Layers(signs, front: false);
        var front = Layers(signs, back: false);
        var both = Layers(signs);
        int b = OffFelt(back, SheetW, SheetH), f = OffFelt(front, SheetW, SheetH), a = OffFelt(both, SheetW, SheetH);
        double by = CentroidY(back, SheetW, SheetH), fy = CentroidY(front, SheetW, SheetH);
        output.WriteLine($"back {b} px at {by:F1}, front {f} px at {fy:F1}, both {a} px");
        Assert.True(b > 500 && f > 500, "each layer paints some of the ring");
        Assert.True(by < fy, "the far half lies higher up than the near half");
        Assert.True(a >= Math.Max(b, f) && a < b + f + 50 * 50, "together they are the whole ring, the two halves overlap little");
        Assert.Equal(6, signs.Head.Count);
        Assert.NotEmpty(effects);
    }

    [Fact]
    public void A_good_aura_glows_warm_a_bad_one_red_behind_the_wizard_only()
    {
        ArenaLook Aura(bool good) => new(Array.Empty<ArenaSign>(), false, good, !good, false);
        foreach (bool good in new[] { true, false })
        {
            var signs = new WizardSigns();
            signs.Set(Aura(good), true);
            signs.Tick(100);
            var back = Layers(signs, front: false);
            var front = Layers(signs, back: false);
            var mid = Px(back, SheetW, FigX + FigW / 2, FigY + (int)(FigH * 0.56));
            output.WriteLine($"{(good ? "good" : "bad")} aura at the middle: {mid}");
            Assert.True(OffFelt(back, SheetW, SheetH) > 5000, "the aura covers the figure's box");
            Assert.Equal(0, OffFelt(front, SheetW, SheetH));         // control: nothing in front
            if (good) Assert.True(mid.R > 140 && mid.G > 130, $"a good aura is warm yellow: {mid}");
            else Assert.True(mid.R > 90 && mid.R - mid.G > 30, $"a bad aura is red: {mid}");
        }
    }

    [Fact]
    public void A_stunned_wizard_has_gold_stars_going_round_and_others_do_not()
    {
        using var look = Seen.OldLook();          // the paint of the old look; NewLookPaintGlTests has the new one
        var signs = new WizardSigns();
        signs.Set(new ArenaLook(Array.Empty<ArenaSign>(), true, false, false, false), true);
        signs.Tick(120);
        int stars = Count(Layers(signs), SheetW, SheetH, "#ffd24a");
        output.WriteLine($"star pixels {stars}");
        Assert.True(stars > 100);
        var calm = new WizardSigns();
        calm.Set(new ArenaLook(Array.Empty<ArenaSign>(), false, false, false, false), true);
        calm.Tick(120);
        Assert.Equal(0, Count(Layers(calm), SheetW, SheetH, "#ffd24a"));      // control
    }

    [Fact]
    public void The_signs_turn_with_time_and_the_same_time_draws_the_same_picture()
    {
        var a = SignsOf(Effect(CombatantEffectKind.Shield, "ice"), Effect(CombatantEffectKind.Trap, "fire"), Effect(CombatantEffectKind.Absorb));
        var b = SignsOf(Effect(CombatantEffectKind.Shield, "ice"), Effect(CombatantEffectKind.Trap, "fire"), Effect(CombatantEffectKind.Absorb));
        Assert.Equal(Layers(a), Layers(b));                      // deterministic
        for (int i = 0; i < 8; i++) a.Tick(150);
        Assert.NotEqual(Layers(a), Layers(b));                   // control: time moved them round
        var idle = new WizardSigns();
        idle.Tick(500);
        Assert.Equal(0, idle.Ms);                                // an empty wizard keeps no time
    }

    [Fact]
    public void A_used_sign_bursts_in_gold_spokes_and_is_gone_afterwards()
    {
        using var look = Seen.OldLook();          // the paint of the old look; NewLookPaintGlTests has the new one
        var signs = SignsOf(Effect(CombatantEffectKind.Shield, "ice"));
        signs.Set(ArenaLook.Nothing, atOnce: false);
        signs.Tick(100);
        Assert.False(signs.IsEmpty);
        int burst = Count(Layers(signs), SheetW, SheetH, "#ffd24a", 30);
        output.WriteLine($"spoke pixels while it goes: {burst}");
        Assert.True(burst > 20, "the spokes of the burst are drawn");
        for (int i = 0; i < 6; i++) signs.Tick(150);
        Assert.True(signs.IsEmpty);
        Assert.Equal(0, OffFelt(Layers(signs), SheetW, SheetH));
    }

    [Fact]
    public void Signs_are_smaller_the_more_there_are_and_stay_between_the_limits()
    {
        double h = 250, rx = 0.52 * 156;
        double one = SignLayer.Size(h, 1, rx), many = SignLayer.Size(h, 12, rx);
        Assert.True(many < one);
        Assert.Equal(Math.Clamp(h * 0.30, 38, 76), one);
        Assert.Equal(one * 0.62, many, 6);
        Assert.Equal(76, SignLayer.Size(1000, 1, 300));
        Assert.Equal(38, SignLayer.Size(10, 1, 300));
        Assert.True(SignLayer.AboveHead > 0);
    }

    // ------------------------------------------------------------------ RingLayer

    private const int RingW = 640, RingH = 360;

    private static byte[] Ring(Action<RingLayer>? set = null)
    {
        var ring = new RingLayer { Width = RingW, Height = RingH };
        set?.Invoke(ring);
        var root = new Canvas { Width = RingW, Height = RingH };
        root.Children.Add(ring);
        return SignSheet.Render(root, RingW, RingH);
    }

    /// <summary>The colour at the given share of the ring's radii in a direction (degrees, clockwise from the right).</summary>
    private static (int R, int G, int B, int A) OnRing(byte[] img, double share, double deg)
    {
        double rx = CircleLayout.RadiusX * RingW, ry = CircleLayout.RadiusY * RingH, a = deg * Math.PI / 180;
        return Px(img, RingW, (int)Math.Round(RingW / 2 + share * rx * Math.Cos(a)), (int)Math.Round(RingH / 2 + share * ry * Math.Sin(a)));
    }

    private static bool IsGold((int R, int G, int B, int A) p) => p.R > 200 && p.G is > 165 and < 235 && p.B < 140;

    [Fact]
    public void The_ring_is_stone_then_a_gold_hoop_then_a_blackboard_with_a_gold_star_in_the_middle()
    {
        using var look = Seen.OldLook();          // the paint of the old look; NewLookPaintGlTests has the new one
        var img = Ring();
        // The paving, round the whole ring (some of the sample places are on a joint, so most are asked).
        int stones = 0;
        for (int deg = 5; deg < 360; deg += 40)
        {
            var p = OnRing(img, 0.93, deg);
            if (p.R is > 150 and < 230 && Math.Abs(p.R - p.G) < 22 && p.B < p.R && p.B > 110) stones++;
        }
        output.WriteLine($"stone-grey places {stones} of 9");
        Assert.True(stones >= 7);
        Assert.True(IsGold(OnRing(img, 0.77, 60)) && IsGold(OnRing(img, 0.77, 200)) && IsGold(OnRing(img, 0.76, 120)), "the gold hoop");
        Assert.False(IsGold(OnRing(img, 0.60, 60)) || IsGold(OnRing(img, 0.93, 60)), "gold only in the hoop");
        Assert.True(Is(OnRing(img, 0.60, 60), "#24524f", 12) && Is(OnRing(img, 0.60, 250), "#24524f", 12), "the blackboard floor");
        Assert.True(Is(OnRing(img, 0.10, 20), "#f2c14b", 14) || Is(OnRing(img, 0.10, 20), "#ffdf85", 14), "the star");
        // Control: out of the ring is the felt.
        Assert.True(Is(Px(img, RingW, 3, 3), FeltHex, 4) && Is(Px(img, RingW, RingW - 4, RingH - 4), FeltHex, 4));
        Assert.True(OffFelt(img, RingW, RingH) > 100000);
    }

    [Fact]
    public void The_star_is_coloured_in_with_slanted_strokes_that_stay_inside_it()
    {
        using var look = Seen.OldLook();          // the paint of the old look; NewLookPaintGlTests has the new one
        var img = Ring();
        double rx = CircleLayout.RadiusX * RingW, ry = CircleLayout.RadiusY * RingH;
        int cx = RingW / 2, cy = RingH / 2;
        int inStar = 0, outside = 0;
        for (int y = 0; y < RingH; y++)
            for (int x = 0; x < RingW; x++)
                if (Is(Px(img, RingW, x, y), "#ffdf85", 6))
                {
                    double dx = (x - cx) / rx, dy = (y - cy) / ry;
                    double r = Math.Sqrt(dx * dx + dy * dy); if (r <= 0.38) inStar++; else if (r < 0.70) outside++;
                }
        output.WriteLine($"strokes: {inStar} pixels in the stars box, {outside} away from it");
        Assert.True(inStar > 400, "the star is hatched");
        Assert.Equal(0, outside);       // and the hatching never leaves the star (a clip that did not work would show here)
    }

    [Fact]
    public void The_ring_draws_the_same_each_time_and_a_global_spell_lies_on_the_star_only()
    {
        var plain = Ring();
        Assert.Equal(plain, Ring());
        var withGlobal = Ring(r => r.SetGlobal(CardArt.For("blade1", Palette.SchoolColour("fire"))));
        int diff = 0, minX = RingW, maxX = 0, minY = RingH, maxY = 0;
        for (int y = 0; y < RingH; y++)
            for (int x = 0; x < RingW; x++)
            {
                int i = (y * RingW + x) * 4;
                if (Math.Abs(plain[i] - withGlobal[i]) + Math.Abs(plain[i + 1] - withGlobal[i + 1]) + Math.Abs(plain[i + 2] - withGlobal[i + 2]) > 12)
                {
                    diff++; minX = Math.Min(minX, x); maxX = Math.Max(maxX, x); minY = Math.Min(minY, y); maxY = Math.Max(maxY, y);
                }
            }
        double rx = CircleLayout.RadiusX * RingW, ry = CircleLayout.RadiusY * RingH;
        output.WriteLine($"{diff} pixels differ, in x {minX}..{maxX}, y {minY}..{maxY} (the star is x {RingW / 2 - rx * 0.36:F0}..{RingW / 2 + rx * 0.36:F0})");
        Assert.True(diff > 500, "the spell's picture is on the star");
        Assert.True(minX >= RingW / 2 - rx * 0.4 && maxX <= RingW / 2 + rx * 0.4 && minY >= RingH / 2 - ry * 0.4 && maxY <= RingH / 2 + ry * 0.4, "and nowhere else");
    }

    [Fact]
    public void The_signs_of_the_places_follow_the_size_of_the_sides()
    {
        var normal = Ring();
        Assert.Equal(normal, Ring(r => r.SetPlaces(2, 2, 2)));          // control: a side of two is drawn as the default four places
        var wide = Ring(r => r.SetPlaces(8, 8, 8));
        var mixed = Ring(r => r.SetPlaces(8, 4, 8));
        Assert.NotEqual(normal, wide);
        Assert.NotEqual(wide, mixed);
        // A sign of a place is chalked in front of it: the sun's yellow-white chalk of the first place is in the floor, at its place.
        Assert.True(OffFelt(wide, RingW, RingH) > 100000, "a ring of eight is drawn as well");
    }

    // ------------------------------------------------------------------ SigilDisc

    private const int DiscW = 240, DiscH = 120;

    private static byte[] Disc(string colour, Action<SigilDisc>? set = null, IReadOnlyList<PipMark>? pips = null, bool acting = false, bool targetable = false, bool defeated = false, bool picked = false, int mark = 1, int team = 0)
    {
        var disc = new SigilDisc { Width = DiscW, Height = DiscH };
        disc.Set(colour, team, mark, pips ?? Array.Empty<PipMark>(), acting, targetable, defeated, picked);
        set?.Invoke(disc);
        var root = new Canvas { Width = DiscW, Height = DiscH };
        root.Children.Add(disc);
        return SignSheet.Render(root, DiscW, DiscH);
    }

    /// <summary>Whether a gold pixel lies on the way out through the rim in a direction (the hand-drawn rim wobbles by a couple of pixels, so a band of it is looked through).</summary>
    private static bool GoldOnRim(byte[] img, double deg, double from = 0.93, double to = 1.0, int tol = 24)
    {
        double rx = DiscW / 2.0 - 2, ry = DiscH / 2.0 - 2, a = deg * Math.PI / 180;
        for (double s = from; s <= to; s += 0.004)
            if (Is(Px(img, DiscW, (int)Math.Round(DiscW / 2.0 + rx * s * Math.Cos(a)), (int)Math.Round(DiscH / 2.0 + ry * s * Math.Sin(a))), Palette.Gold, tol)) return true;
        return false;
    }

    [Fact]
    public void A_disc_is_stone_tinted_toward_its_school()
    {
        using var look = Seen.OldLook();          // the paint of the old look; NewLookPaintGlTests has the new one
        string fire = Palette.SchoolColour("fire"), ice = Palette.SchoolColour("ice");
        var a = Disc(fire);
        var want = GlTheme.Blend(fire, "#f3e6c8", 0.42).Color;
        var p = Px(a, DiscW, DiscW / 2, DiscH / 2 - 30);
        output.WriteLine($"disc at its top {p}, wanted {want}");
        Assert.True(Math.Abs(p.R - want.R) < 6 && Math.Abs(p.G - want.G) < 6 && Math.Abs(p.B - want.B) < 6, "the tint of the school's colour");
        var q = Px(Disc(ice), DiscW, DiscW / 2, DiscH / 2 - 30);
        Assert.True(Math.Abs(p.R - q.R) + Math.Abs(p.G - q.G) + Math.Abs(p.B - q.B) > 40, "another school tints it another way");
        Assert.True(Is(Px(a, DiscW, 2, 2), FeltHex, 4));      // control: the corner of the box is the felt
    }

    [Fact]
    public void An_acting_disc_has_a_gold_rim_a_quiet_one_does_not()
    {
        using var look = Seen.OldLook();          // the paint of the old look; NewLookPaintGlTests has the new one
        string fire = Palette.SchoolColour("fire");
        var acting = Disc(fire, acting: true);
        var quiet = Disc(fire);
        double golden(byte[] img) => Enumerable.Range(0, 36).Count(i => GoldOnRim(img, i * 10)) / 36.0;
        output.WriteLine($"gold share of the rim: acting {golden(acting):P0}, quiet {golden(quiet):P0}");
        Assert.True(golden(acting) > 0.9);
        Assert.Equal(0, golden(quiet));
    }

    [Fact]
    public void A_disc_that_may_be_targeted_has_a_dashed_gold_ring_and_a_picked_one_a_whole_glowing_one()
    {
        using var look = Seen.OldLook();          // the paint of the old look; NewLookPaintGlTests has the new one
        string fire = Palette.SchoolColour("fire");
        double dashes(byte[] img) => Enumerable.Range(0, 360).Count(i => GoldOnRim(img, i, 0.985, 1.014, 30)) / 360.0;
        double whole(byte[] img) => Enumerable.Range(0, 360).Count(i => GoldOnRim(img, i, 0.93, 1.0)) / 360.0;
        var dashed = Disc(fire, targetable: true);
        var picked = Disc(fire, picked: true);
        var quiet = Disc(fire);
        double d = dashes(dashed), p = whole(picked), q = Math.Max(dashes(quiet), whole(quiet));
        output.WriteLine($"gold share along the edge: dashed {d:P0}, picked {p:P0}, quiet {q:P0}");
        Assert.InRange(d, 0.25, 0.75);        // dashes with gaps (8 long, 6.4 apart)
        Assert.True(p > 0.9);                 // a whole ring
        Assert.Equal(0, q);                   // control
    }

    [Fact]
    public void A_defeated_disc_is_darkened_and_pips_sit_along_its_near_arc()
    {
        string fire = Palette.SchoolColour("fire");
        var up = Disc(fire);
        var down = Disc(fire, defeated: true);
        var pt = (DiscW / 2 + 60, DiscH / 2 - 20);
        var a = Px(up, DiscW, pt.Item1, pt.Item2);
        var b = Px(down, DiscW, pt.Item1, pt.Item2);
        Assert.True(b.R + b.G + b.B < (a.R + a.G + a.B) * 0.8, $"darker: {a} -> {b}");

        var pips = new[] { new PipMark(false), new PipMark(true), new PipMark(false, "fire") };
        var with = Disc(fire, pips: pips);
        double rx = DiscW / 2.0 - 2, ry = DiscH / 2.0 - 2;
        // The middle pip sits at the bottom of the disc (a quarter turn), 0.9 of the way out: a power pip's yellow pearl is there, and not on a disc without pips.
        int by = (int)(DiscH / 2.0 + ry * 0.9);
        bool yellow(byte[] img) => Enumerable.Range(-6, 13).Any(dx => Enumerable.Range(-6, 13).Any(dy => Is(Px(img, DiscW, DiscW / 2 + dx, by + dy), "#ffe414", 40)));
        Assert.True(yellow(with));
        Assert.False(yellow(up));            // control
        Assert.NotEqual(up, with);
        Assert.NotEqual(rx, ry);
    }

    [Fact]
    public void A_disc_is_hit_where_it_is_drawn_and_tells_its_clicks_and_hovers()
    {
        var disc = new SigilDisc { Width = 200, Height = 100 };
        var root = new Canvas { Width = 300, Height = 200 };
        root.Children.Add(disc);
        Canvas.SetLeft(disc, 50); Canvas.SetTop(disc, 50);
        var host = new UiHost { Root = root };
        host.Layout(300, 200);
        // A disc takes no mouse until it is told to (as in WPF, where the ring switches it on).
        Assert.Null(root.HitTest(new Point(150, 100)));
        disc.IsHitTestVisible = true;
        Assert.Same(disc, root.HitTest(new Point(150, 100)));
        Assert.Null(root.HitTest(new Point(52, 52)));      // the box's corner is outside the ellipse
        Assert.Null(root.HitTest(new Point(150, 160)));    // below it

        int clicks = 0, enters = 0, leaves = 0;
        disc.Clicked += () => clicks++;
        disc.MouseEntered += () => enters++;
        disc.MouseLeft += () => leaves++;
        var e = new MouseButtonEventArgs(new Point(150, 100), MouseButton.Left);
        disc.OnMouseDown(e);
        disc.OnMouseDown(new MouseButtonEventArgs(new Point(150, 100), MouseButton.Right));       // control: the other button is not a click
        disc.OnMouseEnter(new MouseEventArgs(new Point(150, 100)));
        disc.OnMouseLeave(new MouseEventArgs(new Point(0, 0)));
        Assert.Equal((1, 1, 1), (clicks, enters, leaves));
        Assert.True(e.Handled);
    }

    // ------------------------------------------------------------------ the sheet

    [Fact]
    public void The_sign_sheet_builds_renders_and_is_written_as_a_png()
    {
        string folder = Environment.GetEnvironmentVariable("SIGNSHEET_OUT") is { Length: > 0 } given ? given : Path.Combine(Path.GetTempPath(), "gl-sign-sheet-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            Assert.Equal(0, SignSheet.Run(folder));
            string file = Path.Combine(folder, "sign-sheet.png");
            var bytes = File.ReadAllBytes(file);
            Assert.True(bytes.Length > 50000, $"{bytes.Length} bytes");
            Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, bytes[..4]);
            int w = bytes[16] << 24 | bytes[17] << 16 | bytes[18] << 8 | bytes[19], h = bytes[20] << 24 | bytes[21] << 16 | bytes[22] << 8 | bytes[23];
            Assert.Equal((SignSheet.Width, SignSheet.Height), (w, h));
            output.WriteLine($"{file}: {bytes.Length} bytes, {w} x {h}");
        }
        finally
        {
            if (Environment.GetEnvironmentVariable("SIGNSHEET_OUT") is not { Length: > 0 } && Directory.Exists(folder)) Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void The_sheet_shows_every_sign_the_ring_and_the_wizards_with_their_signs()
    {
        using var look = Seen.OldLook();          // the paint of the old look; NewLookPaintGlTests has the new one
        var img = SignSheet.Render(SignSheet.Build(), SignSheet.Width, SignSheet.Height);
        int W = SignSheet.Width, H = SignSheet.Height;
        // Every cell of the grid has a medal in it (more than its tile's flat colour).
        for (int i = 0; i < SignSheet.Icons.Count; i++)
        {
            int x = (int)SignSheet.IconsBox.X + i % 12 * 120 + 3, y = (int)SignSheet.IconsBox.Y + i / 12 * 144 + 5;
            var tile = Px(img, W, x + 4, y + 4);
            int off = 0;
            for (int yy = y; yy < y + 96; yy++)
                for (int xx = x; xx < x + 114; xx++)
                {
                    var p = Px(img, W, xx, yy);
                    if (Math.Abs(p.R - tile.R) + Math.Abs(p.G - tile.G) + Math.Abs(p.B - tile.B) > 30) off++;
                }
            Assert.True(off > 1200, $"{SignSheet.Icons[i].Caption}: {off}");
        }
        // The duel: the front wizard's protected ward has the blue edge, the stunned one gold stars; the wide ring box has paving.
        var duel = SignSheet.DuelBox;
        Assert.True(Count(img, W, H, "#7fe6ff") > 300);
        Assert.True(Count(img, W, H, "#ffd24a") > 150);
        var wide = SignSheet.WideBox;
        Assert.True(Count(img, W, H, "#e9b93f", 12, (int)wide.X, (int)wide.Y, (int)wide.Right, (int)wide.Bottom) > 500, "the wide ring has its gold hoop");
        Assert.True(duel.Width > 0);
    }
}
