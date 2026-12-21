namespace ArcanaDuel.Core;

/// <summary>Something on a wizard that a card can ask for. A helpful one is good for whoever has it.</summary>
public enum Thing
{
    HelpfulCharm,
    HarmfulCharm,
    AnyCharm,
    HelpfulWard,
    HarmfulWard,
    AnyWard,
    HealOverTime,
    DamageOverTime,
    HelpfulAura,
    HarmfulAura,
    AnyAura,
    StunBlock,

    /// <summary>Being stunned. Cannot be taken away.</summary>
    Stun,

    /// <summary>Health in percent of all of it. Cannot be taken away.</summary>
    Health,

    /// <summary>A minion's share of its health, one for each of its ranks. Taking one is a sap: it is gone for good. Of a wizard: those of its minion.</summary>
    MinionRank,

    /// <summary>Charms, wards and effects over time of <see cref="Need.School"/> on everybody in the duel (the board), whoever the need is asked of.
    /// Only counted, never taken.</summary>
    Hanging,
}

/// <summary>What happens to the things a card asked for.</summary>
public enum Taking
{
    /// <summary>As many as were asked for are removed, the newest first.</summary>
    Them,

    Nothing,

    /// <summary>All there are of the kind.</summary>
    All,
}

/// <summary>What a card asks for: so many of something on the target, or on its caster.</summary>
/// <param name="Count">For <see cref="Thing.Health"/> the percent.</param>
public sealed record Need(Thing What, int Count = 1, bool OnCaster = false)
{
    public Taking Taking { get; init; }

    /// <summary>It asks for no more than that many, not for at least that many.</summary>
    public bool AtMost { get; init; }

    /// <summary>What the caster has counts as well as what the target has, and goes first.</summary>
    public bool OnEither { get; init; }

    /// <summary><see cref="Thing.Hanging"/>: the school counted.</summary>
    public string? School { get; init; }

    /// <summary>How many times over it is met. A condition that only holds or not counts as <paramref name="most"/> times.</summary>
    internal int TimesMet(in Standing caster, in Standing target, int most)
    {
        double there = What == Thing.Hanging ? caster.OnBoard(School)
            : (OnCaster ? caster : target).Count(What) + (OnEither ? caster.Count(What) : 0);
        if (AtMost) return there <= Count ? most : 0;
        if (What == Thing.Health || Count == 0) return there >= Count ? most : 0;
        return Math.Min(most, (int)there / Count);
    }

    /// <summary>How many go when it was met so many times.</summary>
    internal int Goes(int times) => Taking switch { Taking.Nothing => 0, Taking.All => int.MaxValue, _ => times * Count };

    /// <summary>The two wizards when it was met so many times and what it takes is gone.</summary>
    internal (Standing Caster, Standing Target) After(int times, Standing caster, Standing target)
    {
        int goes = Goes(times);
        if (OnCaster) return (caster.Without(What, goes), target);
        if (!OnEither) return (caster, target.Without(What, goes));
        int first = Math.Min(goes, (int)caster.Count(What));
        return (caster.Without(What, first), target.Without(What, goes - first));
    }
}

/// <summary>What a card does instead when its <see cref="Needs"/> are met as it lands. What it takes is gone before anything else happens.</summary>
public sealed record Better(IReadOnlyList<Need> Needs, IReadOnlyList<SpellEffect> Effects)
{
    /// <summary>One of the needs is enough. What they take goes all the same.</summary>
    public bool One { get; init; }

    /// <summary>In place of <see cref="Spell.Also"/>.</summary>
    public IReadOnlyList<SpellPart> Also { get; init; } = Array.Empty<SpellPart>();

    internal bool IsMet(Standing caster, Standing target) =>
        One ? Needs.Any(n => n.TimesMet(caster, target, 1) > 0) : Needs.All(n => n.TimesMet(caster, target, 1) > 0);
}

/// <summary>What can be seen of a wizard that cards ask about.</summary>
public readonly record struct Standing(IReadOnlyList<CombatantEffect> Effects, int Health, int MaxHealth)
{
    /// <summary>The shares of health a minion has left; for a wizard those of its minion.</summary>
    public int MinionRanks { get; init; }

    /// <summary>What hangs on everybody in the duel, for <see cref="Thing.Hanging"/>. Empty where the duel is not known.</summary>
    public IReadOnlyList<CombatantEffect>? Board { get; init; }

    /// <summary>The charms, wards and effects over time of this school on the board.</summary>
    internal int OnBoard(string? school) => (Board ?? Array.Empty<CombatantEffect>()).Count(e => e.Schools.Contains(school ?? "") && (e.Is(Thing.AnyCharm) || e.Is(Thing.AnyWard)
        || e.Kind is CombatantEffectKind.DamageOverTime or CombatantEffectKind.HealOverTime));

    /// <summary>How many of these it has; its health in percent.</summary>
    public double Count(Thing what) => what switch
    {
        Thing.Health => 100.0 * Health / MaxHealth,
        Thing.MinionRank => MinionRanks,
        _ => Effects.Count(e => e.Is(what)),
    };

    /// <summary>The same wizard without the newest so many of these.</summary>
    internal Standing Without(Thing what, int count)
    {
        if (what == Thing.MinionRank) return this with { MinionRanks = Math.Max(0, MinionRanks - count) };
        var left = Effects.ToList();
        for (int i = left.Count - 1; i >= 0 && count > 0; i--)
            if (left[i].Is(what)) { left.RemoveAt(i); count--; }
        return this with { Effects = left };
    }
}

/// <summary>What a spell would do if it landed now.</summary>
/// <param name="Spell">Without conditions: what they give now stands in it as often as it would land. Null = it would do nothing at all.</param>
/// <param name="OnCaster">What its hits would find on the caster.</param>
/// <param name="OnTarget">What its hits would find on the target.</param>
public sealed record Foreseen(Spell? Spell, IReadOnlyList<CombatantEffect> OnCaster, IReadOnlyList<CombatantEffect> OnTarget);
