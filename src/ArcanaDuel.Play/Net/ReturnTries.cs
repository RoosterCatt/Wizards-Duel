namespace ArcanaDuel.Play.Net;

/// <summary>[task 7.7] The page a player sees when the line was lost in a run with others: what it says, and when the game tries by itself to come back (<see cref="KeptPlace.Waits"/>). Both games draw it from here.</summary>
public sealed class ReturnTries
{
    private readonly bool _coop;
    private readonly string _notSent;
    private int _tried;
    private DateTime _began;
    private DateTime? _next;
    private string? _why;

    /// <param name="notSent">What the host had not answered when the line went (<see cref="OpenChoice.List"/>).</param>
    public ReturnTries(KeptPlace place, bool coop, DateTime now, string notSent = "")
    {
        _notSent = notSent;
        Place = place ?? throw new ArgumentNullException(nameof(place));
        _coop = coop;
        _next = now + KeptPlace.Waits[0];
    }

    public KeptPlace Place { get; }
    public bool IsTrying { get; private set; }
    /// <summary>There is nothing to come back to any more.</summary>
    public bool IsOver { get; private set; }

    /// <summary>The game should try now, without being asked.</summary>
    public bool IsDue(DateTime now) => !IsTrying && now >= _next;

    public void Begin(DateTime now)
    {
        (IsTrying, _began, _next) = (true, now, null);
    }

    public void Failed(string? why, bool isOver, DateTime now)
    {
        (IsTrying, IsOver, _why) = (false, isOver, why);
        _next = isOver || ++_tried >= KeptPlace.Waits.Count ? null : new DateTime(Math.Max(now.Ticks, (_began + KeptPlace.Waits[_tried]).Ticks), now.Kind);
    }

    public string Title => IsOver ? Place.Lanes ? "The match is over" : "The run is over" : "The line was lost";

    public string Lead => IsOver ? _why ?? "" : Place.Lanes ? $"Your place in the match with {Place.Host} is kept. It waits {Play.Lanes.LaneTable.Patience} seconds for you, once. Then the computer plays for you until you are back."
        : $"Your place in the run with {Place.Host} is kept, with your cards, gear, gold and score. "
        + (_coop ? "In a fight the others wait for you for up to a minute. Then the computer plays your wizard until you are back." : "Your own run waits for you. PvP rounds that start now go on without you.")
        + (_notSent.Length == 0 ? "" : $" Perhaps lost: {_notSent}. When you are back, the game sends your deck again and tells you about the rest.");

    public string Status(DateTime now) => IsOver ? ""
        : IsTrying ? "Trying to come back..."
        : _next is { } at ? $"{(_why is null ? "" : "That did not work. ")}The game tries again in {Math.Max(1, (int)Math.Ceiling((at - now).TotalSeconds))} s."
        : $"{_why} Press \"Come back\" to try again.";

    // ---- the words of the other pages ----

    public static string Button(KeptPlace place) => $"Go back to your {(place.Lanes ? "match" : "run")} with {place.Host}";
    public const string Kept = "The line was lost, or you left. Your place is still there.";
    public const string Gone = "Your place is gone, because it is over or was started again. You joined the lobby as a new guest.";
    /// <summary>After the return: what the player has to do again.</summary>
    public static string DoAgain(string list) => $"The host never heard of {list}. Do it again if you still want it.";
    public const string BackTitle = "You are back";
    public const string BackLead = "Your wizard is yours again.";
    public const string BackInFight = "You left the fight your party is in. You go on with them when it is over.";
    public const string Ended = "Your run had ended, so you watch the others.";
}
