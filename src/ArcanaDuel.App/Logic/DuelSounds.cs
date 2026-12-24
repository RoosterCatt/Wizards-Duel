using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Sound;

namespace ArcanaDuel.App.Logic;

/// <summary>One sound to play now or a little later.</summary>
/// <param name="Pan">-1 = left, 1 = right.</param>
/// <param name="After">Seconds.</param>
public readonly record struct SoundCue(SoundId Id, double Gain = 1, double Pan = 0, double After = 0);

/// <summary>
/// What is heard at which step of a duel. What happens to the player is loud, the same thing with somebody else is quieter and comes from where they
/// stand. At Instant only what the player must not miss is left: their turn, and the end. Pure, unit-tested in ArcanaDuel.Play.Tests.
/// </summary>
public static class DuelSounds
{
    /// <summary>The rounds in which Fast PvP's damage grows (10% each, 200% from round 20 on).</summary>
    public const int FastRounds = 20;

    /// <summary>As the step begins.</summary>
    public static IReadOnlyList<SoundCue> AtStart(DuelStep step, PlaySpeed speed)
    {
        ArgumentNullException.ThrowIfNull(step);
        switch (step)
        {
            case DuelStep.ChoosePrompt: return One(Sfx.YourTurn);
            case DuelStep.DuelOver { Counts: true } over: return One(over.Winner switch { 0 => Sfx.Won, 1 => Sfx.Lost, _ => Sfx.Drawn });
        }
        if (speed == PlaySpeed.Instant) return None;

        bool fast = speed == PlaySpeed.Fast;
        var me = step.After.Player.Seat;
        IReadOnlyList<SoundCue> At(Seat seat, Sfx what, double others = 0.35, string? school = null, double own = 1) =>
            new[] { new SoundCue(new SoundId(what, school), seat == me ? own : others, Pan(step, seat)) };

        switch (step)
        {
            case DuelStep.DuelStarted: return One(Sfx.DuelStart);
            case DuelStep.RoundStarted r when step.After.FastPvP && r.Round <= FastRounds:      // the damage grows: a blade's ring with it
                return new[] { new SoundCue(new SoundId(Sfx.RoundStart), 0.8), new SoundCue(new SoundId(Sfx.Blade), 0.7, 0, 0.15) };
            case DuelStep.RoundStarted: return One(Sfx.RoundStart, 0.8);
            case DuelStep.PipGained p: return At(p.Seat, p.IsPower ? Sfx.PowerPip : Sfx.Pip, 0.22);
            case DuelStep.PipReturned p: return At(p.Seat, Sfx.Pip, 0.22);
            case DuelStep.PipTurned p: return At(p.Seat, p.School is null ? Sfx.PipTurned : Sfx.SchoolPip, 0.22);
            case DuelStep.ShadowPipGained p: return At(p.Seat, Sfx.ShadowPip, 0.4);
            case DuelStep.CardsDrawn { CardIds: not null } d:
                return Enumerable.Range(0, Math.Min(d.Count, 7)).Select(i => new SoundCue(new SoundId(Sfx.CardDealt), 1, 0, i * (fast ? 0.035 : 0.06))).ToArray();
            case DuelStep.CardDiscarded d when d.Seat == me: return One(Sfx.CardThrown);
            case DuelStep.CardEnchanted d when d.Seat == me: return One(Sfx.Enchanted);
            case DuelStep.CardsFused d when d.Seat == me: return One(Sfx.Fused);
            case DuelStep.TreasureDrawn d when d.Seat == me: return One(Sfx.Treasure);
            case DuelStep.Reshuffled r: return At(r.Seat, Sfx.Shuffled, 0.3);
            case DuelStep.OverTimeTicked { IsHeal: true } t: return At(t.Seat, Sfx.HealTick, 0.6);
            case DuelStep.OverTimeTicked t:
                return At(t.Seat, Sfx.Impact, 0.5, t.SchoolId, 0.65).Concat(t.Seat == me ? One(Sfx.Ouch, 0.7, 0.08) : None).ToArray();
            case DuelStep.Cast { Outcome: CastOutcome.Rejected }: return None;
            case DuelStep.Cast c:
                return new[] { new SoundCue(new SoundId(c.Outcome == CastOutcome.Fizzled ? Sfx.Fizzle : Sfx.Cast, c.Spell.SchoolId, fast), c.Caster == me ? 1 : 0.8, Pan(step, c.Caster), CastWaits(c, speed)) };
            case DuelStep.Passed { Reason: PassReason.Stunned } p: return At(p.Seat, Sfx.Stun, 0.5, own: 0.8);
            case DuelStep.Passed p: return At(p.Seat, Sfx.Pass, 0.4);
            case DuelStep.StunBlocked s: return At(s.Seat, Sfx.StunBlocked, 0.7);
            case DuelStep.Defeated d: return At(d.Seat, Sfx.Defeated, 0.8);
            case DuelStep.Revived r: return At(r.Seat, Sfx.Revived, 0.8);
            case DuelStep.AuraEnded a: return At(a.Seat, Sfx.Removed, 0.35, own: 0.6);
            case DuelStep.PactTurned p: return At(p.Maker, Sfx.Shadow, 0.7);
            case DuelStep.ShapeEnded s: return At(s.Seat, Sfx.Polymorph, 0.7);
            case DuelStep.Arrived p: return At(p.Seat, Sfx.MinionCame, 0.9);
            case DuelStep.MinionCame m: return At(m.Seat, Sfx.MinionCame, 0.8);
            case DuelStep.MinionLeft { Reason: MinionExit.Defeated } m: return At(m.Seat, Sfx.Defeated, 0.5);
            case DuelStep.MinionLeft m: return At(m.Seat, Sfx.MinionLeft, 0.7);
            case DuelStep.PersonLeft p: return At(p.Seat, Sfx.MinionLeft, 0.8);
            case DuelStep.PersonBack p: return At(p.Seat, Sfx.MinionCame, 0.8);
            default: return None;
        }
    }

    /// <summary>As a spell lands.</summary>
    /// <summary>Where the cast sounds are at their height, in seconds: made for the casts of 2.2 s before 0.8.2.</summary>
    public const double CastPeak = 1.32, FastCastPeak = 0.44;

    /// <summary>How long a cast sound waits, so that it is at its height as the spell lands; the casts are longer since 0.8.2.</summary>
    public static double CastWaits(DuelStep.Cast step, PlaySpeed speed) => speed == PlaySpeed.Instant ? 0
        : Math.Max(0, StepTiming.Duration(step, speed).TotalSeconds * StepTiming.Contact - (speed == PlaySpeed.Fast ? FastCastPeak : CastPeak));

    public static IReadOnlyList<SoundCue> AtContact(DuelStep.Cast step, PlaySpeed speed)
    {
        ArgumentNullException.ThrowIfNull(step);
        if (speed == PlaySpeed.Instant) return None;
        double at = Pan(step, step.Caster);
        switch (step.Outcome)
        {
            case CastOutcome.Countered: return One(Sfx.Dispel, 1, pan: at);
            case CastOutcome.Delayed: return One(Sfx.Delayed, 1, pan: at);
            case not CastOutcome.Resolved: return None;        // a fizzle has said it all
        }

        var cues = new List<SoundCue>();
        var me = step.After.Player.Seat;
        var spell = step.Spell;
        var struck = step.Hits.Where(h => h.Damage > 0).ToArray();
        double middle = (struck.Length > 0 ? struck : step.Hits).Select(h => Pan(step, h.Target)).DefaultIfEmpty(at).Average();

        if (struck.Length > 0 || spell.IsDamaging)
        {
            int times = Math.Clamp(struck.Select(h => h.Strikes.Count).DefaultIfEmpty(1).Max(), 1, 4);
            for (int i = 0; i < times; i++) cues.Add(new(new(Sfx.Impact, spell.SchoolId), i == 0 ? 1 : 0.7, middle, i * 0.11));
            if (step.Hits.Any(h => h.Crit && !h.Blocked)) cues.Add(new(new(Sfx.Critical), 0.9, middle, 0.08));
            if (step.Hits.Any(h => h.Blocked)) cues.Add(new(new(Sfx.Blocked), 1, middle, 0.05));
            if (struck.Any(h => h.Target == me)) cues.Add(new(new(Sfx.Ouch), 1, Pan(step, me), 0.14));
            if (step.Hits.Any(h => h.Drained > 0)) cues.Add(new(new(Sfx.Drain), 0.8, at, 0.28));
        }
        if (step.Hits.Any(h => h.Healing > 0) || (step.CasterHealing > 0 && cues.Count == 0)) cues.Add(new(new(Sfx.Heal), 1, middle, cues.Count == 0 ? 0 : 0.15));
        if (step.Hits.Any(h => h.StunBlocked)) cues.Add(new(new(Sfx.StunBlocked), 1, middle, 0.1));
        if (spell.AllEffects.Any(e => e is GlobalEffect)) cues.Add(new(new(Sfx.Global)));
        if (spell.AllEffects.Any(e => e is ShapeEffect)) cues.Add(new(new(Sfx.Polymorph), 1, middle));

        // What it leaves, each kind once, one after the other. A hit over time of a card that hits is part of the hit.
        double next = cues.Count == 0 ? 0 : 0.2;
        foreach (var (what, seat) in step.Hits.SelectMany(h => h.Gained.Select(e => (What: Of(e), h.Target))).Where(g => g.What is not null).DistinctBy(g => g.What).Take(3))
        {
            if (what == Sfx.Impact && cues.Count > 0) continue;
            cues.Add(new(new(what!.Value, what == Sfx.Impact ? spell.SchoolId : null), what == Sfx.Impact ? 0.6 : 0.95, Pan(step, seat), next));
            next += 0.16;
        }
        if (cues.Count == 0 && step.Hits.Any(h => h.Lost.Count > 0)) cues.Add(new(new(Sfx.Removed), 1, middle));
        if (cues.Count == 0 && spell.AllEffects.Any(e => e is PipsEffect or StealEffect { What: Hanging.Pip })) cues.Add(new(new(Sfx.PowerPip), 1, middle));
        if (cues.Count == 0) cues.Add(new(new(Sfx.Impact, spell.SchoolId), 0.4, middle));
        return cues;
    }

    /// <summary>The sound of something that now sits on a wizard.</summary>
    public static Sfx? Of(CombatantEffect effect)
    {
        ArgumentNullException.ThrowIfNull(effect);
        return effect.Kind switch
        {
            CombatantEffectKind.Blade => Sfx.Blade,
            CombatantEffectKind.Weakness => Sfx.Weakness,
            CombatantEffectKind.Shield or CombatantEffectKind.StunBlock or CombatantEffectKind.CounterCover => Sfx.Shield,
            CombatantEffectKind.Trap or CombatantEffectKind.Spike => Sfx.Trap,
            CombatantEffectKind.DamageOverTime => Sfx.Impact,
            CombatantEffectKind.HealOverTime => Sfx.HealTick,
            CombatantEffectKind.Aura or CombatantEffectKind.Guardian => Sfx.Aura,
            CombatantEffectKind.Stun => Sfx.Stun,
            CombatantEffectKind.Charm or CombatantEffectKind.HealWard => effect.IsHelpful ? Sfx.Charm : Sfx.BadCharm,
            CombatantEffectKind.Prism => Sfx.Prism,
            CombatantEffectKind.Absorb => Sfx.Absorb,
            CombatantEffectKind.Counter => Sfx.Dispel,
            CombatantEffectKind.Hidden or CombatantEffectKind.Form or CombatantEffectKind.Contract or CombatantEffectKind.Pact => Sfx.Shadow,
            CombatantEffectKind.Taunt => Sfx.Taunt,
            CombatantEffectKind.Pacified => Sfx.Pacify,
            CombatantEffectKind.Beguiled or CombatantEffectKind.Confused => Sfx.Beguile,
            _ => null,
        };
    }

    private static readonly IReadOnlyList<SoundCue> None = Array.Empty<SoundCue>();
    private static IReadOnlyList<SoundCue> One(Sfx what, double gain = 1, double after = 0, double pan = 0) => new[] { new SoundCue(new SoundId(what), gain, pan, after) };

    /// <summary>From where a wizard stands. Never quite at one ear.</summary>
    private static double Pan(DuelStep step, Seat seat) =>
        (CircleLayout.Of(seat, Math.Max(CircleLayout.SideSize(step.Before), CircleLayout.SideSize(step.After))).X - CircleLayout.CentreX) / CircleLayout.RadiusX * 0.6;
}
