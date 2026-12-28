using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Careers;

/// <summary>What stands in a place. <see cref="Exit"/> goes back to Inkwell Square, <see cref="Board"/> shows the map of the islands, <see cref="Hidden"/> is the one who raises islands.</summary>
public enum SpotKind { Enemy, Chest, Totem, Door, Boss, Exit, Hidden, Board, Bazaar, Potions, Decks, Bets, Library, Trainer, SecretTrainer, SecretSeller }

/// <summary>One thing in a place. <see cref="X"/> goes along the road, <see cref="Z"/> is how far away from the screen it stands; both in the units of the road, where one is one of the screen's
/// (<see cref="CareerWalk"/>). <see cref="Scale"/>: larger or smaller than usual. <see cref="Number"/>: the path spot, chest, totem or room.</summary>
public sealed record WalkSpot(SpotKind Kind, int Number, double X, double Z, double Scale = 1, string? School = null)
{
    /// <summary>The row of its feet on the screen, and how large something is there.</summary>
    public double Y => CareerWalk.RowOf(Z);
    public double Size => Scale * CareerWalk.SizeAt(Z);
    /// <summary>The way it looks in a deep place, in degrees (<see cref="Walker.Turn"/>).</summary>
    public double Turn { get; init; }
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

    /// <summary>The places are walked through in three dimensions (<see cref="PlaceLayout"/>), with a road that winds and a wizard that turns. Set once by a program, before anything is played.</summary>
    public static bool Deep { get; set; }
    /// <summary>Steps in a second in a deep place, the part of that backwards, and the degrees it turns.</summary>
    public const double DeepSpeed = 900, Backwards = .55, TurnSpeed = 125;

    /// <summary>How far before the end of the colours a wizard stops in a deep place.</summary>
    public const double Before = 260;

    /// <summary>How far along a deep place the colours go. What lies beyond is a drawing in pencil until the wizard colours it with a spell (<see cref="CareerGame.Colour"/>).</summary>
    public static double Coloured(Career world)
    {
        var parts = PlaceLayout.Of(world.At).Parts;
        return CareerMap.For(world.At).Kind == PlaceKind.Square || world.IsCleared(world.At) ? Math.Max(1e6, parts[^1]) : Math.Max(world.StateOf(world.At).Seen, parts[0]);
    }

    /// <summary>The nearest point of a place one can stand on.</summary>
    public static (double X, double Z) Hold(string place, double x, double z) => Deep ? PlaceLayout.Of(place).Hold(x, z) : (Math.Clamp(x, Left, Right), Math.Clamp(z, Near, Far));

    /// <summary>Where somebody stands who comes to a place.</summary>
    public static (double X, double Z) StartOf(string place) => Deep ? (PlaceLayout.Of(place).Start.X, PlaceLayout.Of(place).Start.Z) : (place == CareerMap.Square ? 520 : 260, Road);

    /// <summary>How far a place goes along the road; seen to there, all of it has its colours.</summary>
    public static double EndOf(string place) => Deep ? PlaceLayout.Of(place).MaxX : Wide;

    /// <summary>Everything that can stand in a place, from left to right. <paramref name="totems"/>: how many of its two places for a totem are used.</summary>
    public static IReadOnlyList<WalkSpot> Spots(string place, int totems = 1) => totems > 1 ? All(place) : All(place).Where(s => s.Kind != SpotKind.Totem || s.Number < totems).ToArray();

    private static IReadOnlyList<WalkSpot> All(string place) => Deep ? PlaceLayout.Of(place).Spots : Flat(place);

    /// <summary>The inside of a house: a small place of its own (<see cref="PlaceLayout"/>), not one of the map.</summary>
    public static bool IsRoom(string place) => place.StartsWith("in-", StringComparison.Ordinal);

    /// <summary>What stands in the flat place.</summary>
    internal static IReadOnlyList<WalkSpot> Flat(string place)
    {
        if (IsRoom(place)) return Array.Empty<WalkSpot>();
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
            SpotKind.Exit when spot.Number > 0 => state.Beaten.Contains(CareerRules.BossSpot),          // the door that opens beside a beaten boss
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
    /// <summary>In a deep place: the corners still to come on the way there.</summary>
    private Queue<(double X, double Z)>? _way;

    public double X { get; private set; }
    public double Z { get; private set; }
    public bool LooksLeft { get; private set; }
    /// <summary>The place it walks in, for a deep one.</summary>
    private string _place = CareerMap.Square;
    public string Place => _place;
    /// <summary>The way it looks in a deep place, in degrees: 0 along the place, 90 to the right of that.</summary>
    public double Turn { get; private set; }
    public bool Walks { get; private set; }
    /// <summary>The units walked since the place was entered, for the legs.</summary>
    public double Way { get; private set; }
    /// <summary>How many totems stand in a place.</summary>
    public int Totems { get; init; } = 1;
    /// <summary>Where a spot is now: enemies of a deep place walk about (<see cref="FoeRounds"/>).</summary>
    public Func<WalkSpot, WalkSpot>? Moves { get; init; }
    private IEnumerable<WalkSpot> SpotsOf(string place) => Moves is { } moves ? CareerWalk.Spots(place, Totems).Select(moves) : CareerWalk.Spots(place, Totems);

    public double Y => CareerWalk.RowOf(Z);
    public double Size => CareerWalk.SizeAt(Z);

    public Walker(double x = 0, double z = 0) => Put(x, z);

    /// <summary>Stands in a deep place: where it was, or at its start.</summary>
    public void PutDeep(string place, double x = 0, double z = 0)
    {
        var laid = PlaceLayout.Of(_place = place);
        (X, Z, Turn) = x == 0 && z == 0 ? laid.Start : laid.DoorAt(x, z) is not null ? (x, z, 0) : (laid.Hold(x, z).X, laid.Hold(x, z).Z, 0);
        Walks = false;
        Stop();
    }

    /// <summary>Stands before the big building with the world door, as if it just came out; at the start where there is none.</summary>
    public void PutAtHall(string place)
    {
        PutDeep(place);
        if (PlaceLayout.Of(place).Things.FirstOrDefault(t => t.Home == "world-door") is not { } hall) return;
        var (x, z) = hall.Before(420);
        PutDeep(place, x, z);
        Turn = hall.Turn;
    }

    /// <summary>Stands before a thing of a deep place and looks away from it.</summary>
    public void PutBefore(string place, SpotKind kind)
    {
        PutDeep(place);
        if (PlaceLayout.Of(place).Spots.FirstOrDefault(s => s.Kind == kind) is not { } spot) return;
        (X, Z, _) = PlaceLayout.Of(place).Before(spot);
        Turn = spot.Turn;
    }

    /// <summary>Turns by so many degrees, as the mouse does.</summary>
    public void Look(double by) => Turn = Angle(Turn + by);

    /// <summary>Turns towards an angle, by so many degrees at most.</summary>
    public void TurnTo(double angle, double most) => Turn = Angle(Turn + Math.Clamp(Angle(angle - Turn), -most, most));

    /// <summary>An angle between -180 and 180.</summary>
    public static double Angle(double a) => a - 360 * Math.Floor((a + 180) / 360);

    public void Put(double x, double z = 0)
    {
        if (CareerWalk.Deep) { PutDeep(_place, x, z); return; }
        X = Math.Clamp(x <= 0 ? 260 : x, CareerWalk.Left, CareerWalk.Right);
        Z = z <= 0 ? CareerWalk.Road : Math.Clamp(z, CareerWalk.Near, CareerWalk.Far);
        Walks = false;
        Stop();
    }

    /// <summary>Forgets where a click sent it.</summary>
    public void Stop() => (_to, _toGround, _way) = (null, null, null);

    /// <summary>Walks to a thing and uses it on arrival.</summary>
    public void GoTo(WalkSpot spot) => (_to, _toGround, _way) = (spot, null, null);

    /// <summary>Walks to a place on the ground.</summary>
    public void GoTo(double x, double z) => (_to, _toGround, _way) = (null, CareerWalk.Hold(_place, x, z), null);

    public double Away(double x, double z) => Math.Sqrt((x - X) * (x - X) + (z - Z) * (z - Z));

    /// <summary>One moment of walking. Gives the thing it ran into or arrived at after a click, or null.</summary>
    /// <param name="right">-1 left, 1 right, 0 none.</param><param name="down">-1 away from the screen, 1 towards it, 0 none.</param>
    public WalkSpot? Step(double seconds, int right, int down, Career world, Career mine)
    {
        if (CareerWalk.Deep) return StepDeep(Math.Clamp(seconds, 0, .1), right, down, world, mine);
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

    /// <summary>A moment in a house: nobody else is there.</summary>
    public void StepRoom(double seconds, int right, int down, Career mine) => StepDeep(Math.Clamp(seconds, 0, .1), right, down, null, mine);

    /// <summary>How far it is from standing to its full speed, 0 to 1: a wizard takes a moment to get going.</summary>
    private double _pace;
    private const double StartsIn = .16;

    /// <summary>A moment in a deep place: <paramref name="right"/> turns, <paramref name="down"/> walks on (-1) or back (1). After a click it turns to where it goes.</summary>
    private WalkSpot? StepDeep(double seconds, int right, int down, Career? world, Career mine)
    {
        if (world is not null && _place != world.At) PutDeep(world.At, X, Z);
        var laid = PlaceLayout.Of(_place);
        double dx = 0, dz = 0, step = CareerWalk.DeepSpeed * seconds;
        if (right != 0) Turn = Angle(Turn + right * CareerWalk.TurnSpeed * seconds);
        if (right != 0 || down != 0) Stop();
        if (down != 0)
        {
            double a = Turn * Math.PI / 180;
            (dx, dz) = (-down * Math.Cos(a), -down * Math.Sin(a));
            if (down > 0) step *= CareerWalk.Backwards;
        }
        else if (_to is not null || _toGround is not null)
        {
            var (gx, gz) = _to is { } goal ? laid.Hold(goal.X, goal.Z) : _toGround!.Value;
            double far = Away(gx, gz);
            if (_to is { } there0 && far <= CareerWalk.Reach * .45) { Stop(); Walks = false; return there0; }
            if (far < 1) Stop();
            else
            {
                _way ??= new(laid.Way(X, Z, gx, gz));
                while (_way.Count > 1 && Away(_way.Peek().X, _way.Peek().Z) < 60) _way.Dequeue();
                (gx, gz) = _way.Peek();
                far = Math.Max(1e-6, Away(gx, gz));
                (dx, dz, step) = ((gx - X) / far, (gz - Z) / far, Math.Min(step, far));
                double way = Angle(Math.Atan2(dz, dx) * 180 / Math.PI - Turn), most = 260 * seconds;
                Turn = Angle(Turn + Math.Clamp(way, -most, most));
            }
        }

        double fromX = X, fromZ = Z;
        WalkSpot? there = null;
        if (dx != 0 || dz != 0)
        {
            step *= _pace = Math.Min(1, _pace + seconds / StartsIn);
            // A click finds its way round the houses; with the keys one can walk to their doors.
            (double X, double Z) Held(double x, double z) => down != 0 ? laid.Walk(x, z, dx, dz) : laid.Hold(x, z);
            var on = Held(X + dx * step, Z + dz * step);
            if (Away(on.X, on.Z) <= Math.Max(45, 3 * step + 1) || Held(X, Z) is var here && Away(here.X, here.Z) > 1) (X, Z) = on;       // too narrow to go on: it stays, it does not jump through a thing
            if (world is not null) foreach (var s in SpotsOf(world.At))
            {
                if (!CareerWalk.IsThere(world, mine, s) || !CareerWalk.Blocks(world, mine, s) || Away(s.X, s.Z) is var away && away >= CareerWalk.Touch) continue;
                there = s;
                double ox = away < 1 ? -1 : (X - s.X) / away, oz = away < 1 ? 0 : (Z - s.Z) / away;
                (X, Z) = laid.Hold(s.X + ox * CareerWalk.Touch, s.Z + oz * CareerWalk.Touch);
            }
            // Nobody walks into what is not coloured yet.
            double most = world is null ? double.MaxValue : Math.Max(CareerWalk.Coloured(world) - CareerWalk.Before, fromX);
            if (X > most) (X, Z) = Held(most, Z) is var held && held.X <= most + 1 ? held : (fromX, fromZ);
            if (Away(fromX, fromZ) > Math.Max(60, 3 * step + 1) && Held(fromX, fromZ) is var was && Math.Abs(was.X - fromX) + Math.Abs(was.Z - fromZ) < 1) (X, Z) = (fromX, fromZ);       // held off by one thing it does not land behind another
            LooksLeft = dx < 0;
        }
        else _pace = 0;
        double went = Math.Sqrt((X - fromX) * (X - fromX) + (Z - fromZ) * (Z - fromZ));
        Way += went;
        Walks = went > .01;
        if (there is not null || !Walks && right == 0) Stop();
        return there;
    }

    /// <summary>What the wizard can use where it stands: the nearest thing in reach, or null. Enemies in the way are not used but touched; one far below the wizard can be fought this way.</summary>
    public WalkSpot? Near(Career world, Career mine) =>
        SpotsOf(world.At).Where(s => CareerWalk.IsThere(world, mine, s) && Away(s.X, s.Z) <= CareerWalk.Reach).OrderBy(s => Away(s.X, s.Z)).FirstOrDefault();

    /// <summary>The world with the colours as far as the wizard has walked. The same one when nothing is new.</summary>
    public Career Seen(Career world)
    {
        if (CareerWalk.Deep) return world;             // there a spell does it
        var state = world.StateOf(world.At);
        return X + 700 <= state.Seen ? world : world.With(world.At, state with { Seen = X + 700 });
    }
}
