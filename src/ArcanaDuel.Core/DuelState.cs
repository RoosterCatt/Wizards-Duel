namespace ArcanaDuel.Core;

/// <summary>
/// The live state of a duel between two teams. Teams are lists from day one so the
/// same engine covers 1v1 … NvM and uneven configs without a rewrite (pillar:
/// extensible team architecture — never hardcode a side size).
/// </summary>
public sealed class DuelState
{
    /// <summary>The places a side has in the circle as a rule. A minion needs a free one.</summary>
    public const int Places = 4;

    private readonly List<Combatant> _a, _b;
    private readonly int _placesA, _placesB;

    /// <summary>The places of this side: four, or as many as it started with when that is more (8 against 8: no room for minions).</summary>
    public int PlacesOf(int team) => team == 0 ? _placesA : _placesB;

    /// <summary>Who stands on each side now, by place. Minions come and go.</summary>
    public IReadOnlyList<Combatant> TeamA => _a;
    public IReadOnlyList<Combatant> TeamB => _b;

    public DuelState(IReadOnlyList<Combatant> teamA, IReadOnlyList<Combatant> teamB)
    {
        if (teamA is null || teamA.Count == 0)
            throw new ArgumentException("Team A must have at least one combatant.", nameof(teamA));
        if (teamB is null || teamB.Count == 0)
            throw new ArgumentException("Team B must have at least one combatant.", nameof(teamB));
        _a = teamA.ToList();
        _b = teamB.ToList();
        (_placesA, _placesB) = (Math.Max(Places, _a.Count), Math.Max(Places, _b.Count));
        foreach (var team in new[] { _a, _b })
            for (int i = 0; i < team.Count; i++) team[i].Place = i;
    }

    /// <summary>4 against 8 (boss-4v8.md): the side that is two teams of four, places 0 to 3 and 4 to 7, or null. The teams take turns:
    /// the first casts in odd rounds, the second in even ones, while the other side casts every round. Pips come only in odd rounds. A spell
    /// on all enemies cast at this side reaches only the team of the enemy picked; a spell of this side on all allies only its own team.</summary>
    public int? SplitTeam { get; init; }

    /// <summary>The wizards a team of a split side has.</summary>
    public const int SplitSize = 4;

    /// <summary>The round being played, set by the engine.</summary>
    public int Round { get; internal set; }

    /// <summary>Fast PvP (Wizard101's Quick Match tournaments, docs/w101-reference/mechanics.md section 22): every attack has 20% more pierce,
    /// and damage grows by 10% each round, at most 200%. Healing stays as it is.</summary>
    public bool FastPvP { get; init; }

    /// <summary>Pierce every attack has in Fast PvP.</summary>
    public const double FastPierce = 0.20;
    /// <summary>What damage grows by each round in Fast PvP, and the most it grows to.</summary>
    public const double FastStep = 0.10, FastMost = 2.00;

    /// <summary>The damage boost of Fast PvP in a round: 10% in round 1, 20% in round 2, ... 200% from round 20 on.</summary>
    public static double FastBoostAt(int round) => Math.Min(FastMost, FastStep * Math.Max(0, round));

    /// <summary>Monster Lanes: from this round on damage grows by <see cref="GrowStep"/> each round, so a small duel comes to its end. null = never, as in every other duel.</summary>
    public int? GrowsFrom { get; init; }
    public const double GrowStep = 0.25;

    /// <summary>The damage boost of Fast PvP now (or of <see cref="GrowsFrom"/>), 0 when neither is played.</summary>
    public double FastBoost => FastPvP ? FastBoostAt(Round) : GrowsFrom is { } from ? GrowStep * Math.Max(0, Round - from + 1) : 0.0;

    /// <summary>The team (0 or 1) of a split side this one is in, or null.</summary>
    public int? GroupOf(Combatant c) =>
        SplitTeam is { } side && IsThere(c) && ReferenceEquals(Standing(c), side == 0 ? _a : _b) ? SlotOf(c.Place) / SplitSize : null;

    /// <summary>The team of the split side that casts this round, or null.</summary>
    public int? ActingGroup => SplitTeam is null ? null : Round % 2 == 1 ? 0 : 1;

    /// <summary>True for one of the team of a split side that does not cast this round.</summary>
    public bool IsResting(Combatant c) => GroupOf(c) is { } g && Round > 0 && g != ActingGroup;

    /// <summary>Whether this round brings pips: always, and on a split side only in odd rounds.</summary>
    public bool IsPipRound => SplitTeam is null || Round % 2 == 1;

    /// <summary>The order of the turns. The engine makes it, anew when a minion comes or goes.</summary>
    public IReadOnlyList<Combatant> TurnOrder { get; internal set; } = Array.Empty<Combatant>();

    internal int StartingTeam { get; set; }

    /// <summary>The global spell in force, or null.</summary>
    public GlobalInForce? Global { get; internal set; }

    /// <summary>Set by the engine when the duel starts.</summary>
    public DuelFormat Format { get; internal set; }

    /// <summary>What the global in force adds to a wizard's numbers, for a spell of this school.</summary>
    internal double GlobalSum(Stat stat, string school, bool incoming = false)
    {
        double sum = 0.0;
        if (Global is { } g)
            foreach (var m in g.Modifiers)
                if (m.Applies(stat, incoming, school)) sum += m.Percent;
        return sum;
    }

    /// <summary>Stun blocks a stunned wizard gets: one, and in PvP as many as it has opponents (official note, May 2011).</summary>
    internal int BlocksPerStun(Combatant stunned) =>
        Format != DuelFormat.PvPAlternating ? 1
            : TeamA.Contains(stunned) ? Wizards(TeamB) : TeamB.Contains(stunned) ? Wizards(TeamA) : 1;

    private static int Wizards(IReadOnlyList<Combatant> team) => team.Count(c => c.AsMinion is null);

    /// <summary>The power a wizard stores each round: its archmastery against the best of the other side, at most 1, and in PvP only as much
    /// of that as its main deck is full.</summary>
    public double PowerPerRound(Combatant wizard)
    {
        if (wizard.Archmastery <= 0) return 0.0;
        double best = (TeamA.Contains(wizard) ? TeamB : TeamA).Max(c => c.Archmastery);
        double share = best <= 0 ? 1.0 : Math.Min(1.0, wizard.Archmastery / best);
        return Format == DuelFormat.PvPAlternating ? share * wizard.DeckFullness : share;
    }

    /// <summary>How fast this wizard's shadow gauge fills, 1 = as fast as ever: its shadow rating against the best one among the wizards of the other side. Nobody
    /// published numbers, so the formula is OURS (mechanics.md section 24). Equal ratings give exactly 1.</summary>
    public double ShadowSpeed(Combatant wizard)
    {
        double own = wizard.ShadowRating + ShadowBase;
        double best = (TeamA.Contains(wizard) ? TeamB : TeamA).Where(c => c.AsMinion is null).Max(c => c.ShadowRating) + ShadowBase;
        return 2.0 * own / (own + best);
    }

    /// <summary>What everybody has beside the rating, so that a first few points do not decide it: the rating of level 90.</summary>
    private const double ShadowBase = 45.0;

    /// <summary>A team is wiped when every one of its wizards is defeated. Minions do not count.</summary>
    public bool IsTeamWiped(IReadOnlyList<Combatant> team) => team.All(c => c.IsDefeated || c.AsMinion is not null);

    public bool IsOver => IsTeamWiped(TeamA) || IsTeamWiped(TeamB);

    /// <summary>
    /// The winning team, or null while the duel is live. If both teams are wiped
    /// simultaneously (possible once DoT/reflect exist), Team A is treated as not winning.
    /// </summary>
    public IReadOnlyList<Combatant>? Winner
    {
        get
        {
            var aWiped = IsTeamWiped(TeamA);
            var bWiped = IsTeamWiped(TeamB);
            if (bWiped && !aWiped) return TeamA;
            if (aWiped && !bWiped) return TeamB;
            return null;
        }
    }

    /// <summary>What happened inside a cast and is told right after it.</summary>
    internal List<DuelEvent> News { get; } = new();

    /// <summary>A beguiled wizard, while its spell works for the other side.</summary>
    internal Combatant? Turncoat { get; set; }

    /// <summary>The teammate that takes a part of what hits this one, and how much of it.</summary>
    internal (Combatant Who, double Share)? InTheWayOf(Combatant hit)
    {
        foreach (var c in AlliesOf(hit))
            if (!ReferenceEquals(c, hit) && !c.IsDefeated && c.AuraSum(Stat.Intercept, "") is > 0.0 and var share) return (c, Math.Min(1.0, share));
        return null;
    }

    /// <summary>The team <paramref name="combatant"/> fights for: the one it stands in, or the borrower's for a borrowed minion.</summary>
    public IReadOnlyList<Combatant> TeamOf(Combatant combatant)
    {
        if (combatant.AsMinion?.Borrower is { } borrower) return TeamOf(borrower);
        if (ReferenceEquals(combatant, Turncoat)) return TeamA.Contains(combatant) ? TeamB : TeamA;
        if (TeamA.Contains(combatant)) return TeamA;
        if (TeamB.Contains(combatant)) return TeamB;
        throw new ArgumentException("Combatant is not part of this duel.", nameof(combatant));
    }

    /// <summary>Everybody who fights on the side of <paramref name="actor"/> and has begun to, defeated wizards and itself included.</summary>
    public IReadOnlyList<Combatant> AlliesOf(Combatant actor) => DownIsOut ? Fighting(TeamOf(actor)).Where(c => !c.IsDefeated).ToArray() : Fighting(TeamOf(actor));

    /// <summary>Monster Lanes: whoever is beaten stays beaten (user 2026-12-29: "that spot is locked"): no heal of a teammate finds them. false = as in every other duel.</summary>
    public bool DownIsOut { get; init; }

    /// <summary>Everybody on the other side who can be hit: not whoever stands behind guards that are up (<see cref="Combatant.BehindGuards"/>).</summary>
    public IReadOnlyList<Combatant> EnemiesOf(Combatant actor)
    {
        var up = Fighting(ReferenceEquals(TeamOf(actor), TeamA) ? TeamB : TeamA).Where(c => !c.IsDefeated).ToArray();
        return up.Any(c => c.BehindGuards) && up.Any(c => !c.BehindGuards) ? up.Where(c => !c.BehindGuards).ToArray() : up;
    }

    /// <summary>Those of them a creature or a computer wizard would go for: whoever taunts, else all but the pacified, else all.</summary>
    public static IReadOnlyList<Combatant> Heeding(IReadOnlyList<Combatant> enemies)
    {
        if (enemies.All(e => e.Threat == 0)) return enemies;
        var loud = enemies.Where(e => e.Threat > 0).ToArray();
        if (loud.Length > 0) return loud;
        var others = enemies.Where(e => e.Threat == 0).ToArray();
        return others.Length > 0 ? others : enemies;
    }

    /// <summary>What a computer wizard goes for when the enemy wizards it was handed are ALL pacified (<see cref="Combatant.Threat"/> &lt; 0)
    /// and none taunts: their living minions instead, so it attacks a standing minion rather than a wizard it was told to leave alone (U16).
    /// The two wizard AIs filter minions out of their enemy list, so without this a pacify with a living minion still falls through to the
    /// pacified wizard. With nobody pacified (or a taunter or a non-pacified wizard present) the wizards are returned unchanged and minions
    /// stay ignored, so normal targeting is untouched.</summary>
    public IReadOnlyList<Combatant> PacifyRedirected(Combatant actor, IReadOnlyList<Combatant> enemyWizards)
    {
        if (enemyWizards.Count == 0 || enemyWizards.Any(e => e.Threat >= 0)) return enemyWizards;
        var minions = EnemiesOf(actor).Where(c => c.AsMinion is not null).ToArray();
        return minions.Length > 0 ? minions : enemyWizards;
    }

    private Combatant[] Fighting(IReadOnlyList<Combatant> team) =>
        TeamA.Concat(TeamB).Where(c => ReferenceEquals(TeamOf(c), team) && c.AsMinion is not { Arriving: true }).ToArray();

    // --- minions ---

    /// <summary>The most minions a Myth wizard has at a time on the free places of its side (user, 0.8.4.1 item 8, BB): by the school the wizard
    /// is, whatever school the minion is. Every other wizard has one.</summary>
    public const int MythMinions = 3;

    /// <summary>The Sandbox rule for full sides (0.8.4.1 item 8a, BC): every wizard has one more place just behind it, its pet place, for a
    /// minion. Then a wizard's minion goes there, and a Myth wizard has it beside its three on the free places of the circle.</summary>
    public bool PetPlaces { get; init; }

    /// <summary>The sides (0, 1) a person plays on, from the plan of the duel, so it is the same on every computer. The minions of such a side, a computer
    /// teammate's too, heal and shield whoever is hurt most (<see cref="MinionPart"/>, user 2026-12-22). None = every minion looks at itself and its wizard only.</summary>
    public IReadOnlyList<int> PeopleTeams { get; init; } = Array.Empty<int>();

    /// <summary>True for whoever stands on a side with a person.</summary>
    internal bool IsPeoples(Combatant c) => PeopleTeams.Contains(ReferenceEquals(Standing(c), _a) ? 0 : 1);

    /// <summary>The pet place of the wizard on this place: below 0, so it is never one of the places of the circle.</summary>
    public static int PetPlace(int wizardPlace) => -1 - wizardPlace;

    /// <summary>True for a pet place.</summary>
    public static bool IsPetPlace(int place) => place < 0;

    /// <summary>The place of the circle this one belongs to: itself, or for a pet place the place of its wizard.</summary>
    public static int SlotOf(int place) => place >= 0 ? place : -1 - place;

    /// <summary>The order of the places of a side: the places of the circle, each with the pet place behind it right after it.</summary>
    public static int OrderOf(Combatant c) => c.Place >= 0 ? 2 * c.Place : 2 * SlotOf(c.Place) + 1;

    /// <summary>How many minions this wizard may have on the free places of the circle at a time. A character of the card file (an enemy, a boss, a creature,
    /// <see cref="Combatant.IsCharacter"/>) has one at most, a Myth one too (user, GN).</summary>
    public static int MostMinions(Combatant wizard) => wizard.OwnSchoolId == "myth" && !wizard.IsCharacter ? MythMinions : 1;

    private static bool Usable(Combatant minion) => minion is { IsDefeated: false, AsMinion: { Arriving: false, Borrower: null } };

    /// <summary>The minion this wizard can use a card on now, or null: the newest one that can be.</summary>
    public static Combatant? MinionOf(Combatant wizard) => wizard.Minions.LastOrDefault(Usable);

    /// <summary>Every minion this wizard can use a card on now, the oldest first.</summary>
    public static IEnumerable<Combatant> MinionsOf(Combatant wizard) => wizard.Minions.Where(Usable);

    /// <summary>The own minion a card on <see cref="TargetMode.OwnMinion"/> finds: the one chosen when it can be used, else the newest.</summary>
    public static Combatant? OwnMinion(Combatant wizard, Combatant? chosen) =>
        chosen is not null && wizard.Minions.Contains(chosen) && Usable(chosen) ? chosen : MinionOf(wizard);

    /// <summary>Where a new minion of this wizard would stand, or null when there is no place for it. Its pet place first (with
    /// <see cref="PetPlaces"/>), then a free place of the circle while it has fewer there than it may (none for a wizard with a pet place
    /// who is not Myth), else the place of its oldest minion, which leaves for it.</summary>
    public int? PlaceFor(Combatant wizard) => RoomFor(wizard, null)?.Place;

    /// <summary>True when a new minion of this wizard would send one of its own away.</summary>
    public bool WouldReplace(Combatant wizard) => RoomFor(wizard, null)?.Replaces is not null;

    /// <summary>The place for a new minion and the own one that leaves for it, if any. <paramref name="upgrading"/>: the minion a stronger one
    /// comes instead of, while it is still there.</summary>
    internal (int Place, Combatant? Replaces)? RoomFor(Combatant wizard, Combatant? upgrading)
    {
        var mine = wizard.Minions;
        if (upgrading is not null && mine.Contains(upgrading)) return (upgrading.Place, upgrading);
        if (PetPlaces && wizard.AsMinion is null && mine.All(m => m.Place != PetPlace(wizard.Place))) return (PetPlace(wizard.Place), null);
        int most = PetPlaces && MostMinions(wizard) == 1 ? 0 : MostMinions(wizard);
        if (mine.Count(m => !IsPetPlace(m.Place)) < most)
        {
            var team = Standing(wizard);
            int places = ReferenceEquals(team, _a) ? _placesA : _placesB;
            for (int i = 0; i < places; i++)
                if (team.All(c => c.Place != i)) return (i, null);
        }
        return mine.Count > 0 ? (mine[0].Place, mine[0]) : null;
    }

    /// <summary>False for a card that needs a free place or a minion and there is none.</summary>
    public bool IsUsable(Combatant wizard, Spell spell) =>
        spell.OnlySummons ? PlaceFor(wizard) is not null
            : spell.Mode switch
            {
                TargetMode.OwnMinion => MinionOf(wizard) is not null,
                TargetMode.EnemyMinion => EnemiesOf(wizard).Any(c => c.AsMinion is not null),
                TargetMode.OtherAlly => AlliesOf(wizard).Any(c => !ReferenceEquals(c, wizard) && !c.IsDefeated),
                _ => true,
            };

    private List<Combatant> Standing(Combatant c) => _a.Contains(c) ? _a : _b;

    internal bool IsThere(Combatant c) => _a.Contains(c) || _b.Contains(c);

    /// <summary>Minions that were called and come when the cast is over. <c>Upgrading</c>: the own minion a stronger one comes instead of.</summary>
    internal List<(Combatant Owner, MinionKind Kind, Combatant? Upgrading)> Called { get; } = new();

    internal void Leave(Combatant minion)
    {
        Standing(minion).Remove(minion);
        minion.AsMinion!.Owner.Lost(minion);
    }

    /// <summary>A wizard or creature comes into the running duel, on this place. A minion that stands there steps to a free place; with none it leaves, and is given back. [ours]</summary>
    internal Combatant? Join(Combatant who, int team, int place)
    {
        var (side, places) = team == 0 ? (_a, _placesA) : (_b, _placesB);
        void Insert(Combatant c)
        {
            int at = side.FindIndex(o => OrderOf(o) > OrderOf(c));
            side.Insert(at < 0 ? side.Count : at, c);
        }
        Combatant? gone = null;
        if (side.FirstOrDefault(c => c.Place == place) is { } there)
        {
            if (there.AsMinion is null) throw new InvalidOperationException("Somebody stands on that place.");
            side.Remove(there);
            int free = Enumerable.Range(0, places).FirstOrDefault(i => i != place && side.All(c => c.Place != i), -1);
            if (free >= 0) { there.Place = free; Insert(there); }
            else
            {
                there.AsMinion.Owner.Lost(there);
                gone = there;
            }
        }
        who.Place = place;
        Insert(who);
        return gone;
    }

    internal Combatant Enter(Combatant owner, MinionKind kind, int place)
    {
        var minion = new Combatant(kind.Name, kind.SchoolId, kind.HealthAt(owner.Level), MinionKind.StartingPips) { Level = owner.Level, Place = place };
        minion.AsMinion = new MinionPart(kind, owner, minion.MaxHealth);
        owner.Gained(minion);
        var team = Standing(owner);
        int at = team.FindIndex(c => OrderOf(c) > OrderOf(minion));
        team.Insert(at < 0 ? team.Count : at, minion);
        return minion;
    }

    /// <summary>Who a spell with this target mode lands on right now. <paramref name="chosen"/> counts for the single-target modes only.
    /// Empty when the chosen one cannot be hit. <paramref name="picked"/>: all of them where several may be chosen; in the order of their places,
    /// whatever the order they were picked in.</summary>
    public IReadOnlyList<Combatant> TargetsOf(Combatant actor, TargetMode mode, Combatant? chosen, IReadOnlyList<Combatant>? picked = null)
    {
        switch (mode)
        {
            case TargetMode.SelectedEnemies:
                return EnemiesOf(actor).Where(e => picked is { Count: > 0 } ? picked.Contains(e) : e == chosen).ToArray();

            case TargetMode.SelectedAllies:
                return AlliesOf(actor).Where(a => picked is { Count: > 0 } ? picked.Contains(a) : a == (chosen ?? actor)).ToArray();
            case TargetMode.AllEnemies:
            {
                var all = EnemiesOf(actor);
                if (all.FirstOrDefault(e => GroupOf(e) is not null) is null) return all;
                // A split side: the team of the enemy picked. None picked (a computer that did not say): the team with more standing, the first on a tie (OURS).
                int group = chosen is not null && all.Contains(chosen) && GroupOf(chosen) is { } g ? g
                    : all.Count(e => GroupOf(e) == 1) > all.Count(e => GroupOf(e) == 0) ? 1 : 0;
                return all.Where(e => GroupOf(e) is not { } eg || eg == group).ToArray();
            }

            case TargetMode.AllAllies:
                // Defeated allies included: they are still in the circle and can be healed back. On a split side only the own team.
                return GroupOf(actor) is { } own ? AlliesOf(actor).Where(a => GroupOf(a) is not { } ag || ag == own).ToArray() : AlliesOf(actor);

            case TargetMode.SingleEnemy:
            {
                // W2 (Coordinator correction 2026-12-03): a single-target cast is NEVER switched to
                // another enemy. If the chosen target is gone or was never a valid living enemy, the
                // cast resolves to NO targets (the engine turns it into a PASS and KEEPS the pips,
                // since CastAt is never reached). Two cases, both land here:
                //   (a) a target valid at pick time that died before resolve (PvE plan-then-resolve);
                //   (b) a controller that picked a null / defeated / non-enemy target.
                // Keeping the pips is the user's ruling (Q26, 2026-12-03).
                var t = chosen;
                return t is not null && !t.IsDefeated && EnemiesOf(actor).Contains(t)
                    ? new[] { t }
                    : Array.Empty<Combatant>();
            }

            case TargetMode.SelfOrAlly:
            {
                // No target named means the caster. A named ally is never swapped, even when defeated.
                var t = chosen ?? actor;
                return AlliesOf(actor).Contains(t) ? new[] { t } : Array.Empty<Combatant>();
            }

            case TargetMode.OtherAlly:
                return chosen is not null && !ReferenceEquals(chosen, actor) && AlliesOf(actor).Contains(chosen) ? new[] { chosen } : Array.Empty<Combatant>();

            case TargetMode.EnemyMinion:
                return chosen is { AsMinion: not null } && EnemiesOf(actor).Contains(chosen) ? new[] { chosen } : Array.Empty<Combatant>();

            case TargetMode.OwnMinion:
                return OwnMinion(actor, chosen) is { } mine ? new[] { mine } : Array.Empty<Combatant>();

            case TargetMode.Self:
                return new[] { actor };

            default:
                return Array.Empty<Combatant>();
        }
    }
}
