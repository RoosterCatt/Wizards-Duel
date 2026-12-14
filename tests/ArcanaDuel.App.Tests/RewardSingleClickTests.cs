using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Tests;

/// <summary>P1 note 1 (user 2026-12-09: no "are you sure" when a reward card is taken). GUARD: taking a reward is ONE click and no question. Found by reading both games' pick pages (no
/// <c>Sketch.Ask</c> in <c>RewardPickPage</c> or <c>RunEventPage</c>, WPF and Gl2D): there was nothing to remove. Every test here answers questions through <see cref="Sketch.Answer"/>, which
/// RECORDS them, so a confirm that comes back is seen as a text in <c>asked</c>, and each test has a control that shows the recorder does hear a question. The duel's held-pick Confirm and
/// take-back (note 4) are a different thing and are not looked at here.</summary>
public sealed class RewardSingleClickTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    private static void Quiet(List<string> asked, Action body) => Sta.Run(() =>
    {
        Sketch.Answer = text => { asked.Add(text); return true; };
        try { body(); }
        finally { Sketch.Answer = null; }
    });

    private static ButtonBase Btn(FrameworkElement page, string id) => Sta.Descendants(page).OfType<ButtonBase>().Single(b => AutomationProperties.GetAutomationId(b) == id);

    private static void Click(FrameworkElement page, string id)
    {
        var b = Btn(page, id);
        Assert.True(b.IsEnabled, $"{id}: {b.ToolTip}");
        b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    private static Spell[] Cards(int n) => Pack.Spells.Where(s => s.GoesInDecks && s.Level is >= 1 and <= 5).Take(n).ToArray();

    [Fact]
    public void The_recorder_hears_a_question_when_one_is_asked_CONTROL()
    {
        var asked = new List<string>();
        Quiet(asked, () => { Sketch.Ask(null, "Take it", "Take this card?", "Take", "Keep looking"); });
        Assert.Equal(new[] { "Take this card?" }, asked);
    }

    [Theory]
    [InlineData(null)]       // the pick after a win
    [InlineData(7)]          // the pick for a level reached
    public void A_card_pick_takes_the_card_on_one_click_and_asks_nothing(int? forLevel)
    {
        var asked = new List<string>();
        Quiet(asked, () =>
        {
            var cards = Cards(3);
            var page = new RewardPickPage(new RewardOffer(false, cards, forLevel), 5);
            Sta.Layout(page, 1280, 720);
            var taken = new List<IReadOnlyList<Spell>>();
            page.Taken += taken.Add;
            Click(page, "RewardTake_2");                                                               // ONE click
            Assert.Equal(new[] { cards[2].Id }, Assert.Single(taken).Select(s => s.Id));
            Assert.Empty(asked);
        });
    }

    [Fact]
    public void A_pack_and_an_empty_offer_go_on_with_one_click_and_ask_nothing()
    {
        var asked = new List<string>();
        Quiet(asked, () =>
        {
            var cards = Cards(5);
            var pack = new RewardPickPage(new RewardOffer(true, cards, null), 5);
            Sta.Layout(pack, 1280, 720);
            var taken = new List<IReadOnlyList<Spell>>();
            pack.Taken += taken.Add;
            Click(pack, "RewardTakeAll");
            Assert.Equal(5, Assert.Single(taken).Count);

            var none = new RewardPickPage(new RewardOffer(false, Array.Empty<Spell>(), null), 5);
            Sta.Layout(none, 1280, 720);
            none.Taken += taken.Add;
            Click(none, "RewardContinue");
            Assert.Equal(2, taken.Count);
            Assert.Empty(asked);
        });
    }

    [Fact]
    public void The_dungeon_prize_gear_and_prize_are_taken_with_single_clicks_and_ask_nothing()
    {
        var asked = new List<string>();
        Quiet(asked, () =>
        {
            var run = Runs.New(3, "fire", 1) with { Level = 12 };
            var page = new RunEventPage(run, new MapNode(40, 5, 2, EventKind.Dungeon, 12, Array.Empty<int>()), Pack) { EquipNewGear = false };      // U38: this test is the bag path (Equip off); the Equip-on path has its own tests
            page.FightWanted += (_, _) => { };
            StepResult? step = null;
            page.Finished += s => step = s;
            for (int fight = 0; fight < 3; fight++)
            {
                Sta.Layout(page, 1280, 720);
                Click(page, "EventFight");
                page.FightEnded(new StepResult(run, RunOver: false, OffersReward: true));
            }
            Sta.Layout(page, 1280, 720);
            var gear = page.Prize!.GearPicks;
            for (int k = 0; k < gear.Count; k++)
            {
                Click(page, $"DungeonGear_{k}_{gear[k][0]}");                                          // one click a piece
                Sta.Layout(page, 1280, 720);
            }
            Click(page, $"DungeonPack_{page.Prize.Packs[0].Kind}");                                    // one click picks the kind of pack
            Sta.Layout(page, 1280, 720);
            Assert.Null(step);                                                                         // nothing is final before the prize button
            Click(page, "EventTakePrize");                                                             // one click takes it all
            Assert.NotNull(step);
            Assert.Equal(gear.Select(l => l[0]), step!.Run.GearBag.Take(gear.Count));
            Assert.Empty(asked);
        });
    }
}
