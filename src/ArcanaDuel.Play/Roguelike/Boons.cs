using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Roguelike;

/// <summary>Whether a boon helps the player (won a PvP round) or hurts (lost one). Append-only; never renumbered.</summary>
public enum BoonKind
{
    Good = 0,
    Bad = 1,
}

/// <summary>
/// What a boon does, as a machine-usable descriptor. The stat effects (<see cref="DamageBoost"/>..<see cref="PowerPipChance"/>) map 1:1 onto
/// <see cref="Gear"/> fields and are applied as a hidden gear piece (<see cref="Boons.StatGear"/>) through the SAME <see cref="StatAggregator"/> the
/// worn gear uses — no new combat rule. The economy effects (<see cref="Gold"/>..<see cref="EliteChance"/>) are factors on existing run numbers.
/// <see cref="PvPFullHeal"/> is G8 Second Wind, consumed by the competitive PvP-round flow (W2), never in this file.
/// <b>Append-only: a new effect goes at the end, an existing value is never renumbered</b> (saved boon ids carry these).
/// </summary>
public enum BoonEffect
{
    // --- stat boons (a hidden Gear piece; G1-G7, B1-B6) ---
    DamageBoost = 0,    // G1 Honed Will / B1 Dull Will   -> Gear.DamageBoost (flat, all schools)
    Resist = 1,         // G2 Stoneskin / B2 Thin Skin    -> Gear.Resist (all 7 schools)
    Accuracy = 2,       // G3 True Aim / B3 Shaky Hand     -> Gear.AccuracyBonus (flat, all schools)
    Crit = 3,           // G4 Lucky Star / B4 Butterfingers-> Gear.CritChance (clamped >= 0 by the aggregator)
    MaxHealth = 4,      // G5 Hearty / B5 Frail           -> Gear.MaxHealth (a fraction of the base max; floor 1 by the aggregator)
    StartingPips = 5,   // G6 Early Spark                 -> Gear.StartingPips
    PowerPipChance = 6, // G7 Pip Surge / B6 Fizzle Luck  -> Gear.PowerPipChance (from level 10; clamped >= 0 by the aggregator)

    // --- economy boons (a factor / share on an existing number) ---
    Gold = 7,           // G9 Fat Purse / B7 Light Purse  -> gold-won multiplier
    Xp = 8,             // G10 Quick Study / B8 Slow Study-> XP multiplier
    BazaarPrice = 9,    // G11 Friendly Merchant / B9 Price Gouger -> bazaar-price multiplier
    CampfireHeal = 10,  // G12 Deep Rest / B10 Restless Night      -> ABSOLUTE campfire rest share (replaces the normal 0.60)
    EliteChance = 11,   // B11 Marked                     -> elite-chance multiplier

    // --- PvP-round boon (defined here, consumed by W2) ---
    PvPFullHeal = 12,   // G8 Second Wind -> leave the PvP round at FULL health, not the pre-PvP health, once.
}

/// <summary>
/// One roguelike boon (U42). A boon lasts until the next PvP round, then it is gone. The 12 good and 11 bad boons are the user-approved
/// list (<c>docs/v0843-handoffs/E9-boon-list.md</c>, 2026-12-14), names and numbers exactly as written.
/// </summary>
/// <param name="Id">Stable saved id, "G1".."G12" / "B1".."B11". Never renumbered (travels as a choice, saved in the run).</param>
/// <param name="Name">The player-facing name (original; never names Wizard101).</param>
/// <param name="Kind">Good (winner's reward) or Bad (loser's penalty).</param>
/// <param name="Effect">The machine-usable effect descriptor.</param>
/// <param name="Amount">
/// Meaning depends on <see cref="Effect"/>:
/// <list type="bullet">
/// <item>Stat fraction boons (DamageBoost/Resist/Accuracy/Crit/PowerPipChance): the additive fraction, signed (0.06, -0.05).</item>
/// <item>MaxHealth: the health FRACTION applied to the base max (0.15 Hearty, -0.10 Frail).</item>
/// <item>StartingPips: the pip count (1).</item>
/// <item>Gold/Xp/BazaarPrice/EliteChance: a MULTIPLIER on the existing number (1.25, 0.75, 1.20, 0.80, 2.0).</item>
/// <item>CampfireHeal: the ABSOLUTE rest share that replaces the normal one (1.00 full, 0.40).</item>
/// <item>PvPFullHeal: unused (0).</item>
/// </list>
/// </param>
public sealed record Boon(string Id, string Name, BoonKind Kind, BoonEffect Effect, double Amount)
{
    /// <summary>A power-pip boon (G7/B6): only offered from level 10 (below 10 its chance is 0, so it would do nothing).</summary>
    public bool PowerPipGated => Effect == BoonEffect.PowerPipChance;

    /// <summary>A stat boon (G1-G7, B1-B6): applied as a hidden gear piece. The rest are economy / PvP boons.</summary>
    public bool IsStat => Effect is BoonEffect.DamageBoost or BoonEffect.Resist or BoonEffect.Accuracy or BoonEffect.Crit
        or BoonEffect.MaxHealth or BoonEffect.StartingPips or BoonEffect.PowerPipChance;
}

/// <summary>
/// The 23 approved roguelike boons and the rules that turn them into numbers: the seeded 3-offer draw, the stat-boon gear piece, the economy
/// factors, and the G5/B5 health helper. Everything here is pure and deterministic; the only randomness is the 3-offer draw, seeded through
/// <see cref="RunSeeds.For"/> with a NEW purpose string, so every computer draws the same three.
/// </summary>
public static class Boons
{
    /// <summary>The 12 good boons, in list order (G1..G12). The canonical draw pool for a winner's reward.</summary>
    public static readonly IReadOnlyList<Boon> Good = new[]
    {
        new Boon("G1", "Honed Will", BoonKind.Good, BoonEffect.DamageBoost, 0.06),
        new Boon("G2", "Stoneskin", BoonKind.Good, BoonEffect.Resist, 0.06),
        new Boon("G3", "True Aim", BoonKind.Good, BoonEffect.Accuracy, 0.05),
        new Boon("G4", "Lucky Star", BoonKind.Good, BoonEffect.Crit, 0.05),
        new Boon("G5", "Hearty", BoonKind.Good, BoonEffect.MaxHealth, 0.15),
        new Boon("G6", "Early Spark", BoonKind.Good, BoonEffect.StartingPips, 1),
        new Boon("G7", "Pip Surge", BoonKind.Good, BoonEffect.PowerPipChance, 0.10),
        new Boon("G8", "Second Wind", BoonKind.Good, BoonEffect.PvPFullHeal, 0),
        new Boon("G9", "Fat Purse", BoonKind.Good, BoonEffect.Gold, 1.25),
        new Boon("G10", "Quick Study", BoonKind.Good, BoonEffect.Xp, 1.20),
        new Boon("G11", "Friendly Merchant", BoonKind.Good, BoonEffect.BazaarPrice, 0.80),
        new Boon("G12", "Deep Rest", BoonKind.Good, BoonEffect.CampfireHeal, 1.00),
    };

    /// <summary>The 11 bad boons, in list order (B1..B11). The canonical draw pool for a loser's penalty.</summary>
    public static readonly IReadOnlyList<Boon> Bad = new[]
    {
        new Boon("B1", "Dull Will", BoonKind.Bad, BoonEffect.DamageBoost, -0.05),
        new Boon("B2", "Thin Skin", BoonKind.Bad, BoonEffect.Resist, -0.05),
        new Boon("B3", "Shaky Hand", BoonKind.Bad, BoonEffect.Accuracy, -0.05),
        new Boon("B4", "Butterfingers", BoonKind.Bad, BoonEffect.Crit, -0.05),
        new Boon("B5", "Frail", BoonKind.Bad, BoonEffect.MaxHealth, -0.10),
        new Boon("B6", "Fizzle Luck", BoonKind.Bad, BoonEffect.PowerPipChance, -0.10),
        new Boon("B7", "Light Purse", BoonKind.Bad, BoonEffect.Gold, 0.75),
        new Boon("B8", "Slow Study", BoonKind.Bad, BoonEffect.Xp, 0.80),
        new Boon("B9", "Price Gouger", BoonKind.Bad, BoonEffect.BazaarPrice, 1.20),
        new Boon("B10", "Restless Night", BoonKind.Bad, BoonEffect.CampfireHeal, 0.40),
        new Boon("B11", "Marked", BoonKind.Bad, BoonEffect.EliteChance, 2.0),
    };

    /// <summary>Every boon (good then bad), 23 in all.</summary>
    public static readonly IReadOnlyList<Boon> All = Good.Concat(Bad).ToArray();

    /// <summary>The boon with this id ("G1".."B11"), or null when the id is unknown (a save from a newer build).</summary>
    public static Boon? ById(string? id) => id is null ? null : All.FirstOrDefault(b => b.Id == id);

    /// <summary>The purpose string of the 3-offer draw of a boon of this kind (a NEW roll per <see cref="RunSeeds.For"/>).</summary>
    public static string Purpose(BoonKind kind) => kind == BoonKind.Good ? "boon-good" : "boon-bad";

    /// <summary>How many boons are offered to pick one of.</summary>
    public const int OfferCount = 3;

    /// <summary>The level from which a power-pip boon (G7/B6) may be offered. Below it the chance is 0 (it is left out of the draw pool).</summary>
    public const int PowerPipFromLevel = 10;

    /// <summary>
    /// The three distinct boons offered to the player at a PvP round, drawn from the run seed so every computer agrees. The pool is the
    /// 12 good or 11 bad boons, minus the boon just had (<paramref name="justHadId"/>, null when there was none) and, below
    /// <see cref="PowerPipFromLevel"/>, minus the power-pip boons (G7/B6). The draw is seeded by <see cref="RunSeeds.For"/> with the
    /// <see cref="Purpose(BoonKind)"/> string, so the same (seed, arc, node, level, kind, justHad) always gives the same three.
    /// </summary>
    public static IReadOnlyList<Boon> ThreeOffers(int runSeed, int arc, int nodeId, int level, BoonKind kind, string? justHadId = null)
    {
        var pool = (kind == BoonKind.Good ? Good : Bad)
            .Where(b => b.Id != justHadId)
            .Where(b => !b.PowerPipGated || level >= PowerPipFromLevel)
            .ToList();

        var rng = new SeededRandom(RunSeeds.For(runSeed, arc, nodeId, Purpose(kind)));
        var picked = new List<Boon>();
        while (picked.Count < OfferCount && pool.Count > 0)
        {
            int i = (int)(rng.NextDouble() * pool.Count);
            picked.Add(pool[i]);
            pool.RemoveAt(i);
        }
        return picked;
    }

    // ---- stat boons: a hidden Gear piece summed by the same StatAggregator as worn gear ----

    /// <summary>
    /// The hidden gear piece a stat boon (G1-G7, B1-B6) adds to the player's seat (<see cref="SeatPlan.ExtraGear"/>), or null for an economy /
    /// PvP boon or a null boon. The piece carries no item cards and no slot, so it only moves stats (never the deck). <paramref name="baseMaxHealth"/>
    /// is the wizard's max health the <see cref="BoonEffect.MaxHealth"/> fraction is taken of (the caller passes the run's max,
    /// <see cref="RunGear.MaxHealth"/>); it is ignored by every other effect. The aggregator clamps crit / power-pip to >= 0 and max health to >= 1,
    /// so B4 / B6 / B5 never go below their floors.
    /// </summary>
    public static Gear? StatGear(Boon? boon, int baseMaxHealth)
    {
        if (boon is null || !boon.IsStat) return null;
        var g = new Gear("boon." + boon.Id, boon.Name);
        return boon.Effect switch
        {
            BoonEffect.DamageBoost => g with { DamageBoost = boon.Amount },
            BoonEffect.Resist => g with { Resist = AllSchools(boon.Amount) },
            BoonEffect.Accuracy => g with { AccuracyBonus = boon.Amount },
            BoonEffect.Crit => g with { CritChance = boon.Amount },
            BoonEffect.MaxHealth => g with { MaxHealth = (int)Math.Round(baseMaxHealth * boon.Amount, MidpointRounding.AwayFromZero) },
            BoonEffect.StartingPips => g with { StartingPips = (int)Math.Round(boon.Amount) },
            BoonEffect.PowerPipChance => g with { PowerPipChance = boon.Amount },
            _ => null,
        };
    }

    private static IReadOnlyDictionary<string, double> AllSchools(double amount) =>
        Spell.SevenSchools.ToDictionary(s => s, _ => amount);

    /// <summary>
    /// [G5 Hearty / B5 Frail helper, for the run-flow worker] The current health after a max-health boon changed the maximum from
    /// <paramref name="oldMax"/> to <paramref name="newMax"/>:
    /// <list type="bullet">
    /// <item><b>Hearty</b> (newMax &gt;= oldMax): the player also GAINS the added health now, so current health rises by the difference, capped at the new max.</item>
    /// <item><b>Frail</b> (newMax &lt; oldMax): health above the new max is lost (current health is only capped), never below 1.</item>
    /// </list>
    /// Floored at 1 in both cases. Pure; the caller wires it into the run when a max-health boon turns on.
    /// </summary>
    public static int HealthAfterMaxChange(int currentHealth, int oldMax, int newMax)
    {
        int health = newMax >= oldMax ? currentHealth + (newMax - oldMax) : currentHealth;
        return Math.Clamp(health, 1, Math.Max(1, newMax));
    }

    // ---- economy boons: a factor / share on an existing number. A null boon (or a boon of another effect) leaves the number unchanged. ----

    /// <summary>The multiplier on gold won from a fight (G9 1.25, B7 0.75); 1 for any other / no boon.</summary>
    public static decimal GoldFactor(Boon? boon) => boon?.Effect == BoonEffect.Gold ? (decimal)boon.Amount : 1m;

    /// <summary>XP scaled by the XP boon (G10 1.20, B8 0.80), half away from zero; unchanged for any other / no boon.</summary>
    public static long ScaleXp(long xp, Boon? boon) =>
        boon?.Effect == BoonEffect.Xp ? (long)Math.Round(xp * boon.Amount, MidpointRounding.AwayFromZero) : xp;

    /// <summary>A bazaar price scaled by the price boon (G11 0.80, B9 1.20), half away from zero; unchanged for any other / no boon.</summary>
    public static int BazaarPrice(int price, Boon? boon) =>
        boon?.Effect == BoonEffect.BazaarPrice ? (int)Math.Round(price * (decimal)boon.Amount, MidpointRounding.AwayFromZero) : price;

    /// <summary>The campfire rest share: the boon's ABSOLUTE share (G12 1.00, B10 0.40) when a campfire boon is on, else <paramref name="normal"/> (0.60).</summary>
    public static decimal CampfireHealShare(Boon? boon, decimal normal) =>
        boon?.Effect == BoonEffect.CampfireHeal ? (decimal)boon.Amount : normal;

    /// <summary>The elite-chance multiplier (B11 Marked 2.0); 1 for any other / no boon. The caller clamps the resulting chance to [0,1].</summary>
    public static double EliteChanceFactor(Boon? boon) => boon?.Effect == BoonEffect.EliteChance ? boon.Amount : 1.0;

    /// <summary>[E9, P5b] One plain line about what a boon does until the next PvP round, in the words of the approved list (<c>E9-boon-list.md</c>), for a screen's boon cards and HUD
    /// (a screen never words a boon itself, so both games say the same thing). The empty line for an unknown boon.</summary>
    public static string Describe(Boon boon)
    {
        ArgumentNullException.ThrowIfNull(boon);
        return boon.Id switch
        {
            "G1" => "+6% damage, all schools",
            "G2" => "+6% resist, all schools",
            "G3" => "+5% accuracy, all schools",
            "G4" => "+5% critical chance",
            "G5" => "+15% max health (you also gain that health now)",
            "G6" => "+1 pip at the start of every duel",
            "G7" => "+10% power pip chance (from level 10)",
            "G8" => "Leave the PvP round at full health, not your old health (once, right away)",
            "G9" => "+25% gold from won fights",
            "G10" => "+20% XP from fights",
            "G11" => "Bazaar prices -20%",
            "G12" => "A campfire rest heals 100% (normally 60%)",
            "B1" => "-5% damage, all schools",
            "B2" => "-5% resist, all schools",
            "B3" => "-5% accuracy, all schools",
            "B4" => "-5% critical chance (never below 0)",
            "B5" => "-10% max health (health above the new max is lost, never below 1)",
            "B6" => "-10% power pip chance (from level 10, never below 0)",
            "B7" => "-25% gold from won fights",
            "B8" => "-20% XP from fights",
            "B9" => "Bazaar prices +20%",
            "B10" => "A campfire rest heals 40% (normally 60%)",
            "B11" => "Elites show up twice as often (8% becomes 16%); elites pay more XP",
            _ => "",
        };
    }
}
