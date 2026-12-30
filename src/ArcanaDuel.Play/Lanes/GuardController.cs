using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Lanes;

/// <summary>Plays a minion that stands as a guard (<see cref="SeatPlan.Guard"/>): the spells of its list one after the other, and from the start again when it is through. It rolls nothing: where the
/// minion would roll which spell or which list, the guard takes them in turn.</summary>
internal sealed class GuardController(MinionKind kind) : IDuelController
{
    private int _way, _step, _casts;
    private readonly HashSet<string> _cast = new();

    public DuelAction SelectAction(DuelState duel, Combatant actor)
    {
        var step = kind.Ways[_way][_step];
        if (step.Spells.Count == 0) { Next(); return DuelAction.Pass; }
        var can = step.Spells.Where(s => step.Pick != MinionPick.New || !_cast.Contains(s.Id)).Select(s => (Spell: s, On: TargetOf(duel, actor, s, step.Aim))).Where(c => actor.CanPay(c.Spell) && c.On.Can).ToArray();
        // A step that can not be done now, though the pips are there, would hold up the whole list.
        if (can.Length == 0) { if (step.Spells.All(actor.CanPay)) Next(); return DuelAction.Pass; }
        var (spell, on) = can[step.Pick == MinionPick.First ? 0 : _casts % can.Length];
        _casts++;
        _cast.Add(spell.Id);
        Next();
        return DuelAction.Cast(spell, on.Who);
    }

    private void Next()
    {
        if (++_step < kind.Ways[_way].Count) return;
        (_step, _way) = (0, (_way + 1) % kind.Ways.Count);
        _cast.Clear();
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
