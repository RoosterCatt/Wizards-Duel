using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using ArcanaDuel.Content;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Tests;

/// <summary>Nothing in the game is without a drawing of the new look, and the look can not reach a duel.</summary>
public class NewLookDrawnTests
{
    private static bool Wild(string name) => ArtBook.Game.Pick(name) is { Style: not ArtStyle.Middle };

    [Fact]
    public void Every_enemy_boss_minion_and_shape_is_drawn_anew()
    {
        var pack = SampleContent.StarterPack;
        var names = pack.Characters.Where(c => c.Roguelike is not null).Select(c => RunFoes.DrawingOf(c.Id, c.Roguelike!.Looks))
            .Concat(pack.Characters.Where(c => c.Id.StartsWith("boss.", StringComparison.Ordinal)).Select(c => string.Join('.', c.Id.Split('.').Take(2))))
            .Concat(pack.Minions.Select(m => m.Id.StartsWith("minion.", StringComparison.Ordinal) ? m.Id : "minion." + m.Id))
            .Concat(pack.Shapes.Select(s => s.Id.StartsWith("shape.", StringComparison.Ordinal) ? s.Id : "shape." + s.Id))
            .Concat(from s in Palette.SchoolOrder from p in new[] { "stand", "cast", "hit", "down" } select $"wizard.{s}.{p}")
            .Distinct().ToArray();
        Assert.True(names.Length > 100);
        Assert.Equal([], names.Where(n => !Wild(n)).ToArray());
    }

    [Fact]
    public void Every_part_of_a_gear_picture_is_drawn_anew_and_every_card_has_a_picture()
    {
        Assert.Equal([], ArtBook.Game.OldNames.Where(n => n.StartsWith("gearpart.", StringComparison.Ordinal) && !Wild(n)).ToArray());
        Assert.Equal([], SampleContent.StarterPack.Spells.Where(s => !Doodles.Has(s.PictureKey)).Select(s => s.Id).ToArray());
    }

    [Fact]
    public void What_decides_a_duel_knows_nothing_of_pictures()
    {
        foreach (var part in new[] { typeof(Core.DuelEngine), typeof(ContentPack), typeof(DuelSession) })
            Assert.DoesNotContain(part.Assembly.GetReferencedAssemblies(), a => a.Name is "ArcanaDuel.Art" or "ArcanaDuel.Render");
    }
}
