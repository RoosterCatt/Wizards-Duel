using ArcanaDuel.Play.Careers;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play;

/// <summary>What a player has unlocked, and the switch "Unlock everything" (user, 2026-12-29: "a button that unlocks everything for a player? and if they disable it, it relocks back to where they were? so badges disabled
/// with this setting enabled"). While it is on, everything is open and nothing that is earned is written down (<see cref="AsBefore"/>), so off is exactly where they were.</summary>
public static class Unlocks
{
    public const int MostOpenRuns = 40;

    public static bool IsAllOpen(Player player) => player.AllOpen;

    /// <summary>The ids of the enemies this player has beaten, by which they own their monster cards. The bosses of the floors they cleared count too, also from before the enemies were written down. While
    /// everything is unlocked this stays what they really have: ask <see cref="IsAllOpen"/> first.</summary>
    public static IReadOnlySet<string> Owned(Player player)
    {
        ArgumentNullException.ThrowIfNull(player);
        return player.Beaten.Concat(Arcs.All.Take(player.RogueFloorsCleared).SelectMany(a => RunEnemies.BossSeats(a, 1))).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>An enemy of the Roguelike or of career mode, which share their enemies.</summary>
    public static bool IsMonster(string character) => character.StartsWith("rogue.", StringComparison.Ordinal);

    /// <summary>Whoever is beaten for sure once a place of career mode is cleared.</summary>
    internal static IEnumerable<string> BossesOf(CareerPlace place) =>
        place.Boss is { } boss ? new[] { boss } : place.Kind == PlaceKind.Arc ? RunEnemies.BossSeats(Arcs.For(place.Stretch), 1) : Array.Empty<string>();

    /// <summary>The floors a new run may start on.</summary>
    public static IReadOnlyList<int> Floors(Player player) => RunStore.StartableFloors(FloorsOpened(player));

    /// <summary>The cleared floors that open the others: all of them while everything is unlocked.</summary>
    public static int FloorsOpened(Player player) => player.AllOpen ? Arcs.All.Count : player.RogueFloorsCleared;

    public static bool HasGear(Player player, string gearId) => player.AllOpen || player.GearFound.Contains(gearId);
    public static bool AnyGear(Player player) => player.AllOpen || player.GearFound.Count > 0;

    /// <summary>The gearsets that count now. The ones made with everything unlocked lie over the player's own.</summary>
    public static IReadOnlyList<GearSet> Sets(Player player) => !player.AllOpen ? player.GearSets
        : player.GearSets.Where(s => !player.OpenGearSets.Any(o => GearSets.IsFor(o, s.School, s.Level))).Concat(player.OpenGearSets).ToArray();

    /// <summary>Whether what this run brings is kept: not while everything is unlocked, and never for a run that was begun so.</summary>
    public static bool Counts(Player player, Run run) => !player.AllOpen && player.OpenRuns?.Contains(run.Seed) != true;

    /// <summary>Call it with a run at its first steps: one that begins with everything unlocked is remembered and brings nothing, however long it goes on.</summary>
    /// <param name="together">A run with others: its floor was picked in the lobby, and the switch may have gone off since. Alone, the start page looks (<see cref="Floors"/>).</param>
    public static Player Began(PlayerStore players, Player player, Run run, bool together = false)
    {
        bool isNew = run.FloorsBefore == 0 && run.Done.Count <= 1, open = player.AllOpen || together && run.Arc > player.RogueFloorsCleared + 1;
        return isNew && open && player.OpenRuns?.Contains(run.Seed) != true ? players.OpenRun(player, run.Seed) : player;
    }

    /// <summary>The run has cleared floors up to this one (<see cref="PlayerStore.SetRogueFloors"/>), if it counts.</summary>
    public static Player Cleared(PlayerStore players, Player player, Run run, int floors) =>
        Counts(player, run) ? players.SetRogueFloors(player, floors, out _, forBadges: run.EarnsBadges) : player;

    /// <summary>A finished duel of a run that brings nothing earns nothing either, also after the switch went off.</summary>
    public static DuelRecord Of(Player player, Run? run, DuelPlan plan, DuelRecord duel) =>
        run is not null && !Counts(player, run) && plan.SideB.Any(s => s.Character is { } id && IsMonster(id)) ? duel with { AllOpen = true } : duel;

    /// <summary>The changed player with everything that is earned as it was.</summary>
    internal static Player AsBefore(Player now, Player before) => now with
    {
        RogueFloorsCleared = before.RogueFloorsCleared, RogueFloorsForBadges = before.RogueFloorsForBadges, GearSetsWorn = before.GearSetsWorn, GearFound = before.GearFound, GearSets = before.GearSets,
        CareerDeeds = before.CareerDeeds, Beaten = before.Beaten, RunPoints = before.RunPoints, StashGold = before.StashGold,
    };
}
