namespace ArcanaDuel.Core;

/// <summary>What a <see cref="Modifier"/> or a <see cref="CharmEffect"/> changes.</summary>
public enum Stat
{
    /// <summary>Damage, multiplied.</summary>
    Damage,

    /// <summary>Healing, multiplied. The part of a drain that heals is not healing.</summary>
    Healing,

    /// <summary>The chance that a spell does not fizzle, added.</summary>
    Accuracy,

    /// <summary>Armor pierce, added.</summary>
    Pierce,

    /// <summary>The chance of a critical hit, added.</summary>
    Critical,

    /// <summary>The chance that a pip is a power pip, added.</summary>
    PowerPip,

    /// <summary>The damage of hits that drain, multiplied.</summary>
    Drain,

    /// <summary>The share of what hits a teammate that this wizard takes instead.</summary>
    Intercept,

    /// <summary>The chance that a stun does nothing.</summary>
    StunResist,

    /// <summary>The chance to block a critical hit, added.</summary>
    Block,

    /// <summary>Hits of <see cref="Modifier.School"/> become <see cref="Modifier.To"/>.</summary>
    Turn,
}

/// <summary>
/// One change that an aura makes to its holder, or a global to everyone, for as long as it lasts.
/// <para><paramref name="School"/>: outgoing changes look at the school of the SPELL, like gear and globals in W101; incoming
/// damage at the school of the damage. Null = any. <see cref="Spell.CasterSchool"/> = the school of whoever casts it,
/// <see cref="Spell.TargetSchool"/> of whoever it is cast on (auras only).</para>
/// </summary>
/// <param name="Percent">Signed: 0.25 = +25%.</param>
/// <param name="Incoming">It changes what the holder takes (damage, healing, drains, or the armor pierce of what hits it), not what it deals.</param>
public sealed record Modifier(Stat Stat, double Percent, string? School = null, bool Incoming = false)
{
    /// <summary>For <see cref="Stat.Turn"/>: the school the hit becomes.</summary>
    public string? To { get; init; }

    internal bool Applies(Stat stat, bool incoming, string school) =>
        Stat == stat && Incoming == incoming && (School is null || School == school);

    internal Modifier For(Combatant caster, Combatant? target = null) =>
        School == Spell.CasterSchool ? this with { School = caster.SchoolId } : School == Spell.TargetSchool && target is not null ? this with { School = target.SchoolId } : this;
}

/// <summary>The global spell in force: one at a time for the whole duel, the same for everyone, until another replaces it.</summary>
public sealed record GlobalInForce(string SpellId, IReadOnlyList<Modifier> Modifiers)
{
    /// <summary>Every direct hit takes at most this much; 0 = no cap (<see cref="GlobalEffect.HitCap"/>).</summary>
    public int HitCap { get; init; }
}
