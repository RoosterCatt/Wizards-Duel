using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;
using Xunit;

namespace ArcanaDuel.App.Tests;

/// <summary>[user 2026-12-22] The purple potion on the pages of a run: its bottles beside health and mana, filled at a bazaar and at the third choice of a campfire.</summary>
public sealed class PurplePotionScreenTests
{
    private static void Quiet(Action body) => Sta.Run(() =>
    {
        Sketch.Answer = _ => true;
        try { body(); }
        finally { Sketch.Answer = null; }
    });

    private static void Lay(FrameworkElement page) => Sta.Layout(page, 1280, 720);
    private static IEnumerable<ButtonBase> Named(FrameworkElement page, string id) => Sta.Descendants(page).OfType<ButtonBase>().Where(b => AutomationProperties.GetAutomationId(b) == id);
    private static bool Has(FrameworkElement page, string id) => Named(page, id).Any();
    private static bool Enabled(FrameworkElement page, string id) => Named(page, id).Single().IsEnabled;
    private static IEnumerable<string> Words(FrameworkElement page) => Sta.Descendants(page).OfType<TextBlock>().Select(t => t.Text);

    /// <summary>A click as a player makes it: a button that is off does nothing.</summary>
    private static void Press(FrameworkElement page, string id)
    {
        var button = Named(page, id).Single();
        if (button.IsEnabled) button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    private static ContentPack Pack => SampleContent.StarterPack;

    private static MapNode At(EventKind kind, int level = 12, int id = 40) => new(id, 5, 2, kind, level, Array.Empty<int>());

    /// <summary>A wounded wizard with one bottle, full.</summary>
    private static Run Hurt(int level = 12, int gold = 900) => Runs.New(3, "fire", 1, Pack) with { Level = level, Health = 50, Mana = 5, Gold = gold };

    private static MapNode Mystery(Run run, Func<MysteryOutcome, bool> kind) =>
        Enumerable.Range(41, 800).Select(i => At(EventKind.Mystery, 12, i)).First(n => ArcanaDuel.Play.Roguelike.Mystery.Roll(run, n) is { } o && kind(o));

    private static void Full(Run run)
    {
        Assert.Equal(RunGear.MaxHealth(run), run.Health);
        Assert.Null(run.Mana);
        Assert.Equal(0, run.FullBottles);
    }

    [Fact]
    public void On_the_map_a_click_on_the_bottles_fills_health_and_mana_and_tells_the_window() => Quiet(() =>
    {
        var page = new RunMapPage(Hurt(), PlaySpeed.Normal, Pack);
        Run? told = null;
        page.RunChanged += r => told = r;
        Lay(page);
        Assert.True(Enabled(page, "Potion"));
        Press(page, "Potion");
        Full(told!);
        Lay(page);
        Assert.False(Enabled(page, "Potion"));
        Assert.Contains(Words(page), w => w.Contains($"Health {told!.Health} of {told.Health}", StringComparison.Ordinal));
    });

    [Fact]
    public void In_a_party_the_drink_travels_and_the_page_waits_for_the_newer_run() => Quiet(() =>
    {
        int sent = 0;
        var page = new RunMapPage(Hurt(), PlaySpeed.Normal, Pack, party: new PartyBackpack(_ => { }, _ => { }, Drink: () => sent++));
        Run? told = null;
        page.RunChanged += r => told = r;
        Lay(page);
        Press(page, "Potion");
        Assert.Equal((1, (Run?)null), (sent, told));
        Assert.True(Enabled(page, "Potion"));
    });

    /// <summary>The page says health and mana carry from fight to fight, so the plan of each fight holds what the wizard has THEN, in a dungeon alone as in one with others.</summary>
    [Fact]
    public void The_next_fight_of_a_dungeon_starts_with_the_health_the_wizard_has_then() => Quiet(() =>
    {
        var run = Hurt() with { Health = 900 };
        var page = new RunEventPage(run, At(EventKind.Dungeon), Pack);
        var plans = new List<RunDuelPlan>();
        page.FightWanted += (plan, _) => plans.Add(plan);
        Lay(page);
        Press(page, "EventFight");
        page.FightEnded(new StepResult(run with { Health = 321, Mana = 4 }, RunOver: false, OffersReward: true));
        Lay(page);
        Press(page, "EventFight");
        Assert.Equal((900, 5), (plans[0].Plan.SideA[0].StartHealth, plans[0].Plan.SideA[0].StartMana));
        Assert.Equal((321, 4), (plans[1].Plan.SideA[0].StartHealth, plans[1].Plan.SideA[0].StartMana));
        // The enemies are those of the dungeon as it was entered.
        Assert.Equal(RunEvents.DungeonFights(run, At(EventKind.Dungeon), Pack)[1].Duel.Plan.Seed, plans[1].Plan.Seed);
    });

    [Theory]
    [InlineData(EventKind.Dungeon)]
    [InlineData(EventKind.Mystery)]
    public void Before_a_fight_a_drink_goes_into_the_fight(EventKind kind) => Quiet(() =>
    {
        var run = Hurt();
        var node = kind == EventKind.Mystery ? Mystery(run, o => o.Kind == MysteryKind.PvP) : At(kind);
        var page = new RunEventPage(run, node, Pack);
        RunDuelPlan? plan = null;
        page.FightWanted += (p, _) => plan = p;
        Lay(page);
        Press(page, "Potion");
        Full(page.Run);
        Lay(page);
        Press(page, "EventFight");
        Assert.Equal(page.Run.Health, plan!.Plan.SideA[0].StartHealth);
        Assert.Null(plan.Plan.SideA[0].StartMana);
    });

    [Fact]
    public void A_drink_after_the_chest_was_opened_keeps_what_it_gave() => Quiet(() =>
    {
        var run = Hurt();
        var page = new RunEventPage(run, At(EventKind.Treasure, 50), Pack);
        StepResult? done = null;
        page.Finished += s => done = s;
        Lay(page);
        Press(page, "ChestOpen");
        Lay(page);
        var given = page.Chest!.Step.Run;
        string piece = page.Chest.GearPicks[0];
        Press(page, "Potion");
        Lay(page);
        Assert.False(Enabled(page, "Potion"));
        Press(page, "ChestGear_0");
        Full(done!.Run);
        Assert.Equal((given.Xp, given.Level, given.Gold), (done.Run.Xp, done.Run.Level, done.Run.Gold));
        Assert.Contains(piece, done.Run.GearBag.Concat(done.Run.GearWorn));
    });

    [Fact]
    public void A_drink_after_a_story_was_told_keeps_what_it_gave() => Quiet(() =>
    {
        var run = Hurt();
        var node = Mystery(run, o => o.Kind == MysteryKind.Story);
        var plain = new RunEventPage(run, node, Pack);
        StepResult? without = null, with = null;
        plain.Finished += s => without = s;
        Lay(plain);
        plain.Choose(0);
        Lay(plain);
        Press(plain, "EventContinue");
        var page = new RunEventPage(run, node, Pack);
        page.Finished += s => with = s;
        Lay(page);
        page.Choose(0);
        Lay(page);
        Press(page, "Potion");
        Lay(page);
        Press(page, "EventContinue");
        Full(with!.Run);
        Assert.Equal((without!.Run.Xp, without.Run.Level, without.Run.Gold, without.Run.Collection.Values.Sum()), (with.Run.Xp, with.Run.Level, with.Run.Gold, with.Run.Collection.Values.Sum()));
    });

    [Fact]
    public void The_fire_gives_one_of_three_rest_fill_potion_or_strengthen() => Quiet(() =>
    {
        var run = Hurt() with { FullBottles = 0 };
        var page = new RunEventPage(run, At(EventKind.Campfire), Pack);
        StepResult? done = null;
        page.Finished += s => done = s;
        Lay(page);
        Assert.All(new[] { "CampRest", "CampFill", "CampStrengthen" }, id => Assert.True(Enabled(page, id)));
        Press(page, "CampFill");
        Assert.Equal((1, 50, 5, run.Gold, run.Xp), (done!.Run.FullBottles, done.Run.Health, done.Run.Mana, done.Run.Gold, done.Run.Xp));
        // CONTROL: with every bottle full it is off and a click ends nothing.
        page = new RunEventPage(Hurt(), At(EventKind.Campfire), Pack);
        done = null;
        page.Finished += s => done = s;
        Lay(page);
        Assert.False(Enabled(page, "CampFill"));
        Press(page, "CampFill");
        Assert.Null(done);
    });

    [Fact]
    public void A_bazaar_fills_empty_bottles_for_gold_and_the_shelves_stay() => Quiet(() =>
    {
        var run = Hurt() with { Bottles = 2, FullBottles = 0 };
        var page = new RunEventPage(run, At(EventKind.Bazaar), Pack);
        page.ChooseBazaarTab("Potions");
        Lay(page);
        var shelves = page.Stock;
        Press(page, "BazaarFill");
        Lay(page);
        Press(page, "BazaarFill");
        Lay(page);
        Assert.Equal((2, run.Gold - 2 * RunPotion.FillPrice(12)), (page.Run.FullBottles, page.Run.Gold));
        Assert.Same(shelves, page.Stock);
        Assert.False(Enabled(page, "BazaarFill"));
        Assert.Contains(RunWords.BottleFilled(page.Run), Words(page));
        Press(page, "Potion");
        Assert.Equal(1, page.Run.FullBottles);
        // CONTROL: too little gold and it is refused.
        page = new RunEventPage(run with { Gold = RunPotion.FillPrice(12) - 1 }, At(EventKind.Bazaar), Pack);
        page.ChooseBazaarTab("Potions");
        Lay(page);
        Press(page, "BazaarFill");
        Assert.Equal(0, page.Run.FullBottles);
    });

    [Fact]
    public void While_choosing_a_reward_the_bottles_are_there_and_the_newer_run_shows() => Quiet(() =>
    {
        var run = Hurt();
        var offer = RunRewards.StartPackOffer(run, Pack)!;
        RewardPickPage? page = null;
        page = new RewardPickPage(offer, run.Level, run, Pack, drink: () => page!.ShowRun(RunPotion.Drink(run, Pack)));
        Lay(page);
        Press(page, "Potion");
        Lay(page);
        Assert.False(Enabled(page, "Potion"));
        // CONTROL: the packs a run starts with have no bottles beside them.
        var first = new RewardPickPage(offer, run.Level, run, Pack);
        Lay(first);
        Assert.False(Has(first, "Potion"));
    });

    [Fact]
    public void Party_pages_have_the_bottles_where_the_party_waits_or_chooses() => Quiet(() =>
    {
        using var lobby = HostLobby.Alone(Pack, "Zed", new DuelChoices(), out _)!;
        var coop = RogueShots.CoopView();
        var view = coop with { Me = coop.Me with { Health = 1 } };
        int sent = 0;
        var wait = RogueScreens.CoopWait(view, 0, "Your vote is in", "", () => { }, () => sent++, Pack);
        Lay(wait);
        Press(wait, "Potion");
        Assert.Equal(1, sent);
        var over = RogueScreens.CoopWait(view, 0, "The run begins", "");
        Lay(over);
        Assert.False(Has(over, "Potion"));
        var node = Runs.NextNodes(view.Me)[0] with { Kind = EventKind.Campfire };
        var fire = RogueScreens.CoopNode(view with { Me = view.Me with { FullBottles = 0 }, Phase = RoguePhase.AtNode, NodeKind = EventKind.Campfire, Node = node }, 0, lobby, Pack, new CoopNodeState());
        Lay(fire);
        Assert.All(new[] { "CampRest", "CampFill", "CampStrengthen" }, id => Assert.True(Enabled(fire, id)));
        Assert.False(Enabled(fire, "Potion"));
    });

    /// <summary>Health of a high level is a long line: it must end before the bottles begin.</summary>
    [Fact]
    public void Long_numbers_do_not_run_under_the_bottles() => Quiet(() =>
    {
        var run = Hurt() with { Level = 180, Health = 10000 };
        var bottles = RunParts.Potion(run, Pack, () => { });
        var block = RunParts.Wizard(run, 292, "Mana 1234 of 1234", bottles);
        Lay(block);
        Assert.True(RunGear.MaxHealth(run) >= 10000 || Words(block).Any(w => w.StartsWith("Health 10000", StringComparison.Ordinal)));
        Assert.All(Sta.Descendants(block).OfType<TextBlock>().Where(t => t.Text.StartsWith("Health", StringComparison.Ordinal) || t.Text.StartsWith("Mana", StringComparison.Ordinal)),
            t => Assert.True(t.DesiredSize.Width + bottles.DesiredSize.Width <= 292, $"{t.Text}: {t.DesiredSize.Width} + {bottles.DesiredSize.Width}"));
    });
}
