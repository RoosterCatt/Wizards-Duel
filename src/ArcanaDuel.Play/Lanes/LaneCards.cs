using System.Text.Json;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Lanes;

/// <summary>A monster as a card of the lanes: the character of the card file it is, what it costs in pips, its health here and its damage here in percent of what its spells say.</summary>
public sealed record LaneCard(string Id, int Cost, int Health, int Damage, LaneKind Kind = LaneKind.Attack)
{
    /// <summary>The attacks and the helps it has when they are not the usual ones of its school and kind (user, 2026-12-30: "any monsters that are the same school and the same pip cost should have some level of variety"): "3x fire.spark".</summary>
    public IReadOnlyList<string> Hits { get; init; } = [];
    public IReadOnlyList<string> Helps { get; init; } = [];
    /// <summary>The two lists are all it has, also when one is empty (<see cref="LaneNumbers"/>).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Whole { get; init; }
}

/// <summary>The monster cards and the guards of Monster Lanes (user, 2026-12-29). The numbers only count in this mode; they are made by tools/lane-measure, so two monsters of the same cost win about half of their duels
/// against each other.</summary>
public static class LaneCards
{
    /// <summary>Three guards with ten points together (user).</summary>
    public const int GuardPoints = 10, GuardPlaces = 3;
    /// <summary>The cards a deck has.</summary>
    public const int DeckSize = 8;

    /// <summary>Every monster, the cheapest first.</summary>
    public static IReadOnlyList<LaneCard> All => LaneNumbers.Now.Monsters;
    public static LaneCard Of(string id) => LaneNumbers.Now.Monster[id];
    public static bool Has(string id) => LaneNumbers.Now.Monster.ContainsKey(id);

    internal static readonly JsonSerializerOptions s_read = new() { PropertyNameCaseInsensitive = true, Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };

    /// <summary>Everybody one can fight in the tower is a monster card; not the spider queen's three other forms, she is one already.</summary>
    public static bool IsMonster(CharacterDef c) => c is { Roguelike: not null, Build.Deck: not null } && !(c.Id.EndsWith("-spindle-silk", StringComparison.Ordinal) && c.Id != "rogue.queen-spindle-silk");

    public static int GuardCost(MinionKind kind) => LaneMinions.Of(kind.Id).Cost;

    /// <summary>It takes health, at once or over some rounds.</summary>
    internal static bool Hurts(Spell s) => s.AllEffects.Any(e => e is DamageEffect or DotEffect);

    public static bool IsAttacker(MinionKind kind) => LaneMinions.Of(kind.Id).Kind == LaneKind.Attack;
}

/// <summary>What a player brings into a match: the school of the wizard (with its ready-made deck), the guards and the monsters.</summary>
public sealed record LaneDeck(string School, IReadOnlyList<string> Guards, IReadOnlyList<string> Monsters)
{
    /// <summary>The side spells (<see cref="LaneSpells"/>). A deck from before there were any has the starter set.</summary>
    public IReadOnlyList<string> Spells { get; init; } = LaneSpells.Starter;

    /// <summary>What everybody has at first.</summary>
    public static LaneDeck Starter(string school = "fire") => new(school, ["minion.guard-3", "minion.fairy", "minion.pack-rat"],
        ["rogue.candlewick-scout", "rogue.coupon-bandit", "rogue.snowshoe-crab", "rogue.captains-third-chicken", "rogue.overwatered-fern", "rogue.thunder-thump-gorilla", "rogue.living-room-rug-shark", "rogue.lord-deadly-berry"]);

    /// <summary>Why this can not be played, in plain words, or null.</summary>
    public string? WhyNot(ContentPack pack)
    {
        if (!DuelSetup.IsMainSchool(School)) return "Pick a school for your wizard.";
        if (Monsters.Count != LaneCards.DeckSize) return $"Your deck needs {LaneCards.DeckSize} monsters. It has {Monsters.Count}.";
        if (Monsters.Distinct().Count() != Monsters.Count) return "The same monster is in your deck twice.";
        if (Monsters.Any(m => !LaneCards.Has(m))) return "Your deck has a monster that does not exist.";
        if (Spells.Count != LaneSpells.DeckSize) return $"Your side deck needs {LaneSpells.DeckSize} spells. It has {Spells.Count}.";
        if (Spells.Distinct().Count() != Spells.Count) return "The same side spell is there twice.";
        if (Spells.Any(s => !LaneSpells.Has(s))) return "Your side deck has a spell that does not exist.";
        if (Guards.Count > LaneCards.GuardPlaces) return $"You can have {LaneCards.GuardPlaces} minions at most.";
        if (Guards.Distinct().Count() != Guards.Count) return "The same minion is there twice.";
        if (Guards.Any(g => pack.Minions.All(m => m.Id != g)) || TeamGuard is { Length: > 0 } one && pack.Minions.All(m => m.Id != one || LaneCards.GuardCost(m) > LaneCards.GuardPoints)) return "One of your minions does not exist.";
        int points = Guards.Sum(g => LaneCards.GuardCost(pack.Minions.First(m => m.Id == g)));
        return points > LaneCards.GuardPoints ? $"Your minions cost {points} points. You have {LaneCards.GuardPoints}." : null;
    }

    /// <summary>The one guard for two against two: null = the first of <see cref="Guards"/>, "" = none.</summary>
    public string? TeamGuard { get; init; }

    /// <summary>The deck as it is played in a team: with one guard.</summary>
    public LaneDeck ForTeam() => this with { Guards = (TeamGuard ?? Guards.FirstOrDefault()) is { Length: > 0 } one ? [one] : [] };

    /// <summary>
    /// The deck with only what this player may play: whoever is not theirs makes room for the starter monsters (cards are collected; and once "Unlock everything" is off again, what it opened is closed). The same deck when
    /// everything in it is theirs.
    /// </summary>
    public LaneDeck With(Func<string, bool> owns)
    {
        ArgumentNullException.ThrowIfNull(owns);
        if (Monsters.All(owns)) return this;
        var mine = Monsters.Where(owns).ToList();
        foreach (string id in Starter().Monsters) if (mine.Count < Monsters.Count && !mine.Contains(id)) mine.Add(id);
        return this with { Monsters = mine };
    }

    /// <summary>What a player begins with (user, 2026-12-29). In a team: the points their guard does not cost. One against one: five pips, and with <paramref name="saved"/> one more for every point that was not spent.</summary>
    public int FirstPips(ContentPack pack, bool team, bool saved)
    {
        int left = LaneCards.GuardPoints - Guards.Sum(g => LaneCards.GuardCost(pack.Minions.First(m => m.Id == g)));
        return Math.Min(LaneRules.MostPips, team ? left * LaneRules.Pip : LaneRules.FirstPips + (saved ? left * LaneRules.Pip : 0));
    }

    /// <summary>The one guard a computer brings into a team, by chance.</summary>
    public static string RandomGuard(ContentPack pack, int seed)
    {
        var all = pack.Minions.Where(m => LaneCards.GuardCost(m) <= LaneCards.GuardPoints).ToArray();
        return all[Math.Min((int)(new SeededRandom(seed).NextDouble() * all.Length), all.Length - 1)].Id;
    }

    /// <summary>Four decks by chance for two against two.</summary>
    public static LaneDeck[] RandomTeams(ContentPack pack, int seed) =>
        Enumerable.Range(0, 4).Select(i => Random(pack, unchecked(seed * 31 + 5 + i)) with { Guards = [RandomGuard(pack, unchecked(seed * 37 + i))] }).ToArray();

    /// <summary>A whole deck by chance: for the computer, and for "Surprise me". Always with something cheap in it.</summary>
    /// <param name="owns">Only monsters of this player.</param>
    public static LaneDeck Random(ContentPack pack, int seed, string? school = null, Func<string, bool>? owns = null)
    {
        var dice = new SeededRandom(seed);
        int Roll(int of) => Math.Min((int)(dice.NextDouble() * of), of - 1);
        school ??= Spell.SevenSchools[Roll(Spell.SevenSchools.Count)];
        var monsters = new List<string>();
        // Two cheap ones, three from the middle, two dear ones and one of any cost.
        foreach (var (from, to, many) in new[] { (1, 2, 2), (3, 4, 3), (5, 7, 2), (1, 9, 1) })
            for (int i = 0; i < many; i++)
            {
                // Two of a kind at most, as long as it can be: a mixed deck.
                var free = LaneCards.All.Where(c => c.Cost >= from && c.Cost <= to && !monsters.Contains(c.Id)).ToArray();
                if (owns is not null && free.Where(c => owns(c.Id)).ToArray() is var mine && (free = mine).Length == 0) free = LaneCards.All.Where(c => owns(c.Id) && !monsters.Contains(c.Id)).ToArray();
                if (free.Length == 0 && owns is null) free = LaneCards.All.Where(c => !monsters.Contains(c.Id)).ToArray();        // only with the player's own costs
                if (free.Length == 0) break;
                if (free.Where(c => monsters.Count(m => LaneCards.Of(m).Kind.Group() == c.Kind.Group()) < 2).ToArray() is { Length: > 0 } mixed) free = mixed;
                monsters.Add(free[Roll(free.Length)].Id);
            }
        var guards = new List<string>();
        int left = LaneCards.GuardPoints;
        while (guards.Count < LaneCards.GuardPlaces)
        {
            int others = LaneCards.GuardPlaces - guards.Count - 1;
            var free = pack.Minions.Where(m => !guards.Contains(m.Id) && LaneCards.GuardCost(m) <= left - others).ToArray();
            if (free.Length == 0 && (free = pack.Minions.Where(m => !guards.Contains(m.Id) && LaneCards.GuardCost(m) <= left).ToArray()).Length == 0) break;
            // The last one takes what is left of the points as well as it can.
            if (others == 0) free = free.Where(m => LaneCards.GuardCost(m) == free.Max(LaneCards.GuardCost)).ToArray();
            var one = free[Roll(free.Length)];
            guards.Add(one.Id);
            left -= LaneCards.GuardCost(one);
        }
        // Always one that heals and one that hurts, neither of them dear.
        var spells = new List<string>();
        void Take(Func<LaneSpell, bool> which) { var free = LaneSpells.All.Where(s => !spells.Contains(s.Id) && which(s)).ToArray(); spells.Add(free[Roll(free.Length)].Id); }
        Take(s => s.Heals && s.Cost <= 2);
        Take(s => s.Effect is DamageEffect && s.Cost <= 2);
        while (spells.Count < LaneSpells.DeckSize) Take(_ => true);
        return new LaneDeck(school, guards, monsters) { Spells = spells };
    }
}
