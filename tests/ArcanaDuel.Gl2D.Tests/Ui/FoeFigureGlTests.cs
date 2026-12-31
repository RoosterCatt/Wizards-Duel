using System.Security.Cryptography;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>Task 5.2 (0.8.4.4), the Gl2D twin of the App's <c>FoeFigureTests</c>: every enemy of a run stands in the fight as its own drawing <c>foe.&lt;slug&gt;</c>, a variant in its own
/// school's colours, a person's wizard and the plain computer wizards as before, a foe without a drawing as a plain wizard.</summary>
public class FoeFigureGlTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    /// <summary>The arcs whose enemies are drawn (the App's <c>FoeFigureTests.DrawnArcs</c>): all five, so every roguelike character must have one.</summary>
    private static readonly int[] DrawnArcs = { 1, 2, 3, 4, 5 };

    private static readonly string[] Extra = { "foe.queen-spindle-silk-ice", "foe.queen-spindle-silk-storm", "foe.queen-spindle-silk-balance" };

    [Fact]
    public void Every_roguelike_character_of_the_drawn_arcs_has_a_foe_drawing_that_paints()
    {
        var foes = Pack.Characters.Where(c => c.Roguelike is { } r && DrawnArcs.Contains(r.Arc)).ToArray();
        Assert.Equal(101, foes.Length);     // the Gorgon Hairdresser + 17 + 23 (the queen's three forms in arc 2) + 20 + 20 + 20
        Assert.Equal(Pack.Characters.Count(c => c.Roguelike is not null), foes.Length);     // every roguelike character of the card file
        foreach (string name in foes.Select(c => RunFoes.DrawingOf(c.Id, c.Roguelike!.Looks)).Concat(Extra))
        {
            Assert.True(DoodleRender.Has(name), $"{name} has no drawing");
            Assert.NotEqual(Hash(Figure("fire", name)), Hash(Figure("fire", null)));      // it is drawn, not the wizard
        }
        Assert.False(DoodleRender.Has("foe.nobody-at-all"));                               // CONTROL
    }

    [Fact]
    public void A_run_fight_draws_each_enemy_as_its_own_figure_and_a_variant_in_its_own_colours()
    {
        var plan = new DuelPlan(DuelFormat.PvE, 4, new[] { new SeatPlan("fire", "You") { Level = 60 } },
            new[] { new SeatPlan("ice") { Character = "rogue.icicle-bugle" }, new SeatPlan("fire") { Character = "rogue.nutcracker-crab" }, new SeatPlan("ice") });
        using var session = DuelSession.Start(Pack, new RunDuelPlan(plan, new[] { false, false, false }));
        var circle = new CircleView();
        var host = new UiHost { Root = circle };
        circle.Show(session.View, 4, Array.Empty<Seat>(), null);
        host.Layout(1600, 900);
        var figures = All<WizardFigure>(circle);
        Assert.Equal(new[] { "foe.honking-bugle", "foe.nutcracker-crab" }, figures.Select(f => f.Minion).OfType<string>().Order());
        Assert.Equal(2, figures.Count(f => f.Minion is null));
        var bugle = figures.Single(f => f.Minion == "foe.honking-bugle");
        Assert.Equal((Palette.SchoolColour("ice"), true), (bugle.ColourHex, bugle.IsShape));
        Assert.NotEqual(Hash(Figure("ice", "foe.honking-bugle")), Hash(Figure("myth", "foe.honking-bugle")));    // its own school's colours

        var tile = RunParts.FoeTile(RunFoes.Foes(new RunDuelPlan(plan, new[] { false, false, false }), Pack)[0], 214, "Regular");
        var picture = Assert.Single(All<CardPicture>(tile));
        if (ArcanaDuel.Art.NewLook.On)          // painted anew each time: the pictures are the same, not the drawing
        {
            Assert.Equal(Painted(CardArt.For("foe.honking-bugle", Palette.SchoolColour("ice"))), Painted(picture.Doodle!));
            Assert.NotEqual(Painted(CardArt.For("foe.honking-bugle", Palette.SchoolColour("myth"))), Painted(picture.Doodle!));       // CONTROL
        }
        else Assert.Same(CardArt.For("foe.honking-bugle", Palette.SchoolColour("ice")), picture.Doodle);
    }

    [Fact]
    public void A_foe_without_a_drawing_stands_as_a_plain_wizard()
    {
        Assert.Equal(Hash(Figure("storm", "foe.nobody-at-all")), Hash(Figure("storm", null)));
        Assert.NotEqual(Hash(Figure("storm", "foe.nutcracker-crab")), Hash(Figure("storm", null)));     // CONTROL
        var tile = RunParts.FoeTile(new FightSeatInfo("storm", 120, "Somebody", "rogue.nobody-at-all", RoguelikeKind.Regular, false), 214, "Regular");
        if (!Seen.New) Assert.Empty(All<CardPicture>(tile));          // the new look paints the plain wizard of its school there
    }

    /// <summary>Every school in both facings and the four poses, pinned before task 5.2.</summary>
    [Fact]
    public void A_wizard_looks_exactly_as_before()
    {
        using var look = Seen.OldLook();          // the old drawings, pinned to the pixel
        var sb = new System.Text.StringBuilder();
        foreach (string school in Palette.SchoolOrder)
            foreach (var facing in new[] { Facing.Toward, Facing.Away })
                foreach (var pose in new[] { Pose.Stand, Pose.Cast, Pose.Hit, Pose.Down })
                    sb.Append(Hash(Figure(school, null, facing, pose)));
        Assert.Equal("6009E225A34C5228", Convert.ToHexString(SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(sb.ToString())))[..16]);
    }

    private static byte[] Figure(string school, string? picture, Facing facing = Facing.Toward, Pose pose = Pose.Stand)
    {
        var fig = new WizardFigure { Width = 100, Height = 160 };
        fig.Set(school, Palette.SchoolColour(school), facing, pose, picture, picture is not null);
        var root = new Canvas { Width = 100, Height = 160 };
        root.Children.Add(fig);
        return FigureSheet.Render(root, 100, 160);
    }

    private static string Painted(CardDrawing drawing)
    {
        var picture = new CardPicture { Width = 120, Height = 90 };
        picture.Set(drawing);
        var root = new Canvas { Width = 120, Height = 90 };
        root.Children.Add(picture);
        return Hash(FigureSheet.Render(root, 120, 90));
    }

    private static string Hash(byte[] px) => Convert.ToHexString(SHA256.HashData(px));

    private static List<T> All<T>(Element e) where T : Element
    {
        var found = new List<T>();
        void Walk(Element x)
        {
            if (x is T t) found.Add(t);
            foreach (var c in x.VisualChildren) Walk(c);
        }
        Walk(e);
        return found;
    }
}
