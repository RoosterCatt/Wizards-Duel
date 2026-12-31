using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Lanes;

/// <summary>What a monster of the lanes is good at (user, 2026-12-29: "attack, defend, healer, and support", "a 5th monster type called boss", and 2026-12-30 "a sub group for boss and call it mini boss"). The names stand in lane-cards.json; a new one goes to the end.</summary>
public enum LaneKind { Attack, Defend, Heal, Support, Boss, Miniboss }

public static class LaneKinds
{
    /// <summary>As the page shows them: a boss last.</summary>
    public static IReadOnlyList<LaneKind> InOrder { get; } = [LaneKind.Attack, LaneKind.Defend, LaneKind.Heal, LaneKind.Support, LaneKind.Miniboss, LaneKind.Boss];
    /// <summary>Both kinds of bosses have the same cards and play the same way.</summary>
    public static bool IsBoss(this LaneKind kind) => kind is LaneKind.Boss or LaneKind.Miniboss;
    internal static LaneKind Group(this LaneKind kind) => kind.IsBoss() ? LaneKind.Boss : kind;
}

/// <summary>Plays a monster by its <see cref="LaneKind"/>: one turn it helps when somebody needs it and it holds the card for it, the next one it plays like every other enemy. It rolls nothing.</summary>
internal sealed class LaneMonsterController(LaneKind kind, IDuelController other) : IDuelController
{
    /// <summary>Below this share of its health somebody is healed.</summary>
    private const double Hurt = 0.75;
    private bool _helped;

    public DuelAction SelectAction(DuelState duel, Combatant actor) => SelectAction(duel, actor, null);

    public DuelAction SelectAction(DuelState duel, Combatant actor, CardSelection? cards)
    {
        if (kind != LaneKind.Attack && !_helped && Help(duel, actor) is { } help) { _helped = true; return help; }
        _helped = false;
        return other.SelectAction(duel, actor, cards);
    }

    private DuelAction? Help(DuelState duel, Combatant actor)
    {
        if (actor.Cards is null) return null;
        var hand = actor.Cards.Hand.Where(c => c.IsCastable && actor.CanPay(c.Spell) && duel.IsUsable(actor, c.Spell) && !LaneCards.Hurts(c.Spell)).ToArray();
        // A boss looks after itself, the others first after their friends.
        var team = kind.IsBoss() ? [actor] : duel.AlliesOf(actor).Where(c => !c.IsDefeated && !c.BehindGuards).ToArray();
        return kind switch
        {
            LaneKind.Heal => Heal(hand, team),
            LaneKind.Defend => Shield(hand, team, actor) ?? Soften(duel, hand, actor),
            LaneKind.Support => Boost(duel, hand, team, actor),
            _ => Heal(hand, team) ?? Shield(hand, team, actor) ?? Soften(duel, hand, actor) ?? Boost(duel, hand, team, actor),
        };
    }

    private static double Share(Combatant c) => (double)c.Health / c.MaxHealth;

    private static DuelAction? Heal(Card[] hand, Combatant[] team)
    {
        var hurt = team.Where(c => Share(c) < Hurt).OrderBy(Share).ThenBy(DuelState.OrderOf).ToArray();
        if (hurt.Length == 0) return null;
        foreach (var who in hurt)
        {
            // One that heals over some rounds is no use to somebody who has one already: then the next one who is hurt.
            bool still = who.Effects.Any(e => e.Kind == CombatantEffectKind.HealOverTime);
            var heals = hand.Where(c => c.Spell.Effects.Any(e => e is HealEffect or HotEffect) && !(still && c.Spell.Effects.Any(e => e is HotEffect))).OrderByDescending(c => c.Spell.PipCost).ThenBy(c => c.Id).ToArray();
            // The one for all only when more than one needs it.
            if (Cast(heals.FirstOrDefault(c => c.Spell.Mode == TargetMode.AllAllies == hurt.Length > 1) ?? heals.FirstOrDefault(), who) is { } heal) return heal;
        }
        return null;
    }

    private static DuelAction? Shield(Card[] hand, Combatant[] team, Combatant actor)
    {
        var bare = team.Where(c => c.Effects.All(e => e.Kind != CombatantEffectKind.Shield)).OrderBy(Share).ThenBy(c => ReferenceEquals(c, actor)).ThenBy(DuelState.OrderOf).ToArray();
        if (bare.Length == 0) return null;
        var shields = hand.Where(c => c.Spell.Effects.Any(e => e is ShieldEffect)).OrderByDescending(c => c.Spell.PipCost).ThenBy(c => c.Id).ToArray();
        return Cast(shields.FirstOrDefault(c => c.Spell.Mode == TargetMode.AllAllies == bare.Length > 1) ?? shields.FirstOrDefault(), bare[0]);
    }

    /// <summary>Enemies that hit softer or lose a turn: the strongest one that has neither.</summary>
    private static DuelAction? Soften(DuelState duel, Card[] hand, Combatant actor)
    {
        var foes = DuelState.Heeding(duel.EnemiesOf(actor)).Where(c => !c.IsDefeated && !c.BehindGuards).OrderByDescending(c => c.Health).ThenBy(DuelState.OrderOf).ToArray();
        var strong = foes.Where(c => c.Effects.All(e => e.Kind != CombatantEffectKind.Weakness)).ToArray();
        if (strong.Length > 0)
        {
            var weak = hand.Where(c => c.Spell.Effects.Any(e => e is WeaknessEffect)).OrderByDescending(c => c.Spell.PipCost).ThenBy(c => c.Id).ToArray();
            if (Cast(weak.FirstOrDefault(c => c.Spell.Mode == TargetMode.AllEnemies == strong.Length > 1) ?? weak.FirstOrDefault(), strong[0]) is { } soft) return soft;
        }
        return foes.FirstOrDefault(c => !c.StunnedNextAction && !c.StunImmune && c.StunBlocks == 0) is { } awake ? Cast(hand.Where(c => c.Spell.Effects.Any(e => e is StunEffect)).OrderBy(c => c.Id).FirstOrDefault(), awake) : null;
    }

    private static DuelAction? Boost(DuelState duel, Card[] hand, Combatant[] team, Combatant actor)
    {
        // The strongest friend that has no blade yet; alone it is its own.
        var plain = team.Where(c => c.Effects.All(e => e.Kind != CombatantEffectKind.Blade)).OrderBy(c => ReferenceEquals(c, actor)).ThenByDescending(c => c.Health).ThenBy(DuelState.OrderOf).ToArray();
        if (plain.Length > 0)
        {
            var blades = hand.Where(c => c.Spell.Effects.Any(e => e is BladeEffect)).OrderByDescending(c => c.Spell.PipCost).ThenBy(c => c.Id).ToArray();
            if (Cast(blades.FirstOrDefault(c => c.Spell.Mode == TargetMode.AllAllies == plain.Length > 1) ?? blades.FirstOrDefault(), plain[0]) is { } blade) return blade;
        }
        var foe = DuelState.Heeding(duel.EnemiesOf(actor)).Where(c => !c.IsDefeated && !c.BehindGuards && c.Effects.All(e => e.Kind != CombatantEffectKind.Trap)).OrderBy(c => c.Health).ThenBy(DuelState.OrderOf).FirstOrDefault();
        return foe is null ? null : Cast(hand.Where(c => c.Spell.Mode is TargetMode.SingleEnemy or TargetMode.AllEnemies && c.Spell.Effects.Any(e => e is TrapEffect)).OrderByDescending(c => c.Spell.PipCost).ThenBy(c => c.Id).FirstOrDefault(), foe);
    }

    private static DuelAction? Cast(Card? card, Combatant on) => card is null ? null : DuelAction.Cast(card, card.Spell.Mode is TargetMode.AllAllies or TargetMode.AllEnemies or TargetMode.Self ? null : on);
}
