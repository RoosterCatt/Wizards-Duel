using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Lanes;

/// <summary>Plays a minion that stands as a guard (<see cref="SeatPlan.Guard"/>): the spells of its list one after the other, and from the start again when it is through (<see cref="LaneMinions"/>). It rolls
/// nothing and has no turn for nothing (user, 2026-12-30: "some of them don't really do any attacks, or their helps are kind of useless").</summary>
internal sealed class GuardController(MinionKind kind) : IDuelController
{
    private readonly IReadOnlyList<MinionStep> _steps = kind.Ways[0];
    private int _step, _casts;

    public DuelAction SelectAction(DuelState duel, Combatant actor)
    {
        // What is next in the list. A step nobody has a use for now (a heal while nobody is hurt) is left out.
        int waits = -1;
        for (int i = 0; i < _steps.Count; i++)
        {
            int at = (_step + i) % _steps.Count;
            var spell = _steps[at].Spells[0];
            var on = TargetOf(duel, actor, spell, _steps[at].Aim);
            if (!on.Can) continue;
            if (!actor.CanPay(spell)) { waits = at; break; }
            _step = (at + 1) % _steps.Count;
            return Cast(spell, on.Who);
        }
        // It saves for that one, and does something that costs nothing meanwhile.
        if (waits >= 0)
        {
            _step = waits;
            for (int i = 1; i < _steps.Count; i++)
                if (_steps[(waits + i) % _steps.Count] is { } other && other.Spells[0].PipCost == 0 && TargetOf(duel, actor, other.Spells[0], other.Aim) is { Can: true } on) return Cast(other.Spells[0], on.Who);
        }
        return DuelAction.Pass;

        DuelAction Cast(Spell spell, Combatant? who) { _casts++; return DuelAction.Cast(spell, who); }
    }

    private (bool Can, Combatant? Who) TargetOf(DuelState duel, Combatant actor, Spell spell, MinionAim aim)
    {
        var (can, who) = Pick(duel, actor, spell, aim);
        // A spell that takes something away is kept until there is something to take.
        return (can && (duel.TargetsOf(actor, spell.Mode, who) is not { Count: > 0 } on || MinionPart.DoesSomething(spell, on)), who);
    }

    private (bool Can, Combatant? Who) Pick(DuelState duel, Combatant actor, Spell spell, MinionAim aim)
    {
        var foes = DuelState.Heeding(duel.EnemiesOf(actor));
        var friends = duel.AlliesOf(actor).Where(c => !c.IsDefeated).ToArray();
        switch (spell.Mode)
        {
            case TargetMode.SingleEnemy or TargetMode.SelectedEnemies: return (foes.Count > 0, foes.FirstOrDefault(f => f.Place == actor.Place) ?? foes.FirstOrDefault());
            case TargetMode.SelfOrAlly or TargetMode.SelectedAllies:
                // Heals and shields go to whoever needs them, the rest to whom the list of the minion says. A shield is wasted on the wizard: nobody can hit it while a guard stands.
                bool heals = spell.Effects.Any(e => e is HealEffect or HotEffect), shields = spell.Effects.Any(e => e is ShieldEffect or AbsorbEffect);
                var hurt = friends.Where(c => c.Health < c.MaxHealth).OrderBy(c => (double)c.Health / c.MaxHealth).ThenBy(DuelState.OrderOf).FirstOrDefault();
                if (heals) return (hurt is not null, hurt);
                if (shields) return (true, hurt is { BehindGuards: false } ? hurt : actor);
                var one = aim == MinionAim.Self || (aim == MinionAim.Either && _casts % 2 == 1) ? actor : friends.FirstOrDefault(c => c.BehindGuards) ?? actor;
                if (spell.Effects.Any(e => e is CleanseEffect)) one = friends.FirstOrDefault(c => MinionPart.DoesSomething(spell, [c])) ?? one;
                return (true, one);
            case TargetMode.OtherAlly: return friends.FirstOrDefault(c => !ReferenceEquals(c, actor)) is { } other ? (true, other) : (false, null);
            case TargetMode.OwnMinion or TargetMode.EnemyMinion: return (false, null);
            default: return (foes.Count > 0, null);
        }
    }
}
