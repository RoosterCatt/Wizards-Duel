namespace ArcanaDuel.Core;

/// <summary>
/// The composite identity of a charm or ward (W2): originating spell id, school-set key and signed
/// magnitude. Two charms/wards are "identical" (do not stack) iff their identities are equal; different
/// identities stack (multiply) on one hit.
/// </summary>
internal readonly record struct SourceIdentity(string SourceId, string SchoolKey, double Percent, Stat Stat = Stat.Damage, bool OverTimeOnly = false,
    string? To = null);

/// <summary>A live outgoing charm (blade/weakness). Outgoing factor = 1 + <see cref="Percent"/>
/// (blade &gt; 0, weakness &lt; 0). W2: carries a school-set (<see cref="Schools"/>, empty = universal)
/// and a <see cref="SourceIdentity"/>. On a damaging hit of school S, every DIFFERENT matching charm
/// applies (product); identical charms do not stack (one consumed, newest first; the rest wait).</summary>
internal readonly record struct Charm(double Percent, IReadOnlySet<string> Schools, string SchoolKey, string SourceId,
    Stat Stat = Stat.Damage, string? PrismTo = null, bool Counters = false, Guard Guard = default)
{
    /// <summary>It changes this number. A prism and a counter change none.</summary>
    public bool Changes(Stat stat) => Stat == stat && PrismTo is null && !Counters;

    /// <summary>Good for its holder.</summary>
    public bool IsHelpful => PrismTo is not null || Percent > 0;

    /// <summary>Matches a hit of the given school: universal (no schools) or the set contains it.</summary>
    public bool Matches(string school) => Schools.Count == 0 || Schools.Contains(school);
    public SourceIdentity Identity => new(SourceId, SchoolKey, Percent, Stat, To: Counters ? "counter" : PrismTo);
}

/// <summary>What an enchant gave a charm or a ward. Both may count as equal to one without it.</summary>
/// <param name="BoostedBy">The school of the enchant that added to its percent (user, 2026-12-24), for the screens only: no rule asks for it.</param>
internal readonly record struct Guard(bool Protected, bool Cloaked, string? BoostedBy = null);

/// <summary>A spell that is paid for and comes later. A class: two equal ones are two.</summary>
public sealed class DelayedSpell(Spell spell, IReadOnlyList<Combatant> targets, bool isTreasure)
{
    public Spell Spell { get; } = spell;
    public IReadOnlyList<Combatant> Targets { get; } = targets;
    public bool IsTreasure { get; } = isTreasure;
}

/// <summary>A live incoming ward (shield/trap). Incoming factor = 1 + <see cref="Percent"/>
/// (shield &lt; 0 and mitigating, trap &gt; 0). W2: school-set + identity as for <see cref="Charm"/>.
/// Mitigating wards are reduced by the attacker's pierce (newest first among them).</summary>
internal readonly record struct Ward(double Percent, IReadOnlySet<string> Schools, string SchoolKey, string SourceId,
    bool OverTimeOnly = false, string? PrismTo = null, int Absorb = 0, int AbsorbLeft = 0, bool ForHeals = false, Guard Guard = default, bool Pierces = false)
{
    public bool IsMitigating => Percent < 0;

    /// <summary>Good for its holder: a shield, an absorb or more healing.</summary>
    public bool IsHelpful => ForHeals ? Percent > 0 : Percent < 0 || Absorb > 0;

    public bool Matches(string school) => Schools.Count == 0 || Schools.Contains(school);
    public SourceIdentity Identity => new(SourceId, SchoolKey, Percent + Absorb, OverTimeOnly: OverTimeOnly, To: ForHeals ? "heals" : Pierces ? "pierce" : PrismTo);
}

/// <summary>A live over-time effect (DoT when <see cref="IsHeal"/> is false, else HoT). W2: a DoT's
/// <see cref="PerTick"/> is the per-tick base already baked at cast (range roll + outgoing charm +
/// caster aura); each tick re-meets the TARGET's wards (<see cref="SchoolId"/>-matched) and resist,
/// spending <see cref="CasterPierce"/>. HoT ticks are flat.</summary>
internal sealed class OverTime
{
    /// <summary>The per-tick base. For a DoT this is baked at cast (midpoint/range x charm x caster aura),
    /// carried unrounded so the single final rounding happens per tick after wards/resist. For a HoT it
    /// is the flat per-tick heal.</summary>
    public double PerTick { get; init; }
    public int TicksRemaining { get; set; }
    public bool IsHeal { get; init; }
    public string SchoolId { get; init; } = "";
    public double CasterPierce { get; init; }

    /// <summary>All of it comes with the last tick.</summary>
    public bool AtEnd { get; init; }

    /// <summary>The damage that is still to come, before wards and resist.</summary>
    public double Left => AtEnd ? PerTick : PerTick * TicksRemaining;

    /// <summary>Who cast it. Only told to listeners; no rule reads it.</summary>
    public Combatant? Caster { get; init; }
}

/// <summary>A live timed aura.</summary>
internal sealed class Aura
{
    public required AuraEffect Effect { get; init; }
    public IReadOnlyList<Modifier> Modifiers => Effect.Modifiers;
    public int RoundsRemaining { get; set; }
    /// <summary>The pips of a round its holder has gained under it, counted only when some come double (<see cref="AuraEffect.DoublePipEvery"/>).</summary>
    public int PipsSeen { get; set; }
}

/// <summary>
/// A single participant in a duel: immutable identity/stats plus mutable live state (health,
/// pips, charms, wards, over-time, auras, stun). All randomness-driven stats are chances in
/// [0,1] applied by the resolver through <see cref="IRandom"/>.
/// </summary>
public sealed class Combatant
{
    public string Name { get; }

    /// <summary>The combatant's own school (its damage affinity; drives the power-pip 2-for-1). A polymorph has another one.</summary>
    public string SchoolId => Shape?.Kind.SchoolId ?? _school;

    /// <summary>The school it came with, whatever it is for now.</summary>
    public string OwnSchoolId => _school;

    private readonly string _school;

    /// <summary>What the wizard is for now, or null when it is itself.</summary>
    public ShapePart? Shape { get; private set; }

    public int MaxHealth { get; private set; }

    /// <summary>The wizard's level. Its minions go by it.</summary>
    public int Level { get; init; } = 50;

    /// <summary>Where it stands on its side, from 0. A minion on a pet place (<see cref="DuelState.PetPlaces"/>) has a place below 0:
    /// <see cref="DuelState.PetPlace"/> of its wizard's place.</summary>
    public int Place { get; internal set; }

    /// <summary>What it is as a minion. Null for a wizard.</summary>
    public MinionPart? AsMinion { get; internal set; }

    private readonly List<Combatant> _minions = new();

    /// <summary>The minions this wizard brought that are still there, the oldest first. One at most, a Myth wizard up to three
    /// (<see cref="DuelState.MostMinions"/>), and one more on its pet place when the duel has them.</summary>
    public IReadOnlyList<Combatant> Minions => _minions;

    /// <summary>The newest minion this wizard brought that is still there, or null.</summary>
    public Combatant? Minion => _minions.Count > 0 ? _minions[^1] : null;

    internal void Gained(Combatant minion) => _minions.Add(minion);
    internal void Lost(Combatant minion) => _minions.Remove(minion);

    public int Health { get; private set; }

    /// <summary>Begins at this health instead of the full one (a wound carried in from before the duel): clamped to 1 up to <see cref="MaxHealth"/>.
    /// Nobody calls it unless a plan says so, so every other duel starts at full health as before.</summary>
    public void StartAt(int health) => Health = Math.Clamp(health, 1, MaxHealth);

    /// <summary>The mana it has left. null = it needs none and is never short of it: creatures, the characters of the card file and minions.</summary>
    public int? Mana { get; private set; }

    /// <summary>The most mana it can have: that of its level and its gear. 0 for whoever needs none. A shape changes nothing about it (OURS).</summary>
    public int MaxMana { get; private set; }

    /// <summary>Makes it a wizard that pays with mana, and starts it full.</summary>
    public void GiveMana(int most) => Mana = MaxMana = Math.Max(0, most);

    /// <summary>Begins with this much mana instead of all of it, as <see cref="StartAt"/> does for health: from 0 up to <see cref="MaxMana"/>. Nothing for whoever needs none.</summary>
    public void StartManaAt(int mana)
    {
        if (Mana is not null) Mana = Math.Clamp(mana, 0, MaxMana);
    }

    /// <summary>Pays, if it has mana at all. Whoever calls it asked <see cref="CanPay"/> first.</summary>
    internal void SpendMana(int mana)
    {
        if (Mana is { } left) Mana = Math.Max(0, left - mana);
    }

    /// <summary>The mana this spell would cost it now. An X card takes all the pips there are, so it costs what those are worth to it.</summary>
    public int ManaFor(Spell spell) => Spell.ManaCost(spell.ForPips(Pips.PayableValue(spell)));

    /// <summary>It has the pips and the mana for this spell.</summary>
    public bool CanPay(Spell spell) => Pips.CanAfford(spell) && (Mana is not { } left || ManaFor(spell) <= left);

    /// <summary>Extra pips granted at setup, beyond the normal start, after the PvP second-side pip and before the opening hands (roll-order step S2b, E1/U30): an ambush
    /// gives the player one per enemy beyond the first. Each one is a <see cref="DuelEngine.GeneratePip"/> that rolls for power like a gained pip. Default 0, so no extra pip,
    /// no roll and a non-ambush duel is unchanged. Set from the plan like <see cref="StartAt"/>; nobody sets it unless a plan says so.</summary>
    public int ExtraStartingPips { get; private set; }

    /// <summary>Grants the seat's extra starting pips (clamped to at least 0). Mirrors <see cref="StartAt"/>: a post-construction set from the plan, since the player seat's
    /// combatant is produced inside a builder.</summary>
    public void GrantStartingPips(int pips) => ExtraStartingPips = Math.Max(0, pips);

    /// <summary>[user 2026-12-18] Begins the duel with this share of its usual maximum health, full: the maximum itself is lower, so no heal goes past it (an enemy of a lone player's ambush).
    /// Percent from 1 to 100; rounded away from zero, at least 1. Nobody calls it unless a plan says so.</summary>
    public void WeakenTo(int percent)
    {
        MaxHealth = Math.Max(1, (int)Math.Round(MaxHealth * Math.Clamp(percent, 1, 100) / 100m, MidpointRounding.AwayFromZero));
        Health = MaxHealth;
    }

    /// <summary>[user 2026-12-18] Gains its pip of a round only every other round: rounds 1, 3, 5 and so on (PvE, roll-order step R1). In the rounds between nothing is rolled for it.
    /// false = a pip every round, as everybody. Set from the plan; nobody sets it unless a plan says so.</summary>
    public bool SlowPips { get; set; }

    public PipPool Pips { get; }

    // --- Phase 1 combat stats (defaults are neutral so Phase 0 behaviour is unchanged) ---

    /// <summary>Flat bonus added to a spell's base accuracy before the fizzle roll. Default 0.</summary>
    public double AccuracyBonus => Shape is null ? _accuracyBonus : 0.0;

    /// <summary>Chance in [0,1] that a damaging cast crits. 0 ⇒ never crits (no roll consumed).</summary>
    public double CritChance => Shape?.Kind.CritChance ?? _critChance;

    /// <summary>Chance in [0,1] to block an incoming crit (reducing it to a normal hit).
    /// 0 ⇒ never blocks (no roll consumed).</summary>
    public double BlockChance => Shape?.Kind.BlockChance ?? _blockChance;

    /// <summary>Fraction in [0,1] subtracted from a target's mitigating ward then resist. Default 0.</summary>
    public double Pierce => Shape is null ? _pierce : 0.0;

    /// <summary>Chance in [0,1] that a generated pip is a power pip. 0 ⇒ always plain, 1 ⇒ always
    /// power (neither consumes a roll); a value strictly between consumes one roll per generation.</summary>
    public double PowerPipChance => Shape?.Kind.PowerPipChance ?? _powerPipChance;

    /// <summary>The archmastery rating. Against the best one of the other side it decides how fast power is stored, which turns pips into
    /// better ones (<see cref="DuelState.PowerPerRound"/>). 0 = none.</summary>
    public double Archmastery { get; init; }

    /// <summary>Its own damage boost, for every school: 0.15 = +15% (a creature's "outgoing boost", the sandbox's wizard stats).
    /// It multiplies like the aura: amount x this x charms x aura x critical.</summary>
    public double DamageBoost { get; init; }

    /// <summary>Its own boost to the healing it gives and to the healing it gets: 0.42 = +42%.</summary>
    public double HealingOut { get; init; }
    public double HealingIn { get; init; }

    /// <summary>The parts of damage, accuracy, critical chance, block chance and armor piercing that only count for a spell of one school
    /// (school id to additive amount; gear brings them, <see cref="Gear.DamageBySchool"/>). Empty = nothing, so a wizard without such gear
    /// is exactly the one with only the flat numbers above.</summary>
    public IReadOnlyDictionary<string, double> DamageBySchool { get; init; } = NoSchools;
    public IReadOnlyDictionary<string, double> AccuracyBySchool { get; init; } = NoSchools;
    public IReadOnlyDictionary<string, double> CritBySchool { get; init; } = NoSchools;
    public IReadOnlyDictionary<string, double> BlockBySchool { get; init; } = NoSchools;
    public IReadOnlyDictionary<string, double> PierceBySchool { get; init; } = NoSchools;

    /// <summary>It stands behind its guards (Monster Lanes, user 2026-12-29): the other side can not reach it while somebody of its own side who does not stand there is up
    /// (<see cref="DuelState.EnemiesOf"/>). It fights all the same. false = as everybody.</summary>
    public bool BehindGuards { get; set; }

    /// <summary>Its critical and block rating: numbers from 0 up, worth what <see cref="CriticalCurve"/> says against the rating of the other one.
    /// They stand beside <see cref="CritChance"/> and <see cref="BlockChance"/>, which are added as plain chances.</summary>
    public double CritRating { get; init; }
    public double BlockRating { get; init; }
    public IReadOnlyDictionary<string, double> CritRatingBySchool { get; init; } = NoSchools;
    public IReadOnlyDictionary<string, double> BlockRatingBySchool { get; init; } = NoSchools;

    /// <summary>The chance that a stun does nothing, from gear: added to what an aura gives (<see cref="Stat.StunResist"/>).</summary>
    public double StunResist { get; init; }

    /// <summary>Its shadow rating, of its level and its gear: how fast the shadow gauge fills against the best one of the other side (<see cref="DuelState.ShadowSpeed"/>).</summary>
    public double ShadowRating { get; init; }

    /// <summary>Its pip conversion, for every school and for one: the chance for a pip back and for a better one (<see cref="PipPool.ConversionChance"/>).
    /// A polymorphed wizard keeps it, as it keeps its stun resist, shadow rating, archmastery and damage boost.</summary>
    public double PipConversion { get; init; }
    public IReadOnlyDictionary<string, double> PipConversionBySchool { get; init; } = NoSchools;

    /// <summary>The pip conversion for a spell of this school: the one for every school plus the one of that school.</summary>
    public double PipConversionFor(string school) => Plus(PipConversion, PipConversionBySchool, school);

    /// <summary>The same for the school it is highest for.</summary>
    public double BestPipConversion => PipConversion + PipConversionBySchool.Values.Append(0.0).Max();

    private static readonly IReadOnlyDictionary<string, double> NoSchools = new Dictionary<string, double>();

    private static double Plus(double flat, IReadOnlyDictionary<string, double> by, string school) =>
        by.Count == 0 ? flat : flat + (by.TryGetValue(school, out var v) ? v : 0.0);

    /// <summary>The damage boost for a spell cast as this school: the flat one for every school plus the one of that school.</summary>
    public double DamageBoostFor(string school) => Plus(DamageBoost, DamageBySchool, school);

    /// <summary>The same for accuracy, critical chance, block chance and armor piercing. A polymorphed wizard has none of the per-school parts,
    /// as it has none of the flat accuracy and pierce of its own body (<see cref="Shape"/>).</summary>
    public double AccuracyBonusFor(string school) => Shape is null ? Plus(AccuracyBonus, AccuracyBySchool, school) : AccuracyBonus;
    public double CritChanceFor(string school) => Shape is null ? Plus(CritChance, CritBySchool, school) : CritChance;
    public double BlockChanceFor(string school) => Shape is null ? Plus(BlockChance, BlockBySchool, school) : BlockChance;
    public double PierceFor(string school) => Shape is null ? Plus(Pierce, PierceBySchool, school) : Pierce;

    /// <summary>The ratings for a spell of this school: the one for every school plus the one of that school. A polymorphed wizard has none of its own.</summary>
    public double CritRatingFor(string school) => Shape is null ? Plus(CritRating, CritRatingBySchool, school) : 0.0;
    public double BlockRatingFor(string school) => Shape is null ? Plus(BlockRating, BlockRatingBySchool, school) : 0.0;

    /// <summary>A stun does nothing to it (the eight of the 4 against 8 boss fight, boss-4v8.md rule 8).</summary>
    public bool StunImmune { get; init; }

    /// <summary>A beguile does nothing to it (boss-4v8.md rule 8).</summary>
    public bool Unbeguilable { get; init; }

    /// <summary>It is a character of the card file (a roguelike enemy, a boss, a creature) and not a generated wizard or a player: such a seat has one minion at
    /// most, whatever its school (<see cref="DuelState.MostMinions"/>). False for everybody else, so wizards and players are as before.</summary>
    public bool IsCharacter { get; init; }

    /// <summary>What it does by itself outside its turn (a boss in challenge, boss-4v8.md part C). Empty for everybody else.</summary>
    public IReadOnlyList<Cheat> Cheats { get; init; } = Array.Empty<Cheat>();

    /// <summary>How full the main deck is, 0 to 1. In PvP only that part of the power is stored.</summary>
    public double DeckFullness { get; init; } = 1.0;

    /// <summary>What <see cref="PipSchool"/> is when the duel starts, if not its own school.</summary>
    public string? FirstPipSchool { init { if (value is not null) PipSchool = value; } }

    /// <summary>The power stored so far, at most <see cref="MaxStoredPower"/>.</summary>
    public double StoredPower { get; internal set; }

    public const double MaxStoredPower = 7.0;

    /// <summary>The school its next school pips will have. Its own until it chooses another.</summary>
    public string PipSchool { get; internal set; }

    /// <summary>Optional loadout constraint (Phase 3). null = deckless = any spell may be cast.</summary>
    public Deck? Deck { get; }

    /// <summary>The cards this wizard draws from and casts. null = no hand: it picks from its list without limit, like a
    /// creature. When set, only the hand decides what can be cast and <see cref="Deck"/> is ignored.</summary>
    public CardPiles? Cards => Shape?.Cards ?? _cards;

    private readonly CardPiles? _cards;
    private readonly double _accuracyBonus, _critChance, _blockChance, _pierce, _powerPipChance;

    private readonly Dictionary<string, double> _resist;

    private readonly List<Charm> _charms = new();
    private readonly List<Ward> _wards = new();
    private readonly List<OverTime> _overTimes = new();
    private readonly List<Aura> _auras = new();

    public Combatant(
        string name,
        string schoolId,
        int maxHealth,
        int startingPips = 0,
        int startingPowerPips = 0,
        IReadOnlyDictionary<string, double>? resist = null,
        double accuracyBonus = 0.0,
        double critChance = 0.0,
        double blockChance = 0.0,
        double pierce = 0.0,
        double powerPipChance = 0.0,
        Deck? deck = null,
        CardPiles? cards = null)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Name is required.", nameof(name));
        if (string.IsNullOrWhiteSpace(schoolId))
            throw new ArgumentException("SchoolId is required.", nameof(schoolId));
        if (maxHealth <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxHealth), "Max health must be positive.");

        Name = name;
        _school = schoolId;
        MaxHealth = maxHealth;
        Health = maxHealth;
        Pips = new PipPool(startingPips, startingPowerPips, schoolId);
        PipSchool = schoolId;
        _resist = resist is null ? new() : new(resist);
        _accuracyBonus = accuracyBonus;
        _critChance = critChance;
        _blockChance = blockChance;
        _pierce = pierce;
        _powerPipChance = powerPipChance;
        Deck = deck;
        _cards = cards;
    }

    public bool IsDefeated => Health <= 0;

    /// <summary>Set when the combatant will skip its next action phase (cleared when skipped).</summary>
    public bool StunnedNextAction => StunnedRounds > 0;

    /// <summary>Actions the combatant will still lose.</summary>
    public int StunnedRounds { get; private set; }

    internal void LoseStunnedRound() => StunnedRounds--;

    /// <summary>Stun blocks held. Each one absorbs a single stun.</summary>
    public int StunBlocks { get; private set; }

    /// <summary>A stun attempt: uses up a stun block if there is one, otherwise the holder is stunned and
    /// gains one stun block, so it cannot be stunned twice running (W101 card text; official Stun Block note). False = blocked.</summary>
    internal bool ApplyStun(int rounds = 1, int blocks = 1)
    {
        if (StunBlocks > 0) { StunBlocks--; return false; }
        StunnedRounds = Math.Max(StunnedRounds, rounds);
        StunBlocks += blocks;
        return true;
    }

    internal void AddStunBlocks(int count) => StunBlocks += count;

    /// <summary>Covers against counters (PvP). Each one takes a whole cast.</summary>
    public int CounterCovers { get; internal set; }

    /// <summary>The schools it takes more damage of, and how much more: 0.45 = 45% more. These are its resists below 0.</summary>
    public IReadOnlyList<(string School, double More)> Weaknesses =>
        (Shape?.Kind.Resist ?? _resist).Where(r => r.Value < 0.0).Select(r => (r.Key, -r.Value)).ToArray();

    /// <summary>Incoming resistance against a given school (0.0 when none is set). Below 0 it is a weakness: it takes that much more.</summary>
    public double ResistFor(string schoolId) => (Shape?.Kind.Resist ?? _resist).TryGetValue(schoolId, out var r) ? r : 0.0;

    /// <summary>Added to the spell id of a charm or ward that came from a treasure card.</summary>
    internal const string TreasureSuffix = " (treasure)";

    /// <summary>Everything on this wizard, for a screen to show: charms, wards, over-time effects, aura, stun and stun
    /// blocks, each kind oldest first. A fresh copy.</summary>
    public IReadOnlyList<CombatantEffect> Effects
    {
        get
        {
            var all = new List<CombatantEffect>();
            all.AddRange(_charms.Select(View));
            all.AddRange(_wards.Select(View));
            all.AddRange(_overTimes.Select(o => new CombatantEffect(
                o.IsHeal ? CombatantEffectKind.HealOverTime : CombatantEffectKind.DamageOverTime, 0.0,
                o.IsHeal ? Array.Empty<string>() : new[] { o.SchoolId },
                (int)Math.Round(o.PerTick, MidpointRounding.AwayFromZero), o.TicksRemaining) { AtEnd = o.AtEnd }));
            all.AddRange(_auras.Select(a => new CombatantEffect(a.Effect.IsForm ? CombatantEffectKind.Form : CombatantEffectKind.Aura, a.Effect.OutgoingPercent,
                Array.Empty<string>(), a.Effect.PipFromRank, a.RoundsRemaining) { Modifiers = a.Modifiers, Power = a.Effect.PowerFromRank, Step = a.Effect.Step, DoublePipEvery = a.Effect.DoublePipEvery, PipsSeen = a.PipsSeen }));
            if (StunnedNextAction) all.Add(new CombatantEffect(CombatantEffectKind.Stun, 0.0, Array.Empty<string>(), 0, StunnedRounds));
            all.AddRange(Enumerable.Repeat(new CombatantEffect(CombatantEffectKind.StunBlock, 0.0, Array.Empty<string>(), 0, 1), StunBlocks));
            all.AddRange(Enumerable.Repeat(new CombatantEffect(CombatantEffectKind.CounterCover, 0.0, Array.Empty<string>(), 0, 1), CounterCovers));
            void One(CombatantEffectKind kind, double percent = 0.0, int amount = 0, int remaining = 1) => all.Add(new(kind, percent, Array.Empty<string>(), amount, remaining));
            if (Threat != 0) One(Threat > 0 ? CombatantEffectKind.Taunt : CombatantEffectKind.Pacified, remaining: Math.Abs(Threat));
            if (Beguiler is not null) One(CombatantEffectKind.Beguiled);
            if (Confused > 0.0) One(CombatantEffectKind.Confused, Confused);
            if (Guardian > 0.0) One(CombatantEffectKind.Guardian, Guardian);
            foreach (var p in _owes)
                all.Add(new(CombatantEffectKind.Contract, p.Percent, Array.Empty<string>(), p.Level, p.TurnsLeft) { What = p.What, ByOther = !ReferenceEquals(p.Caster, this) });
            if (Pact is { } pact && !ReferenceEquals(pact.Holder, this))
                all.Add(new(CombatantEffectKind.Pact, pact.Percent, Array.Empty<string>(), pact.Level, pact.TurnsLeft) { What = pact.What });
            return all;
        }
    }

    /// <summary>The blades and weaknesses the next damaging cast of this school would use, newest first. Uses up nothing.</summary>
    public IReadOnlyList<CombatantEffect> CharmsFor(string schoolId) =>
        CharmsMet(_charms, schoolId, c => c.Changes(Stat.Damage), out _).Select(i => View(_charms[i])).ToArray();

    /// <summary>The wards the next hit of this school on this wizard would meet, newest first. Uses up nothing.</summary>
    public IReadOnlyList<CombatantEffect> WardsFor(string schoolId) =>
        Meeting(_wards, schoolId, overTime: false, pastAbsorbs: false, out _).Select(i => View(_wards[i])).ToArray();

    private static CombatantEffect View(Charm c) => View(
        c.Counters ? CombatantEffectKind.Counter : c.PrismTo is not null ? CombatantEffectKind.Prism : c.Stat != Stat.Damage ? CombatantEffectKind.Charm : c.Percent < 0 ? CombatantEffectKind.Weakness : CombatantEffectKind.Blade,
        c.Percent, c.SchoolKey, c.SourceId) with { Stat = c.Stat, To = c.PrismTo, IsCharm = c.PrismTo is not null, Protected = c.Guard.Protected, Cloaked = c.Guard.Cloaked, BoostedBy = c.Guard.BoostedBy };

    private static CombatantEffect View(Ward w) => View(
        w.ForHeals ? CombatantEffectKind.HealWard : w.Pierces ? CombatantEffectKind.Spike : w.PrismTo is not null ? CombatantEffectKind.Prism : w.Absorb > 0 ? CombatantEffectKind.Absorb
            : w.IsMitigating ? CombatantEffectKind.Shield : CombatantEffectKind.Trap, w.Percent, w.SchoolKey, w.SourceId)
        with { OverTimeOnly = w.OverTimeOnly, To = w.PrismTo, Amount = w.AbsorbLeft, Protected = w.Guard.Protected, Cloaked = w.Guard.Cloaked, BoostedBy = w.Guard.BoostedBy };

    private static CombatantEffect View(CombatantEffectKind kind, double percent, string schoolKey, string sourceId)
    {
        bool treasure = sourceId.EndsWith(TreasureSuffix, StringComparison.Ordinal);
        return new CombatantEffect(kind, percent, schoolKey.Length == 0 ? Array.Empty<string>() : schoolKey.Split(','), 0, 1)
        {
            SpellId = treasure ? sourceId[..^TreasureSuffix.Length] : sourceId,
            FromTreasure = treasure,
        };
    }

    /// <summary>The positions of the newest matching one of each identity, newest first.</summary>
    private static List<int> Matching<T>(List<T> all, Func<T, bool> matches, Func<T, SourceIdentity> identity)
    {
        var found = new List<int>();
        var seen = new HashSet<SourceIdentity>();
        for (int i = all.Count - 1; i >= 0; i--)
            if (matches(all[i]) && seen.Add(identity(all[i]))) found.Add(i);
        return found;
    }

    /// <summary>The positions of the charms a hit of this school uses, each identity once: newest first, or oldest first when there is a
    /// prism. A prism turns the hit into <paramref name="became"/>, and the newer charms are asked about that school.</summary>
    internal static List<int> CharmsMet(List<Charm> all, string school, Func<Charm, bool> counts, out string became)
    {
        became = school;
        if (!all.Any(c => c.PrismTo is not null)) return Matching(all, c => counts(c) && c.Matches(school), c => c.Identity);
        var found = new List<int>();
        var seen = new HashSet<SourceIdentity>();
        for (int i = 0; i < all.Count; i++)
        {
            var c = all[i];
            if (!c.Matches(became) || !(c.PrismTo is not null || counts(c)) || !seen.Add(c.Identity)) continue;
            found.Add(i);
            if (c.PrismTo is { } to) became = to;
        }
        return found;
    }

    /// <summary>The school a hit of <paramref name="school"/> is after these charms or wards, in the order it meets them.</summary>
    public static string SchoolAfter(string school, IEnumerable<CombatantEffect> met) =>
        met.LastOrDefault(e => e.Kind == CombatantEffectKind.Prism)?.To ?? school;

    /// <summary>The positions of the wards a hit of this school meets, newest first, each identity once. A prism on the way turns the
    /// hit into <paramref name="became"/>, and the older wards are asked about that school.</summary>
    internal static List<int> Meeting(IReadOnlyList<Ward> all, string school, bool overTime, bool pastAbsorbs, out string became)
    {
        var found = new List<int>();
        var seen = new HashSet<SourceIdentity>();
        became = school;
        for (int i = all.Count - 1; i >= 0; i--)
        {
            var w = all[i];
            if (w.ForHeals || !w.Matches(became) || (w.OverTimeOnly && !overTime) || (pastAbsorbs && w.Absorb > 0) || !seen.Add(w.Identity)) continue;
            found.Add(i);
            if (w.PrismTo is { } to) became = to;
        }
        return found;
    }

    /// <summary>What cards that ask for something can see.</summary>
    public Standing Standing => new(Effects, Health, MaxHealth) { MinionRanks = (AsMinion ?? DuelState.MinionOf(this)?.AsMinion)?.RanksLeft ?? 0 };

    // Count-only views used by tests and callers; element types are an internal detail.
    public IReadOnlyCollection<object> ActiveCharms => _charms.Cast<object>().ToArray();
    public IReadOnlyCollection<object> ActiveWards => _wards.Cast<object>().ToArray();
    public int ActiveOverTimeCount => _overTimes.Count;
    public int ActiveAuraCount => _auras.Count;

    /// <summary>Damages the holder. Reaching 0 defeats it and removes every effect on it. Its pips and cards are kept.</summary>
    internal void TakeDamage(int amount)
    {
        if (amount < 0) amount = 0;
        Health = Math.Max(0, Health - amount);
        if (!IsDefeated) return;
        _charms.Clear();
        _wards.Clear();
        _overTimes.Clear();
        _auras.Clear();
        StunnedRounds = 0;
        StunBlocks = 0;
        CounterCovers = 0;
        _waiting.Clear();
        Threat = 0;
        Beguiler = null;
        Confused = 0.0;
        EndPact();
        if (Shape is not null) EndShape();
    }

    /// <summary>Out of cards: down with no damage dealt, for good. Health to 0 and every effect gone like <see cref="TakeDamage"/>, and its guardian
    /// is gone too, so <c>BringBack</c> cannot raise it: it has no cards to go on with (ours, question EW).</summary>
    internal void KnockOut()
    {
        Guardian = 0.0;
        TakeDamage(Health);
    }

    // --- taunt, pacify, beguile, confuse, guardian ---

    /// <summary>Rounds that creatures go for this one first; below 0 rounds that they leave it alone. People choose for themselves.</summary>
    public int Threat { get; private set; }

    private bool _newThreat;

    internal void SetThreat(int rounds) => (Threat, _newThreat) = (rounds, true);

    /// <summary>The wizard whose side the next spell works for, if not the own one.</summary>
    public Combatant? Beguiler { get; internal set; }

    /// <summary>The chance that the next spell finds another target.</summary>
    public double Confused { get; internal set; }

    /// <summary>The share of its health it comes back with the next time it is defeated. 0 = it does not.</summary>
    public double Guardian { get; internal set; }

    // --- shadow ---

    /// <summary>How far the next shadow pip is, 0 to 100. It only moves for a wizard whose cards need one.</summary>
    public double ShadowGauge { get; internal set; }

    /// <summary>The pact it made.</summary>
    public PactPart? Pact { get; private set; }

    private readonly List<PactPart> _owes = new();      // the pacts it has to pay for, its own or others'

    internal void Make(PactPart pact)
    {
        EndPact();
        Pact = pact;
        pact.Holder._owes.Add(pact);
    }

    internal void EndPact()
    {
        Pact?.Holder._owes.Remove(Pact);
        Pact = null;
    }

    /// <summary>It is something else now, with the same part of its health.</summary>
    internal void TakeShape(ShapePart shape)
    {
        int own = Shape is null ? MaxHealth : _ownMaxHealth;
        Shape = shape;
        _ownMaxHealth = own;
        Become(shape.Kind.MaxHealth);
    }

    private int _ownMaxHealth;

    /// <summary>The most health it has as itself, whatever it is now.</summary>
    public int OwnMaxHealth => Shape is null ? MaxHealth : _ownMaxHealth;

    /// <summary>The health it would have as itself: the same part of it, as when a shape ends. This is what is left of it after a duel.</summary>
    public int OwnHealth => Part(OwnMaxHealth);

    internal void EndShape()
    {
        Shape = null;
        Become(_ownMaxHealth);
    }

    private void Become(int maxHealth)
    {
        Health = Part(maxHealth);
        MaxHealth = maxHealth;
        Pips.Become(SchoolId);
    }

    private int Part(int maxHealth) => Health > 0 ? Math.Clamp((int)Math.Round((double)Health * maxHealth / MaxHealth, MidpointRounding.AwayFromZero), 1, maxHealth) : Health;

    private readonly List<DelayedSpell> _waiting = new();

    /// <summary>Spells that are paid for and come with this wizard's next turn, in the order they were cast.</summary>
    public IReadOnlyList<DelayedSpell> Waiting => _waiting.ToArray();

    internal void Wait(DelayedSpell spell) => _waiting.Add(spell);

    /// <summary>What was waiting when the turn began and comes at this point of it.</summary>
    internal IReadOnlyList<DelayedSpell> TakeWaiting(Delay when, IReadOnlyList<DelayedSpell> since)
    {
        var now = _waiting.Where(w => w.Spell.Delay == when && since.Contains(w)).ToArray();
        _waiting.RemoveAll(now.Contains);
        return now;
    }

    /// <summary>Restores health. Healing a defeated wizard brings it back into the duel.</summary>
    internal void Heal(int amount)
    {
        if (amount < 0 || (AsMinion is not null && IsDefeated)) amount = 0;      // a minion does not come back
        Health = Math.Min(MaxHealth, Health + amount);
    }

    /// <summary>Takes shares of a minion's health for good, what it has left of them included.</summary>
    internal bool Sap()
    {
        if (AsMinion is not { RanksLeft: > 0 } minion) return false;
        minion.RanksLeft--;
        int most = minion.FullHealth * minion.RanksLeft / minion.Kind.Rank;
        TakeDamage(minion.RanksLeft == 0 ? Health : MaxHealth - most);
        MaxHealth = Math.Max(1, most);
        return true;
    }

    // --- Charm/ward management (LIFO: newest applied is consumed/removed first) ---

    /// <summary>Builds the canonical school-set key: sorted, comma-joined ids, or "" for universal.</summary>
    internal static string SchoolKeyOf(IReadOnlyList<string>? schools)
    {
        if (schools is null || schools.Count == 0) return "";
        var sorted = schools.Distinct().OrderBy(s => s, StringComparer.Ordinal);
        return string.Join(",", sorted);
    }

    private static IReadOnlySet<string> SchoolSetOf(IReadOnlyList<string>? schools) =>
        schools is null || schools.Count == 0 ? EmptySchools : new HashSet<string>(schools);

    private static readonly IReadOnlySet<string> EmptySchools = new HashSet<string>();

    /// <summary>Adds an outgoing charm with a school-set (empty/null = universal) and originating spell id.</summary>
    internal void AddCharm(double percent, IReadOnlyList<string>? schools, string sourceId, Stat stat = Stat.Damage) =>
        _charms.Add(new Charm(percent, SchoolSetOf(schools), SchoolKeyOf(schools), sourceId, stat));

    /// <summary>Adds an incoming ward with a school-set (empty/null = universal) and originating spell id.</summary>
    internal void AddWard(double percent, IReadOnlyList<string>? schools, string sourceId, bool overTimeOnly = false) =>
        _wards.Add(new Ward(percent, SchoolSetOf(schools), SchoolKeyOf(schools), sourceId, overTimeOnly));

    /// <summary>The same ward for one school, from another spell.</summary>
    internal static Ward For(Ward ward, string school, string sourceId) =>
        ward with { Schools = new HashSet<string> { school }, SchoolKey = school, SourceId = sourceId };

    /// <summary>Adds any charm, as the newest.</summary>
    internal void AddCharm(Charm charm) => _charms.Add(charm);

    /// <summary>Adds any ward, as the newest.</summary>
    internal void AddWard(Ward ward) => _wards.Add(ward);

    internal static Charm PrismCharm(string from, string to, string sourceId) => new(0.0, new HashSet<string> { from }, from, sourceId, PrismTo: to);
    internal static Charm CounterCharm(string school, string sourceId) => new(0.0, new HashSet<string> { school }, school, sourceId, Counters: true);
    internal static Ward PrismWard(string from, string to, string sourceId) => new(0.0, new HashSet<string> { from }, from, sourceId, PrismTo: to);
    internal static Ward SpikeWard(double percent, IReadOnlyList<string>? schools, string sourceId) =>
        new(percent, SchoolSetOf(schools), SchoolKeyOf(schools), sourceId, Pierces: true);
    internal static Ward HealWard(double percent, string sourceId) => new(percent, EmptySchools, "", sourceId, ForHeals: true);
    internal static Ward AbsorbWard(int amount, string sourceId) => new(0.0, EmptySchools, "", sourceId, Absorb: amount, AbsorbLeft: amount);

    /// <summary>
    /// Uses up the blades, weaknesses, pierce charms and prisms for one cast that hits with these schools, and gives for each school the
    /// product of its (1 + percent) factors, the pierce it adds and the school the hit becomes. For a school the newest of EACH distinct
    /// matching identity counts; identical ones wait. A charm for any school counts for every school of the cast and is used up once.
    /// A prism charm works on the charms that are newer than it.
    /// </summary>
    internal IReadOnlyDictionary<string, (double Factor, double Pierce, string School)> ConsumeDamageCharms(IEnumerable<string> schools)
    {
        var numbers = new Dictionary<string, (double, double, string)>(StringComparer.Ordinal);
        var used = new SortedSet<int>();
        foreach (var school in schools.Distinct())
        {
            double factor = 1.0, pierce = 0.0;
            var met = CharmsMet(_charms, school, c => c.Changes(Stat.Damage) || c.Changes(Stat.Pierce), out string became);
            foreach (int i in met)
            {
                if (_charms[i].Stat == Stat.Damage) factor *= 1.0 + _charms[i].Percent;
                else pierce += _charms[i].Percent;
                used.Add(i);
            }
            numbers[school] = (factor, pierce, became);
        }
        foreach (int i in used.Reverse()) _charms.RemoveAt(i);
        return numbers;
    }

    /// <summary>Uses up the newest counter for a spell of this school. False = there is none.</summary>
    internal bool ConsumeCounter(string school)
    {
        int i = _charms.FindLastIndex(c => c.Counters && c.Matches(school));
        if (i >= 0) _charms.RemoveAt(i);
        return i >= 0;
    }

    /// <summary>Uses up the accuracy or healing charms for a spell of this school, newest of each identity, and gives their percents.</summary>
    internal IReadOnlyList<double> ConsumeCharms(Stat stat, string school)
    {
        var taken = new List<double>();
        foreach (int i in Matching(_charms, c => c.Changes(stat) && c.Matches(school), c => c.Identity))   // newest first, so removing is safe
        {
            taken.Add(_charms[i].Percent);
            _charms.RemoveAt(i);
        }
        return taken;
    }

    /// <summary>
    /// A hit of this school arrives, direct or a tick. It meets the holder's incoming aura, then its wards, newest first and of equal ones
    /// only the newest, then its resist. Each ward it meets is used up; an absorb keeps what is left of it. Returns the damage, not rounded.
    /// </summary>
    internal double Meet(double raw, double pierce, string school, bool overTime = false, bool pastAbsorbs = false)
    {
        school = TurnedByAura(school, incoming: true);
        var met = Meeting(_wards, school, overTime, pastAbsorbs, out string became);      // newest first, so removing is safe
        var left = new int[met.Count];
        double damage = TurnResolver.Mitigate(raw, pierce + AuraSum(Stat.Pierce, school, incoming: true), AuraSum(Stat.Damage, school, incoming: true),
            met.Count == 0 ? Array.Empty<Ward>() : met.Select(i => _wards[i]).ToArray(), ResistFor(became), left);
        for (int k = 0; k < met.Count; k++)
            if (left[k] > 0) _wards[met[k]] = _wards[met[k]] with { AbsorbLeft = left[k] };
            else _wards.RemoveAt(met[k]);
        return damage;
    }

    /// <summary>Removes charms. A helpful one adds something: a blade, or healing, accuracy or pierce, or turns a hit into another school.</summary>
    internal void RemoveCharms(DispelReach reach) => Remove(_charms, c => c.IsHelpful, reach, Unguard);

    /// <summary>Removes wards. A helpful one is a shield or an absorb.</summary>
    internal void RemoveWards(DispelReach reach) => Remove(_wards, w => w.IsHelpful, reach, Unguard);

    private static Charm? Unguard(Charm c) => c.Guard.Protected ? c with { Guard = c.Guard with { Protected = false } } : null;
    private static Ward? Unguard(Ward w) => w.Guard.Protected ? w with { Guard = w.Guard with { Protected = false } } : null;

    /// <summary>Takes the newest so many, newest first. A protected one stays and loses its protection, and it counts as one of them.</summary>
    internal IReadOnlyList<Charm> TakeCharms(bool helpful, int count) => TakeNewest(_charms, c => c.IsHelpful == helpful, count, Unguard);
    internal IReadOnlyList<Ward> TakeWards(bool helpful, int count) => TakeNewest(_wards, w => w.IsHelpful == helpful, count, Unguard);

    private static List<T> TakeNewest<T>(List<T> from, Predicate<T> which, int count, Func<T, T?> unguard) where T : struct
    {
        var taken = new List<T>();
        for (int i = from.Count - 1; i >= 0 && count > 0; i--)
        {
            if (!which(from[i])) continue;
            count--;
            if (unguard(from[i]) is { } left) from[i] = left;
            else { taken.Add(from[i]); from.RemoveAt(i); }
        }
        return taken;
    }

    internal (int Charms, int Wards) Counts => (_charms.Count, _wards.Count);

    /// <summary>Protects and cloaks what has been put on since <paramref name="before"/>, as the spell says, and notes which school's enchant made it stronger.</summary>
    internal void GuardNew((int Charms, int Wards) before, Spell spell)
    {
        bool Guards(bool helpful) => spell.Protects == (helpful ? Protection.Helpful : Protection.Harmful);
        string? By(bool boosted) => boosted ? spell.EnchantSchool : null;
        for (int i = before.Charms; i < _charms.Count; i++)
            if (_charms[i] is { PrismTo: null, Counters: false } c) _charms[i] = c with { Guard = new(Guards(c.IsHelpful), spell.Cloaks, By(spell.Enchant?.Blade > 0 && c.Percent > 0 && c.Stat == Stat.Damage)) };
        for (int i = before.Wards; i < _wards.Count; i++)
            if (_wards[i] is { PrismTo: null } w) _wards[i] = w with { Guard = new(Guards(w.IsHelpful), spell.Cloaks,
                By(!w.ForHeals && !w.Pierces && (spell.Enchant?.Trap > 0 && w.Percent > 0 || spell.Enchant?.Shield > 0 && w.IsMitigating))) };
    }

    // Taking the newest charm, ward or over-time effect of a kind, to remove it or to hand it on. Null = there is none.
    internal Charm? TakeCharm(bool helpful) => TakeLast(_charms, c => c.IsHelpful == helpful);
    internal Ward? TakeWard(bool helpful) => TakeLast(_wards, w => w.IsHelpful == helpful);

    /// <summary>Removes the newest so many of these, or as many as there are.</summary>
    internal void Take(Thing what, int count)
    {
        bool One() => what switch
        {
            Thing.HelpfulCharm => TakeCharm(true) is not null,
            Thing.HarmfulCharm => TakeCharm(false) is not null,
            Thing.AnyCharm => TakeLast(_charms, _ => true) is not null,
            Thing.HelpfulWard => TakeWard(true) is not null,
            Thing.HarmfulWard => TakeWard(false) is not null,
            Thing.AnyWard => TakeLast(_wards, _ => true) is not null,
            Thing.HealOverTime => TakeOverTime(heal: true) is not null,
            Thing.DamageOverTime => TakeOverTime(heal: false) is not null,
            Thing.HelpfulAura => _auras.RemoveAll(a => !a.Effect.IsForm && CombatantEffect.AuraHelps(a.Modifiers)) > 0,
            Thing.HarmfulAura => _auras.RemoveAll(a => !a.Effect.IsForm && !CombatantEffect.AuraHelps(a.Modifiers)) > 0,
            Thing.AnyAura => _auras.RemoveAll(a => !a.Effect.IsForm) > 0,
            Thing.StunBlock => StunBlocks > 0 && StunBlocks-- > 0,
            Thing.MinionRank => (AsMinion is not null ? this : DuelState.MinionOf(this))?.Sap() ?? false,
            _ => false,
        };
        while (count-- > 0 && One()) { }
    }

    /// <summary>Uses up the wards on heals, newest of each identity, and gives what they multiply the heal by.</summary>
    internal double MeetHeal()
    {
        double factor = 1.0;
        foreach (int i in Matching(_wards, w => w.ForHeals, w => w.Identity))      // newest first, so removing is safe
        {
            factor *= 1.0 + _wards[i].Percent;
            _wards.RemoveAt(i);
        }
        return Math.Max(0.0, factor);
    }

    /// <summary>The newest so many blades for some schools become blades for any, as new ones from this spell, with that share of their percent.
    /// With <paramref name="butFor"/> a blade that counts for that school stays as it is.</summary>
    internal void OpenBlades(int count, string sourceId, double strength = 1.0, string? butFor = null)
    {
        for (; count > 0; count--)
        {
            if (TakeLast(_charms, c => c.Changes(Stat.Damage) && c.Percent > 0 && c.Schools.Count > 0 && c.SourceId != sourceId && !(butFor is not null && c.Matches(butFor))) is not { } blade) return;
            AddCharm(strength == 1.0 ? blade.Percent : Math.Round(blade.Percent * strength, 6), null, sourceId);
        }
    }

    /// <summary>Adds rounds to the newest so many heals over time, or to the newest damage over time.</summary>
    internal void Lengthen(bool heal, int count, int rounds)
    {
        for (int i = _overTimes.Count - 1; i >= 0 && count > 0; i--)
            if (_overTimes[i].IsHeal == heal) { _overTimes[i].TicksRemaining += rounds; count--; }
    }
    internal OverTime? TakeOverTime(bool heal)
    {
        int i = _overTimes.FindLastIndex(o => o.IsHeal == heal);
        if (i < 0) return null;
        var taken = _overTimes[i];
        _overTimes.RemoveAt(i);
        return taken;
    }

    /// <summary>The newest absorb becomes a blade for this school: a share of the damage it could still take, in percent.</summary>
    internal void AbsorbToBlade(double share, string school, string sourceId)
    {
        if (TakeLast(_wards, w => w.Absorb > 0) is { } ward) AddCharm(Math.Round(ward.AbsorbLeft * share) / 100.0, new[] { school }, sourceId);
    }

    /// <summary>Swaps everything that hangs on the two.</summary>
    internal static void SwapHanging(Combatant a, Combatant b)
    {
        static void Swap<T>(List<T> x, List<T> y)
        {
            var kept = x.ToArray();
            x.Clear();
            x.AddRange(y);
            y.Clear();
            y.AddRange(kept);
        }
        Swap(a._charms, b._charms);
        Swap(a._wards, b._wards);
        Swap(a._overTimes, b._overTimes);
    }

    /// <summary>The two change the newest so many charms, wards or over-time effects of a kind. Nothing is protected from it.</summary>
    internal static void Swap(Thing what, int count, Combatant a, Combatant b)
    {
        static List<T> Out<T>(List<T> from, Predicate<T> which, int count)
        {
            var taken = new List<T>();
            for (int i = from.Count - 1; i >= 0 && taken.Count < count; i--)
                if (which(from[i])) { taken.Insert(0, from[i]); from.RemoveAt(i); }
            return taken;
        }
        void Both<T>(List<T> x, List<T> y, Predicate<T> which)
        {
            var mine = Out(x, which, count);
            x.AddRange(Out(y, which, count));
            y.AddRange(mine);
        }
        switch (what)
        {
            case Thing.HelpfulCharm or Thing.HarmfulCharm: Both(a._charms, b._charms, c => c.IsHelpful == (what == Thing.HelpfulCharm)); break;
            case Thing.HelpfulWard or Thing.HarmfulWard: Both(a._wards, b._wards, w => w.IsHelpful == (what == Thing.HelpfulWard)); break;
            case Thing.HealOverTime or Thing.DamageOverTime: Both(a._overTimes, b._overTimes, o => o.IsHeal == (what == Thing.HealOverTime)); break;
            default: throw new NotSupportedException($"'{what}' cannot be swapped.");
        }
    }

    private static T? TakeLast<T>(List<T> from, Predicate<T> which) where T : struct
    {
        int i = from.FindLastIndex(which);
        if (i < 0) return null;
        var taken = from[i];
        from.RemoveAt(i);
        return taken;
    }

    internal void AddOverTime(OverTime effect) => _overTimes.Add(effect);

    /// <summary>Takes rounds off every damage over time that ticks. One that waits for its last round is left alone.</summary>
    internal void ShortenOverTimes(int rounds)
    {
        foreach (var o in _overTimes)
            if (!o.IsHeal && !o.AtEnd) o.TicksRemaining -= rounds;
        PruneFinishedOverTimes();
    }

    private static void Remove<T>(List<T> from, Predicate<T> helpful, DispelReach reach, Func<T, T?> unguard) where T : struct =>
        TakeNewest(from, reach == DispelReach.All ? _ => true : helpful, reach == DispelReach.Newest ? 1 : int.MaxValue, unguard);

    // --- Over-time and auras ---

    internal void AddOverTime(double perTick, int ticks, bool isHeal, string schoolId = "", double casterPierce = 0.0,
        Combatant? caster = null, bool atEnd = false)
    {
        if (ticks <= 0) return;
        _overTimes.Add(new OverTime
        {
            PerTick = perTick,
            TicksRemaining = ticks,
            IsHeal = isHeal,
            SchoolId = schoolId,
            CasterPierce = casterPierce,
            Caster = caster,
            AtEnd = atEnd,
        });
    }

    /// <summary>Applies a new aura to the holder. W2: ONE aura at a time — a new aura REPLACES the current one. <paramref name="pipsSeen"/>: the pips of
    /// this round it counts as already gained under it, for one that makes some come double.</summary>
    internal void AddAura(AuraEffect effect, int pipsSeen = 0)
    {
        if (effect.Rounds <= 0) return;
        _auras.RemoveAll(a => a.Effect.IsForm == effect.IsForm);
        _auras.Add(new Aura { Effect = effect, RoundsRemaining = effect.Rounds, PipsSeen = effect.DoublePipEvery > 0 ? pipsSeen : 0 });
    }

    /// <summary>The step of the aura (<see cref="AuraEffect.Step"/>). 0 without one.</summary>
    internal int AuraStep => _auras.Find(a => !a.Effect.IsForm)?.Effect.Step ?? 0;

    /// <summary>Counts a pip of the round under each aura that makes some come double, and gives how many come on top of it.</summary>
    internal int MorePipsNow()
    {
        int more = 0;
        foreach (var a in _auras)
            if (a.Effect.DoublePipEvery > 0 && ++a.PipsSeen % a.Effect.DoublePipEvery == 0) more++;
        return more;
    }

    /// <summary>The pips that the aura gives for a spell of the other side that lands here: how many, and of which kind.</summary>
    internal (int Pips, bool Power) PipsFrom(Spell spell)
    {
        int count = 0;
        bool power = false;
        if (!spell.WasX)
            foreach (var a in _auras)
                if (a.Effect.PipFromRank > 0 && spell.Rank >= a.Effect.PipFromRank) (count, power) = (count + 1, a.Effect.PowerFromRank);
        return (count, power);
    }

    /// <summary>The school a hit of this school becomes by the holder's aura: one it makes, or one it takes.</summary>
    public string TurnedByAura(string school, bool incoming)
    {
        foreach (var a in _auras)
            foreach (var m in a.Modifiers)
                if (m.Applies(Stat.Turn, incoming, school)) return m.To!;
        return school;
    }

    /// <summary>What the holder's aura adds to one of its numbers, 0 without one. For incoming damage <paramref name="school"/> is the
    /// school of the damage and a negative sum takes damage away; for everything else it is the school of the spell.</summary>
    internal double AuraSum(Stat stat, string school, bool incoming = false)
    {
        double sum = 0.0;
        foreach (var a in _auras)
            foreach (var m in a.Modifiers)
                if (m.Applies(stat, incoming, school)) sum += m.Percent;
        if (Shape is { } shape)
            foreach (var m in shape.Kind.Modifiers)
                if (m.Applies(stat, incoming, school)) sum += m.Percent;
        return sum;
    }

    /// <summary>Enumerates the live over-time effects (for the engine's per-turn tick phase).</summary>
    internal IReadOnlyList<OverTime> OverTimes => _overTimes;

    /// <summary>End-of-round upkeep: decrement aura and form durations and expire finished ones; then a taunt or pacify, and a shape, for
    /// which the round they began in does not count.
    /// Over-time durations are decremented by the engine as it ticks them. Returns what expired.</summary>
    internal (bool Aura, bool Form, ShapeKind? Shape) EndRound()
    {
        bool aura = false, form = false;
        for (int i = _auras.Count - 1; i >= 0; i--)
        {
            _auras[i].RoundsRemaining--;
            if (_auras[i].RoundsRemaining > 0) continue;
            if (_auras[i].Effect.IsForm) form = true;
            else aura = true;
            _auras.RemoveAt(i);
        }
        if (Threat != 0 && !_newThreat) Threat -= Math.Sign(Threat);
        _newThreat = false;
        ShapeKind? was = null;
        if (Shape is { IsNew: true }) Shape.IsNew = false;
        else if (Shape is not null && --Shape.RoundsLeft == 0)
        {
            was = Shape.Kind;
            EndShape();
        }
        return (aura, form, was);
    }

    /// <summary>Removes over-time effects that have no ticks left (called after the tick phase).</summary>
    internal void PruneFinishedOverTimes() => _overTimes.RemoveAll(o => o.TicksRemaining <= 0);
}
