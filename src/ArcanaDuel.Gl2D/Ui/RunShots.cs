using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>The roguelike run pages for <c>--shot</c>: a floor part way through, a bazaar, a campfire and the rest, each on a run made by Play. The same names and states as the WPF <c>RunShots</c>.</summary>
internal static class RunShots
{
    public static IEnumerable<(string Name, Element Page)> Pages()
    {
        var pack = SampleContent.StarterPack;
        var fresh = Runs.New(7, "fire", 1);

        // Four steps up the first floor, taking the first open place each time: a road behind, a road ahead.
        var mid = fresh;
        for (int i = 0; i < 4; i++) mid = RunEvents.Finished(mid, Runs.NextNodes(mid)[0]);
        var cards = pack.Spells.Where(s => s.GoesInDecks && s.Level is >= 1 and <= 12 && s.SchoolId == "fire").Take(7).ToArray();
        mid = Runs.WithCards(mid with { Level = 12, Health = WizardLevels.Exact("fire", 12).Health - 140, Gold = 185 }, cards);

        yield return ("run-start", new RunStartPage(2, "fire"));
        yield return ("run-start-new-player", new RunStartPage(0, null));
        yield return ("run-map-start", new RunMapPage(fresh, PlaySpeed.Normal));
        yield return ("run-map", new RunMapPage(mid, PlaySpeed.Normal));
        foreach (var (name, tab) in new[] { ("gear", BackpackPopup.Tab.Gear), ("deck", BackpackPopup.Tab.Deck), ("settings", BackpackPopup.Tab.Settings), ("save", BackpackPopup.Tab.Save) })
        {
            var map = new RunMapPage(mid, PlaySpeed.Normal);
            map.OpenBackpack(tab);
            yield return ($"run-map-backpack-{name}", map);
        }

        MapNode At(EventKind kind) => new(40, 5, 2, kind, mid.Level, Array.Empty<int>());
        yield return ("run-event-bazaar", new RunEventPage(mid, At(EventKind.Bazaar), pack));
        yield return ("run-event-campfire", new RunEventPage(mid, At(EventKind.Campfire), pack));
        yield return ("run-event-chest", new RunEventPage(mid, At(EventKind.Treasure), pack));
        yield return ("run-event-mystery", new RunEventPage(mid, At(EventKind.Mystery), pack));
        yield return ("run-event-dungeon", new RunEventPage(mid, At(EventKind.Dungeon), pack));

        yield return ("run-reward-pick", new RewardPickPage(new RewardOffer(false, cards.Take(3).ToArray(), null), mid.Level));
        yield return ("run-reward-level", new RewardPickPage(new RewardOffer(false, cards.Skip(3).Take(3).ToArray(), 12), mid.Level));
        yield return ("run-reward-pack", new RewardPickPage(new RewardOffer(true, cards.Take(5).ToArray(), null), mid.Level));
        yield return ("run-reward-none", new RewardPickPage(new RewardOffer(false, Array.Empty<Spell>(), null), mid.Level));
        yield return ("run-over", new RunOverPage(mid, cleared: false, floorsCleared: 1));
        yield return ("run-floor-cleared", new RunOverPage(mid, cleared: true, floorsCleared: 1));
    }
}
