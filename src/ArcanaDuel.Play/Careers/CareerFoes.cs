using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Careers;

/// <summary>Enemies of career mode at every level. The roguelike's creatures each have a small band of levels; inside it a creature is itself. Outside it (<see cref="SeatPlan.FoeLevel"/>) it keeps its name, school and
/// drawing, and takes the numbers its kind has at the wanted level in the roguelike, and a deck made by the rule the roguelike's decks were made by (tools/roster_decks.py): the ten attacks and six other
/// cards of its school with the highest level up to its own, two of each. Nothing is rolled here, so every computer builds the same enemy.</summary>
public static class CareerFoes
{
    /// <summary>How many of the nearest creatures of a school one is picked from.</summary>
    public const int Near = 4;
    /// <summary>The chance that an enemy of a school island is of another school.</summary>
    public const double StrangerChance = 0.25;

    private static IEnumerable<CharacterDef> Of(ContentPack pack, RoguelikeKind kind) =>
        pack.Characters.Where(c => c.Roguelike?.Kind == kind && c.Build.Deck is not null && !RunEnemies.IsBossSeat(c.Id));

    /// <summary>The boss of an island is always as strong as a miniboss of the roguelike, also when the creature is an elite there; and it is met nowhere else in a career.</summary>
    private static readonly HashSet<string> Bosses = CareerMap.All.Where(p => p.Kind != PlaceKind.Arc && p.Boss is not null).Select(p => p.Boss!).ToHashSet();

    private static int Apart(CharacterDef c, int level) =>
        c.Roguelike is not { } r ? Math.Abs(level - c.Build.Level) : level < r.BandFrom ? r.BandFrom - level : level > r.BandTo ? level - r.BandTo : 0;

    /// <summary>A creature of the school and kind for this level: one of the <see cref="Near"/> nearest (a school without one of the kind gives the nearest of any school).</summary>
    public static string At(ContentPack pack, string? school, RoguelikeKind kind, int level, double roll, IReadOnlyCollection<string>? taken = null)
    {
        var all = Of(pack, kind).Where(c => !Bosses.Contains(c.Id)).ToArray();
        var some = school is null ? all : all.Where(c => string.Equals(c.Build.SchoolId, school, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (some.Length == 0) some = all;
        if (taken is { Count: > 0 } && some.Where(c => !taken.Contains(c.Id)).ToArray() is { Length: > 0 } free) some = free;
        var near = some.OrderBy(c => Apart(c, level)).Take(Near).ToArray();         // stable: the card file's order among equals
        return near[Math.Min((int)(roll * near.Length), near.Length - 1)].Id;
    }

    /// <summary>The level a seat needs: null when the creature has it in its own band.</summary>
    public static int? LevelFor(ContentPack pack, string id, int level) => pack.CharacterById(id) is { Roguelike: { } r } && (r.Kind == RoguelikeKind.Miniboss || !Bosses.Contains(id)) && level >= r.BandFrom && level <= r.BandTo ? null : level;

    /// <summary>The seat's creature as it stands in the duel: itself, or at <see cref="SeatPlan.FoeLevel"/>.</summary>
    public static CharacterDef Seated(ContentPack pack, SeatPlan seat)
    {
        var def = pack.CharacterById(seat.Character!);
        return seat.FoeLevel is { } level ? def with { Build = At(pack, def, level) } : def;
    }

    private static CharacterBuild At(ContentPack pack, CharacterDef def, int level)
    {
        var kind = def.Roguelike?.Kind ?? RoguelikeKind.Miniboss;            // a school's own boss fights an island as the roguelike's minibosses do
        if (kind == RoguelikeKind.Boss || Bosses.Contains(def.Id)) kind = RoguelikeKind.Miniboss;
        var like = Of(pack, kind).OrderBy(c => Math.Abs(c.Build.Level - level)).ThenBy(c => c.Build.Level).First().Build;
        double own = like.BaseResist.GetValueOrDefault(like.SchoolId), weak = like.BaseResist.Values.Where(v => v < 0).DefaultIfEmpty(0).Min();
        var resist = def.Build.BaseResist.ToDictionary(r => r.Key, r => r.Key == def.Build.SchoolId ? own : r.Value < 0 ? weak : r.Value > 0 ? Math.Min(r.Value, Math.Max(0, own)) : 0);
        return def.Build with
        {
            Level = level, BaseMaxHealth = Health(pack, kind, level), BaseStartingPips = like.BaseStartingPips, BaseStartingPowerPips = like.BaseStartingPowerPips, BasePowerPipChance = like.BasePowerPipChance,
            BaseCritRating = like.BaseCritRating, BaseBlockRating = like.BaseBlockRating, BaseCritChance = like.BaseCritChance, BaseBlockChance = like.BaseBlockChance, BasePierce = like.BasePierce,
            BaseHealingOut = like.BaseHealingOut, BaseHealingIn = like.BaseHealingIn, BaseDamageBoost = like.BaseDamageBoost, BaseAccuracyBonus = like.BaseAccuracyBonus, BaseResist = resist,
            Deck = DeckAt(pack, def.Build, kind, level),
        };
    }

    /// <summary>The health of a creature of this kind at this level: on the line between the two of the roguelike next below it and the two next above it. Below the first of its kind it shrinks with the level.</summary>
    public static int Health(ContentPack pack, RoguelikeKind kind, int level)
    {
        var steps = Of(pack, kind).GroupBy(c => c.Build.Level).Select(g => (Level: (double)g.Key, Health: g.Average(c => (double)c.Build.BaseMaxHealth))).OrderBy(s => s.Level).ToArray();
        var below = steps.Where(s => s.Level <= level).TakeLast(2).ToArray();
        var above = steps.Where(s => s.Level > level).Take(2).ToArray();
        double health;
        if (below.Length == 0) health = Math.Max(55, steps[0].Health * level / steps[0].Level);
        else if (above.Length == 0) health = below.Average(s => s.Health);
        else
        {
            var (a, b) = ((Level: below.Average(s => s.Level), Health: below.Average(s => s.Health)), (Level: above.Average(s => s.Level), Health: above.Average(s => s.Health)));
            health = a.Health + (b.Health - a.Health) * (level - a.Level) / (b.Level - a.Level);
        }
        return Math.Max(55, (int)Math.Floor(health / 5 + 0.5) * 5);
    }

    private static Deck DeckAt(ContentPack pack, CharacterBuild who, RoguelikeKind kind, int level)
    {
        bool Plain(Spell s) => s is { VersionOf: null, Fusion: null, ShadowPips: 0, UsedUp: false, Better: null, ItemOnly: false } && s.SchoolPips.Count == 0 && s.Shares.Count == 0 && s.SelfHits.Count == 0
            && s.Mode is not (TargetMode.SelectedEnemies or TargetMode.SelectedAllies);
        var eligible = pack.Spells.Where(s => string.Equals(s.SchoolId, who.SchoolId, StringComparison.OrdinalIgnoreCase) && s.Level is >= 0 && s.Level <= level && Plain(s) && s.AllowedInPvP && s.AllowedInPvE
            && (kind == RoguelikeKind.Miniboss || !s.Summons.Any())).ToArray();
        var highest = eligible.OrderByDescending(s => s.Level).ToArray();
        var chosen = highest.Where(s => s.IsDamaging).Take(10).Concat(highest.Where(s => !s.IsDamaging).Take(6)).ToArray();
        if (!chosen.Any(s => s.IsDamaging)) return who.Deck!;
        var copies = chosen.ToDictionary(s => s.Id, s => s.MaxCopies == 1 ? 1 : 2);
        for (int before = -1; copies.Values.Sum() < 10 && before != copies.Values.Sum();)
        {
            before = copies.Values.Sum();
            foreach (var s in chosen) if (copies.Values.Sum() < 10 && s.MaxCopies != 1 && copies[s.Id] < 4) copies[s.Id]++;
        }
        return who.Deck! with { Cards = chosen.Select(s => new DeckCard(s.Id, copies[s.Id])).ToArray(), SideCards = Array.Empty<DeckCard>() };
    }
}
