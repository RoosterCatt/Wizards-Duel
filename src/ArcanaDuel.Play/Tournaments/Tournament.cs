using System.Text.Json.Serialization;
using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play;

/// <summary>What makes a lobby play a tournament. The kind of match, the level and how the computer wizards play are the lobby's own.</summary>
/// <param name="Lives">1 or 3. Each life is a wizard: one that loses a duel is out, and the next one takes over. Nobody is out before the last.</param>
/// <param name="RandomWizards">Nobody picks: everybody gets a new random wizard with a random deck for every duel.</param>
public sealed record TournamentRules(int Lives = 1, bool RandomWizards = false)
{
    public const int ManyLives = 3;

    /// <summary>Everybody builds one deck out of packs (user, 2026-12-05, item 1); null = their own decks. The deck is used for every life.</summary>
    public DraftRules? Draft { get; init; }

    /// <summary>People per team in a team tournament (U14/GI-GL); 1 = a solo tournament (today's shape). 1 to 4.</summary>
    public int TeamSize { get; init; } = 1;

    [JsonIgnore] public bool IsSane => Lives is 1 or ManyLives && TeamSize is >= 1 and <= 4 && (Draft is null || Draft.IsSane && !RandomWizards);
}

/// <summary>A wizard somebody enters with. Without a school both are drawn when the tournament starts; without a deck it is a ready-made one.</summary>
public sealed record WizardChoice(string? School, Deck? Deck = null)
{
    /// <summary>In a draft where people pick their packs: the kinds this person picked, one for each pack.</summary>
    public IReadOnlyList<PackKind>? Packs { get; init; }
}

/// <summary>Somebody in a tournament: a person (the id they have in the lobby) or a computer (a negative id).</summary>
/// <param name="Schools">The schools of their wizards, in the order they fight. With random wizards this is empty.</param>
/// <param name="Place">1 for the winner; null while they are still in.</param>
public sealed record Entrant(int Id, string Name, IReadOnlyList<string> Schools, int Lives, int Won, int Lost, int? Place)
{
    /// <summary>In a team tournament (U14/GI-GL): the members of this team, in seating order; null for a solo entrant (team size 1),
    /// which keeps today's shape. <see cref="Id"/> is then the team's own id and <see cref="Schools"/> is empty.</summary>
    public IReadOnlyList<TeamMember>? Members { get; init; }

    [JsonIgnore] public bool IsPerson => Id >= 0;
    [JsonIgnore] public int LivesLeft => Lives - Lost;
    /// <summary>Fights on in the next round.</summary>
    [JsonIgnore] public bool IsIn => Place is null && LivesLeft > 0;
}

/// <summary>One member of a team in a team tournament. <paramref name="Id"/> is the person's lobby id, or a negative id for a computer.</summary>
/// <param name="Schools">The schools of this member's wizards, in the order they fight (one per life). Empty with random wizards.</param>
public sealed record TeamMember(int Id, string Name, IReadOnlyList<string> Schools)
{
    [JsonIgnore] public bool IsPerson => Id >= 0;
}

/// <summary>One duel of a round. <paramref name="B"/> is null for somebody who has nobody to fight this round.</summary>
/// <param name="Winner">The id of the entrant who won; null while it is fought.</param>
public sealed record TournamentMatch(int Id, int Round, int A, int? B, string? SchoolA, string? SchoolB, int? Winner)
{
    public bool Has(int entrant) => A == entrant || B == entrant;
}

/// <summary>How a tournament stands. A copy: it does not change.</summary>
/// <param name="Id">Tells one tournament of a lobby from the next.</param>
public sealed record TournamentState(int Id, TournamentRules Rules, int Round, IReadOnlyList<Entrant> Entrants, IReadOnlyList<TournamentMatch> Matches)
{
    /// <summary>The winner, once there is one.</summary>
    [JsonIgnore] public Entrant? Champion => Entrants.FirstOrDefault(e => e.Place == 1);
    [JsonIgnore] public bool IsOver => Entrants.All(e => e.Place is not null);
    [JsonIgnore] public bool RoundIsOver => Matches.All(m => m.Winner is not null);
    public Entrant? Find(int? id) => Entrants.FirstOrDefault(e => e.Id == id);
    public TournamentMatch? MatchOf(int entrant) => Matches.LastOrDefault(m => m.Round == Round && m.Has(entrant));
}

/// <summary>
/// A tournament, kept by one computer. Every round each entrant who is still in has one duel, one against one; the loser loses a life. Whoever
/// has no life left is out, and the last one in wins. With one life that is a knockout. It knows nothing about screens or networks: the owner
/// starts the duels it gives out and reports how they ended.
/// </summary>
public sealed class Tournament
{
    public const int MaxEntrants = 32;

    /// <summary>A duel to be fought. The people in it are the plan's.</summary>
    public sealed record Duel(int Match, DuelPlan Plan);

    private readonly ContentPack _pack;
    private readonly DuelFormat _format;
    private readonly int _level;
    private readonly Difficulty _difficulty;
    private readonly IReadOnlyList<Deck> _homeMade;
    private readonly Random _dice;
    private readonly Dictionary<int, WizardChoice[]> _wizards = new();      // whole, with the decks: only the owner knows those

    public TournamentState State { get; private set; }

    /// <param name="people">Id, username and wizards of each person. The wizards are not looked at with random wizards.</param>
    /// <param name="size">How many entrants there are; computers fill the places nobody took.</param>
    /// <param name="homeMade">Decks that random wizards draw from besides the ready-made ones.</param>
    /// <summary>Seconds a person has to choose in its duels; 0 = no limit.</summary>
    public int TurnSeconds { get; init; }

    /// <summary>The sandbox's wizard stats of its duels, null = none.</summary>
    public WizardStats? Stats { get; init; }

    /// <summary>Every duel is Fast PvP.</summary>
    public bool FastPvP { get; init; }

    /// <summary>Every wizard has a pet place for a minion (0.8.4.1 item 8a).</summary>
    public bool PetPlaces { get; init; }

    /// <summary>The gear file of its duels, for a lobby with guests; null = nobody wears gear.</summary>
    internal Net.HostGear? GearFile { get; set; }

    // [task 6.4] What everybody wears, as it was when the tournament began (WearGear). null = nobody wears any.
    private (ContentPack Pack, ContentPack RunPack, bool Computers, int BestFound, IReadOnlyDictionary<int, IReadOnlyList<GearSet>> Sets)? _gear;

    /// <summary>The pack its duels are played with.</summary>
    internal ContentPack Pack => _gear?.Pack ?? _pack;

    /// <summary>Gives everybody the gear they keep to the end: people (by the id they have in the lobby) that of their sets, computer wizards that of
    /// <see cref="DuelSetup.ComputerGear"/> when the rules say so. Before the first round. Gives whether anybody wears any.</summary>
    internal bool WearGear(GameRules rules, ContentPack runPack, int bestFound, IReadOnlyDictionary<int, IReadOnlyList<GearSet>> sets)
    {
        ArgumentNullException.ThrowIfNull(rules);
        if (!rules.Gear) return false;
        _gear = (GearSets.PackFor(_pack, runPack), runPack, rules.ComputerGear && bestFound > 0, bestFound, sets);
        // With random wizards the schools are not known yet: whatever any school would wear counts.
        bool any = State.Entrants.SelectMany(MembersOf).Any(m => (State.Rules.RandomWizards ? DuelSetup.Schools : _wizards[m.Id].Select(w => w.School!)).Any(s => GearOf(m.Id, m.IsPerson, s, 0) is not null));
        if (!any) _gear = null;
        return any;
    }

    /// <summary>What somebody wears with a wizard of this school in this life. A computer's comes from the tournament's seed, so it is the same in every round.</summary>
    private IReadOnlyList<string>? GearOf(int id, bool person, string school, int life) => _gear is not { } g ? null
        : person ? g.Sets.TryGetValue(id, out var sets) ? DuelSetup.PersonGear(g.Pack, sets, school, _level) : null
        : g.Computers ? DuelSetup.ComputerWears(g.Pack, g.RunPack, school, _level, g.BestFound, Roguelike.RunSeeds.For(State.Id, life, id, "computer-gear")) : null;

    public Tournament(ContentPack pack, TournamentRules rules, DuelFormat format, int level, Difficulty difficulty,
        IReadOnlyList<(int Id, string Name, IReadOnlyList<WizardChoice> Wizards)> people, int size, int seed, IReadOnlyList<Deck>? homeMade = null)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(people);
        if (!rules.IsSane) throw new ArgumentException("A tournament has 1 or 3 lives.", nameof(rules));
        if (size is < 2 or > MaxEntrants || people.Count > size) throw new ArgumentException("A tournament has 2 to 32 entrants.", nameof(size));
        _pack = pack ?? throw new ArgumentNullException(nameof(pack));
        _format = format;
        _level = WizardLevels.Fit(level);
        _difficulty = difficulty;
        _homeMade = homeMade ?? Array.Empty<Deck>();
        _dice = new Random(seed);

        var entrants = people.Select(p => new Entrant(p.Id, p.Name, Recruit(p.Id, p.Name, p.Wizards, rules), rules.Lives, 0, 0, null)).ToList();
        var names = ComputerNames(people.Select(p => p.Name)).ToArray();
        for (int i = 0; entrants.Count < size; i++)
        {
            // A computer with three lives brings three schools.
            var schools = DuelSetup.Schools.OrderBy(_ => _dice.Next()).Take(rules.Lives).Select(s => new WizardChoice(s)).ToArray();
            entrants.Add(new Entrant(-1 - i, names[i], Recruit(-1 - i, names[i], rules.Draft is not null ? Array.Empty<WizardChoice>() : schools, rules), rules.Lives, 0, 0, null));
        }
        State = new TournamentState(seed, rules, 0, entrants, Array.Empty<TournamentMatch>());
    }

    /// <summary>A team entered into a team tournament (U14/GI-GL): its name (null = a default "Team N") and the people on it.
    /// Empty slots and whole empty teams are filled with computers.</summary>
    public sealed record Team(string? Name, IReadOnlyList<(int Id, string Name, IReadOnlyList<WizardChoice> Wizards)> Members);

    /// <summary>A team tournament (U14/GI-GL): <paramref name="teamCount"/> teams of <paramref name="rules"/>.TeamSize members fight N-vs-N;
    /// a team that loses a team duel loses a life, the last team in wins. The lobby groups its people into <paramref name="teams"/> (team picking
    /// and the host's shuffle happen there and travel as this grouping); empty member slots and whole empty teams are filled with computers,
    /// seeded from <paramref name="seed"/>. For a solo tournament (team size 1) use the other constructor.</summary>
    public Tournament(ContentPack pack, TournamentRules rules, DuelFormat format, int level, Difficulty difficulty,
        IReadOnlyList<Team> teams, int teamCount, int seed, IReadOnlyList<Deck>? homeMade = null)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(teams);
        if (!rules.IsSane) throw new ArgumentException("A tournament has 1 or 3 lives.", nameof(rules));
        if (rules.TeamSize is < 2 or > 4) throw new ArgumentException("A team tournament has teams of 2 to 4 (team size 1 is a solo tournament).", nameof(rules));
        if (teamCount < 2 || teamCount * rules.TeamSize > MaxEntrants || teams.Count > teamCount)
            throw new ArgumentException($"A team tournament has 2 teams up to {MaxEntrants / rules.TeamSize} of {rules.TeamSize}.", nameof(teamCount));
        _pack = pack ?? throw new ArgumentNullException(nameof(pack));
        _format = format;
        _level = WizardLevels.Fit(level);
        _difficulty = difficulty;
        _homeMade = homeMade ?? Array.Empty<Deck>();
        _dice = new Random(seed);

        var people = teams.SelectMany(t => t.Members).Select(m => m.Name);
        var names = ComputerNames(people).ToArray();
        int nextComputer = -1, nextName = 0;
        var entrants = new List<Entrant>();
        for (int t = 0; t < teamCount; t++)
        {
            var given = t < teams.Count ? teams[t] : null;
            var members = new List<TeamMember>();
            for (int s = 0; s < rules.TeamSize; s++)
            {
                if (given is not null && s < given.Members.Count)
                {
                    var (id, name, wizards) = given.Members[s];
                    members.Add(new TeamMember(id, name, Recruit(id, name, wizards, rules)));
                }
                else
                {
                    // A computer: a drawn school per life, then its wizards, exactly as a computer entrant in a solo tournament.
                    int id = nextComputer--;
                    string name = names[nextName++];
                    var schools = DuelSetup.Schools.OrderBy(_ => _dice.Next()).Take(rules.Lives).Select(x => new WizardChoice(x)).ToArray();
                    members.Add(new TeamMember(id, name, Recruit(id, name, rules.Draft is not null ? Array.Empty<WizardChoice>() : schools, rules)));
                }
            }
            string teamName = given?.Name is { Length: > 0 } gn ? gn : $"Team {t + 1}";
            entrants.Add(new Entrant(t, teamName, Array.Empty<string>(), rules.Lives, 0, 0, null) { Members = members });
        }
        State = new TournamentState(seed, rules, 0, entrants, Array.Empty<TournamentMatch>());
    }

    /// <summary>Builds the per-life wizards of one entrant or team member into <see cref="_wizards"/>[<paramref name="id"/>] and gives their
    /// schools (empty with random wizards). A draft: the deck they built if every card came out of their own packs, else one built from those
    /// packs (user, 2026-12-05: a death and balance deck entered as fire keeps the school they picked; with none picked, the school with most cards).</summary>
    private IReadOnlyList<string> Recruit(int id, string name, IReadOnlyList<WizardChoice> picked, TournamentRules rules)
    {
        if (rules.RandomWizards) return Array.Empty<string>();
        if (rules.Draft is { } draft)
        {
            var pool = Draft.Pool(Draft.Open(_pack, draft, name, _level, picked.FirstOrDefault()?.Packs));
            var choice = picked.FirstOrDefault();
            string? school = DuelSetup.IsMainSchool(choice?.Deck?.School) ? choice!.Deck!.School : DuelSetup.IsMainSchool(choice?.School) ? choice!.School : null;
            var deck = choice?.Deck is { } built && DuelSetup.IsMainSchool(built.School) && Draft.Fits(built, pool)
                && DeckRules.CanBePlayed(_pack, built, _format, _level)
                ? built : Draft.Build(_pack, pool, school ?? Draft.BestSchool(_pack, pool), _format, _level, $"{name}'s draft");
            var wizard = new WizardChoice(deck.School, deck);
            _wizards[id] = Enumerable.Repeat(wizard, rules.Lives).ToArray();
        }
        else
        {
            _wizards[id] = Enumerable.Range(0, rules.Lives).Select(i => Whole(i < picked.Count ? picked[i] : new WizardChoice(null), id < 0)).ToArray();
        }
        return _wizards[id].Select(w => w.School!).ToArray();
    }

    /// <summary>Fills in what was left to chance. A person's school without a deck keeps that: the duel takes a ready-made one.</summary>
    private WizardChoice Whole(WizardChoice picked, bool anyDeck)
    {
        if (DuelSetup.IsMainSchool(picked.School) && !anyDeck) return picked.Deck?.School == picked.School ? picked : picked with { Deck = null };
        string school = DuelSetup.IsMainSchool(picked.School) ? picked.School! : DuelSetup.Schools[_dice.Next(DuelSetup.Schools.Count)];
        var pool = DeckRules.RandomPool(_pack, school, _format, _level, side: 1, enemies: 1, _homeMade);
        return new WizardChoice(school, pool.Count > 0 ? pool[_dice.Next(pool.Count)] : null);
    }

    /// <summary>Names for the computers. The screens use first names alone, so none is also a person's.</summary>
    private IEnumerable<string> ComputerNames(IEnumerable<string> people)
    {
        static string First(string name) => name.Split(' ')[0];
        var taken = people.Select(First).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return SeatMap.SpareNames.Concat(_pack.Characters.Where(c => c.Build.Level == 50).Select(c => c.Build.Name)).Where(n => taken.Add(First(n)));
    }

    /// <summary>Pairs everybody who is still in and gives the duels of the new round. Nothing when the last round is not over or the tournament is.</summary>
    public IReadOnlyList<Duel> NextRound()
    {
        if (!State.RoundIsOver || State.IsOver) return Array.Empty<Duel>();
        int round = State.Round + 1;
        var matches = new List<TournamentMatch>();
        var duels = new List<Duel>();
        foreach (var (a, b) in Pair())
        {
            int id = State.Matches.Count + matches.Count + 1;
            if (b is null) { matches.Add(new TournamentMatch(id, round, a.Id, null, null, null, a.Id)); continue; }
            // One side per team: a seat for each member fielding its current-life wizard. The side size is the team's, never hardcoded.
            var sideA = Seats(a);
            var sideB = Seats(b);
            // A solo match keeps its one school on the match; a team match carries its schools per member (Entrant.Members).
            static string? SchoolOf(IReadOnlyList<SeatPlan> side) => side.Count == 1 ? side[0].School : null;
            matches.Add(new TournamentMatch(id, round, a.Id, b.Id, SchoolOf(sideA), SchoolOf(sideB), null));
            duels.Add(new Duel(id, new DuelPlan(_format, _dice.Next(), sideA, sideB) { Level = _level, TurnSeconds = TurnSeconds, Stats = Stats, FastPvP = FastPvP, PetPlaces = PetPlaces }));
        }
        State = State with { Round = round, Matches = State.Matches.Concat(matches).ToArray() };
        return duels;
    }

    /// <summary>The members of a team, in seating order: the team's <see cref="Entrant.Members"/>, or the entrant itself for a solo tournament.</summary>
    private static IEnumerable<(int Id, string Name, bool IsPerson)> MembersOf(Entrant e) =>
        e.Members is { } ms ? ms.Select(m => (m.Id, m.Name, m.IsPerson)) : new[] { (e.Id, e.Name, e.IsPerson) };

    /// <summary>The seats a team fields this round: one per member, each at the team's current life (<see cref="Entrant.Lost"/>).</summary>
    private IReadOnlyList<SeatPlan> Seats(Entrant team) => MembersOf(team).Select(m =>
    {
        var w = State.Rules.RandomWizards ? Whole(new WizardChoice(null), true) : _wizards[m.Id][team.Lost];
        var seat = m.IsPerson ? new SeatPlan(w.School, m.Name) { Deck = w.Deck } : new SeatPlan(w.School, null, _difficulty) { Deck = w.Deck, Called = m.Name };
        return GearOf(m.Id, m.IsPerson, w.School!, team.Lost) is { } worn ? seat with { GearIds = worn } : seat;
    }).ToArray();

    /// <summary>The team a person (or computer) is on, by member id, or null — the local player's team, for a screen. Solo: the entrant itself.</summary>
    public int? TeamOf(int memberId) =>
        State.Entrants.FirstOrDefault(e => e.Members is { } ms ? ms.Any(m => m.Id == memberId) : e.Id == memberId)?.Id;

    /// <summary>Who fights whom: those with as many lives left meet, and nobody meets the same one again while there is somebody else. With an
    /// odd number one of those who sat out least has no duel.</summary>
    private IEnumerable<(Entrant A, Entrant? B)> Pair()
    {
        var left = State.Entrants.Where(e => e.IsIn).OrderBy(_ => _dice.Next()).ToList();
        var pairs = new List<(Entrant, Entrant?)>();
        int Met(Entrant a, Entrant b) => State.Matches.Count(m => m.Has(a.Id) && m.Has(b.Id));
        if (left.Count % 2 == 1)
        {
            var free = left.OrderBy(e => State.Matches.Count(m => m.A == e.Id && m.B is null)).ThenByDescending(e => e.LivesLeft).First();
            left.Remove(free);
            pairs.Add((free, null));
        }
        left = left.OrderByDescending(e => e.LivesLeft).ToList();       // keeps the drawn order among equals
        while (left.Count > 0)
        {
            var a = left[0];
            var b = left.Skip(1).OrderBy(e => Met(a, e)).ThenBy(e => Math.Abs(e.LivesLeft - a.LivesLeft)).First();
            left.Remove(a);
            left.Remove(b);
            pairs.Add((a, b));
        }
        return pairs.OrderBy(p => p.Item2 is null);
    }

    /// <summary>The duel of a match once more, after one that broke off without a result. Null when the match is decided.</summary>
    public Duel? Again(Duel last) =>
        State.Matches.Any(m => m.Id == last.Match && m.Winner is null) ? last with { Plan = last.Plan with { Seed = _dice.Next() } } : null;

    /// <summary>A duel is over. <paramref name="side"/>: 0 for the plan's side A, 1 for side B. A match that is already decided stays as it is.</summary>
    public void Report(int match, int side)
    {
        if (State.Matches.FirstOrDefault(m => m.Id == match) is not { Winner: null, B: { } b } m) return;
        var (winner, loser) = side == 0 ? (m.A, b) : (b, m.A);
        State = State with
        {
            Matches = State.Matches.Select(x => x.Id == match ? x with { Winner = winner } : x).ToArray(),
            Entrants = State.Entrants.Select(e => e.Id == winner ? e with { Won = e.Won + 1 } : e.Id == loser ? e with { Lost = Math.Min(e.Lives, e.Lost + 1) } : e).ToArray(),
        };
        Place();
    }

    /// <summary>Somebody went away: they are out, and whoever they were to fight wins.</summary>
    public void Withdraw(int entrant)
    {
        if (State.Find(entrant) is not { IsIn: true }) return;
        State = State with { Entrants = State.Entrants.Select(e => e.Id == entrant ? e with { Lost = e.Lives } : e).ToArray() };
        foreach (var m in State.Matches.Where(m => m.Winner is null && m.Has(entrant)).ToArray()) Report(m.Id, m.A == entrant ? 1 : 0);
        Place();
    }

    /// <summary>Once a round is over: those without a life get their place, shared by all who went out together. The last one in has won.</summary>
    private void Place()
    {
        if (!State.RoundIsOver) return;
        int left = State.Entrants.Count(e => e.LivesLeft > 0 && e.Place is null);
        State = State with
        {
            Entrants = State.Entrants.Select(e => e.Place is not null ? e : e.LivesLeft <= 0 ? e with { Place = left + 1 } : left == 1 ? e with { Place = 1 } : e).ToArray(),
        };
    }

    // ---- how a duel ended ----

    /// <summary>The side that won a duel of a tournament, which needs a winner: after a draw it is the one with the larger part of its health
    /// left, and with the same part the seed says. Null when the duel broke off without a result.</summary>
    /// <param name="own">The place of the person whose screen this is the end of.</param>
    public static int? WinnerOf(DuelStep.DuelOver over, DuelPlan plan, Seat own)
    {
        ArgumentNullException.ThrowIfNull(over);
        ArgumentNullException.ThrowIfNull(plan);
        if (!over.Counts) return null;
        int Side(int team) => own.Team == 0 ? team : 1 - team;
        if (over.Fled) return Side(1);
        if (over.Winner is { } team) return Side(team);
        double Left(int side) => over.After.People.Where(w => Side(w.Seat.Team) == side).Select(w => (double)w.Health / w.MaxHealth).DefaultIfEmpty(0).Sum();
        return Decide(Left(0), Left(1), plan.Seed);
    }

    private static int Decide(double a, double b, int seed) => a > b ? 0 : b > a ? 1 : new Random(seed).Next(2);

    /// <summary>Fights a duel without people to its end and gives the side that won.</summary>
    public static int Fight(ContentPack pack, DuelPlan plan)
    {
        var built = DuelSetup.Build(pack, plan, new Seat(0, 0), _ => throw new ArgumentException("Somebody plays in this duel.", nameof(plan)));
        // Treasure as in a duel on a screen, so whoever watches this duel sees the same one.
        var dice = new Dictionary<Combatant, IRandom>(ReferenceEqualityComparer.Instance);
        var engine = new DuelEngine(new SeededRandom(plan.Seed))
        {
            TreasureDice = c => dice.TryGetValue(c, out var d) ? d : dice[c] = DuelSession.TreasureDiceFor(plan.Seed, built.Seats.Turn(built.Seats.SeatOf(c))),
        };
        var end = engine.Run(built.State, built.Controllers, DuelSession.MaxRounds, plan.Format, built.StartingTeam);
        if (end.Winner is { } winner) return ReferenceEquals(winner, built.State.TeamA) ? 0 : 1;
        static double Left(IReadOnlyList<Combatant> team) => team.Where(c => c.AsMinion is null).Sum(c => (double)c.Health / c.MaxHealth);
        return Decide(Left(built.State.TeamA), Left(built.State.TeamB), plan.Seed);
    }
}
