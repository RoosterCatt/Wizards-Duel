namespace ArcanaDuel.Play.Careers;

/// <summary>Enemies of a deep place walk in circles round the point they belong to (user, 2026-12-25: "except bosses"), and come for a wizard who gets near (user, 2026-12-30: "it should be a radius").
/// Each screen has its own rounds and its own chase: a fight says who, not where, so with friends everybody sees the enemies come for themselves. An enemy that does not chase waits when somebody stands in its
/// way, and one that is still a pencil drawing does not move.</summary>
public sealed class FoeRounds
{
    /// <summary>How large the circle is, the smaller one of those that guard a chest, and how fast they go.</summary>
    public const double Round = 190, Small = 120, Speed = 130;

    // ---- the chase: all its numbers
    /// <summary>An enemy sees a wizard so near, and lets go when the wizard is so far from the enemy's own point; one that guards a chest stays with it.</summary>
    public const double Notices = 420, LetsGo = 700, GuardLetsGo = 330;
    /// <summary>How fast it comes (a wizard has <see cref="CareerWalk.DeepSpeed"/>), and how fast it goes back.</summary>
    public const double Chase = 780, Back = 420;
    /// <summary>For so many seconds nobody comes after a fight, on arriving at a place and on stepping out of a house.</summary>
    public const double Peace = 4;

    private sealed class Foe(WalkSpot home)
    {
        public double Angle = home.Number * 2.4, Wide;
        public WalkSpot Now = home;
        public bool Hunts;
        /// <summary>The corners of the way back to its point, after a chase.</summary>
        public Queue<(double X, double Z)>? Way;
        /// <summary>Seconds until it looks for a way again: looking is not cheap, and this is the picture's thread.</summary>
        public double Rests;
    }

    private readonly Dictionary<int, Foe> _now = new();
    private string _place = "";
    private double _peace = Peace;

    public WalkSpot Of(WalkSpot spot) => spot.Kind == SpotKind.Enemy && _now.TryGetValue(spot.Number, out var foe) ? foe.Now : spot;

    /// <summary>Nobody comes for the wizard for a while.</summary>
    public void Calm() => _peace = Peace;

    /// <summary>A moment. Gives the enemy that has caught the wizard, or null.</summary>
    /// <param name="fights">The fights of others: who stands in one stays there.</param>
    public WalkSpot? Step(double seconds, Career world, Career mine, Walker me, int totems, IReadOnlyList<RunningFight> fights)
    {
        if (!CareerWalk.Deep) return null;
        if (_place != world.At) { _place = world.At; _now.Clear(); Calm(); }
        seconds = Math.Clamp(seconds, 0, .1);
        _peace = Math.Max(0, _peace - seconds);
        var laid = PlaceLayout.Of(_place);
        double coloured = CareerWalk.Coloured(world);
        WalkSpot? caught = null;
        foreach (var home in CareerWalk.Spots(_place, totems))
        {
            if (home.Kind != SpotKind.Enemy || home.X > coloured || !CareerWalk.IsThere(world, mine, home)) continue;
            // It begins at the point itself and walks outwards, so nobody jumps when a part gets its colours.
            if (!_now.TryGetValue(home.Number, out var foe)) _now[home.Number] = foe = new Foe(home);
            bool guards = CareerDuels.Branches.Contains(home.Number);
            var was = foe.Now;
            // Before the end of the colours there is room for the wizard and its spell.
            double most = Math.Max(home.X, coloured - CareerWalk.Before - CareerWalk.Reach - 20);

            foe.Hunts = _peace <= 0 && CareerWalk.Blocks(world, mine, home) && me.Away(home.X, home.Z) < (guards ? GuardLetsGo : LetsGo) && (foe.Hunts || me.Away(was.X, was.Z) < Notices)
                && !fights.Any(f => f.Place == _place && Far(was, f.X, f.Z) < CareerWalk.Circle);
            if (foe.Hunts)
            {
                foe.Way = new();            // it has left its round
                double left = me.Away(was.X, was.Z) - (CareerWalk.Touch - 10);
                if (left > 0) foe.Now = Towards(was, me.X, me.Z, Math.Min(left, Chase * seconds));
                foe.Now = foe.Now with { Turn = Math.Atan2(me.Z - foe.Now.Z, me.X - foe.Now.X) * 180 / Math.PI };
                if (me.Away(foe.Now.X, foe.Now.Z) < CareerWalk.Touch) caught ??= foe.Now;
                continue;
            }
            if (foe.Way is { } back)
            {
                if (back.Count == 0 && (foe.Rests -= seconds) > 0) continue;
                if (back.Count == 0) foreach (var corner in laid.Way(was.X, was.Z, home.X, home.Z)) back.Enqueue(corner);
                var (toX, toZ) = back.Peek();
                double far = Far(was, toX, toZ), go = Math.Min(far, Back * seconds);
                var on = Towards(was, toX, toZ, go);
                if (Blocked(on.X, on.Z)) continue;
                foe.Now = on;
                if (far - go < 1 || Far(on, was.X, was.Z) < go * .2) back.Dequeue();            // there, or something is in the way of this corner
                if (back.Count == 0) (foe.Way, foe.Wide, foe.Rests) = Far(on, home.X, home.Z) < 60 ? (null, 0, 0) : (back, 0, 1);
                continue;
            }

            double r = guards ? Small : Round, way = home.Number % 2 == 0 ? 1 : -1;
            double step = Speed * seconds, next = foe.Angle + way * step / r, wider = Math.Min(r, foe.Wide + step * .7);
            var (x, z) = laid.Hold(Math.Min(most, home.X + wider * Math.Cos(next)), home.Z + wider * Math.Sin(next));
            if (Blocked(x, z)) continue;
            double dx = x - was.X, dz = z - was.Z;
            (foe.Angle, foe.Wide, foe.Now) = (next, wider, home with { X = x, Z = z, Turn = dx * dx + dz * dz > .01 ? Math.Atan2(dz, dx) * 180 / Math.PI : was.Turn });

            // It stops and looks at who is there.
            bool Blocked(double toX, double toZ)
            {
                double away = me.Away(toX, toZ);
                if (away >= CareerWalk.Touch + 20 || away > me.Away(was.X, was.Z)) return false;
                foe.Now = was with { Turn = Math.Atan2(me.Z - was.Z, me.X - was.X) * 180 / Math.PI };
                return true;
            }
            WalkSpot Towards(WalkSpot at, double toX, double toZ, double step)
            {
                double far = Math.Max(1e-6, Far(at, toX, toZ));
                var (x, z) = laid.Hold(Math.Min(most, at.X + (toX - at.X) / far * step), at.Z + (toZ - at.Z) / far * step);
                if (Far(at, x, z) > 3 * step + 1) return at;             // held off by a thing it does not land behind it
                return at with { X = x, Z = z, Turn = Far(at, x, z) > .01 ? Math.Atan2(z - at.Z, x - at.X) * 180 / Math.PI : at.Turn };
            }
        }
        return caught;
    }

    private static double Far(WalkSpot a, double x, double z) => Math.Sqrt((a.X - x) * (a.X - x) + (a.Z - z) * (a.Z - z));
}
