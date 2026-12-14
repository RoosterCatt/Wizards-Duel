using System.Text.Json.Nodes;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// [U37] <see cref="Run.NewCardIds"/>: the cards a run has gained since the deck editor was last left (they get a star in the editor). <see cref="Runs.GainCards"/> adds each won card's id, once;
/// <see cref="Runs.ClearNewCards"/> (what leaving the editor does) empties it; the list is part of the run save, an old save without it loads empty, and a new run starts empty. Each test has
/// a control that fails when the hook (add on gain, clear on leave, keep through the editor's own save) is not there.
/// </summary>
public class NewCardStarTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    private static Run Fire() => Runs.New(5, "fire", 1, Pack);

    private static Spell Card(int skip) =>
        Pack.Spells.Where(s => s.SchoolId == "fire" && s.GoesInDecks && !s.ItemOnly && s.Level is >= 1 && s.Version is null).Skip(skip).First();

    [Fact]
    public void A_fresh_run_owns_nothing_and_has_no_new_cards()
    {
        var run = Fire();
        Assert.Empty(run.NewCardIds);
        Assert.Empty(run.Collection);                       // the pin the start of a run keeps: a fresh run owns nothing
    }

    [Theory]
    [InlineData(CardDestination.Collection)]
    [InlineData(CardDestination.MainDeck)]
    [InlineData(CardDestination.Treasure)]
    public void A_gained_card_is_new_wherever_it_goes_and_only_once(CardDestination dest)
    {
        var (a, b) = (Card(0), Card(1));
        var run = Runs.GainCards(Fire(), new[] { a, b, a }, Pack, dest);
        Assert.Equal(new[] { a.Id, b.Id }, run.NewCardIds);                          // in the order gained, a twice is once
        Assert.Equal(2, run.Collection[a.Id]);                                       // CONTROL: both copies of a were gained, only the list is distinct
        var more = Runs.GainCards(run, new[] { Card(2), a }, Pack, dest);
        Assert.Equal(new[] { a.Id, b.Id, Card(2).Id }, more.NewCardIds);             // earlier ones stay, none is listed twice
    }

    [Fact]
    public void A_gained_version_is_listed_by_its_own_id()
    {
        var version = Pack.Spells.First(s => s.Version is not null && s.GoesInDecks && !s.ItemOnly);
        var run = Runs.GainCards(Fire(), new[] { version }, Pack, CardDestination.Collection);
        Assert.Equal(new[] { version.Id }, run.NewCardIds);
    }

    [Fact]
    public void Leaving_the_editor_clears_the_list_and_a_card_gained_after_that_is_the_only_new_one()
    {
        var run = Runs.GainCards(Fire(), new[] { Card(0), Card(1) }, Pack, CardDestination.Collection);
        Assert.Equal(2, run.NewCardIds.Count);
        var left = Runs.ClearNewCards(run);
        Assert.Empty(left.NewCardIds);
        Assert.Equal(run.Collection, left.Collection);                               // only the marks go, never a card
        var later = Runs.GainCards(left, new[] { Card(2) }, Pack, CardDestination.MainDeck);
        Assert.Equal(new[] { Card(2).Id }, later.NewCardIds);                        // the cards of before the close are no longer new
        Assert.Same(left, Runs.ClearNewCards(left));                                 // nothing to clear: the same run
    }

    [Fact]
    public void The_editors_own_save_keeps_the_list_until_the_editor_is_left()
    {
        var run = Runs.GainCards(Fire(), new[] { Card(0) }, Pack, CardDestination.Collection);
        var edited = Runs.WithDeck(run, DeckRules.Clear(run.Deck!));
        Assert.Equal(new[] { Card(0).Id }, edited.NewCardIds);
    }

    [Fact]
    public void The_list_is_saved_with_the_run_clearing_is_saved_and_an_old_save_loads_empty()
    {
        string dir = Path.Combine(Path.GetTempPath(), "wd-newcards-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new RunStore(dir);
            var run = Runs.GainCards(Fire(), new[] { Card(0), Card(1) }, Pack, CardDestination.Collection);
            Assert.True(store.Save("Tester", run));
            Assert.True(store.TryLoad("Tester", out var back, out string? problem), problem);
            Assert.Equal(new[] { Card(0).Id, Card(1).Id }, back!.NewCardIds);

            // Leaving the editor and saving: the next load has none.
            Assert.True(store.Save("Tester", Runs.ClearNewCards(back)));
            Assert.True(store.TryLoad("Tester", out var cleared, out problem), problem);
            Assert.Empty(cleared!.NewCardIds);

            // An old save: written before the field existed, so its file has no "newCardIds". It loads (the save version did not change) with none.
            Assert.True(store.Save("Tester", run));
            string file = Directory.GetFiles(dir, "rogue-*.json").Single();
            var json = JsonNode.Parse(File.ReadAllText(file))!.AsObject();
            Assert.True(json.Remove("newCardIds"));                                  // CONTROL: the field was in the file
            File.WriteAllText(file, json.ToJsonString());
            Assert.True(store.TryLoad("Tester", out var old, out problem), problem);
            Assert.Empty(old!.NewCardIds);
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); }
    }
}
