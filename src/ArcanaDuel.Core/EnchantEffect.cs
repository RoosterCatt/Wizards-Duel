namespace ArcanaDuel.Core;

/// <summary>Which of the things a spell leaves on a wizard outlive one removal.</summary>
public enum Protection { None, Helpful, Harmful }

/// <summary>When a spell that is paid for now happens: on its caster's next turn, before or after the spell of that turn.</summary>
public enum Delay { None, Before, After }

/// <summary>
/// A card that is never cast: it is put on another card in the hand and changes it. One for each card, and only where it fits:
/// see <see cref="On"/>. The sources are in docs/w101-reference/mechanics.md, section 17.
/// </summary>
public sealed record EnchantEffect : SpellEffect
{
    /// <summary>Damage added to the whole spell, shared evenly by its hits. A drain gets two thirds.</summary>
    public int Damage { get; init; }

    /// <summary>Healing added to the whole spell, shared evenly by its heals.</summary>
    public int Healing { get; init; }

    /// <summary>Accuracy and armor pierce, only for a card that can fizzle.</summary>
    public double Accuracy { get; init; }
    public double Pierce { get; init; }

    /// <summary>Added to what a blade or a trap does, 0.1 = ten points.</summary>
    public double Blade { get; init; }
    public double Trap { get; init; }
    /// <summary>Added to what a shield takes away, the same way.</summary>
    public double Shield { get; init; }

    public Protection Protects { get; init; }
    public bool Cloaks { get; init; }

    public Delay Delay { get; init; }
    /// <summary>The pips a delayed spell costs on top.</summary>
    public int MorePips { get; init; }

    /// <summary>The spell id of the card that becomes <see cref="Into"/>.</summary>
    public string? From { get; init; }
    /// <summary>The name of that card, for its text.</summary>
    public string? FromName { get; init; }
    public Spell? Into { get; init; }

    /// <summary>The card with this on it, or null when it does not fit.</summary>
    public Spell? On(Spell card)
    {
        if (card.IsEnchant || card.Enchant is not null) return null;
        var made = Into is not null ? card.Id == From ? Into : null
            : Damage > 0 ? card.PipValue > 0 ? Hits(card) : null
            : Healing > 0 ? Heals(card)
            : Accuracy > 0 || Pierce > 0 ? card.Accuracy < 1.0 ? card with { Accuracy = Math.Round(card.Accuracy + Accuracy, 6), Pierce = card.Pierce + Pierce } : null
            : Blade > 0 ? Modifies(card) && card.Effects.Any(e => e is BladeEffect)
                ? card.Changed(e => e is BladeEffect b ? b with { Percent = Math.Round(b.Percent + Blade, 6) } : e) : null
            : Trap > 0 ? Modifies(card) && card.Effects.Any(e => e is TrapEffect)
                ? card.Changed(e => e is TrapEffect t ? t with { Percent = Math.Round(t.Percent + Trap, 6) } : e) : null
            : Shield > 0 ? Modifies(card) && card.Effects.Any(e => e is ShieldEffect)
                ? card.Changed(e => e is ShieldEffect s ? s with { Percent = Math.Round(s.Percent + Shield, 6), OnBalance = s.OnBalance is { } b ? Math.Round(b + Shield, 6) : null } : e) : null
            : Protects != Protection.None ? card.Protects == Protection.None && Leaves(card, Protects == Protection.Helpful) ? card with { Protects = Protects } : null
            : Cloaks ? Leaves(card, true) || Leaves(card, false) ? card with { Cloaks = true } : null
            : Delay != Delay.None ? card.PipValue + MorePips <= PipPool.MostValue && !card.IsReshuffle ? card with { Delay = Delay, PipCost = card.PipCost + MorePips } : null
            : null;
        return made is null ? null : made with { Enchant = this };
    }

    /// <summary>Nothing but a charm or a ward spell.</summary>
    private static bool Modifies(Spell card) => !card.IsX && !card.AllEffects.Any(e => e is DamageEffect or DotEffect or HealEffect or HotEffect);

    private static bool Leaves(Spell card, bool helpful) => card.AllEffects.Concat(card.CasterEffects.SelectMany(Spell.Unfold)).Any(e => e switch
    {
        BladeEffect or ShieldEffect or AbsorbEffect => helpful,
        WeaknessEffect or TrapEffect => !helpful,
        CharmEffect c => c.Percent > 0 == helpful,
        HealWardEffect h => h.Percent > 0 == helpful,
        _ => false,
    });

    private Spell? Hits(Spell card)
    {
        // An X card gets it when it is cast, once and not for each pip.
        if (card.IsX) return card.Effects.Any(IsHit) ? card : null;
        int hits = card.Effects.Count(IsHit) + card.Also.Sum(p => p.Effects.Count(IsHit));
        if (hits == 0 && !(card.Better is { } b && b.Effects.Concat(b.Also.SelectMany(p => p.Effects)).Any(IsHit))) return null;
        return card with
        {
            Effects = More(card.Effects, hits, Damage), Also = Parts(card.Also, hits), Better = Stronger(card.Better, Damage),
            // Picked enemies share it like the rest.
            Shares = card.Shares.Count == 0 ? card.Shares : card.Shares.Select((s, i) => s with
                { Effects = More(s.Effects, s.Effects.Count(IsHit), Damage / (i + 2)), Better = Stronger(s.Better, Damage / (i + 2)) }).ToArray(),
        };

        Better? Stronger(Better? s, int damage)
        {
            if (s is null) return null;
            int n = s.Effects.Count(IsHit) + s.Also.Sum(p => p.Effects.Count(IsHit));
            return s with { Effects = More(s.Effects, n, damage), Also = Parts(s.Also, n) };
        }

        static bool IsHit(SpellEffect e) => e is DamageEffect or DotEffect || e is OneOfEffect o && o.Of.All(x => x is DamageEffect or DotEffect);
        IReadOnlyList<SpellPart> Parts(IReadOnlyList<SpellPart> parts, int n) => parts.Count == 0 ? parts : parts.Select(p => p with { Effects = More(p.Effects, n, Damage) }).ToArray();
        IReadOnlyList<SpellEffect> More(IReadOnlyList<SpellEffect> effects, int n, int damage) => n == 0 ? effects : effects.Select(e => Add(e, damage / n)).ToArray();
    }

    /// <summary>A hit with so much more damage.</summary>
    private static SpellEffect Add(SpellEffect effect, int more) => effect switch
    {
        DamageEffect d => Hit(d, more),
        DotEffect d => DotEffect.Over(d.Total + more, d.Ticks) with { School = d.School, AtEnd = d.AtEnd },
        OneOfEffect o => new OneOfEffect(o.Of.Select(x => Add(x, more)).ToArray()),
        _ => effect,
    };

    private static DamageEffect Hit(DamageEffect d, int more)
    {
        int by = d.DrainPercent > 0.0 ? (int)Math.Round(more * 2 / 3.0, MidpointRounding.AwayFromZero) : more;
        return d.With(d.Min + by, d.Max + by, d.Or.Select(o => Hit(o, more)).ToArray());
    }

    /// <summary>What an X card gets once all its pips are counted.</summary>
    internal Spell AfterPips(Spell cast)
    {
        if (Damage == 0) return cast;
        int hits = cast.Effects.Count(e => e is DamageEffect or DotEffect);
        return hits == 0 ? cast : cast.Changed(e => Add(e, Damage / hits));
    }

    private Spell? Heals(Spell card)
    {
        static bool IsHeal(SpellEffect e) => e is HealEffect or HotEffect;
        if (card.IsX) return null;
        int heals = card.Effects.Count(IsHeal) + card.Also.Sum(p => p.Effects.Count(IsHeal));
        if (heals == 0) return null;
        IReadOnlyList<SpellEffect> More(IReadOnlyList<SpellEffect> effects, int by) => effects.Select(e => e switch
        {
            HealEffect h => new HealEffect(h.Amount + by),
            HotEffect h => HotEffect.Over(h.Total + by, h.Ticks),
            _ => e,
        }).ToArray();
        return card with
        {
            Effects = More(card.Effects, Healing / heals), Also = card.Also.Select(p => p with { Effects = More(p.Effects, Healing / heals) }).ToArray(),
            // Picked friends share it, as picked enemies share extra damage.
            Shares = card.Shares.Count == 0 ? card.Shares : card.Shares.Select((s, i) => s with { Effects = More(s.Effects, Healing / (i + 2) / Math.Max(1, s.Effects.Count(IsHeal))) }).ToArray(),
        };
    }
}
