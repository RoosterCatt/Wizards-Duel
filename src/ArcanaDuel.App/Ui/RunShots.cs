using System.Windows;
using System.Windows.Controls.Primitives;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Ui;

/// <summary>The roguelike run pages for <c>--shot</c>: a floor part way through, a bazaar, a campfire and the rest, each on a run made by Play. The gear pages (the backpack's Gear tab,
/// the deck editor with its item cards, the bazaar, a chest and a dungeon prize) are on a floor-2 run that wears the start set and carries a few more pieces in its bag.</summary>
internal static class RunShots
{
    /// <summary>[0.8.4.4, task 6.3] The gearset page: a full set, the highest one, an empty level that wears a lower set, one without any set, a player who has found nothing, the set for every school and a fire set over it.</summary>
    public static void GearSetPages(Action<string, FrameworkElement> page, string folder)
    {
        var store = new PlayerStore(System.IO.Path.Combine(folder, "gearsets"));
        var player = ShotStates.GearSetPlayer(store);
        GearSetPage At(string school, int level) => new(store, player, ShotStates.GearPack, school, level);
        page("gearsets", At("fire", 50));
        page("gearsets-high", At("fire", 180));
        page("gearsets-lower", At("fire", 100));
        page("gearsets-no-set", At("ice", 10));
        page("gearsets-nothing-found", new GearSetPage(store, store.SignIn("Ben", out _), ShotStates.GearPack, "fire", 50));
        var other = new PlayerStore(System.IO.Path.Combine(folder, "gearsets-every"));
        var every = ShotStates.GearSetPlayerEvery(other);
        page("gearsets-every", new GearSetPage(other, every, ShotStates.GearPack, GearSets.Every, 50));
        page("gearsets-every-filled", new GearSetPage(other, every, ShotStates.GearPack, "fire", 50));
    }

    public static void Pages(Action<string, FrameworkElement> page)
    {
        var pack = RunPools.FromBytes(SampleContent.DefaultRoguePoolBytes)!.Value.RunPack;          // what a run is played with: the gear of both kinds
        var fresh = Runs.New(7, "fire", 1, pack);

        // Four steps up the first floor, taking the first open place each time: a road behind, a road ahead.
        var mid = fresh;
        for (int i = 0; i < 4; i++) mid = RunEvents.Finished(mid, Runs.NextNodes(mid)[0]);
        var cards = pack.Spells.Where(s => s.GoesInDecks && s.Level is >= 1 and <= 12 && s.SchoolId == "fire").Take(7).ToArray();
        mid = Runs.WithCards(mid with { Level = 12, Health = WizardLevels.Exact("fire", 12).Health - 140, Mana = 21, Gold = 185, Bottles = 3, FullBottles = 2 }, cards);

        page("run-start", new RunStartPage(2, "fire"));
        page("run-start-new-player", new RunStartPage(0, null));
        page("run-start-upgrades", new RunStartPage(1, "fire", points: 235, stashGold: 340).With(p => { p.ChooseFloor(1); p.Want(new RunUpgrades(Gear: true, Cards: true, Gold: 75)); }));
        page("run-start-gear", new StartGearPage(fresh, RunBank.GearPieces(fresh, pack), pack));
        page("run-map-start", new RunMapPage(fresh, PlaySpeed.Normal));
        page("run-map", new RunMapPage(mid, PlaySpeed.Normal));
        // The view follows the player: part way up the floor (8 steps), and next to the boss (14 steps: the boss row and the road to it in view).
        Run Climbed(int steps)
        {
            var run = fresh;
            for (int i = 0; i < steps; i++) run = RunEvents.Finished(run, Runs.NextNodes(run)[0]);
            return mid with { At = run.At, Done = run.Done };
        }
        page("run-map-mid", new RunMapPage(Climbed(8), PlaySpeed.Normal));
        page("run-map-boss", new RunMapPage(Climbed(14), PlaySpeed.Normal));
        page("run-map-backpack-gear-empty", new RunMapPage(mid, PlaySpeed.Normal, pack).With(m => m.OpenBackpack(BackpackPopup.Tab.Gear)));

        // Gear: a level-50 fire wizard in the floor-2 start set, with a school hat and wand of crowns, a school robe and a universal ring in the bag.
        var geared = Runs.New(7, "fire", 2, pack);
        Gear First(string slot, bool school, int level) => pack.Gear.First(g => RunGear.IsReal(g) && g.Slot == slot && g.Level == level && g.SchoolOnly == school && RunGear.FitsSchool(g, "fire"));
        var bag = new[] { pack.GearById("custom.gear.fire-hat-c-l50"), First("robe", true, 50), pack.GearById("custom.gear.fire-wand-c-l50"), First("ring", false, 45) };
        geared = geared with { GearBag = bag.Select(g => g.Id).ToArray(), Gold = 240 };
        page("run-map-backpack-gear", new RunMapPage(geared, PlaySpeed.Normal, pack).With(m => { m.OpenBackpack(BackpackPopup.Tab.Gear); m.Popup!.Select(bag[2].Id); }));
        page("run-map-backpack-gear-hat", new RunMapPage(geared, PlaySpeed.Normal, pack).With(m => { m.OpenBackpack(BackpackPopup.Tab.Gear); m.Popup!.Select(bag[0].Id); }));
        page("run-gear-figures", GearFigures());
        page("run-gear-kinds", GearKinds(pack));
        page("run-gear-compare", GearCompare(pack));
        var deck = geared.Deck ?? DeckRules.Ready(pack, "fire", DuelFormat.PvE, geared.Level).First();
        page("run-deck-editor-gear", new DeckEditor(pack, deck, geared.Level, Runs.DeckPool(geared, deck), _ => { }, schoolLocked: true,
            gear: new DeckGear(() => RunGear.Limits(geared, pack), () => RunGear.ItemCardSources(geared, pack), (_, _) => { })));
        page("run-map-backpack-stats", new RunMapPage(geared, PlaySpeed.Normal, pack).With(m => m.OpenBackpack(BackpackPopup.Tab.Stats)));
        page("run-map-backpack-deck", new RunMapPage(mid, PlaySpeed.Normal).With(m => m.OpenBackpack(BackpackPopup.Tab.Deck)));
        page("run-map-backpack-deck-empty", new RunMapPage(Runs.ClearDeck(geared, pack), PlaySpeed.Normal, pack).With(m => m.OpenBackpack(BackpackPopup.Tab.Deck)));      // P1 note 5: Clear dimmed, the empty-deck words
        page("run-map-backpack-settings", new RunMapPage(mid, PlaySpeed.Normal).With(m => m.OpenBackpack(BackpackPopup.Tab.Settings)));
        page("run-map-backpack-save", new RunMapPage(mid, PlaySpeed.Normal).With(m => m.OpenBackpack(BackpackPopup.Tab.Save)));

        MapNode At(EventKind kind) => new(40, 5, 2, kind, mid.Level, Array.Empty<int>());
        page("run-event-bazaar", new RunEventPage(mid, At(EventKind.Bazaar), pack, stash: true).With(p => p.PutInStash(50)));
        page("run-event-campfire", new RunEventPage(mid, At(EventKind.Campfire), pack));
        page("run-event-chest", new RunEventPage(mid, At(EventKind.Treasure), pack));
        MapNode AtLevel50(EventKind kind) => At(kind) with { Level = geared.Level };       // the gear run's own level, so its pieces are level 50 ones
        page("run-event-bazaar-gear", new RunEventPage(geared, AtLevel50(EventKind.Bazaar), pack, stash: true));
        foreach (var place in new[] { "Cards", "Potions", "Stash" }) page($"run-event-bazaar-{place.ToLowerInvariant()}", new RunEventPage(mid, At(EventKind.Bazaar), pack, stash: true).With(p => p.ChooseBazaarTab(place)));
        // Task 7.1: the four tabs of the sell list, a card in all three piles, and a tab with nothing in it.
        var sells = RogueShots.Selling(geared, pack);
        foreach (var tab in SellList.Tabs) page($"run-event-bazaar-sell-{tab.ToString().ToLowerInvariant()}", new RunEventPage(sells, AtLevel50(EventKind.Bazaar), pack).With(p => p.ChooseSellTab(tab)));
        page("run-event-bazaar-sell-empty", new RunEventPage(geared with { Deck = geared.Deck! with { SideCards = Array.Empty<DeckCard>() } }, AtLevel50(EventKind.Bazaar), pack, stash: true).With(p => p.ChooseSellTab(SellTab.Treasure)));
        MapNode ChestOfBothKinds() => Enumerable.Range(40, 400).Select(i => AtLevel50(EventKind.Treasure) with { Id = i }).First(n => RunGear.ChestPieces(geared, n, pack).Select(id => pack.GearById(id).Tier).Distinct().Count() == 2);
        var opened = new RunEventPage(geared, ChestOfBothKinds(), pack);
        Click(opened, "ChestOpen");
        page("run-event-chest-open", opened);
        var plain = geared with { GearBag = Array.Empty<string>() };
        RunEventPage ClearedDungeon()
        {
            var cleared = new RunEventPage(plain, AtLevel50(EventKind.Dungeon), pack);
            for (int fight = 0; fight < 3; fight++)
            {
                Click(cleared, "EventFight");
                cleared.FightEnded(new StepResult(plain, RunOver: false, OffersReward: true));
            }
            return cleared;
        }
        page("run-event-dungeon-prize", ClearedDungeon());
        // The same prize with a kind of pack chosen (a fire wizard takes an Ice pack: the cards of another school) and one piece of gear taken.
        var chosen = ClearedDungeon();
        chosen.ChoosePack("ice");
        chosen.TakeDungeonGear(0, chosen.Prize!.GearPicks[0][0]);
        page("run-event-dungeon-prize-picked", chosen);
        page("run-event-mystery", new RunEventPage(mid, At(EventKind.Mystery), pack));
        MapNode StoryAt() => Enumerable.Range(41, 400).Select(i => At(EventKind.Mystery) with { Id = i }).First(n => Mystery.Roll(mid, n).Kind == MysteryKind.Story);
        page("run-event-story", new RunEventPage(mid, StoryAt(), pack));
        var told = new RunEventPage(mid, StoryAt(), pack);
        told.Choose(1);
        page("run-event-story-told", told);
        page("run-event-dungeon", new RunEventPage(mid, At(EventKind.Dungeon), pack));
        // Every kind of fight a question mark can be, a dungeon part way through, and the same pages on the wizard of the gear run.
        MapNode MysteryOf(Func<MysteryOutcome, bool> kind) => Enumerable.Range(41, 800).Select(i => At(EventKind.Mystery) with { Id = i }).First(n => kind(Mystery.Roll(mid, n)));
        page("run-event-mystery-ambush", new RunEventPage(mid, MysteryOf(o => o.Kind == MysteryKind.Ambush), pack));
        page("run-event-mystery-team", new RunEventPage(mid, MysteryOf(o => o.Kind == MysteryKind.Team && o.TeamSize == 3), pack));
        var (teamRun, teamNode) = ShotStates.FourAgainstFour(pack).First();
        page("run-event-mystery-team4", new RunEventPage(teamRun, teamNode, pack));
        page("run-event-mystery-pvp", new RunEventPage(mid, MysteryOf(o => o.Kind == MysteryKind.PvP), pack));
        page("run-event-mystery-miniboss", new RunEventPage(mid, MysteryOf(o => o.Kind == MysteryKind.Miniboss), pack));
        var inDungeon = new RunEventPage(mid, At(EventKind.Dungeon), pack);
        Click(inDungeon, "EventFight");
        inDungeon.FightEnded(new StepResult(mid, RunOver: false, OffersReward: true));
        page("run-event-dungeon-elite", inDungeon);

        var pick = new RewardOffer(false, cards.Take(3).ToArray(), null);
        page("run-reward-pick", new RewardPickPage(pick, mid.Level, mid, drink: () => { }));
        page("run-reward-level", new RewardPickPage(new RewardOffer(false, cards.Skip(3).Take(3).ToArray(), 12), mid.Level, mid, drink: () => { }));
        page("run-reward-pack", new RewardPickPage(new RewardOffer(true, cards.Take(5).ToArray(), null), mid.Level, mid));
        var (packRun, packOffer) = ShotStates.SurprisePack(pack);
        var kindPage = new RewardPickPage(packOffer, packRun.Level, packRun, pack);
        kindPage.ChoosePackKind(packOffer.PackChoices!.First(o => !o.IsUniversal && !o.IsSchool).Kind);
        page("run-reward-pack-kind", kindPage);
        var (storyRun, storyOffer) = ShotStates.StoryPack(pack);
        var storyPage = new RewardPickPage(storyOffer, storyRun.Level, storyRun, pack);
        storyPage.ChoosePackKind("ice");
        page("run-reward-pack-story", storyPage);
        page("run-deck-editor-new", new DeckEditor(pack, ShotStates.CreatureDeck(pack), 180, pack.Spells.Where(s => s is { GoesInDecks: true, ItemOnly: false }).ToDictionary(s => s.Id, _ => 1), _ => { },
            newCards: pack.Spells.Select(s => s.Id).ToArray()));
        page("run-reward-none", new RewardPickPage(new RewardOffer(false, Array.Empty<ArcanaDuel.Core.Spell>(), null), mid.Level, mid));
        page("run-over", new RunOverPage(mid, cleared: false, floorsCleared: 1));
        page("run-over-paid", new RunOverPage(mid with { Score = new PlayerScore(Fights: 9), Stashed = 150 }, cleared: false, floorsCleared: 1,
            new Player("Tester", default, Array.Empty<DuelRecord>()) { RunPoints = 180, StashGold = 490 }));
        page("run-floor-cleared", new RunOverPage(Cleared(mid), cleared: true, floorsCleared: 1, next: Runs.NextFloor(Cleared(mid))));
    }

    /// <summary>This run with its floor's boss beaten.</summary>
    private static Run Cleared(Run run) => run with { Level = 58, Score = new PlayerScore(Fights: 14, Bosses: 1), Done = run.Map.Nodes.Select(n => n.Id).ToArray() };

    /// <summary>The four kinds of gear beside each other: the tile with a button, the popup and the picture of one piece. Nothing is rare or legendary yet, so those two are made up here.</summary>
    private static FrameworkElement GearKinds(ContentPack pack)
    {
        var row = new UniformGrid { Rows = 1, Background = Sketch.Felt, VerticalAlignment = VerticalAlignment.Center };
        foreach (var tier in Enum.GetValues<GearTier>())
        {
            var piece = pack.GearById("custom.gear.fire-hat-c-l50") with { Tier = tier };
            var stack = new System.Windows.Controls.StackPanel { VerticalAlignment = VerticalAlignment.Center };
            stack.Children.Add(RunParts.GearTile(piece, pack, PageParts.Button($"Buy {RunGear.Price(piece)}", $"Kind_{tier}", () => { }), lines: 1, width: 205));
            stack.Children.Add(RunParts.GearTipCard(piece, pack, double.PositiveInfinity));
            foreach (double width in new[] { 45.0, 32 }) stack.Children.Add(RunParts.GearIcon(piece, width).With(i => i.Margin = new Thickness(0, 10, 0, 0)));
            row.Children.Add(stack);
        }
        return row;
    }

    /// <summary>A deck and a hat as their popups show them: resting on the piece, and with Shift held beside the worn one.</summary>
    private static FrameworkElement GearCompare(ContentPack pack)
    {
        var all = new System.Windows.Controls.StackPanel { Background = Sketch.Felt };
        foreach (var (piece, worn) in ComparedGear)
        {
            var row = new System.Windows.Controls.StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = new Thickness(20, 10, 0, 0) };
            foreach (bool shift in new[] { false, true })
            {
                RunParts.ShiftDown = () => shift;
                try { row.Children.Add(RunParts.GearTipCard(pack.GearById(piece), pack, 340, pack.GearById(worn)).With(c => (c.Margin, c.VerticalAlignment) = (new Thickness(0, 0, 60, 0), VerticalAlignment.Top))); }
                finally { RunParts.ShiftDown = null; }
            }
            all.Children.Add(row);
        }
        return all;
    }

    internal static readonly (string Piece, string Worn)[] ComparedGear = { ("custom.gear.fire-hat-c-l50", "gear.grand-cinder-helm"), ("custom.gear.fire-deck-d-l50", "custom.gear.fire-deck-d-l30") };

    /// <summary>Every school's wizard in the hat, robe, boots and wand of its own school's gear, and one in the plain universal set, in a row (the looks of the gear data).</summary>
    private static FrameworkElement GearFigures()
    {
        var row = new UniformGrid { Rows = 1, Background = Sketch.Felt, VerticalAlignment = VerticalAlignment.Center };
        foreach (string look in new[] { "fire", "ice", "storm", "myth", "life", "death", "balance", "universal" })
        {
            string school = look == "universal" ? "fire" : look;
            var figure = new WizardFigure { Width = 150, Height = 240, HorizontalAlignment = HorizontalAlignment.Center };
            figure.Set(school, ArcanaDuel.App.Logic.Palette.SchoolColour(school), Facing.Away, Pose.Stand);
            figure.Wearing = new[] { "hat", "robe", "boots", "wand" }.Select(slot => $"gear.{slot}.{look}").ToArray();
            var stack = new System.Windows.Controls.StackPanel { VerticalAlignment = VerticalAlignment.Center };
            stack.Children.Add(figure);
            stack.Children.Add(PageParts.Text(look == "universal" ? "Plain set" : ArcanaDuel.App.Logic.Palette.SchoolName(school), 18, ArcanaDuel.App.Logic.Palette.Paper, bold: true)
                .With(t => t.HorizontalAlignment = HorizontalAlignment.Center));
            row.Children.Add(stack);
        }
        return row;
    }

    /// <summary>Presses the button of a page by its automation id (the page's own handler runs, as a click would).</summary>
    private static void Click(FrameworkElement page, string id)
    {
        ButtonBase? Find(object node) => node switch
        {
            ButtonBase b when System.Windows.Automation.AutomationProperties.GetAutomationId(b) == id => b,
            DependencyObject d => LogicalTreeHelper.GetChildren(d).OfType<object>().Select(Find).FirstOrDefault(x => x is not null),
            _ => null,
        };
        (Find(page) ?? throw new InvalidOperationException($"No button {id}.")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }
}
