namespace ArcanaDuel.Play.Careers;

public enum PlaceKind { Square, School, Universal, Arc }

/// <summary>One place of the career map. <see cref="Needs"/>: the places that must be cleared before it opens (all of them). <see cref="Stretch"/>: the arc it leads to or is, 1 to 5.
/// <see cref="X"/>, <see cref="Y"/>: where it lies on the board of the islands, in shares of its width and height.</summary>
public sealed record CareerPlace(string Id, string Name, PlaceKind Kind, int Stretch, string? School, IReadOnlyList<string> Needs, bool Optional, string? Boss, double X, double Y);

/// <summary>The world of career mode: the user's final map of 2026-12-22 (docs/career-mode-ideas.md). Eighteen places and what opens each.</summary>
public static class CareerMap
{
    public const string Square = "square";

    public static IReadOnlyList<CareerPlace> All { get; } = new[]
    {
        new CareerPlace(Square, "Inkwell Square", PlaceKind.Square, 1, null, Array.Empty<string>(), false, null, 0.50, 0.50),
        School("toaster-peak", "Toaster Peak", 1, "fire", 0.22, 0.42), School("freezer-fjord", "Freezer Fjord", 1, "ice", 0.32, 0.27),
        Arc(1, "The Slightly Dead Manor", 0.13, 0.15, "toaster-peak", "freezer-fjord"),
        School("bathtub-bay", "Bathtub Bay", 2, "storm", 0.66, 0.25, "arc-1"), School("prop-attic", "The Prop Attic", 2, "myth", 0.47, 0.23, "arc-1"),
        Universal("rusty-fairground", "The Rusty Fairground", 2, true, "rogue.popcorn-colossus", 0.36, 0.05, "freezer-fjord", "prop-attic"),
        Arc(2, "The Tangled Cellar", 0.60, 0.03, "bathtub-bay", "prop-attic", "arc-1"),
        School("salad-garden", "Salad Garden", 3, "life", 0.74, 0.42, "arc-2"), School("snoozing-hollow", "Snoozing Hollow", 3, "death", 0.70, 0.66, "arc-2"),
        Universal("teapot-terrace", "Teapot Terrace", 3, true, "rogue.tea-kettle-tyrant", 0.84, 0.20, "bathtub-bay", "salad-garden"),
        Arc(3, "The Crackling Kitchen", 0.88, 0.56, "salad-garden", "snoozing-hollow", "arc-2"),
        School("sandbox-desert", "Sandbox Desert", 4, "balance", 0.38, 0.78, "arc-3"),
        Universal("crooked-fence-farm", "Crooked Fence Farm", 4, false, "rogue.lawnmower-wolverine", 0.60, 0.87, "sandbox-desert", "snoozing-hollow"),
        Universal("hand-me-down-market", "Hand-Me-Down Market", 4, true, "rogue.mothball-mammoth", 0.17, 0.64, "sandbox-desert", "toaster-peak"),
        Arc(4, "The Squeaky Moon", 0.42, 0.95, "sandbox-desert", "crooked-fence-farm", "arc-3"),
        Universal("penny-wish-fountain", "Penny Wish Fountain", 5, false, "rogue.scales-of-justice-sphinx", 0.24, 0.90, "arc-4"),
        Arc(5, "The Back Cover", 0.10, 0.80, "penny-wish-fountain", "arc-4"),
    };

    private static CareerPlace School(string id, string name, int stretch, string school, double x, double y, params string[] needs) =>
        new(id, name, PlaceKind.School, stretch, school, needs, false, "boss." + school, x, y);
    private static CareerPlace Universal(string id, string name, int stretch, bool optional, string boss, double x, double y, params string[] needs) =>
        new(id, name, PlaceKind.Universal, stretch, null, needs, optional, boss, x, y);
    private static CareerPlace Arc(int number, string name, double x, double y, params string[] needs) =>
        new(ArcId(number), name, PlaceKind.Arc, number, null, needs, false, null, x, y);

    public static string ArcId(int number) => $"arc-{number}";

    public static CareerPlace For(string id) => All.FirstOrDefault(p => p.Id == id) ?? throw new ArgumentException($"There is no place '{id}'.", nameof(id));

    public static bool Knows(string? id) => All.Any(p => p.Id == id);

    /// <summary>What is still to be cleared before the place opens.</summary>
    public static IReadOnlyList<CareerPlace> Missing(Career career, string place) => For(place).Needs.Where(n => !career.IsCleared(n)).Select(For).ToArray();

    public static bool IsOpen(Career career, string place) => Missing(career, place).Count == 0;

    /// <summary>The first arc the wizard has not cleared, 1 to 5; 5 as well when all are.</summary>
    public static int NextArc(Career career) => Enumerable.Range(1, 5).FirstOrDefault(n => !career.IsCleared(ArcId(n)), 5);

    /// <summary>True when every place that has to be cleared is (the three optional islands do not count).</summary>
    public static bool IsComplete(Career career) => career.IsCleared(ArcId(5));
}
