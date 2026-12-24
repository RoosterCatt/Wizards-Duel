using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Careers;

/// <summary>What a trainer can teach next, and why not now (null = now).</summary>
public sealed record Lesson(Spell Spell, int Points, string? WhyNot);

/// <summary>Spells of career mode: seven trainers, one for each school, and the spell library with the four shelves of no school (sun, star, moon, shadow). One spell point every four levels. The own
/// school costs none, any other shelf one a spell; each shelf is learned in order. A trained spell goes into the deck as often as the worn deck allows.</summary>
public static class CareerSpells
{
    public const int LevelsPerPoint = 4, OtherSchoolPoints = 1;
    public static readonly IReadOnlyList<string> Shelves = new[] { "sun", "star", "moon", "shadow" };

    public static int PointsAt(int level) => level / LevelsPerPoint;
    public static int PointsLeft(Career career) => PointsAt(career.Level) - career.PointsSpent;

    /// <summary>Every spell of this school that is taught, in the order it is learned: by level, cards of one level in the order of the card file.</summary>
    public static IReadOnlyList<Spell> Shelf(ContentPack pack, string school) =>
        pack.Spells.Where(s => Same(s.SchoolId, school) && s.GoesInDecks && s.Fusion is null && !s.ItemOnly && s.VersionOf is null && s.AllowedInPvE && s.Level is >= 1).OrderBy(s => s.Level).ToArray();

    public static bool IsTrained(Career career, string spell) => career.Trained.Contains(spell);
    public static bool IsOwn(Career career, string school) => Same(career.School, school);

    /// <summary>The next spell of the shelf, or null when all of them are learned.</summary>
    public static Lesson? Next(Career career, ContentPack pack, string school)
    {
        var spell = Shelf(pack, school).FirstOrDefault(s => !IsTrained(career, s.Id));
        if (spell is null) return null;
        int points = IsOwn(career, school) ? 0 : OtherSchoolPoints;
        return new Lesson(spell, points, spell.Level > career.Level ? $"You can learn this at level {spell.Level}."
            : PointsLeft(career) < points ? $"You need a spell point. You get one every {LevelsPerPoint} levels." : null);
    }

    /// <summary>The career with the next spell of the shelf learned; the same one when it can not be learned now.</summary>
    public static Career Learn(Career career, ContentPack pack, string school) =>
        Next(career, pack, school) is { WhyNot: null } next
            ? career with { Trained = career.Trained.Append(next.Spell.Id).ToArray(), PointsSpent = career.PointsSpent + next.Points }
            : career;

    /// <summary>Everything the own trainer can teach at this level, at once.</summary>
    public static Career LearnAllOwn(Career career, ContentPack pack)
    {
        for (var next = Learn(career, pack, career.School); !ReferenceEquals(next, career); next = Learn(career, pack, career.School)) career = next;
        return career;
    }

    /// <summary>The cards the deck editor may use: every trained spell as often as the worn deck has room for it, in both piles together, and each found or bought card as often as it is owned.</summary>
    public static IReadOnlyDictionary<string, int> Pool(Career career, ContentPack pack, Deck deck)
    {
        var limits = RunGear.Limits(career.Wizard, pack);
        var pool = deck.Cards.Concat(deck.SideCards).GroupBy(c => c.SpellId).ToDictionary(g => g.Key, g => g.Sum(c => c.Copies));
        foreach (var (id, copies) in career.Cards) pool[id] = Math.Max(pool.GetValueOrDefault(id), copies);
        foreach (var id in career.Trained)
            if (pack.AnySpell(id) is { } spell) pool[id] = Math.Max(pool.GetValueOrDefault(id), DeckRules.CopyLimit(deck, spell, limits) + limits.Treasure);
        return pool;
    }

    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
