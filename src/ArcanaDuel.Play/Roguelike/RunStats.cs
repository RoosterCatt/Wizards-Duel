using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Roguelike;

/// <summary>One school's row of the backpack Stats tab: the wizard's effective per-school numbers, base wizard plus all worn gear,
/// read straight off the live <see cref="Combatant"/> the duel builds (<see cref="Combatant.DamageBoostFor"/> and friends). Fractions,
/// as the duel keeps them (0.12 = 12%); the screen formats them.</summary>
public sealed record RunSchoolStat(string School, double Damage, double Resist, double Accuracy, double Critical, double Block, double Pierce);

/// <summary>
/// [U34] The numbers the backpack "Stats" tab shows for a run's wizard, computed the SAME way the duel computes them: this builds the
/// run's player wizard through the duel's own setup (<see cref="DuelSetup.Build"/>, the identical seat a run fight uses, <see cref="RunDuels"/>)
/// and READS the effective stats off the live <see cref="Combatant"/>. Nothing is recomputed here, so the tab always agrees with the duel,
/// per-school gear bonuses and all. Mana is stored on gear but has no effect and is deliberately not exposed.
/// </summary>
public sealed record RunStats(
    int Level,
    int MaxHealth,
    double PowerPipChance,
    int StartingPips,
    IReadOnlyList<RunSchoolStat> Schools)
{
    /// <summary>Builds the run's wizard exactly as a duel would (same school, exact level, worn gear and switched-off item cards — the seat
    /// <see cref="RunDuels.Against"/> gives the player) and reads its effective stats. A throwaway opponent makes the plan a legal duel; it
    /// never touches the player seat's numbers. The controller is irrelevant to the stats (assigned after the wizard is built), so a deckless
    /// greedy stand-in is used. Deterministic: the only randomness in the build deals a deck when the run has none, which does not move any
    /// exposed stat.</summary>
    public static RunStats For(Run run, ContentPack pack)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(pack);

        var player = new SeatPlan(run.School, "")
        {
            Deck = Runs.DeckForPack(run, pack),
            Level = run.Level,
            StartHealth = run.Health,
            GearIds = RunGear.WornIds(run, pack),
            ItemCardsOff = RunGear.ItemsOff(run),
        };
        var foe = new SeatPlan(run.School) { Level = run.Level };
        var plan = new DuelPlan(DuelFormat.PvE, RunSeeds.For(run.Seed, run.Arc, run.At ?? 0, "stats"),
            new[] { player }, new[] { foe }) { Level = run.Level };

        var wizard = DuelSetup.Build(pack, plan, new Seat(0, 0),
            _ => new GreedyAiController(Array.Empty<Spell>())).State.TeamA[0];

        var schools = DuelSetup.Schools
            .Select(s => new RunSchoolStat(
                s,
                wizard.DamageBoostFor(s),
                wizard.ResistFor(s),
                wizard.AccuracyBonusFor(s),
                wizard.CritChanceFor(s),
                wizard.BlockChanceFor(s),
                wizard.PierceFor(s)))
            .ToList();

        return new RunStats(wizard.Level, wizard.MaxHealth, wizard.PowerPipChance, wizard.Pips.Count, schools);
    }
}
