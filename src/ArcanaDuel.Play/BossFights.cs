using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play;

/// <summary>How hard the boss fight is: the numbers of the bosses (boss-4v8.md). Saved with the last choices: new values only at the end.</summary>
public enum BossMode { Standard, Challenge }

/// <summary>What the boss fight page asks (0.8.3).</summary>
public sealed record BossChoices
{
    /// <summary>The player's school, one of the seven main ones.</summary>
    public string School { get; init; } = "fire";
    /// <summary>The player's deck; null or one of another school = a ready-made one.</summary>
    public Deck? Deck { get; init; }
    public BossMode Mode { get; init; }
    /// <summary>The three computer helpers as the player set them: places (0, 1) to (0, 3). Unset ones are random, as in a duel.</summary>
    public IReadOnlyList<ComputerPick>? Helpers { get; init; }
    /// <summary>The time to choose and the wizard stats come from here (the bosses keep their own numbers).</summary>
    public GameRules Rules { get; init; } = new();
    public int? Seed { get; init; }
    public string? PlayerName { get; init; }
    public string? PlayerBadge { get; init; }
    public string? PlayerLook { get; init; }
    public IReadOnlyList<Deck>? HomeMade { get; init; }
    /// <summary>The gear of the player, as in <see cref="DuelChoices.Gear"/>. The bosses keep their own.</summary>
    public DuelGear? Gear { get; init; }
}

/// <summary>One boss fight in the list of boss fights (0.8.4.1, item 1): what the duel screen's Boss fights button and the lobby's Boss fights tab
/// show. Both games read <see cref="BossFights.List"/>; a new fight is a new entry there, with its own page or lobby mode behind it.</summary>
/// <param name="Id">Short and stable: "4v8".</param>
/// <param name="Title">"4 against 8".</param>
/// <param name="About">A sentence or two for the list.</param>
/// <param name="Bosses">The schools of the bosses in their places (the first team of four, then the second), for the medallions.</param>
public sealed record BossFightEntry(string Id, string Title, string About, IReadOnlyList<string> Bosses);

/// <summary>
/// The 4 against 8 boss fight (boss-4v8.md): the player and three computer helpers at level 150 against eight bosses in two teams of four that
/// take turns. Against the computer, so the rules of PvE; the wizards start (OURS). The bosses are characters of the card file,
/// <c>boss.&lt;school&gt;</c> for standard and <c>boss.&lt;school&gt;.challenge</c> for challenge.
/// </summary>
public static class BossFights
{
    /// <summary>The level of the four wizards (the fight is at the top of the game, OURS: our levels go to 180).</summary>
    public const int Level = 150;

    /// <summary>The wizards' side.</summary>
    public const int Wizards = 4;

    /// <summary>The eight by school in their places: the first team (death, fire, shadow, storm) and the second (myth, ice, balance, life), as in
    /// the picture of the fight.</summary>
    public static readonly IReadOnlyList<string> Schools = new[] { "death", "fire", "shadow", "storm", "myth", "ice", "balance", "life" };

    /// <summary>The boss fights there are, in the order the list shows them. One now; the list is where a new one goes.</summary>
    public static readonly IReadOnlyList<BossFightEntry> List = new[]
    {
        new BossFightEntry("4v8", "4 against 8",
            "You and three computer helpers, all at level 150, against eight bosses in two teams of four that take turns. Standard or Challenge.", Schools),
    };

    /// <summary>The boss a character id shows, standard and challenge alike: <c>boss.death.challenge</c> is <c>boss.death</c>.</summary>
    public static string LookOf(string character) =>
        character.EndsWith(".challenge", StringComparison.Ordinal) ? character[..^".challenge".Length] : character;

    public static string IdOf(string school, BossMode mode) => mode == BossMode.Challenge ? $"boss.{school}.challenge" : $"boss.{school}";

    /// <summary>True when the card file has all eight of this kind, each with a deck.</summary>
    public static bool IsReady(ContentPack pack, BossMode mode) =>
        Schools.All(s => pack.Characters.Any(c => c.Id == IdOf(s, mode) && c.Build.Deck is not null));

    public static DuelPlan PlanFor(ContentPack pack, BossChoices choices)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(choices);
        if (!Enum.IsDefined(choices.Mode)) throw new ArgumentException("No such boss fight.", nameof(choices));
        if (!IsReady(pack, choices.Mode)) throw new InvalidOperationException("The card file does not have the bosses of this fight.");
        string school = DuelSetup.IsMainSchool(choices.School) ? choices.School : "fire";

        // The wizards' side as for a duel of four: the same seed gives the same helpers.
        var wizards = DuelSetup.PlanFor(pack, new DuelChoices
        {
            PlayerSchool = school, OpponentSchool = school, Format = DuelFormat.PvE, SideSize = Wizards, Level = Level, Rules = choices.Rules,
            Seed = choices.Seed, PlayerName = choices.PlayerName, PlayerBadge = choices.PlayerBadge,
            PlayerLooks = choices.PlayerLook is { } look ? new Dictionary<string, string> { [school] = look } : null,
            Decks = choices.Deck is { } deck && deck.School == school ? new Dictionary<string, Deck> { [school] = deck } : null,
            HomeMade = choices.HomeMade, Gear = choices.Gear,
            Computers = choices.Helpers?.Where(h => h.Seat.Team == 0).ToArray(),
        });
        var bosses = Schools.Select(s => new SeatPlan(null) { Character = IdOf(s, choices.Mode) }).ToArray();
        return wizards with { SideB = bosses, SplitTeam = 1, StartingTeam = 0, FastPvP = false, BossCheats = choices.Rules.BossCheats };
    }
}
