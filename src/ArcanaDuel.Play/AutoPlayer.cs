using ArcanaDuel.Core;

namespace ArcanaDuel.Play;

/// <summary>
/// Plays the player's seat through the SAME public commands as clicks (never over Core objects). Two policies:
/// a seeded <see cref="Policy.Random"/> legal clicker (used by the stress test and <c>--autoplay</c> random mode)
/// and a <see cref="Policy.Sensible"/> greedy (used by <c>--autoplay</c> default). Reusable by both programs and
/// the tests: call <see cref="Run"/> to drive a whole duel to <see cref="DuelStep.DuelOver"/>.
/// </summary>
public sealed class AutoPlayer
{
    public enum Policy { Random, Sensible }

    private readonly DuelSession _session;
    private readonly Policy _policy;
    private readonly Random _rng;
    private int _subActions;

    public AutoPlayer(DuelSession session, Policy policy, int seed)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _policy = policy;
        _rng = new Random(seed);
    }

    /// <summary>
    /// Drains steps and answers prompts until the duel ends, finishing every step. Returns the final
    /// <see cref="DuelStep.DuelOver"/>. Throws on an engine error or if <paramref name="timeout"/> elapses.
    /// </summary>
    public DuelStep.DuelOver Run(TimeSpan? timeout = null, Action<DuelStep>? onStep = null)
    {
        var limit = timeout ?? TimeSpan.FromSeconds(30);
        var start = DateTime.UtcNow;

        while (true)
        {
            var step = _session.TryTake();
            if (step is not null)
            {
                onStep?.Invoke(step);
                _session.Finished(step);
                if (step is DuelStep.DuelOver over) return over;
                continue;
            }

            if (_session.Error is { } err)
                throw new InvalidOperationException("The engine thread died during autoplay.", err);

            if (_session.IsChoosing && !_session.HasHeldPick)
                ActOnce(_session.View);
            else
                _session.WaitForWork(25);       // a held pick (host-judge, multiplayer PvE) waits for the lock; do not pick again

            if (DateTime.UtcNow - start > limit)
                throw new TimeoutException("Autoplay did not reach DuelOver in time (possible hang).");
        }
    }

    private void ActOnce(DuelView view)
    {
        if (_policy == Policy.Random) ActRandom(view);
        else ActSensible(view);
    }

    // ---- random legal clicker ----

    private void ActRandom(DuelView view)
    {
        // Occasionally fiddle with cards (discard / draw treasure) before committing to an action.
        if (_subActions < 6 && _rng.NextDouble() < 0.3)
        {
            if (_rng.NextDouble() < 0.5 && view.Hand.Count > 0)
                _session.Discard(view.Hand[_rng.Next(view.Hand.Count)].Id);
            else
                _session.DrawTreasure();
            _subActions++;
            return;
        }

        if (view.Hand.FirstOrDefault(c => c.Spell.IsEnchant) is { } enchant && Enchanting.Fits(view, enchant.Id) is { Count: > 0 } fits && _rng.NextDouble() < 0.6)
        {
            _session.Enchant(enchant.Id, fits[_rng.Next(fits.Count)]);
            _subActions++;
            return;
        }

        if (view.Fusions.FirstOrDefault(f => f.PartnerId is not null) is { PartnerId: { } partner } pair && _rng.NextDouble() < 0.6)
        {
            var versions = Fusing.Versions(view, pair.CardId, partner);
            _session.Fuse(pair.CardId, partner, versions.Count > 1 ? versions[_rng.Next(versions.Count)].Id : null);
            _subActions++;
            return;
        }

        // Occasionally an odd / no-op click (exercises the refusal path).
        if (_rng.NextDouble() < 0.1)
        {
            _session.Cast(-1, null);
            _subActions++;
            return;
        }

        // Terminal: try a random affordable card at a random legal target, else pass. Either way the turn ends.
        var affordable = view.Hand.Where(c => c.CanPay && !c.Spell.IsEnchant && WhyNot.Cast(view, c.Id, isChoosing: true) is null).ToList();
        if (affordable.Count > 0)
        {
            var card = affordable[_rng.Next(affordable.Count)];
            var r = Targeting.For(view, card.Spell) is { Several: true } some
                ? _session.CastOn(card.Id, some.Choices.OrderBy(_ => _rng.Next()).Take(1 + _rng.Next(some.Choices.Count)).ToArray())
                : _session.Cast(card.Id, RandomTarget(view, card.Spell));
            if (r.Accepted) { _subActions = 0; return; }
        }
        _session.Pass();
        _subActions = 0;
    }

    private Seat? RandomTarget(DuelView view, Spell spell)
    {
        switch (spell.Mode)
        {
            case TargetMode.SingleEnemy:
            {
                var enemies = Targeting.For(view, spell).Choices;
                return enemies.Count == 0 ? null : enemies[_rng.Next(enemies.Count)];
            }
            case TargetMode.EnemyMinion or TargetMode.SelfOrAlly or TargetMode.OtherAlly:
            {
                var choices = Targeting.For(view, spell).Choices;
                return choices[_rng.Next(choices.Count)];
            }
            default:
                return null;
        }
    }

    // ---- sensible greedy ----

    private void ActSensible(DuelView view)
    {
        if (view.Fusions.FirstOrDefault(f => f.PartnerId is not null) is { PartnerId: { } partner } pair)
        {
            _session.Fuse(pair.CardId, partner);
            return;
        }

        // The first enchant that fits, on the dearest card it fits on.
        foreach (var enchant in view.Hand.Where(c => c.Spell.IsEnchant))
            if (Enchanting.Fits(view, enchant.Id) is { Count: > 0 } fits)
            {
                _session.Enchant(enchant.Id, fits.MaxBy(id => view.Hand.First(c => c.Id == id).Spell.PipValue));
                return;
            }

        // Dead weight: once per turn, shed an unaffordable card to cycle the hand.
        if (_subActions == 0)
        {
            var deadweight = view.Hand.FirstOrDefault(c => !c.CanPay);
            if (deadweight is not null && view.Hand.Count >= CardPiles.MaxHand)
            {
                _session.Discard(deadweight.Id);
                _subActions++;
                return;
            }
        }

        foreach (var card in view.Hand.Where(c => c.CanPay && !c.Spell.IsEnchant).OrderByDescending(c => c.Spell.PipValue))
        {
            if (WhyNot.Cast(view, card.Id, isChoosing: true) is not null || card.Spell.OnlySummons && view.Player.MinionWouldReplace) continue;
            var target = SensibleTarget(view, card.Spell);
            if (target is null && card.Spell.Mode is TargetMode.SingleEnemy) continue; // no enemy for a single-target
            var r = Targeting.For(view, card.Spell) is { Several: true } some ? _session.CastOn(card.Id, some.Choices) : _session.Cast(card.Id, target);
            if (r.Accepted) { _subActions = 0; if (_session.CanTakeBack) _session.Confirm(); return; }
        }

        _session.Pass();
        if (_session.CanTakeBack) _session.Confirm();
        _subActions = 0;
    }

    private static Seat? SensibleTarget(DuelView view, Spell spell)
    {
        switch (spell.Mode)
        {
            case TargetMode.SingleEnemy:
            {
                WizardView? weakest = null;
                foreach (var w in view.Wizards)
                    if (w.Side == 1 && !w.IsDefeated && w.IsInPlay && (weakest is null || w.Health < weakest.Health))
                        weakest = w;
                return weakest?.Seat;
            }
            case TargetMode.SelfOrAlly:
                return view.Player.Seat;
            case TargetMode.EnemyMinion or TargetMode.OtherAlly:
                return Targeting.For(view, spell).Choices[0];
            default:
                return null;
        }
    }
}
