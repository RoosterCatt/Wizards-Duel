namespace ArcanaDuel.Art;

/// <summary>One of our places to duel in: a picture 1920 x 1080 of the ground and what stands at the back, without the ring.</summary>
/// <param name="Felt">The colour of the ring's floor there.</param>
public sealed record Place(string Id, string Name, string Felt)
{
    /// <summary>The picture as a JPEG file.</summary>
    public Stream Open() => typeof(Place).Assembly.GetManifestResourceStream($"place.{Id}.jpg") ?? throw new InvalidOperationException($"There is no picture of {Id}.");
}

/// <summary>
/// The places behind a duel. Which one it is never touches the duel: no dice of the duel are used, nothing is told to it. It only follows from the number a duel starts with, so everybody in it
/// sees the same place. The pictures are painted beforehand (docs/new-look-art/source/ui-floors.js).
/// </summary>
public static class Places
{
    public static readonly IReadOnlyList<Place> All =
    [
        new("village", "Inkwell Square", "#1f8a7a"), new("fire", "Toaster Peak", "#8a1020"), new("ice", "Freezer Fjord", "#1a4a9a"), new("storm", "Bathtub Bay", "#2a1080"),
        new("myth", "The Prop Attic", "#7a5a10"), new("life", "Salad Garden", "#1f7a2a"), new("death", "Snoozing Hollow", "#2a2a5a"), new("balance", "Sandbox Desert", "#8a4a1a"),
        new("teapot", "Teapot Terrace", "#8a3a5a"), new("fair", "The Rusty Fairground", "#7a2a3a"), new("farm", "Crooked Fence Farm", "#6a7a1a"), new("market", "Hand-Me-Down Market", "#2a5a8a"),
        new("penny", "Penny Wish Fountain", "#a06a10"), new("manor", "The Slightly Dead Manor", "#3a2a5a"), new("cellar", "The Tangled Cellar", "#5a1a6a"),
        new("kitchen", "The Crackling Kitchen", "#1a5a6a"), new("moon", "The Squeaky Moon", "#3a2a8a"), new("cover", "The Back Cover", "#7a3a52"),
    ];

    public static Place Square => All[0];

    public static Place Of(string id) => All.First(p => p.Id == id);

    /// <summary>The place of the duel that starts with this number.</summary>
    public static Place For(int seed)
    {
        uint x = unchecked((uint)seed * 2654435761u);
        x ^= x >> 15;
        x = unchecked(x * 2246822519u);
        x ^= x >> 13;
        return All[(int)(x % (uint)All.Count)];
    }
}
