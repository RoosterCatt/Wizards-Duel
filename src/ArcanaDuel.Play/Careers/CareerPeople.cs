using ArcanaDuel.Content;

namespace ArcanaDuel.Play.Careers;

/// <summary>Who lives in the houses of a deep place (user, 2026-12-25: "the school wizards go inside", with secret trainers and sellers in some). A house says it in <see cref="LaidThing.Home"/>.</summary>
public static class CareerPeople
{
    /// <summary>The one who lives in a house, where they stand in its room. Null = nobody is home.</summary>
    public static WalkSpot? In(string room, string? home, string? place = null)
    {
        if (Of(home, place) is not { } who) return null;
        var at = PlaceLayout.Of(room).Person;
        return who with { X = at.X, Z = at.Z, Turn = at.Turn };
    }

    /// <summary>What somebody is, without a place to stand. "world-door" is the way out of that place: it stands in the big building (user, 2026-12-25).</summary>
    public static WalkSpot? Of(string? home, string? place = null)
    {
        if (home is null) return null;
        int cut = home.LastIndexOf('-');
        string tail = cut < 0 ? "" : home[(cut + 1)..];
        if (home.StartsWith("trainer-", StringComparison.Ordinal))
            return Enumerable.Range(0, CareerWalk.TrainerRow.Count).Where(i => CareerWalk.TrainerRow[i] == tail).Select(i => new WalkSpot(SpotKind.Trainer, i, 0, 0, School: tail)).FirstOrDefault();
        bool secret = int.TryParse(tail, out int number) && number is >= 1 and <= CareerSecrets.Each;
        return home switch
        {
            "library" => new WalkSpot(SpotKind.Library, 0, 0, 0),
            "world-door" => new WalkSpot(place == CareerMap.Square ? SpotKind.Board : SpotKind.Exit, 0, 0, 0),
            "decks" => new WalkSpot(SpotKind.Decks, 0, 0, 0),
            "potions" => new WalkSpot(SpotKind.Potions, 0, 0, 0),
            _ when secret && home.StartsWith("secret-trainer-", StringComparison.Ordinal) => new WalkSpot(SpotKind.SecretTrainer, number, 0, 0),
            _ when secret && home.StartsWith("secret-seller-", StringComparison.Ordinal) => new WalkSpot(SpotKind.SecretSeller, number, 0, 0),
            _ => null,
        };
    }

    /// <summary>The house whose windows shine blue: the own trainer has a spell to learn now. Null = none.</summary>
    public static string? News(Career career, ContentPack pack) => CareerSpells.Next(career, pack, career.School) is { WhyNot: null } ? "trainer-" + career.School : null;

    /// <summary>True for the same one, wherever they stand now.</summary>
    public static bool Same(WalkSpot? a, WalkSpot? b) => a is not null && b is not null && a.Kind == b.Kind && a.Number == b.Number;
}
