using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Tests;

/// <summary>Task 5.2 (0.8.4.4): every enemy of a run stands in the fight as its own drawing <c>foe.&lt;slug&gt;</c>; a variant wears the drawing of its <c>roguelike.looks</c>
/// in its own school's colours; a person's wizard and the plain computer wizards look as before; a foe without a drawing is a plain wizard figure.</summary>
public class FoeFigureTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    /// <summary>The arcs whose enemies are drawn: all five, so every roguelike character must have one (checked below).</summary>
    internal static readonly int[] DrawnArcs = { 1, 2, 3, 4, 5 };

    /// <summary>Drawings that are not characters: the queen's three other forms (task 5.4 seats them).</summary>
    internal static readonly string[] Extra = { "foe.queen-spindle-silk-ice", "foe.queen-spindle-silk-storm", "foe.queen-spindle-silk-balance" };

    [Fact]
    public void Every_roguelike_character_of_the_drawn_arcs_has_a_foe_drawing_that_fits_the_frame() => Sta.Run(() =>
    {
        var foes = Pack.Characters.Where(c => c.Roguelike is { } r && DrawnArcs.Contains(r.Arc)).ToArray();
        Assert.Equal(17 + 23 + 20 + 20 + 20 + 1, foes.Length);     // and the Gorgon Hairdresser; arc 2: 20 and the queen's three forms (task 5.4)
        Assert.Equal(Pack.Characters.Count(c => c.Roguelike is not null), foes.Length);     // every roguelike character of the card file
        var names = foes.Select(c => RunFoes.DrawingOf(c.Id, c.Roguelike!.Looks)).Concat(Extra).ToArray();
        foreach (string name in names)
        {
            Assert.True(Doodles.Has(name), $"{name} has no drawing in doodles.txt");
            foreach (bool dim in new[] { false, true })
            {
                Rect b = Doodles.For(name, "#c8442a", dim).Bounds;
                Assert.False(b.IsEmpty, name);
                Assert.True(b.Left >= -0.01 && b.Top >= -0.01 && b.Right <= Doodles.FrameWidth + 0.01 && b.Bottom <= Doodles.FrameHeight + 0.01, $"{name}: {b}");
            }
        }
        // A character that is not a variant has a drawing of its own (no two share one), a variant has none of its own.
        foreach (var c in foes)
            Assert.Equal(c.Roguelike!.Looks is null, Doodles.Has("foe." + c.Id["rogue.".Length..]));
        Assert.Equal(3 * 4, foes.Count(c => c.Roguelike!.Looks is not null));
        // CONTROL: a drawing that is not in the file is found missing.
        Assert.False(Doodles.Has("foe.nobody-at-all"));
    });

    [Fact]
    public void A_run_fight_draws_each_enemy_as_its_own_figure_and_a_variant_in_its_own_colours() => Sta.Run(() =>
    {
        Assert.Equal("rogue.honking-bugle", Pack.CharacterById("rogue.icicle-bugle").Roguelike!.Looks);
        var plan = new DuelPlan(DuelFormat.PvE, 4, new[] { new SeatPlan("fire", "You") { Level = 60 } },
            new[] { new SeatPlan("ice") { Character = "rogue.icicle-bugle" }, new SeatPlan("fire") { Character = "rogue.nutcracker-crab" }, new SeatPlan("ice") });
        using var session = DuelSession.Start(Pack, new RunDuelPlan(plan, new[] { false, false, false }));
        var view = session.View;
        var chromes = view.Wizards.Select(w => DisplayModels.Chrome(w, 4)).ToArray();
        WizardChrome At(int team, int pos) => chromes.Single(c => c.Seat == new Seat(team, pos));

        Assert.Equal("rogue.honking-bugle", view.Wizards.Single(w => w.Seat == new Seat(1, 0)).Looks);
        Assert.Null(view.Wizards.Single(w => w.Seat == new Seat(1, 1)).Looks);
        Assert.Equal(("foe.honking-bugle", true, "ice"), (At(1, 0).Picture, At(1, 0).IsFigure, At(1, 0).SchoolId));
        Assert.Equal(("foe.nutcracker-crab", true), (At(1, 1).Picture, At(1, 1).IsFigure));
        Assert.Equal((null, false), (At(1, 2).Picture, At(1, 2).IsFigure));     // a plain computer wizard
        Assert.Equal((null, false), (At(0, 0).Picture, At(0, 0).IsFigure));     // the person

        // The screen: the variant's figure draws the bugle in ice colours; the bugle itself (myth) is another picture.
        var screen = new DuelScreen();
        screen.ShowSnapshot(view, PlaySpeed.Normal, false, null, Array.Empty<Seat>(), "", Array.Empty<LogLine>());
        Sta.Layout(screen, 1600, 900);
        var figures = Sta.Descendants(screen).OfType<WizardFigure>().ToArray();
        Assert.Equal(new[] { "foe.honking-bugle", "foe.nutcracker-crab" }, figures.Select(f => f.Minion).OfType<string>().Order());
        Assert.Equal(2, figures.Count(f => f.Minion is null));
        string ice = Hash(Figure("ice", "foe.honking-bugle")), myth = Hash(Figure("myth", "foe.honking-bugle"));
        Assert.NotEqual(ice, myth);                                                       // the colours of its own school ...
        if (!ArcanaDuel.Art.NewLook.On) Assert.Contains(Palette.SchoolColour("ice").ToLowerInvariant(), Fills(Doodles.For("foe.honking-bugle", Palette.SchoolColour("ice"))));   // ... really in it
        Assert.DoesNotContain(Palette.SchoolColour("ice").ToLowerInvariant(), Fills(Doodles.For("foe.honking-bugle", Palette.SchoolColour("myth"))));   // CONTROL

        // The fight tile shows the same drawing.
        var tile = RunParts.FoeTile(RunFoes.Foes(new RunDuelPlan(plan, new[] { false, false, false }), Pack)[0], 214, "Regular", "Foe_0");
        Sta.Layout(tile, 214, 400);
        Assert.Single(Sta.Descendants(tile).OfType<CardPicture>());
    });

    [Fact]
    public void A_foe_without_a_drawing_stands_as_a_plain_wizard() => Sta.Run(() =>
    {
        var fig = Figure("storm", "foe.nobody-at-all");
        Assert.Equal(Hash(fig), Hash(Figure("storm", null)));                      // today's figure, no star and no crash
        Assert.NotEqual(Hash(Figure("storm", "foe.nutcracker-crab")), Hash(fig));   // CONTROL: a drawing that is there is drawn
        // And on the tile: the school's mark, as before.
        var tile = RunParts.FoeTile(new FightSeatInfo("storm", 120, "Somebody", "rogue.nobody-at-all", RoguelikeKind.Regular, false), 214, "Regular", "Foe_0");
        Sta.Layout(tile, 214, 400);
        if (!ArcanaDuel.Art.NewLook.On) Assert.Empty(Sta.Descendants(tile).OfType<CardPicture>());
    });

    /// <summary>Every school in both facings and the four poses, as the person's wizard and every plain computer wizard is drawn, pinned before task 5.2.</summary>
    [Fact]
    public void A_wizard_looks_exactly_as_before() => Sta.Run(() =>
    {
        using var _ = Sta.OldLook();                 // the old drawings, pinned to the pixel
        var sb = new System.Text.StringBuilder();
        foreach (string school in Palette.SchoolOrder)
            foreach (var facing in new[] { Facing.Toward, Facing.Away })
                foreach (var pose in new[] { Pose.Stand, Pose.Cast, Pose.Hit, Pose.Down })
                    sb.Append(Hash(Figure(school, null, facing, pose)));
        Assert.Equal("D9A2B4F4BEEA4839", Convert.ToHexString(SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(sb.ToString())))[..16]);
    });

    private static RenderTargetBitmap Figure(string school, string? picture, Facing facing = Facing.Toward, Pose pose = Pose.Stand)
    {
        var fig = new WizardFigure { Width = 100, Height = 160 };
        fig.Set(school, Palette.SchoolColour(school), facing, pose, picture, picture is not null);
        var root = new Canvas { Width = 100, Height = 160, Background = Brushes.Black, Children = { fig } };
        Sta.Layout(root, 100, 160);
        var bmp = new RenderTargetBitmap(100, 160, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(root);
        return bmp;
    }

    private static string Hash(BitmapSource bmp)
    {
        var px = new byte[bmp.PixelWidth * bmp.PixelHeight * 4];
        bmp.CopyPixels(px, bmp.PixelWidth * 4, 0);
        return Convert.ToHexString(SHA256.HashData(px));
    }

    /// <summary>Every fill colour of a drawing, as "#rrggbb".</summary>
    private static HashSet<string> Fills(Drawing d)
    {
        var set = new HashSet<string>();
        void Walk(Drawing x)
        {
            if (x is DrawingGroup g) foreach (var c in g.Children) Walk(c);
            else if (x is GeometryDrawing { Brush: SolidColorBrush b }) set.Add($"#{b.Color.R:x2}{b.Color.G:x2}{b.Color.B:x2}");
        }
        Walk(d);
        return set;
    }
}
