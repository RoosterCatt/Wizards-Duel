using ArcanaDuel.Core;

namespace ArcanaDuel.Play;

/// <summary>One wizard's line in the post-duel report (user, 0.8.4.1, item 10a). Minions are never a line.</summary>
public sealed record WizardReport(
    Seat Seat, string Name, string SchoolId, int Side, bool IsPlayer,
    int DamageDealt, int DamageTaken, int Healing, int BiggestHit, string? BiggestHitSpell,
    int Casts, int Knockouts, bool Down)
{
    /// <summary>The display name of the biggest-hit spell, for the screen; null when there was no hit.</summary>
    public string? BiggestHitSpellName { get; init; }
}

/// <summary>
/// The post-duel report: what EVERY wizard of both sides did, worked out from the same <see cref="DuelStep"/>s the screen
/// already feeds <see cref="DuelTally"/> (give it every step once, in order). Minions are not counted as wizards, exactly as
/// <see cref="DuelTally"/> does it. <see cref="Wizards"/> and <see cref="MostDamage"/> are filled once the duel is over.
/// </summary>
public sealed class BattleReport
{
    private sealed class Acc
    {
        public int DamageDealt, DamageTaken, Healing, BiggestHit, Casts, Knockouts, TimesDown;
        public string? BiggestHitSpell;
        public string? BiggestHitSpellName;
    }

    private readonly Dictionary<Seat, Acc> _acc = new();

    /// <summary>Every wizard both sides, people only; empty until the duel is over.</summary>
    public IReadOnlyList<WizardReport> Wizards { get; private set; } = Array.Empty<WizardReport>();

    /// <summary>The wizard who did the most damage, or null when nobody dealt any (or the duel is not over yet).</summary>
    public Seat? MostDamage { get; private set; }

    /// <summary>True once a counting duel is over.</summary>
    public bool Done { get; private set; }

    private Acc At(Seat s) => _acc.TryGetValue(s, out var a) ? a : _acc[s] = new Acc();

    private static bool IsWizard(DuelView view, Seat seat) =>
        view.Wizards.FirstOrDefault(w => w.Seat == seat) is { Minion: null };

    public void Add(DuelStep step)
    {
        ArgumentNullException.ThrowIfNull(step);
        if (Done) return;
        switch (step)
        {
            case DuelStep.Cast c:
                AddCast(c, step.Before);
                break;
            case DuelStep.OverTimeTicked t:
                AddTick(t, step.Before, step.After);
                break;
            case DuelStep.Defeated d when IsWizard(step.Before, d.Seat):
                At(d.Seat).TimesDown++;
                break;
            case DuelStep.DuelOver over when over.Counts:
                Finish(over.After);
                break;
        }
    }

    private void AddCast(DuelStep.Cast c, DuelView before)
    {
        // What each target took (a wizard only; a minion is no line).
        foreach (var h in c.Hits)
            if (h.Damage > 0 && IsWizard(before, h.Target))
                At(h.Target).DamageTaken += h.Damage;

        if (!IsWizard(before, c.Caster) || c.Outcome != CastOutcome.Resolved) return;

        var caster = At(c.Caster);
        var enemyHits = c.Hits.Where(h => h.Target.Team != c.Caster.Team).ToList();
        int best = enemyHits.Select(h => h.Damage).DefaultIfEmpty(0).Max();
        caster.Casts++;
        caster.DamageDealt += enemyHits.Sum(h => h.Damage);
        caster.Healing += c.Hits.Sum(h => h.Healing) + c.CasterHealing;
        caster.Knockouts += enemyHits.Count(h => h.Defeated && IsWizard(before, h.Target));
        if (best > caster.BiggestHit) { caster.BiggestHit = best; caster.BiggestHitSpell = c.Spell.Id; caster.BiggestHitSpellName = c.Spell.Name; }
    }

    private void AddTick(DuelStep.OverTimeTicked t, DuelView before, DuelView after)
    {
        if (t.IsHeal)
        {
            if (t.Source is { } healer && IsWizard(before, healer)) At(healer).Healing += t.Amount;
            return;
        }
        if (IsWizard(before, t.Seat)) At(t.Seat).DamageTaken += t.Amount;
        if (t.Source is { } source && IsWizard(before, source) && t.Seat.Team != source.Team)
        {
            var acc = At(source);
            acc.DamageDealt += t.Amount;
            bool fell = before.Wizards.FirstOrDefault(w => w.Seat == t.Seat) is { IsDefeated: false, Minion: null }
                        && after.Wizards.FirstOrDefault(w => w.Seat == t.Seat) is { IsDefeated: true };
            if (fell) acc.Knockouts++;
        }
    }

    private void Finish(DuelView view)
    {
        Wizards = view.People
            .OrderBy(w => w.Seat.Team).ThenBy(w => w.Seat.Position)
            .Select(w =>
            {
                var a = _acc.GetValueOrDefault(w.Seat) ?? new Acc();
                return new WizardReport(w.Seat, w.Name, w.OwnSchoolId, w.Seat.Team, w.IsPlayer,
                    a.DamageDealt, a.DamageTaken, a.Healing, a.BiggestHit, a.BiggestHitSpell, a.Casts, a.Knockouts, a.TimesDown > 0)
                { BiggestHitSpellName = a.BiggestHitSpellName };
            })
            .ToArray();
        MostDamage = Wizards.Where(w => w.DamageDealt > 0).OrderByDescending(w => w.DamageDealt)
            .ThenBy(w => w.Seat.Team).ThenBy(w => w.Seat.Position)
            .Select(w => (Seat?)w.Seat).FirstOrDefault();
        Done = true;
    }
}
