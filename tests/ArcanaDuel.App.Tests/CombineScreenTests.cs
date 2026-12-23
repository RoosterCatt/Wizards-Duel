using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;
using Xunit;

namespace ArcanaDuel.App.Tests;

/// <summary>0.8.4.3 E3, U2/GF (W5): the combine affordance on the WPF bazaar and campfire. Three copies of a card's A become one upgrade, free; the page offers one line for each
/// version the pack has (fire.spark has a B and a C in the real card file), the three-way destination, and a combine updates the run the page ends with. The removal order itself is
/// pinned in the Play tests (<c>CombineTests</c>); here the screen only listens.</summary>
public sealed class CombineScreenTests
{
    private const string A = "fire.spark", B = "fire.spark.b", C = "fire.spark.c";
    private const string ExplainLine = "3 copies of the same card (A) combine into its B or C version.", NoCopiesLine = "You have no 3 copies yet.";
    private static ContentPack Pack => SampleContent.StarterPack;

    private static void Quiet(Action body) => Sta.Run(() =>
    {
        Sketch.Answer = _ => true;
        try { body(); }
        finally { Sketch.Answer = null; }
    });

    private static MapNode At(EventKind kind) => new(40, 5, 2, kind, 12, Array.Empty<int>());

    /// <summary>A fire wizard that owns <paramref name="copies"/> of <paramref name="id"/> (and nothing else), with an empty deck of its own, 55 gold and some damage.</summary>
    private static Run Owner(string id, int copies)
    {
        var run = Runs.New(3, "fire", 1, Pack);
        return run with
        {
            Level = 12, Gold = 55, Health = WizardLevels.Exact("fire", 12).Health - 100,
            Collection = new Dictionary<string, int> { [id] = copies }, Deck = DeckRules.New("run.fire", "My deck", "fire"),
        };
    }

    private static IEnumerable<string> Ids(FrameworkElement page) =>
        Sta.Descendants(page).OfType<ButtonBase>().Select(b => AutomationProperties.GetAutomationId(b)).Where(id => id.StartsWith("Combine", StringComparison.Ordinal)).ToArray();

    private static void Press(FrameworkElement page, string id) =>
        Sta.Descendants(page).OfType<ButtonBase>().Single(b => AutomationProperties.GetAutomationId(b) == id).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    /// <summary>A bazaar with its cards on show, where the combine board is, or a campfire.</summary>
    private static RunEventPage Open(Run run, MapNode node)
    {
        var page = new RunEventPage(run, node, Pack);
        if (node.Kind == EventKind.Bazaar) page.ChooseBazaarTab("Cards");
        return page;
    }

    private static int Owned(Run r, string id) => r.Collection.GetValueOrDefault(id);

    [Fact]
    public void ThePackReallyHasABAndACForTheCardTheseTestsUse()
    {
        // The premise of every test below, measured from the real card file and not assumed.
        Assert.True(Pack.Spell(A).HasVersions);
        Assert.Null(Pack.Spell(A).VersionOf);
        Assert.Equal(A, Pack.Spell(B).VersionOf);
        Assert.Equal(A, Pack.Spell(C).VersionOf);
    }

    [Theory]
    [InlineData(EventKind.Bazaar)]
    [InlineData(EventKind.Campfire)]
    public void TheCombineLines_AreOnThePage_ForAnAWithThreeCopies_OneForEachVersionThePackHas(EventKind kind) => Quiet(() =>
    {
        var page = Open(Owner(A, 3), At(kind));
        Sta.Layout(page, 1280, 720);
        var ids = Ids(page).ToArray();
        Assert.Contains($"Combine_{B}", ids);
        Assert.Contains($"Combine_{C}", ids);                                     // the player picks ONE of the two
        Assert.Contains("CombineDest_Collection", ids);                           // the usual 3-way destination
        Assert.Contains("CombineDest_MainDeck", ids);
        Assert.Contains("CombineDest_Treasure", ids);
        Assert.Contains(Sta.Descendants(page).OfType<TextBlock>().Select(t => t.Text), t => t.StartsWith("Combine cards", StringComparison.Ordinal));
    });

    [Theory]
    [InlineData(EventKind.Bazaar)]
    [InlineData(EventKind.Campfire)]
    public void TheCombineLines_AreAbsent_WithTwoCopies_WithOnlyAVersion_AndWithNothing(EventKind kind) => Quiet(() =>
    {
        foreach (var run in new[] { Owner(A, 2), Owner(B, 3), Owner(C, 9), Owner(A, 0) with { Collection = new Dictionary<string, int>() } })
        {
            var page = Open(run, At(kind));
            Sta.Layout(page, 1280, 720);
            Assert.Empty(Ids(page));                                              // no line, no destination button: nothing to combine
            var words = Sta.Descendants(page).OfType<TextBlock>().Select(t => t.Text).ToArray();
            Assert.Contains(words, t => t.StartsWith("Combine cards", StringComparison.Ordinal));   // but the board is ALWAYS there (item 8) ...
            Assert.Contains(ExplainLine, words);
            Assert.Contains(NoCopiesLine, words);                                 // ... and says why it is empty
        }
        // CONTROL: the third copy of the A brings the lines back on the very same page kind, and the "no copies" line goes.
        var yes = Open(Owner(A, 3), At(kind));
        Sta.Layout(yes, 1280, 720);
        Assert.NotEmpty(Ids(yes));
        var yesWords = Sta.Descendants(yes).OfType<TextBlock>().Select(t => t.Text).ToArray();
        Assert.Contains(ExplainLine, yesWords);
        Assert.DoesNotContain(NoCopiesLine, yesWords);
    });

    [Theory]
    [InlineData(EventKind.Bazaar)]
    [InlineData(EventKind.Campfire)]
    public void EveryCombineLine_ShowsTheResultingUpgradeCardOnHover_AsTheSellRowsDo(EventKind kind) => Quiet(() =>
    {
        var page = Open(Owner(A, 3), At(kind));
        Sta.Layout(page, 1280, 720);
        var letters = new List<string?>();
        foreach (var id in new[] { B, C })
        {
            var line = (FrameworkElement)Sta.Descendants(page).OfType<ButtonBase>().Single(b => AutomationProperties.GetAutomationId(b) == $"Combine_{id}").Parent;
            var tip = Assert.IsType<ToolTip>(line.ToolTip);
            Assert.Null(tip.Content);                                             // made only when wanted ...
            var opening = (ToolTipEventArgs)typeof(ToolTipEventArgs).GetConstructor(BindingFlags.NonPublic | BindingFlags.Instance, new[] { typeof(bool) })!.Invoke(new object[] { true });
            opening.RoutedEvent = FrameworkElement.ToolTipOpeningEvent;
            line.RaiseEvent(opening);                                             // ... as the mouse rests on the line
            var card = Assert.IsType<CardControl>(tip.Content);
            Assert.Equal(Pack.Spell(id).Letter, card.Letter);                     // the card shown is the upgrade this line gives, not the A
            Assert.NotNull(card.Letter);
            letters.Add(card.Letter);
        }
        Assert.NotEqual(letters[0], letters[1]);                                  // CONTROL: the B line and the C line show different cards
    });

    [Fact]
    public void ABazaarCombine_UsesUpThreeAndGivesTheChosenUpgrade_FreeAndOnTheRunTheNodeEndsWith() => Quiet(() =>
    {
        var run = Owner(A, 4);                                                    // one more than needed stays
        var page = Open(run, At(EventKind.Bazaar));
        Sta.Layout(page, 1280, 720);
        Press(page, "CombineDest_Collection");
        Sta.Layout(page, 1280, 720);
        Press(page, $"Combine_{C}");                                              // the C, not the B
        Sta.Layout(page, 1280, 720);
        Assert.Empty(Ids(page));                                                  // the page stays open (no end of the bazaar) and one A left is not enough for another line
        StepResult? ended = null;
        page.Finished += s => ended = s;
        Press(page, "BazaarLeave");
        Assert.NotNull(ended);
        Assert.Equal(1, Owned(ended!.Run, A));                                    // 4 - 3
        Assert.Equal(1, Owned(ended.Run, C));
        Assert.Equal(0, Owned(ended.Run, B));
        Assert.Equal(run.Gold, ended.Run.Gold);                                   // a combine costs nothing (and a bazaar's arrival does not touch gold)
    });

    [Fact]
    public void ACampfireCombine_DoesNotUseUpTheFiresChoice_AndTheRestThatFollowsKeepsIt() => Quiet(() =>
    {
        var run = Owner(A, 3);
        var node = At(EventKind.Campfire);
        var page = new RunEventPage(run, node, Pack);
        var ends = new List<StepResult>();
        page.Finished += ends.Add;
        Sta.Layout(page, 1280, 720);
        Press(page, "CombineDest_MainDeck");
        Sta.Layout(page, 1280, 720);
        Press(page, $"Combine_{B}");
        Sta.Layout(page, 1280, 720);
        Assert.Empty(ends);                                                       // combining ends nothing: Rest and Strengthen are still to choose
        Assert.Empty(Ids(page));                                                  // the three A are gone, so nothing is left to combine
        Assert.Contains(Sta.Descendants(page).OfType<TextBlock>().Select(t => t.Text), t => t.StartsWith("+") && t.Contains("health"));   // and the fire's own choices are still there
        Press(page, "CampRest");
        var after = Assert.Single(ends).Run;
        Assert.Equal((0, 1), (Owned(after, A), Owned(after, B)));
        Assert.Equal(1, DeckRules.Copies(after.Deck!, B, false));                 // the main deck was chosen
        Assert.Equal(RunEvents.Rest(run, node).Run.Health, after.Health);         // the rest happened as before: the combine did not change it
        Assert.Equal(run.Gold, after.Gold);
    });

    [Fact]
    public void TheDestinationButtons_SendTheUpgradeToTheTreasurePile() => Quiet(() =>
    {
        var page = Open(Owner(A, 3), At(EventKind.Bazaar));
        Sta.Layout(page, 1280, 720);
        Press(page, "CombineDest_Treasure");
        Assert.Equal(CardDestination.Treasure, page.CombineDestination);
        Sta.Layout(page, 1280, 720);
        Press(page, $"Combine_{B}");
        StepResult? ended = null;
        page.Finished += s => ended = s;
        Sta.Layout(page, 1280, 720);
        Press(page, "BazaarLeave");
        Assert.Equal(1, DeckRules.Copies(ended!.Run.Deck!, B, true));
        Assert.Equal(0, DeckRules.Copies(ended.Run.Deck!, B, false));
        Assert.Equal(0, Owned(ended.Run, A));
    });
}
