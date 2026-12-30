using System.Globalization;
using ArcanaDuel.Play.Careers;

namespace ArcanaDuel.Play;

/// <summary>What badges are worked out from: a player's duels and tournaments (oldest first), and two facts that belong to the Roguelike and
/// are kept in the player's file outside any run save, so a lost or deleted run never takes them away: the floors cleared and the sets of gear
/// worn. They are not split by the counting rules (the Roguelike has no Gentle and Hard), so the history that counts now and the one from
/// before the update carry the same two values (<see cref="Badges.Counting"/>, <see cref="Badges.FromBefore"/>).</summary>
/// <param name="RogueFloorsCleared">The highest Roguelike floor (1 to 5) the player has cleared, 0 for none (<see cref="Player.RogueFloorsCleared"/>).</param>
/// <param name="GearSetsWorn">The full sets of school gear the player has worn, as "school.level" such as "ice.50" (<see cref="Player.GearSetsWorn"/>); null for none.</param>
/// <param name="CareerDeeds">What the wizards of career mode did (<see cref="Player.CareerDeeds"/>), the same in both histories too; null for nothing.</param>
public sealed record BadgeHistory(IReadOnlyList<DuelRecord> Duels, IReadOnlyList<TournamentRecord> Tournaments, int RogueFloorsCleared = 0,
    IReadOnlyList<string>? GearSetsWorn = null, IReadOnlyList<string>? CareerDeeds = null)
{
    /// <summary>True when a wizard of career mode has done this (<see cref="Careers.CareerDeeds"/>).</summary>
    public bool Did(string deed) => CareerDeeds?.Contains(deed) == true;

    /// <summary>True when the player has worn the full set of this key ("school.level", see <see cref="Badges.GearSetKey"/>).</summary>
    public bool WoreSet(string key) => GearSetsWorn?.Contains(key, StringComparer.OrdinalIgnoreCase) == true;
}

/// <summary>A title a player earns and wears under their name, one at a time (user, 2026-12-05, items 15 and 15a). As in Wizard101 a badge is a
/// title for something done: their duel badges come for tournament wins (1 and 10) and for a duel rank that climbs
/// (https://wiki.wizard101central.com/wiki/Basic:Badges, read 2026-12-05 from a search extract). Ours copy that shape with our own names:
/// a rank for wins, tournament wins, a streak for each school, the biggest hit and the biggest heal, and a few feats, and (0.8.4.2) a
/// badge for each Roguelike floor cleared and for a whole run, and one for each full set of school gear worn. Everything is worked out from what
/// a player has (their duels, tournaments, floors cleared and sets worn), so nothing is stored but the badge worn.</summary>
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

    /// <summary>The steps of the damage and the healing badges: the biggest single number, the most ONE wizard took or was healed by one cast, in the duels that
    /// count (user, 2026-12-22; before that the most in one duel). The third, fifth and seventh unlock a common, an uncommon and a rare trim.</summary>
    public static readonly int[] TotalSteps = { 1_000, 3_000, 10_000, 50_000, 100_000, 500_000, 1_000_000 };

    private static readonly string[] DamageNames = { "Bruiser", "Brawler", "Wrecking Ball", "Siege Engine", "Avalanche", "Cataclysm", "World Breaker" };
    private static readonly string[] HealingNames = { "Bandage Bearer", "Field Medic", "Mender", "Lifeline", "Wellspring", "Miracle Worker", "Fountain of Life" };

    /// <summary>The names of the badges for clearing arc 1 to 5 of the Roguelike (0.8.4.2). Our own, none of them the name of a Wizard101 world.</summary>
    private static readonly string[] ArcNames = { "Cellar Crawler", "Stairwell Sprinter", "Deep Delver", "Abyss Walker", "Last Stair Standing" };

    /// <summary>The names of the badges for clearing arc 1 to 5 of career mode.</summary>
    private static readonly string[] CareerArcNames = { "Slightly Less Dead", "Untangled", "Kitchen Inspector", "Squeak Silencer", "Cover to Cover" };

    /// <summary>The levels of the gear-set badges (0.8.4.2). Only level 50 has gear in the data now; the others wait for it (C9).</summary>
    public static readonly int[] GearSetLevels = { 50, 100, 150, 180 };

    /// <summary>The names of each school's four gear-set badges, one for each of <see cref="GearSetLevels"/>.</summary>
    private static readonly Dictionary<string, string[]> SetNames = new()
    {
        ["fire"] = new[] { "Cinder Couture", "Ember Ensemble", "Blaze Regalia", "Phoenix Panoply" },
        ["ice"] = new[] { "Frostbitten Finery", "Glacier Getup", "Blizzard Regalia", "Absolute Zero Attire" },
        ["storm"] = new[] { "Gust Garb", "Thunder Threads", "Tempest Regalia", "Cyclone Couture" },
        ["myth"] = new[] { "Fable Fit", "Legend Livery", "Saga Regalia", "Epic Ensemble" },
        ["life"] = new[] { "Sprout Suit", "Grove Garb", "Bloom Regalia", "Eden Ensemble" },
        ["death"] = new[] { "Gloom Garb", "Bone Livery", "Grave Regalia", "Reaper Ensemble" },
        ["balance"] = new[] { "Scale Suit", "Ledger Livery", "Equilibrium Regalia", "Harmony Ensemble" },
    };

    /// <summary>The key a full set of school gear is kept under in <see cref="Player.GearSetsWorn"/> and asked for by its badge: "ice.50".</summary>
    public static string GearSetKey(string school, int level) => $"{school.ToLowerInvariant()}.{level}";

    /// <summary>The trim each step of <see cref="TotalSteps"/> unlocks, by its place there.</summary>
    private static readonly Dictionary<int, string> TrimAt = new() { [2] = "common", [4] = "uncommon", [6] = "rare" };

    /// <summary>Every trim there is.</summary>
    public static readonly IReadOnlyList<PlateLook> Looks = BuildLooks();

    /// <summary>Every badge there is, in the order they are shown.</summary>
    public static readonly IReadOnlyList<Badge> All = Build();

    public static Badge? Find(string? id) => id is null ? null : All.FirstOrDefault(b => b.Id == id);

    public static PlateLook? FindLook(string? id) => id is null ? null : Looks.FirstOrDefault(l => l.Id == id);

    /// <summary>The duels and tournaments that count for badges now (user, 0.8.4.1, item 4): against Hard computers or people, never against
    /// Gentle ones. A stronger level, when there is one, counts too. A boss fight with "Boss cheats" off never counts, nor a floor cleared with them off (task 5.5), nor anything of a run without mana (user 2026-12-25).</summary>
    public static BadgeHistory Counting(Player player) => new(
        player.Duels.Where(d => d.Opponent != OpponentKind.Gentle && !d.BossCheatsOff && !d.ManaOff && !d.AllOpen).ToArray(),
        (player.Tournaments ?? Array.Empty<TournamentRecord>()).Where(t => t.Gentle != true && !t.AllOpen).ToArray(),
        player.RogueFloorsForBadges ?? player.RogueFloorsCleared, player.GearSetsWorn ?? Array.Empty<string>(), player.CareerDeeds);

    /// <summary>The duels and tournaments played before update 0.8.4.1, when every duel counted. The badges they earned stay. The floors cleared and
    /// the sets worn are the same as in <see cref="Counting"/>: the Roguelike was never split by the counting rules.</summary>
    public static BadgeHistory FromBefore(Player player) => new(
        player.Duels.Where(d => d.BadgeRules == 0 && !d.AllOpen).ToArray(),
        (player.Tournaments ?? Array.Empty<TournamentRecord>()).Where(t => t.Gentle is null && !t.AllOpen).ToArray(),
        player.RogueFloorsForBadges ?? player.RogueFloorsCleared, player.GearSetsWorn ?? Array.Empty<string>(), player.CareerDeeds);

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

    /// <summary>The most damage the player's wizards did to one wizard with ONE cast, in the duels that count now (0 for none): the number the damage badges climb with.</summary>
    public static long DamageDone(Player player) => MostDamage(Counting(player));

    /// <summary>The most the player's wizards healed one wizard with ONE cast, in the duels that count now (0 for none): the number the healing badges climb with.</summary>
    public static long HealingDone(Player player) => MostHealing(Counting(player));

    private static long MostDamage(BadgeHistory h) => h.Duels.Select(d => (long)d.BiggestHit).DefaultIfEmpty(0).Max();

    private static long MostHealing(BadgeHistory h) => h.Duels.Select(d => (long)d.BiggestHeal).DefaultIfEmpty(0).Max();

    private static int Wins(BadgeHistory h) => h.Duels.Count(d => d.Result == DuelResult.Won);

    private static int TournamentWins(BadgeHistory h) => h.Tournaments.Count(t => t.Place == 1 && t.Entrants > 1);

    /// <summary>The boss fights won, known by the eight schools on the other side: no other duel has a shadow wizard among eight in this order.</summary>
    private static IEnumerable<DuelRecord> BossWins(BadgeHistory h) => h.Duels.Where(d => d.Result == DuelResult.Won && d.Against.SequenceEqual(BossFights.Schools));

    private static IEnumerable<DuelRecord> ChallengeWins(BadgeHistory h) => BossWins(h).Where(d => d.BossChallenge);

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
        // The edge of a whole Roguelike run cleared (0.8.4.2).
        looks.Add(new("look.run", "Delver's edge", null, "#8fd6c2", "#f2e29b"));
        // The edges of the boss fights and of career mode (user, 2026-12-29).
        looks.Add(new("look.boss", "Boss edge", null, "#8f5be0", "#ff9ad8"));
        looks.Add(new("look.career", "Storybook edge", null, "#3fa7d6", "#ffd98a"));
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

        // Damage and healing: the biggest hit and heal of the duels that count, healing as much as damage (user, 0.8.4.1, item 4a; 2026-12-22: one hit, not one duel).
        for (int i = 0; i < TotalSteps.Length; i++)
        {
            long step = TotalSteps[i];
            string? rarity = TrimAt.GetValueOrDefault(i);
            string? damageTrim = rarity is null ? null : $"look.damage.{rarity}";
            string? healTrim = rarity is null ? null : $"look.heal.{rarity}";
            all.Add(new($"damage.{step}", DamageNames[i], $"Do {Number(step)} damage to one wizard in one hit.", null,
                h => MostDamage(h) >= step, damageTrim));
            all.Add(new($"heal.{step}", HealingNames[i], $"Heal one wizard for {Number(step)} in one cast.", null,
                h => MostHealing(h) >= step, healTrim));
        }

        // The Roguelike (0.8.4.2): a badge for each arc cleared (arc N is cleared when the floors cleared reach N) and one for all five. Only arc 1 can be
        // cleared now; the rest wait for their floors. Only the whole run unlocks a trim, the Delver's edge; the arc badges have none.
        for (int arc = 1; arc <= ArcNames.Length; arc++)
        {
            int n = arc;
            all.Add(new($"rogue.arc.{n}", ArcNames[n - 1], $"Clear arc {n} of the Roguelike.", null, h => h.RogueFloorsCleared >= n));
        }
        all.Add(new("rogue.run", "Run Conqueror", $"Clear all {ArcNames.Length} arcs of the Roguelike.", null, h => h.RogueFloorsCleared >= ArcNames.Length, "look.run"));

        // A full set of one school's gear worn in a Roguelike run, for each school and each level (0.8.4.2). The set is told in RunGear.FullSchoolSetWorn.
        // They carry no school or trim: the badges page lists the streaks of a school by Badge.School, and these are not streaks.
        foreach (var school in SchoolOrder)
            for (int i = 0; i < GearSetLevels.Length; i++)
            {
                int level = GearSetLevels[i];
                string key = GearSetKey(school, level), name = char.ToUpperInvariant(school[0]) + school[1..];
                all.Add(new($"gear.{key}", SetNames[school][i], $"Wear a full set of level {level} {name} gear in the Roguelike.", null, h => h.WoreSet(key)));
            }

        // The 4 against 8 boss fight (user, 2026-12-29). Fights of before count too, except where Challenge is asked for: that was not written down.
        all.Add(new("boss.win", "Eight Is Plenty", "Win the 4 against 8 boss fight.", null, h => BossWins(h).Any()));
        all.Add(new("boss.win10", "Complaint Department", "Win the boss fight 10 times.", null, h => BossWins(h).Count() >= 10));
        all.Add(new("boss.challenge", "Rule Benders Beware", "Win the boss fight on Challenge.", null, h => ChallengeWins(h).Any()));
        all.Add(new("boss.standing", "Still Standing", "Win the boss fight on Challenge without being knocked out yourself.", null, h => ChallengeWins(h).Any(d => d.TimesDown == 0)));
        all.Add(new("boss.schools", "Substitute Teacher", "Win the boss fight with each of the seven schools.", null, h => SchoolOrder.All(s => BossWins(h).Any(d => d.School == s))));
        all.Add(new("boss.challenge10", "Cheaters Never Prosper", "Win the boss fight on Challenge 10 times.", null, h => ChallengeWins(h).Count() >= 10, "look.boss"));

        // Career mode (user, 2026-12-29).
        var islands = CareerMap.All.Where(p => p.Kind != PlaceKind.Square).ToArray();
        bool Cleared(BadgeHistory h, IEnumerable<CareerPlace> places) => places.All(p => h.Did(CareerDeeds.Cleared(p.Id)));
        all.Add(new("career.first", "Off the Page", "Clear your first island in career mode.", null, h => islands.Any(p => h.Did(CareerDeeds.Cleared(p.Id)))));
        for (int arc = 1; arc <= CareerArcNames.Length; arc++)
        {
            string place = $"arc-{arc}";
            all.Add(new($"career.arc.{arc}", CareerArcNames[arc - 1], $"Clear arc {arc} in career mode.", null, h => h.Did(CareerDeeds.Cleared(place)), arc == CareerArcNames.Length ? "look.career" : null));
        }
        all.Add(new("career.scenic", "Scenic Route", "Clear the three islands you could have skipped.", null, h => Cleared(h, islands.Where(p => p.Optional))));
        all.Add(new("career.all", "No Page Unturned", $"Clear all {islands.Length} islands of career mode.", null, h => Cleared(h, islands)));
        all.Add(new("career.found", "Nosy Neighbor", "Find everyone who is hiding.", null, h => Enumerable.Range(1, CareerArcNames.Length).All(arc => h.Did(CareerDeeds.Found(arc)))));
        all.Add(new("career.late", "Fashionably Late", "Win a fight you joined by running into the circle.", null, h => h.Did(CareerDeeds.Late)));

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
