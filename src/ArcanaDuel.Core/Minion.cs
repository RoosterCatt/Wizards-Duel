namespace ArcanaDuel.Core;

/// <summary>Which of the spells of a step a minion casts. Only those it can pay for and that would do something count.</summary>
public enum MinionPick
{
    /// <summary>Any of them, each as likely.</summary>
    Any,

    /// <summary>Any of those it has not cast yet.</summary>
    New,

    /// <summary>The first in the list that can be done.</summary>
    First,
}

/// <summary>Who gets the good spells of a step. A heal always goes to whichever of the two has lost the bigger part of its health. On a side with a person
/// (<see cref="DuelState.PeopleTeams"/>) heals and shields go to whoever of the side is hurt most, whatever the step says, as long as somebody is hurt.</summary>
public enum MinionAim
{
    /// <summary>The wizard it helps.</summary>
    Wizard,

    /// <summary>One of the two, rolled.</summary>
    Either,

    Self,
}

/// <summary>One turn in a minion's list. Without spells it is a rest.</summary>
public sealed record MinionStep(IReadOnlyList<Spell> Spells)
{
    public MinionPick Pick { get; init; }
    public MinionAim Aim { get; init; }
}

/// <summary>A minion as a card brings it. Its spells come one after the other, then it leaves. <paramref name="Ways"/>: the lists it may
/// follow; with several, one is rolled on its first turn.</summary>
public sealed record MinionKind(string Id, string Name, string SchoolId, int Rank, IReadOnlyList<IReadOnlyList<MinionStep>> Ways)
{
    public const int StartingPips = 1;

    /// <summary>The spells it casts before it leaves.</summary>
    public int Casts => Ways[0].Count(s => s.Spells.Count > 0);

    /// <summary>All its health. Worked out from two known ones of rank 3 (mechanics.md, section 17).</summary>
    public int HealthAt(int level) => Math.Max(1, 282 * Rank * level / 100);

    public bool Equals(MinionKind? other) => other is not null && Id == other.Id;
    public override int GetHashCode() => Id.GetHashCode(StringComparison.Ordinal);
}

/// <summary>Why a minion is no longer there.</summary>
public enum MinionExit
{
    Defeated,

    /// <summary>It has cast all its spells.</summary>
    Done,

    /// <summary>Its wizard brought another one.</summary>
    Replaced,

    Sacrificed,
}

/// <summary>What a minion has chosen to do: a spell with who it is for, or no spell. <paramref name="Rests"/>: its list says rest, so the next turn brings the next step.</summary>
internal sealed record MinionPlan(Spell? Spell, Combatant? Target, bool Rests = false);

/// <summary>What a <see cref="Combatant"/> has when it is a minion.</summary>
public sealed class MinionPart
{
    internal MinionPart(MinionKind kind, Combatant owner, int health)
    {
        Kind = kind;
        Owner = owner;
        FullHealth = health;
        RanksLeft = kind.Rank;
        CastsLeft = kind.Casts;
    }

    public MinionKind Kind { get; }
    public Combatant Owner { get; }

    /// <summary>All the health it came with.</summary>
    public int FullHealth { get; }

    /// <summary>The shares of its health that are left: one for each rank, and a sap takes one.</summary>
    public int RanksLeft { get; internal set; }

    /// <summary>The spells it still casts before it leaves.</summary>
    public int CastsLeft { get; internal set; }

    /// <summary>It came this round: it does nothing yet and nothing can be done to it.</summary>
    public bool Arriving { get; internal set; } = true;

    /// <summary>The wizard of the other side it helps for now, and for how many more of its turns.</summary>
    public Combatant? Borrower { get; private set; }
    public int BorrowedTurns { get; private set; }

    /// <summary>The wizard it helps now.</summary>
    public Combatant Helps => Borrower ?? Owner;

    /// <summary>It has not had a round yet.</summary>
    internal bool IsNew { get; set; } = true;

    internal bool Sacrificed { get; set; }

    private int? _way;
    private int _step;
    private readonly HashSet<string> _cast = new();
    private MinionPlan? _plan;

    /// <summary>The spell it has chosen for this round and who it is for, until its turn is over: for the screens of its own side. Null when it rests, has nothing to cast, or chooses only
    /// on its turn (PvP).</summary>
    public (Spell Spell, Combatant? Target)? Chosen => _plan is { Spell: { } spell } p ? (spell, p.Target) : null;

    internal void Lend(Combatant to, int turns, bool isOwnSide)
    {
        Borrower = isOwnSide ? null : to;
        BorrowedTurns = isOwnSide ? 0 : turns;
        _plan = null;                  // it helps somebody else now: it chooses anew
    }

    internal void TurnOver()
    {
        if (BorrowedTurns > 0 && --BorrowedTurns == 0) Borrower = null;
    }

    /// <summary>It starts with its first spell again.</summary>
    internal void Restart()
    {
        _way = null;
        _step = 0;
        _cast.Clear();
        CastsLeft = Kind.Casts;
        _plan = null;
    }

    internal bool IsDone => _way is { } w && _step >= Kind.Ways[w].Count;

    /// <summary>PvE: it chooses while everybody chooses (user, 2026-12-22), and <see cref="TakePlan"/> brings it out on its turn. One that is done, or can not act now, chooses nothing, and
    /// what it chose in an earlier round is forgotten.</summary>
    internal void Plan(DuelState duel, Combatant self, bool can, IRandom rng) => _plan = can && !IsDone ? Choose(duel, self, rng) : null;

    /// <summary>It was stunned: what it chose for this round does not come. The next round it chooses again, so no dice change.</summary>
    internal void Forget() => _plan = null;

    /// <summary>True when it has nothing left to do: it leaves. A rest it has chosen for this turn still counts.</summary>
    internal bool Leaves => _plan is null && IsDone;

    /// <summary>What it does on its turn: what it chose with the others, or a choice made now (PvP, or its plan fell away: <see cref="Lend"/>, <see cref="Restart"/>).</summary>
    internal MinionPlan TakePlan(DuelState duel, Combatant self, IRandom rng)
    {
        var plan = _plan ?? Choose(duel, self, rng);
        _plan = null;
        if (plan.Rests) _step++;
        return plan;
    }

    /// <summary>A spell with who it is for, or nothing.</summary>
    private MinionPlan Choose(DuelState duel, Combatant self, IRandom rng)
    {
        int Roll(int of) => of < 2 ? 0 : Math.Min((int)(rng.NextDouble() * of), of - 1);
        _way ??= Roll(Kind.Ways.Count);
        var step = Kind.Ways[_way.Value][_step];
        if (step.Spells.Count == 0) return new(null, null, Rests: true);

        bool onSelf = step.Aim == MinionAim.Self || Helps.IsDefeated;
        var can = new List<(Spell Spell, Combatant? Target)>();
        foreach (var spell in step.Spells)
        {
            if (!self.Pips.CanAfford(spell) || (step.Pick == MinionPick.New && _cast.Contains(spell.Id))) continue;
            var target = spell.Mode switch
            {
                TargetMode.SingleEnemy => Foe(duel, self),
                TargetMode.SelfOrAlly when spell.Effects.Any(e => e is HealEffect or HotEffect) => NeedsMore(self, Helps),
                TargetMode.SelfOrAlly => onSelf ? self : Helps,
                _ => null,
            };
            if (duel.TargetsOf(self, spell.Mode, target) is { Count: > 0 } on && DoesSomething(spell, on)) can.Add((spell, target));
        }
        if (can.Count == 0) return new(null, null);
        var pick = can[step.Pick == MinionPick.First ? 0 : Roll(can.Count)];
        if (step.Aim == MinionAim.Either && pick.Target == Helps && pick.Spell.Mode == TargetMode.SelfOrAlly && Roll(2) == 1) pick.Target = self;
        // After the last roll, so the dice stay as they were.
        if (Borrower is null && duel.IsPeoples(Owner) && pick.Spell.Mode == TargetMode.SelfOrAlly && HealsOrShields(pick.Spell)) pick.Target = MostHurt(duel, self) ?? pick.Target;
        return new(pick.Spell, pick.Target);
    }

    private static bool HealsOrShields(Spell spell) => spell.Effects.Any(e => e is HealEffect or HotEffect or ShieldEffect or AbsorbEffect);

    /// <summary>The living one of its side with the smallest share of its health left, a wizard before any minion, the first by place on a tie. Null when nobody is hurt.</summary>
    private static Combatant? MostHurt(DuelState duel, Combatant self) =>
        duel.AlliesOf(self).Where(c => !c.IsDefeated && c.Health < c.MaxHealth && c.AsMinion?.Borrower is null)
            .OrderBy(c => c.AsMinion is not null).ThenBy(c => (double)c.Health / c.MaxHealth).ThenBy(DuelState.OrderOf).FirstOrDefault();

    /// <summary>The spell of its list is cast. A fizzled one is not and comes again.</summary>
    internal void HasCast(Spell spell)
    {
        _step++;
        _cast.Add(spell.Id);
        CastsLeft--;
    }

    /// <summary>The one across from it, else the first wizard there is.</summary>
    private static Combatant? Foe(DuelState duel, Combatant self)
    {
        var foes = DuelState.Heeding(duel.EnemiesOf(self));
        return foes.FirstOrDefault(f => f.Place == self.Place) ?? foes.OrderBy(f => f.AsMinion is not null).ThenBy(DuelState.OrderOf).FirstOrDefault();
    }

    private static Combatant NeedsMore(Combatant self, Combatant wizard) =>
        (double)self.Health / self.MaxHealth < (double)wizard.Health / wizard.MaxHealth ? self : wizard;

    /// <summary>A spell that only removes needs something to remove, and one for several needs more than one.</summary>
    private static bool DoesSomething(Spell spell, IReadOnlyList<Combatant> on)
    {
        bool There(int least, Thing what) => on.Any(c => c.Standing.Count(what) >= least);
        bool One(SpellEffect effect) => effect switch
        {
            CleanseEffect c => There(c.Count > 1 ? 2 : 1, c.What switch { Hanging.Charm => Thing.HarmfulCharm, Hanging.Ward => Thing.HarmfulWard, _ => Thing.DamageOverTime }),
            LengthenEffect l => There(1, l.Heal ? Thing.HealOverTime : Thing.DamageOverTime),
            DispelEffect d => There(d.Reach == DispelReach.Newest ? 1 : 2, d.Kind == DispelKind.Ward ? Thing.HelpfulWard : Thing.HelpfulCharm),
            _ => true,
        };
        return spell.Effects.Any(One);
    }
}
