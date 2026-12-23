namespace ArcanaDuel.Art;

/// <summary>The switch of the new look, for both versions. Off = every screen is drawn as it always was. Only how things look: it never touches a duel.</summary>
public static class NewLook
{
    /// <summary>Set once at the start (<c>--new-look</c>, or <c>Settings.NewLook</c>).</summary>
    public static bool On { get; set; } = Environment.GetEnvironmentVariable("WIZARDSDUEL_LOOK") == "new";     // the variable is for running the tests in it

    /// <summary>Pictures are painted before anything is shown: for <c>--shot</c>, the sheets and the tests. In the game the old picture stands there until the new one is ready.</summary>
    public static bool Wait { get; set; }

    /// <summary>How much colour a card that cannot be paid for loses.</summary>
    public const double Faded = 0.75;
}
