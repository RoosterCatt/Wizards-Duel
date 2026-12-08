namespace ArcanaDuel.Core;

/// <summary>When a cheat goes off (boss-4v8.md, part C). New values only at the end.</summary>
public enum CheatWhen
{
    /// <summary>At the start of round <see cref="Cheat.Round"/> (after the pips, before anybody casts), then every <see cref="Cheat.Every"/> rounds.</summary>
    RoundStart,

    /// <summary>At the end of round <see cref="Cheat.Round"/> (after everybody cast, before auras count down), then every <see cref="Cheat.Every"/> rounds.</summary>
    RoundEnd,

    /// <summary>Somebody (<see cref="Cheat.By"/>) cast a spell of <see cref="Cheat.Kind"/> (or <see cref="Cheat.SpellId"/>) and it landed.</summary>
    Casts,

    /// <summary>It lost health to somebody else's spell or tick.</summary>
    Hurt,

    /// <summary>Its health went below <see cref="Cheat.Below"/> of its most: once.</summary>
    Low,
}

/// <summary>Whose cast a <see cref="CheatWhen.Casts"/> cheat answers. New values only at the end.</summary>
public enum CheatBy { Enemy, Ally, Self, Anybody }

/// <summary>What kind of spell a <see cref="CheatWhen.Casts"/> cheat answers. New values only at the end.</summary>
public enum CheatKind { Any, Blade, Shield, Trap, Global, DamageOverTime, HealOverTime, Heal, Damage, Aura }

/// <summary>Who a cheat's spell lands on. New values only at the end.</summary>
public enum CheatOn
{
    /// <summary>The boss itself.</summary>
    Self,
    /// <summary>Its own team (its team of four on a split side).</summary>
    Team,
    /// <summary>Every enemy it could hit with a spell on all enemies.</summary>
    Enemies,
    /// <summary>Whoever cast the spell that set it off (<see cref="CheatWhen.Casts"/> only).</summary>
    Caster,
    /// <summary>One living enemy, rolled.</summary>
    RandomEnemy,
    /// <summary>The ally with the least health for its most, itself included.</summary>
    WeakestAlly,
    /// <summary>Whoever the spell that set it off landed on (<see cref="CheatWhen.Casts"/> only).</summary>
    Targets,
}

/// <summary>What a cheat does to a spell it answers instead of casting one: its blades, shields and traps come out changed, or the whole
/// spell goes to the boss instead (<see cref="ToMe"/>).</summary>
/// <param name="Factor">The percent of every blade, shield and trap of it is multiplied by this.</param>
/// <param name="Schools">Their schools from now on: empty = every school (universal), null = they keep their own.</param>
public sealed record CheatChange(double Factor = 1.0, IReadOnlyList<string>? Schools = null)
{
    /// <summary>The spell lands on the boss instead of its targets (the shadow boss takes a trap meant for its ally).</summary>
    public bool ToMe { get; init; }
}

/// <summary>
/// Something a boss does by itself, outside its turn (boss-4v8.md, part C): at the start or end of some rounds, when somebody casts something,
/// when it is hurt, when its health runs low. It answers with a spell of its own, cast at once for nothing (no pips, no accuracy roll, no turn
/// used), or with a change to the spell it answers. Cheats never set off cheats.
/// </summary>
public sealed record Cheat
{
    public CheatWhen When { get; init; }

    /// <summary><see cref="CheatWhen.RoundStart"/> and <see cref="CheatWhen.RoundEnd"/>: the first round.</summary>
    public int Round { get; init; } = 1;

    /// <summary>And then every so many rounds; 0 = only that round.</summary>
    public int Every { get; init; }

    /// <summary><see cref="CheatWhen.Casts"/>: whose casts.</summary>
    public CheatBy By { get; init; } = CheatBy.Enemy;

    /// <summary><see cref="CheatWhen.Casts"/>: what kind of spell.</summary>
    public CheatKind Kind { get; init; }

    /// <summary><see cref="CheatWhen.Casts"/>: only this spell (by id; its versions count).</summary>
    public string? SpellId { get; init; }

    /// <summary><see cref="CheatWhen.Casts"/>: only a spell that lands on the boss itself.</summary>
    public bool OnMe { get; init; }

    /// <summary><see cref="CheatWhen.Casts"/>: only a spell that lands on others than its caster.</summary>
    public bool OnOthers { get; init; }

    /// <summary><see cref="CheatWhen.Casts"/>: only when the caster carries this (a damage over time, for the death boss).</summary>
    public CombatantEffectKind? CasterHas { get; init; }

    /// <summary><see cref="CheatWhen.Low"/>: a part of its most health.</summary>
    public double Below { get; init; }

    /// <summary>How likely it goes off when it may (one roll, only when less than 1).</summary>
    public double Chance { get; init; } = 1.0;

    /// <summary>It goes off only if the boss was not hurt since the end of the round before (the fire boss's warning).</summary>
    public bool UnlessHurt { get; init; }

    /// <summary>What it casts: the first time the first, the second time the second, and so on; after the last, the last again (a cheat that
    /// grows). Empty when it only changes the spell it answers.</summary>
    public IReadOnlyList<Spell> Spells { get; init; } = Array.Empty<Spell>();

    public CheatOn On { get; init; }

    /// <summary>Instead of casting: what it does to the spell it answers (<see cref="CheatWhen.Casts"/> only).</summary>
    public CheatChange? Change { get; init; }

    /// <summary>What the boss says when it goes off, our own words. Null = nothing.</summary>
    public string? Says { get; init; }

    /// <summary>It goes off once in the whole duel.</summary>
    public bool Once { get; init; }

    /// <summary>True when round <paramref name="round"/> is one of its rounds.</summary>
    public bool IsRound(int round) => round == Round || (Every > 0 && round > Round && (round - Round) % Every == 0);

    /// <summary>True when the spell is of <see cref="Kind"/> (and is <see cref="SpellId"/> when that is set).</summary>
    public bool Matches(Spell spell)
    {
        ArgumentNullException.ThrowIfNull(spell);
        if (SpellId is { } id && spell.Id != id && spell.Family != id) return false;
        var all = spell.AllEffects;
        return Kind switch
        {
            CheatKind.Any => true,
            CheatKind.Blade => all.Any(e => e is BladeEffect),
            CheatKind.Shield => all.Any(e => e is ShieldEffect),
            CheatKind.Trap => all.Any(e => e is TrapEffect),
            CheatKind.Global => all.Any(e => e is GlobalEffect),
            CheatKind.DamageOverTime => all.Any(e => e is DotEffect),
            CheatKind.HealOverTime => all.Any(e => e is HotEffect),
            CheatKind.Heal => all.Any(e => e is HealEffect or HotEffect),
            CheatKind.Damage => all.Any(e => e is DamageEffect or DotEffect),
            CheatKind.Aura => all.Any(e => e is AuraEffect),
            _ => false,
        };
    }

    /// <summary>The spell as <see cref="Change"/> leaves it: every blade, shield and trap with its percent times the factor and the new schools.</summary>
    public static Spell Changed(Spell spell, CheatChange change)
    {
        ArgumentNullException.ThrowIfNull(spell);
        ArgumentNullException.ThrowIfNull(change);
        SpellEffect Of(SpellEffect e) => e switch
        {
            BladeEffect b => b with { Percent = b.Percent * change.Factor, Schools = change.Schools ?? b.Schools },
            ShieldEffect s => s with { Percent = s.Percent * change.Factor, Schools = change.Schools ?? s.Schools, OnBalance = s.OnBalance * change.Factor },
            TrapEffect t => t with { Percent = t.Percent * change.Factor, Schools = change.Schools ?? t.Schools },
            _ => e,
        };
        return spell with
        {
            Effects = spell.Effects.Select(Of).ToArray(),
            Also = spell.Also.Select(p => p with { Effects = p.Effects.Select(Of).ToArray() }).ToArray(),
            Shares = Array.Empty<Share>(),
        };
    }
}
