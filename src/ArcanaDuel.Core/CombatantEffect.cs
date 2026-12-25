namespace ArcanaDuel.Core;

/// <summary>What kind of effect sits on a wizard. See <see cref="Combatant.Effects"/>.</summary>
public enum CombatantEffectKind
{
    Blade,
    Weakness,
    Shield,
    Trap,
    DamageOverTime,
    HealOverTime,
    Aura,
    Stun,
    StunBlock,

    /// <summary>A charm for healing, accuracy or armor pierce: see <see cref="CombatantEffect.Stat"/>.</summary>
    Charm,

    /// <summary>The next hit of <see cref="CombatantEffect.Schools"/> becomes <see cref="CombatantEffect.To"/>: one this wizard takes,
    /// or casts when <see cref="CombatantEffect.IsCharm"/>.</summary>
    Prism,

    /// <summary>Takes <see cref="CombatantEffect.Amount"/> damage for the wizard.</summary>
    Absorb,

    /// <summary>The wizard's next spell of <see cref="CombatantEffect.Schools"/> is stopped.</summary>
    Counter,

    /// <summary>The next cast of counters on this wizard does nothing (PvP).</summary>
    CounterCover,

    /// <summary>The next heal this wizard gets is changed by <see cref="CombatantEffect.Percent"/>.</summary>
    HealWard,

    /// <summary>Only in what a screen is shown: something the other side cloaked. The engine never gives it.</summary>
    Hidden,

    /// <summary>The next hit on this wizard gets <see cref="CombatantEffect.Percent"/> more armor pierce.</summary>
    Spike,

    /// <summary>A shadow form: like an aura, beside it.</summary>
    Form,

    /// <summary>Creatures go for this one first.</summary>
    Taunt,

    /// <summary>Creatures leave this one alone.</summary>
    Pacified,

    /// <summary>The next spell of this wizard works for the other side.</summary>
    Beguiled,

    /// <summary>The next spell of this wizard may find another target: <see cref="CombatantEffect.Percent"/> is the chance.</summary>
    Confused,

    /// <summary>Comes back with <see cref="CombatantEffect.Percent"/> of its health when it is defeated.</summary>
    Guardian,

    /// <summary>Owes <see cref="CombatantEffect.What"/> to a shadow creature, on each of <see cref="CombatantEffect.Remaining"/> turns.
    /// <see cref="CombatantEffect.Amount"/> is how big the creature is.</summary>
    Contract,

    /// <summary>The same pact on the wizard who made it, when somebody else owes.</summary>
    Pact,
}

/// <summary>
/// One effect on a wizard, for a screen to show. A copy: it does not change when the duel goes on.
/// </summary>
/// <param name="Percent">Signed, 0.35 = +35%. Blade and weakness: damage dealt. Shield and trap: damage taken. Aura: damage dealt of any school.</param>
/// <param name="Schools">The schools it works on. Empty = any school.</param>
/// <param name="Amount">Damage or healing per tick, before the holder's own wards. 0 for the other kinds.</param>
/// <param name="Remaining">Ticks left (over-time) or rounds left (aura, stun). 1 for the other kinds.</param>
public sealed record CombatantEffect(
    CombatantEffectKind Kind, double Percent, IReadOnlyList<string> Schools, int Amount, int Remaining)
{
    /// <summary>Aura only: the change to damage taken of any school, signed.</summary>
    public double IncomingPercent =>
        Modifiers.Where(m => m is { Stat: Stat.Damage, School: null, Incoming: true }).Sum(m => m.Percent);

    /// <summary>Good for whoever has it.</summary>
    public bool IsHelpful => Kind switch
    {
        CombatantEffectKind.Blade or CombatantEffectKind.Shield or CombatantEffectKind.Absorb or CombatantEffectKind.HealOverTime
            or CombatantEffectKind.StunBlock or CombatantEffectKind.CounterCover => true,
        CombatantEffectKind.Charm or CombatantEffectKind.HealWard => Percent > 0,
        CombatantEffectKind.Prism => IsCharm,
        CombatantEffectKind.Aura or CombatantEffectKind.Form => AuraHelps(Modifiers),
        CombatantEffectKind.Guardian => true,
        _ => false,
    };

    /// <summary>Whether an aura with these changes is good for its holder: more of everything, but less damage, pierce and drains taken.</summary>
    internal static bool AuraHelps(IReadOnlyList<Modifier> modifiers) =>
        modifiers.Sum(m => m is { Stat: Stat.Damage or Stat.Pierce or Stat.Drain, Incoming: true } ? -m.Percent : m.Percent) >= 0;

    internal bool Is(Thing what) => what switch
    {
        Thing.HelpfulCharm => IsOnCasts && IsHelpful,
        Thing.HarmfulCharm => IsOnCasts && !IsHelpful,
        Thing.AnyCharm => IsOnCasts,
        Thing.HelpfulWard => IsWard && IsHelpful,
        Thing.HarmfulWard => IsWard && !IsHelpful,
        Thing.AnyWard => IsWard,
        Thing.HealOverTime => Kind == CombatantEffectKind.HealOverTime,
        Thing.DamageOverTime => Kind == CombatantEffectKind.DamageOverTime,
        Thing.HelpfulAura => Kind == CombatantEffectKind.Aura && IsHelpful,
        Thing.HarmfulAura => Kind == CombatantEffectKind.Aura && !IsHelpful,
        Thing.AnyAura => Kind == CombatantEffectKind.Aura,
        Thing.StunBlock => Kind == CombatantEffectKind.StunBlock,
        Thing.Stun => Kind == CombatantEffectKind.Stun,
        _ => false,
    };

    private bool IsOnCasts => Kind is CombatantEffectKind.Blade or CombatantEffectKind.Weakness or CombatantEffectKind.Charm or CombatantEffectKind.Counter
        || (Kind == CombatantEffectKind.Prism && IsCharm);

    private bool IsWard => Kind is CombatantEffectKind.Shield or CombatantEffectKind.Trap or CombatantEffectKind.Absorb or CombatantEffectKind.HealWard or CombatantEffectKind.Spike
        || (Kind == CombatantEffectKind.Prism && !IsCharm);

    /// <summary>For a pact: what is owed.</summary>
    public Thing What { get; init; }

    /// <summary>The pact is another wizard's.</summary>
    public bool ByOther { get; init; }

    /// <summary>For an aura that gives pips (<see cref="Amount"/> is the least a spell has to cost): power pips.</summary>
    public bool Power { get; init; }

    /// <summary>Aura only: everything it changes, the two percents above included.</summary>
    public IReadOnlyList<Modifier> Modifiers { get; init; } = Array.Empty<Modifier>();

    /// <summary>What a <see cref="CombatantEffectKind.Charm"/> changes.</summary>
    public Stat Stat { get; init; }

    /// <summary>Trap only: only damage over time sets it off.</summary>
    public bool OverTimeOnly { get; init; }

    /// <summary>Damage over time only: it comes all at once with the last tick.</summary>
    public bool AtEnd { get; init; }

    /// <summary>Prism only: the school the hit becomes.</summary>
    public string? To { get; init; }

    /// <summary>Prism only: it waits for a hit this wizard casts.</summary>
    public bool IsCharm { get; init; }

    /// <summary>It outlives the first removal.</summary>
    public bool Protected { get; init; }

    /// <summary>The other side cannot see what it is.</summary>
    public bool Cloaked { get; init; }

    /// <summary>The spell that put a blade, weakness, shield or trap there. Null for the other kinds.</summary>
    public string? SpellId { get; init; }

    /// <summary>The school of the enchant that added to its percent, or null. Only for the screens.</summary>
    public string? BoostedBy { get; init; }

    /// <summary>That spell was a treasure card, which counts as a different source.</summary>
    public bool FromTreasure { get; init; }

    /// <summary>Aura only: <see cref="AuraEffect.Step"/>, <see cref="AuraEffect.DoublePipEvery"/>, and how many pips of a round were counted for the second.</summary>
    public int Step { get; init; }
    public int DoublePipEvery { get; init; }
    public int PipsSeen { get; init; }
}
