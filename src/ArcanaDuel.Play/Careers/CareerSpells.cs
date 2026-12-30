using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Careers;

/// <summary>What a trainer can teach next, and why not now (null = now).</summary>
public sealed record Lesson(Spell Spell, int Points, string? WhyNot);

/// <summary>Spells of career mode: seven trainers, one for each school, and the spell library with the four shelves of no school (sun, star, moon, shadow). One spell point every four levels. The own
/// school costs none, any other shelf one a spell. A school is learned in order; what belongs to no school, or to every school, in any order (<see cref="AnyTime"/>). A trained spell goes into the deck as often as the worn deck allows.</summary>
public static class CareerSpells
{
    public const int LevelsPerPoint = 4, OtherSchoolPoints = 1;
    public static readonly IReadOnlyList<string> Shelves = new[] { "sun", "star", "moon", "shadow" };

    public static int PointsAt(int level) => level / LevelsPerPoint;
    public static int PointsLeft(Career career) => PointsAt(career.Level) - career.PointsSpent;

    /// <summary>The level 0 cards every wizard of this school knows from the start and has in the first deck (user, 2026-12-26): those of the own school on the website, and those it has there for every school
    /// at level 1. How many of each are in the deck is OURS.</summary>
    public static IReadOnlyList<(string Spell, int Copies)> Free(ContentPack pack, string school) => RunPools.Of(pack) is not { } pools ? Array.Empty<(string, int)>()
        : pack.Spells.Where(s => s.GoesInDecks && s.AllowedInPvE && s.VersionOf is null && s.Fusion is null && !s.ItemOnly)
            .Select(s => (s.Id, pools.SchoolPoolLane(school, s.Id) == 0 ? 2 : pools.UniversalSpellLane(s.Id) <= 1 ? 1 : 0)).Where(f => f.Item2 > 0).ToArray();

    /// <summary>The career with its level 0 cards learned; what it did not know yet also goes into the deck, as far as there is room.</summary>
    internal static Career WithFree(Career career, ContentPack pack)
    {
        var fresh = Free(pack, career.School).Where(f => !IsTrained(career, f.Spell)).ToArray();
        if (fresh.Length == 0) return career;
        var (deck, limits) = (career.Wizard.Deck, RunGear.Limits(career.Wizard, pack));
        if (deck is not null)
            foreach (var (id, copies) in fresh)
                for (int n = DeckRules.Copies(deck, id, false); n < copies; n++)
                    if (DeckRules.WhyNotAdd(deck, pack.AnySpell(id)!, false, limits) is null) deck = DeckRules.Add(deck, pack.AnySpell(id)!, false, limits);
        return career with { Trained = career.Trained.Concat(fresh.Select(f => f.Spell)).ToArray(), Wizard = career.Wizard with { Deck = deck } };
    }

    /// <summary>Every spell of this school that is taught, in the order it is learned: by level (the website's level 0 first), cards of one level in the order of the card file.</summary>
    public static IReadOnlyList<Spell> Shelf(ContentPack pack, string school)
    {
        var pools = RunPools.Of(pack);
        return pack.Spells.Where(s => Same(s.SchoolId, school) && s.GoesInDecks && s.Fusion is null && !s.ItemOnly && s.VersionOf is null && s.AllowedInPvE && (s.Level is >= 1 || pools?.SchoolPoolLane(school, s.Id) == 0))
            .OrderBy(s => s.Level ?? 0).ToArray();
    }

    public static bool IsTrained(Career career, string spell) => career.Trained.Contains(spell);
    public static bool IsOwn(Career career, string school) => Same(career.School, school);

    /// <summary>A spell that waits for no other one, only for its level and a spell point: those of the library, and those the website gives every school, at another school's trainer (user, 2026-12-27: "Universal spells should be learnable at any
    /// time. Like, they could just use a spell point. They don't have to train the cards before that"; and 2026-12-30: not above the own level).</summary>
    public static bool AnyTime(Career career, ContentPack pack, Spell spell) =>
        !IsOwn(career, spell.SchoolId) && (Shelves.Contains(spell.SchoolId, StringComparer.OrdinalIgnoreCase) || RunPools.Of(pack)?.UniversalSpellLane(spell.Id) is not null);

    /// <summary>The next spell of the shelf, or null when all of them are learned. The ones for any time come last.</summary>
    public static Lesson? Next(Career career, ContentPack pack, string school)
    {
        var left = Shelf(pack, school).Where(s => !IsTrained(career, s.Id)).ToArray();
        return (left.FirstOrDefault(s => !AnyTime(career, pack, s)) ?? left.FirstOrDefault()) is { } spell ? Costs(career, pack, spell) : null;
    }

    private static Lesson Costs(Career career, ContentPack pack, Spell spell)
    {
        int points = IsOwn(career, spell.SchoolId) ? 0 : OtherSchoolPoints;
        return new Lesson(spell, points, spell.Level > career.Level ? $"You can learn this at level {spell.Level}."
            : PointsLeft(career) < points ? $"You need a spell point. You get one every {LevelsPerPoint} levels." : null);
    }

    /// <summary>What one spell of a shelf takes, and why it can not be learned now; null when it is learned.</summary>
    public static Lesson? LessonOf(Career career, ContentPack pack, Spell spell)
    {
        if (IsTrained(career, spell.Id)) return null;
        var lesson = Costs(career, pack, spell);
        return lesson.WhyNot is not null || AnyTime(career, pack, spell) || Next(career, pack, spell.SchoolId) is not { } next || next.Spell.Id == spell.Id ? lesson : lesson with { WhyNot = $"{next.Spell.Name} comes first." };
    }

    /// <summary>The career with this spell learned; the same one when it can not be learned now.</summary>
    public static Career LearnThis(Career career, ContentPack pack, Spell spell) => LessonOf(career, pack, spell) is { WhyNot: null } lesson
        ? career with { Trained = career.Trained.Append(spell.Id).ToArray(), PointsSpent = career.PointsSpent + lesson.Points } : career;

    /// <summary>The career with the next spell of the shelf learned; the same one when it can not be learned now.</summary>
    public static Career Learn(Career career, ContentPack pack, string school) => Next(career, pack, school) is { } next ? LearnThis(career, pack, next.Spell) : career;

    /// <summary>Everything the own trainer can teach at this level, at once.</summary>
    public static Career LearnAllOwn(Career career, ContentPack pack)
    {
        for (var next = Learn(career, pack, career.School); !ReferenceEquals(next, career); next = Learn(career, pack, career.School)) career = next;
        return career;
    }

    /// <summary>The cards the deck editor may use: every trained spell as often as the worn deck allows (user, 2026-12-25: 4 at most without a bought deck), and each found or bought card as often as it is owned. A trained spell goes
    /// into the treasure cards beside that as often as there is room (user, 2026-12-27: "Treasure cards should not have a limit. Only the main deck").</summary>
    public static IReadOnlyDictionary<string, int> Pool(Career career, ContentPack pack, Deck deck)
    {
        var limits = RunGear.Limits(career.Wizard, pack);
        var pool = deck.Cards.Concat(deck.SideCards).GroupBy(c => c.SpellId).ToDictionary(g => g.Key, g => g.Sum(c => c.Copies));
        foreach (var (id, copies) in career.Cards) pool[id] = Math.Max(pool.GetValueOrDefault(id), copies);
        foreach (var id in career.Trained)
            if (pack.AnySpell(id) is { } spell) pool[id] = Math.Max(pool.GetValueOrDefault(id), DeckRules.CopyLimit(deck, spell, limits));
        return pool;
    }

    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
