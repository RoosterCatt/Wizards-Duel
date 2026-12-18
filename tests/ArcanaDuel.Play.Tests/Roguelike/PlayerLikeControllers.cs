using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// TEST-ONLY scripted PLAYER-LIKE controllers (Step 1 yardstick). Each models a habit a person has and may ONLY cast a card that is in the wizard's
/// own hand, that it can pay for and that the duel says is usable: nothing is ever invented. Everything is deterministic: no clock, no hash order, and
/// the one noisy type seeds its dice from the duel seed and its own seat.
/// </summary>
internal enum PlayerLike { BladeStacker, ShieldReactive, Aggro, MixedNoisy, Medium }

internal abstract class ScriptedPlayer : IDuelController
{
    public DuelAction SelectAction(DuelState duel, Combatant actor) => DuelAction.Pass;

    public DuelAction SelectAction(DuelState duel, Combatant actor, CardSelection? cards)
    {
        if (cards is null) return DuelAction.Pass;
        var foes = DuelState.Heeding(duel.EnemiesOf(actor).Where(c => c.AsMinion is null && !c.IsDefeated).ToArray());
        if (foes.Count == 0) return DuelAction.Pass;
        return Choose(duel, actor, cards.Hand, foes);
    }

    protected abstract DuelAction Choose(DuelState duel, Combatant actor, IReadOnlyList<Card> hand, IReadOnlyList<Combatant> foes);

    // ---- what a card is (read from its own effects) ----

    protected static bool Ready(DuelState duel, Combatant actor, Card c) =>
        c.IsCastable && actor.Pips.CanAfford(c.Spell) && duel.IsUsable(actor, c.Spell);

    protected static bool OnSelf(Spell s) => s.Mode is TargetMode.Self or TargetMode.SelfOrAlly or TargetMode.AllAllies;

    /// <summary>An ordinary attack at one enemy or all of them: damaging, paid for, usable.</summary>
    protected static IEnumerable<Card> Attacks(DuelState duel, Combatant actor, IReadOnlyList<Card> hand) =>
        hand.Where(c => Ready(duel, actor, c) && c.Spell.IsDamaging && c.Spell.PipValue > 0
                        && c.Spell.Mode is TargetMode.SingleEnemy or TargetMode.AllEnemies);

    protected static bool GivesBlade(Spell s) => OnSelf(s) && !s.IsDamaging && s.AllEffects.Any(e => e is BladeEffect { Percent: > 0 });
    protected static bool IsTrap(Spell s) => s.Mode == TargetMode.SingleEnemy && !s.IsDamaging && s.AllEffects.Any(e => e is TrapEffect { Percent: > 0 });
    protected static bool IsHeal(Spell s) => OnSelf(s) && !s.IsDamaging && s.AllEffects.Any(e => e is HealEffect { Amount: > 0 } or HotEffect);
    protected static bool IsShield(Spell s) => OnSelf(s) && !s.IsDamaging && s.AllEffects.Any(e => e is ShieldEffect { Percent: > 0 });

    protected static int HealAmount(Spell s) => s.AllEffects.Sum(e => e switch { HealEffect h => h.Amount, HotEffect t => t.PerTick * t.Ticks, _ => 0 });

    /// <summary>Does this shield cover a hit of <paramref name="school"/>: universal, or naming the school.</summary>
    protected static bool CoversSchool(Spell s, string school) =>
        s.AllEffects.OfType<ShieldEffect>().Any(e => e.Percent > 0 && (e.Schools is not { Count: > 0 } || e.Schools.Contains(school)));

    protected static bool NamesSchool(Spell s, string school) =>
        s.AllEffects.OfType<ShieldEffect>().Any(e => e.Percent > 0 && e.Schools is { Count: > 0 } && e.Schools.Contains(school));

    protected static DuelAction Aim(Card card, Combatant actor, Combatant foe) => card.Spell.Mode switch
    {
        TargetMode.AllEnemies or TargetMode.Self or TargetMode.AllAllies => DuelAction.Cast(card),
        TargetMode.SelfOrAlly => DuelAction.Cast(card, actor),
        _ => DuelAction.Cast(card, foe),
    };

    /// <summary>The biggest affordable attack by pips; ties keep hand order (OrderByDescending is stable).</summary>
    protected static Card? Biggest(DuelState duel, Combatant actor, IReadOnlyList<Card> hand) =>
        Attacks(duel, actor, hand).OrderByDescending(c => c.Spell.PipValue).FirstOrDefault();

    protected static Card? Smallest(DuelState duel, Combatant actor, IReadOnlyList<Card> hand) =>
        Attacks(duel, actor, hand).OrderBy(c => c.Spell.PipValue).FirstOrDefault();

    protected static int Blades(Combatant who) => who.Effects.Count(e => e.Kind == CombatantEffectKind.Blade && e.Percent > 0);
    protected static int Traps(Combatant who) => who.Effects.Count(e => e.Kind == CombatantEffectKind.Trap);
}

/// <summary>P1: stacks blades (and traps on the first foe) toward one big hit; once it holds two it unloads its biggest affordable attack on the first
/// standing enemy. It telegraphs: the blades show on its plate for a turn or two before the hit.</summary>
internal sealed class BladeStackerPlayer : ScriptedPlayer
{
    public const int Stack = 2;

    protected override DuelAction Choose(DuelState duel, Combatant actor, IReadOnlyList<Card> hand, IReadOnlyList<Combatant> foes)
    {
        var big = Biggest(duel, actor, hand);
        int stacked = Blades(actor) + Traps(foes[0]);
        if (stacked < Stack)
        {
            var buff = hand.Where(c => Ready(duel, actor, c) && (GivesBlade(c.Spell) || IsTrap(c.Spell)))
                           .OrderBy(c => GivesBlade(c.Spell) ? 0 : 1).ThenBy(c => c.Spell.PipValue).FirstOrDefault();
            if (buff is not null) return Aim(buff, actor, foes[0]);
        }
        return big is null ? DuelAction.Pass : Aim(big, actor, foes[0]);
    }
}

/// <summary>P2: shields the SCHOOL that last hit it (it watches the duel go by), heals below 40% of its health, otherwise attacks with its biggest
/// affordable card at the first standing enemy.</summary>
internal sealed class ShieldReactivePlayer : ScriptedPlayer, IDuelWatcher
{
    public const double HealBelow = 0.40;

    // The school of the last spell that hurt each wizard (by reference: nothing here depends on a hash order, only on lookups).
    private readonly Dictionary<Combatant, string> _lastHitBy = new(ReferenceEqualityComparer.Instance);

    public void Saw(DuelEvent e)
    {
        if (e is DuelEvent.SpellCast { Result: { Landed: true } r })
            foreach (var t in r.Targets)
                if (t.DamageDealt > 0) _lastHitBy[t.Target] = r.Spell.SchoolId;
    }

    protected override DuelAction Choose(DuelState duel, Combatant actor, IReadOnlyList<Card> hand, IReadOnlyList<Combatant> foes)
    {
        if (actor.Health < HealBelow * actor.MaxHealth)
        {
            var heal = hand.Where(c => Ready(duel, actor, c) && IsHeal(c.Spell)).OrderByDescending(c => HealAmount(c.Spell)).FirstOrDefault();
            if (heal is not null) return Aim(heal, actor, foes[0]);
        }
        if (_lastHitBy.TryGetValue(actor, out var school) && !actor.WardsFor(school).Any(w => w.Kind == CombatantEffectKind.Shield))
        {
            // The shield that names the school first, then a universal one; the cheaper of equals.
            var shield = hand.Where(c => Ready(duel, actor, c) && IsShield(c.Spell) && CoversSchool(c.Spell, school))
                             .OrderBy(c => NamesSchool(c.Spell, school) ? 0 : 1).ThenBy(c => c.Spell.PipValue).FirstOrDefault();
            if (shield is not null) return Aim(shield, actor, foes[0]);
        }
        var big = Biggest(duel, actor, hand);
        return big is null ? DuelAction.Pass : Aim(big, actor, foes[0]);
    }
}

/// <summary>P3: always the biggest affordable hit on the LOWEST-health standing enemy; never defends.</summary>
internal sealed class AggroPlayer : ScriptedPlayer
{
    protected override DuelAction Choose(DuelState duel, Combatant actor, IReadOnlyList<Card> hand, IReadOnlyList<Combatant> foes)
    {
        var big = Biggest(duel, actor, hand);
        if (big is null) return DuelAction.Pass;
        var weakest = foes.Aggregate((a, b) => b.Health < a.Health ? b : a);   // first of equals
        return Aim(big, actor, weakest);
    }
}

/// <summary>P4: plays reasonably (one blade, then unload on the weakest enemy) but on a SEEDED ~20% of turns makes a deliberately poor legal choice: a smaller
/// hit on the sturdiest enemy, or a pointless support card. Its dice come from the duel seed and its own seat only, and exactly TWO draws are taken every
/// turn it acts, so the stream never depends on what was chosen.</summary>
internal sealed class MixedNoisyPlayer : ScriptedPlayer
{
    public const double Slip = 0.20;
    private readonly SeededRandom _dice;

    public MixedNoisyPlayer(int duelSeed, int team, int slot) =>
        _dice = new SeededRandom(unchecked(duelSeed * 7919 + team * 131 + slot * 17 + 40503));

    protected override DuelAction Choose(DuelState duel, Combatant actor, IReadOnlyList<Card> hand, IReadOnlyList<Combatant> foes)
    {
        double slip = _dice.NextDouble(), pick = _dice.NextDouble();    // always two draws, whatever happens next
        var weakest = foes.Aggregate((a, b) => b.Health < a.Health ? b : a);
        if (slip < Slip)
        {
            var sturdy = foes.Aggregate((a, b) => b.Health > a.Health ? b : a);
            // Pointless support: any castable, affordable card that neither hurts nor is a blade/trap/heal/shield it would use well (a charm for nothing, a stray aura...).
            var pointless = hand.Where(c => Ready(duel, actor, c) && !c.Spell.IsDamaging && OnSelf(c.Spell) && !GivesBlade(c.Spell) && !IsHeal(c.Spell)).FirstOrDefault();
            var small = Smallest(duel, actor, hand);
            if (pick < 0.5 && small is not null) return Aim(small, actor, sturdy);
            if (pointless is not null) return Aim(pointless, actor, sturdy);
            if (small is not null) return Aim(small, actor, sturdy);
            return DuelAction.Pass;
        }
        if (Blades(actor) < 1)
        {
            var blade = hand.Where(c => Ready(duel, actor, c) && GivesBlade(c.Spell)).OrderBy(c => c.Spell.PipValue).FirstOrDefault();
            if (blade is not null) return Aim(blade, actor, weakest);
        }
        var big = Biggest(duel, actor, hand);
        return big is null ? DuelAction.Pass : Aim(big, actor, weakest);
    }
}
