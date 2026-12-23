using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Roguelike;

/// <summary>One school's row of the backpack Stats tab: the wizard's effective per-school numbers, base wizard plus all worn gear,
/// read straight off the live <see cref="Combatant"/> the duel builds (<see cref="Combatant.DamageBoostFor"/> and friends). Fractions,
/// as the duel keeps them (0.12 = 12%); the screen formats them. <paramref name="Critical"/> is the chance against an enemy of the wizard's own level
/// without a block rating (<see cref="CriticalCurve"/>, and the plain chances on top); <paramref name="Block"/> is the plain chance alone, what the block
/// rating adds goes by the attacker.</summary>
public sealed record RunSchoolStat(string School, double Damage, double Resist, double Accuracy, double Critical, double Block, double Pierce,
    double CritRating = 0.0, double BlockRating = 0.0, double PipConversion = 0.0)
{
    /// <summary>The two as the table shows them: "55 (38%)".</summary>
    public string CriticalText => GearText.RatingAndChance(CritRating, Critical);
    public string BlockText => GearText.RatingAndChance(BlockRating, Block);
}

/// <summary>
/// [U34] The numbers the backpack "Stats" tab shows for a run's wizard, computed the SAME way the duel computes them: this builds the
/// run's player wizard through the duel's own setup (<see cref="DuelSetup.Build"/>, the identical seat a run fight uses, <see cref="RunDuels"/>)
/// and READS the effective stats off the live <see cref="Combatant"/>. Only the chance of a critical is put together here, by the duel's own curve, so the tab always agrees with the duel,
/// per-school gear bonuses and all.
/// </summary>
public sealed record RunStats(
    int Level,
    int MaxHealth,
    double PowerPipChance,
    int StartingPips,
    IReadOnlyList<RunSchoolStat> Schools,
    double StunResist = 0.0,
    double Archmastery = 0.0,
    double ShadowRating = 0.0,
    double PipConversion = 0.0,
    int MaxMana = 0)
{
    /// <summary>The numbers that only some wizards have, for one more line of the tab: those above 0, level and gear together, with their words ("Stun resist", "25%").
    /// The archmastery of 1 that everybody below level 50 has is left out. Of the pip conversions the best one, with its school when that is what makes it the best.</summary>
    public IReadOnlyList<(string Label, string Text)> Extras
    {
        get
        {
            var list = new List<(string, string)>();
            if (StunResist > 0) list.Add(("Stun resist", GearText.Plain(Math.Round(StunResist * 100.0, 1, MidpointRounding.AwayFromZero), true)));
            if (Archmastery > 1) list.Add(("Archmastery", GearText.Plain(Archmastery, false)));
            if (ShadowRating > 0) list.Add(("Shadow pip rating", GearText.Plain(ShadowRating, false)));
            if (Schools.MaxBy(s => s.PipConversion) is { PipConversion: > 0 } best)
                list.Add((best.PipConversion > PipConversion ? $"{TextBits.School(best.School)} pip conversion" : "Pip conversion",
                    GearText.RatingAndChance(best.PipConversion, PipPool.ConversionChance(best.PipConversion))));
            return list;
        }
    }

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
            StartMana = run.Mana,
            GearIds = RunGear.WornIds(run, pack),
            ItemCardsOff = RunGear.ItemsOff(run),
        };
        return Of(player, RunSeeds.For(run.Seed, run.Arc, run.At ?? 0, "stats"), pack, run.ManaOff);
    }

    /// <summary>The same for any seat of a duel (the gearset page, <see cref="GearSetEditor"/>). <paramref name="player"/> has a level.</summary>
    internal static RunStats Of(SeatPlan player, int seed, ContentPack pack, bool noMana = false)
    {
        var foe = new SeatPlan(player.School) { Level = player.Level };
        var plan = new DuelPlan(DuelFormat.PvE, seed,
            new[] { player }, new[] { foe }) { Level = player.Level!.Value, NoMana = noMana };

        var wizard = DuelSetup.Build(pack, plan, new Seat(0, 0),
            _ => new GreedyAiController(Array.Empty<Spell>())).State.TeamA[0];
        return Read(wizard);
    }

    /// <summary>The numbers of a wizard that has just been built for a duel (<see cref="DuelSession.StatsOf"/>): nothing of the fight is in them yet.</summary>
    internal static RunStats Read(Combatant wizard)
    {
        var schools = DuelSetup.Schools
            .Select(s => new RunSchoolStat(
                s,
                wizard.DamageBoostFor(s),
                wizard.ResistFor(s),
                wizard.AccuracyBonusFor(s),
                Math.Min(1.0, CriticalCurve.Chance(wizard.CritRatingFor(s), 0.0, wizard.Level, wizard.Level) + wizard.CritChanceFor(s)),
                wizard.BlockChanceFor(s),
                wizard.PierceFor(s),
                wizard.CritRatingFor(s),
                wizard.BlockRatingFor(s),
                wizard.PipConversionFor(s)))
            .ToList();

        return new RunStats(wizard.Level, wizard.MaxHealth, wizard.PowerPipChance, wizard.Pips.Count, schools,
            wizard.StunResist, wizard.Archmastery, wizard.ShadowRating, wizard.PipConversion, wizard.MaxMana);
    }
}
