using System.IO;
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

/// <summary>The run's event pages (0.8.4.2, C7): every event, reward and run-end page is one framed board that fills the window at 1280x720, 1920x1080 and 2560x1040, with its words
/// and pictures inside it, and each page shows what the event is about (the enemies of a fight, the gear of a bazaar, the numbers of a campfire, the reward a story gave). The pages are
/// the ones of <c>--shot</c> (<see cref="RunShots"/>). Set <c>WIZARDSDUEL_RUN_SHOTS</c> to a folder to have the test also write every picture there.</summary>
public sealed class RunEventPagesTests
{
    private static readonly (int W, int H)[] Sizes = { (1280, 720), (1920, 1080), (2560, 1040) };
    private static ContentPack Pack => SampleContent.StarterPack;

    private static void Quiet(Action body) => Sta.Run(() =>
    {
        Sketch.Answer = _ => true;
        try { body(); }
        finally { Sketch.Answer = null; }
    });

    private static MapNode At(EventKind kind, int level = 12, int id = 40) => new(id, 5, 2, kind, level, Array.Empty<int>());

    private static Run RunAt(int level, int gold, string school = "fire")
    {
        var run = Runs.New(3, school, 1);
        return run with { Level = level, Health = WizardLevels.Exact(school, level).Health - 100, Gold = gold };
    }

    private static ButtonBase Button(FrameworkElement page, string id) =>
        Sta.Descendants(page).OfType<ButtonBase>().Single(b => AutomationProperties.GetAutomationId(b) == id);

    private static void Press(FrameworkElement page, string id) => Button(page, id).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    private static IEnumerable<string> Words(FrameworkElement page) => Sta.Words(page);

    private static FrameworkElement[] Tiles(FrameworkElement page, string prefix) =>
        Sta.Descendants(page).OfType<FrameworkElement>().Where(b => AutomationProperties.GetAutomationId(b).StartsWith(prefix, StringComparison.Ordinal)).ToArray();

    /// <summary>The name on the tile of an enemy.</summary>
    private static string FoeName(FrameworkElement tile) => ArcanaDuel.Art.NewLook.On ? Sta.Said(tile).Split('\n')[0] : AutomationProperties.GetName(tile);

    /// <summary>The gear tiles inside the panel with this automation id (a bazaar gear row or the discount column).</summary>
    private static FrameworkElement[] RowTiles(FrameworkElement page, string rowId) => ArcanaDuel.Art.NewLook.On
        ? Tiles(page, "Gear_").Skip(rowId == "BazaarGearRow2" ? Bazaar.GearRowSlots : 0).Take(Bazaar.GearRowSlots).ToArray()          // one after the other on the page
        : Sta.Descendants(Sta.Descendants(page).OfType<FrameworkElement>().Single(e => AutomationProperties.GetAutomationId(e) == rowId))
            .OfType<FrameworkElement>().Where(b => AutomationProperties.GetAutomationId(b).StartsWith("Gear_", StringComparison.Ordinal)).ToArray();

    /// <summary>The pages of <c>--shot</c> that are event, reward and run-end pages (the board kind), with their names.</summary>
    private static List<(string Name, FrameworkElement Page)> BoardPages()
    {
        var all = new List<(string, FrameworkElement)>();
        RunShots.Pages((name, page) => all.Add((name, page)));
        return all.Where(p => p.Item1.StartsWith("run-event", StringComparison.Ordinal) || p.Item1.StartsWith("run-reward", StringComparison.Ordinal)
            || p.Item1 is "run-over" or "run-floor-cleared").ToList();
    }

    /// <summary>The scale and place of the board of a page at a window size: the board's rendered box, its scale, and whether its content fits inside it.</summary>
    private static (double Scale, double WidthShare, double HeightShare, bool Fits, double Needed, double Room) Measure(FrameworkElement page, int w, int h, bool scrollsByDesign = false)
    {
        Sta.Layout(page, w, h);
        var box = Sta.Descendants(page).OfType<Viewbox>().Single();
        var board = (StickerBorder)box.Child;
        double scale = box.ActualWidth / board.Width;
        // Does what is in the board fit its inner height? Measure the content in the board's inner width with all the height it wants.
        var inner = (FrameworkElement)board.Child;
        double innerWidth = board.Width - board.Padding.Left - board.Padding.Right, innerHeight = board.Height - board.Padding.Top - board.Padding.Bottom;
        // N-bazaar item 3: the bazaar's sell column lists every card of the deck now and is a ScrollViewer on purpose (so is the shelf column): a long list scrolls, it is not cut off. Such a page is measured
        // with its scrollers held to 100 high, so what must still fit is everything that is NOT a scrolling list.
        var held = scrollsByDesign ? Sta.Descendants(page).OfType<ScrollViewer>().Select(s => (View: s, Max: s.MaxHeight)).ToArray() : Array.Empty<(ScrollViewer View, double Max)>();
        foreach (var (view, _) in held) view.MaxHeight = 100;
        inner.Measure(new Size(innerWidth, double.PositiveInfinity));
        double needed = inner.DesiredSize.Height;
        foreach (var (view, max) in held) view.MaxHeight = max;
        double bodyHeight = h - ((Grid)page).RowDefinitions[0].ActualHeight - box.Margin.Top - box.Margin.Bottom;       // under the page's head
        Sta.Layout(page, w, h);                                                                                          // the measure above is only a question; lay the page out again
        return (scale, box.ActualWidth / w, box.ActualHeight / Math.Max(1, bodyHeight), needed <= innerHeight + 0.5, needed, innerHeight);
    }
    [Fact]
    public void EveryEventRewardAndRunEndPage_IsOneBoardThatFillsTheWindow_AtThreeSizes() => Quiet(() =>
    {
        using var _ = Sta.OldLook();                 // the board of each page; the next test looks at the new pages
        string? folder = Environment.GetEnvironmentVariable("WIZARDSDUEL_RUN_SHOTS");
        if (folder is not null) Directory.CreateDirectory(folder);
        var pages = BoardPages();
        Assert.True(pages.Count >= 20, $"only {pages.Count} board pages");
        foreach (var (name, page) in pages)
        {
            foreach (var (w, h) in Sizes)
            {
                var m = Measure(page, w, h, scrollsByDesign: name.StartsWith("run-event-bazaar", StringComparison.Ordinal));
                string at = $"{name} at {w}x{h}";
                Assert.True(m.Fits, $"{at}: the content needs {m.Needed:0} of {m.Room:0}, so it would be cut off");
                Assert.True(Math.Max(m.WidthShare, m.HeightShare) >= 0.88, $"{at}: the board fills only {m.WidthShare:P0} of the width and {m.HeightShare:P0} of the height");
                if (w == 1280) Assert.True(m.Scale >= 0.8, $"{at}: the board is shrunk to {m.Scale:0.00}, its words would be small");
                if (folder is not null) Shots.Save(page, w, h, Path.Combine(folder, $"{name}_{w}x{h}.png"));
            }
        }
    });

    /// <summary>The same pages in the new look: every part to click is whole on the page and none covers another.</summary>
    [Fact]
    public void Every_new_event_reward_and_run_end_page_has_all_its_boards_on_it_and_apart() => Quiet(() =>
    {
        using var _ = Sta.NewOne();
        var pages = BoardPages();
        Assert.True(pages.Count >= 20, $"only {pages.Count} board pages");
        var wrong = new List<string>();
        foreach (var (name, page) in pages)
        {
            Sta.Layout(page, 1280, 720);
            var listed = Sta.Descendants(page).OfType<ScrollViewer>().SelectMany(Sta.Descendants).ToHashSet();          // what stands in a list is cut by it and can be scrolled to
            var boards = Sta.Descendants(page).OfType<PaperButton>().Where(b => !listed.Contains(b)).Select(b => (Id: AutomationProperties.GetAutomationId(b), Box: Sta.Box(page, b))).ToArray();
            if (boards.Length == 0) wrong.Add($"{name}: no board to go on");
            foreach (var b in boards) if (b.Box.Left < 0 || b.Box.Top < 0 || b.Box.Right > 1280.5 || b.Box.Bottom > 720.5) wrong.Add($"{name}: {b.Id} is off the page ({b.Box})");
            for (int i = 0; i < boards.Length; i++)
                for (int j = i + 1; j < boards.Length; j++)
                    if (Rect.Intersect(boards[i].Box, boards[j].Box) is { IsEmpty: false, Width: > 1, Height: > 1 }) wrong.Add($"{name}: {boards[i].Id} and {boards[j].Id} lie on each other");
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    });

    [Fact]
    public void Control_AnEmptyBoardIsToldFromAFullOne()
    {
        // CONTROL: the fill test fails for a board whose content is a small corner of it, and the fit test fails for content taller than the board.
        Quiet(() =>
        {
            using var _ = Sta.OldLook();                 // the board of each page
            Grid Page(UIElement board)
            {
                var page = new Grid { Background = Sketch.Felt };
                page.RowDefinitions.Add(new RowDefinition { Height = new GridLength(60) });
                page.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                Grid.SetRow(board, 1);
                page.Children.Add(board);
                return page;
            }
            var m = Measure(Page(RunParts.Stage(new TextBlock { Text = "one line" }, 200, 80)), 1920, 1080);
            Assert.True(Math.Max(m.WidthShare, m.HeightShare) >= 0.0 && m.Scale <= RunParts.MostScale + 1e-9);
            Assert.True(Math.Max(m.WidthShare, m.HeightShare) < 0.88, "a small board must not count as filling the window");
            Assert.False(Measure(Page(RunParts.Stage(new Border { Height = 900 }, 400, 300)), 1280, 720).Fits, "content taller than its board must be reported");
            Assert.True(Measure(Page(RunParts.Stage(new Border { Height = 100 }, 400, 300)), 1280, 720).Fits);
        });
    }
    // ---- what each page shows ----

    private static MapNode Mystery(Run run, Func<MysteryOutcome, bool> kind) =>
        Enumerable.Range(41, 800).Select(i => At(EventKind.Mystery, 12, i)).First(n => ArcanaDuel.Play.Roguelike.Mystery.Roll(run, n) is { } o && kind(o));

    [Fact]
    public void AFightPage_NamesEachEnemyWithItsLevel_AndTheTeamPageShowsYourSideToo() => Quiet(() =>
    {
        var run = RunAt(12, 0);
        // An ambush: the enemies are those of the plan the Fight button plays.
        var ambush = Mystery(run, o => o.Kind == MysteryKind.Ambush);
        var page = new RunEventPage(run, ambush, Pack);
        Sta.Layout(page, 1280, 720);
        RunDuelPlan? played = null;
        page.FightWanted += (plan, _) => played = plan;
        Press(page, "EventFight");
        var foes = RunFoes.Foes(played!, Pack);
        Assert.InRange(foes.Count, 3, 4);
        var tiles = Tiles(page, "Foe_");
        Assert.Equal(foes.Count, tiles.Length);                                          // one tile for each enemy of the plan
        for (int i = 0; i < foes.Count; i++)
        {
            Assert.Equal(RunParts.NameOf(foes[i]), FoeName(tiles[i]));
            Assert.Contains(Sta.Said(tiles[i]).Split('\n'), t => t == $"Level {foes[i].Level}" || t.StartsWith($"Level {foes[i].Level}, ", StringComparison.Ordinal));
        }
        Assert.Empty(Tiles(page, "Mate_"));                                              // a lone player has no side to show

        // A team fight: the player and the teammates are shown beside the enemies.
        var team = Mystery(run, o => o.Kind == MysteryKind.Team && o.TeamSize == 3);
        var teamPage = new RunEventPage(run, team, Pack);
        Sta.Layout(teamPage, 1280, 720);
        Assert.Equal(3, Tiles(teamPage, "Mate_").Length);                                // you and two teammates
        Assert.Equal(3, Tiles(teamPage, "Foe_").Length);
        Assert.Contains("You", Tiles(teamPage, "Mate_").Select(FoeName));

        // CONTROL: the tiles come from the plan, so a different fight shows different enemies (not a fixed list).
        var other = new RunEventPage(run, Mystery(run, o => o.Kind == MysteryKind.Miniboss), Pack);
        Sta.Layout(other, 1280, 720);
        Assert.Single(Tiles(other, "Foe_"));
        Assert.Contains(Words(other), w => w.Contains("miniboss", StringComparison.OrdinalIgnoreCase));
    });

    [Fact]
    public void ACharacterEnemyShowsItsOwnName_AndABossIsTaggedAsOne() => Quiet(() =>
    {
        var run = RunAt(12, 0);
        var plan = RunDuels.Boss(run, At(EventKind.Boss, 20), Pack);
        Assert.NotNull(plan);
        var foes = RunFoes.Foes(plan!, Pack);
        Assert.StartsWith("Grimble Drudge", foes[0].Name);
        Assert.Equal(RoguelikeKind.Boss, foes[0].Kind);
        Assert.Equal("Boss", RunParts.TagOf(foes[0]));
        Assert.Equal("Elite", RunParts.TagOf(foes[1]));
        // A plain computer wizard has no name of its own yet: the page says what school it is.
        var plain = new FightSeatInfo("ice", 30, null, null, null, false);
        Assert.Equal("Ice wizard", RunParts.NameOf(plain));
        Assert.Equal("Regular", RunParts.TagOf(plain));
        Assert.Equal("Elite", RunParts.TagOf(plain with { Elite = true }));
    });

    [Fact]
    public void ABazaarPage_ShowsTwoRowsOfFourPiecesOfGear_AndItsSpellsInTheirOwnPlace() => Quiet(() =>
    {
        // E4b (re-pinned from "the six pieces of gear"): the bazaar sells two rows of Bazaar.GearRowSlots (4) pieces, so 8 with no pool file (the discount list is empty without file rows).
        var run = Runs.New(7, "fire", 2, Pack) with { Gold = 900 };
        var page = new RunEventPage(run, At(EventKind.Bazaar, 50), Pack);
        Sta.Layout(page, 1280, 720);
        Assert.False(page.HasTabs);                                                      // no file: today's flat spell list, no tabs
        Assert.Equal(2 * Bazaar.GearRowSlots, page.Stock.Gear.Count);
        Assert.Equal(Bazaar.GearRowSlots, page.Stock.GearRow1.Count);
        Assert.Equal(Bazaar.GearRowSlots, page.Stock.GearRow2.Count);
        Assert.Equal(2 * Bazaar.GearRowSlots, Tiles(page, "Gear_").Length);              // the gear is on the page, not only the cards
        Assert.Equal(Bazaar.GearRowSlots, RowTiles(page, "BazaarGearRow1").Length);       // one row on top ...
        Assert.Equal(Bazaar.GearRowSlots, RowTiles(page, "BazaarGearRow2").Length);       // ... and one under it
        Assert.Empty(Sta.Descendants(page).OfType<CardControl>());                       // the cards have a place of their own
        foreach (string id in page.Stock.GearRow1) Assert.Contains(id, RowTiles(page, "BazaarGearRow1").Select(t => AutomationProperties.GetAutomationId(t)).Select(i => i["Gear_".Length..]));
        // CONTROL: a bought piece leaves the shelf and the page (one tile fewer; no tab was ever shown).
        string bought = page.Stock.GearRow1[0];
        int copies = page.Stock.Gear.Count(g => g == bought);
        page.BuyGear(bought);
        Sta.Layout(page, 1280, 720);
        Assert.Equal(2 * Bazaar.GearRowSlots - 1, Tiles(page, "Gear_").Length);
        Assert.Equal(copies - 1, Tiles(page, $"Gear_{bought}").Length);
        page.ChooseBazaarTab("Cards");
        Sta.Layout(page, 1280, 720);
        Assert.Equal(Bazaar.SpellSlots, Sta.Descendants(page).OfType<CardControl>().Count());
        Assert.Empty(Tiles(page, "Gear_"));
    });

    [Fact]
    public void ACampfirePage_ShowsWhatRestAndStrengthenDo_WithTheNumbers() => Quiet(() =>
    {
        var run = RunAt(12, 0);
        var node = At(EventKind.Campfire);
        var page = new RunEventPage(run, node, Pack);
        Sta.Layout(page, 1280, 720);
        int back = RunEvents.Rest(run, node).Run.Health - run.Health;
        long xp = RunEvents.StrengthenElites * Runs.EliteXp(node.Level);
        Assert.True(back > 0);
        Assert.Contains(Words(page), t => t.StartsWith($"+{back} health", StringComparison.Ordinal));     // the number the engine gives, not a copy of the rule
        Assert.Contains(Words(page), t => t.StartsWith($"+{xp} XP", StringComparison.Ordinal));
        // Strengthen promises no card per level: with a level-up reward every N levels only some levels bring one (E10-q1).
        Assert.Contains(Words(page), t => t.Contains("a level it reaches may bring a card", StringComparison.Ordinal));
        Assert.DoesNotContain(Words(page), t => t.Contains("any level it reaches brings a card", StringComparison.Ordinal));
        Assert.Contains(Words(page), t => t.Contains(RunEvents.RestHeal.ToString("P0"), StringComparison.Ordinal));
        // CONTROL: a wizard at full health is told that resting changes nothing (and no health number is promised).
        var healthy = new RunEventPage(run with { Health = RunGear.MaxHealth(run) }, node, Pack);
        Sta.Layout(healthy, 1280, 720);
        Assert.DoesNotContain(Words(healthy), t => t.StartsWith("+", StringComparison.Ordinal) && t.Contains("health", StringComparison.Ordinal));
        Assert.Contains(Words(healthy), t => t.StartsWith("You are not hurt", StringComparison.Ordinal));
    });

    [Fact]
    public void AChestPage_ShowsItsHiddenGearAtFirst_AndEachPieceWhenOpened() => Quiet(() =>
    {
        var run = Runs.New(7, "fire", 2, Pack);
        var page = new RunEventPage(run, At(EventKind.Treasure, 50), Pack);
        Sta.Layout(page, 1280, 720);
        Assert.Empty(Tiles(page, "Gear_"));
        Assert.Equal(RunEvents.ChestGearChoices, Words(page).Count(t => t == "?"));      // a place for each piece it holds
        Press(page, "ChestOpen");
        Sta.Layout(page, 1280, 720);
        Assert.Equal(page.Chest!.GearPicks.Count, Tiles(page, "Gear_").Length);
        Assert.DoesNotContain("?", Words(page));
    });

    [Fact]
    public void ADungeonPage_ShowsTheStepsAndTheEnemiesOfTheFightYouAreIn() => Quiet(() =>
    {
        var run = RunAt(12, 0);
        var node = At(EventKind.Dungeon);
        var page = new RunEventPage(run, node, Pack);
        Sta.Layout(page, 1280, 720);
        var fights = RunEvents.DungeonFights(run, node, Pack);
        Assert.Equal(3, Tiles(page, "DungeonStep_").Length);
        Assert.Equal(RunFoes.Foes(fights[0].Duel, Pack).Count, Tiles(page, "Foe_").Length);
        Assert.Contains("Dungeon: fight 1 of 3", Words(page));
        // The second fight is of elites: its page names the elite enemies of ITS plan.
        Press(page, "EventFight");
        page.FightEnded(new StepResult(run, RunOver: false, OffersReward: true));
        Sta.Layout(page, 1280, 720);
        Assert.Contains("Dungeon: fight 2 of 3", Words(page));
        var second = RunFoes.Foes(fights[1].Duel, Pack);
        var tiles = Tiles(page, "Foe_");
        Assert.Equal(second.Count, tiles.Length);
        for (int i = 0; i < second.Count; i++) Assert.Equal(RunParts.NameOf(second[i]), FoeName(tiles[i]));
        Assert.All(second, s => Assert.Equal("Elite", RunParts.TagOf(s)));
    });

    [Fact]
    public void AStoryPage_HasThreeChoicesAndHidesTheRewards_TheToldPageNamesTheReward() => Quiet(() =>
    {
        var run = RunAt(12, 0);
        var node = Mystery(run, o => o.Kind == MysteryKind.Story);
        var page = new RunEventPage(run, node, Pack);
        Sta.Layout(page, 1280, 720);
        for (int i = 0; i < 3; i++) Assert.NotNull(Button(page, $"StoryChoice_{i}"));
        Assert.DoesNotContain(Words(page), t => t.StartsWith("Reward", StringComparison.Ordinal));       // C6: a choice does not say what it gives
        page.Choose(1);
        Sta.Layout(page, 1280, 720);
        var reward = Sta.Descendants(page).OfType<FrameworkElement>().Single(t => AutomationProperties.GetAutomationId(t) == "StoryReward");
        Assert.Equal((ArcanaDuel.Art.NewLook.On ? "Reward: " : "") + page.TheStory!.Choices[1].Reward.Name, Sta.Said(reward));
    });
}
