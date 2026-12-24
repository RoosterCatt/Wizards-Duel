using ArcanaDuel.Play.Net;

namespace ArcanaDuel.Play;

/// <summary>The words of the panel that asks everybody in a duel for one speed; both screens show them.</summary>
public static class SpeedWords
{
    public const string Title = "Pick one speed for everybody";
    /// <summary>How much longer than the vote a screen waits for its end before it plays on by itself (the host's word is late or lost), in seconds.</summary>
    public const double Grace = 5;

    public static string Of(SpeedOf who) => who.Picked is { } picked ? $"{who.Name} plays at {who.Shows} and picked {picked}" : $"{who.Name} plays at {who.Shows}";

    public static string Rule(double left) => $"Most picks win. A tie goes to the host.   {Math.Max(0, (int)Math.Ceiling(left))} s";
}
