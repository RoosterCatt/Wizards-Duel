namespace ArcanaDuel.Core;

/// <summary>A spell the duelist can choose, with the physical card when it has a hand.</summary>
internal readonly record struct DuelistOption(Spell Spell, Card? Card)
{
    /// <summary>The source a charm or ward from this card would have. A treasure copy stacks with the ordinary one.</summary>
    public string SourceId => Card is { IsTreasure: true } ? Spell.Id + Combatant.TreasureSuffix : Spell.Id;

    /// <summary>The spell as the card has it, when <see cref="Spell"/> is what it would do now.</summary>
    public Spell? Real { get; init; }

    /// <summary>For a card whose enemies are picked: for how many this is. <see cref="Spell"/> is the card as it is for them, and
    /// <see cref="Real"/> the card itself. 0 = any other card.</summary>
    public int Enemies { get; init; }

    /// <summary>The card for each number of enemies there are, or the card as it is.</summary>
    public IEnumerable<DuelistOption> PerNumber(int enemies)
    {
        if (Spell.Mode == TargetMode.SelectedAllies) return new[] { this with { Real = Spell, Spell = Spell.ForEnemies(1) with { Mode = TargetMode.SelfOrAlly } } };      // whoever needs it most
        if (Spell.Mode != TargetMode.SelectedEnemies) return new[] { this };
        var card = this;
        return Enumerable.Range(1, Math.Max(1, enemies)).Select(n => card with
        {
            Enemies = n, Real = card.Spell, Spell = card.Spell.ForEnemies(n) with { Mode = n == 1 ? TargetMode.SingleEnemy : TargetMode.AllEnemies },
        });
    }

    /// <summary>What casting it would remove before its hits, when <see cref="Spell"/> is what it would do now.</summary>
    public Foreseen? Now { get; init; }

    /// <summary>With what its conditions give right now. Null = it would do nothing.</summary>
    public DuelistOption? Seen(Standing caster, Standing target)
    {
        var now = Spell.Foreseen(caster, target);
        return now.Spell is null ? null : ReferenceEquals(now.Spell, Spell) ? this : this with { Spell = now.Spell, Real = Real ?? Spell, Now = now };
    }
}

/// <summary>
/// The duelist's look-ahead: plays its own next turns in its head with the cards it holds now and picks the first move
/// of the best line. Pure arithmetic on what a player can see, no dice: a hit counts with its average roll, a spell that
/// can fizzle is the weighted average of both outcomes, and a pip counts with the wizard's own power pip chance.
///
/// <para><b>The enemy</b> is not searched. Nobody sees its hand, so it is taken to spend all its visible pips on a hit
/// every turn, with the damage per pip of the wizard's own attacks — or, when a caller passes one (Hard with a memory
/// of this foe's hits), the enemy's OWN remembered damage per pip. That makes a saved-up, bladed enemy dangerous
/// and an empty one harmless.</para>
///
/// <para><b>A position</b> is worth the estimated chance to win, from who would run out of health first at the normal
/// pace, with pips, blades, traps and shields in stock counted. Several enemies: single-target spells go at one
/// target, the health and threat of the others count in the race.</para>
/// </summary>
internal sealed class DuelistPlanner
{
    /// <summary>Own turns looked ahead with a hand of seven. Fewer when there is more to choose from (a wizard without a
    /// deck may cast anything), so that the number of lines stays below <see cref="MostLines"/>.</summary>
    private const int MostTurns = 5;

    private const double MostLines = 40000;

    /// <summary>What a win one turn later is worth: the enemy may heal, shield or get lucky in between.</summary>
    private const double Patience = 0.97;

    /// <summary>How many turns of lead in the race make a win clearly likely (the slope of the estimate).</summary>
    private const double RaceScale = 3.0;

    /// <summary>A blade or shield in stock is valued as if it met a hit of at least this many pips.</summary>
    private const double StockHitPips = 4.0;

    /// <summary>Only a shield of at least this size is worth a turn to strip.</summary>
    private const double MeaningfulShield = 0.40;

    /// <summary>The pips an X card is taken to get when nobody knows yet.</summary>
    private const int UsualX = 4;

    /// <summary>A card may be this much worse than saving it: playing it makes room for a new one.</summary>
    private const double Tempo = 0.002;

    private static readonly IReadOnlySet<string> AnySchool = new HashSet<string>();

    private readonly record struct State(
        double MyHealth, double EnemyHealth, double OthersHealth,
        PipPool Pips, double PowerCarry,
        double EnemyPips, double OtherPips, int EnemyStunned, bool EnemyStunBlock,
        Ward[] MyCharms, Ward[] MyWards, Ward[] EnemyCharms, Ward[] EnemyWards,
        Ward[] MyAim, double OutAura, double InAura, int AuraTurns,
        double EnemyOutAura, double EnemyInAura, int EnemyAuraTurns, double MyGlobal, double EnemyGlobal, int Used, int DeckCards)
    {
        /// <summary>What absorbs still take. It is part of the health above.</summary>
        public double MyAbsorb { get; init; }

        /// <summary>The mana left. null = it needs none.</summary>
        public int? Mana { get; init; }

        /// <summary>The mana that went into fizzles on the way here. The estimate counts it as if it were there still: nobody saves the last spell because it may fizzle.</summary>
        public int Fizzled { get; init; }

        /// <summary>The power stored toward better pips.</summary>
        public double Stored { get; init; }

        /// <summary>The target's next hit will be stopped by a counter.</summary>
        public bool EnemyCountered { get; init; }

        /// <summary>The schools this wizard's next spell of will be stopped.</summary>
        public string[] MyCounters { get; init; } = Array.Empty<string>();

        /// <summary>The step of this wizard's aura (<see cref="AuraEffect.Step"/>). It is over with <see cref="AuraTurns"/>.</summary>
        public int AuraStep { get; init; }
    }

    private readonly int _depth;
    private readonly Combatant _me;
    private readonly Combatant _enemy;
    private readonly DuelistOption[] _options;
    private readonly int[] _card;               // the first option with the same card: it can be played once
    private readonly SpellEffect[][] _effects;
    private readonly Takes?[] _takes;           // what an option removes before it does anything else
    private readonly double[] _rawDamage;       // average, before any modifier; 0 for a spell that does no damage
    private readonly string[] _enemySchools;
    private readonly int _others;
    private readonly double _share;             // the part of the enemies' hits that lands on this wizard
    private readonly double _income;            // pip value per turn
    private readonly double _stores;            // stored power per turn
    private readonly double _perPip;            // expected damage per pip of MY attacks, fizzles included
    private readonly double _enemyPerPip;       // damage per pip to FEAR from the enemy: its remembered per-pip, else _perPip as a proxy
    private readonly double _perDeckCard;       // expected damage of an unknown card
    private readonly string _mainSchool;
    private readonly State _root;
    private readonly Dictionary<(int Option, int Pips), Spell> _x = new();
    private readonly bool _enemyCovered;        // a counter on it would do nothing
    private readonly bool _inForm;
    private readonly double _oldPact;           // what a new pact costs on top while one is running

    /// <summary>Hard's "no waste": a card that does no damage must STRICTLY beat waiting; it never earns the
    /// <see cref="Tempo"/> tie-break that lets a near-even card play only to cycle. Also lets a heal be looked
    /// at (so Hard can heal before a predicted hit). False for Medium, so Medium is unchanged.</summary>
    private readonly bool _noWaste;

    public DuelistPlanner(Combatant me, IReadOnlyList<DuelistOption> options, IReadOnlyList<Combatant> myTeam,
        IReadOnlyList<Combatant> enemies, Combatant target, GlobalInForce? global = null, double stores = 0.0,
        bool noWaste = false, IReadOnlyList<string>? enemySchoolsSeen = null, double enemyThreatPerPip = 0.0)
    {
        _me = me;
        _enemy = target;
        _noWaste = noWaste;
        // One copy of each is enough to choose from; a second one could not be laid on top of the first anyway.
        _options = me.Cards is null ? options.ToArray()
            : options.DistinctBy(o => (o.SourceId, o.Spell.IsDamaging ? o.Card!.Id : 0, o.Enemies)).ToArray();
        _card = _options.Select((o, i) => o.Card is null ? i : Array.FindIndex(_options, x => x.Card == o.Card)).ToArray();
        _depth = Math.Clamp((int)(Math.Log(MostLines) / Math.Log(_options.Length + 1.0)), 1, MostTurns);
        _effects = _options.Select(o => o.Spell.AllEffects.ToArray()).ToArray();
        _takes = _options.Select(o => TakenBy(o, me, target)).ToArray();
        _rawDamage = _options.Select(o => RawDamage(o.Spell) * (o.Spell.IsX ? UsualX : 1)).ToArray();
        // Which schools the enemy's hits are taken to be. Medium: the enemies' own school. Hard may pass the
        // schools it has actually SEEN them cast (EnemyModel), so it shields and fears the right school, not a guess.
        _enemySchools = enemySchoolsSeen is { Count: > 0 } ? enemySchoolsSeen.ToArray() : enemies.Select(e => e.SchoolId).ToArray();
        _others = enemies.Count - 1;
        _share = 1.0 / Math.Max(1, myTeam.Count(c => !c.IsDefeated));
        _income = 1.0 + me.PowerPipChance;
        _stores = stores;
        _inForm = me.Effects.Any(e => e.Kind == CombatantEffectKind.Form);
        _oldPact = me.Pact?.Damage ?? 0.0;

        var attacks = Enumerable.Range(0, _options.Length).Where(i => _rawDamage[i] > 0 && _options[i].Spell.PipValue > 0 && _options[i].Enemies < 2).ToList();
        _perPip = attacks.Count == 0 ? me.MaxHealth / 25.0
            : attacks.Average(i => _rawDamage[i] * Accuracy(_options[i].Spell) / (_options[i].Spell.IsX ? UsualX : _options[i].Spell.PipValue));
        _perDeckCard = _perPip * 1.5;
        // The per-pip to fear from the enemy: a passed-in remembered value (Hard's memory of this foe), else MY per-pip as the
        // old proxy. 0 (no memory, and always Medium) keeps it exactly _perPip, so no-prior and Medium play is byte-identical.
        _enemyPerPip = enemyThreatPerPip > 0 ? enemyThreatPerPip : _perPip;
        _mainSchool = attacks.Count == 0 ? me.SchoolId : _options[attacks.MaxBy(i => _rawDamage[i])].Spell.SchoolId;

        var (myOut, myIn, myAuraTurns) = AuraOf(me, _mainSchool, target.SchoolId);
        var (enemyOut, enemyIn, enemyAuraTurns) = AuraOf(target, target.SchoolId, _mainSchool);
        double Global(string school) => global is null ? 1.0 : 1.0 + Change(global.Modifiers, school, incoming: false);
        static double Shape(Combatant c, string school) => c.Shape is null ? 1.0 : 1.0 + Change(c.Shape.Kind.Modifiers, school, incoming: false);
        double myAbsorb = Absorbs(me);
        _enemyCovered = target.CounterCovers > 0;
        _root = new State(
            Math.Max(1.0, me.Health + myAbsorb - Pending(me)), Math.Max(1.0, target.Health + Absorbs(target) - Pending(target)),
            enemies.Where(e => e != target).Sum(e => (double)e.Health),
            Copy(me.Pips), 0.5,
            target.Pips.PayableValue(true), enemies.Where(e => e != target).Sum(e => e.Pips.PayableValue(true)),
            target.StunnedRounds, target.StunBlocks > 0,
            Mods(me, CombatantEffectKind.Blade, CombatantEffectKind.Weakness).Concat(Charms(me, Stat.Critical)).ToArray(), Mods(me, CombatantEffectKind.Shield, CombatantEffectKind.Trap),
            Mods(target, CombatantEffectKind.Blade, CombatantEffectKind.Weakness), Mods(target, CombatantEffectKind.Shield, CombatantEffectKind.Trap),
            Charms(me, Stat.Accuracy), myOut, myIn, myAuraTurns, enemyOut, enemyIn, enemyAuraTurns, Global(_mainSchool) * Shape(me, _mainSchool), Global(target.SchoolId) * Shape(target, target.SchoolId),
            0, me.Cards?.MainCount ?? 0)
        {
            Mana = me.Mana, Stored = me.StoredPower, MyAbsorb = myAbsorb, EnemyCountered = Counters(target).Contains(target.SchoolId), MyCounters = Counters(me),
        };
    }

    /// <summary>Lines (search nodes) evaluated so far by this planner — a bounded, machine-independent count of the
    /// work done, used by Hard's fixed work budget. Never time.</summary>
    internal long Nodes { get; private set; }

    /// <summary>The first move of the best line, or null to save pips.</summary>
    public DuelistOption? Best()
    {
        double wait = Value(EndTurn(_root), _depth - 1);
        double best = wait - Tempo;   // a played card makes room for a new one
        DuelistOption? choice = null;
        for (int i = 0; i < _options.Length; i++)
        {
            if (!CanUse(_root, i)) continue;
            double v = CastValue(_root, i, _depth);
            // Softened no-waste (P2-tune, user ruling 2026-12-17 "pass less"): non-damaging cards use the same
            // Tempo-cushioned floor as damaging ones (Medium's threshold), so Hard lays the blades/shields Medium does
            // instead of over-passing. _noWaste stays true so Hard still CONSIDERS heals (CanUse additions); only the
            // floor is relaxed. Medium (_noWaste false) is unchanged: its floor was already best.
            double floor = best;
            if (v > floor && v > best) (best, choice) = (v, _options[i]);
        }
        return choice;
    }

    // --- the search --------------------------------------------------------------------------------

    /// <summary>The best few first moves (up to <paramref name="k"/>) by line value, highest first, ties by option
    /// order so the list is the same on every machine. Hard re-ranks these with the enemy's PREDICTED reply.</summary>
    internal IReadOnlyList<(DuelistOption Option, double Value)> BestFew(int k)
    {
        double wait = Value(EndTurn(_root), _depth - 1);
        double floorDamaging = wait - Tempo;
        var found = new List<(int Index, DuelistOption Option, double Value)>();
        for (int i = 0; i < _options.Length; i++)
        {
            if (!CanUse(_root, i)) continue;
            double v = CastValue(_root, i, _depth);
            double floor = floorDamaging;   // softened no-waste (see Best): same Tempo-cushioned floor for every card
            if (v > floor) found.Add((i, _options[i], v));
        }
        found.Sort((a, b) => { int c = b.Value.CompareTo(a.Value); return c != 0 ? c : a.Index.CompareTo(b.Index); });
        return found.Take(Math.Max(0, k)).Select(f => (f.Option, f.Value)).ToList();
    }

    private double Value(in State s, int turns)
    {
        Nodes++;
        if (s.MyHealth <= 0) return Lost(s, turns);
        if (turns == 0) return Estimate(s);

        double best = Value(EndTurn(s), turns - 1);
        for (int i = 0; i < _options.Length; i++)
            if (CanUse(s, i)) best = Math.Max(best, CastValue(s, i, turns));
        return best;
    }

    private double CastValue(in State s, int i, int turns)
    {
        double accuracy = Accuracy(_options[i].Spell, s.MyAim);
        var landed = Apply(s, i);
        double v;
        if (landed.EnemyHealth <= 0)
            v = _others == 0 || landed.OthersHealth <= 0 ? Math.Pow(Patience, _depth - turns) : Estimate(EndTurn(landed));
        else v = Value(EndTurn(landed), turns - 1);

        // A fizzle costs the mana and keeps the pips, the blades and (nearly) the card: only the turn and an aim charm are lost.
        if (accuracy >= 1.0) return v;
        int cost = Spell.ManaCost(SpellOf(i, s.Pips));
        var fizzled = s with { Mana = s.Mana - cost, Fizzled = s.Fizzled + cost, MyAim = Without(s.MyAim, _options[i].Spell.SchoolId) };
        return accuracy * v + (1.0 - accuracy) * Value(EndTurn(fizzled), Math.Min(turns - 1, 1));
    }

    private bool CanUse(in State s, int i)
    {
        if ((s.Used & (1 << _card[i])) != 0) return false;
        if (!s.Pips.CanAfford(_options[i].Spell)) return false;
        var spell = SpellOf(i, s.Pips);
        if (ManaAfter(s, spell) < 0) return false;
        if (_rawDamage[i] > 0) return true;
        if (_takes[i] is { } t0 && (t0.MyWards.Any(w => w.Percent > 0) || t0.EnemyCharms.Any(w => w.Percent > 0) || t0.EnemyWards.Any(w => w.Percent < 0))) return true;

        bool atEnemy = spell.Mode is TargetMode.SingleEnemy or TargetMode.AllEnemies;
        foreach (var e in spell.CasterEffects) if (e is AuraEffect { IsForm: true }) return !_inForm;
        foreach (var e in spell.IsX ? spell.AllEffects : _effects[i])
            switch (e)
            {
                case BladeEffect b when Fits(b.Schools, _mainSchool) && !(b.PerCharm == 0.0 ? Has(s.MyCharms, b.Percent, b.Schools, i) : s.MyCharms.Any(m => m.SourceId == _options[i].SourceId)): return true;
                case CharmEffect { Stat: Stat.Critical, Percent: > 0 } c when !atEnemy && Fits(c.Schools, _mainSchool) && !Has(s.MyCharms, c.Percent, c.Schools, i): return true;
                case TrapEffect { OverTimeOnly: false } t when Fits(t.Schools, _mainSchool) && !Has(s.EnemyWards, t.Percent, t.Schools, i): return true;
                case ShieldEffect d when _enemySchools.Any(x => Fits(d.Schools, x)) && !Has(s.MyWards, -d.Percent, d.Schools, i): return true;
                case WeaknessEffect w when Fits(w.Schools, _enemy.SchoolId) && !Has(s.EnemyCharms, -w.Percent, w.Schools, i): return true;
                case DispelEffect { Kind: DispelKind.Ward } when s.EnemyWards.Any(w => w.Percent <= -MeaningfulShield && w.Matches(_mainSchool)): return true;
                case DispelEffect { Kind: DispelKind.Charm } when s.EnemyCharms.Any(w => w.Percent > 0): return true;
                case CharmEffect { Stat: Stat.Accuracy, Percent: < 0 } c when atEnemy && !Has(s.EnemyCharms, c.Percent, c.Schools, i): return true;
                case CharmEffect { Stat: Stat.Accuracy, Percent: > 0 } c when !atEnemy && Fits(c.Schools, _mainSchool) && !Has(s.MyAim, c.Percent, c.Schools, i): return true;
                case AuraEffect { IsForm: true }: return !_inForm;
                case BeguileEffect when s.EnemyStunned == 0 && s.EnemyPips >= 1.0: return true;
                case GuardianEffect when _me.Guardian <= 0.0: return true;
                case AuraEffect a when !atEnemy && s.AuraTurns == 0 && a.Modifiers.Any(m => m.Stat == Stat.Damage): return true;
                case AuraEffect a when atEnemy && s.EnemyAuraTurns == 0 && a.Modifiers.Any(m => m.Stat == Stat.Damage): return true;
                case GlobalEffect g when 1.0 + Change(g.Modifiers, _mainSchool, incoming: false) > s.MyGlobal: return true;
                case AbsorbEffect when !atEnemy: return true;
                case PrismEffect p when p.From == _mainSchool && !(p.IsCharm ? s.MyCharms : s.EnemyWards).Any(w => w.PrismTo is not null): return true;
                case CounterEffect c when c.School == _enemy.SchoolId && !s.EnemyCountered && !_enemyCovered && s.EnemyPips >= 1.0: return true;
                case StealEffect { What: Hanging.Ward } when s.EnemyWards.Any(w => w.Percent <= -MeaningfulShield): return true;
                case StealEffect { What: Hanging.Charm } when s.EnemyCharms.Any(w => w.Percent > 0): return true;
                case StealEffect { What: Hanging.Pip } or PipsEffect { Count: < 0 } when s.EnemyPips >= 1.0: return true;
                case PipsEffect { Count: > 0, Shadow: false } when !atEnemy: return true;
                case StunEffect when s.EnemyStunned == 0 && !s.EnemyStunBlock: return true;
                case ReshuffleEffect when s.DeckCards == 0 && _me.Cards is { DiscardPile.Count: > 0 }: return true;
                // No waste (Hard only): a heal is worth looking at when it would restore something. The strict
                // "beat waiting" gate in Best()/Value then keeps it only when a hit is coming that makes it pay.
                case HealEffect when _noWaste && !atEnemy && s.MyHealth < _me.MaxHealth + s.MyAbsorb: return true;
                case HotEffect when _noWaste && !atEnemy && s.MyHealth < _me.MaxHealth + s.MyAbsorb: return true;
            }
        return false;
    }

    /// <summary>The spell lands: pay, then the same order as the engine (target first, then what the caster gets).</summary>
    private State Apply(in State s, int i)
    {
        var pips = Copy(s.Pips);
        var spell = SpellOf(i, pips);
        pips.TrySpend(spell);
        var n = s with { Pips = pips, Mana = ManaAfter(s, spell), Used = _me.Cards is null ? s.Used : s.Used | (1 << _card[i]), MyAim = Without(s.MyAim, spell.SchoolId) };
        if (Array.IndexOf(n.MyCounters, spell.SchoolId) is var stopped and >= 0)
            return n with { MyCounters = n.MyCounters.Where((_, k) => k != stopped).ToArray() };

        if (_takes[i] is { } gone)
            n = n with
            {
                MyCharms = Less(n.MyCharms, gone.MyCharms), MyWards = Less(n.MyWards, gone.MyWards),
                EnemyCharms = Less(n.EnemyCharms, gone.EnemyCharms), EnemyWards = Less(n.EnemyWards, gone.EnemyWards),
            };

        if (_rawDamage[i] > 0 || spell.SelfHits.Count > 0)
        {
            var charms = n.MyCharms;
            foreach (var self in spell.SelfHits)
                n = n with { MyHealth = n.MyHealth - (self.Min + self.Max) / 2.0 * n.OutAura * n.MyGlobal * Factor(charms, spell.DamageSchool(self)!) * (1.0 - _me.ResistFor(spell.DamageSchool(self)!)) };
            void Hits(ref State at, IReadOnlyList<SpellEffect> effects, TargetMode mode)
            {
                foreach (var e in effects)
                {
                    double raw = e switch { DamageEffect d => Average(d) * (d.PerTargetPip ? _enemy.Pips.Count : 1), DotEffect d => d.Each, _ => 0.0 };
                    if (raw <= 0) continue;
                    string school = spell.DamageSchool(e)!;
                    double factor = at.OutAura * at.MyGlobal * Factor(charms, school, out school, newestFirst: false);
                    double resist = _enemy.ResistFor(After(at.EnemyWards, school));
                    double hit = TurnResolver.Mitigate(raw * factor, _me.Pierce + spell.Pierce, at.EnemyInAura, Matching(at.EnemyWards, school), resist);
                    if (e is DotEffect { Ticks: > 1, AtEnd: false } dot)   // the first tick meets the wards, the others what is left
                        hit += (dot.Ticks - 1) * TurnResolver.Mitigate(raw * factor, _me.Pierce + spell.Pierce, at.EnemyInAura, Array.Empty<Ward>(), resist);
                    at = at with
                    {
                        EnemyWards = Without(at.EnemyWards, school), MyCharms = Without(at.MyCharms, spell.DamageSchool(e)!, newestFirst: false), EnemyHealth = at.EnemyHealth - hit,
                    };
                    if (e is DamageEffect { DrainPercent: > 0 } drain) at = Healed(at, hit * drain.DrainPercent);
                    if (mode == TargetMode.AllEnemies)
                        at = at with { OthersHealth = Math.Max(0.0, at.OthersHealth - _others * raw * factor * (e is DotEffect { AtEnd: false } t ? t.Ticks : 1)) };
                }
            }
            Hits(ref n, spell.Effects, spell.Mode);
            foreach (var part in spell.Also) Hits(ref n, part.Effects, part.Mode);
        }

        bool onMe = spell.Mode is TargetMode.Self or TargetMode.SelfOrAlly or TargetMode.AllAllies;
        foreach (var e in spell.Effects) n = Plain(n, e, onMe, _options[i].SourceId);
        foreach (var part in spell.Also)
            foreach (var e in part.Effects) n = Plain(n, e, part.Mode == TargetMode.AllAllies, _options[i].SourceId);
        foreach (var e in spell.CasterEffects) n = Plain(n, e, onMe: true, _options[i].SourceId);
        return n;
    }

    private State Plain(in State s, SpellEffect effect, bool onMe, string source)
    {
        switch (effect)
        {
            case HealEffect h when onMe: return Healed(s, h.Amount);
            case HotEffect h when onMe: return Healed(s, h.Total);
            case BladeEffect b when onMe: return s with { MyCharms = With(s.MyCharms, b.With(s.MyCharms.Count(w => w.Percent > 0) + s.MyAim.Length), b.Schools, source) };
            case CharmEffect { Stat: Stat.Critical, Percent: > 0 } c when onMe: return s with { MyCharms = With(s.MyCharms, c.Percent, c.Schools, source) };     // a critical doubles the hit: so much chance of it is worth a blade of so much
            case ShieldEffect d when onMe: return s with { MyWards = With(s.MyWards, -d.Percent, d.Schools, source) };
            case TrapEffect { OverTimeOnly: false } t when !onMe: return s with { EnemyWards = With(s.EnemyWards, t.Percent, t.Schools, source) };
            case WeaknessEffect w when !onMe: return s with { EnemyCharms = With(s.EnemyCharms, -w.Percent, w.Schools, source) };
            case CharmEffect { Stat: Stat.Accuracy, Percent: < 0 } c when !onMe:   // half of its hits gone is worth a weakness of half
                return s with { EnemyCharms = With(s.EnemyCharms, c.Percent, c.Schools, source) };
            case CharmEffect { Stat: Stat.Accuracy, Percent: > 0 } c when onMe: return s with { MyAim = With(s.MyAim, c.Percent, c.Schools, source) };
            case AbsorbEffect a when onMe: return s with { MyHealth = s.MyHealth + a.Amount, MyAbsorb = s.MyAbsorb + a.Amount };
            case PrismEffect { IsCharm: true } p when onMe: return s with { MyCharms = s.MyCharms.Append(Prism(p.From, p.To, source)).ToArray() };
            case PrismEffect { IsCharm: false } p when !onMe: return s with { EnemyWards = s.EnemyWards.Append(Prism(p.From, p.To, source)).ToArray() };
            case CounterEffect c when !onMe && c.School == _enemy.SchoolId && !_enemyCovered: return s with { EnemyCountered = true };
            case StealEffect { What: Hanging.Pip } p when !onMe: return Pips(s with { EnemyPips = Math.Max(0.0, s.EnemyPips - p.Count) }, (int)Math.Min(p.Count, s.EnemyPips));
            case PipsEffect { Count: < 0 } p when !onMe: return s with { EnemyPips = Math.Max(0.0, s.EnemyPips + p.Count) };
            case PipsEffect { Shadow: true }: return s;
            case PipsEffect { Count: > 0 } p when onMe: return Pips(s, p.Count, p.Power || p.School is not null);
            case LoseHealthEffect l when onMe: return s with { MyHealth = s.MyHealth - l.Percent * _me.MaxHealth };
            case OneOfEffect o: return Plain(s, o.Of[o.Of.Count / 2], onMe, source);       // the middle one
            case StealEffect { What: Hanging.Ward or Hanging.Charm } p when !onMe:
                bool ward = p.What == Hanging.Ward;
                var from = ward ? s.EnemyWards : s.EnemyCharms;
                int at = Array.FindLastIndex(from, w => ward ? w.Percent < 0 : w.Percent > 0 || w.PrismTo is not null);
                if (at < 0 || p.Count < 1) return s;
                var left = from.Where((_, j) => j != at).ToArray();
                return Plain(ward ? s with { EnemyWards = left, MyWards = s.MyWards.Append(from[at]).ToArray() }
                    : s with { EnemyCharms = left, MyCharms = s.MyCharms.Append(from[at]).ToArray() }, p with { Count = p.Count - 1 }, onMe, source);
            case AuraEffect { IsForm: true } f when onMe:      // it stands beside an aura
                return s with
                {
                    OutAura = s.OutAura + Change(f.Modifiers, _mainSchool, incoming: false), InAura = s.InAura + Change(f.Modifiers, _enemy.SchoolId, incoming: true),
                    AuraTurns = Math.Max(s.AuraTurns, f.Rounds),
                };
            case PactEffect p: return s with { MyHealth = s.MyHealth - PactPart.Turns / 2.0 * p.Percent * _me.MaxHealth - _oldPact };
            case BeguileEffect when !onMe: return s with { EnemyStunned = Math.Max(s.EnemyStunned, 1) };
            case GuardianEffect g when onMe: return s with { MyHealth = s.MyHealth + g.Percent * _me.MaxHealth };
            case AuraEffect a when onMe:
                return s with
                {
                    OutAura = 1.0 + Change(a.Modifiers, _mainSchool, incoming: false), InAura = Change(a.Modifiers, _enemy.SchoolId, incoming: true),
                    AuraTurns = a.Rounds, AuraStep = a.Step,
                };
            case AuraStepEffect up when onMe && s.AuraTurns > 0 && up.After(s.AuraStep) is { } next: return Plain(s, next, onMe, source);
            case AuraEffect a:
                return s with
                {
                    EnemyOutAura = 1.0 + Change(a.Modifiers, _enemy.SchoolId, incoming: false), EnemyInAura = Change(a.Modifiers, _mainSchool, incoming: true),
                    EnemyAuraTurns = a.Rounds,
                };
            case GlobalEffect g:
                return s with
                {
                    MyGlobal = 1.0 + Change(g.Modifiers, _mainSchool, incoming: false), EnemyGlobal = 1.0 + Change(g.Modifiers, _enemy.SchoolId, incoming: false),
                };
            case DispelEffect d when !onMe:
                return d.Kind == DispelKind.Ward
                    ? s with { EnemyWards = Without(s.EnemyWards, w => w.Percent < 0, d.Reach) }
                    : s with { EnemyCharms = Without(s.EnemyCharms, w => w.Percent > 0, d.Reach) };
            case StunEffect stun when !onMe:
                return s.EnemyStunBlock ? s with { EnemyStunBlock = false } : s with { EnemyStunned = Math.Max(s.EnemyStunned, stun.Rounds), EnemyStunBlock = true };
            case ReshuffleEffect: return s with { DeckCards = s.DeckCards + _me.Cards!.DiscardPile.Count };
            default: return s;
        }
    }

    private State Healed(in State s, double amount) => s with { MyHealth = Math.Min(_me.MaxHealth + s.MyAbsorb, s.MyHealth + amount) };

    /// <summary>The pool of a state is never changed: whoever spends or gains works on a copy.</summary>
    private PipPool Copy(PipPool pool) => new(pool.PlainPips, pool.PowerPips, _me.SchoolId, pool.SchoolPips, pool.ShadowPips);

    private State Pips(in State s, int count, bool power = false)
    {
        var pool = Copy(s.Pips);
        for (int i = 0; i < count; i++) pool.AddPip(power);
        return s with { Pips = pool };
    }

    /// <summary>The spell as it would be with this many pips: only an X card changes.</summary>
    private Spell SpellOf(int i, PipPool pips)
    {
        var spell = _options[i].Spell;
        if (!spell.IsX) return spell;
        int payable = pips.PayableValue(spell);
        return _x.TryGetValue((i, payable), out var known) ? known : _x[(i, payable)] = spell.ForPips(payable);
    }

    /// <summary>The mana left once this is cast, below 0 when there is too little. An X card: as it is with its pips (<see cref="SpellOf"/>).</summary>
    private static int? ManaAfter(in State s, Spell spell) => s.Mana - Spell.ManaCost(spell);

    /// <summary>The enemies spend their pips on a hit, then everyone gains a pip.</summary>
    private State EndTurn(in State s)
    {
        bool stopped = s.EnemyCountered && s.EnemyStunned == 0 && s.EnemyPips >= 1.0;      // it loses the spell and its pips
        double fromTarget = s.EnemyStunned > 0 || s.EnemyHealth <= 0 || s.EnemyPips < 1.0 || stopped ? 0.0
            : s.EnemyPips * Factor(s.EnemyCharms, _enemy.SchoolId) * s.EnemyOutAura * s.EnemyGlobal;
        double pips = fromTarget + s.OtherPips;
        var n = s;
        if (pips > 0)
        {
            double taken = 0.0;
            foreach (var school in _enemySchools)
                taken += TurnResolver.Mitigate(pips * _enemyPerPip * _share / _enemySchools.Length, 0.0, s.InAura,
                    Matching(s.MyWards, school), _me.ResistFor(school));
            var wards = s.MyWards;
            foreach (var school in _enemySchools) wards = Without(wards, school);
            n = n with { MyHealth = s.MyHealth - taken, MyWards = wards };
            if (fromTarget > 0) n = n with { EnemyPips = 0.0, EnemyCharms = Without(s.EnemyCharms, _enemy.SchoolId) };
        }

        if (stopped) n = n with { EnemyPips = 0.0, EnemyCountered = false };

        double carry = s.PowerCarry + _me.PowerPipChance;
        bool power = carry >= 1.0;
        var pool = Copy(s.Pips);
        pool.AddPip(power);
        double stored = Math.Min(Combatant.MaxStoredPower, s.Stored + _stores);
        for (; _stores > 0 && stored >= 1.0 && pool.PowerToSchool(_me.PipSchool); stored--) { }
        for (; _stores > 0 && stored >= 3.0 && pool.PlainToPower(); stored -= 3.0) { }
        int aura = Math.Max(0, s.AuraTurns - 1), enemyAura = Math.Max(0, s.EnemyAuraTurns - 1);
        return n with
        {
            Pips = pool, Stored = stored, PowerCarry = power ? carry - 1.0 : carry,
            EnemyPips = n.EnemyPips + _income, OtherPips = _others * _income, EnemyStunned = Math.Max(0, s.EnemyStunned - 1),
            AuraTurns = aura, OutAura = aura == 0 ? 1.0 : s.OutAura, InAura = aura == 0 ? 0.0 : s.InAura,
            EnemyAuraTurns = enemyAura, EnemyOutAura = enemyAura == 0 ? 1.0 : s.EnemyOutAura, EnemyInAura = enemyAura == 0 ? 0.0 : s.EnemyInAura,
        };
    }

    // --- what a position is worth ------------------------------------------------------------------

    /// <summary>A line it expects to lose: better the longer it lasts and the more damage it does, so that it still
    /// plays well when every line looks lost.</summary>
    private double Lost(in State s, int turns) =>
        0.02 * (_depth - turns) / _depth
        + 0.02 * (1.0 - (Math.Max(0.0, s.EnemyHealth) + s.OthersHealth) / (_root.EnemyHealth + _root.OthersHealth));

    private double Estimate(in State s)
    {
        if (s.MyHealth <= 0) return Lost(s, 0);
        double pace = _income * _perPip;              // MY kill rate (my offense)
        double enemyPace = _income * _enemyPerPip;    // the enemy's kill rate against me (its remembered per-pip, else == pace)

        double payable = s.Pips.PlainPips + 2.0 * (s.Pips.PowerPips + s.Pips.SchoolPips.Count);
        double boost = Factor(s.MyCharms, _mainSchool, out string main, newestFirst: false) * s.OutAura * s.MyGlobal * (1.0 + s.EnemyInAura)
            * Factor(s.EnemyWards, main, out string became);
        if (became != _mainSchool) boost *= (1.0 - _enemy.ResistFor(became)) / Math.Max(0.05, 1.0 - _enemy.ResistFor(_mainSchool));     // what a prism is for
        double stock = payable * _perPip + Math.Max(payable, StockHitPips) * _perPip * (boost - 1.0);
        double enemyHealth = Math.Max(0.0, s.EnemyHealth) + s.OthersHealth;

        // Pips are worth nothing without attacks to spend them on. This is what makes a Reshuffle worth its price.
        if (_me.Cards is not null)
        {
            double cards = s.DeckCards * _perDeckCard;
            for (int i = 0; i < _options.Length; i++)
                if (_card[i] == i && (s.Used & (1 << i)) == 0 && !(ManaAfter(s, SpellOf(i, s.Pips)) + s.Fizzled < 0)) cards += _rawDamage[i];      // without the mana it is no attack
            stock = Math.Min(stock, cards * boost);
        }

        double shield = 1.0;
        foreach (var school in _enemySchools) shield = Math.Min(shield, Factor(s.MyWards, school));
        double threat = Math.Max(s.EnemyPips, StockHitPips) * Factor(s.EnemyCharms, _enemy.SchoolId) * s.EnemyOutAura * s.EnemyGlobal * _enemyPerPip;
        double myHealth = s.MyHealth + (1.0 - shield) * threat * _share - (Factor(s.EnemyCharms, _enemy.SchoolId) - 1.0) * StockHitPips * _enemyPerPip * _share;

        double iNeed = Math.Max(0.0, enemyHealth - stock) / pace;
        double theyNeed = Math.Max(0.0, myHealth) / (enemyPace * _share * (_others + 1));
        return Math.Pow(Patience, _depth) / (1.0 + Math.Exp((iNeed - theyNeed) / RaceScale));
    }

    // --- charms and wards (a Ward stands for both: a signed percent on some schools, from a source) ------------

    private static Ward[] Charms(Combatant c, Stat stat) =>
        c.Effects.Where(e => e.Kind == CombatantEffectKind.Charm && e.Stat == stat && e.Percent > 0)
            .Select(e => Mod(e.Percent, e.Schools, e.FromTreasure ? e.SpellId + Combatant.TreasureSuffix : e.SpellId!)).ToArray();

    private double Accuracy(Spell s, Ward[] aim)
    {
        double bonus = _me.AccuracyBonus;
        for (int i = 0; i < aim.Length; i++)
            if (Counts(aim, i, s.SchoolId)) bonus += aim[i].Percent;
        return Math.Clamp(s.Accuracy + bonus, 0.0, 1.0);
    }

    private double Accuracy(Spell s) => Math.Clamp(s.Accuracy + _me.AccuracyBonus, 0.0, 1.0);

    /// <summary>The average damage of a spell before any modifier, damage over time in full.</summary>
    internal static double RawDamage(Spell s) =>
        s.Mode is not (TargetMode.SingleEnemy or TargetMode.AllEnemies or TargetMode.SelectedEnemies) ? 0.0
            : s.AllEffects.Sum(e => e switch { DamageEffect d => Average(d) * (d.PerTargetPip ? UsualX : 1), DotEffect d => d.Total, _ => 0.0 });

    private static double Average(DamageEffect d) => (d.Min + d.Max) / 2.0 * (1.0 - d.Backfires);

    private static double Pending(Combatant c) => c.Effects.Sum(e => e.Kind switch
    {
        CombatantEffectKind.DamageOverTime => (double)e.Amount * e.Remaining,
        CombatantEffectKind.HealOverTime => -(double)e.Amount * e.Remaining,
        _ => 0.0,
    });

    /// <summary>What a wizard's aura does to the hits it makes with one school and takes of another, and how long it lasts.</summary>
    private static (double Out, double In, int Turns) AuraOf(Combatant c, string hitsWith, string isHitWith)
    {
        var (outgoing, incoming, turns) = (1.0, 0.0, 0);
        foreach (var a in c.Effects.Where(e => e.Kind is CombatantEffectKind.Aura or CombatantEffectKind.Form))
            (outgoing, incoming, turns) = (outgoing + Change(a.Modifiers, hitsWith, incoming: false), incoming + Change(a.Modifiers, isHitWith, incoming: true), Math.Max(turns, a.Remaining));
        return (outgoing, incoming, turns);
    }

    private static double Change(IReadOnlyList<Modifier> modifiers, string school, bool incoming) =>
        modifiers.Where(m => m.Applies(Stat.Damage, incoming, school)).Sum(m => m.Percent);

    private sealed record Takes(Ward[] MyCharms, Ward[] MyWards, Ward[] EnemyCharms, Ward[] EnemyWards);

    private static Takes? TakenBy(DuelistOption o, Combatant me, Combatant target)
    {
        if (o.Now is not { } now) return null;
        Ward[] Gone(Combatant c, IReadOnlyList<CombatantEffect> left, CombatantEffectKind one, CombatantEffectKind other) =>
            Less(Mods(c.Effects, one, other), Mods(left, one, other));
        return new(
            Gone(me, now.OnCaster, CombatantEffectKind.Blade, CombatantEffectKind.Weakness), Gone(me, now.OnCaster, CombatantEffectKind.Shield, CombatantEffectKind.Trap),
            Gone(target, now.OnTarget, CombatantEffectKind.Blade, CombatantEffectKind.Weakness), Gone(target, now.OnTarget, CombatantEffectKind.Shield, CombatantEffectKind.Trap));
    }

    /// <summary>These without those, the newest first.</summary>
    private static Ward[] Less(Ward[] mods, Ward[] gone)
    {
        if (gone.Length == 0) return mods;
        var left = mods.ToList();
        foreach (var g in gone)
            if (left.FindLastIndex(m => m.Identity == g.Identity && m.PrismTo == g.PrismTo) is var at and >= 0) left.RemoveAt(at);
        return left.ToArray();
    }

    private static Ward[] Mods(Combatant c, CombatantEffectKind one, CombatantEffectKind other) => Mods(c.Effects, one, other);

    private static Ward[] Mods(IReadOnlyList<CombatantEffect> effects, CombatantEffectKind one, CombatantEffectKind other) =>
        effects.Where(e => e.Kind == one || e.Kind == other || (e.Kind == CombatantEffectKind.Prism && e.IsCharm == (one == CombatantEffectKind.Blade)))
            .Where(e => !e.OverTimeOnly)
            .Select(e => Mod(e.Percent, e.Schools, e.FromTreasure ? e.SpellId + Combatant.TreasureSuffix : e.SpellId!) with { PrismTo = e.To }).ToArray();

    private static Ward Prism(string from, string to, string source) => Mod(0.0, new[] { from }, source) with { PrismTo = to };

    private static double Absorbs(Combatant c) => c.Effects.Where(e => e.Kind == CombatantEffectKind.Absorb).Sum(e => (double)e.Amount);

    private static string[] Counters(Combatant c) => c.Effects.Where(e => e.Kind == CombatantEffectKind.Counter).SelectMany(e => e.Schools).ToArray();

    private static Ward Mod(double percent, IReadOnlyList<string>? schools, string source) =>
        new(percent, schools is null || schools.Count == 0 ? AnySchool : new HashSet<string>(schools), Combatant.SchoolKeyOf(schools), source);

    private static bool Fits(IReadOnlyList<string>? schools, string school) =>
        schools is null || schools.Count == 0 || schools.Contains(school);

    private bool Has(Ward[] mods, double percent, IReadOnlyList<string>? schools, int option)
    {
        string source = _options[option].SourceId, key = Combatant.SchoolKeyOf(schools);
        foreach (var m in mods)
            if (m.Percent == percent && m.SourceId == source && m.SchoolKey == key) return true;
        return false;
    }

    private static Ward[] With(Ward[] mods, double percent, IReadOnlyList<string>? schools, string source) =>
        mods.Append(Mod(percent, schools, source)).ToArray();

    /// <summary>Whether the mod at this place is the one the next hit of that school would use.</summary>
    private static bool Counts(Ward[] mods, int at, string school)
    {
        if (!mods[at].Matches(school)) return false;
        for (int later = at + 1; later < mods.Length; later++)
            if (mods[later].Identity == mods[at].Identity) return false;
        return true;
    }

    /// <summary>The places of the mods a hit of this school meets, with the prisms among them: wards newest first, charms oldest first.</summary>
    private static List<int> ThroughPrisms(Ward[] mods, string school, bool newestFirst, out string became)
    {
        if (newestFirst) return Combatant.Meeting(mods, school, overTime: false, pastAbsorbs: false, out became);
        var found = Combatant.Meeting(mods.Reverse().ToArray(), school, overTime: false, pastAbsorbs: false, out became);
        return found.Select(i => mods.Length - 1 - i).ToList();
    }

    private static bool HasPrism(Ward[] mods)
    {
        foreach (var m in mods) if (m.PrismTo is not null) return true;
        return false;
    }

    private static string After(Ward[] mods, string school)
    {
        if (HasPrism(mods)) ThroughPrisms(mods, school, newestFirst: true, out school);
        return school;
    }

    private static double Factor(Ward[] mods, string school, bool newestFirst = true) => Factor(mods, school, out _, newestFirst);

    private static double Factor(Ward[] mods, string school, out string became, bool newestFirst = true)
    {
        double f = 1.0;
        became = school;
        if (HasPrism(mods))
        {
            foreach (int i in ThroughPrisms(mods, school, newestFirst, out became)) f *= 1.0 + mods[i].Percent;
            return f;
        }
        for (int i = 0; i < mods.Length; i++)
            if (Counts(mods, i, school)) f *= 1.0 + mods[i].Percent;
        return f;
    }

    private static IReadOnlyList<Ward> Matching(Ward[] mods, string school)
    {
        if (mods.Length == 0) return mods;
        if (HasPrism(mods)) return ThroughPrisms(mods, school, newestFirst: true, out _).Select(i => mods[i]).ToArray();
        var found = new List<Ward>(mods.Length);
        for (int i = mods.Length - 1; i >= 0; i--)
            if (Counts(mods, i, school)) found.Add(mods[i]);
        return found;
    }

    private static Ward[] Without(Ward[] mods, string school, bool newestFirst = true)
    {
        if (mods.Length == 0) return mods;
        if (HasPrism(mods))
        {
            var gone = ThroughPrisms(mods, school, newestFirst, out _);
            return mods.Where((_, i) => !gone.Contains(i)).ToArray();
        }
        var left = new List<Ward>(mods.Length);
        for (int i = 0; i < mods.Length; i++)
            if (!Counts(mods, i, school)) left.Add(mods[i]);
        return left.Count == mods.Length ? mods : left.ToArray();
    }

    private static Ward[] Without(Ward[] mods, Predicate<Ward> which, DispelReach reach)
    {
        if (reach == DispelReach.All) return Array.Empty<Ward>();
        if (reach == DispelReach.AllHelpful) return mods.Where(m => !which(m)).ToArray();
        int at = Array.FindLastIndex(mods, which);
        return at < 0 ? mods : mods.Where((_, i) => i != at).ToArray();
    }
}
