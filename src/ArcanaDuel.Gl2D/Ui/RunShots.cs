using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;
using ArcanaDuel.Render.Windowing;
using RogueRun = ArcanaDuel.Play.Roguelike.Run;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>The roguelike run pages for <c>--shot</c>: a floor part way through, a bazaar, a campfire and the rest, each on a run made by Play. The same names and states as the WPF <c>RunShots</c>.
/// The gear pages (the backpack's Gear tab, the deck editor with its item cards, the bazaar, a chest and a dungeon prize) are on a floor-2 run that wears the start set and carries a few more
/// pieces in its bag.</summary>
internal static class RunShots
{
    /// <summary>[0.8.4.4, task 6.3] The gearset page: a full set, the highest one, an empty level that wears a lower set, one without any set, a player who has found nothing, the set for every school and a fire set over it.</summary>
    public static IEnumerable<(string Name, Element Page)> GearSetPages(string folder)
    {
        var store = new PlayerStore(System.IO.Path.Combine(folder, "gearsets"));
        var player = ShotStates.GearSetPlayer(store);
        GearSetPage At(string school, int level) => new(store, player, ShotStates.GearPack, school, level);
        yield return ("gearsets", At("fire", 50));
        yield return ("gearsets-high", At("fire", 180));
        yield return ("gearsets-lower", At("fire", 100));
        yield return ("gearsets-no-set", At("ice", 10));
        yield return ("gearsets-nothing-found", new GearSetPage(store, store.SignIn("Ben", out _), ShotStates.GearPack, "fire", 50));
        var other = new PlayerStore(System.IO.Path.Combine(folder, "gearsets-every"));
        var every = ShotStates.GearSetPlayerEvery(other);
        yield return ("gearsets-every", new GearSetPage(other, every, ShotStates.GearPack, GearSets.Every, 50));
        yield return ("gearsets-every-filled", new GearSetPage(other, every, ShotStates.GearPack, "fire", 50));
    }

    public static IEnumerable<(string Name, Element Page)> Pages()
    {
        var pack = RunPools.FromBytes(SampleContent.DefaultRoguePoolBytes)!.Value.RunPack;          // what a run is played with: the gear of both kinds
        var fresh = Runs.New(7, "fire", 1, pack);

        // Four steps up the first floor, taking the first open place each time: a road behind, a road ahead.
        var mid = fresh;
        for (int i = 0; i < 4; i++) mid = RunEvents.Finished(mid, Runs.NextNodes(mid)[0]);
        var cards = pack.Spells.Where(s => s.GoesInDecks && s.Level is >= 1 and <= 12 && s.SchoolId == "fire").Take(7).ToArray();
        mid = Runs.WithCards(mid with { Level = 12, Health = WizardLevels.Exact("fire", 12).Health - 140, Mana = 21, Gold = 185, Bottles = 3, FullBottles = 2 }, cards);

        yield return ("run-start", new RunStartPage(2, "fire"));
        yield return ("run-start-new-player", new RunStartPage(0, null));
        var buying = new RunStartPage(1, "fire", points: 235, stashGold: 340);
        buying.ChooseFloor(1);
        buying.Want(new RunUpgrades(Gear: true, Cards: true, Gold: 75));
        yield return ("run-start-upgrades", buying);
        yield return ("run-start-gear", new StartGearPage(fresh, RunBank.GearPieces(fresh, pack), pack));
        yield return ("run-map-start", new RunMapPage(fresh, PlaySpeed.Normal));
        yield return ("run-map", new RunMapPage(mid, PlaySpeed.Normal));
        // The view follows the player: part way up the floor (8 steps), and next to the boss (14 steps: the boss row and the road to it in view).
        RogueRun Climbed(int steps)
        {
            var run = fresh;
            for (int i = 0; i < steps; i++) run = RunEvents.Finished(run, Runs.NextNodes(run)[0]);
            return mid with { At = run.At, Done = run.Done };
        }
        yield return ("run-map-mid", new RunMapPage(Climbed(8), PlaySpeed.Normal));
        yield return ("run-map-boss", new RunMapPage(Climbed(14), PlaySpeed.Normal));
        // Gear: a level-50 fire wizard in the floor-2 start set, with a school hat and wand of crowns, a school robe and a universal ring in the bag.
        var geared = Runs.New(7, "fire", 2, pack);
        Gear First(string slot, bool school, int level) => pack.Gear.First(g => RunGear.IsReal(g) && g.Slot == slot && g.Level == level && g.SchoolOnly == school && RunGear.FitsSchool(g, "fire"));
        var bag = new[] { pack.GearById("custom.gear.fire-hat-c-l50"), First("robe", true, 50), pack.GearById("custom.gear.fire-wand-c-l50"), First("ring", false, 45) };
        geared = geared with { GearBag = bag.Select(g => g.Id).ToArray(), Gold = 240 };
        foreach (var (name, tab) in new[] { ("gear-empty", BackpackPopup.Tab.Gear), ("gear", BackpackPopup.Tab.Gear), ("gear-hat", BackpackPopup.Tab.Gear), ("stats", BackpackPopup.Tab.Stats), ("deck", BackpackPopup.Tab.Deck), ("settings", BackpackPopup.Tab.Settings), ("save", BackpackPopup.Tab.Save) })
        {
            var map = new RunMapPage(name == "gear" || name == "gear-hat" || name == "stats" ? geared : mid, PlaySpeed.Normal, pack);
            map.OpenBackpack(tab);
            if (name == "gear") map.Popup!.Select(bag[2].Id);
            if (name == "gear-hat") map.Popup!.Select(bag[0].Id);
            yield return ($"run-map-backpack-{name}", map);
            if (name == "deck")          // P1 note 5: the Deck tab of a run whose deck was cleared: Clear dimmed, the empty-deck words
            {
                var emptied = new RunMapPage(Runs.ClearDeck(geared, pack), PlaySpeed.Normal, pack);
                emptied.OpenBackpack(BackpackPopup.Tab.Deck);
                yield return ("run-map-backpack-deck-empty", emptied);
            }
            if (name == "gear-hat")
            {
                yield return ("run-gear-figures", GearFigures());
                yield return ("run-gear-kinds", GearKinds(pack));
                yield return ("run-gear-compare", GearCompare(pack));
                var deck = geared.Deck ?? DeckRules.Ready(pack, "fire", DuelFormat.PvE, geared.Level).First();
                yield return ("run-deck-editor-gear", new DeckEditor(pack, deck, geared.Level, Runs.DeckPool(geared, deck), _ => { }, schoolLocked: true,
                    gear: new DeckGear(() => RunGear.Limits(geared, pack), () => RunGear.ItemCardSources(geared, pack), (_, _) => { })));
            }
        }

        MapNode At(EventKind kind) => new(40, 5, 2, kind, mid.Level, Array.Empty<int>());
        var stashing = new RunEventPage(mid, At(EventKind.Bazaar), pack, stash: true);
        stashing.PutInStash(50);
        yield return ("run-event-bazaar", stashing);
        yield return ("run-event-campfire", new RunEventPage(mid, At(EventKind.Campfire), pack));
        yield return ("run-event-chest", new RunEventPage(mid, At(EventKind.Treasure), pack));
        MapNode AtLevel50(EventKind kind) => At(kind) with { Level = geared.Level };       // the gear run's own level, so its pieces are level 50 ones
        yield return ("run-event-bazaar-gear", new RunEventPage(geared, AtLevel50(EventKind.Bazaar), pack, stash: true));
        foreach (var place in new[] { "Cards", "Potions", "Stash" })
        {
            var shop = new RunEventPage(mid, At(EventKind.Bazaar), pack, stash: true);
            shop.ChooseBazaarTab(place);
            yield return ($"run-event-bazaar-{place.ToLowerInvariant()}", shop);
        }
        // Task 7.1: the four tabs of the sell list, a card in all three piles, and a tab with nothing in it.
        var sells = RogueShots.Selling(geared, pack);
        foreach (var tab in SellList.Tabs)
        {
            var open = new RunEventPage(sells, AtLevel50(EventKind.Bazaar), pack);
            open.ChooseSellTab(tab);
            yield return ($"run-event-bazaar-sell-{tab.ToString().ToLowerInvariant()}", open);
        }
        var empty = new RunEventPage(geared with { Deck = geared.Deck! with { SideCards = Array.Empty<DeckCard>() } }, AtLevel50(EventKind.Bazaar), pack, stash: true);
        empty.ChooseSellTab(SellTab.Treasure);
        yield return ("run-event-bazaar-sell-empty", empty);
        MapNode ChestOfBothKinds() => Enumerable.Range(40, 400).Select(i => AtLevel50(EventKind.Treasure) with { Id = i }).First(n => RunGear.ChestPieces(geared, n, pack).Select(id => pack.GearById(id).Tier).Distinct().Count() == 2);
        var opened = new RunEventPage(geared, ChestOfBothKinds(), pack);
        Press(opened.Button("ChestOpen"));
        yield return ("run-event-chest-open", opened);
        var plain = geared with { GearBag = Array.Empty<string>() };
        RunEventPage ClearedDungeon()
        {
            var cleared = new RunEventPage(plain, AtLevel50(EventKind.Dungeon), pack);
            for (int fight = 0; fight < 3; fight++)
            {
                Press(cleared.Button("EventFight"));
                cleared.FightEnded(new StepResult(plain, RunOver: false, OffersReward: true));
            }
            return cleared;
        }
        yield return ("run-event-dungeon-prize", ClearedDungeon());
        // The same prize with a kind of pack chosen (a fire wizard takes an Ice pack: the cards of another school) and one piece of gear taken.
        var chosen = ClearedDungeon();
        chosen.ChoosePack("ice");
        chosen.TakeDungeonGear(0, chosen.Prize!.GearPicks[0][0]);
        yield return ("run-event-dungeon-prize-picked", chosen);
        yield return ("run-event-mystery", new RunEventPage(mid, At(EventKind.Mystery), pack));
        MapNode StoryAt() => Enumerable.Range(41, 400).Select(i => At(EventKind.Mystery) with { Id = i }).First(n => Mystery.Roll(mid, n).Kind == MysteryKind.Story);
        yield return ("run-event-story", new RunEventPage(mid, StoryAt(), pack));
        var told = new RunEventPage(mid, StoryAt(), pack);
        told.Choose(1);
        yield return ("run-event-story-told", told);
        yield return ("run-event-dungeon", new RunEventPage(mid, At(EventKind.Dungeon), pack));
        // Every kind of fight a question mark can be, a dungeon part way through (the same states as the WPF set).
        MapNode MysteryOf(Func<MysteryOutcome, bool> kind) => Enumerable.Range(41, 800).Select(i => At(EventKind.Mystery) with { Id = i }).First(n => kind(Mystery.Roll(mid, n)));
        yield return ("run-event-mystery-ambush", new RunEventPage(mid, MysteryOf(o => o.Kind == MysteryKind.Ambush), pack));
        yield return ("run-event-mystery-team", new RunEventPage(mid, MysteryOf(o => o.Kind == MysteryKind.Team && o.TeamSize == 3), pack));
        var (teamRun, teamNode) = ShotStates.FourAgainstFour(pack).First();
        yield return ("run-event-mystery-team4", new RunEventPage(teamRun, teamNode, pack));
        yield return ("run-event-mystery-pvp", new RunEventPage(mid, MysteryOf(o => o.Kind == MysteryKind.PvP), pack));
        yield return ("run-event-mystery-miniboss", new RunEventPage(mid, MysteryOf(o => o.Kind == MysteryKind.Miniboss), pack));
        var inDungeon = new RunEventPage(mid, At(EventKind.Dungeon), pack);
        Press(inDungeon.Button("EventFight"));
        inDungeon.FightEnded(new StepResult(mid, RunOver: false, OffersReward: true));
        yield return ("run-event-dungeon-elite", inDungeon);

        yield return ("run-reward-pick", new RewardPickPage(new RewardOffer(false, cards.Take(3).ToArray(), null), mid.Level, mid, drink: () => { }));
        yield return ("run-reward-level", new RewardPickPage(new RewardOffer(false, cards.Skip(3).Take(3).ToArray(), 12), mid.Level, mid, drink: () => { }));
        yield return ("run-reward-pack", new RewardPickPage(new RewardOffer(true, cards.Take(5).ToArray(), null), mid.Level, mid));
        var (packRun, packOffer) = ShotStates.SurprisePack(pack);
        var kindPage = new RewardPickPage(packOffer, packRun.Level, packRun, pack);
        kindPage.ChoosePackKind(packOffer.PackChoices!.First(o => !o.IsUniversal && !o.IsSchool).Kind);
        yield return ("run-reward-pack-kind", kindPage);
        var (storyRun, storyOffer) = ShotStates.StoryPack(pack);
        var storyPage = new RewardPickPage(storyOffer, storyRun.Level, storyRun, pack);
        storyPage.ChoosePackKind("ice");
        yield return ("run-reward-pack-story", storyPage);
        yield return ("run-deck-editor-new", new DeckEditor(pack, ShotStates.CreatureDeck(pack), 180, pack.Spells.Where(s => s is { GoesInDecks: true, ItemOnly: false }).ToDictionary(s => s.Id, _ => 1), _ => { },
            newCards: pack.Spells.Select(s => s.Id).ToArray()));
        yield return ("run-reward-none", new RewardPickPage(new RewardOffer(false, Array.Empty<Spell>(), null), mid.Level, mid));
        yield return ("run-over", new RunOverPage(mid, cleared: false, floorsCleared: 1));
        yield return ("run-over-paid", new RunOverPage(mid with { Score = new PlayerScore(Fights: 9), Stashed = 150 }, cleared: false, floorsCleared: 1,
            new Player("Tester", default, Array.Empty<DuelRecord>()) { RunPoints = 180, StashGold = 490 }));
        yield return ("run-floor-cleared", new RunOverPage(Cleared(mid), cleared: true, floorsCleared: 1, next: Runs.NextFloor(Cleared(mid))));
    }

    /// <summary>This run with its floor's boss beaten.</summary>
    private static ArcanaDuel.Play.Roguelike.Run Cleared(ArcanaDuel.Play.Roguelike.Run run) => run with { Level = 58, Score = new PlayerScore(Fights: 14, Bosses: 1), Done = run.Map.Nodes.Select(n => n.Id).ToArray() };

    /// <summary>A deck and a hat as their popups show them: resting on the piece, and with Shift held beside the worn one.</summary>
    private static Element GearCompare(ContentPack pack)
    {
        var all = new StackPanel { Background = Sketch.Felt };
        foreach (var (piece, worn) in new[] { ("custom.gear.fire-hat-c-l50", "gear.grand-cinder-helm"), ("custom.gear.fire-deck-d-l50", "custom.gear.fire-deck-d-l30") })
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(20, 10, 0, 0) };
            foreach (bool shift in new[] { false, true })
            {
                var card = RunParts.GearTipCard(pack.GearById(piece), pack, 340, pack.GearById(worn), shift);
                (card.Margin, card.VerticalAlignment) = (new Thickness(0, 0, 60, 0), VerticalAlignment.Top);
                row.Children.Add(card);
            }
            all.Children.Add(row);
        }
        return all;
    }

    /// <summary>The four kinds of gear beside each other: the tile with a button, the popup and the picture of one piece. Nothing is rare or legendary yet, so those two are made up here.</summary>
    private static Element GearKinds(ContentPack pack)
    {
        var row = new Grid { Background = Sketch.Felt, VerticalAlignment = VerticalAlignment.Center };
        row.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        foreach (var tier in Enum.GetValues<GearTier>())
        {
            row.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star()));
            var piece = pack.GearById("custom.gear.fire-hat-c-l50") with { Tier = tier };
            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            stack.Children.Add(RunParts.GearTile(piece, pack, PageParts.Button($"Buy {RunGear.Price(piece)}", () => { }), lines: 1, width: 205));
            stack.Children.Add(RunParts.GearTipCard(piece, pack, double.PositiveInfinity));
            foreach (double width in new[] { 45.0, 32 })
            {
                var icon = RunParts.GearIcon(piece, width);
                icon.Margin = new Thickness(0, 10, 0, 0);
                stack.Children.Add(icon);
            }
            Grid.SetColumn(stack, (int)tier);
            row.Children.Add(stack);
        }
        return row;
    }

    /// <summary>Every school's wizard in the hat, robe, boots and wand of its own school's gear, and one in the plain universal set, in a row (the looks of the gear data).</summary>
    private static Element GearFigures()
    {
        var row = new Grid { Background = Sketch.Felt, VerticalAlignment = VerticalAlignment.Center };
        row.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        var looks = new[] { "fire", "ice", "storm", "myth", "life", "death", "balance", "universal" };
        for (int i = 0; i < looks.Length; i++)
        {
            string look = looks[i], school = look == "universal" ? "fire" : look;
            row.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star()));
            var figure = new WizardFigure { Width = 150, Height = 240, HorizontalAlignment = HorizontalAlignment.Center };
            figure.Set(school, Palette.SchoolColour(school), Facing.Away, Pose.Stand);
            figure.Wearing = new[] { "hat", "robe", "boots", "wand" }.Select(slot => $"gear.{slot}.{look}").ToArray();
            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            stack.Children.Add(figure);
            var label = PageParts.Text(look == "universal" ? "Plain set" : Palette.SchoolName(school), 18, Palette.Paper, bold: true);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            stack.Children.Add(label);
            Grid.SetColumn(stack, i);
            row.Children.Add(stack);
        }
        return row;
    }

    /// <summary>Presses a board of a page (its own handler runs, as a click would: a board answers Enter as it answers a click).</summary>
    private static void Press(ActionButton? button)
    {
        if (button is null) throw new InvalidOperationException("No such board on the page.");
        button.OnKeyDown(new KeyEventArgs(Key.Enter));
    }
}
