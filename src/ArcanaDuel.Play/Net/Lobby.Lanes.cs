using ArcanaDuel.Content;
using ArcanaDuel.Play.Lanes;

namespace ArcanaDuel.Play.Net;

/// <summary>Monster Lanes in a lobby (user, 2026-12-29: "this monster duels should also work in multiplayer"). The host keeps the one clock (<see cref="LaneTable"/>); every screen, the host's too, follows it
/// (<see cref="LaneFollow"/>), whether it plays or watches.</summary>
public abstract partial class Lobby
{
    private ContentPack? _lanePack;
    /// <summary>The cards of a match of Monster Lanes.</summary>
    public ContentPack LaneCardsPack => _lanePack ??= LanePack.Make(Pack);

    private protected LaneFollow? LanesHere;
    private protected int LanesId = -1;

    /// <summary>What this person brings into the next match. Not ready any more.</summary>
    public abstract void SetLaneDeck(LaneDeck deck);

    /// <summary>Plays the card with this id, which is at this place of the hand, into a lane. It is on the board once the host has it there.</summary>
    public abstract void PlayLane(string card, int hand, int lane, int who = 0);

    /// <summary>How fast I would like the match. It goes at the slowest pick (<see cref="LaneFollow.Pace"/>).</summary>
    public abstract void PickLaneSpeed(PlaySpeed speed);

    public abstract void GiveUpLanes();

    /// <summary>Back from the match to the lobby; whoever still plays gives up.</summary>
    public abstract void LeaveLanes();

    /// <summary>Asks for the match that is on. A <see cref="LobbyEvent.LanesBegan"/> follows.</summary>
    public abstract void WatchLanes();

    /// <summary>A match to follow from now on. Call with the lock held.</summary>
    private protected void FollowLanes(LaneStart start, Action<int, ulong>? printed)
    {
        LanesId = start.Match;
        LanesHere = new LaneFollow(LaneCardsPack, start);
        if (printed is not null) LanesHere.Printed += printed;
        Tell(new LobbyEvent.LanesBegan(LanesHere, start, start.PlayerOf(MyId)));
    }

    /// <summary>The deck this place of the lobby brings, as it will be played. Null when it is not known.</summary>
    public LaneDeck? LaneDeckOf(int player) => State is var s && s.LanePlayers[player] is not { } p ? s.ComputerLanes(LaneCardsPack, player) : p.Lanes is { } deck && IsFine(deck, LaneCardsPack) ? s.LaneTeams ? deck.ForTeam() : deck : null;

    /// <summary>A deck that came over the line.</summary>
    private protected static bool IsFine(LaneDeck? deck, ContentPack lanePack) =>
        deck is { School: not null, Guards: { Count: <= 10 } guards, Monsters: { Count: <= 20 } monsters, Spells: { Count: <= 20 } spells } && guards.All(g => g is not null) && monsters.All(m => m is not null) && spells.All(s => s is not null) && deck.WhyNot(lanePack) is null;
}
