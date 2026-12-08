using ArcanaDuel.Core;

namespace ArcanaDuel.Play;

/// <summary>The sandbox's base stats for every wizard of a duel (user, 2026-12-05 night: "a sandbox option for editing base wizard stats,
/// with sliders"). Whole percents, so a value saved means the same forever. The default changes nothing. Bosses and minions keep their own.
/// Part of the duel's plan, so every computer and every replay builds the same wizards.</summary>
public sealed record WizardStats
{
    /// <summary>Health, in percent of the level's own (50 to 300).</summary>
    public int Health { get; init; } = 100;
    /// <summary>Pips a wizard starts with (0 to 7).</summary>
    public int StartingPips { get; init; }
    /// <summary>Added to the level's power pip chance, in percent points (-50 to 60). The chance stays within 0 and 100.</summary>
    public int PowerPips { get; init; }
    /// <summary>Damage boost, for every school (0 to 200).</summary>
    public int Damage { get; init; }
    /// <summary>Resist to every school (0 to 80).</summary>
    public int Resist { get; init; }
    /// <summary>Chance of a critical (0 to 100).</summary>
    public int Critical { get; init; }
    /// <summary>Chance to block a critical (0 to 100).</summary>
    public int Block { get; init; }
    /// <summary>Pierce (0 to 50).</summary>
    public int Pierce { get; init; }
    /// <summary>Added to every spell's accuracy (0 to 30).</summary>
    public int Accuracy { get; init; }
    /// <summary>Boost to healing given (0 to 100).</summary>
    public int HealingOut { get; init; }
    /// <summary>Boost to healing received (0 to 100).</summary>
    public int HealingIn { get; init; }

    /// <summary>One slider: what it is called, its range and step, and how to read and set it.</summary>
    public sealed record Slider(string Id, string Label, string Help, int Min, int Max, int Step, int Default, string Unit,
        Func<WizardStats, int> Get, Func<WizardStats, int, WizardStats> Set);

    /// <summary>All sliders, in the order the page shows them.</summary>
    public static readonly IReadOnlyList<Slider> Sliders = new Slider[]
    {
        new("Health", "Health", "Of the level's own health.", 50, 300, 10, 100, "%", s => s.Health, (s, v) => s with { Health = v }),
        new("StartingPips", "Starting pips", "Pips each wizard has when the duel begins.", 0, 7, 1, 0, "", s => s.StartingPips, (s, v) => s with { StartingPips = v }),
        new("PowerPips", "Power pip chance", "Added to the level's chance.", -50, 60, 5, 0, "%", s => s.PowerPips, (s, v) => s with { PowerPips = v }),
        new("Damage", "Damage", "More damage with every school.", 0, 200, 5, 0, "%", s => s.Damage, (s, v) => s with { Damage = v }),
        new("Resist", "Resist", "Less damage from every school.", 0, 80, 5, 0, "%", s => s.Resist, (s, v) => s with { Resist = v }),
        new("Critical", "Critical", "Chance that a hit is critical.", 0, 100, 5, 0, "%", s => s.Critical, (s, v) => s with { Critical = v }),
        new("Block", "Block", "Chance to block a critical.", 0, 100, 5, 0, "%", s => s.Block, (s, v) => s with { Block = v }),
        new("Pierce", "Pierce", "Goes through wards and resist.", 0, 50, 1, 0, "%", s => s.Pierce, (s, v) => s with { Pierce = v }),
        new("Accuracy", "Accuracy", "Added to every spell's accuracy.", 0, 30, 1, 0, "%", s => s.Accuracy, (s, v) => s with { Accuracy = v }),
        new("HealingOut", "Healing given", "More healing from every heal cast.", 0, 100, 5, 0, "%", s => s.HealingOut, (s, v) => s with { HealingOut = v }),
        new("HealingIn", "Healing received", "More healing from every heal taken.", 0, 100, 5, 0, "%", s => s.HealingIn, (s, v) => s with { HealingIn = v }),
    };

    /// <summary>Nothing changed.</summary>
    public bool IsDefault => this == new WizardStats();

    /// <summary>Every value within its slider.</summary>
    public bool IsSane => Sliders.All(s => s.Get(this) >= s.Min && s.Get(this) <= s.Max);

    /// <summary>Every value moved into its slider's range.</summary>
    public WizardStats Fit() => Sliders.Aggregate(this, (s, slider) => slider.Set(s, Math.Clamp(slider.Get(s), slider.Min, slider.Max)));

    /// <summary>A wizard of this level and school as these stats make it. The default leaves the build as it was.</summary>
    internal CharacterBuild On(CharacterBuild build)
    {
        if (IsDefault) return build;
        var resist = new Dictionary<string, double>(build.BaseResist);
        if (Resist > 0)
            foreach (var school in Spell.SevenSchools.Concat(new[] { "star", "sun", "moon", "shadow" }))
                resist[school] = resist.GetValueOrDefault(school) + Resist / 100.0;
        return build with
        {
            BaseMaxHealth = (int)Math.Round(build.BaseMaxHealth * Health / 100.0, MidpointRounding.AwayFromZero),
            BaseStartingPips = build.BaseStartingPips + StartingPips,
            BasePowerPipChance = Math.Clamp(build.BasePowerPipChance + PowerPips / 100.0, 0.0, 1.0),
            BaseDamageBoost = build.BaseDamageBoost + Damage / 100.0,
            BaseResist = resist,
            BaseCritChance = build.BaseCritChance + Critical / 100.0,
            BaseBlockChance = build.BaseBlockChance + Block / 100.0,
            BasePierce = build.BasePierce + Pierce / 100.0,
            BaseAccuracyBonus = build.BaseAccuracyBonus + Accuracy / 100.0,
            BaseHealingOut = build.BaseHealingOut + HealingOut / 100.0,
            BaseHealingIn = build.BaseHealingIn + HealingIn / 100.0,
        };
    }
}
