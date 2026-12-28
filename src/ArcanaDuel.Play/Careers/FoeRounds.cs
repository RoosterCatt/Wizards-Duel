namespace ArcanaDuel.Play.Careers;

/// <summary>Enemies of a deep place walk in circles round the point they belong to (user, 2026-12-25: "except bosses"). Each screen has its own rounds: a fight says who, not where. An enemy waits when
/// somebody stands in its way, and one that is still a pencil drawing does not move.</summary>
public sealed class FoeRounds
{
    /// <summary>How large the circle is, the smaller one of those that guard a chest, and how fast they go.</summary>
    public const double Round = 190, Small = 120, Speed = 130;

    private readonly Dictionary<int, (double Angle, double Wide, WalkSpot Now)> _now = new();
    private string _place = "";

    public WalkSpot Of(WalkSpot spot) => spot.Kind == SpotKind.Enemy && _now.TryGetValue(spot.Number, out var now) ? now.Now : spot;

    public void Step(double seconds, Career world, Career mine, Walker me, int totems)
    {
        if (!CareerWalk.Deep) return;
        if (_place != world.At) { _place = world.At; _now.Clear(); }
        var laid = PlaceLayout.Of(_place);
        double coloured = CareerWalk.Coloured(world);
        foreach (var home in CareerWalk.Spots(_place, totems))
        {
            if (home.Kind != SpotKind.Enemy || home.X > coloured || !CareerWalk.IsThere(world, mine, home)) continue;
            double r = CareerDuels.Branches.Contains(home.Number) ? Small : Round, way = home.Number % 2 == 0 ? 1 : -1;
            // It begins at the point itself and walks outwards, so nobody jumps when a part gets its colours.
            var (angle, wide, was) = _now.GetValueOrDefault(home.Number, (home.Number * 2.4, 0, home));
            double step = Speed * Math.Clamp(seconds, 0, .1), next = angle + way * step / r, wider = Math.Min(r, wide + step * .7);
            // Before the end of the colours there is room for the wizard and its spell.
            double most = Math.Max(home.X, coloured - CareerWalk.Before - CareerWalk.Reach - 20);
            var (x, z) = laid.Hold(Math.Min(most, home.X + wider * Math.Cos(next)), home.Z + wider * Math.Sin(next));
            double away = me.Away(x, z);
            if (away < CareerWalk.Touch + 20 && away <= me.Away(was.X, was.Z))
            {
                _now[home.Number] = (angle, wide, was with { Turn = Math.Atan2(me.Z - was.Z, me.X - was.X) * 180 / Math.PI });         // it stops and looks at who is there
                continue;
            }
            double dx = x - was.X, dz = z - was.Z;
            _now[home.Number] = (next, wider, home with { X = x, Z = z, Turn = dx * dx + dz * dz > .01 ? Math.Atan2(dz, dx) * 180 / Math.PI : was.Turn });
        }
    }
}
