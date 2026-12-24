using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Careers;

/// <summary>What stands in a place. <see cref="Exit"/> goes back to Inkwell Square, <see cref="Board"/> shows the map of the islands, <see cref="Hidden"/> is the one who raises islands.</summary>
public enum SpotKind { Enemy, Chest, Totem, Door, Boss, Exit, Hidden, Board, Bazaar, Potions, Decks, Bets, Library, Trainer }

/// <summary>One thing in a place. <see cref="X"/> goes along the road, <see cref="Z"/> is how far away from the screen it stands; both in the units of the road, where one is one of the screen's
/// (<see cref="CareerWalk"/>). <see cref="Scale"/>: larger or smaller than usual. <see cref="Number"/>: the path spot, chest, totem or room.</summary>
public sealed record WalkSpot(SpotKind Kind, int Number, double X, double Z, double Scale = 1, string? School = null)
{
    /// <summary>The row of its feet on the screen, and how large something is there.</summary>
    public double Y => CareerWalk.RowOf(Z);
    public double Size => Scale * CareerWalk.SizeAt(Z);
}

/// <summary>Where everything is in the eighteen places. The ground is seen as from a window: what is farther away is smaller, stands higher on the screen and moves slower past it. A place is three screens long, the road runs
/// through all of it, and everybody walks freely between <see cref="Near"/> and <see cref="Far"/>.</summary>
public static class CareerWalk
{
    public const double Wide = 5760, High = 1080, Left = 90, Right = 5680;
    /// <summary>The rows of the screen: where the ground ends far away, and the middle of the road.</summary>
    public const double Horizon = 430, RoadRow = 812;
    /// <summary>How far away the middle of the road is, and the nearest and the farthest ground to walk on.</summary>
    public const double Road = 1500, Near = Road * (RoadRow - Horizon) / (1010 - Horizon), Far = Road * (RoadRow - Horizon) / (700 - Horizon);
    /// <summary>How near somebody has to be to be touched, and how near to use something.</summary>
    public const double Touch = 150, Reach = 260;
    /// <summary>Steps in a second.</summary>
    public const double Speed = 640;
    /// <summary>The circle of a fight that is on: whoever walks into it fights along.</summary>
    public const double Circle = 357;

    public static double RowOf(double z) => Horizon + (RoadRow - Horizon) * Road / z;
    public static double ZOf(double row) => Road * (RoadRow - Horizon) / Math.Max(1, row - Horizon);
    public static double SizeAt(double z) => Road / z;

    public static double SpotX(int spot) => 560 + 370 * spot;

    private static readonly Dictionary<PlaceKind, IReadOnlyList<WalkSpot>> Kinds = new();

    /// <summary>Everything that can stand in a place, from left to right. <paramref name="totems"/>: how many of its two places for a totem are used.</summary>
    public static IReadOnlyList<WalkSpot> Spots(string place, int totems = 1) => totems > 1 ? All(place) : All(place).Where(s => s.Kind != SpotKind.Totem || s.Number < totems).ToArray();

    private static IReadOnlyList<WalkSpot> All(string place)
    {
        var kind = CareerMap.For(place).Kind;
        if (kind == PlaceKind.Universal) kind = PlaceKind.School;
        lock (Kinds) return Kinds.TryGetValue(kind, out var known) ? known : Kinds[kind] = (kind switch { PlaceKind.Square => Square(), PlaceKind.Arc => Arc(), _ => Island() }).OrderBy(s => s.X).ToArray();
    }

    private static IEnumerable<WalkSpot> Square()
    {
        double houses = ZOf(772);
        yield return new(SpotKind.Board, 0, 330, houses);
        yield return new(SpotKind.Bazaar, 0, 860, houses);
        yield return new(SpotKind.Potions, 0, 1330, houses);
        yield return new(SpotKind.Decks, 0, 1840, houses);
        yield return new(SpotKind.Bets, 0, 2360, houses);
        yield return new(SpotKind.Library, 0, 2990, houses);
        int i = 0;
        foreach (string school in TrainerRow) yield return new(SpotKind.Trainer, i, 3560 + 335 * i++, houses, School: school);
    }

    /// <summary>The trainers' houses as they are drawn, from left to right.</summary>
    public static readonly IReadOnlyList<string> TrainerRow = new[] { "fire", "ice", "storm", "myth", "life", "death", "balance" };

    /// <summary>The rows the enemies of the road stand on, one after the other.</summary>
    private static readonly double[] Rows = { 812, 852, 784, 830, 800, 868, 792 };

    private static IEnumerable<WalkSpot> Island()
    {
        yield return new(SpotKind.Exit, 0, 150, ZOf(772));
        for (int i = 0; i < CareerLevels.PathSpots; i++)
        {
            if (!CareerDuels.Branches.Contains(i)) { yield return new(SpotKind.Enemy, i, SpotX(i), ZOf(Rows[i % Rows.Length])); continue; }
            bool front = i == CareerDuels.Branches[1];        // the chests stand off the road: two at the far side, one at the near side
            yield return new(SpotKind.Enemy, i, SpotX(i), ZOf(front ? 915 : 738));
            yield return new(SpotKind.Chest, i, SpotX(i) + 120, ZOf(front ? 985 : 704));
        }
        yield return new(SpotKind.Totem, 0, 4600, ZOf(748));
        yield return new(SpotKind.Totem, 1, 2595, ZOf(728));
        yield return new(SpotKind.Door, 0, 4930, ZOf(764));
        yield return new(SpotKind.Boss, 0, 5450, Road);
    }

    private static IEnumerable<WalkSpot> Arc()
    {
        yield return new(SpotKind.Exit, 0, 150, ZOf(772));
        for (int i = 0; i < CareerLevels.DungeonRooms; i++) yield return new(SpotKind.Door, i, 1400 + 1300 * i, ZOf(764));
        yield return new(SpotKind.Hidden, 0, 2060, ZOf(704));
        yield return new(SpotKind.Totem, 0, 4720, ZOf(748));
        yield return new(SpotKind.Totem, 1, 3350, ZOf(735));
        yield return new(SpotKind.Boss, 0, 5400, Road);
    }

    /// <summary>True when the thing is there now: beaten enemies and taken chests are gone, the island's door stands for the room that comes next.</summary>
    public static bool IsThere(Career world, Career mine, WalkSpot spot)
    {
        var state = world.StateOf(world.At);
        return spot.Kind switch
        {
            SpotKind.Enemy => !state.Beaten.Contains(spot.Number),
            SpotKind.Chest => !mine.StateOf(world.At).Chests.Contains(spot.Number),
            SpotKind.Boss => !state.Beaten.Contains(CareerRules.BossSpot),
            _ => true,
        };
    }

    /// <summary>The fight a spot stands for, or null. The door of an island is the way to the next room, the doors of an arc have one each.</summary>
    public static (CareerFightKind Kind, int Number)? FightOf(Career world, WalkSpot spot) => spot.Kind switch
    {
        SpotKind.Enemy => (CareerFightKind.Path, spot.Number),
        SpotKind.Door when CareerMap.For(world.At).Kind == PlaceKind.Arc => (CareerFightKind.Room, spot.Number),
        SpotKind.Door => (CareerFightKind.Room, world.StateOf(world.At).Rooms),
        SpotKind.Boss => (CareerFightKind.Boss, 0),
        _ => null,
    };

    /// <summary>True when it fights whoever comes near: an enemy that is neither beaten nor far below the wizard, and the boss. There is a way round it.</summary>
    public static bool Blocks(Career world, Career mine, WalkSpot spot) => spot.Kind switch
    {
        SpotKind.Enemy => !CareerRules.IsClear(world, mine.Level, world.At, spot.Number),
        SpotKind.Boss => IsThere(world, mine, spot),
        _ => false,
    };
}

/// <summary>One wizard walking in a place. It knows the ground and who stands on it, and nothing of a screen: the screen gives it the keys, the clicked spot and the seconds.</summary>
public sealed class Walker
{
    private WalkSpot? _to;              // where a click sends it
    private (double X, double Z)? _toGround;

    public double X { get; private set; }
    public double Z { get; private set; }
    public bool LooksLeft { get; private set; }
    public bool Walks { get; private set; }
    /// <summary>The units walked since the place was entered, for the legs.</summary>
    public double Way { get; private set; }
    /// <summary>How many totems stand in a place.</summary>
    public int Totems { get; init; } = 1;

    public double Y => CareerWalk.RowOf(Z);
    public double Size => CareerWalk.SizeAt(Z);

    public Walker(double x = 0, double z = 0) => Put(x, z);

    public void Put(double x, double z = 0)
    {
        X = Math.Clamp(x <= 0 ? 260 : x, CareerWalk.Left, CareerWalk.Right);
        Z = z <= 0 ? CareerWalk.Road : Math.Clamp(z, CareerWalk.Near, CareerWalk.Far);
        Walks = false;
        Stop();
    }

    /// <summary>Forgets where a click sent it.</summary>
    public void Stop() => (_to, _toGround) = (null, null);

    /// <summary>Walks to a thing and uses it on arrival.</summary>
    public void GoTo(WalkSpot spot) => (_to, _toGround) = (spot, null);

    /// <summary>Walks to a place on the ground.</summary>
    public void GoTo(double x, double z) => (_to, _toGround) = (null, (Math.Clamp(x, CareerWalk.Left, CareerWalk.Right), Math.Clamp(z, CareerWalk.Near, CareerWalk.Far)));

    public double Away(double x, double z) => Math.Sqrt((x - X) * (x - X) + (z - Z) * (z - Z));

    /// <summary>One moment of walking. Gives the thing it ran into or arrived at after a click, or null.</summary>
    /// <param name="right">-1 left, 1 right, 0 none.</param><param name="down">-1 away from the screen, 1 towards it, 0 none.</param>
    public WalkSpot? Step(double seconds, int right, int down, Career world, Career mine)
    {
        double step = CareerWalk.Speed * Math.Clamp(seconds, 0, .1), dx = right, dz = -down;
        if (right != 0 || down != 0) Stop();
        else if (_to is { } goal)
        {
            // It stops beside a thing, as near as the ground lets it.
            double z = Math.Clamp(goal.Z, CareerWalk.Near, CareerWalk.Far);
            if (Away(goal.X, z) <= CareerWalk.Reach * .45) { Stop(); Walks = false; return goal; }
            (dx, dz) = (goal.X - X, z - Z);
        }
        else if (_toGround is { } to)
        {
            (dx, dz) = (to.X - X, to.Z - Z);
            if (Away(to.X, to.Z) <= step) { (X, Z) = to; Stop(); (dx, dz) = (0, 0); }
        }

        double fromX = X, fromZ = Z, far = Math.Sqrt(dx * dx + dz * dz);
        WalkSpot? there = null;
        if (far > 0)
        {
            X = Math.Clamp(X + dx / far * step, CareerWalk.Left, CareerWalk.Right);
            Z = Math.Clamp(Z + dz / far * step, CareerWalk.Near, CareerWalk.Far);
            foreach (var s in CareerWalk.Spots(world.At, Totems))
            {
                if (!CareerWalk.IsThere(world, mine, s) || !CareerWalk.Blocks(world, mine, s) || Away(s.X, s.Z) is var away && away >= CareerWalk.Touch) continue;
                there = s;
                double ox = away < 1 ? -1 : (X - s.X) / away, oz = away < 1 ? 0 : (Z - s.Z) / away;       // it is held at arm's length, and slides round
                X = Math.Clamp(s.X + ox * CareerWalk.Touch, CareerWalk.Left, CareerWalk.Right);
                Z = Math.Clamp(s.Z + oz * CareerWalk.Touch, CareerWalk.Near, CareerWalk.Far);
            }
            if (Math.Abs(dx) > .3 * far) LooksLeft = dx < 0;
        }
        double way = Math.Sqrt((X - fromX) * (X - fromX) + (Z - fromZ) * (Z - fromZ));
        Way += way;
        Walks = way > .01;
        if (there is not null || !Walks) Stop();
        return there;
    }

    /// <summary>What the wizard can use where it stands: the nearest thing in reach, or null. Enemies in the way are not used but touched; one far below the wizard can be fought this way.</summary>
    public WalkSpot? Near(Career world, Career mine) =>
        CareerWalk.Spots(world.At, Totems).Where(s => CareerWalk.IsThere(world, mine, s) && Away(s.X, s.Z) <= CareerWalk.Reach).OrderBy(s => Away(s.X, s.Z)).FirstOrDefault();

    /// <summary>The world with the colours as far as the wizard has walked. The same one when nothing is new.</summary>
    public Career Seen(Career world)
    {
        var state = world.StateOf(world.At);
        return X + 700 <= state.Seen ? world : world.With(world.At, state with { Seen = X + 700 });
    }
}
