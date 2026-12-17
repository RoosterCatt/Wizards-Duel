namespace ArcanaDuel.Core;

/// <summary>
/// The RAW counts of what one wizard was seen to do over one or more fights: the numbers a <see cref="HabitPrior"/> is made of, kept
/// as counts (not shares) so two fights can be added together exactly. Shares and averages cannot be averaged without their weights;
/// counts can. Pure arithmetic — no I/O, no clock, no state (<see cref="EnemyModel.Counts"/> reads them off one model, the Play layer
/// saves and adds them between fights).
/// </summary>
/// <param name="Casts">Spells that landed.</param>
/// <param name="Attacks">Of those, the damaging ones that cost pips.</param>
/// <param name="PipSum">The summed pip value of those attacks.</param>
/// <param name="Shields">Casts that put up a shield.</param>
/// <param name="Heals">Casts that healed (at once or over time).</param>
/// <param name="Blades">Casts that laid a blade.</param>
/// <param name="SchoolHits">How many of its hits used each school, by school id.</param>
/// <param name="DamagePerPipSum">The summed (attack damage / its pip value) over the attacks that dealt damage. A sum, not a
/// share, so two fights add exactly; divide by <paramref name="DamagePerPipN"/> for the average. Appended last with default 0 so
/// a file saved before this field reads back as "none seen".</param>
/// <param name="DamagePerPipN">How many attacks that sum covers.</param>
public sealed record HabitCounts(
    int Casts = 0,
    int Attacks = 0,
    double PipSum = 0.0,
    int Shields = 0,
    int Heals = 0,
    int Blades = 0,
    IReadOnlyDictionary<string, int>? SchoolHits = null,
    double DamagePerPipSum = 0.0,
    int DamagePerPipN = 0)
{
    /// <summary>Nothing seen.</summary>
    public static readonly HabitCounts None = new();

    /// <summary>True when nothing has been seen (no landed cast).</summary>
    public bool IsEmpty => Casts <= 0;

    /// <summary>The school hits as a plain dictionary, never null.</summary>
    public IReadOnlyDictionary<string, int> Schools => SchoolHits ?? EmptySchools;

    private static readonly IReadOnlyDictionary<string, int> EmptySchools = new Dictionary<string, int>();

    /// <summary>These counts and <paramref name="other"/>'s added together (every field summed, school by school).</summary>
    public HabitCounts Plus(HabitCounts other)
    {
        ArgumentNullException.ThrowIfNull(other);
        var schools = new Dictionary<string, int>(Schools);
        foreach (var (school, hits) in other.Schools)
            schools[school] = schools.GetValueOrDefault(school) + hits;
        return new HabitCounts(Casts + other.Casts, Attacks + other.Attacks, PipSum + other.PipSum,
            Shields + other.Shields, Heals + other.Heals, Blades + other.Blades, schools,
            DamagePerPipSum + other.DamagePerPipSum, DamagePerPipN + other.DamagePerPipN);
    }

    /// <summary>The picture these counts make, for seeding an <see cref="EnemyModel"/>: favourite schools most-hit first (ties by
    /// school id, so the order never depends on a dictionary), average pips of its attacks, and the share of its casts that shielded,
    /// healed and laid blades. Nothing seen = an empty prior.</summary>
    public HabitPrior ToPrior()
    {
        var favourites = Schools.Where(s => s.Value > 0)
            .OrderByDescending(s => s.Value).ThenBy(s => s.Key, StringComparer.Ordinal).Select(s => s.Key).ToArray();
        double Share(int n) => Casts > 0 ? Math.Clamp(n / (double)Casts, 0.0, 1.0) : 0.0;
        double avgPerPip = DamagePerPipN > 0 ? DamagePerPipSum / DamagePerPipN : 0.0;
        return new HabitPrior(favourites, Attacks > 0 ? PipSum / Attacks : 0.0, Share(Shields), Share(Heals), Share(Blades), avgPerPip);
    }
}
