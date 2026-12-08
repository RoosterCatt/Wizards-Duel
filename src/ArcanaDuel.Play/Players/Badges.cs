using System.Globalization;

namespace ArcanaDuel.Play;

/// <summary>What badges are worked out from: a player's duels and tournaments, oldest first.</summary>
public sealed record BadgeHistory(IReadOnlyList<DuelRecord> Duels, IReadOnlyList<TournamentRecord> Tournaments);

/// <summary>A title a player earns and wears under their name, one at a time (user, 2026-12-05, items 15 and 15a). As in Wizard101 a badge is a
/// title for something done: their duel badges come for tournament wins (1 and 10) and for a duel rank that climbs
/// (https://wiki.wizard101central.com/wiki/Basic:Badges, read 2026-12-05 from a search extract). Ours copy that shape with our own names:
/// a rank for wins, tournament wins, a streak for each school, damage and healing over all duels, and a few feats. Everything is worked out
/// from the duels a player has, so nothing is stored but the badge worn.</summary>
/// <param name="School">The school it is for, or null for any.</param>
/// <param name="Rule">Whether a history earns it.</param>
/// <param name="Look">The plate trim it unlocks, or null.</param>
public sealed record Badge(string Id, string Name, string How, string? School, Func<BadgeHistory, bool> Rule, string? Look = null)
{
    /// <summary>Earned by the duels that count now (<see cref="Badges.Counting"/>), or kept from the duels played before update 0.8.4.1, when
    /// every duel counted (<see cref="Badges.FromBefore"/>).</summary>
    public bool Earned(Player player) => Rule(Badges.Counting(player)) || Rule(Badges.FromBefore(player));
}

/// <summary>A trim for a player's name plate, unlocked by a badge. One with a school is only worn by a wizard of that school.</summary>
/// <param name="Edge">The colour of the plate's edge.</param>
/// <param name="Shine">A second colour for a shining edge, or null.</param>
/// <param name="Rarity">"common", "uncommon" or "rare" for the trims of the damage and healing badges; null for the others.</param>
public sealed record PlateLook(string Id, string Name, string? School, string Edge, string? Shine, string? Rarity = null);

public static class Badges
{
    private static readonly string[] SchoolOrder = { "fire", "ice", "storm", "myth", "life", "death", "balance" };

    /// <summary>The names of each school's three streaks: 5, 25 and 100 wins in a row with it.</summary>
    private static readonly Dictionary<string, string[]> Streaks = new()
    {
        ["fire"] = new[] { "Hot Hand", "Wildfire", "Walking Volcano" },
        ["ice"] = new[] { "Cold Snap", "Deep Freeze", "Glacier Heart" },
        ["storm"] = new[] { "Static Cling", "Thunderhead", "Eye of the Storm" },
        ["myth"] = new[] { "Tall Tale", "Living Legend", "Myth Made Real" },
        ["life"] = new[] { "Green Thumb", "Evergreen", "Heart of the Grove" },
        ["death"] = new[] { "Night Owl", "Graveyard Shift", "Lord of the Long Night" },
        ["balance"] = new[] { "Even Keel", "Scale Tipper", "Perfect Balance" },
    };

    public static readonly int[] StreakSteps = { 5, 25, 100 };

    /// <summary>The steps of the damage and the healing badges, over every duel that counts (user, 0.8.4.1, item 4a). The third, fifth and
    /// seventh unlock a common, an uncommon and a rare trim.</summary>
    public static readonly int[] TotalSteps = { 1_000, 3_000, 10_000, 50_000, 100_000, 500_000, 1_000_000 };

    private static readonly string[] DamageNames = { "Bruiser", "Brawler", "Wrecking Ball", "Siege Engine", "Avalanche", "Cataclysm", "World Breaker" };
    private static readonly string[] HealingNames = { "Bandage Bearer", "Field Medic", "Mender", "Lifeline", "Wellspring", "Miracle Worker", "Fountain of Life" };

    /// <summary>The trim each step of <see cref="TotalSteps"/> unlocks, by its place there.</summary>
    private static readonly Dictionary<int, string> TrimAt = new() { [2] = "common", [4] = "uncommon", [6] = "rare" };

    /// <summary>Every trim there is.</summary>
    public static readonly IReadOnlyList<PlateLook> Looks = BuildLooks();

    /// <summary>Every badge there is, in the order they are shown.</summary>
    public static readonly IReadOnlyList<Badge> All = Build();

    public static Badge? Find(string? id) => id is null ? null : All.FirstOrDefault(b => b.Id == id);

    public static PlateLook? FindLook(string? id) => id is null ? null : Looks.FirstOrDefault(l => l.Id == id);

    /// <summary>The duels and tournaments that count for badges now (user, 0.8.4.1, item 4): against Hard computers or people, never against
    /// Gentle ones. A stronger level, when there is one, counts too.</summary>
    public static BadgeHistory Counting(Player player) => new(
        player.Duels.Where(d => d.Opponent != OpponentKind.Gentle).ToArray(),
        (player.Tournaments ?? Array.Empty<TournamentRecord>()).Where(t => t.Gentle != true).ToArray());

    /// <summary>The duels and tournaments played before update 0.8.4.1, when every duel counted. The badges they earned stay.</summary>
    public static BadgeHistory FromBefore(Player player) => new(
        player.Duels.Where(d => d.BadgeRules == 0).ToArray(),
        (player.Tournaments ?? Array.Empty<TournamentRecord>()).Where(t => t.Gentle is null).ToArray());

    public static IReadOnlyList<Badge> EarnedBy(Player player)
    {
        var now = Counting(player);
        var before = FromBefore(player);
        return All.Where(b => b.Rule(now) || b.Rule(before)).ToArray();
    }

    /// <summary>The trims the player may wear on a wizard of <paramref name="school"/>.</summary>
    public static IReadOnlyList<PlateLook> LooksFor(Player player, string school)
    {
        var open = EarnedBy(player).Select(b => b.Look).OfType<string>().ToHashSet();
        return Looks.Where(l => open.Contains(l.Id) && (l.School is null || l.School == school)).ToArray();
    }

    /// <summary>The badge they wear, if they still have it.</summary>
    public static Badge? Worn(Player player) => Find(player.Badge) is { } b && b.Earned(player) ? b : null;

    /// <summary>The trim they wear on a wizard of this school, if they may.</summary>
    public static PlateLook? WornLook(Player player, string school) =>
        player.Looks?.GetValueOrDefault(school) is { } id && LooksFor(player, school).FirstOrDefault(l => l.Id == id) is { } look ? look : null;

    /// <summary>The longest run of wins in a row the player had with a school: in the duels that count now (a duel that does not count
    /// neither keeps a run going nor ends it), or in the duels from before the update, whichever is longer, as their badges stay.</summary>
    public static int BestStreak(Player player, string school) => Math.Max(BestStreak(Counting(player), school), BestStreak(FromBefore(player), school));

    private static int BestStreak(BadgeHistory history, string school)
    {
        int best = 0, now = 0;
        foreach (var d in history.Duels.Where(d => d.School == school))
        {
            now = d.Result == DuelResult.Won ? now + 1 : 0;
            best = Math.Max(best, now);
        }
        return best;
    }

    /// <summary>All the damage the player's wizards did, in the duels that count now.</summary>
    public static long DamageDone(Player player) => Counting(player).Duels.Sum(d => (long)d.DamageDealt);

    /// <summary>All the healing the player's wizards did, in the duels that count now.</summary>
    public static long HealingDone(Player player) => Counting(player).Duels.Sum(d => (long)d.Healing);

    private static int Wins(BadgeHistory h) => h.Duels.Count(d => d.Result == DuelResult.Won);

    private static int TournamentWins(BadgeHistory h) => h.Tournaments.Count(t => t.Place == 1 && t.Entrants > 1);

    private static string Number(long n) => n.ToString("N0", CultureInfo.InvariantCulture);

    private static IReadOnlyList<PlateLook> BuildLooks()
    {
        var looks = new List<PlateLook>
        {
            new("look.silver", "Silver edge", null, "#c9d3da", "#8796a1"),
            new("look.gold", "Gold edge", null, "#f2c14e", "#b9791c"),
            new("look.champion", "Champion's edge", null, "#ffd86b", "#c03a2b"),
        };
        var colours = new Dictionary<string, (string, string)>
        {
            ["fire"] = ("#ff7a2f", "#ffd34d"), ["ice"] = ("#7fd3ff", "#e8f8ff"), ["storm"] = ("#a27bff", "#ffe14a"), ["myth"] = ("#e0b53c", "#5ab0e8"),
            ["life"] = ("#6fd35a", "#f4f1a0"), ["death"] = ("#9aa3b8", "#2a2f3a"), ["balance"] = ("#d9925a", "#f5e3b5"),
        };
        foreach (var school in SchoolOrder)
            looks.Add(new($"look.{school}", $"{char.ToUpperInvariant(school[0])}{school[1..]} edge", school, colours[school].Item1, colours[school].Item2));
        // The damage and healing trims: a common one has one colour, an uncommon one shines, a rare one shines brightest.
        looks.Add(new("look.damage.common", "Ember edge", null, "#d9632b", null, "common"));
        looks.Add(new("look.damage.uncommon", "Blaze edge", null, "#ff5a1f", "#ffc23d", "uncommon"));
        looks.Add(new("look.damage.rare", "Inferno edge", null, "#ff2e2e", "#fff07a", "rare"));
        looks.Add(new("look.heal.common", "Sprout edge", null, "#5fbf6a", null, "common"));
        looks.Add(new("look.heal.uncommon", "Bloom edge", null, "#4fe08a", "#f7f3a8", "uncommon"));
        looks.Add(new("look.heal.rare", "Radiant edge", null, "#7dffc0", "#fff7d6", "rare"));
        return looks;
    }

    private static IReadOnlyList<Badge> Build()
    {
        var all = new List<Badge>();
        // A rank that climbs with wins, like the duel ranks of Wizard101.
        foreach (var (wins, name, look) in new[]
                 {
                     (1, "Ring Rookie", (string?)null), (10, "Ring Regular", null), (25, "Ring Sergeant", "look.silver"),
                     (50, "Ring Veteran", null), (100, "Ring Knight", "look.gold"), (250, "Ring Captain", null), (500, "Ring Warlord", null),
                 })
            all.Add(new($"rank.{wins}", name, wins == 1 ? "Win a duel." : $"Win {wins} duels.", null, h => Wins(h) >= wins, look));

        // Tournaments, as Wizard101 gives badges for its first and tenth tournament win.
        all.Add(new("tournament.1", "Bruised Battler", "Win a tournament.", null, h => TournamentWins(h) >= 1));
        all.Add(new("tournament.10", "Notorious Noisemaker", "Win 10 tournaments.", null, h => TournamentWins(h) >= 10, "look.champion"));

        // A streak for each school; the longest unlocks that school's edge.
        foreach (var school in SchoolOrder)
            for (int i = 0; i < StreakSteps.Length; i++)
            {
                int step = StreakSteps[i];
                string name = char.ToUpperInvariant(school[0]) + school[1..];
                all.Add(new($"streak.{school}.{step}", Streaks[school][i], $"Win {step} duels in a row as a {name} wizard.", school,
                    h => BestStreak(h, school) >= step, i == StreakSteps.Length - 1 ? $"look.{school}" : null));
            }

        // Damage and healing over every duel that counts, healing as much as damage (user, 0.8.4.1, item 4a).
        for (int i = 0; i < TotalSteps.Length; i++)
        {
            long step = TotalSteps[i];
            string? rarity = TrimAt.GetValueOrDefault(i);
            string? damageTrim = rarity is null ? null : $"look.damage.{rarity}";
            string? healTrim = rarity is null ? null : $"look.heal.{rarity}";
            all.Add(new($"damage.{step}", DamageNames[i], $"Do {Number(step)} damage in all.", null,
                h => h.Duels.Sum(d => (long)d.DamageDealt) >= step, damageTrim));
            all.Add(new($"heal.{step}", HealingNames[i], $"Heal {Number(step)} in all.", null,
                h => h.Duels.Sum(d => (long)d.Healing) >= step, healTrim));
        }

        // A few feats.
        all.Add(new("feat.hit1000", "Heavy Hitter", "Do 1,000 damage or more to one wizard with one spell.", null, h => h.Duels.Any(d => d.BiggestHit >= 1000)));
        all.Add(new("feat.hit3000", "Earth Shaker", "Do 3,000 damage or more to one wizard with one spell.", null, h => h.Duels.Any(d => d.BiggestHit >= 3000)));
        all.Add(new("feat.heal1000", "Life Saver", "Heal 1,000 or more with one spell.", null, h => h.Duels.Any(d => d.BiggestHeal >= 1000)));
        all.Add(new("feat.heal3000", "Back From the Brink", "Heal 3,000 or more with one spell.", null, h => h.Duels.Any(d => d.BiggestHeal >= 3000)));
        all.Add(new("feat.zero1", "Shrugged It Off", "Take 0 damage from an enemy hit: your shields and wards stop all of it.", null, h => h.Duels.Any(d => d.ZeroHits > 0)));
        all.Add(new("feat.zero25", "Iron Wall", "Take 0 damage from 25 enemy hits in all.", null, h => h.Duels.Sum(d => d.ZeroHits) >= 25));
        all.Add(new("feat.untouched", "Not a Scratch", "Win a duel without taking any damage.", null, h => h.Duels.Any(d => d.Result == DuelResult.Won && d.DamageTaken == 0)));
        all.Add(new("feat.ko100", "Knockout Artist", "Knock out 100 enemy wizards in all.", null, h => h.Duels.Sum(d => d.Knockouts) >= 100));
        all.Add(new("feat.fourway", "Full House", "Win a duel with four wizards a side.", null, h => h.Duels.Any(d => d.Result == DuelResult.Won && d.SideSize == 4)));
        all.Add(new("feat.allschools", "Jack of All Schools", "Win a duel with each of the seven schools.", null,
            h => SchoolOrder.All(s => h.Duels.Any(d => d.School == s && d.Result == DuelResult.Won))));
        all.Add(new("feat.people", "People Person", "Win 10 duels against people.", null, h => h.Duels.Count(d => d.Result == DuelResult.Won && d.Opponent == OpponentKind.People) >= 10));
        return all;
    }
}
