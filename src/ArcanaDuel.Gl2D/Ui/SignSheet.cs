using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Play;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Png;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// <c>sign-sheet.png</c>: the signs, the ring and the sigil discs of Gl2D drawn off screen on the felt of the screens, so they can be looked at away from a duel:
/// a grid of every kind of sign (charms, wards, the rest; one school, many schools, protected, good and bad), a ring with eight wizards, three of them with
/// full rings of signs, auras and stars, and the eight sigil discs in each of their states, and a wide (8 against 8) ring with a global spell on its star.
/// Drawn through <see cref="Draw2DSurface"/> (its own hidden GL context: do not call while a window's context is current).
/// </summary>
public static class SignSheet
{
    public const int Width = 1480, Height = 1120;
    private const string LabelColour = "#cfe6da";

    /// <summary>Where the pieces of the sheet lie (pixels of the sheet), for looking at them again: tests measure inside these boxes.</summary>
    public static readonly Rect IconsBox = new(20, 44, 1440, 432);
    public static readonly Rect DuelBox = new(20, 500, 1000, 600);
    public static readonly Rect WideBox = new(1040, 500, 420, 240);

    /// <summary>Every sign of the grid, in order, with its caption.</summary>
    public static IReadOnlyList<(string Caption, ArenaSign Sign)> Icons { get; } = BuildIcons();

    /// <summary>The seat of the wizard with the full rings of signs (team 0, place 1: the front one), and the two next to it.</summary>
    private static readonly string MinionId = ArcanaDuel.Content.SampleContent.StarterPack.Minions[0].Id;

    public static readonly Seat FullSeat = new(0, 0), StunnedSeat = new(1, 1), MinionSeat = new(0, 2);

    private static ArenaSign Sign(SignRing ring, SignFrame frame, string? sign = null, bool good = true, bool prot = false, params string[] schools) =>
        new(ring, frame, sign, schools, good, prot) { Key = $"{ring}|{frame}|{sign}|{string.Join('/', schools)}|{good}|{prot}" };

    private static IReadOnlyList<(string, ArenaSign)> BuildIcons()
    {
        const SignRing H = SignRing.Head, F = SignRing.Feet, B = SignRing.Body;
        return new (string, ArenaSign)[]
        {
            ("blade (any)", Sign(H, SignFrame.Blade)),
            ("blade (fire)", Sign(H, SignFrame.Blade, null, true, false, "fire")),
            ("blade (storm)", Sign(H, SignFrame.Blade, null, true, false, "storm")),
            ("weakness", Sign(H, SignFrame.BrokenBlade, null, false, false, "ice")),
            ("charm: heal", Sign(H, SignFrame.Coin, "heal")),
            ("charm: accuracy", Sign(H, SignFrame.Coin, "accuracy")),
            ("charm: pierce", Sign(H, SignFrame.Coin, "pierce")),
            ("block", Sign(H, SignFrame.Coin, "block")),
            ("beguiled", Sign(H, SignFrame.Coin, "hex", false)),
            ("confused", Sign(H, SignFrame.Coin, "random", false)),
            ("prism charm", Sign(H, SignFrame.Prism, null, true, false, "fire", "ice")),
            ("prism, 3 schools", Sign(H, SignFrame.Prism, null, true, false, "fire", "ice", "storm")),

            ("shield (any)", Sign(F, SignFrame.Shield)),
            ("shield (ice)", Sign(F, SignFrame.Shield, null, true, false, "ice")),
            ("shield, protected", Sign(F, SignFrame.Shield, null, true, true, "ice")),
            ("shield, 2 schools", Sign(F, SignFrame.Shield, null, true, false, "fire", "ice")),
            ("shield, 3 schools", Sign(F, SignFrame.Shield, null, true, false, "fire", "storm", "myth")),
            ("trap (fire)", Sign(F, SignFrame.Spikes, null, false, false, "fire")),
            ("trap over time", Sign(F, SignFrame.Spikes, "dot", false, false, "death")),
            ("spike: pierce", Sign(F, SignFrame.Spikes, "pierce", false)),
            ("spikes, 4 schools", Sign(F, SignFrame.Spikes, null, false, false, "fire", "ice", "storm", "myth")),
            ("absorb", Sign(F, SignFrame.Bubble)),
            ("absorb, protected", Sign(F, SignFrame.Bubble, null, true, true)),
            ("stun block", Sign(F, SignFrame.Shield, "stunblock")),
            ("ward: heal", Sign(F, SignFrame.Shield, "heal", true, false, "life")),
            ("ward: cover", Sign(F, SignFrame.Shield, "block")),
            ("guardian", Sign(F, SignFrame.Shield, "ally")),
            ("prism ward", Sign(F, SignFrame.Prism, null, true, false, "life", "death")),

            ("damage over time", Sign(B, SignFrame.Flame, null, false, false, "fire")),
            ("bomb", Sign(B, SignFrame.Flame, "bomb", false, false, "storm")),
            ("heal over time", Sign(B, SignFrame.Coin, "hot", true, false, "life")),
            ("taunt", Sign(B, SignFrame.Coin, "enemy")),
            ("pacified", Sign(B, SignFrame.Coin, "smiley")),
            ("pact", Sign(B, SignFrame.Coin, "pact", true, false, "shadow")),
            ("hidden", Sign(B, SignFrame.Coin, "ghost", true, false, "shadow")),
            ("coin (balance)", Sign(B, SignFrame.Coin, null, true, false, "balance")),
        };
    }

    /// <summary>The look of the wizard with the full rings: charms over the head, wards round the feet, the rest round the waist, a good glow behind.</summary>
    public static ArenaLook FullLook() => new(new[]
    {
        Sign(SignRing.Head, SignFrame.Blade, null, true, false, "fire"),
        Sign(SignRing.Head, SignFrame.Coin, "heal", true, false, "life"),
        Sign(SignRing.Head, SignFrame.Prism, null, true, false, "fire", "ice"),
        Sign(SignRing.Head, SignFrame.Coin, "accuracy"),
        Sign(SignRing.Feet, SignFrame.Shield, null, true, true, "ice"),
        Sign(SignRing.Feet, SignFrame.Spikes, null, false, false, "death"),
        Sign(SignRing.Feet, SignFrame.Bubble),
        Sign(SignRing.Feet, SignFrame.Shield, "heal", true, false, "life"),
        Sign(SignRing.Feet, SignFrame.Prism, null, true, false, "storm", "myth"),
        Sign(SignRing.Body, SignFrame.Flame, null, false, false, "fire"),
        Sign(SignRing.Body, SignFrame.Coin, "hot", true, false, "life"),
        Sign(SignRing.Body, SignFrame.Coin, "enemy"),
    }, IsStunned: false, HasGoodAura: true, HasBadAura: false, HasForm: false);

    public static ArenaLook StunnedLook() => new(new[]
    {
        Sign(SignRing.Head, SignFrame.BrokenBlade, null, false, false, "ice"),
        Sign(SignRing.Head, SignFrame.Coin, "hex", false),
        Sign(SignRing.Feet, SignFrame.Spikes, "pierce", false),
        Sign(SignRing.Feet, SignFrame.Shield, null, true, false, "fire", "ice"),
    }, IsStunned: true, HasGoodAura: false, HasBadAura: true, HasForm: false);

    public static ArenaLook MinionLook() => new(new[]
    {
        Sign(SignRing.Head, SignFrame.Coin, "pierce"),
        Sign(SignRing.Feet, SignFrame.Shield, null, true, false, "balance"),
        Sign(SignRing.Body, SignFrame.Coin, "ghost", true, false, "shadow"),
    }, IsStunned: false, HasGoodAura: false, HasBadAura: false, HasForm: true);

    /// <summary>The whole sheet's tree, <see cref="Width"/> x <see cref="Height"/>.</summary>
    public static Element Build()
    {
        var root = new Canvas { Width = Width, Height = Height, Background = GlTheme.Felt };
        Put(root, new Caption("ArcanaDuel (GL) - signs, ring and sigil discs", 20, "#f3e6c8", left: true) { Width = 900, Height = 26 }, 20, 10);

        // ---- the grid of signs, 12 to a row
        const double cell = 120, rowH = 144;
        for (int i = 0; i < Icons.Count; i++)
        {
            double x = IconsBox.X + i % 12 * cell, y = IconsBox.Y + i / 12 * rowH;
            Put(root, new Border { Width = cell - 6, Height = rowH - 6, Background = GlTheme.Brush(i / 12 % 2 == 0 ? "#2a5a5c" : "#27565a"), CornerRadius = new CornerRadius(8) }, x + 3, y + 3);
            Put(root, new SignIcon(Icons[i].Sign, 40) { Width = cell - 6, Height = 96 }, x + 3, y + 5);
            Put(root, new Caption(Icons[i].Caption, 12, LabelColour) { Width = cell - 6, Height = 18 }, x + 3, y + 108);
        }

        // ---- the ring with eight wizards
        var duel = new Border { Width = DuelBox.Width, Height = DuelBox.Height, Background = GlTheme.Brush("#1b4244"), CornerRadius = new CornerRadius(10) };
        Put(root, duel, DuelBox.X, DuelBox.Y);
        var (ring, parts) = DuelScene();
        Put(root, ring, DuelBox.X, DuelBox.Y);
        foreach (var e in parts) root.Children.Add(e);

        // ---- the wide ring with a global spell
        Put(root, new Border { Width = WideBox.Width, Height = WideBox.Height, Background = GlTheme.Brush("#1b4244"), CornerRadius = new CornerRadius(10) }, WideBox.X, WideBox.Y);
        var wide = new RingLayer { Width = WideBox.Width, Height = WideBox.Height };
        wide.SetPlaces(8, 8, 8);
        wide.SetGlobal(CardArt.For("blade1", Palette.SchoolColour("fire")));
        Put(root, wide, WideBox.X, WideBox.Y);
        Put(root, new Caption("wide ring (8 against 8), a spell on the star", 12, LabelColour) { Width = WideBox.Width, Height = 18 }, WideBox.X, WideBox.Y + WideBox.Height + 4);

        // ---- the sigil discs in their states
        string[] names = { "quiet", "acting", "targetable", "picked", "defeated", "pips" };
        for (int i = 0; i < names.Length; i++)
        {
            double x = WideBox.X + i % 3 * 140, y = 790 + i / 3 * 150;
            var disc = new SigilDisc { Width = 130, Height = 65 };
            disc.Set(Palette.SchoolColour(new[] { "fire", "ice", "storm", "myth", "death", "life" }[i]), i % 2, 1 + i % 4,
                i == 5 ? new[] { new PipMark(false), new PipMark(true), new PipMark(false, "fire"), new PipMark(false, "shadow"), new PipMark(false) } : new[] { new PipMark(false), new PipMark(true) },
                acting: i == 1, targetable: i == 2, defeated: i == 4, picked: i == 3);
            Put(root, disc, x, y);
            Put(root, new Caption(names[i], 12, LabelColour) { Width = 130, Height = 18 }, x, y + 76);
        }
        return root;
    }

    /// <summary>The ring box with every wizard of a 4 against 4 duel on it: discs first, then each wizard's back signs, figure and front signs, far ones first.</summary>
    private static (RingLayer Ring, List<Element> Parts) DuelScene()
    {
        const double ringW = 960, ringH = ringW * 0.56, discFrac = 0.122, figFrac = 0.40;
        double left = DuelBox.X + 20, top = DuelBox.Y + (DuelBox.Height - ringH) / 2 + 40;
        var ring = new RingLayer { Width = ringW, Height = ringH };
        Canvas.SetLeft(ring, left);
        Canvas.SetTop(ring, top);
        ring.SetPlaces(4, 4, 4);

        var seats = CircleLayout.All(4, 4, 4);
        string[] schools0 = { "fire", "ice", "storm", "myth" }, schools1 = { "life", "death", "balance", "fire" };
        var discs = new List<Element>();
        var figs = new List<Element>();
        foreach (var (seat, spot) in seats.OrderBy(s => s.Spot.Depth))
        {
            string school = (seat.Team == 0 ? schools0 : schools1)[seat.Position];
            string colour = Palette.SchoolColour(school);
            double scale = CircleLayout.Scale(spot.Depth);
            double cx = left + spot.X * ringW, cy = top + spot.Y * ringH;
            double discW = ringW * discFrac * scale, discH = discW * 0.5;

            var disc = new SigilDisc { Width = discW, Height = discH };
            int state = seat.Team * 4 + seat.Position;
            disc.Set(colour, seat.Team, spot.Mark, Pips(state), acting: seat == FullSeat, targetable: state == 5, defeated: state == 7, picked: state == 6);
            Canvas.SetLeft(disc, cx - discW / 2);
            Canvas.SetTop(disc, cy - discH / 2);
            discs.Add(disc);

            double figH = Math.Clamp(ringH * figFrac * scale, 96, 340), figW = figH * 0.625;
            var fig = new WizardFigure { Width = figW, Height = figH };
            bool minion = seat == MinionSeat;
            fig.Set(school, colour, seat.Team == 0 ? Facing.Away : Facing.Toward, state == 7 ? Pose.Down : seat == StunnedSeat ? Pose.Hit : Pose.Stand, minion ? MinionId : null);
            var signs = new WizardSigns();
            signs.Set(seat == FullSeat ? FullLook() : seat == StunnedSeat ? StunnedLook() : minion ? MinionLook() : ArenaLook.Nothing, atOnce: true, small: minion);
            for (int t = 0; t < 8; t++) signs.Tick(150);
            foreach (var e in new Element[] { signs.Back, fig, signs.Front })
            {
                e.Width = figW; e.Height = figH;
                Canvas.SetLeft(e, cx - figW / 2);
                Canvas.SetTop(e, cy + discH * 0.16 - figH);
                figs.Add(e);
            }
        }
        var parts = new List<Element>();
        parts.AddRange(discs);
        parts.AddRange(figs);
        return (ring, parts);
    }

    private static PipMark[] Pips(int state) => state switch
    {
        0 => new[] { new PipMark(false), new PipMark(false), new PipMark(true) },
        1 => new[] { new PipMark(false, "ice"), new PipMark(false) },
        2 => new[] { new PipMark(true), new PipMark(true), new PipMark(false), new PipMark(false) },
        _ => new[] { new PipMark(false) },
    };

    private static void Put(Canvas root, Element e, double left, double top)
    {
        Canvas.SetLeft(e, left);
        Canvas.SetTop(e, top);
        root.Children.Add(e);
    }

    /// <summary>Lay the tree out at <paramref name="width"/> x <paramref name="height"/> and draw it off screen on the felt: top-down straight-alpha RGBA.</summary>
    public static byte[] Render(Element root, int width, int height)
    {
        var host = new UiHost { Root = root };
        return Draw2DSurface.RenderRgba(width, height, canvas =>
        {
            canvas.Clear(Color.Parse(Palette.Felt).ToColorF());
            host.Layout(width, height);
            host.Render(canvas);
        });
    }

    /// <summary>Renders <c>sign-sheet.png</c> into <paramref name="folder"/> (made if it is missing). Returns 0 on success.</summary>
    public static int Run(string folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        folder = Path.GetFullPath(folder);
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, "sign-sheet.png");
        PngWriter.WriteFile(path, Render(Build(), Width, Height), Width, Height);
        Console.WriteLine($"Wrote {path}");
        return 0;
    }

    /// <summary>One sign, drawn in the middle of its box at <c>radius</c> to each side.</summary>
    private sealed class SignIcon : Element
    {
        private readonly ArenaSign sign;
        private readonly double radius;

        public SignIcon(ArenaSign sign, double radius)
        {
            (this.sign, this.radius) = (sign, radius);
            IsHitTestVisible = false;
        }

        public override void OnRender(DrawingContext dc) =>
            SignArt.DrawAt(dc, sign, new Point(RenderBounds.X + RenderBounds.Width / 2, RenderBounds.Y + RenderBounds.Height / 2), radius);
    }

    /// <summary>One line of text across the width of its box, centred (or at the left).</summary>
    private sealed class Caption : Element
    {
        private readonly string text;
        private readonly double size;
        private readonly SolidColorBrush colour;
        private readonly bool left;

        public Caption(string text, double size, string colour, bool left = false)
        {
            (this.text, this.size, this.colour, this.left) = (text, size, GlTheme.Brush(colour), left);
            IsHitTestVisible = false;
        }

        public override void OnRender(DrawingContext dc)
        {
            double w = dc.Fonts.Atlas(true, size).Measure(text, kern: true).Width;
            dc.DrawText(text, bold: true, size, colour, new Point(RenderBounds.X + (left ? 0 : (RenderBounds.Width - w) / 2), RenderBounds.Y));
        }
    }
}
