using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Careers;

public enum CareerFightKind { Path, Room, Boss, Bet }

/// <summary>A fight of career mode before it starts: its plan, where it is, and what it pays by. <see cref="Number"/>: the spot of the path or the room of the dungeon, from 0. <see cref="Paid"/>: how many enemies a
/// lone wizard would meet there; gold goes by them.</summary>
public sealed record CareerFight(CareerFightKind Kind, string Place, int Number, int Level, RunDuelPlan Duel, int Paid, bool Elite)
{
    public int Bet { get; init; }
}

/// <summary>The fights of career mode. The world is the first wizard's (the host's): its island levels and visits. Everybody stands in it with their own wizard. Everything is rolled from the world's seed, the place, the
/// visit and the spot, so who stands on a path is known before anybody touches them.</summary>
public static class CareerDuels
{
    /// <summary>The spots that stand on a branch and guard a chest; the others stand on the road to the dungeon.</summary>
    public static readonly IReadOnlyList<int> Branches = new[] { 3, 6, 9 };

    private static Run World(Career world, CareerPlace place)
    {
        int at = 0;
        while (CareerMap.All[at].Id != place.Id) at++;
        return world.Wizard with { Seed = RunSeeds.For(world.Wizard.Seed, at, world.StateOf(place.Id).Visit, "career"), Arc = place.Stretch, FightTries = new Dictionary<int, int>() };
    }

    private static double Roll(Run run, int node, string purpose) => new SeededRandom(RunSeeds.For(run.Seed, run.Arc, node, purpose)).NextDouble();

    /// <summary>The level of a spot, room (after the spots) or boss of an island in this world.</summary>
    public static int LevelOf(Career world, string place, CareerFightKind kind, int number)
    {
        var at = CareerMap.For(place);
        if (at.Kind == PlaceKind.Arc) return CareerLevels.BossLevel(at.Stretch) - kind switch
        {
            CareerFightKind.Boss => 0, CareerFightKind.Path => 3 * (CareerLevels.DungeonRooms - number / 2) - number % 2, _ => 3 * (CareerLevels.DungeonRooms - number),       // the street is as hard as the dungeon it leads to
        };
        int fight = kind switch { CareerFightKind.Path => number, CareerFightKind.Room => CareerLevels.PathSpots + number, _ => CareerLevels.Fights - 1 };
        return CareerLevels.EnemyLevel(Math.Max(1, world.StateOf(place).Level), at.Stretch, CareerLevels.Limit(world), fight);
    }

    /// <summary>Who stands on a spot of the path, for the screen: the first enemy of the fight there.</summary>
    public static FightSeatInfo Lead(Career world, string place, int spot, ContentPack pack)
    {
        var at = CareerMap.For(place);
        var run = World(world, at);
        int level = LevelOf(world, place, CareerFightKind.Path, spot);
        var (seat, elite) = Enemy(run, at, spot, 0, level, null, pack, Array.Empty<string>());
        var plan = new DuelPlan(DuelFormat.PvE, 0, new[] { new SeatPlan(world.School, "") }, new[] { seat }) { Level = level };
        return RunFoes.Foes(new RunDuelPlan(plan, new[] { elite }), pack)[0];
    }

    private static (SeatPlan Seat, bool Elite) Enemy(Run run, CareerPlace at, int node, int seat, int level, RoguelikeKind? kind, ContentPack pack, IReadOnlyCollection<string> taken)
    {
        bool elite = Roll(run, node, $"elite{seat}") * 100 < CareerNumbers.Of(pack).EliteShare;
        var wanted = kind ?? (elite ? RoguelikeKind.Elite : RoguelikeKind.Regular);
        string? school = at.School;
        double stranger = Roll(run, node, $"enemyschool{seat}");
        if (school is null) school = DuelSetup.Schools[(int)(stranger * DuelSetup.Schools.Count)];
        else if (kind != RoguelikeKind.Miniboss && CareerNumbers.Of(pack).OtherSchoolShare / 100.0 is var share && stranger < share) school = DuelSetup.Schools.Where(s => s != at.School).ElementAt((int)(stranger / share * (DuelSetup.Schools.Count - 1)));
        string id = CareerFoes.At(pack, school, wanted, level, Roll(run, node, $"foe{seat}"), taken);
        return (Seat(pack, id, level), wanted == RoguelikeKind.Elite);
    }

    private static SeatPlan Seat(ContentPack pack, string id, int level) =>
        new(pack.CharacterById(id).Build.SchoolId) { Character = id, CardLevelCap = level > 1 ? level : null, FoeLevel = CareerFoes.LevelFor(pack, id, level), ReshuffleWhenEmpty = true };

    /// <summary>The fight of a path, a dungeon room or a boss, for one to four wizards (<paramref name="party"/>, the world's owner first).</summary>
    public static CareerFight Fight(Career world, IReadOnlyList<CoopPlayer> party, string place, CareerFightKind kind, int number, ContentPack pack)
    {
        if (party.Count is < RunCoop.MinPlayers or > RunCoop.MaxPlayers) throw new ArgumentOutOfRangeException(nameof(party), party.Count, "One to four wizards fight together.");
        var at = CareerMap.For(place);
        var run = World(world, at);
        int level = LevelOf(world, place, kind, number);
        int id = kind switch { CareerFightKind.Path => number, CareerFightKind.Room => 100 + number, _ => 200 };
        var node = new MapNode(id, 2, 0, kind == CareerFightKind.Boss ? EventKind.Boss : EventKind.Duel, level, Array.Empty<int>());
        if (at.Kind == PlaceKind.Arc && kind != CareerFightKind.Path)
        {
            var there = party.Select(p => p with { Run = p.Run with { Seed = run.Seed, Arc = run.Arc, FightTries = run.FightTries, CheatsOff = run.CheatsOff, ManaOff = run.ManaOff } }).ToArray();
            var arc = kind == CareerFightKind.Boss ? RunCoop.CoopDuel(there, node, pack) : RunCoop.CoopDungeonFight(there, node, pack, number);
            int alone = kind == CareerFightKind.Boss ? RunEnemies.BossSeats(Arcs.For(at.Stretch), 1).Count : number == 2 ? 1 : RunDuels.EnemyCount(run, node);
            return new CareerFight(kind, place, number, level, Fresh(Helped(arc, at, kind, pack), world), alone, false);
        }

        bool one = kind == CareerFightKind.Boss || kind == CareerFightKind.Room && number == 2;
        int paid = one ? 1 : RunDuels.EnemyCount(run, node), enemies = Math.Min(RunCoop.MaxEnemies, paid + party.Count - 1);
        var seats = new List<SeatPlan>();
        var elites = new List<bool>();
        for (int i = 0; i < enemies; i++)
        {
            if (kind == CareerFightKind.Boss && i == 0)
            {
                seats.Add(Seat(pack, at.Boss!, level));
                elites.Add(false);
                continue;
            }
            RoguelikeKind? wanted = kind != CareerFightKind.Room ? null : number == 1 ? RoguelikeKind.Elite : number == 2 && i == 0 ? RoguelikeKind.Miniboss : RoguelikeKind.Regular;
            var (seat, elite) = Enemy(run, at, id, i, level, wanted, pack, seats.Select(s => s.Character!).ToArray());
            seats.Add(seat);
            elites.Add(elite);
        }
        var plan = new DuelPlan(DuelFormat.PvE, 0, party.Select(p => RunCoop.PlayerSeat(p, pack)).ToArray(), seats) { Level = level, NoMana = run.ManaOff, BossCheats = !run.CheatsOff };
        return new CareerFight(kind, place, number, level, Fresh(Helped(new RunDuelPlan(plan, elites), at, kind, pack), world), paid, kind == CareerFightKind.Path && elites[0]);
    }

    /// <summary>How much health the enemies have goes by career mode's own numbers alone (<see cref="CareerHealth"/>), also where a fight of an arc is built like one of a run.</summary>
    private static RunDuelPlan Helped(RunDuelPlan duel, CareerPlace at, CareerFightKind kind, ContentPack pack)
    {
        var health = CareerNumbers.Of(pack).Health;
        int share = health.Share(at.Stretch, at.Kind == PlaceKind.Arc, kind, duel.Plan.SideA.Count);
        bool Small(SeatPlan seat) => seat.Character is not null && CareerFoes.Seated(pack, seat).Build.BaseMaxHealth <= health.FullUpTo;
        return duel with { Plan = duel.Plan with { SideB = duel.Plan.SideB.Select(s => s with { HealthPercent = Small(s) ? 100 : share }).ToArray() } };
    }

    /// <summary>The dice of the duel itself: new ones for every fight started, so a broken-off fight does not come back with the same rolls. And the time to choose, alone too (user 2026-12-23).</summary>
    private static RunDuelPlan Fresh(RunDuelPlan duel, Career world) => duel with
    {
        Plan = duel.Plan with { Seed = RunSeeds.For(world.Wizard.Seed, 0, world.Fights, "careerduel"), TurnSeconds = Runs.OnlineTurnSeconds, SideB = duel.Plan.SideB.Select(s => s with { NeverStuck = true }).ToArray() },
    };

    // ---- a bet in the square ----

    public const int LevelsApart = 3;

    /// <summary>The most gold a wizard may bet: 50 and 5 for each level, and no more than it has.</summary>
    public static int MostBet(Career career) => Math.Min(career.Wizard.Gold, 50 + 5 * career.Level);

    /// <summary>The own side won and nobody fled.</summary>
    public static bool IsWon(DuelStep.DuelOver over) => over is { Winner: 0, Fled: false, Counts: true };

    /// <summary>A duel for gold against a computer wizard in gear like the player's, at most <see cref="LevelsApart"/> levels apart, medium or hard.</summary>
    public static CareerFight BetFight(Career career, int bet, bool hard, ContentPack pack)
    {
        if (bet < 1 || bet > MostBet(career)) throw new ArgumentOutOfRangeException(nameof(bet), bet, "This bet is not allowed.");
        var run = career.Wizard with { Seed = RunSeeds.For(career.Wizard.Seed, 0, career.Fights, "careerbet"), Arc = CareerMap.NextArc(career), FightTries = new Dictionary<int, int>() };
        int level = Math.Clamp(career.Level - LevelsApart + (int)(Roll(run, 0, "level") * (2 * LevelsApart + 1)), 1, RunLevels.MaxLevel);
        var duel = RunDuels.Against(run, new MapNode(0, 2, 0, EventKind.PvPDuel, level, Array.Empty<int>()), pack, 1, 0, DuelFormat.PvPAlternating);
        duel = duel with { Plan = duel.Plan with { TurnSeconds = Runs.OnlineTurnSeconds, SideB = duel.Plan.SideB.Select(s => s with { Difficulty = hard ? Difficulty.Hard : Difficulty.Medium }).ToArray() } };
        return new CareerFight(CareerFightKind.Bet, CareerMap.Square, 0, level, duel, 1, false) { Bet = bet };
    }
}
