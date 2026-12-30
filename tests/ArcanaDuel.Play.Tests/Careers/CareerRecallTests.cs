using System.Text.Json;
using ArcanaDuel.Content;
using ArcanaDuel.Play.Careers;
using ArcanaDuel.Play.Roguelike;
using Xunit;

namespace ArcanaDuel.Play.Tests.Careers;

/// <summary>Mark and recall (user, 2026-12-27): "it uses mana, so you can teleport back to a location or teleport back to Inkwell".</summary>
public sealed class CareerRecallTests : IDisposable
{
    private static readonly ContentPack Pack = SampleContent.StarterPack;
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "wd-recall-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { try { Directory.Delete(_folder, true); } catch (IOException) { } }

    private SoloCareer Game(Func<Career, Career>? change = null)
    {
        var c = Career.New(new Guid(1, 2, 3, new byte[8]), 7, "fire", Pack);
        var (game, why) = SoloCareer.Open(new CareerStore(_folder), "Ann", 1, Pack, change?.Invoke(c) ?? c);
        Assert.Null(why);
        return game!;
    }
    private static int Mana(CareerGame g) => RunGear.ManaOf(g.Mine.Wizard, Pack);

    [Fact]
    public void A_mark_brings_the_wizard_back_to_the_spot_for_mana()
    {
        using var game = Game();
        Assert.Equal("You have not marked a place yet.", game.Recall(home: false));
        Assert.Null(game.Travel("toaster-peak"));
        game.Walker.Put(700, 1450);
        var (x, z) = (game.Walker.X, game.Walker.Z);
        int full = Mana(game), mark = CareerRecall.Cost(game.Mine, CareerRecall.MarkPercent, Pack), recall = CareerRecall.Cost(game.Mine, CareerRecall.RecallPercent, Pack);
        Assert.True(mark > 0 && recall > mark);
        Assert.Null(game.SetMark());
        Assert.Equal(full - mark, Mana(game));
        // Within the place: nobody comes back to life.
        game.Change(game.Mine.With("toaster-peak", game.Mine.StateOf("toaster-peak") with { Beaten = new[] { 0 } }));
        int visit = game.Mine.StateOf("toaster-peak").Visit;
        game.Walker.Put(1500, 1450);
        Assert.Null(game.Recall(home: false));
        Assert.Equal((Math.Round(x), Math.Round(z)), (Math.Round(game.Walker.X), Math.Round(game.Walker.Z)));
        Assert.Equal((visit, 1, full - mark - recall), (game.Mine.StateOf("toaster-peak").Visit, game.Mine.StateOf("toaster-peak").Beaten.Count, Mana(game)));
        // Home, where everybody gets well first and then pays, and back again.
        Assert.Null(game.Recall(home: true));
        Assert.Equal((CareerMap.Square, full - recall), (game.World.At, Mana(game)));
        Assert.Null(game.Recall(home: false));
        Assert.Equal(("toaster-peak", Math.Round(x), full - 2 * recall), (game.World.At, Math.Round(game.Walker.X), Mana(game)));
    }

    [Fact]
    public void Without_the_mana_nothing_happens_and_a_wizard_without_mana_pays_nothing()
    {
        using (var game = Game(c => c with { Wizard = c.Wizard with { Mana = 0 } }))
        {
            Assert.Null(game.Travel("toaster-peak"));
            Assert.Matches("^This spell costs \\d+ mana\\. You have 0\\.$", game.SetMark());
            Assert.Null(game.Mine.Mark);
            Assert.StartsWith("This spell costs", game.Recall(home: true));
            Assert.Equal("toaster-peak", game.World.At);
        }
        using var free = Game(c => c with { Id = Guid.NewGuid(), Wizard = c.Wizard with { ManaOff = true } });
        Assert.Null(free.SetMark());
        Assert.Null(free.Recall(home: false));
        Assert.Equal(0, CareerRecall.Cost(free.Mine, 10, Pack));
    }

    [Fact]
    public void The_mark_is_saved_and_an_older_save_has_none()
    {
        using (var game = Game()) Assert.Null(game.SetMark());
        var again = new CareerStore(_folder).Load("Ann", 1).Career!;
        Assert.Equal(CareerMap.Square, again.Mark!.Place);
        string file = Directory.GetFiles(_folder, "*.json", SearchOption.AllDirectories).First();
        var text = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file))!;
        void Drop(System.Text.Json.Nodes.JsonNode? n)
        {
            if (n is not System.Text.Json.Nodes.JsonObject o) return;
            foreach (string key in o.Select(p => p.Key).Where(k => k.Equals("mark", StringComparison.OrdinalIgnoreCase)).ToArray()) o.Remove(key);
            foreach (var p in o) Drop(p.Value);
        }
        Drop(text);
        File.WriteAllText(file, text.ToJsonString());
        Assert.Null(new CareerStore(_folder).Load("Ann", 1).Career!.Mark);
    }
}
