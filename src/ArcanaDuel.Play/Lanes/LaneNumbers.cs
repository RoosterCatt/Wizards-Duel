using System.Text.Json;
using ArcanaDuel.Content;

namespace ArcanaDuel.Play.Lanes;

/// <summary>
/// The monsters and minions of Monster Duels as they count now: the game's own (lane-cards.json, lane-minions.json), or with the player's changes from the website (user, 2026-12-30: "more customizable for myself incase I
/// wanted to change things"). The file is <c>Documents/WizardsDuel/monster-duels.json</c>; it names only what was changed, each one whole. Only a match on one computer takes the changes: with others everybody needs the same
/// numbers, so there it is always <see cref="Standard"/>.
/// </summary>
public sealed class LaneNumbers
{
    public const string FileFormat = "wizardsduel-monster-duels";

    /// <summary>A line of the file, before anybody has looked at it.</summary>
    private sealed record Page(string? Format, int Version, IReadOnlyList<JsonElement>? Monsters, IReadOnlyList<JsonElement>? Minions);

    private LaneNumbers(IReadOnlyList<LaneCard> monsters, IReadOnlyList<LaneMinion> minions, IReadOnlyList<string> left) => (Monsters, Minions, Left) = (monsters, minions, left);

    public IReadOnlyList<LaneCard> Monsters { get; }
    public IReadOnlyList<LaneMinion> Minions { get; }
    /// <summary>Why something in the file was left out, one line each.</summary>
    public IReadOnlyList<string> Left { get; }

    /// <summary>All that count, the cheapest first, and by id.</summary>
    internal sealed class Table(IReadOnlyList<LaneCard> monsters, IReadOnlyList<LaneMinion> minions)
    {
        public IReadOnlyList<LaneCard> Monsters { get; } = monsters;
        public IReadOnlyList<LaneMinion> Minions { get; } = minions;
        public IReadOnlyDictionary<string, LaneCard> Monster { get; } = monsters.ToDictionary(c => c.Id);
        public IReadOnlyDictionary<string, LaneMinion> Minion { get; } = minions.ToDictionary(m => m.Id);
    }

    private static readonly Lazy<Table> s_standard = new(() => new(Read<LaneCard>("lane-cards.json"), Read<LaneMinion>("lane-minions.json")));
    private static volatile Table? s_own;
    /// <summary>The game's own.</summary>
    internal static Table Standard => s_standard.Value;
    internal static Table Now => s_own ?? Standard;

    /// <summary>Takes these changes, or null for the game's own numbers. Cards made with <see cref="LanePack.Make(ContentPack)"/> before keep what they had: make them again.</summary>
    public static void Use(LaneNumbers? mine) => s_own = mine is null || mine.Monsters.Count + mine.Minions.Count == 0 ? null : new(
        Standard.Monsters.Select(c => mine.Monsters.FirstOrDefault(m => m.Id == c.Id) ?? c).OrderBy(c => c.Cost).ToArray(),
        Standard.Minions.Select(c => mine.Minions.FirstOrDefault(m => m.Id == c.Id) ?? c).OrderBy(c => c.Cost).ToArray());

    public static string DefaultPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "WizardsDuel", "monster-duels.json");

    /// <summary>The changes of a file, or null when it is not one. A monster or minion in it that can not be played stays as the game has it (<see cref="Left"/>).</summary>
    public static LaneNumbers? Parse(string text, ContentPack pack)
    {
        ArgumentNullException.ThrowIfNull(pack);
        Page? page;
        try { page = JsonSerializer.Deserialize<Page>(text, LaneCards.s_read); }
        catch (JsonException) { return null; }
        if (page is not { Format: FileFormat, Version: 1 }) return null;
        var left = new List<string>();
        var known = MinionSpells(pack);
        return new(Fine<LaneCard>(page.Monsters, c => c.Id, c => WhyNot(c, pack), left).Select(c => c with { Whole = true }).ToArray(), Fine<LaneMinion>(page.Minions, m => m.Id, m => WhyNot(m, pack, known), left), left);
    }

    /// <summary>The spells the page offers: a monster or a minion may have this one.</summary>
    internal static bool Fits(ContentPack pack, string id) => pack.AnySpell(id) is { } s && (LanePack.Simple(s) || s_theirs.Value.Contains(id));
    /// <summary>What the monsters have here that is not a simple spell: the ones chosen for them.</summary>
    private static readonly Lazy<HashSet<string>> s_theirs = new(() => Enum.GetValues<LaneKind>().SelectMany(LanePack.Helps)
        .Concat(Standard.Monsters.SelectMany(c => c.Hits.Concat(c.Helps)).Select(t => LanePack.Copies(t)!.SpellId)).ToHashSet(StringComparer.Ordinal));
    /// <summary>What a minion may have beside the simple ones: every spell a minion has here or in the other modes.</summary>
    internal static HashSet<string> MinionSpells(ContentPack pack) =>
        Standard.Minions.SelectMany(m => m.Spells).Select(Bare).Concat(pack.Minions.SelectMany(m => m.Ways).SelectMany(w => w).SelectMany(s => s.Spells).Select(s => s.Id)).ToHashSet(StringComparer.Ordinal);
    internal static string Bare(string spell) => spell.StartsWith("self:", StringComparison.Ordinal) ? spell[5..] : spell;

    private static T[] Fine<T>(IReadOnlyList<JsonElement>? lines, Func<T, string?> id, Func<T, string?> whyNot, List<string> left) where T : class
    {
        var fine = new Dictionary<string, T>(StringComparer.Ordinal);
        foreach (var line in lines ?? [])
        {
            T? one = null;
            try { one = line.Deserialize<T>(LaneCards.s_read); } catch (JsonException) { }
            if (one is null || id(one) is not { } name) left.Add("A line that can not be read.");
            else if (whyNot(one) is { } why) left.Add($"{name}: {why}");
            else fine[name] = one;
        }
        return fine.Values.ToArray();
    }

    private static string? WhyNot(LaneCard c, ContentPack pack)
    {
        if (!Standard.Monster.ContainsKey(c.Id)) return "there is no such monster.";
        if (Range(c.Cost, 9, c.Health, c.Damage) is { } why) return why;
        if (!Enum.IsDefined(c.Kind)) return "there is no such type.";
        if (c.Hits is null || c.Helps is null || c.Hits.Count is 0 or > 12 || c.Helps.Count > 12) return "it needs one attack, and at most 12 attacks and 12 other spells.";
        foreach (var (spells, hurts) in new[] { (c.Hits, true), (c.Helps, false) })
            foreach (string text in spells)
            {
                if (LanePack.Copies(text) is not { Copies: >= 1 and <= 4 } card) return $"\"{text}\" is not one to four copies of a spell.";
                if (!Fits(pack, card.SpellId)) return $"it can not have {card.SpellId}.";
                if (LaneCards.Hurts(pack.AnySpell(card.SpellId)!) != hurts) return $"{card.SpellId} stands in the wrong list.";
            }
        return null;
    }

    private static string? WhyNot(LaneMinion m, ContentPack pack, HashSet<string> known)
    {
        if (!Standard.Minion.ContainsKey(m.Id)) return "there is no such minion.";
        if (Range(m.Cost, LaneCards.GuardPoints, m.Health, m.Power) is { } why) return why;
        if (!Enum.IsDefined(m.Kind) || m.Kind.IsBoss()) return "there is no such type.";
        if (m.Spells is null || m.Spells.Count is 0 or > 12) return "it needs 1 to 12 spells.";
        return m.Spells.FirstOrDefault(s => s is null || !(known.Contains(Bare(s)) || Fits(pack, Bare(s)))) is var bad && m.Spells.Any(s => s is null || s == bad) ? $"it can not have {bad ?? "nothing"}." : null;
    }

    private static string? Range(int cost, int most, int health, int power) =>
        cost < 1 || cost > most ? $"the cost has to be 1 to {most}." : health is < 1 or > 20000 ? "the health has to be 1 to 20000." : power is < 1 or > 5000 ? "the power has to be 1 to 5000." : null;

    private static T[] Read<T>(string name)
    {
        using var file = typeof(LaneNumbers).Assembly.GetManifestResourceStream(name) ?? throw new InvalidOperationException($"{name} is missing.");
        return JsonSerializer.Deserialize<T[]>(file, LaneCards.s_read)!;
    }
}
