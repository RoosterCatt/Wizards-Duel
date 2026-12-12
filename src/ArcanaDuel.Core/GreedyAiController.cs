namespace ArcanaDuel.Core;

/// <summary>
/// A pure, deterministic enemy AI: each turn it casts the most expensive spell it can legally
/// afford, at the weakest living enemy.
///
/// <para><b>Heuristic (PINNED):</b> keep only candidates that are affordable now
/// (<see cref="PipPool.CanAfford"/> with <c>sameSchool = spell.SchoolId == actor.SchoolId</c>) and,
/// when the actor has a <see cref="Deck"/>, allowed by it (so the AI never wastes a turn on the
/// engine's off-deck pass-guard). Order the survivors by highest <see cref="Spell.PipCost"/>;
/// equal costs are broken by candidate order (earlier in the injected list wins). The first spell
/// in that order whose target resolves is returned. No health or role conditioning.</para>
///
/// <para><b>With a hand</b> (<see cref="Combatant.Cards"/>): the candidates are the cards in the hand, in hand order,
/// and the physical card is returned. The injected list and the deck are not used. It never discards or draws treasure.
/// <b>Reshuffle:</b> considered only when the main deck is empty and the discard pile is not, so never by a combatant
/// without a hand.</para>
///
/// <para><b>Targeting:</b> <see cref="TargetMode.AllEnemies"/> returns a cast with no explicit
/// target (the engine expands it). <see cref="TargetMode.SingleEnemy"/> targets the living enemy
/// with the lowest current <see cref="Combatant.Health"/>; ties go to the lowest index in the enemy
/// team's list; with no living enemy the spell is skipped and the next-best candidate is tried.
/// <see cref="TargetMode.SelfOrAlly"/> targets the actor. If nothing is castable the result is
/// <see cref="DuelAction.Pass"/>; this method never throws for a legal duel state and never stalls.</para>
///
/// <para><b>Purity:</b> reads state, mutates nothing, takes no <see cref="IRandom"/> -- it adds no
/// RNG draws, so a duel's scripted/seeded roll sequence is unchanged by who is driving. Identical
/// state always yields an identical action. Candidates are injected (no content-pack dependency);
/// the caller resolves them from the combatant's deck.</para>
/// </summary>
public sealed class GreedyAiController : IDuelController
{
    private readonly IReadOnlyList<Spell> _candidates;

    public GreedyAiController(IReadOnlyList<Spell> candidates)
    {
        _candidates = candidates ?? throw new ArgumentNullException(nameof(candidates));
    }

    public DuelAction SelectAction(DuelState duel, Combatant actor, CardSelection? cards)
    {
        if (cards is not null)
        {
            Fuser.Use(cards);
            Enchanter.Use(cards);
        }
        return SelectAction(duel, actor);
    }

    public DuelAction SelectAction(DuelState duel, Combatant actor)
    {
        ArgumentNullException.ThrowIfNull(duel);
        ArgumentNullException.ThrowIfNull(actor);

        var wizards = duel.EnemiesOf(actor).Where(c => c.AsMinion is null).ToArray();
        var enemyTeam = DuelState.Heeding(duel.PacifyRedirected(actor, wizards));

        var cards = actor.Cards;
        bool reshuffleHelps = cards is { MainCount: 0, DiscardPile.Count: > 0 };
        var options = cards is null
            ? _candidates.Where(s => actor.Deck is null || actor.Deck.Allows(s.Id)).Select(s => (Spell: s, Card: (Card?)null))
            : cards.Hand.Where(c => c.IsCastable).Select(c => (c.Spell, Card: (Card?)c));

        // Best-first: highest PipCost, ties by candidate order (LINQ OrderBy is a stable sort).
        var ranked = options
            .Where(o => actor.Pips.CanAfford(o.Spell)
                        && (reshuffleHelps || !o.Spell.IsReshuffle)
                        && duel.IsUsable(actor, o.Spell) && !(o.Spell.OnlySummons && duel.WouldReplace(actor)))
            .OrderByDescending(o => o.Spell.PipValue);

        foreach (var (spell, card) in ranked)
        {
            DuelAction Cast(Combatant? target) =>
                card is null ? DuelAction.Cast(spell, target) : DuelAction.Cast(card, target);

            switch (spell.Mode)
            {
                case TargetMode.AllEnemies:
                case TargetMode.AllAllies:
                    return Cast(null);          // no explicit target; the engine expands it

                case TargetMode.SelfOrAlly:
                case TargetMode.SelectedAllies:
                case TargetMode.Self:
                    if (spell.Effects.All(e => e is ThreatEffect)) break;
                    if (spell.Foreseen(actor.Standing, actor.Standing).Spell is null) break;     // nothing there for it
                    return Cast(actor);

                // Its minion is worth more to it than what it would get for it, unless it is in danger.
                case TargetMode.OwnMinion when !spell.Effects.Any(e => e is SacrificeEffect or DamageEffect) || actor.Health * 4 < actor.MaxHealth:
                    return Cast(null);

                case TargetMode.EnemyMinion:
                    return Cast(duel.EnemiesOf(actor).First(c => c.AsMinion is not null));

                case TargetMode.SingleEnemy:
                case TargetMode.SelectedEnemies:      // the weakest alone
                {
                    Combatant? weakest = null;
                    for (int i = 0; i < enemyTeam.Count; i++) // strict '<' keeps the lowest index on ties
                    {
                        var e = enemyTeam[i];
                        if (e.IsDefeated) continue;
                        if (weakest is null || e.Health < weakest.Health) weakest = e;
                    }
                    if (weakest is not null && spell.Foreseen(actor.Standing, weakest.Standing).Spell is not null) return Cast(weakest);
                    break; // no living enemy, or nothing on it for the card: not castable, fall through to the next-best candidate
                }
            }
        }

        return DuelAction.Pass;
    }
}
