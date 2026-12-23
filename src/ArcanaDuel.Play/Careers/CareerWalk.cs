using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Careers;

/// <summary>What stands in a place. <see cref="Exit"/> goes back to Inkwell Square, <see cref="Board"/> shows the map of the islands, <see cref="Hidden"/> is the one who raises islands.</summary>
public enum SpotKind { Enemy, Chest, Camp, Door, Boss, Exit, Hidden, Board, Bazaar, Potions, Decks, Bets, Library, Trainer }

/// <summary>One thing in a place, where its feet are in the picture (<see cref="CareerWalk.Wide"/> x <see cref="CareerWalk.High"/>) and how large it is there. <see cref="Number"/>: the path spot, chest or room.
/// <see cref="Branch"/>: the side path it stands on, or null for the road. <see cref="Depth"/>: how far down that path, 0 to 1.</summary>
public sealed record WalkSpot(SpotKind Kind, int Number, double X, double Y, double Scale = 1, int? Branch = null, double Depth = 0, string? School = null);

/// <summary>Where everything is in the eighteen drawn places: the pictures are three screens wide, the road runs through all of them, and on an island three side paths leave it.</summary>
public static class CareerWalk
{
    public const double Wide = 5760, High = 1080, Road = 812, Left = 90, Right = 5680;
    /// <summary>How near somebody has to be to be touched, and how near to use something.</summary>
    public const double Touch = 150, Reach = 170;
    /// <summary>Steps in a second, in the picture's units.</summary>
    public const double Speed = 640;

    public static double SpotX(int spot) => 560 + 370 * spot;

    /// <summary>The far end of a side path and how large somebody is there.</summary>
    public static (double Y, double Scale) EndOf(int branch) => branch == CareerDuels.Branches[1] ? (966, 1.16) : (690, 0.80);

    /// <summary>The height of the feet and the size of somebody <paramref name="depth"/> down a side path.</summary>
    public static (double Y, double Scale) At(int? branch, double depth)
    {
        if (branch is not { } b) return (Road, 1);
        var (y, scale) = EndOf(b);
        return (Road + (y - Road) * depth, 1 + (scale - 1) * depth);
    }

    private static readonly Dictionary<PlaceKind, IReadOnlyList<WalkSpot>> Kinds = new();

    /// <summary>Everything that can stand in a place, from left to right.</summary>
    public static IReadOnlyList<WalkSpot> Spots(string place)
    {
        var kind = CareerMap.For(place).Kind;
        if (kind == PlaceKind.Universal) kind = PlaceKind.School;
        lock (Kinds) return Kinds.TryGetValue(kind, out var known) ? known : Kinds[kind] = (kind switch { PlaceKind.Square => Square(), PlaceKind.Arc => Arc(), _ => Island() }).OrderBy(s => s.X).ToArray();
    }

    private static IEnumerable<WalkSpot> Square()
    {
        yield return new(SpotKind.Board, 0, 330, Road - 40);
        yield return new(SpotKind.Bazaar, 0, 860, Road - 40);
        yield return new(SpotKind.Potions, 0, 1330, Road - 40);
        yield return new(SpotKind.Decks, 0, 1840, Road - 40);
        yield return new(SpotKind.Bets, 0, 2360, Road - 40);
        yield return new(SpotKind.Library, 0, 2990, Road - 40);
        int i = 0;
        foreach (string school in TrainerRow) yield return new(SpotKind.Trainer, i, 3560 + 335 * i++, Road - 46, 0.94, School: school);
    }

    /// <summary>The trainers' houses as they are drawn, from left to right.</summary>
    public static readonly IReadOnlyList<string> TrainerRow = new[] { "fire", "ice", "storm", "myth", "life", "death", "balance" };

    private static IEnumerable<WalkSpot> Island()
    {
        yield return new(SpotKind.Exit, 0, 150, Road - 30);
        for (int i = 0; i < CareerLevels.PathSpots; i++)
        {
            if (!CareerDuels.Branches.Contains(i)) { yield return new(SpotKind.Enemy, i, SpotX(i), Road); continue; }
            var (y, scale) = At(i, .62);
            yield return new(SpotKind.Enemy, i, SpotX(i), y, scale, i, .62);
            (y, scale) = At(i, 1);
            yield return new(SpotKind.Chest, i, SpotX(i) + 120, y, scale, i, 1);
        }
        yield return new(SpotKind.Camp, 0, 4600, Road - 24);
        yield return new(SpotKind.Door, 0, 4930, Road - 40);
        yield return new(SpotKind.Boss, 0, 5450, Road);
    }

    private static IEnumerable<WalkSpot> Arc()
    {
        yield return new(SpotKind.Exit, 0, 150, Road - 30);
        for (int i = 0; i < CareerLevels.DungeonRooms; i++) yield return new(SpotKind.Door, i, 1400 + 1300 * i, Road - 40);
        yield return new(SpotKind.Hidden, 0, 2060, Road - 96, 0.62);
        yield return new(SpotKind.Camp, 0, 4720, Road - 24);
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

    /// <summary>True when nobody gets past it: an enemy that is neither beaten nor far below the wizard, and the boss.</summary>
    public static bool Blocks(Career world, Career mine, WalkSpot spot) => spot.Kind switch
    {
        SpotKind.Enemy => !CareerRules.IsClear(world, mine.Level, world.At, spot.Number),
        SpotKind.Boss => IsThere(world, mine, spot),
        _ => false,
    };
}

/// <summary>One wizard walking in a place. It knows the road, the side paths and who stands in the way, and nothing of a screen: the screen gives it the keys, the clicked spot and the seconds.</summary>
public sealed class Walker
{
    private WalkSpot? _to;              // where a click sends it
    private double? _toX;

    public double X { get; private set; }
    public int? Branch { get; private set; }
    public double Depth { get; private set; }
    public bool LooksLeft { get; private set; }
    public bool Walks { get; private set; }
    /// <summary>The units walked since the place was entered, for the legs.</summary>
    public double Way { get; private set; }

    public double Y => CareerWalk.At(Branch, Depth).Y;
    public double Scale => CareerWalk.At(Branch, Depth).Scale;

    public Walker(double x = 0) => Put(x);

    public void Put(double x)
    {
        X = Math.Clamp(x <= 0 ? 260 : x, CareerWalk.Left, CareerWalk.Right);
        (Branch, Depth, Walks) = (null, 0, false);
        Stop();
    }

    /// <summary>Forgets where a click sent it.</summary>
    public void Stop() => (_to, _toX) = (null, null);

    /// <summary>Walks to a thing and uses it on arrival.</summary>
    public void GoTo(WalkSpot spot) => (_to, _toX) = (spot, null);

    /// <summary>Walks to a place in the picture: along the road, and down a side path when the click was on one.</summary>
    public void GoTo(double x, double y, Career world)
    {
        Stop();
        if (CareerMap.For(world.At).Kind is PlaceKind.School or PlaceKind.Universal)
            foreach (int b in CareerDuels.Branches)
            {
                var (end, _) = CareerWalk.EndOf(b);
                if (Math.Abs(x - CareerWalk.SpotX(b)) < 130 && (y - CareerWalk.Road) / (end - CareerWalk.Road) is > .45 and < 1.4)
                {
                    _to = new WalkSpot(SpotKind.Exit, -1, CareerWalk.SpotX(b), end, 1, b, 1);        // only a place to stand
                    return;
                }
            }
        _toX = Math.Clamp(x, CareerWalk.Left, CareerWalk.Right);
    }

    /// <summary>One moment of walking. Gives the thing it ran into or arrived at after a click, or null.</summary>
    /// <param name="right">-1 left, 1 right, 0 none.</param><param name="down">-1 up, 1 down, 0 none.</param>
    public WalkSpot? Step(double seconds, int right, int down, Career world, Career mine)
    {
        seconds = Math.Clamp(seconds, 0, .1);
        if (right != 0 || down != 0) Stop();
        WalkSpot? there = null;
        if (_to is { } goal)
        {
            if (Branch == goal.Branch)
            {
                if (goal.Branch is null) (right, there) = Toward(goal.X, CareerWalk.Reach * .62, goal);
                else if (Math.Abs(Depth - goal.Depth) < .03 || Depth > goal.Depth && goal.Kind == SpotKind.Chest) there = goal;
                else down = Sign(goal.Branch.Value) * Math.Sign(goal.Depth - Depth);
            }
            else if (Branch is { } other) down = -Sign(other);
            else if (Math.Abs(CareerWalk.SpotX(goal.Branch!.Value) - X) < 12) down = Sign(goal.Branch.Value);
            else right = Math.Sign(CareerWalk.SpotX(goal.Branch.Value) - X);
            if (there is not null)
            {
                Stop();
                Walks = false;
                return there.Number < 0 ? null : there;
            }
        }
        else if (_toX is { } x)
        {
            if (Branch is { } b) down = -Sign(b);
            else if (Math.Abs(x - X) < 10) { Stop(); right = 0; }
            else right = Math.Sign(x - X);
        }

        double step = CareerWalk.Speed * seconds;
        double fromX = X, fromDepth = Depth;
        var spots = CareerWalk.Spots(world.At).Where(s => CareerWalk.IsThere(world, mine, s) && CareerWalk.Blocks(world, mine, s)).ToArray();
        if (Branch is null && down != 0 && right == 0) TryBranch(down, world, step);
        if (Branch is { } on)
        {
            if (down != 0)
            {
                var (end, _) = CareerWalk.EndOf(on);
                double next = Depth + down * Sign(on) * step * .55 / Math.Abs(end - CareerWalk.Road);
                if (spots.FirstOrDefault(s => s.Branch == on) is { } guard && next > guard.Depth - .34 && next > Depth) { next = Math.Max(Depth, guard.Depth - .34); there = guard; }
                Depth = Math.Min(1, next);
                if (Depth <= 0) (Branch, Depth) = (null, 0);
            }
            else if (right != 0 && Depth < .2) (Branch, Depth) = (null, 0);
        }
        if (Branch is null && right != 0)
        {
            LooksLeft = right < 0;
            double next = _toX is { } t && Math.Abs(t - X) < step ? t : X + right * step;
            foreach (var s in spots.Where(s => s.Branch is null))
            {
                double wall = s.X - right * CareerWalk.Touch;
                if (right > 0 ? X <= wall + 1 && next >= wall : X >= wall - 1 && next <= wall) { next = right > 0 ? Math.Min(next, wall) : Math.Max(next, wall); there = s; }
            }
            X = Math.Clamp(next, CareerWalk.Left, CareerWalk.Right);
        }
        double way = Math.Abs(X - fromX) + Math.Abs(Depth - fromDepth) * 180;
        Way += way;
        Walks = way > .01;
        if (there is not null || !Walks) Stop();
        return there;

        (int, WalkSpot?) Toward(double x, double near, WalkSpot spot) => Math.Abs(x - X) <= near ? (0, spot) : (Math.Sign(x - X), null);
    }

    private static int Sign(int branch) => CareerWalk.EndOf(branch).Y > CareerWalk.Road ? 1 : -1;

    private void TryBranch(int down, Career world, double step)
    {
        if (CareerMap.For(world.At).Kind is PlaceKind.Square or PlaceKind.Arc) return;
        foreach (int b in CareerDuels.Branches)
        {
            double away = CareerWalk.SpotX(b) - X;
            if (Sign(b) != down || Math.Abs(away) > 90) continue;
            if (Math.Abs(away) <= step) { X = CareerWalk.SpotX(b); (Branch, Depth) = (b, .001); }
            else X += Math.Sign(away) * step;             // slides to the middle of the side path first
            return;
        }
    }

    /// <summary>What the wizard can use where it stands: the nearest thing in reach, or null. Enemies in the way are not used but touched; one far below the wizard can be fought this way.</summary>
    public WalkSpot? Near(Career world, Career mine) =>
        CareerWalk.Spots(world.At).Where(s => CareerWalk.IsThere(world, mine, s) && s.Branch == Branch && Math.Abs(s.X - X) <= CareerWalk.Reach && (s.Branch is null || Math.Abs(s.Depth - Depth) <= .4))
            .OrderBy(s => Math.Abs(s.X - X) + (s.Branch is null ? 0 : 300 * Math.Abs(s.Depth - Depth))).FirstOrDefault();

    /// <summary>The world with the colours as far as the wizard has walked. The same one when nothing is new.</summary>
    public Career Seen(Career world)
    {
        var state = world.StateOf(world.At);
        return X + 700 <= state.Seen ? world : world.With(world.At, state with { Seen = X + 700 });
    }
}
