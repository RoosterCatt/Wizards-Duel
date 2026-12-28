using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Png;
using ArcanaDuel.Render.Windowing;
using RogueRun = ArcanaDuel.Play.Roguelike.Run;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>The run's event pages (0.8.4.2, C7) in the OpenGL toolkit, the Gl2D twin of the WPF <c>RunEventPagesTests</c>: every event, reward and run-end page is one framed board that
/// fills the window at 1280x720, 1920x1080 and 2560x1040, with its words and pictures inside it, and each page shows what the event is about (the enemies of a fight, the gear of a
/// bazaar, the numbers of a campfire, the reward a story gave). The pages are the ones of <c>--shot</c> (<see cref="RunShots"/>). Set <c>WIZARDSDUEL_RUN_SHOTS</c> to a folder to have the
/// fill test also write every picture there. Runs serial with the rest of the suite (the GL atlas is shared).</summary>
[Collection("GlSounds")]
public sealed class RunEventPagesGlTests
{
    private static readonly (int W, int H)[] Sizes = { (1280, 720), (1920, 1080), (2560, 1040) };
    private static readonly UiFonts Fonts = UiFonts.Lato();
    private static ContentPack Pack => SampleContent.StarterPack;

    private static void Quiet(Action body)
    {
        Sketch.Answer = _ => true;
        try { body(); }
        finally { Sketch.Answer = null; }
    }

    private static MapNode At(EventKind kind, int level = 12, int id = 40) => new(id, 5, 2, kind, level, Array.Empty<int>());

    private static RogueRun RunAt(int level, int gold, string school = "fire")
    {
        var run = Runs.New(3, school, 1);
        return run with { Level = level, Health = WizardLevels.Exact(school, level).Health - 100, Gold = gold };
    }

    private static UiHost Mount(Element page, int w = 1280, int h = 720)
    {
        var host = new UiHost(Fonts) { Root = page };
        Draw2DSurface.RenderRgba(w, h, c => { host.Layout(w, h); host.Render(c); });
        return host;
    }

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

    private static List<string> Words(Element e) => Seen.Words(e).ToList();

    private static MapNode Mystery(RogueRun run, Func<MysteryOutcome, bool> kind) =>
        Enumerable.Range(41, 800).Select(i => At(EventKind.Mystery, 12, i)).First(n => ArcanaDuel.Play.Roguelike.Mystery.Roll(run, n) is { } o && kind(o));

    private static void Press(RunEventPage page, string id) => page.Button(id)!.OnKeyDown(new KeyEventArgs(Key.Enter));

    /// <summary>The scale and place of the board of a page at a window size: the board's box, its scale, and whether its content fits inside it.</summary>
    private static (double Scale, double WidthShare, double HeightShare, bool Fits, double Needed, double Room) Measure(Element page, int w, int h)
    {
        var host = Mount(page, w, h);
        var box = All<PartScale>(page).First();                 // the stage is the outermost one (cards scale inside it)
        var board = (StickerBorder)box.VisualChildren.Single();
        var inner = board.Child!;
        double innerWidth = board.Width - board.Padding.Horizontal, innerHeight = board.Height - board.Padding.Vertical;
        inner.Measure(new Size(innerWidth, double.PositiveInfinity));
        double needed = inner.DesiredSize.Height;
        double bodyHeight = h - 64 - box.Margin.Vertical;                    // under the page's head
        host.Layout(w, h);                                                    // the measure above is only a question; lay the page out again
        // What is drawn: the board's own size times the scale (the box itself is the whole room). It must sit in the middle of the room.
        double drawnW = board.RenderBounds.Width * box.Factor, drawnH = board.RenderBounds.Height * box.Factor;
        double left = board.RenderBounds.X - box.RenderBounds.X, right = box.RenderBounds.Right - (board.RenderBounds.X + drawnW);
        Assert.True(Math.Abs(left - right) <= 2, $"the board is not centred: {left:0} on the left, {right:0} on the right");
        return (box.Factor, drawnW / w, drawnH / Math.Max(1, bodyHeight), needed <= innerHeight + 0.5, needed, innerHeight);
    }

    private static readonly string[] BoardNames = { "run-event", "run-reward", "run-over", "run-floor-cleared" };

    /// <summary>The same pages in the new look: every part to click is whole on the page and none covers another.</summary>
    [Fact]
    public void Every_new_event_reward_and_run_end_page_has_all_its_boards_on_it_and_apart() => Quiet(() =>
    {
        using var look = Seen.NewOne();
        int count = 0;
        foreach (var (name, page) in RunShots.Pages().Where(p => BoardNames.Any(b => p.Name.StartsWith(b, StringComparison.Ordinal))))
        {
            count++;
            foreach (var (w, h) in Sizes)
            {
                Mount(page, w, h);
                Assert.True(Seen.Ids(page).Length > 0, $"{name}: no board to go on");
                Seen.EverythingHasItsRoom(page, w, h, name);
            }
        }
        Assert.True(count >= 20, $"only {count} board pages");
    });

    [Fact]
    public void EveryEventRewardAndRunEndPage_IsOneBoardThatFillsTheWindow_AtThreeSizes() => Quiet(() =>
    {
        using var look = Seen.OldLook();          // the board of each page; the next test looks at the new pages
        string? folder = Environment.GetEnvironmentVariable("WIZARDSDUEL_RUN_SHOTS");
        if (folder is not null) Directory.CreateDirectory(folder);
        int count = 0;
        foreach (var (name, page) in RunShots.Pages().Where(p => BoardNames.Any(b => p.Name.StartsWith(b, StringComparison.Ordinal))))
        {
            count++;
            foreach (var (w, h) in Sizes)
            {
                if (folder is not null) PngWriter.WriteFile(Path.Combine(folder, $"{name}_{w}x{h}.png"), ChromeSheet.Render(page, w, h), w, h);
                var m = Measure(page, w, h);
                string at = $"{name} at {w}x{h}";
                Assert.True(m.Fits, $"{at}: the content needs {m.Needed:0} of {m.Room:0}, so it would be cut off");
                Assert.True(Math.Max(m.WidthShare, m.HeightShare) >= 0.88, $"{at}: the board fills only {m.WidthShare:P0} of the width and {m.HeightShare:P0} of the height");
                if (w == 1280) Assert.True(m.Scale >= 0.8, $"{at}: the board is shrunk to {m.Scale:0.00}, its words would be small");
            }
        }
        Assert.True(count >= 20, $"only {count} board pages");
    });

    [Fact]
    public void Control_AnEmptyBoardIsToldFromAFullOne() => Quiet(() =>
    {
        // CONTROL: the fill test fails for a board whose content is a small corner of it, and the fit test fails for content taller than the board.
        Element Page(Element board)
        {
            var page = new Grid();
            page.RowDefinitions.Add(new RowDefinition(new GridLength(64)));
            page.RowDefinitions.Add(new RowDefinition(GridLength.Star()));
            Grid.SetRow(board, 1);
            page.Children.Add(board);
            return page;
        }
        var small = Measure(Page(RunParts.Stage(new TextBlock { Text = "one line" }, 200, 80)), 1920, 1080);
        Assert.True(small.Scale <= RunParts.MostScale + 1e-9);
        Assert.True(Math.Max(small.WidthShare, small.HeightShare) < 0.88, "a small board must not count as filling the window");
        Assert.False(Measure(Page(RunParts.Stage(new Border { Height = 900 }, 400, 300)), 1280, 720).Fits, "content taller than its board must be reported");
        Assert.True(Measure(Page(RunParts.Stage(new Border { Height = 100 }, 400, 300)), 1280, 720).Fits);
    });

    [Fact]
    public void AWrapPanelAtAFractionalPlace_KeepsAFullLineOnOneLine() => Quiet(() =>
    {
        // Six items of 157.6 fill 945.6 exactly. A board centred in a wide window puts the panel at a fractional place (here 377.1578947368422), where the old sum of
        // absolute places ended a hair over the limit and the last item fell to a second line, over the row below (seen on the dungeon prize at 2560x1040).
        Element Row(int count, double at)
        {
            var wrap = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(at, 0, 0, 0) };
            for (int i = 0; i < count; i++) wrap.Children.Add(new Border { Width = 157.6, Height = 40 });
            return wrap;
        }
        foreach (double at in new[] { 0, 40, 377.1578947368422, 1089.157894736842 })
        {
            var six = Row(6, at);
            Mount(six, 2560, 1040);
            Assert.Single(six.VisualChildren.Select(c => Math.Round(c.RenderBounds.Y)).Distinct());
        }
        // CONTROL: a seventh item does not fit and goes to a second line (the panel still wraps).
        var seven = Row(7, 377.1578947368422);
        ((WrapPanel)seven).MaxWidth = 945.6;
        Mount(seven, 2560, 1040);
        Assert.Equal(2, seven.VisualChildren.Select(c => Math.Round(c.RenderBounds.Y)).Distinct().Count());
    });

    // ---- what each page shows ----
    [Fact]
    public void AFightPage_NamesEachEnemyWithItsLevel_AndTheTeamPageShowsYourSideToo() => Quiet(() =>
    {
        var run = RunAt(12, 0);
        var ambush = Mystery(run, o => o.Kind == MysteryKind.Ambush);
        var page = new RunEventPage(run, ambush, Pack);
        Mount(page);
        RunDuelPlan? played = null;
        page.FightWanted += (plan, _) => played = plan;
        Press(page, "EventFight");
        var foes = RunFoes.Foes(played!, Pack);
        Assert.InRange(foes.Count, 3, 4);
        var tiles = page.SeatTiles.Where(t => t.Key.StartsWith("Foe_", StringComparison.Ordinal)).OrderBy(t => t.Key).ToArray();
        Assert.Equal(foes.Count, tiles.Length);                                          // one tile for each enemy of the plan
        for (int i = 0; i < foes.Count; i++)
        {
            Assert.Contains(RunParts.NameOf(foes[i]), Words(tiles[i].Value));
            Assert.Contains(Seen.New ? $"Level {foes[i].Level}, {RunParts.TagOf(foes[i]).ToLowerInvariant()}" : $"Level {foes[i].Level}", Words(tiles[i].Value));
        }
        Assert.DoesNotContain(page.SeatTiles.Keys, k => k.StartsWith("Mate_", StringComparison.Ordinal));      // a lone player has no side to show

        // A team fight: the player and the teammates are shown beside the enemies.
        var teamPage = new RunEventPage(run, Mystery(run, o => o.Kind == MysteryKind.Team && o.TeamSize == 3), Pack);
        Mount(teamPage);
        Assert.Equal(3, teamPage.SeatTiles.Keys.Count(k => k.StartsWith("Mate_", StringComparison.Ordinal)));      // you and two teammates
        Assert.Equal(3, teamPage.SeatTiles.Keys.Count(k => k.StartsWith("Foe_", StringComparison.Ordinal)));
        Assert.Contains("You", Words(teamPage.SeatTiles["Mate_You"]));

        // CONTROL: the tiles come from the plan, so a different fight shows different enemies (not a fixed list).
        var other = new RunEventPage(run, Mystery(run, o => o.Kind == MysteryKind.Miniboss), Pack);
        Mount(other);
        Assert.Single(other.SeatTiles.Keys, k => k.StartsWith("Foe_", StringComparison.Ordinal));
        Assert.Contains(Seen.New ? "miniboss" : "Miniboss", Words(other));
    });

    [Fact]
    public void ABazaarPage_ShowsTwoRowsOfFourPiecesOfGear_AndItsSpellsInTheirOwnPlace() => Quiet(() =>
    {
        // E4b (re-pinned from "the six pieces of gear"): the bazaar sells two rows of Bazaar.GearRowSlots (4) pieces, so 8 with no pool file (the discount list is empty without file rows).
        var run = Runs.New(7, "fire", 2, Pack) with { Gold = 900 };
        var page = new RunEventPage(run, At(EventKind.Bazaar, 50), Pack);
        Mount(page);
        Assert.False(page.HasTabs);                                                      // no file: today's flat spell list, no tabs
        Assert.Equal(2 * Bazaar.GearRowSlots, page.Stock.Gear.Count);
        Assert.Equal(Bazaar.GearRowSlots, page.Stock.GearRow1.Count);
        Assert.Equal(Bazaar.GearRowSlots, page.Stock.GearRow2.Count);
        Assert.Equal(2 * Bazaar.GearRowSlots, page.GearTiles.Count);                     // the gear is on the page, not only the cards
        Assert.Equal(page.Stock.GearRow1, page.GearRows["Row1"]);                        // one row on top ...
        Assert.Equal(page.Stock.GearRow2, page.GearRows["Row2"]);                        // ... and one under it
        Assert.Empty(All<CardControl>(page));                                            // the cards have a place of their own
        foreach (string id in page.Stock.Gear) Assert.True(page.GearTiles.ContainsKey(id));
        // CONTROL: a bought piece leaves the shelf and the page (one tile fewer; no tab was ever shown).
        string bought = page.Stock.GearRow1[0];
        int copies = page.Stock.Gear.Count(g => g == bought);
        page.BuyGear(bought);
        Mount(page);
        Assert.Equal(2 * Bazaar.GearRowSlots - 1, page.GearRows.Values.Sum(r => r.Count));
        Assert.Equal(copies - 1, page.GearRows.Values.Sum(r => r.Count(g => g == bought)));
        page.ChooseBazaarTab("Cards");
        Mount(page);
        Assert.Equal(Bazaar.SpellSlots, All<CardControl>(page).Count);
        Assert.Empty(page.GearTiles);
    });

    [Fact]
    public void ACampfirePage_ShowsWhatRestAndStrengthenDo_WithTheNumbers() => Quiet(() =>
    {
        var run = RunAt(12, 0);
        var node = At(EventKind.Campfire);
        var page = new RunEventPage(run, node, Pack);
        Mount(page);
        int back = RunEvents.Rest(run, node).Run.Health - run.Health;
        long xp = RunEvents.StrengthenElites * Runs.EliteXp(node.Level);
        Assert.True(back > 0);
        Assert.Contains(page.Words(), t => t.StartsWith($"+{back} health", StringComparison.Ordinal));     // the number the engine gives, not a copy of the rule
        Assert.Contains(page.Words(), t => t.StartsWith($"+{xp} XP", StringComparison.Ordinal));
        // Strengthen promises no card per level: with a level-up reward every N levels only some levels bring one (E10-q1).
        Assert.Contains(page.Words(), t => t.Contains("a level it reaches may bring a card", StringComparison.Ordinal));
        Assert.DoesNotContain(page.Words(), t => t.Contains("any level it reaches brings a card", StringComparison.Ordinal));
        Assert.Contains(page.Words(), t => t.Contains(RunEvents.RestHeal.ToString("P0"), StringComparison.Ordinal));
        // CONTROL: a wizard at full health is told that resting changes nothing (and no health number is promised).
        var healthy = new RunEventPage(run with { Health = RunGear.MaxHealth(run) }, node, Pack);
        Mount(healthy);
        Assert.DoesNotContain(healthy.Words(), t => t.StartsWith("+", StringComparison.Ordinal) && t.Contains("health", StringComparison.Ordinal));
        Assert.Contains(healthy.Words(), t => t.StartsWith("You are not hurt", StringComparison.Ordinal));
    });

    [Fact]
    public void AChestPage_ShowsItsHiddenGearAtFirst_AndEachPieceWhenOpened() => Quiet(() =>
    {
        var run = Runs.New(7, "fire", 2, Pack);
        var page = new RunEventPage(run, At(EventKind.Treasure, 50), Pack);
        Mount(page);
        Assert.Empty(page.GearTiles);
        Assert.Equal(RunEvents.ChestGearChoices, page.Words().Count(t => t == "?"));      // a place for each piece it holds
        Press(page, "ChestOpen");
        Mount(page);
        Assert.Equal(page.Chest!.GearPicks.Count, page.GearTiles.Count);
        Assert.DoesNotContain("?", page.Words());
    });

    [Fact]
    public void ADungeonPage_ShowsTheStepsAndTheEnemiesOfTheFightYouAreIn() => Quiet(() =>
    {
        var run = RunAt(12, 0);
        var node = At(EventKind.Dungeon);
        var page = new RunEventPage(run, node, Pack);
        Mount(page);
        var fights = RunEvents.DungeonFights(run, node, Pack);
        Assert.Equal(3, page.DungeonSteps.Count);
        Assert.Equal(RunFoes.Foes(fights[0].Duel, Pack).Count, page.SeatTiles.Count);
        Assert.Contains("Dungeon: fight 1 of 3", page.Words());
        // The second fight is of elites: its page names the elite enemies of ITS plan.
        Press(page, "EventFight");
        page.FightEnded(new StepResult(run, RunOver: false, OffersReward: true));
        Mount(page);
        Assert.Contains("Dungeon: fight 2 of 3", page.Words());
        var second = RunFoes.Foes(fights[1].Duel, Pack);
        Assert.Equal(second.Count, page.SeatTiles.Count);
        for (int i = 0; i < second.Count; i++) Assert.Contains(RunParts.NameOf(second[i]), Words(page.SeatTiles[$"Foe_{i}"]));
        Assert.All(second, s => Assert.Equal("Elite", RunParts.TagOf(s)));
    });

    [Fact]
    public void AStoryPage_HasThreeChoicesAndHidesTheRewards_TheToldPageNamesTheReward() => Quiet(() =>
    {
        var run = RunAt(12, 0);
        var page = new RunEventPage(run, Mystery(run, o => o.Kind == MysteryKind.Story), Pack);
        Mount(page);
        for (int i = 0; i < 3; i++) Assert.True(Seen.New ? Seen.The(page, $"StoryChoice_{i}").Works() : page.Button($"StoryChoice_{i}") is not null);
        Assert.Null(Seen.New ? Seen.Part(page, "StoryReward") : page.RewardText);
        Assert.DoesNotContain(page.Words(), t => t.StartsWith("Reward", StringComparison.Ordinal));       // C6: a choice does not say what it gives
        page.Choose(1);
        Mount(page);
        string reward = page.TheStory!.Choices[1].Reward.Name;
        if (Seen.New) Assert.Equal($"Reward: {reward}", Seen.Said(Seen.The(page, "StoryReward")));
        else Assert.Equal(reward, page.RewardText!.Text);
    });
}
