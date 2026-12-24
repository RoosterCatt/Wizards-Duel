namespace ArcanaDuel.Core;

/// <summary>
/// The cheats of bosses (boss-4v8.md part C, 0.8.3). A boss with <see cref="Combatant.Cheats"/> answers moments of the duel by itself, out of
/// its turn. Rules, OURS where the sources say nothing:
/// <list type="bullet">
/// <item>Only a boss that stands (not defeated, in the circle) cheats. A boss whose team rests still cheats.</item>
/// <item>A cheat's spell lands at once for nothing: no pips, no accuracy roll, no turn used (<see cref="TurnResolver.Land"/>). Its critical,
/// blades and the wards it meets are as for any hit.</item>
/// <item>Cheats never set off cheats (no <see cref="CheatWhen.Casts"/>, <see cref="CheatWhen.Hurt"/> or <see cref="CheatWhen.Low"/> from a cheat).</item>
/// <item>Order: bosses in turn order, each boss's cheats in the order of its list.</item>
/// <item>Rolls: one for <see cref="Cheat.Chance"/> when it is less than 1, one for <see cref="CheatOn.RandomEnemy"/> when there is a choice.
/// A duel without cheats rolls nothing more.</item>
/// <item><see cref="CheatWhen.Hurt"/> is looked at after every cast and every round of ticks: a boss with less health than it had the last
/// time it was looked at was hurt (once per look, however many hits).</item>
/// <item><see cref="CheatWhen.Lost"/> adds up what those looks lost (after wards, resist and a cap; a heal gives nothing back). At the end of a round
/// with at least <see cref="Cheat.Amount"/> lost it goes off once, in its place among the round-end cheats, and starts again from 0.</item>
/// <item><see cref="CheatWhen.Counted"/> counts the landed spells it answers; it goes off once in the duel, right after the one that makes
/// <see cref="Cheat.CountPerWizard"/> times the wizards standing against the boss.</item>
/// <item><see cref="Cheat.MinEnemies"/> is looked at before the chance is rolled: no roll when too few wizards stand. So is <see cref="Cheat.StandIn"/>.</item>
/// <item><see cref="Cheat.OneOf"/>: one roll for the spell, after the chance and before a rolled enemy (0.8.4.4).</item>
/// </list>
/// </summary>
public sealed partial class DuelEngine
{
    /// <summary>What the cheats remember in one duel.</summary>
    private sealed class CheatBook
    {
        public CheatBook() { }

        public CheatBook(DuelState duel)
        {
            foreach (var c in duel.TeamA.Concat(duel.TeamB).Where(c => c.Cheats.Count > 0)) Health[c] = c.Health;
        }

        /// <summary>A boss that came into the running duel.</summary>
        public void Came(Combatant c)
        {
            if (c.Cheats.Count > 0) Health[c] = c.Health;
        }

        /// <summary>How often each cheat went off.</summary>
        public readonly Dictionary<Cheat, int> Fired = new(ReferenceEqualityComparer.Instance);

        /// <summary>The health each boss had when it was last looked at.</summary>
        public readonly Dictionary<Combatant, int> Health = new();

        /// <summary>Bosses hurt since the end of the round before.</summary>
        public readonly HashSet<Combatant> HurtThisRound = new();

        /// <summary>True while a cheat lands: it sets off nothing.</summary>
        public bool Busy;

        /// <summary><see cref="CheatWhen.Lost"/>: the health lost since it last went off.</summary>
        public readonly Dictionary<Cheat, int> Lost = new(ReferenceEqualityComparer.Instance);

        /// <summary><see cref="CheatWhen.Counted"/>: the spells counted so far.</summary>
        public readonly Dictionary<Cheat, int> Counted = new(ReferenceEqualityComparer.Instance);

        /// <summary>The round each boss's first counted cheat went off in (<see cref="Cheat.FromCounted"/>).</summary>
        public readonly Dictionary<Combatant, int> CountedIn = new();
    }

    private CheatBook _cheats = new();

    private static IEnumerable<Combatant> Cheaters(DuelState duel) =>
        duel.TurnOrder.Where(c => c.Cheats.Count > 0 && !c.IsDefeated && duel.IsThere(c));

    private void RoundCheats(DuelState duel, CheatWhen when, Action<DuelEvent>? onEvent)
    {
        foreach (var boss in Cheaters(duel).ToArray())
            foreach (var cheat in boss.Cheats.Where(c => (c.When == when && IsRound(boss, c, duel.Round)) || (when == CheatWhen.RoundEnd && LostEnough(c))))
            {
                if (duel.IsOver || boss.IsDefeated) return;
                if (cheat.When == CheatWhen.Lost && Fire(duel, boss, cheat, null, onEvent)) _cheats.Lost[cheat] = 0;
                else if (cheat.When != CheatWhen.Lost) Fire(duel, boss, cheat, null, onEvent);
            }
    }

    /// <summary>True when the round is one of the cheat's; one that counts from its boss's counted cheat waits for that.</summary>
    private bool IsRound(Combatant boss, Cheat cheat, int round)
    {
        if (!cheat.FromCounted) return cheat.IsRound(round);
        return _cheats.CountedIn.TryGetValue(boss, out int from) && round > from && cheat.IsRound(round - from);
    }

    private bool LostEnough(Cheat cheat) => cheat.When == CheatWhen.Lost && _cheats.Lost.GetValueOrDefault(cheat) >= cheat.Amount;

    /// <summary>The wizards (not minions) that stand against the boss.</summary>
    private static int Wizards(DuelState duel, Combatant boss) => duel.EnemiesOf(boss).Count(c => c.AsMinion is null);

    /// <summary>Before a wizard's spell lands: the cheats that change it (or take it onto the boss).</summary>
    private (Spell, IReadOnlyList<Combatant>) ChangeCheats(DuelState duel, Combatant actor, Spell spell, IReadOnlyList<Combatant> targets,
        Action<DuelEvent>? onEvent)
    {
        foreach (var boss in Cheaters(duel).ToArray())
            foreach (var cheat in boss.Cheats.Where(c => c is { When: CheatWhen.Casts, Change: not null }))
            {
                var change = cheat.Change!;
                bool nothing = change is { ToMe: true, Factor: 1.0, Schools: null } && targets.All(t => ReferenceEquals(t, boss));   // already on it
                if (nothing || !Answers(duel, boss, cheat, actor, spell, targets) || !Rolled(duel, boss, cheat)) continue;
                var was = spell;
                spell = Cheat.Changed(spell, change);
                if (change.ToMe) targets = new[] { boss };
                Count(cheat);
                if (cheat.Says is { } words) onEvent?.Invoke(new DuelEvent.CheatSaid(boss, words));
                onEvent?.Invoke(new DuelEvent.CheatChanged(boss, actor, was, spell, change.ToMe));
            }
        return (spell, targets);
    }

    /// <summary>After a spell landed: the cheats that answer it with a spell.</summary>
    private void CastCheats(DuelState duel, Combatant actor, CastResult result, Action<DuelEvent>? onEvent)
    {
        if (_cheats.Busy || !result.Landed || duel.IsOver) return;
        var targets = result.Targets.Select(t => t.Target).ToArray();
        foreach (var boss in Cheaters(duel).ToArray())
            foreach (var cheat in boss.Cheats.Where(c => c is { When: CheatWhen.Casts or CheatWhen.Counted, Change: null }))
            {
                if (duel.IsOver || boss.IsDefeated) return;
                if (!Answers(duel, boss, cheat, actor, result.Spell, targets)) continue;
                if (cheat.When == CheatWhen.Casts) Fire(duel, boss, cheat, actor, onEvent, targets);
                else if (!_cheats.Fired.ContainsKey(cheat) && (_cheats.Counted[cheat] = _cheats.Counted.GetValueOrDefault(cheat) + 1) >= cheat.CountPerWizard * Wizards(duel, boss)
                    && Fire(duel, boss, cheat, actor, onEvent, targets))
                    _cheats.CountedIn.TryAdd(boss, duel.Round);
            }
    }

    /// <summary>After a cast or ticks: the bosses that lost health answer, and those that ran low.</summary>
    private void HurtCheats(DuelState duel, Action<DuelEvent>? onEvent)
    {
        if (_cheats.Busy || duel.IsOver) return;
        foreach (var boss in Cheaters(duel).ToArray())
        {
            int before = _cheats.Health.GetValueOrDefault(boss, boss.Health);
            bool hurt = boss.Health < before;
            if (hurt) _cheats.HurtThisRound.Add(boss);
            if (hurt)
                foreach (var lost in boss.Cheats.Where(c => c.When == CheatWhen.Lost))
                    _cheats.Lost[lost] = _cheats.Lost.GetValueOrDefault(lost) + before - boss.Health;
            foreach (var cheat in boss.Cheats)
            {
                if (duel.IsOver || boss.IsDefeated) break;
                if (cheat.When == CheatWhen.Hurt && hurt) Fire(duel, boss, cheat, null, onEvent);
                else if (cheat.When == CheatWhen.Low && boss.Health < cheat.Below * boss.MaxHealth && !_cheats.Fired.ContainsKey(cheat)) Fire(duel, boss, cheat, null, onEvent);
            }
            _cheats.Health[boss] = boss.Health;
        }
    }

    /// <summary>True when the cheat answers this cast (its chance not rolled yet).</summary>
    private static bool Answers(DuelState duel, Combatant boss, Cheat cheat, Combatant actor, Spell spell, IReadOnlyList<Combatant> targets)
    {
        bool by = cheat.By switch
        {
            CheatBy.Enemy => duel.EnemiesOf(boss).Contains(actor),
            CheatBy.Ally => !ReferenceEquals(actor, boss) && duel.AlliesOf(boss).Contains(actor),
            CheatBy.Self => ReferenceEquals(actor, boss),
            _ => true,
        };
        return by && cheat.Matches(spell)
            && (!cheat.OnMe || targets.Contains(boss))
            && (!cheat.OnOthers || targets.Any(t => !ReferenceEquals(t, actor)))
            && (cheat.CasterHas is not { } kind || actor.Effects.Any(e => e.Kind == kind));
    }

    /// <summary>One roll when the chance is less than 1. False when it does not go off (or went off already and goes off once).</summary>
    private bool Rolled(DuelState duel, Combatant boss, Cheat cheat)
    {
        if (cheat.Once && _cheats.Fired.ContainsKey(cheat)) return false;
        if (cheat.MinEnemies > 0 && Wizards(duel, boss) < cheat.MinEnemies) return false;
        if (cheat.UnlessHurt && _cheats.HurtThisRound.Contains(boss)) return false;
        if (cheat.StandIn > 0 && cheat.Spells.Count > 0 && duel.TeamOf(boss).Any(mate => !ReferenceEquals(mate, boss) && !mate.IsDefeated && duel.IsThere(mate)
                && mate.Cheats.Any(c => c.StandIn > 0 && c.StandIn < cheat.StandIn && c.Spells.Count > 0 && c.Spells[0].Id == cheat.Spells[0].Id))) return false;
        return cheat.Chance >= 1.0 || _rng.NextDouble() < cheat.Chance;
    }

    private void Count(Cheat cheat) => _cheats.Fired[cheat] = _cheats.Fired.GetValueOrDefault(cheat) + 1;

    /// <summary>True when it went off.</summary>
    private bool Fire(DuelState duel, Combatant boss, Cheat cheat, Combatant? caster, Action<DuelEvent>? onEvent, IReadOnlyList<Combatant>? answered = null)
    {
        if (cheat.Change is not null || !Rolled(duel, boss, cheat)) return false;
        int times = _cheats.Fired.GetValueOrDefault(cheat);
        Count(cheat);
        if (cheat.Says is { } words) onEvent?.Invoke(new DuelEvent.CheatSaid(boss, words));
        if (cheat.Spells.Count == 0) return true;
        var spell = !cheat.OneOf ? cheat.Spells[Math.Min(times, cheat.Spells.Count - 1)]
            : cheat.Spells.Count == 1 ? cheat.Spells[0] : cheat.Spells[Math.Min((int)(_rng.NextDouble() * cheat.Spells.Count), cheat.Spells.Count - 1)];
        var on = cheat.OneOf && spell.Mode == TargetMode.Self ? new[] { boss } : Whom(duel, boss, cheat.On, caster, answered);
        if (on.Count == 0) return true;

        _cheats.Busy = true;
        try
        {
            var result = _resolver.Land(duel, boss, spell, on, isTreasure: false);
            onEvent?.Invoke(new DuelEvent.SpellCast(null, result) { Cheat = cheat });
            TellTargets(duel, result, onEvent);
            SettleMinions(duel, onEvent);
        }
        finally { _cheats.Busy = false; }
        foreach (var b in Cheaters(duel)) _cheats.Health[b] = b.Health;     // what a cheat did is no hurt
        return true;
    }

    private IReadOnlyList<Combatant> Whom(DuelState duel, Combatant boss, CheatOn on, Combatant? caster, IReadOnlyList<Combatant>? answered)
    {
        switch (on)
        {
            case CheatOn.Self: return new[] { boss };
            case CheatOn.Team: return duel.TargetsOf(boss, TargetMode.AllAllies, null).Where(c => !c.IsDefeated).ToArray();
            case CheatOn.Enemies: return duel.EnemiesOf(boss).Where(c => !c.IsDefeated).ToArray();
            case CheatOn.Caster: return caster is { IsDefeated: false } && duel.IsThere(caster) ? new[] { caster } : Array.Empty<Combatant>();
            case CheatOn.RandomEnemy:
            {
                var all = duel.EnemiesOf(boss).Where(c => !c.IsDefeated).ToArray();
                if (all.Length <= 1) return all;
                return new[] { all[Math.Min((int)(_rng.NextDouble() * all.Length), all.Length - 1)] };
            }
            case CheatOn.WeakestAlly:
            {
                var weakest = duel.TargetsOf(boss, TargetMode.AllAllies, null).Where(c => !c.IsDefeated && c.AsMinion is null)
                    .OrderBy(c => (double)c.Health / c.MaxHealth).ThenBy(c => c.Place).FirstOrDefault();
                return weakest is null ? Array.Empty<Combatant>() : new[] { weakest };
            }
            case CheatOn.Targets: return (answered ?? Array.Empty<Combatant>()).Where(c => !c.IsDefeated && duel.IsThere(c)).Distinct().ToArray();
            default: return Array.Empty<Combatant>();
        }
    }
}
