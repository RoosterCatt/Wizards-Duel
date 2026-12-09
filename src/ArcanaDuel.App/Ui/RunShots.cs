using System.Windows;
using ArcanaDuel.Content;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Ui;

/// <summary>The roguelike run pages for <c>--shot</c>: a floor part way through, a bazaar, a campfire and the rest, each on a run made by Play.</summary>
internal static class RunShots
{
    public static void Pages(Action<string, FrameworkElement> page)
    {
        var pack = SampleContent.StarterPack;
        var fresh = Runs.New(7, "fire", 1, pack);

        // Four steps up the first floor, taking the first open place each time: a road behind, a road ahead.
        var mid = fresh;
        for (int i = 0; i < 4; i++) mid = RunEvents.Finished(mid, Runs.NextNodes(mid)[0]);
        var cards = pack.Spells.Where(s => s.GoesInDecks && s.Level is >= 1 and <= 12 && s.SchoolId == "fire").Take(7).ToArray();
        mid = Runs.WithCards(mid with { Level = 12, Health = WizardLevels.Exact("fire", 12).Health - 140, Gold = 185 }, cards);

        page("run-start", new RunStartPage(2, "fire"));
        page("run-start-new-player", new RunStartPage(0, null));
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
        page("run-map-backpack-gear", new RunMapPage(mid, PlaySpeed.Normal).With(m => m.OpenBackpack(BackpackPopup.Tab.Gear)));
        page("run-map-backpack-deck", new RunMapPage(mid, PlaySpeed.Normal).With(m => m.OpenBackpack(BackpackPopup.Tab.Deck)));
        page("run-map-backpack-settings", new RunMapPage(mid, PlaySpeed.Normal).With(m => m.OpenBackpack(BackpackPopup.Tab.Settings)));
        page("run-map-backpack-save", new RunMapPage(mid, PlaySpeed.Normal).With(m => m.OpenBackpack(BackpackPopup.Tab.Save)));

        MapNode At(EventKind kind) => new(40, 5, 2, kind, mid.Level, Array.Empty<int>());
        page("run-event-bazaar", new RunEventPage(mid, At(EventKind.Bazaar), pack));
        page("run-event-campfire", new RunEventPage(mid, At(EventKind.Campfire), pack));
        page("run-event-chest", new RunEventPage(mid, At(EventKind.Treasure), pack));
        page("run-event-mystery", new RunEventPage(mid, At(EventKind.Mystery), pack));
        MapNode StoryAt() => Enumerable.Range(41, 400).Select(i => At(EventKind.Mystery) with { Id = i }).First(n => Mystery.Roll(mid, n).Kind == MysteryKind.Story);
        page("run-event-story", new RunEventPage(mid, StoryAt(), pack));
        var told = new RunEventPage(mid, StoryAt(), pack);
        told.Choose(1);
        page("run-event-story-told", told);
        page("run-event-dungeon", new RunEventPage(mid, At(EventKind.Dungeon), pack));

        var pick = new RewardOffer(false, cards.Take(3).ToArray(), null);
        page("run-reward-pick", new RewardPickPage(pick, mid.Level));
        page("run-reward-level", new RewardPickPage(new RewardOffer(false, cards.Skip(3).Take(3).ToArray(), 12), mid.Level));
        page("run-reward-pack", new RewardPickPage(new RewardOffer(true, cards.Take(5).ToArray(), null), mid.Level));
        page("run-reward-none", new RewardPickPage(new RewardOffer(false, Array.Empty<ArcanaDuel.Core.Spell>(), null), mid.Level));
        page("run-over", new RunOverPage(mid, cleared: false, floorsCleared: 1));
        page("run-floor-cleared", new RunOverPage(mid, cleared: true, floorsCleared: 1));
    }
}
