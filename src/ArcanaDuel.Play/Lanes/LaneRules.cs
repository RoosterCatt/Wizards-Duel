namespace ArcanaDuel.Play.Lanes;

/// <summary>Every start value of Monster Lanes in one place (user, 2026-12-29: numbers are tried out and shown first). Whole numbers: a match is the same on every computer.</summary>
public static class LaneRules
{
    public const int Lanes = 3, StepsPerSecond = 10;
    /// <summary>The way from one wizard to the other.</summary>
    public const int Length = 10000;
    /// <summary>What a monster walks in a step: 22 seconds for the whole way, and half of that in overtime (user, 2026-12-30: "a little bit faster, not much though", "even faster in overtime"). It was 40.</summary>
    public const int Walk = 46, OvertimeWalk = 92;
    /// <summary>Two enemies this near to each other begin a duel, and a duel this near is come to.</summary>
    public const int Meet = 900, Ring = 500;
    /// <summary>Two duels in a lane are at least so far from each other, so their circles do not lie on each other; one that had to make room keeps <see cref="Edge"/> from the wizards.</summary>
    public const int Apart = 2600, Edge = 800;
    /// <summary>Friends walk at least this far behind each other.</summary>
    public const int Gap = 600;
    /// <summary>Where a card puts its monster, and how near to the other wizard its way ends.</summary>
    public const int Start = 400, Gate = 300;

    /// <summary>Five minutes, the last one with pips twice as fast. Then overtime until a wizard falls (user, 2026-12-29), with pips four times as fast.</summary>
    public const int MatchSteps = 5 * 60 * StepsPerSecond, FastSteps = 60 * StepsPerSecond, FastPips = 2, OvertimePips = 4;
    /// <summary>So that overtime does not go on for ever: after two minutes of it guards and wizards get tired and lose a tenth of their health every ten seconds for good, the wizard only once its guards are down.</summary>
    public const int TiredFrom = MatchSteps + 2 * 60 * StepsPerSecond, TiredEvery = 10 * StepsPerSecond, TiredPart = 10;

    /// <summary>Pips in thousandths: five to begin with, ten at most, one every 2.8 seconds.</summary>
    public const int Pip = 1000, FirstPips = 5 * Pip, MostPips = 10 * Pip, PipsPerStep = 36;
    /// <summary>Two against two: a third slower for each, and fewer monsters, so the board does not get too full.</summary>
    public const int TeamPipsPerStep = 24, TeamMostInPlay = 4;

    /// <summary>How much faster a match goes at this speed (user, 2026-12-29: "add like the speed up button").</summary>
    public static int Rate(PlaySpeed speed) => speed switch { PlaySpeed.Fast => 2, PlaySpeed.Instant => 4, _ => 1 };

    /// <summary>The monsters one holds; the side spells come after them (<see cref="LaneSpells.Hand"/>), one hand with the numbers 0 to 5.</summary>
    public const int Hand = 4, WholeHand = Hand + LaneSpells.Hand;
    /// <summary>The first hand has a monster of this cost or less.</summary>
    public const int CheapStart = 3;
    /// <summary>Four in a duel and one more (user), and six on the whole board.</summary>
    public const int MostInLane = 5, MostInPlay = 6, Places = 4;
    /// <summary>Duels in a lane at the same time (user: "a max of 2 duels going on"). Enemies that meet while there are two walk past each other.</summary>
    public const int MostDuels = 2;

    /// <summary>The steps between two side spells of a player, and how many one player can throw at a duel in a round (user, 2026-12-30: "a 1 second cooldown for any side spells", "a max of 3 side spells per round").</summary>
    public const int SpellRest = 10, MostThrown = 3;

    /// <summary>A monster needs this long to come out of its card, and a duel to begin once two have met.</summary>
    public const int ComesOut = 10, Begins = 10;

    /// <summary>How long a round of a small duel lasts: about a second for each who stands, 2.7 to 5.4 seconds. A tenth quicker since 0.8.6.2, so matches stay as long as they were with the
    /// tougher minions (user, 2026-12-30: "keep combat at our previous average length"): 4.9 minutes over 100 matches, 5.1 before.</summary>
    public static int RoundSteps(int standing) => Math.Clamp(12 * standing, 30, 60) * 9 / 10;
}
