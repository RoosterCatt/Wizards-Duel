namespace ArcanaDuel.Play;

/// <summary>One way to play, as the mode selection screen lists it (0.8.4.2, spec 5.3). Both screens read this and decide nothing themselves.</summary>
/// <param name="Id">"duel", "tournament", "bosses" or "roguelike"; also the <see cref="Net.LobbyState.ModeId"/> of the lobby page it opens.</param>
/// <param name="Title">The word on the list.</param>
/// <param name="About">Two or three short plain lines (separated by a new line) for the corner under the preview.</param>
/// <param name="Preview">The id of its preview drawing (a doodle in each screen's own <c>Doodles</c>).</param>
/// <param name="Solo">It can be started alone now. False = the screen shows it grey (preview and text, no start).</param>
/// <param name="InLobby">It can be played in a lobby with others.</param>
/// <param name="ComingSoonInLobby">It shows in the lobby, grey, as "<c>Title</c> (coming soon)" (see <see cref="GameMode.TitleIn"/>).</param>
public sealed record GameMode(string Id, string Title, string About, string Preview, bool Solo, bool InLobby, bool ComingSoonInLobby)
{
    /// <summary>The words on the list in a lobby: "Roguelike (coming soon)" for the one that is not there yet, the plain title for the others.
    /// <paramref name="lobby"/> false = alone, the plain title always.</summary>
    public string TitleIn(bool lobby) => lobby && ComingSoonInLobby ? $"{Title} (coming soon)" : Title;

    /// <summary>Why it can not be started in a lobby, or null.</summary>
    public string? WhyNotInLobby => InLobby ? null : Id == GameModes.Career ? "Career has worlds of its own: leave the lobby, open Career and choose \"Friends\" on a wizard." : $"{Title} is not ready for lobbies yet.";
}

/// <summary>The ways to play, in the order the mode selection screen shows them.</summary>
public static class GameModes
{
    public const string Duel = "duel";
    public const string Tournament = "tournament";
    public const string Bosses = "bosses";
    public const string Roguelike = "roguelike";
    public const string Career = "career";
    public const string Lanes = "lanes";

    /// <summary>Monster Duels (user, 2026-12-29) has pages only in the OpenGL version, which turns it on when it starts.</summary>
    public static bool WithLanes { get; set; }

    /// <summary>Duel, Tournament, Boss fights, Roguelike, Career, in that order, and Monster Duels where it has pages.</summary>
    public static IReadOnlyList<GameMode> All => WithLanes ? s_withLanes : s_all;

    private static readonly GameMode[] s_all =
    {
        new(Duel, "Duel",
            "One duel, one against one or team against team.\nPick your school, your deck and the rules.\nAlone, against the computer, or with others.",
            "mode.duel", Solo: true, InLobby: true, ComingSoonInLobby: false),
        new(Tournament, "Tournament",
            "Round after round, one against one, until one is left.\nEverybody has lives; lose them all and you are out.\nThe computer fills the empty places.",
            "mode.tournament", Solo: true, InLobby: true, ComingSoonInLobby: false),
        new(Bosses, "Boss fights",
            "Four wizards stand together against eight bosses.\nPick the standard fight or the hard challenge.\nThe computer plays the wizards you leave out.",
            "mode.bosses", Solo: true, InLobby: true, ComingSoonInLobby: false),
        // Startable alone since C5 (the run screens); in a lobby since E9 (0.8.4.3): the host picks competitive or co-op (LobbyState.Roguelike).
        new(Roguelike, "Roguelike",
            "Climb five floors, each a map of branching paths and a boss at the top.\nYour wizard keeps its level, cards and gold from fight to fight.\nAlone, racing others, or together. Only the host sees a saved co-op run, under Co-op.",
            "mode.roguelike", Solo: true, InLobby: true, ComingSoonInLobby: false),
        new(Career, "Career",
            "One wizard from level 1 to 180: islands to walk, trainers, five arcs.\nLearn spells, find gear and build your own deck.\nUp to seven wizards, alone or with three friends.",
            "mode.career", Solo: true, InLobby: false, ComingSoonInLobby: false),
    };

    private static readonly GameMode[] s_withLanes = [.. s_all, new(Lanes, "Monster Duels",
        "Send your monsters down three lanes.\nThey duel whoever they meet.\nKnock out the other wizard, 1 v 1 or 2 v 2.",
        "mode.lanes", Solo: true, InLobby: true, ComingSoonInLobby: false)];

    /// <summary>The mode with this id, or null.</summary>
    public static GameMode? Find(string? id) => All.FirstOrDefault(m => m.Id == id);

    /// <summary>The mode id a lobby page carries: "duel", "tournament", "bosses"; null on the selection screen itself.</summary>
    public static string? IdOf(Net.LobbyStep step) => step switch
    {
        Net.LobbyStep.Duel => Duel,
        Net.LobbyStep.Tournament => Tournament,
        Net.LobbyStep.Bosses => Bosses,
        Net.LobbyStep.Roguelike => Roguelike,
        Net.LobbyStep.Lanes => Lanes,
        _ => null,
    };
}
