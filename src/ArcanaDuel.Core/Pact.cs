namespace ArcanaDuel.Core;

/// <summary>What became of a pact on a turn of its wizard.</summary>
public enum PactTurn
{
    /// <summary>The creature got what it was promised.</summary>
    Fed,

    /// <summary>There was nothing to take, so it is stronger now.</summary>
    Grew,

    /// <summary>It is over, and the wizard took the damage of it.</summary>
    Ended,

    /// <summary>The wizard made a new one, and took all the damage the old one could still have done.</summary>
    Replaced,
}

/// <summary>A pact with a shadow creature that is running.</summary>
public sealed class PactPart
{
    public const int Turns = 3;

    internal PactPart(Combatant caster, Combatant holder, Thing what, double percent) =>
        (Caster, Holder, What, Percent) = (caster, holder, what, percent);

    public Combatant Caster { get; }

    /// <summary>Whoever owes it: the caster or an enemy.</summary>
    public Combatant Holder { get; }
    public Thing What { get; }
    public double Percent { get; }

    /// <summary>1 to 4. Each level above the first is one share of damage.</summary>
    public int Level { get; private set; } = 1;
    public int TurnsLeft { get; private set; } = Turns;

    /// <summary>The creature asks for its due. True = it got it.</summary>
    internal bool Ask()
    {
        TurnsLeft--;
        bool got = Holder.Standing.Count(What) > 0;
        if (got) Holder.Take(What, 1);
        else Level++;
        return got;
    }

    /// <summary>What it costs its wizard when it ends now. Ended early, the turns it did not have count as if it had got nothing.</summary>
    internal int Damage => (int)Math.Round(Caster.MaxHealth * Percent * (Level - 1 + TurnsLeft), MidpointRounding.AwayFromZero);
}
