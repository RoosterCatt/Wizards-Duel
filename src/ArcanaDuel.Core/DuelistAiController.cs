namespace ArcanaDuel.Core;

/// <summary>
/// A pure, deterministic opponent that "plays like a wizard": it reasons about lethal, danger,
/// blades/traps, AoE, stripping and stunning, reshuffling and card cycling, from only what a player
/// could see. Built beside <see cref="GreedyAiController"/> (same <see cref="IDuelController"/> seam,
/// same injected-candidate construction contract); the greedy one is unchanged.
///
/// <para><b>What it may read (visibility, section 6):</b> every wizard's <see cref="Combatant.Health"/>,
/// <see cref="Combatant.MaxHealth"/>, <see cref="Combatant.Pips"/>, <see cref="Combatant.SchoolId"/> and
/// public <see cref="Combatant.Effects"/>/<see cref="Combatant.CharmsFor"/>/<see cref="Combatant.WardsFor"/>;
/// the turn circle (the two teams); its OWN hand (<see cref="Combatant.Cards"/>) and the SIZE of its own
/// decks. It never reads another wizard's hand or deck, nor its own deck's contents beyond the hand.</para>
///
/// <para><b>Purity:</b> reads state, mutates nothing except through the <see cref="CardSelection"/> it is
/// handed (discard/treasure draw). It takes no <see cref="IRandom"/> and adds no RNG draws, so the duel's
/// seeded roll sequence is unchanged by who is driving. Identical state always yields an identical action.
/// Candidates are injected (no content-pack dependency): a deckless actor picks from the injected list
/// filtered by its <see cref="Combatant.Deck"/>; a wizard with a hand picks the physical card.</para>
///
/// <para><b>Behaviours (section 6), in priority order:</b>
/// (1) <b>lethal now</b> — if an affordable attack's average-roll estimate (after blades/traps/shields/
/// resist/pierce/aura) would defeat a living enemy, take the surest then cheapest such kill;
/// (2) <b>defend</b> — if the lowest standing ally is at or below <see cref="DangerFraction"/> of its max
/// health, heal it (when it is below <see cref="CriticalFraction"/>) or put up a shield matching a standing
/// enemy's school;
/// (3 to 6) <b>look ahead</b> — <see cref="DuelistPlanner"/> plays the next turns with the cards in the hand and picks the
/// first move of the best line: save pips, lay blades and traps before a big hit, shield against a saved-up enemy, strip a
/// big shield, stun an enemy that can hit, reshuffle when the attacks left cannot finish the duel;
/// (7) <b>cycle cards</b> — let go of cards that cannot help in this duel, and swap weak attacks for treasure cards while
/// the other attacks in the hand are strong enough. It never lets go of its strongest attack;
/// (8) <b>no restack</b> — never lay a blade/shield/trap whose card is already on that target (it would not
/// stack). A treasure copy is a different source and does stack.</para>
/// </summary>
public class DuelistAiController : IDuelController
{
    /// <summary>At or below this fraction of max health a standing wizard is "in danger" (could fall to one
    /// big level-50 hit, which commonly removes a quarter to a third of a bar).</summary>
    private const double DangerFraction = 0.45;

    /// <summary>Below this fraction a shield may not be enough, so a heal is preferred to a shield.</summary>
    private const double CriticalFraction = 0.25;

    /// <summary>A weak attack is let go only while the other attacks in the hand add up to this part of the health
    /// the enemies have left (blades and traps do the rest).</summary>
    private const double AttackReserve = 0.7;

    private static readonly IReadOnlySet<string> NoSchools = new HashSet<string>();

    private protected readonly IReadOnlyList<Spell> _candidates;

    public DuelistAiController(IReadOnlyList<Spell> candidates)
    {
        _candidates = candidates ?? throw new ArgumentNullException(nameof(candidates));
    }

    public DuelAction SelectAction(DuelState duel, Combatant actor) => Choose(duel, actor);

    public DuelAction SelectAction(DuelState duel, Combatant actor, CardSelection? cards)
    {
        ArgumentNullException.ThrowIfNull(duel);
        ArgumentNullException.ThrowIfNull(actor);
        if (cards is not null)   // behaviour 7: cycle before choosing
        {
            Fuser.Use(cards);
            Enchanter.Use(cards);
            ManageCards(cards, actor, EnemiesOf(duel, actor));
            Enchanter.Use(cards);                                 // a treasure card may be one
            cards.ChoosePipSchool(WantedPips(cards.Hand, actor));
        }
        var action = Choose(duel, actor);
        return NeverStuck && cards is not null ? Unstuck(duel, actor, cards, action) : action;
    }

    /// <summary>An enemy that keeps doing something. On a turn it would pass, it lets go of every card it could cast now and does not want (one heal stays), so that new ones come: a hand full of cards for rare moments
    /// else stays full to the end. And it saves pips for <see cref="MostSaved"/> turns in a row at most, then its strongest attack comes.</summary>
    public bool NeverStuck { get; init; }
    private const int MostSaved = 2;
    private int _saved;

    private DuelAction Unstuck(DuelState duel, Combatant actor, CardSelection cards, DuelAction action)
    {
        if (action.Spell is not null) { _saved = 0; return action; }
        var enemies = EnemiesOf(duel, actor);
        if (enemies.Count == 0) return action;
        if (_saved >= MostSaved)
        {
            var hits = Options(actor).Where(o => duel.IsUsable(actor, o.Spell) && Afford(actor, o.Spell) && o.Spell.Mode is TargetMode.SingleEnemy or TargetMode.AllEnemies && DuelistPlanner.RawDamage(o.Spell) > 0)
                .OrderByDescending(o => DuelistPlanner.RawDamage(o.Spell)).ToList();
            if (hits.Count > 0)
            {
                _saved = 0;
                return Cast(hits[0], hits[0].Spell.Mode == TargetMode.SingleEnemy ? Weakest(enemies) : null);
            }
        }
        _saved++;
        bool healer = false;
        foreach (var card in cards.Hand.ToArray())
        {
            var spell = card.Spell.CastBy(actor.SchoolId);
            if (DuelistPlanner.RawDamage(spell) > 0 || card.IsCastable && !Afford(actor, spell)) continue;
            if (!healer && IsHealer(spell)) { healer = true; continue; }
            cards.Discard(card);
        }
        return action;
    }

    // --- top-level decision ------------------------------------------------------------------------

    private protected virtual DuelAction Choose(DuelState duel, Combatant actor)
    {
        ArgumentNullException.ThrowIfNull(duel);
        ArgumentNullException.ThrowIfNull(actor);

        var myTeam = duel.AlliesOf(actor).Where(c => c.AsMinion is null).ToArray();
        var enemies = EnemiesOf(duel, actor);
        var options = Options(actor).Where(o => duel.IsUsable(actor, o.Spell)).SelectMany(o => o.PerNumber(enemies.Count)).ToList();

        return TryLethal(duel, actor, options, enemies)
            ?? TryDefend(actor, options, myTeam, enemies)
            ?? TryMinions(duel, actor, options)
            ?? TryShape(actor, options)
            ?? Plan(duel, actor, options, myTeam, enemies)
            ?? DuelAction.Pass;
    }

    /// <summary>The wizards it fights. Against a side split in two teams of four (boss-4v8.md) only one team: the one a spell on all enemies
    /// hits when nobody is named (the team with more standing, the first on a tie), so what it plans and what lands agree (OURS, 0.8.3).</summary>
    private protected static IReadOnlyList<Combatant> EnemiesOf(DuelState duel, Combatant actor)
    {
        var all = duel.EnemiesOf(actor).Where(c => c.AsMinion is null).ToList();
        IReadOnlyList<Combatant> wizards = all;
        if (all.Any(e => duel.GroupOf(e) is not null))
        {
            var team = duel.TargetsOf(actor, TargetMode.AllEnemies, null);
            wizards = all.Where(team.Contains).ToList();
        }
        // U16: when every heeded enemy wizard is pacified, go for their living minions instead of the pacified wizard.
        return duel.PacifyRedirected(actor, wizards);
    }

    private protected IEnumerable<DuelistOption> Options(Combatant actor)
    {
        var cards = actor.Cards;
        return cards is null
            ? _candidates.Where(s => actor.Deck is null || actor.Deck.Allows(s.Id)).Select(s => new DuelistOption(s.CastBy(actor.SchoolId), null))
            : cards.Hand.Where(c => c.IsCastable).Select(c => new DuelistOption(c.Spell.CastBy(actor.SchoolId), c));
    }

    // --- behaviour 1: lethal now -------------------------------------------------------------------

    private protected DuelAction? TryLethal(DuelState duel, Combatant actor, IReadOnlyList<DuelistOption> options, IReadOnlyList<Combatant> enemies)
    {
        if (enemies.Count == 0) return null;

        var kills = new List<(DuelistOption Opt, IReadOnlyList<Combatant> Targets)>();
        foreach (var o in options)
        {
            if (!(o.Spell.IsDamaging || o.Spell.Better is not null) || !Afford(actor, o.Spell)) continue;
            if (o.Enemies > 0)
            {
                // As many as fall together, each with its share.
                var fall = (o.Enemies == 1 ? DuelState.Heeding(enemies) : enemies).Where(e => o.Seen(actor.Standing, e.Standing) is { } hit && EstimateHit(duel, hit, actor, e) >= e.Health)
                    .OrderBy(e => e.Health).Take(o.Enemies).ToArray();
                if (fall.Length == o.Enemies) kills.Add((o, enemies.Where(fall.Contains).ToArray()));
                continue;
            }
            switch (o.Spell.Mode)
            {
                case TargetMode.SingleEnemy:
                    foreach (var e in DuelState.Heeding(enemies))
                        if (o.Seen(actor.Standing, e.Standing) is { } seen && EstimateHit(duel, seen, actor, e) >= e.Health) kills.Add((o, new[] { e }));
                    break;
                case TargetMode.AllEnemies:
                    if (enemies.Any(e => o.Seen(actor.Standing, e.Standing) is { } hit && EstimateHit(duel, hit, actor, e) >= e.Health)) kills.Add((o, Array.Empty<Combatant>()));
                    break;
            }
        }
        if (kills.Count == 0) return null;

        // Surest first, then cheapest; stable order keeps the earlier option on further ties.
        var pick = kills
            .OrderByDescending(k => k.Opt.Spell.Accuracy + actor.AccuracyBonus)
            .ThenBy(k => k.Opt.Spell.PipValue)
            .ThenByDescending(k => k.Opt.Enemies)
            .First();
        return Cast(pick.Opt, pick.Targets);
    }

    // --- behaviour 2: defend -----------------------------------------------------------------------

    private protected DuelAction? TryDefend(Combatant actor, IReadOnlyList<DuelistOption> options,
        IReadOnlyList<Combatant> myTeam, IReadOnlyList<Combatant> enemies)
    {
        var lowest = myTeam.Where(c => !c.IsDefeated)
            .OrderBy(c => c.Health / (double)c.MaxHealth)
            .FirstOrDefault();
        if (lowest is null) return null;

        double frac = lowest.Health / (double)lowest.MaxHealth;
        if (frac > DangerFraction) return null;

        var enemySchools = enemies.Select(e => e.SchoolId).ToHashSet();
        options = options.Select(o => o.Seen(actor.Standing, HealTarget(o.Spell, actor, lowest).Standing)).OfType<DuelistOption>().ToList();

        // Pick the STRONGEST remedy, not the cheapest: the biggest heal, the biggest fitting shield. A token
        // heal (e.g. +120) does nothing against a 500+ hit, so magnitude, not pip-thrift, is what survives.
        DuelistOption? heal = options
            .Where(o => Afford(actor, o.Spell) && IsHealer(o.Spell))
            .OrderByDescending(o => HealAmount(o.Spell.ForPips(actor.Pips.PayableValue(o.Spell))))
            .Select(o => (DuelistOption?)o).FirstOrDefault();

        DuelistOption? shield = options
            .Where(o => Afford(actor, o.Spell) && ShieldFits(o.Spell, enemySchools)
                        && !Present(lowest, o.Spell.Id, CombatantEffectKind.Shield))   // behaviour 8
            .OrderByDescending(o => ShieldMagnitude(o.Spell))
            .Select(o => (DuelistOption?)o).FirstOrDefault();

        if (frac <= CriticalFraction && ReferenceEquals(lowest, actor) && heal is null
            && options.FirstOrDefault(o => Afford(actor, o.Spell) && o.Spell.Mode == TargetMode.OwnMinion && MinionHeal(o.Spell) > 0) is { Spell: not null } offer)
            return Cast(offer, (Combatant?)null);

        // Critically low: a heal is the surest survival. Otherwise a fitting shield pre-empts the next hit
        // (worth it in a big-hit mirror), then a heal if no shield fits.
        if (frac <= CriticalFraction && heal is { } h1) return Cast(h1, HealTarget(h1.Spell, actor, lowest));
        if (shield is { } s) return Cast(s, lowest);
        if (heal is { } h2) return Cast(h2, HealTarget(h2.Spell, actor, lowest));
        return null;
    }

    /// <summary>What giving up the minion, or draining it, brings its wizard.</summary>
    private static double MinionHeal(Spell s) =>
        s.CasterEffects.OfType<HealEffect>().Sum(h => h.Amount) + s.Effects.OfType<DamageEffect>().Sum(d => d.Min * d.DrainPercent);

    // --- minions -----------------------------------------------------------------------------------

    /// <summary>Brings a minion when it has none (or room for one more, without sending its own away), the one of the highest rank it can pay for; and gets rid of one of the other side when a
    /// sure hit does it for less than that one's rank.</summary>
    private protected DuelAction? TryMinions(DuelState duel, Combatant actor, IReadOnlyList<DuelistOption> options)
    {
        if (!duel.WouldReplace(actor))      // none yet, or room for one more (a Myth wizard, item 8): never send its own away
        {
            var bring = options.Where(o => o.Spell.OnlySummons && Afford(actor, o.Spell))
                .OrderByDescending(o => o.Spell.ForPips(actor.Pips.PayableValue(o.Spell)).Summons.Max(k => k.Rank)).ToList();
            if (bring.Count > 0) return Cast(bring[0], actor);
        }
        foreach (var minion in duel.EnemiesOf(actor).Where(c => c.AsMinion is { CastsLeft: > 1 }).OrderByDescending(c => c.AsMinion!.Kind.Rank))
        {
            var hits = options.Where(o => o.Spell.Mode == TargetMode.SingleEnemy && !o.Spell.IsX && o.Spell.IsDamaging && Afford(actor, o.Spell)
                    && o.Spell.PipValue < minion.AsMinion!.Kind.Rank && o.Spell.Accuracy + actor.AccuracyBonus >= SureEnough
                    && o.Seen(actor.Standing, minion.Standing) is { } seen && EstimateHit(duel, seen, actor, minion) >= minion.Health)
                .OrderBy(o => o.Spell.PipValue).ToList();
            if (hits.Count > 0) return Cast(hits[0], minion);
        }
        return null;
    }

    /// <summary>The accuracy a hit on a minion needs to be worth a turn.</summary>
    private const double SureEnough = 0.7;

    /// <summary>Turns into something else when it has nothing left to hit with and will not be much easier to defeat.</summary>
    private protected DuelAction? TryShape(Combatant actor, IReadOnlyList<DuelistOption> options)
    {
        if (actor.Shape is not null || options.Any(o => DuelistPlanner.RawDamage(o.Spell) > 0)) return null;
        var into = options.Where(o => o.Spell.Effects[0] is ShapeEffect s && s.Kind.MaxHealth * 2 >= actor.MaxHealth && Afford(actor, o.Spell))
            .OrderByDescending(o => ((ShapeEffect)o.Spell.Effects[0]).Kind.MaxHealth).ToList();
        return into.Count == 0 ? null : Cast(into[0], actor);
    }

    // --- behaviours 3 to 6: look ahead --------------------------------------------------------------

    private static DuelAction? Plan(DuelState duel, Combatant actor, IReadOnlyList<DuelistOption> options,
        IReadOnlyList<Combatant> myTeam, IReadOnlyList<Combatant> enemies)
    {
        if (enemies.Count == 0) return null;
        var weakest = Weakest(enemies);
        options = options.Where(o => o.Enemies < 2 || o.Enemies == enemies.Count)         // the weakest alone or everybody
            .Select(o => o.Seen(actor.Standing, o.Spell.Mode is TargetMode.SingleEnemy or TargetMode.AllEnemies ? weakest.Standing : actor.Standing))
            .OfType<DuelistOption>().ToList();
        if (new DuelistPlanner(actor, options, myTeam, enemies, weakest, duel.Global, duel.PowerPerRound(actor)).Best() is not { } best) return null;
        if (best.Enemies > 1) return Cast(best, enemies);
        return Cast(best, best.Spell.Mode switch
        {
            TargetMode.SingleEnemy => weakest,
            TargetMode.SelfOrAlly or TargetMode.Self => actor,
            _ => null,
        });
    }

    // --- behaviour 7: discard / draw treasure ------------------------------------------------------

    /// <summary>Lets go of cards that cannot help, and swaps weak attacks it will not need for treasure cards.</summary>
    private static void ManageCards(CardSelection cards, Combatant actor, IReadOnlyList<Combatant> enemies)
    {
        if (cards.MainCount + cards.SideCount == 0) return;   // nothing would come instead
        var schools = enemies.Select(e => e.SchoolId).ToHashSet();
        var attackSchools = cards.Hand.Where(c => c.IsCastable && DuelistPlanner.RawDamage(c.Spell) > 0).Select(c => c.Spell.SchoolId)
            .Append(actor.SchoolId).ToHashSet();
        foreach (var dead in cards.Hand.Where(c => c.OnlyForFusing ? cards.FusionsOf(c).Count == 0 : c.Spell.Effects.All(e => IsUseless(e, attackSchools, schools))))
            cards.Discard(dead);

        double needed = enemies.Sum(e => (double)e.Health) * AttackReserve;
        while (cards.SideCount > 0)
        {
            if (cards.Hand.Count >= CardPiles.MaxHand
                && (SpareAttack(cards.Hand, needed) is not { } spare || cards.Discard(spare) != CardRequestResult.Done))
                return;
            cards.DrawTreasure(out _);
        }
    }

    /// <summary>The school of pips its hand asks for: the first one missing for its cards, the strongest first, or its own school when nothing is missing.</summary>
    private static string WantedPips(IReadOnlyList<Card> hand, Combatant actor)
    {
        var strongest = hand.Where(c => c.IsCastable && c.Spell.SchoolPips.Count > 0).OrderByDescending(c => DuelistPlanner.RawDamage(c.Spell)).ThenBy(c => c.Id);
        var held = actor.Pips.SchoolPips.ToList();
        foreach (var card in strongest)
            foreach (string school in card.Spell.SchoolPips)
                if (!held.Remove(school)) return school;
        return Spell.SevenSchools.Contains(actor.SchoolId) ? actor.SchoolId : actor.PipSchool;
    }

    /// <summary>A blade or trap for a school it does not attack with, or a shield against a school no enemy has.</summary>
    private static bool IsUseless(SpellEffect effect, IReadOnlySet<string> attackSchools, IReadOnlySet<string> enemySchools) => effect switch
    {
        BladeEffect b => !SchoolsFit(b.Schools, attackSchools),
        TrapEffect t => !SchoolsFit(t.Schools, attackSchools),
        ShieldEffect s => !SchoolsFit(s.Schools, enemySchools),
        PrismEffect p => !attackSchools.Contains(p.From),
        CounterEffect c => !enemySchools.Contains(c.School),
        _ => false,
    };

    /// <summary>The weakest attack, when the others in the hand are strong enough for what is left to do. Else null.</summary>
    private static Card? SpareAttack(IReadOnlyList<Card> hand, double needed)
    {
        var attacks = hand.Where(c => c.IsCastable && DuelistPlanner.RawDamage(c.Spell) > 0).OrderBy(c => DuelistPlanner.RawDamage(c.Spell)).ToList();
        return attacks.Count > 1 && !attacks[0].IsTreasure && attacks.Skip(1).Sum(c => DuelistPlanner.RawDamage(c.Spell)) >= needed
            ? attacks[0] : null;
    }

    // --- estimation & helpers ----------------------------------------------------------------------

    private bool Afford(Combatant a, Spell s) => a.CanPay(s);

    private protected static DuelAction Cast(DuelistOption o, Combatant? target) =>
        o.Card is null ? DuelAction.Cast(o.Real ?? o.Spell, target) : DuelAction.Cast(o.Card, target);

    private protected static DuelAction Cast(DuelistOption o, IReadOnlyList<Combatant> targets) =>
        o.Card is null ? DuelAction.CastOn(o.Real ?? o.Spell, targets) : DuelAction.CastOn(o.Card, targets);

    private protected static Combatant Weakest(IReadOnlyList<Combatant> enemies)
    {
        enemies = DuelState.Heeding(enemies);
        var weakest = enemies[0];
        for (int i = 1; i < enemies.Count; i++)                 // strict '<' keeps the lowest index on ties
            if (enemies[i].Health < weakest.Health) weakest = enemies[i];
        return weakest;
    }

    /// <summary>Average-roll damage the spell would deal to one target, through the same multiplicative
    /// pipeline the engine uses (outgoing charms + outgoing aura, then the target's incoming aura, matching
    /// wards and resist with the caster's pierce). Reuses <see cref="TurnResolver.Mitigate"/> so the estimate
    /// cannot drift from the real hit. Crit is not modelled (deterministic; level-50 decks carry no crit —
    /// INFERENCE). The first hit of a multi-hit spell uses up the wards, as in the engine.</summary>
    private static double EstimateHit(DuelState duel, DuelistOption option, Combatant caster, Combatant target)
    {
        var spell = option.Spell;
        var now = option.Now;
        // What the card itself takes away does not count for its hits.
        IReadOnlyList<CombatantEffect> Left(IReadOnlyList<CombatantEffect> met, IReadOnlyList<CombatantEffect>? left) =>
            left is null ? met : met.Where(e => left.Any(x => Same(e, x))).ToArray();
        spell = spell.ForPips(caster.Pips.PayableValue(spell));
        string castAs = caster.TurnedByAura(spell.SchoolId, incoming: false);
        double outgoing = (1.0 + caster.AuraSum(Stat.Damage, castAs)) * (1.0 + duel.GlobalSum(Stat.Damage, castAs));
        double pierce = caster.Pierce + spell.Pierce + caster.AuraSum(Stat.Pierce, castAs) + duel.GlobalSum(Stat.Pierce, castAs);
        var met = new HashSet<string>();

        double total = 0.0;
        foreach (var de in spell.AllEffects.OfType<DamageEffect>())
        {
            string school = de.School ?? spell.SchoolId;
            double charm = 1.0;
            var charms = Left(caster.CharmsFor(school), now?.OnCaster);
            foreach (var e in charms) charm *= 1.0 + e.Percent;
            school = target.TurnedByAura(caster.TurnedByAura(Combatant.SchoolAfter(school, charms), incoming: false), incoming: true);
            var waiting = met.Add(school) ? Left(target.WardsFor(school), now?.OnTarget) : Array.Empty<CombatantEffect>();
            var wards = waiting.Where(w => w.Kind != CombatantEffectKind.Absorb || de.DrainPercent <= 0.0)
                .Select(w => new Ward(w.Percent, NoSchools, "", "", Absorb: w.Amount, AbsorbLeft: w.Amount)).ToArray();
            double raw = (de.Min + de.Max) / 2.0 * (1.0 - de.Backfires) * (de.PerTargetPip ? target.Pips.Count : 1) * charm * outgoing;
            if (de.DrainPercent > 0.0) raw *= (1.0 + caster.AuraSum(Stat.Drain, castAs)) * (1.0 + target.AuraSum(Stat.Drain, spell.DamageSchool(de)!, incoming: true));
            raw = TurnResolver.Mitigate(raw, pierce + target.AuraSum(Stat.Pierce, school, incoming: true), target.AuraSum(Stat.Damage, school, incoming: true), wards,
                target.ResistFor(Combatant.SchoolAfter(school, waiting)));
            total += Math.Max(0.0, raw);
        }
        return total;
    }

    private static bool Same(CombatantEffect a, CombatantEffect b) =>
        (a.Kind, a.Percent, a.SpellId, a.FromTreasure, a.To, a.Amount) == (b.Kind, b.Percent, b.SpellId, b.FromTreasure, b.To, b.Amount) && a.Schools.SequenceEqual(b.Schools);

    private static bool Present(Combatant c, string spellId, CombatantEffectKind kind) =>
        c.Effects.Any(e => e.SpellId == spellId && e.Kind == kind);

    private static Combatant HealTarget(Spell spell, Combatant actor, Combatant lowest) =>
        spell.Mode == TargetMode.Self ? actor : lowest;

    private static bool IsHealer(Spell s) =>
        (s.Mode is TargetMode.SelfOrAlly or TargetMode.Self or TargetMode.AllAllies)
        && s.Effects.Any(e => e is HealEffect or HotEffect);

    /// <summary>Total health a heal spell restores (flat heal plus whole heal-over-time).</summary>
    private static int HealAmount(Spell s) =>
        s.Effects.Sum(e => e switch { HealEffect h => h.Amount, HotEffect o => o.Total, _ => 0 });

    /// <summary>The biggest shield magnitude a spell puts up (0.50 == -50% incoming).</summary>
    private static double ShieldMagnitude(Spell s) =>
        s.Effects.OfType<ShieldEffect>().Select(e => e.Percent).DefaultIfEmpty(0.0).Max();

    private static bool ShieldFits(Spell s, IReadOnlySet<string> enemySchools) =>
        (s.Mode is TargetMode.SelfOrAlly or TargetMode.Self or TargetMode.AllAllies)
        && s.Effects.OfType<ShieldEffect>().Any(e => SchoolsFit(e.Schools, enemySchools));

    private static bool SchoolsFit(IReadOnlyList<string>? schools, IReadOnlySet<string> schools2) =>
        schools is null || schools.Count == 0 || schools.Any(schools2.Contains);
}
